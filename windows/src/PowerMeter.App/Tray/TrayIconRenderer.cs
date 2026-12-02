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
/// Draws the tray icon: a battery filled to the level in green, amber or red, a bolt while
/// charging, and a slash while there is no live reading. It is drawn at the exact notification-area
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
            DrawBattery(context, glyph, palette);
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

    private static void DrawBattery(DrawingContext context, TrayGlyph glyph, Palette palette)
    {
        int s = glyph.Size;
        double u = s / 16.0;
        int stroke = Math.Max(1, Whole(u));
        int top = Whole(3.5 * u);
        int nub = Math.Max(1, Whole(1.5 * u));
        int nubHalf = Math.Max(1, Whole(2 * u));
        int right = s - nub;

        // A dimmed outline when there is nothing live to show, so the slash carries the message.
        context.PushOpacity(glyph.Live ? 1.0 : 0.6);
        Rect body = new(stroke / 2.0, top + (stroke / 2.0), right - stroke, s - (2 * top) - stroke);
        context.DrawRoundedRectangle(null, new Pen(palette.Ink, stroke), body, 1.5 * u, 1.5 * u);
        context.DrawRectangle(palette.Ink, null, new Rect(right, (s / 2) - nubHalf, nub, 2 * nubHalf));
        context.Pop();

        if (!glyph.Live)
        {
            return;
        }

        int inset = stroke + 1;
        double inner = right - (2 * inset);
        double filled = Math.Round(inner * Math.Clamp(glyph.Percent ?? 0, 0, 100) / 100.0);
        if (filled < 1 && glyph.Percent > 0)
        {
            filled = 1;
        }

        Rect fill = new(inset, top + inset, filled, s - (2 * top) - (2 * inset));
        context.DrawRectangle(palette.Band(glyph.Level), null, fill);
    }

    /// <summary>A bolt taller than the battery, ringed in the taskbar colour so it reads on the fill.</summary>
    private static void DrawBolt(DrawingContext context, int size, Palette palette)
    {
        double u = size / 16.0;
        StreamGeometry bolt = new();
        using (StreamGeometryContext path = bolt.Open())
        {
            path.BeginFigure(new Point(8.25 * u, 1.5 * u), isFilled: true, isClosed: true);
            path.PolyLineTo(
                [
                    new Point(2.75 * u, 9 * u), new Point(6.75 * u, 9 * u), new Point(5.75 * u, 14.5 * u),
                    new Point(11.25 * u, 7 * u), new Point(7.25 * u, 7 * u),
                ],
                isStroked: true,
                isSmoothJoin: true);
        }

        bolt.Freeze();
        context.DrawGeometry(null, new Pen(palette.Halo, Math.Max(2, 2 * u)) { LineJoin = PenLineJoin.Round }, bolt);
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

    private static System.Drawing.Icon ToIcon(BitmapSource source)
    {
        int width = source.PixelWidth;
        int height = source.PixelHeight;
        byte[] pixels = new byte[width * height * 4];
        source.CopyPixels(pixels, width * 4, 0);

        using System.Drawing.Bitmap bitmap = new(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        System.Drawing.Imaging.BitmapData data = bitmap.LockBits(
            new System.Drawing.Rectangle(0, 0, width, height),
            System.Drawing.Imaging.ImageLockMode.WriteOnly,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        // GetHicon's handle belongs to nobody; Clone() copies it into an Icon that owns its copy.
        IntPtr handle = bitmap.GetHicon();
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
