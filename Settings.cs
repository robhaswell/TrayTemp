using System.Diagnostics;
using System.Text.Json;

namespace TrayTemp;

public class Settings
{
    private static readonly string AppDataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TrayTemp");
    
    private static readonly string SettingsFile = Path.Combine(AppDataFolder, "settings.json");

    public bool UseMaxTemperature { get; set; } = false;
    public int MaxTempIntervalMinutes { get; set; } = 1;
    
    /// <summary>Hardware identifier of the chosen GPU, or null if none has been chosen.</summary>
    public string? SelectedGpuId { get; set; }
    
    /// <summary>Name of the chosen GPU, to show in Options while it is not connected.</summary>
    public string? SelectedGpuName { get; set; }
    
    /// <summary>
    /// List position of the chosen GPU, as saved by earlier versions.
    /// Only used while <see cref="SelectedGpuId"/> is null.
    /// </summary>
    public int SelectedGpuIndex { get; set; } = 0;

    private static Settings? _instance;
    public static Settings Instance => _instance ??= Load(SettingsFile);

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

    /// <summary>
    /// Loads settings, falling back to defaults. Never writes to the settings file, so a file that
    /// is only temporarily unreadable is not lost.
    /// </summary>
    internal static Settings Load(string path)
    {
        const int attempts = 5;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new Settings();
                settings.Validate();
                return settings;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return new Settings();
            }
            catch (JsonException ex)
            {
                Trace.WriteLine($"Settings file is corrupt: {ex}");
                BackUpCorruptFile(path);
                return new Settings();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Backup or antivirus software may hold the file briefly
                if (attempt == attempts)
                {
                    Trace.WriteLine($"Could not read settings: {ex}");
                    return new Settings();
                }
                Thread.Sleep(100);
            }
        }
    }

    private static void BackUpCorruptFile(string path)
    {
        try
        {
            File.Copy(path, path + ".bad", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"Could not back up settings: {ex}");
        }
    }

    /// <exception cref="IOException">The file could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The file could not be written.</exception>
    public void Save() => Save(SettingsFile);

    internal void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        
        // Replace the file in one step, so an interrupted write cannot truncate it
        var tempPath = path + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, path, overwrite: true);
    }
}
