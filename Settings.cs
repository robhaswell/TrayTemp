using System.Text.Json;
using Microsoft.Win32;

namespace TrayTemp;

public class Settings
{
    private static readonly string AppDataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TrayTemp");
    
    private static readonly string SettingsFile = Path.Combine(AppDataFolder, "settings.json");
    private const string StartupRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupValueName = "TrayTemp";

    public bool StartWithWindows { get; set; } = true;
    public bool UseMaxTemperature { get; set; } = false;
    public int MaxTempIntervalMinutes { get; set; } = 1;
    public int SelectedGpuIndex { get; set; } = 0;

    private static Settings? _instance;
    public static Settings Instance => _instance ??= Load();

    // Valid interval values in minutes
    private static readonly int[] ValidIntervals = { 1, 2, 5, 10 };

    // Public parameterless constructor required for JSON deserialization
    public Settings() { }

    /// <summary>
    /// Validates and corrects settings values to ensure they are within valid ranges.
    /// </summary>
    private void Validate()
    {
        // Ensure MaxTempIntervalMinutes is one of the valid values
        if (!ValidIntervals.Contains(MaxTempIntervalMinutes))
        {
            MaxTempIntervalMinutes = 1; // Default to 1 minute
        }

        // Ensure SelectedGpuIndex is non-negative (upper bound checked at runtime)
        if (SelectedGpuIndex < 0)
        {
            SelectedGpuIndex = 0;
        }
    }

    public static Settings Load()
    {
        try
        {
            if (File.Exists(SettingsFile))
            {
                var json = File.ReadAllText(SettingsFile);
                var settings = JsonSerializer.Deserialize<Settings>(json);
                if (settings != null)
                {
                    settings.Validate();
                    _instance = settings;
                    return settings;
                }
            }
        }
        catch
        {
            // If loading fails, return default settings
        }

        var defaultSettings = new Settings();
        _instance = defaultSettings;
        defaultSettings.Save();
        defaultSettings.ApplyStartupSetting();
        return defaultSettings;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppDataFolder);
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsFile, json);
            ApplyStartupSetting();
        }
        catch
        {
            // Silently fail if we can't save settings
        }
    }

    public void ApplyStartupSetting()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRegistryKey, writable: true);
            if (key == null) return;

            if (StartWithWindows)
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exePath))
                {
                    key.SetValue(StartupValueName, $"\"{exePath}\"");
                }
            }
            else
            {
                key.DeleteValue(StartupValueName, throwOnMissingValue: false);
            }
        }
        catch
        {
            // Silently fail if we can't modify registry
        }
    }
}
