using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ClipSquatter;

/// <summary>
/// Converts queued videos one at a time with the bundled HandBrakeCLI. Files wait in the queue
/// until they've finished being written, so a long recording never blocks finished ones.
/// </summary>
sealed partial class Converter
{
    static readonly string HandBrakePath = Path.Combine(AppContext.BaseDirectory, "HandBrakeCLI.exe");
    static readonly string[] GpuEncoders = { "nvenc_h264", "qsv_h264", "vce_h264" };

    sealed class Pending
    {
        public required string Path;
        public long LastSize = -1;
        public int StableChecks;
        public bool Ready;
    }

    readonly List<Pending> waiting = new();
    readonly object gate = new();
    readonly CancellationTokenSource shutdown = new();
    readonly Task worker;
    CancellationTokenSource? currentJob;

    // GPU encoder that worked last time, and ones that failed on a file the CPU then handled.
    string? workingGpu;
    readonly HashSet<string> brokenGpu = new();

    public volatile AppSettings Settings;

    /// <summary>The current file, its preset, or the waiting list changed.</summary>
    public event Action? QueueChanged;
    /// <summary>Percent done and estimated time left for the current file.</summary>
    public event Action<int, TimeSpan?>? Progress;
    /// <summary>A file finished converting or failed. Not raised for cancelled files.</summary>
    public event Action<HistoryEntry>? Completed;

    public string? CurrentFile { get; private set; }
    public SocialPreset? CurrentPreset { get; private set; }

    public (string Path, bool Ready)[] Waiting
    {
        get { lock (gate) return waiting.Select(p => (p.Path, p.Ready)).ToArray(); }
    }

    /// <summary>Files waiting or being converted.</summary>
    public int Count
    {
        get { lock (gate) return waiting.Count + (CurrentFile != null ? 1 : 0); }
    }

    public Converter(AppSettings settings)
    {
        Settings = settings;
        worker = Task.Run(WorkLoop);
    }

    public void Enqueue(string path)
    {
        lock (gate)
        {
            if (PathUtil.SameFile(CurrentFile, path) || waiting.Any(p => PathUtil.SameFile(p.Path, path))) return;
            waiting.Add(new Pending { Path = path });
        }
        QueueChanged?.Invoke();
    }

    public void Remove(string path)
    {
        lock (gate) waiting.RemoveAll(p => PathUtil.SameFile(p.Path, path));
        QueueChanged?.Invoke();
    }

    public void CancelCurrent()
    {
        lock (gate) currentJob?.Cancel();
    }

    public void Shutdown()
    {
        shutdown.Cancel();
        try { worker.Wait(3000); } catch { }
    }

    async Task WorkLoop()
    {
        var ct = shutdown.Token;
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(1000, ct); } catch (OperationCanceledException) { return; }
            if (Settings.Paused) continue;

