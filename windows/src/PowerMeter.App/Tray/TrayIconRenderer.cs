using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PowerMeter.Core;

namespace PowerMeter.App.Tray;

/// <summary>Everything the tray glyph depends on. Equal values draw identical icons.</summary>
public readonly record struct TrayGlyph(
    int? Percent, BatteryLevel Level, bool Charging, bool Live, bool LightTaskbar, int Size);

/// <summary>
/// Draws the tray icon: a ring like the main window's gauge, filled clockwise to the level in green,
/// amber or red, a bolt in its middle while charging, and a slash while there is no live reading. It is drawn at the exact notification-area
/// size (16 px at 100 %, 20 at 125 %, 24 at 150 %, 32 at 200 %) on whole pixels, so it stays crisp
/// instead of being scaled from one bitmap.
/// </summary>
public static class TrayIconRenderer
{
    private const int SmallIconWidth = 49; // SM_CXSMICON

    public static TrayGlyph Describe(TelemetryStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        int? percent = store.Telemetry.BatteryPercent;
        bool live = store.Connection == ConnectionState.Connected && percent is not null;
        int size = GetSystemMetrics(SmallIconWidth);
        return new TrayGlyph(
            percent, store.Level, store.PowerSource == PowerSource.Charging, live, IsTaskbarLight(),
            size > 0 ? size : 16);
    }

