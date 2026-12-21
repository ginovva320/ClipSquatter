using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using SystemInformation = System.Windows.Forms.SystemInformation;

namespace ClipSquatter;

/// <summary>Tray icons drawn at runtime: blue = watching, amber = converting, gray = paused.</summary>
static class AppIcons
{
    public static readonly Color Blue = Color.FromArgb(0x25, 0x63, 0xEB);
    public static readonly Color Amber = Color.FromArgb(0xF5, 0x9E, 0x0B);
    public static readonly Color Gray = Color.FromArgb(0x6B, 0x72, 0x80);

    public static Icon Make(Color background, bool pauseSymbol = false, int? size = null)
    {
        int s = size ?? Math.Max(16, SystemInformation.SmallIconSize.Width);
        using var bmp = new Bitmap(s, s);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = s / 32f;

            using (var path = RoundedRect(new RectangleF(1 * k, 1 * k, 30 * k, 30 * k), 7 * k))
            using (var fill = new SolidBrush(background))
                g.FillPath(fill, path);

            if (pauseSymbol)
            {
                g.FillRectangle(Brushes.White, 10 * k, 9 * k, 4 * k, 14 * k);
                g.FillRectangle(Brushes.White, 18 * k, 9 * k, 4 * k, 14 * k);
            }
            else
            {
                g.FillPolygon(Brushes.White, new[]
                {
                    new PointF(12 * k, 8.5f * k), new PointF(12 * k, 23.5f * k), new PointF(24 * k, 16 * k),
                });
            }
        }

        var handle = bmp.GetHicon();
        try { return (Icon)Icon.FromHandle(handle).Clone(); }
        finally { DestroyIcon(handle); }
    }

    static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);
}
