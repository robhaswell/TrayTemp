using System.Diagnostics;

namespace TrayTemp;

public class OptionsForm : Form
{
    private CheckBox _startWithWindowsCheckBox = null!;
    private CheckBox _useMaxTempCheckBox = null!;
    private ComboBox _intervalComboBox = null!;
    private Label _intervalLabel = null!;
    private Label _gpuLabel = null!;
    private ComboBox _gpuComboBox = null!;
    private Button _applyButton = null!;
    private Button _closeButton = null!;
    
    private readonly IReadOnlyList<GpuInfo> _availableGpus;
    private readonly List<(string Id, string Name)> _gpuChoices = [];
    private bool _startWithWindows;
    private bool _hasUnappliedChanges;
    
    public event EventHandler? SettingsChanged;

    public OptionsForm(IReadOnlyList<GpuInfo> availableGpus)
    {
        _availableGpus = availableGpus;
        InitializeComponents();
        LoadSettings();
    }

    private void InitializeComponents()
    {
        SuspendLayout();
        
        Text = "TrayTemp Options";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        
        // Sizes below are for 100% scaling; the form grows to fit its contents
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);
        
        var layout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            ColumnCount = 2
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        
        // Start with Windows checkbox
        _startWithWindowsCheckBox = new CheckBox
        {
            Text = "Start TrayTemp when Windows starts",
            AutoSize = true
        };
        layout.Controls.Add(_startWithWindowsCheckBox, 0, 0);
        layout.SetColumnSpan(_startWithWindowsCheckBox, 2);
        
        // Max temperature checkbox
        _useMaxTempCheckBox = new CheckBox
        {
            Text = "Show maximum temperature over interval",
            AutoSize = true
        };
        _useMaxTempCheckBox.CheckedChanged += UseMaxTempCheckBox_CheckedChanged;
        layout.Controls.Add(_useMaxTempCheckBox, 0, 1);
        layout.SetColumnSpan(_useMaxTempCheckBox, 2);
        
        // Interval selection
        _intervalLabel = new Label
        {
            Text = "Interval:",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(20, 3, 3, 3)
        };
        layout.Controls.Add(_intervalLabel, 0, 2);
        
        _intervalComboBox = new ComboBox
        {
            Width = 120,
            Anchor = AnchorStyles.Left,
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        _intervalComboBox.Items.AddRange(new object[] { "1 minute", "2 minutes", "5 minutes", "10 minutes" });
        layout.Controls.Add(_intervalComboBox, 1, 2);
        
        // GPU selection
        _gpuLabel = new Label
        {
            Text = "GPU:",
            AutoSize = true,
            Anchor = AnchorStyles.Left
        };
        layout.Controls.Add(_gpuLabel, 0, 3);
        
        _gpuComboBox = new ComboBox
        {
            Width = 280,
            Anchor = AnchorStyles.Left,
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        layout.Controls.Add(_gpuComboBox, 1, 3);
        
        // Apply and Close buttons
        _applyButton = new Button { Text = "Apply", AutoSize = true, MinimumSize = new Size(75, 28) };
        _applyButton.Click += ApplyButton_Click;
        
        _closeButton = new Button { Text = "Close", AutoSize = true, MinimumSize = new Size(75, 28) };
        _closeButton.Click += CloseButton_Click;
        
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 16, 0, 0),
            WrapContents = false
        };
        buttons.Controls.Add(_applyButton);
        buttons.Controls.Add(_closeButton);
        layout.Controls.Add(buttons, 0, 4);
        layout.SetColumnSpan(buttons, 2);
        
        Controls.Add(layout);
        ResumeLayout(performLayout: true);
        