            var next = RefreshAndTakeReady();
            if (next != null) await ProcessAsync(next, ct);
        }
    }

    /// <summary>Updates which waiting files are fully written, and takes the first one that is.</summary>
    string? RefreshAndTakeReady()
    {
        bool changed = false;
        Pending? pick = null;
        List<Pending> snapshot;
        lock (gate) snapshot = waiting.ToList();

        foreach (var p in snapshot)
        {
            if (!File.Exists(p.Path))
            {
                lock (gate) waiting.Remove(p);
                changed = true;
                continue;
            }

            long size;
            try { size = new FileInfo(p.Path).Length; } catch { size = -1; }
            p.StableChecks = size > 0 && size == p.LastSize ? p.StableChecks + 1 : 0;
            p.LastSize = size;

            bool ready = p.StableChecks >= 2 && CanOpen(p.Path);
            if (ready != p.Ready) { p.Ready = ready; changed = true; }
            if (ready && pick == null) pick = p;
        }

        string? taken = null;
        if (pick != null)
        {
            lock (gate)
            {
                if (waiting.Remove(pick))
                {
                    CurrentFile = taken = pick.Path;
                    CurrentPreset = null;
                }
            }
            changed = true;
        }
        if (changed) QueueChanged?.Invoke();
        return taken;
    }

    static bool CanOpen(string path)
    {
        try
        {
            // FileShare.Read fails while another process holds the file open for writing.
            using var _ = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return true;
        }
        catch { return false; }
    }

    async Task ProcessAsync(string path, CancellationToken shutdownToken)
    {
        using var job = CancellationTokenSource.CreateLinkedTokenSource(shutdownToken);
        lock (gate) currentJob = job;

        HistoryEntry? entry = new() { Source = path };
        try
        {
            entry.SourceBytes = new FileInfo(path).Length;
            var (output, preset) = await ConvertAsync(path, job.Token);
            entry.Output = output;
            entry.Preset = preset.Name;
            entry.OutputBytes = new FileInfo(output).Length;
        }
        catch (OperationCanceledException) when (shutdownToken.IsCancellationRequested)
        {
            entry = null;
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested)
        {
            Log.Write($"Cancelled {path}");
            entry = null;
        }
        catch (Exception ex)
        {
            entry.Failed = true;
            entry.Error = ex.Message;
            entry.Preset = CurrentPreset?.Name;
            Log.Write($"FAILED {path}: {ex.Message}");
        }
        finally
        {
            lock (gate)
            {
                currentJob = null;
                CurrentFile = null;
                CurrentPreset = null;
            }
        }

        if (entry != null)
        {
            entry.FinishedAt = DateTime.Now;
            Completed?.Invoke(entry);
        }
        QueueChanged?.Invoke();
    }

    async Task<(string output, SocialPreset preset)> ConvertAsync(string source, CancellationToken ct)
    {
        var settings = Settings;
        var duration = await ProbeDurationAsync(source, ct);
        var preset = Presets.Choose(settings.Preset, duration);
        CurrentPreset = preset;
        QueueChanged?.Invoke();

        Directory.CreateDirectory(settings.OutputFolder);
        var baseName = Path.GetFileNameWithoutExtension(source);
        var temp = Path.Combine(settings.OutputFolder, baseName + FolderWatcher.TempSuffix);
        TryDelete(temp);

        var encoders = new List<string?>();
        if (settings.UseGpu)
        {
            if (workingGpu != null) encoders.Add(workingGpu);
            else encoders.AddRange(GpuEncoders.Where(e => !brokenGpu.Contains(e)));
        }
        encoders.Add(null); // CPU (the preset's own x264) is always the last resort

        var videoKbps = Presets.CapVideoKbps(preset, new FileInfo(source).Length, duration);

        Log.Write($"Converting {source} (length {duration?.ToString(@"hh\:mm\:ss") ?? "unknown"}) with \"{preset.Name}\"" +
                  (videoKbps is { } v ? $", video capped at {v} kbps (original is already small)" : ""));
        var failedGpus = new List<string>();
        string lastError = "";

        foreach (var encoder in encoders)
        {
            var (exit, tail) = await RunHandBrakeAsync(source, temp, preset.Name, encoder, videoKbps, ct);
            if (exit == 0 && File.Exists(temp) && new FileInfo(temp).Length > 0)
            {
                if (encoder != null) workingGpu = encoder;
                else foreach (var g in failedGpus) brokenGpu.Add(g); // GPU failed but CPU worked: GPU is the problem

                var final = UniquePath(settings.OutputFolder, baseName);
                File.Move(temp, final);
                Log.Write($"Done -> {final}");
                return (final, preset);
            }

            TryDelete(temp);
            lastError = tail;
            Log.Write($"HandBrake exited with {exit} using {encoder ?? "CPU"}:\n{tail}");
            if (encoder != null)
            {
                failedGpus.Add(encoder);
                if (encoder == workingGpu) workingGpu = null;
            }
        }

        var reason = lastError.Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.Trim();
        throw new Exception("HandBrake couldn't convert this file." + (reason is { Length: > 0 } ? " " + reason : ""));
    }

    static string UniquePath(string folder, string baseName)
    {
        var path = Path.Combine(folder, baseName + ".mp4");
        for (int i = 2; File.Exists(path); i++)
            path = Path.Combine(folder, $"{baseName} ({i}).mp4");
        return path;
    }

    async Task<(int exitCode, string errorTail)> RunHandBrakeAsync(
        string input, string output, string preset, string? encoder, int? videoKbps, CancellationToken ct)
    {
        var psi = NewStartInfo();
        psi.ArgumentList.Add("-i"); psi.ArgumentList.Add(input);
        psi.ArgumentList.Add("-o"); psi.ArgumentList.Add(output);
        psi.ArgumentList.Add("--preset"); psi.ArgumentList.Add(preset);
        if (encoder != null) { psi.ArgumentList.Add("--encoder"); psi.ArgumentList.Add(encoder); }
        if (videoKbps is { } kbps) { psi.ArgumentList.Add("--vb"); psi.ArgumentList.Add(kbps.ToString()); }

        var tail = new Queue<string>();
        using var p = new Process { StartInfo = psi };
        p.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            lock (tail) { tail.Enqueue(e.Data); if (tail.Count > 40) tail.Dequeue(); }
        };

        p.Start();
        ChildProcessJob.Add(p);
        try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
        p.BeginErrorReadLine();
        var progressReader = Task.Run(() => ReadProgress(p.StandardOutput));

        using (ct.Register(() => { try { p.Kill(true); } catch { } }))
        {
            await p.WaitForExitAsync(CancellationToken.None);
            await progressReader;
        }
        if (ct.IsCancellationRequested)
        {
            TryDelete(output);
            ct.ThrowIfCancellationRequested();
        }

        lock (tail) return (p.ExitCode, string.Join("\n", tail));
    }

    // e.g. "Encoding: task 1 of 1, 45.23 % (120.5 fps, avg 118.2 fps, ETA 00h00m12s)"
    [GeneratedRegex(@"task (\d+) of (\d+), (\d+(?:\.\d+)?) %(?:.*?ETA (\d+)h(\d+)m(\d+)s)?")]
    private static partial Regex ProgressRegex();

    /// <summary>HandBrake redraws its progress line with '\r', so read raw characters.</summary>
    void ReadProgress(StreamReader reader)
    {
        var buffer = new char[4096];
        var line = new StringBuilder();
        int lastPct = -1;
        TimeSpan? lastEta = null;
        int n;
        while ((n = reader.Read(buffer, 0, buffer.Length)) > 0)
        {
            for (int i = 0; i < n; i++)
            {
                char c = buffer[i];
                if (c != '\r' && c != '\n') { line.Append(c); continue; }

                var m = ProgressRegex().Match(line.ToString());
                line.Clear();
                if (!m.Success) continue;

                int task = int.Parse(m.Groups[1].Value), total = int.Parse(m.Groups[2].Value);
                double pct = double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                int overall = (int)(((task - 1) * 100 + pct) / Math.Max(total, 1));
                TimeSpan? eta = m.Groups[4].Success
                    ? new TimeSpan(int.Parse(m.Groups[4].Value), int.Parse(m.Groups[5].Value), int.Parse(m.Groups[6].Value))
                    : null;

                if (overall != lastPct || eta != lastEta)
                {
                    lastPct = overall;
                    lastEta = eta;
                    Progress?.Invoke(overall, eta);
                }
            }
        }
    }

    [GeneratedRegex(@"duration: (\d+):(\d\d):(\d\d)", RegexOptions.IgnoreCase)]
    private static partial Regex DurationRegex();

    static async Task<TimeSpan?> ProbeDurationAsync(string path, CancellationToken ct)
    {
        try
        {
            var psi = NewStartInfo();
            psi.ArgumentList.Add("--scan");
            psi.ArgumentList.Add("-i"); psi.ArgumentList.Add(path);

            using var p = Process.Start(psi)!;
            ChildProcessJob.Add(p);
            var stdout = p.StandardOutput.ReadToEndAsync(CancellationToken.None);
            var stderr = p.StandardError.ReadToEndAsync(CancellationToken.None);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(60));
            try { await p.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw; }

            var m = DurationRegex().Match(await stderr + "\n" + await stdout);
            if (m.Success)
                return new TimeSpan(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { Log.Write($"Couldn't read length of {path}: {ex.Message}"); }
        return null;
    }

    static ProcessStartInfo NewStartInfo()
    {
        if (!File.Exists(HandBrakePath))
            throw new FileNotFoundException("HandBrakeCLI.exe is missing. Try reinstalling.");
        return new ProcessStartInfo(HandBrakePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
