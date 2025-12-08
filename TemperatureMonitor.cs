using LibreHardwareMonitor.Hardware;

namespace TrayTemp;

public class TemperatureMonitor : IDisposable
{
    private readonly Computer _computer;
    private ISensor? _cpuTempSensor;
    private ISensor? _gpuTempSensor;
    
    private readonly List<GpuInfo> _availableGpus = new();
    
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
    }

    private void FindSensors()
    {
        _availableGpus.Clear();
        
        foreach (var hardware in _computer.Hardware)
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
                    _availableGpus.Add(new GpuInfo(hardware.Name, gpuSensor));
                }
            }
        }
        
        // Select the GPU based on settings
        SelectGpu(Settings.Instance.SelectedGpuIndex);
    }
    
    public void SelectGpu(int index)
    {
        if (_availableGpus.Count == 0)
        {
            _gpuTempSensor = null;
            return;
        }
        
        // Clamp index to valid range
        var validIndex = Math.Clamp(index, 0, _availableGpus.Count - 1);
        _gpuTempSensor = _availableGpus[validIndex].TempSensor;
        
        // Clear GPU readings when switching GPUs
        _gpuReadings.Clear();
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
        if (_cpuTempSensor == null) return null;
        
        // Update the hardware to get fresh readings
        _cpuTempSensor.Hardware.Update();
        
        var currentTemp = _cpuTempSensor.Value;
        if (!currentTemp.HasValue) return null;
        
        var settings = Settings.Instance;
        
        // Record reading for max temperature tracking
        var now = DateTime.UtcNow;
        _cpuReadings.Enqueue((now, currentTemp.Value));
        PruneReadings(_cpuReadings, settings.MaxTempIntervalMinutes);
        
        if (settings.UseMaxTemperature && _cpuReadings.Count > 0)
        {
            return _cpuReadings.Max(r => r.Temp);
        }
        
        return currentTemp.Value;
    }

    public float? GetGpuTemperature()
    {
        if (_gpuTempSensor == null) return null;
        
        // Update the hardware to get fresh readings
        _gpuTempSensor.Hardware.Update();
        
        var currentTemp = _gpuTempSensor.Value;
        if (!currentTemp.HasValue) return null;
        
        var settings = Settings.Instance;
        
        // Record reading for max temperature tracking
        var now = DateTime.UtcNow;
        _gpuReadings.Enqueue((now, currentTemp.Value));
        PruneReadings(_gpuReadings, settings.MaxTempIntervalMinutes);
        
        if (settings.UseMaxTemperature && _gpuReadings.Count > 0)
        {
            return _gpuReadings.Max(r => r.Temp);
        }
        
        return currentTemp.Value;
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
        
        _computer.Close();
        GC.SuppressFinalize(this);
    }
}

public class GpuInfo
{
    public string Name { get; }
    public ISensor TempSensor { get; }
    
    public GpuInfo(string name, ISensor tempSensor)
    {
        Name = name;
        TempSensor = tempSensor;
    }
    
    public override string ToString() => Name;
}


