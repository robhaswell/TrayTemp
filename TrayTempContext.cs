using System.Diagnostics;
using LibreHardwareMonitor.PawnIo;

namespace TrayTemp;

public class TrayTempContext : ApplicationContext
{
    private readonly NotifyIcon _cpuIcon;
    private readonly NotifyIcon _gpuIcon;
    private readonly ContextMenuStrip _contextMenu;
    private readonly System.Windows.Forms.Timer _updateTimer;
    private readonly TemperatureMonitor _tempMonitor;
    
    private OptionsForm? _optionsForm;
    private Icon? _currentCpuIcon;
    private Icon? _currentGpuIcon;
    private bool _exited;

    public TrayTempContext()
    {
        // Initialize temperature monitor
        _tempMonitor = new TemperatureMonitor();
        
        // Create context menu (shared between both icons)
        _contextMenu = CreateContextMenu();
        
        // Create CPU tray icon
        _cpuIcon = new NotifyIcon
        {
            Visible = true,
            ContextMenuStrip = _contextMenu,
            Text = "CPU Temperature"
        };
        
        // Create GPU tray icon
        _gpuIcon = new NotifyIcon
        {
            Visible = true,
            ContextMenuStrip = _contextMenu,
            Text = "GPU Temperature"
        };
        
        // Set initial icons
        UpdateIcons();
        
        // Set up update timer (1 second interval)
        _updateTimer = new System.Windows.Forms.Timer
        {
            Interval = 1000
        };
        _updateTimer.Tick += UpdateTimer_Tick;
        _updateTimer.Start();
    }

    private ContextMenuStrip CreateContextMenu()
    {
        var menu = new ContextMenuStrip();
        
        var optionsItem = new ToolStripMenuItem("Options");
        optionsItem.Click += OptionsItem_Click;
        menu.Items.Add(optionsItem);
        
        menu.Items.Add(new ToolStripSeparator());
        
        var quitItem = new ToolStripMenuItem("Quit");
        quitItem.Click += QuitItem_Click;
        menu.Items.Add(quitItem);
        
        return menu;
    }

    private void UpdateTimer_Tick(object? sender, EventArgs e)
    {
        UpdateIcons();
    }

    private void UpdateIcons()
    {
        try
        {
            _tempMonitor.DetectMissingSensors();
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"Could not detect sensors: {ex}");
        }
        
        // Handled separately, so that a problem with one does not affect the other
        UpdateIcon(_cpuIcon, ref _currentCpuIcon, "CPU", _tempMonitor.GetCpuTemperature,
            PawnIo.IsInstalled ? "" : " (PawnIO driver not installed)");
        UpdateIcon(_gpuIcon, ref _currentGpuIcon, "GPU", _tempMonitor.GetGpuTemperature);
    }

    private static void UpdateIcon(NotifyIcon notifyIcon, ref Icon? currentIcon, string name, Func<float?> readTemperature, string unavailableHint = "")
    {
        // A failed reading shows as "--", never as the previous temperature
        float? temperature = null;
        try
        {
            temperature = readTemperature();
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"Could not read {name} temperature: {ex}");
        }
        
        Icon? newIcon = null;
        try
        {
            newIcon = IconRenderer.CreateTemperatureIcon(temperature);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"Could not draw {name} icon: {ex}");
        }
        
        // NotifyIcon is invisible without an icon, which would leave no way to quit
        notifyIcon.Icon = newIcon ?? SystemIcons.Warning;
        notifyIcon.Text = temperature.HasValue
            ? $"{name} Temperature: {temperature.Value:F0}°C"
            : $"{name} Temperature: N/A{unavailableHint}";
        
        // Dispose old icon after setting the new one
        currentIcon?.Dispose();
        currentIcon = newIcon;
    }

    private void OptionsItem_Click(object? sender, EventArgs e)
    {
        // Only allow one options form at a time
        if (_optionsForm != null && !_optionsForm.IsDisposed)
        {
            _optionsForm.BringToFront();
            _optionsForm.Focus();
            return;
        }
        
        _optionsForm = new OptionsForm(_tempMonitor.AvailableGpus);
        _optionsForm.SettingsChanged += OptionsForm_SettingsChanged;
        _optionsForm.FormClosed += (s, args) =>
        {
            _optionsForm?.Dispose();
            _optionsForm = null;
        };
        _optionsForm.Show();
    }

    private void OptionsForm_SettingsChanged(object? sender, EventArgs e)
    {
        // Update GPU selection
        _tempMonitor.SelectGpu();
        
        // Clear temperature readings when settings change (in case interval changed)
        _tempMonitor.ClearReadings();
        
        // Force immediate update with new settings
        UpdateIcons();
    }

    private void QuitItem_Click(object? sender, EventArgs e)
    {
        ExitApplication();
    }

    public void ExitApplication()
    {
        if (_exited) return;
        _exited = true;
        
        _updateTimer.Stop();
        _updateTimer.Dispose();
        
        _cpuIcon.Visible = false;
        _gpuIcon.Visible = false;
        
        _cpuIcon.Dispose();
        _gpuIcon.Dispose();
        
        _currentCpuIcon?.Dispose();
        _currentGpuIcon?.Dispose();
        
        _contextMenu.Dispose();
        _tempMonitor.Dispose();
        
        _optionsForm?.Close();
        _optionsForm?.Dispose();
        
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ExitApplication();
        }
        base.Dispose(disposing);
    }
}

