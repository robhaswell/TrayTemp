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
        Text = "TrayTemp Options";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(400, 240);
        
        var yPos = 20;
        const int leftMargin = 20;
        const int rowHeight = 30;
        
        // Start with Windows checkbox
        _startWithWindowsCheckBox = new CheckBox
        {
            Text = "Start TrayTemp when Windows starts",
            Location = new Point(leftMargin, yPos),
            AutoSize = true
        };
        Controls.Add(_startWithWindowsCheckBox);
        yPos += rowHeight;
        
        // Max temperature checkbox
        _useMaxTempCheckBox = new CheckBox
        {
            Text = "Show maximum temperature over interval",
            Location = new Point(leftMargin, yPos),
            AutoSize = true
        };
        _useMaxTempCheckBox.CheckedChanged += UseMaxTempCheckBox_CheckedChanged;
        Controls.Add(_useMaxTempCheckBox);
        yPos += rowHeight;
        
        // Interval selection
        _intervalLabel = new Label
        {
            Text = "Interval:",
            Location = new Point(leftMargin + 20, yPos + 4),
            AutoSize = true
        };
        Controls.Add(_intervalLabel);
        
        _intervalComboBox = new ComboBox
        {
            Location = new Point(leftMargin + 90, yPos),
            Size = new Size(120, 25),
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        _intervalComboBox.Items.AddRange(new object[] { "1 minute", "2 minutes", "5 minutes", "10 minutes" });
        Controls.Add(_intervalComboBox);
        yPos += rowHeight + 10;
        
        // GPU selection
        _gpuLabel = new Label
        {
            Text = "GPU:",
            Location = new Point(leftMargin, yPos + 4),
            AutoSize = true
        };
        Controls.Add(_gpuLabel);
        
        _gpuComboBox = new ComboBox
        {
            Location = new Point(leftMargin + 50, yPos),
            Size = new Size(300, 25),
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        
        if (_availableGpus.Count == 0)
        {
            _gpuComboBox.Items.Add("No GPU detected");
            _gpuComboBox.Enabled = false;
        }
        else
        {
            foreach (var gpu in _availableGpus)
            {
                _gpuComboBox.Items.Add(gpu.Name);
            }
        }
        Controls.Add(_gpuComboBox);
        yPos += rowHeight + 20;
        
        // Apply and Close buttons
        _applyButton = new Button
        {
            Text = "Apply",
            Location = new Point(ClientSize.Width - 180, yPos),
            Size = new Size(75, 28)
        };
        _applyButton.Click += ApplyButton_Click;
        Controls.Add(_applyButton);
        
        _closeButton = new Button
        {
            Text = "Close",
            Location = new Point(ClientSize.Width - 95, yPos),
            Size = new Size(75, 28)
        };
        _closeButton.Click += CloseButton_Click;
        Controls.Add(_closeButton);
        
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
        
        _startWithWindowsCheckBox.Checked = settings.StartWithWindows;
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
        
        // Set GPU selection
        if (_availableGpus.Count > 0)
        {
            var gpuIndex = Math.Clamp(settings.SelectedGpuIndex, 0, _availableGpus.Count - 1);
            _gpuComboBox.SelectedIndex = gpuIndex;
        }
        else
        {
            _gpuComboBox.SelectedIndex = 0;
        }
        
        UpdateIntervalEnabled();
        
        // Reset flag since we just loaded existing settings, not user changes
        _hasUnappliedChanges = false;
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
        SaveSettings();
        _hasUnappliedChanges = false;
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

    private void SaveSettings()
    {
        var settings = Settings.Instance;
        
        settings.StartWithWindows = _startWithWindowsCheckBox.Checked;
        settings.UseMaxTemperature = _useMaxTempCheckBox.Checked;
        
        settings.MaxTempIntervalMinutes = _intervalComboBox.SelectedIndex switch
        {
            0 => 1,
            1 => 2,
            2 => 5,
            3 => 10,
            _ => 1
        };
        
        if (_availableGpus.Count > 0)
        {
            settings.SelectedGpuIndex = _gpuComboBox.SelectedIndex;
        }
        
        settings.Save();
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }
}
