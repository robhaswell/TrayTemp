using System.Drawing.Text;
using Microsoft.Win32;

namespace TrayTemp;

public static class IconRenderer
{
    private const int BaseIconSize = 16;
    private const float BaseDpi = 96f;
    private const string FontFamily = "Tahoma";

    // Em sizes in pixels at 100% scaling. Whole pixels keep Tahoma's strokes on the pixel grid.
    private const int BaseFontSize = 13;
    private const int BaseSmallFontSize = 9; // 3-digit numbers (100+)

    public static Icon CreateTemperatureIcon(float? temperature)
    {
        // Get DPI-aware icon size
        var iconSize = GetDpiAwareIconSize();
        var scaleFactor = iconSize / (float)BaseIconSize;
        
        using var bitmap = new Bitmap(iconSize, iconSize);
        using var graphics = Graphics.FromImage(bitmap);
        
        // Clear background (transparent)
        graphics.Clear(Color.Transparent);
        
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
        
        // Greyscale antialiasing, not ClearType: ClearType (including TextRenderer) needs an
        // opaque background, and on a transparent bitmap leaves coloured fringes and dark edges.
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        
        using var format = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };
        format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
        
        using var font = GetScaledFont(graphics, text, format, iconSize, scaleFactor);
        using var brush = new SolidBrush(textColor);
        graphics.DrawString(text, font, brush, new RectangleF(0, 0, iconSize, iconSize), format);
        
        // Convert bitmap to icon
        var hIcon = bitmap.GetHicon();
        var icon = Icon.FromHandle(hIcon);
        
        // Clone the icon to detach from the handle
        var clonedIcon = (Icon)icon.Clone();
        
        // Dispose the original icon wrapper and destroy the native handle
        icon.Dispose();
        DestroyIcon(hIcon);
        
        return clonedIcon;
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

    private static Font GetScaledFont(Graphics graphics, string text, StringFormat format, int iconSize, float scaleFactor)
    {
        var baseSize = text.Length >= 3 ? BaseSmallFontSize : BaseFontSize;
        var size = (int)Math.Round(baseSize * scaleFactor);
        
        // GDI+ substitutes a default font if Tahoma is not installed
        var font = new Font(FontFamily, size, FontStyle.Regular, GraphicsUnit.Pixel);
        
        // If too wide, reduce font size
        while (size > 6 && graphics.MeasureString(text, font, PointF.Empty, format).Width > iconSize)
        {
            font.Dispose();
            font = new Font(FontFamily, --size, FontStyle.Regular, GraphicsUnit.Pixel);
        }
        
        return font;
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

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
    private static extern bool DestroyIcon(IntPtr handle);
}