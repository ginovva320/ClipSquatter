namespace ClipSquatter;

/// <param name="VideoKbps">The preset's average video bitrate (from HandBrake's preset definition).</param>
sealed record SocialPreset(string Name, int SizeMB, int MaxSeconds, int VideoKbps)
{
    public const int AudioKbps = 160; // every Social preset uses 160 kbps AAC
}

/// <summary>HandBrake's built-in "Social" presets, and the Auto picker.</summary>
static class Presets
{
    public const string Auto10 = "Auto:10";
    public const string Auto25 = "Auto:25";

    public static readonly SocialPreset[] All =
    {
        new("Social 10 MB 30 Seconds 720p60",  10, 30,  2250),
        new("Social 10 MB 1 Minute 540p60",    10, 60,  1125),
        new("Social 10 MB 2 Minutes 360p60",   10, 120, 500),
        new("Social 25 MB 30 Seconds 1080p60", 25, 30,  6000),
        new("Social 25 MB 1 Minute 720p60",    25, 60,  3000),
        new("Social 25 MB 2 Minutes 540p60",   25, 120, 1500),
        new("Social 25 MB 5 Minutes 360p60",   25, 300, 500),
    };

    /// <summary>
    /// The presets encode at a fixed bitrate sized for their full length, so a short clip that's
    /// already efficient would come out bigger. Returns a lower video bitrate when needed so the
    /// result stays well under the original's size, or null to use the preset's own.
    /// </summary>
    public static int? CapVideoKbps(SocialPreset preset, long sourceBytes, TimeSpan? duration)
    {
        if (duration is not { TotalSeconds: > 0.5 } d || sourceBytes <= 0) return null;
        double sourceKbps = sourceBytes * 8 / 1000.0 / d.TotalSeconds;
        int cap = (int)(sourceKbps * 0.85) - SocialPreset.AudioKbps;
        if (cap >= preset.VideoKbps) return null;
        return Math.Max(cap, 200); // below this the picture falls apart; accept a slightly bigger file
    }

    /// <summary>
    /// A named preset is used as-is. Auto picks the best-looking preset of the chosen size
    /// whose length still fits the video. Videos too long for 10 MB move up to the 25 MB set;
    /// videos longer than 5 minutes get the 5-minute preset and will come out bigger.
    /// </summary>
    public static SocialPreset Choose(string setting, TimeSpan? duration)
    {
        var named = All.FirstOrDefault(p => p.Name == setting);
        if (named != null) return named;

        int size = setting == Auto10 ? 10 : 25;
        var family = All.Where(p => p.SizeMB == size).OrderBy(p => p.MaxSeconds).ToList();
        if (duration is not { } d) return family[^1];

        var fit = family.FirstOrDefault(p => d.TotalSeconds <= p.MaxSeconds + 0.5);
        if (fit != null) return fit;
        return size == 10 ? Choose(Auto25, duration) : family[^1];
    }
}
