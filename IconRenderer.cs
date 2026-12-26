using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Media = System.Windows.Media;

namespace TrayTemp;

public static class IconRenderer
{
    private const int BaseIconSize = 16;
    private const float BaseDpi = 96f;

    // The taskbar clock's font on Windows 11, with the Windows 10 equivalent as fallback
    private static readonly Media.Typeface Typeface = new("Segoe UI Variable Small, Segoe UI");

    // Em sizes in pixels at 100% scaling. Above 15 (11 for 3 digits) the text is clipped.
    private const double BaseFontSize = 13;
    private const double BaseSmallFontSize = 10; // 3-digit numbers (100+)

    // Reused because each instance holds GDI handles until it is garbage collected, and
    // icons are redrawn every second. Only used from the UI thread.
    private static Media.Imaging.RenderTargetBitmap? _renderTarget;

    public static Icon CreateTemperatureIcon(float? temperature)
    {
        // Get DPI-aware icon size
        var iconSize = GetDpiAwareIconSize();
        var scaleFactor = iconSize / (float)BaseIconSize;
        
        // Get text color based on system theme
        var textColor = GetSystemThemeColor();
        
        // Get the display text
        string text;
        if (temperature.HasValue)
        {
            var temp = (int)Math.Round(temperature.Value);
            text = temp.ToString();
        }
        else
        {
            text = "--";
        }
        
        using var bitmap = RenderText(text, iconSize, scaleFactor, textColor);
        
        return ToIcon(bitmap);
    }

    /// <summary>
    /// Converts a bitmap to an icon by wrapping it as a single-image .ico file. Bitmap.GetHicon
    /// is not used because it premultiplies the colours, which darkens antialiased edges.
    /// </summary>
    private static Icon ToIcon(Bitmap bitmap)
    {
        using var png = new MemoryStream();
        bitmap.Save(png, ImageFormat.Png);
        
        const int headerSize = 22;
        using var ico = new MemoryStream();
        using var writer = new BinaryWriter(ico);
        writer.Write((short)0);             // Reserved
        writer.Write((short)1);             // Type: icon
        writer.Write((short)1);             // Image count
        writer.Write((byte)bitmap.Width);
        writer.Write((byte)bitmap.Height);
        writer.Write((short)0);             // Palette size, reserved
        writer.Write((short)1);             // Colour planes
        writer.Write((short)32);            // Bits per pixel
        writer.Write((int)png.Length);
        writer.Write(headerSize);           // Offset of image data
        png.WriteTo(ico);
        
        ico.Position = 0;
        return new Icon(ico, bitmap.Size);
    }

    private static int GetDpiAwareIconSize()
    {
        try
        {
            // Get DPI from primary screen
            using var graphics = Graphics.FromHwnd(IntPtr.Zero);
            var dpi = graphics.DpiX;
            
            // Calculate scale factor and icon size
            // Round to nearest standard size for cleaner rendering
            var scale = dpi / BaseDpi;
            
            if (scale >= 2.0f) return 32;      // 200%
            if (scale >= 1.75f) return 28;     // 175%
            if (scale >= 1.5f) return 24;      // 150%
            if (scale >= 1.25f) return 20;     // 125%
            return 16;                          // 100%
        }
        catch
        {
            return BaseIconSize;
        }
    }

    /// <summary>
    /// Draws text centred on a transparent bitmap using DirectWrite (through WPF), so it matches
    /// the taskbar clock. Greyscale, because ClearType needs an opaque background.
    /// </summary>
    private static Bitmap RenderText(string text, int iconSize, double scaleFactor, Color color)
    {
        var fontSize = (text.Length >= 3 ? BaseSmallFontSize : BaseFontSize) * scaleFactor;
        var brush = new Media.SolidColorBrush(Media.Color.FromRgb(color.R, color.G, color.B));
        brush.Freeze();
        
        var formatted = new Media.FormattedText(text, CultureInfo.InvariantCulture,
            System.Windows.FlowDirection.LeftToRight, Typeface, fontSize, brush, null,
            Media.TextFormattingMode.Ideal, 1.0);
        
        // Centre on the digits' height, with the baseline on a whole pixel to keep it sharp
        var digitHeight = Math.Round(fontSize * 0.7);
        var baseline = Math.Round((iconSize + digitHeight) / 2);
        var origin = new System.Windows.Point((iconSize - formatted.Width) / 2, baseline - formatted.Baseline);
        
        var visual = new Media.DrawingVisual();
        Media.TextOptions.SetTextRenderingMode(visual, Media.TextRenderingMode.Grayscale);
        using (var context = visual.RenderOpen())
        {
            context.DrawText(formatted, origin);
        }
        
        if (_renderTarget?.PixelWidth != iconSize)
        {
            _renderTarget = new Media.Imaging.RenderTargetBitmap(iconSize, iconSize, 96, 96, Media.PixelFormats.Pbgra32);
        }
        _renderTarget.Clear();
        _renderTarget.Render(visual);
        
        // Copy the pixels directly: wrapping the target in another BitmapSource (such as
        // FormatConvertedBitmap) adds event handlers to it that are never removed.
        var stride = iconSize * 4;
        var pixels = new byte[stride * iconSize];
        _renderTarget.CopyPixels(pixels, stride, 0);
        
        // Undo the premultiplied alpha. The text is a single colour, so only alpha varies.
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = color.B;
            pixels[i + 1] = color.G;
            pixels[i + 2] = color.R;
        }
        
        var bitmap = new Bitmap(iconSize, iconSize, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, iconSize, iconSize), ImageLockMode.WriteOnly, bitmap.PixelFormat);
        try
        {
            // 32bpp rows have no padding, so the strides match
            Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
        return bitmap;
    }

    private static Color GetSystemThemeColor()
    {
        try
        {
            // Check Windows theme (light/dark mode)
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            
            if (key != null)
            {
                // Check SystemUsesLightTheme for taskbar color
                var systemUsesLightTheme = key.GetValue("SystemUsesLightTheme");
                if (systemUsesLightTheme is int sysValue)
                {
                    // If system uses light theme, taskbar is light, use dark text
                    // If system uses dark theme, taskbar is dark, use light text
                    return sysValue == 1 ? Color.Black : Color.White;
                }
            }
        }
        catch
        {
            // Ignore errors reading registry
        }
        
        // Fallback to system color
        return SystemColors.WindowText;
    }
}