    /// <summary>Returns an icon that owns its handle; dispose it once the tray no longer shows it.</summary>
    public static System.Drawing.Icon Render(TrayGlyph glyph)
    {
        DrawingVisual visual = new();
        using (DrawingContext context = visual.RenderOpen())
        {
            Palette palette = new(glyph.LightTaskbar);
            DrawRing(context, glyph, palette);
            if (glyph.Live && glyph.Charging)
            {
                DrawBolt(context, glyph.Size, palette);
            }
            else if (!glyph.Live)
            {
                DrawSlash(context, glyph.Size, palette);
            }
        }

        RenderTargetBitmap target = new(glyph.Size, glyph.Size, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return ToIcon(new FormatConvertedBitmap(target, PixelFormats.Bgra32, null, 0));
    }

    /// <summary>A faint full track, and over it an arc from twelve o'clock to the level.</summary>
    private static void DrawRing(DrawingContext context, TrayGlyph glyph, Palette palette)
    {
        int s = glyph.Size;
        double thickness = Math.Max(2, Whole(3 * s / 16.0));
        double radius = (s - thickness) / 2.0;
        Point centre = new(s / 2.0, s / 2.0);

        // Dimmer while live, so the coloured arc stands out; brighter beside the slash otherwise.
        context.PushOpacity(glyph.Live ? 0.3 : 0.6);
        context.DrawEllipse(null, new Pen(palette.Ink, thickness), centre, radius, radius);
        context.Pop();

        double fraction = Math.Clamp(glyph.Percent ?? 0, 0, 100) / 100.0;
        if (!glyph.Live || fraction <= 0)
        {
            return;
        }

        // Round caps, as on the window's gauge; they also keep 1 % visible as a dot.
        Pen band = new(palette.Band(glyph.Level), thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        if (fraction >= 1)
        {
            context.DrawEllipse(null, band, centre, radius, radius);
            return;
        }

        double angle = fraction * 2 * Math.PI;
        Point end = new(centre.X + (radius * Math.Sin(angle)), centre.Y - (radius * Math.Cos(angle)));
        StreamGeometry arc = new();
        using (StreamGeometryContext path = arc.Open())
        {
            path.BeginFigure(new Point(centre.X, centre.Y - radius), isFilled: false, isClosed: false);
            path.ArcTo(end, new Size(radius, radius), 0, fraction > 0.5, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }

        arc.Freeze();
        context.DrawGeometry(null, band, arc);
    }

    /// <summary>A bolt that fits inside the ring's hole at every size, so it never cuts the arc.</summary>
    private static void DrawBolt(DrawingContext context, int size, Palette palette)
    {
        double u = size / 16.0;
        double c = size / 2.0;
        Point At(double x, double y) => new(c + (x * u), c + (y * u));

        StreamGeometry bolt = new();
        using (StreamGeometryContext path = bolt.Open())
        {
            path.BeginFigure(At(0.8, -4), isFilled: true, isClosed: true);
            path.PolyLineTo(
                [At(-2.65, 0.6), At(-0.15, 0.6), At(-0.8, 4), At(2.65, -0.6), At(0.15, -0.6)],
                isStroked: false,
                isSmoothJoin: false);
        }

        bolt.Freeze();
        context.DrawGeometry(palette.Ink, null, bolt);
    }

    private static void DrawSlash(DrawingContext context, int size, Palette palette)
    {
        double u = size / 16.0;
        int stroke = Math.Max(1, Whole(u));
        Point from = new(1.5 * u, size - (1.5 * u));
        Point to = new(size - (1.5 * u), 1.5 * u);
        Pen halo = new(palette.Halo, stroke + 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        Pen ink = new(palette.Ink, stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        context.DrawLine(halo, from, to);
        context.DrawLine(ink, from, to);
    }

    /// <summary>
    /// Builds the icon from a 32-bit DIB with CreateIconIndirect. Not Bitmap.GetHicon: GDI+
    /// premultiplies the colours on the way, while Windows reads an icon's colours as straight, so
    /// every half-transparent pixel (the dimmed track, anti-aliased edges) drew too dark on a dark taskbar.
    /// </summary>
    private static System.Drawing.Icon ToIcon(BitmapSource source)
    {
        int width = source.PixelWidth;
        int height = source.PixelHeight;
        byte[] pixels = new byte[width * height * 4];
        source.CopyPixels(pixels, width * 4, 0);

        // Negative height: top-down rows, as CopyPixels writes them.
        BitmapHeader header = new() { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        IntPtr colour = CreateDIBSection(IntPtr.Zero, ref header, 0, out IntPtr bits, IntPtr.Zero, 0);
        IntPtr mask = CreateBitmap(width, height, 1, 1, IntPtr.Zero);
        try
        {
            if (colour == IntPtr.Zero || mask == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create the tray icon's bitmaps");
            }

            Marshal.Copy(pixels, 0, bits, pixels.Length);
            IconParts parts = new() { IsIcon = true, Mask = mask, Colour = colour };
            IntPtr handle = CreateIconIndirect(ref parts);
            if (handle == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create the tray icon");
            }

            // The handle belongs to nobody; Clone() copies it into an Icon that owns its copy.
            try
            {
                using System.Drawing.Icon borrowed = System.Drawing.Icon.FromHandle(handle);
                return (System.Drawing.Icon)borrowed.Clone();
            }
            finally
            {
                DestroyIcon(handle);
            }
        }
        finally
        {
            // CreateIconIndirect copies both bitmaps, so they are ours to free either way.
            DeleteObject(colour);
            DeleteObject(mask);
        }
    }

    /// <summary>The taskbar has its own light/dark setting, separate from the apps' one.</summary>
    private static bool IsTaskbarLight()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int value && value == 1;
    }

    private static int Whole(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreateIconIndirect(ref IconParts parts);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateDIBSection(
        IntPtr dc, ref BitmapHeader header, uint usage, out IntPtr bits, IntPtr section, uint offset);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateBitmap(int width, int height, uint planes, uint bitCount, IntPtr bits);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr handle);

    /// <summary>ICONINFO.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct IconParts
    {
        [MarshalAs(UnmanagedType.Bool)]
        public bool IsIcon;
        public int HotspotX;
        public int HotspotY;
        public IntPtr Mask;
        public IntPtr Colour;
    }

    /// <summary>BITMAPINFOHEADER; with 32 bits per pixel no colour table follows.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int ImageSize;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ColoursUsed;
        public int ColoursImportant;
    }

    private sealed class Palette(bool lightTaskbar)
    {
        public Brush Ink { get; } = Frozen(lightTaskbar ? Color.FromRgb(0x1C, 0x1C, 0x1C) : Colors.White);

        public Brush Halo { get; } = Frozen(lightTaskbar ? Color.FromRgb(0xEE, 0xEE, 0xEE) : Color.FromRgb(0x1C, 0x1C, 0x1C));

        public Brush Band(BatteryLevel level) => Frozen(level switch
        {
            BatteryLevel.Critical => Color.FromRgb(0xE5, 0x48, 0x4D),
            BatteryLevel.Warning => Color.FromRgb(0xFF, 0xC5, 0x42),
            _ => Color.FromRgb(0x7E, 0xC1, 0x37),
        });

        private static SolidColorBrush Frozen(Color colour)
        {
            SolidColorBrush brush = new(colour);
            brush.Freeze();
            return brush;
        }
    }
}
