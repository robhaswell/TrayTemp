using Microsoft.Win32;

namespace TrayTemp;

public static class IconRenderer
{
    private const int BaseIconSize = 16;
    private const float BaseDpi = 96f;
    private const string FontFamily = "Tahoma";
    private const float BaseFontSize = 10f;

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
        
        // Get font scaled for current DPI
        using var font = GetScaledFont(text, iconSize, scaleFactor);
        
        // Use TextRenderer for ClearType rendering
        var rect = new Rectangle(0, 0, iconSize, iconSize);
        var flags = TextFormatFlags.HorizontalCenter | 
                    TextFormatFlags.VerticalCenter | 
                    TextFormatFlags.NoPadding |
                    TextFormatFlags.NoPrefix;
        
        TextRenderer.DrawText(graphics, text, font, rect, textColor, flags);
        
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

    private static Font GetScaledFont(string text, int iconSize, float scaleFactor)
    {
        // For 3-digit numbers (100+), reduce base size
        var fontSize = text.Length >= 3 ? 7f : BaseFontSize;
        
        // Scale font with icon size
        var scaledFontSize = fontSize * scaleFactor;
        
        Font? font = null;
        try
        {
            // Always use Tahoma with Regular weight
            font = new Font(FontFamily, scaledFontSize, FontStyle.Regular, GraphicsUnit.Point);
            
            // Verify the text fits using TextRenderer measurement
            var textSize = TextRenderer.MeasureText(text, font, new Size(iconSize, iconSize), 
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            
            // If too wide, reduce font size
            while (textSize.Width > iconSize - 1 && scaledFontSize > 4 * scaleFactor)
            {
                font.Dispose();
                scaledFontSize -= 0.5f;
                font = new Font(FontFamily, scaledFontSize, FontStyle.Regular, GraphicsUnit.Point);
                textSize = TextRenderer.MeasureText(text, font, new Size(iconSize, iconSize),
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            
            return font;
        }
        catch
        {
            // Dispose font if it was created before the exception
            font?.Dispose();
            
            // Fallback to system font if Tahoma not available
            return new Font(SystemFonts.DefaultFont.FontFamily, scaledFontSize, FontStyle.Regular, GraphicsUnit.Point);
        }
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