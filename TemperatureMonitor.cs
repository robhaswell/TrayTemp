using System.Diagnostics;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace TrayTemp;

public class TemperatureMonitor : IDisposable
{
    private readonly Computer _computer;
    private ISensor? _cpuTempSensor;
    private ISensor? _gpuTempSensor;
    
    private IReadOnlyList<GpuInfo> _availableGpus = [];
    
    // Hardware can appear after TrayTemp starts (a slow graphics driver at logon, for example), so
    // keep looking for missing sensors for a while after starting, resuming from sleep or a display change
    private static readonly TimeSpan DetectionInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DetectionPeriod = TimeSpan.FromMinutes(5);
    private long _lastDetection;
    private long _detectionPeriodStart;
    private volatile bool _hardwareMayHaveChanged;
    
    private readonly Queue<(DateTime Time, float Temp)> _cpuReadings = new();
    private readonly Queue<(DateTime Time, float Temp)> _gpuReadings = new();
    
    private bool _disposed;

    public IReadOnlyList<GpuInfo> AvailableGpus => _availableGpus;

    public TemperatureMonitor()
    {
        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true
        };
        
        _computer.Open();
        FindSensors();
        _detectionPeriodStart = Stopwatch.GetTimestamp();
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) _hardwareMayHaveChanged = true;
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => _hardwareMayHaveChanged = true;

    /// <summary>
    /// Looks for hardware again if a sensor is missing. Call regularly; it limits its own rate.
    /// </summary>
    public void DetectMissingSensors()
    {
        if (_hardwareMayHaveChanged)
        {
            _hardwareMayHaveChanged = false;
            _detectionPeriodStart = Stopwatch.GetTimestamp();
        }
        
        if (_cpuTempSensor != null && _gpuTempSensor != null) return;
        if (Stopwatch.GetElapsedTime(_detectionPeriodStart) > DetectionPeriod) return;
        if (Stopwatch.GetElapsedTime(_lastDetection) < DetectionInterval) return;
        
        try
        {
            _computer.Reset();
        }
        finally
        {
            // Reset invalidates every sensor, even if it fails part way
            FindSensors();
        }
    }

    private void FindSensors()
    {
        _lastDetection = Stopwatch.GetTimestamp();
        _cpuTempSensor = null;
        var gpus = new List<GpuInfo>();
        
        foreach (var hardware in _computer.Hardware)
        {
            try
            {
                hardware.Update();
                
                if (hardware.HardwareType == HardwareType.Cpu)
                {
                    FindCpuSensor(hardware);
                }
                else if (hardware.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
                {
                    // Collect all GPUs
                    var gpuSensor = FindGpuTempSensor(hardware);
                    if (gpuSensor != null)
                    {
                        gpus.Add(new GpuInfo(hardware.Identifier.ToString(), hardware.Name, gpuSensor));
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"Could not read {hardware.Name}: {ex}");
            }
        }
        
        _availableGpus = gpus;
        SelectGpu();
    }
    
    /// <summary>Selects the GPU chosen in the settings.</summary>
    public void SelectGpu()
    {
        _gpuTempSensor = FindSelectedGpu(_availableGpus, Settings.Instance)?.TempSensor;
    }
    
    /// <summary>
    /// Finds the GPU chosen in the settings. Returns null if it is not present, rather than
    /// showing a different GPU's temperature as if it were the chosen one.
    /// </summary>
    internal static GpuInfo? FindSelectedGpu(IReadOnlyList<GpuInfo> gpus, Settings settings)
    {
        if (settings.SelectedGpuId != null)
        {
            return gpus.FirstOrDefault(gpu => gpu.Id == settings.SelectedGpuId);
        }
        
        return gpus.Count == 0 ? null : gpus[Math.Clamp(settings.SelectedGpuIndex, 0, gpus.Count - 1)];
    }
    
    private static ISensor? FindGpuTempSensor(IHardware hardware)
    {
        // Prefer "GPU Core" temperature
        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.SensorType == SensorType.Temperature)
            {
                if (sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase) ||
                    sensor.Name.Contains("GPU", StringComparison.OrdinalIgnoreCase))
                {
                    return sensor;
                }
            }
        }
        
        // Fallback: use first temperature sensor
        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.SensorType == SensorType.Temperature)
            {
                return sensor;
            }
        }
        
        return null;
    }

    private void FindCpuSensor(IHardware hardware)
    {
        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.SensorType != SensorType.Temperature) continue;
            
            // Prefer "Tdie" for AMD Ryzen, "CPU Package" for Intel
            var name = sensor.Name;
            if (name.Contains("Tdie", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("CPU Package", StringComparison.OrdinalIgnoreCase))
            {
                _cpuTempSensor = sensor;
                return;
            }
        }
        
        // Fallback: use first temperature sensor found
        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.SensorType == SensorType.Temperature)
            {
                _cpuTempSensor = sensor;
                return;
            }
        }
        
        // Check subhardware (some CPUs have nested sensors)
        foreach (var subHardware in hardware.SubHardware)
        {
            subHardware.Update();
            foreach (var sensor in subHardware.Sensors)
            {
                if (sensor.SensorType != SensorType.Temperature) continue;
                
                var name = sensor.Name;
                if (name.Contains("Tdie", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("CPU Package", StringComparison.OrdinalIgnoreCase))
                {
                    _cpuTempSensor = sensor;
                    return;
                }
            }
        }
        
        // Final fallback: use first temperature sensor found in any subhardware
        foreach (var subHardware in hardware.SubHardware)
        {
            foreach (var sensor in subHardware.Sensors)
            {
                if (sensor.SensorType == SensorType.Temperature)
                {
                    _cpuTempSensor = sensor;
                    return;
                }
            }
        }
    }

    public float? GetCpuTemperature()
    {
        var temperature = GetTemperature(_cpuTempSensor, _cpuReadings);
        
        // Without its driver, LibreHardwareMonitor reports a value calculated from 0 on AMD CPUs
        return temperature > 0 ? temperature : null;
    }

    public float? GetGpuTemperature() => GetTemperature(_gpuTempSensor, _gpuReadings);

    private static float? GetTemperature(ISensor? sensor, Queue<(DateTime Time, float Temp)> readings)
    {
        if (sensor == null) return null;
        
        // Update the hardware to get fresh readings
        sensor.Hardware.Update();
        
        var currentTemp = sensor.Value;
        if (!currentTemp.HasValue || float.IsNaN(currentTemp.Value)) return null;
        
        var settings = Settings.Instance;
        
        // Record reading for max temperature tracking
        readings.Enqueue((DateTime.UtcNow, currentTemp.Value));
        PruneReadings(readings, settings.MaxTempIntervalMinutes);
        
        return settings.UseMaxTemperature ? readings.Max(r => r.Temp) : currentTemp.Value;
    }

    private static void PruneReadings(Queue<(DateTime Time, float Temp)> readings, int intervalMinutes)
    {
        var cutoff = DateTime.UtcNow.AddMinutes(-intervalMinutes);
        while (readings.Count > 0 && readings.Peek().Time < cutoff)
        {
            readings.Dequeue();
        }
    }

    public void ClearReadings()
    {
        _cpuReadings.Clear();
        _gpuReadings.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        
        _computer.Close();
        GC.SuppressFinalize(this);
    }
}

public class GpuInfo
{
    /// <summary>Hardware identifier, which does not depend on which other GPUs are present.</summary>
    public string Id { get; }
    public string Name { get; }
    public ISensor TempSensor { get; }
    
    public GpuInfo(string id, string name, ISensor tempSensor)
    {
        Id = id;
        Name = name;
        TempSensor = tempSensor;
    }
    
    public override string ToString() => Name;
}


