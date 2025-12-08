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
            // Get temperatures
            var cpuTemp = _tempMonitor.GetCpuTemperature();
            var gpuTemp = _tempMonitor.GetGpuTemperature();
            
            // Dispose old icons
            var oldCpuIcon = _currentCpuIcon;
            var oldGpuIcon = _currentGpuIcon;
            
            // Create new icons
            _currentCpuIcon = IconRenderer.CreateTemperatureIcon(cpuTemp);
            _currentGpuIcon = IconRenderer.CreateTemperatureIcon(gpuTemp);
            
            // Update notify icons
            _cpuIcon.Icon = _currentCpuIcon;
            _gpuIcon.Icon = _currentGpuIcon;
            
            // Update tooltips with current values
            _cpuIcon.Text = cpuTemp.HasValue 
                ? $"CPU Temperature: {cpuTemp.Value:F0}°C" 
                : "CPU Temperature: N/A";
            _gpuIcon.Text = gpuTemp.HasValue 
                ? $"GPU Temperature: {gpuTemp.Value:F0}°C" 
                : "GPU Temperature: N/A";
            
            // Dispose old icons after setting new ones
            oldCpuIcon?.Dispose();
            oldGpuIcon?.Dispose();
        }
        catch
        {
            // Silently handle errors during update
        }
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
        _tempMonitor.SelectGpu(Settings.Instance.SelectedGpuIndex);
        
        // Clear temperature readings when settings change (in case interval changed)
        _tempMonitor.ClearReadings();
        
        // Force immediate update with new settings
        UpdateIcons();
    }

    private void QuitItem_Click(object? sender, EventArgs e)
    {
        ExitApplication();
    }

    private void ExitApplication()
    {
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