        // Track changes on all controls
        _startWithWindowsCheckBox.CheckedChanged += OnSettingChanged;
        _useMaxTempCheckBox.CheckedChanged += OnSettingChanged;
        _intervalComboBox.SelectedIndexChanged += OnSettingChanged;
        _gpuComboBox.SelectedIndexChanged += OnSettingChanged;
    }
    
    private void OnSettingChanged(object? sender, EventArgs e)
    {
        _hasUnappliedChanges = true;
    }

    private void LoadSettings()
    {
        var settings = Settings.Instance;
        
        try
        {
            _startWithWindows = StartupTask.IsEnabled();
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"Could not read the startup task: {ex}");
            _startWithWindowsCheckBox.Enabled = false;
        }
        _startWithWindowsCheckBox.Checked = _startWithWindows;
        _useMaxTempCheckBox.Checked = settings.UseMaxTemperature;
        
        // Set interval combo box
        _intervalComboBox.SelectedIndex = settings.MaxTempIntervalMinutes switch
        {
            1 => 0,
            2 => 1,
            5 => 2,
            10 => 3,
            _ => 0
        };
        
        LoadGpus(settings);
        
        UpdateIntervalEnabled();
        
        // Reset flag since we just loaded existing settings, not user changes
        _hasUnappliedChanges = false;
    }

    private void LoadGpus(Settings settings)
    {
        _gpuChoices.Clear();
        _gpuChoices.AddRange(_availableGpus.Select(gpu => (gpu.Id, gpu.Name)));
        
        var selectedId = settings.SelectedGpuId ?? TemperatureMonitor.FindSelectedGpu(_availableGpus, settings)?.Id;
        var selectedIndex = _gpuChoices.FindIndex(gpu => gpu.Id == selectedId);
        
        foreach (var gpu in _gpuChoices)
        {
            _gpuComboBox.Items.Add(gpu.Name);
        }
        
        if (selectedId != null && selectedIndex < 0)
        {
            // Keep the choice, so that applying another setting does not lose it
            var name = settings.SelectedGpuName ?? selectedId;
            _gpuChoices.Add((selectedId, name));
            selectedIndex = _gpuComboBox.Items.Add($"{name} (not detected)");
        }
        
        if (_gpuChoices.Count == 0)
        {
            _gpuComboBox.Items.Add("No GPU detected");
            _gpuComboBox.Enabled = false;
            selectedIndex = 0;
        }
        
        _gpuComboBox.SelectedIndex = selectedIndex;
    }

    private void UseMaxTempCheckBox_CheckedChanged(object? sender, EventArgs e)
    {
        UpdateIntervalEnabled();
    }

    private void UpdateIntervalEnabled()
    {
        var enabled = _useMaxTempCheckBox.Checked;
        _intervalComboBox.Enabled = enabled;
        _intervalLabel.Enabled = enabled;
    }

    private void ApplyButton_Click(object? sender, EventArgs e)
    {
        _hasUnappliedChanges = !SaveSettings();
    }
    
    private void CloseButton_Click(object? sender, EventArgs e)
    {
        // OnFormClosing will handle the confirmation dialog
        Close();
    }
    
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Handle the X button and Alt+F4
        if (e.CloseReason == CloseReason.UserClosing && _hasUnappliedChanges)
        {
            var result = MessageBox.Show(
                "You have unapplied changes. Are you sure you want to close without applying?",
                "Unsaved Changes",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            
            if (result != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }
        }
        
        base.OnFormClosing(e);
    }

    /// <returns>Whether everything was saved.</returns>
    private bool SaveSettings()
    {
        var settings = Settings.Instance;
        
        settings.UseMaxTemperature = _useMaxTempCheckBox.Checked;
        
        settings.MaxTempIntervalMinutes = _intervalComboBox.SelectedIndex switch
        {
            0 => 1,
            1 => 2,
            2 => 5,
            3 => 10,
            _ => 1
        };
        
        if (_gpuChoices.Count > 0)
        {
            (settings.SelectedGpuId, settings.SelectedGpuName) = _gpuChoices[_gpuComboBox.SelectedIndex];
        }
        
        var saved = TrySave("Your settings could not be saved, so they will be lost when TrayTemp exits.", settings.Save);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
        
        var startWithWindows = _startWithWindowsCheckBox.Checked;
        if (startWithWindows != _startWithWindows)
        {
            if (TrySave("The startup setting could not be changed.", startWithWindows ? StartupTask.Enable : StartupTask.Disable))
            {
                _startWithWindows = startWithWindows;
            }
            else
            {
                _startWithWindowsCheckBox.Checked = _startWithWindows;
                saved = false;
            }
        }
        
        return saved;
    }

    private bool TrySave(string failureMessage, Action save)
    {
        try
        {
            save();
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"{failureMessage}\n\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }
}
