using FocusGuard.Models;

namespace FocusGuard;

/// <summary>
/// Dialog for adding/editing tasks
/// </summary>
public class TaskDialog : Form
{
    private readonly TextBox _nameTextBox;
    private readonly TextBox _descriptionTextBox;
    private readonly ComboBox _priorityComboBox;
    private readonly ComboBox _statusComboBox;
    private readonly DateTimePicker _targetTimePicker;
    private readonly CheckBox _hasTargetTimeCheckBox;
    private readonly Button _saveButton;
    private readonly Button _cancelButton;

    public string TaskName
    {
        get => _nameTextBox.Text;
        set => _nameTextBox.Text = value;
    }

    public string TaskDescription
    {
        get => _descriptionTextBox.Text;
        set => _descriptionTextBox.Text = value;
    }

    public Priority TaskPriority
    {
        get => (Priority)_priorityComboBox.SelectedIndex;
        set => _priorityComboBox.SelectedIndex = (int)value;
    }

    public TaskProgressStatus TaskStatus
    {
        get => (TaskProgressStatus)_statusComboBox.SelectedIndex;
        set => _statusComboBox.SelectedIndex = (int)value;
    }

    public DateTime? TargetTime
    {
        get => _hasTargetTimeCheckBox.Checked ? _targetTimePicker.Value : null;
        set
        {
            if (value.HasValue)
            {
                _hasTargetTimeCheckBox.Checked = true;
                _targetTimePicker.Value = value.Value;
            }
            else
            {
                _hasTargetTimeCheckBox.Checked = false;
            }
        }
    }

    public TaskDialog()
    {
        Text = "Task Details";
        Size = new Size(400, 320);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20) };

        // Name
        var nameLabel = new Label { Text = "Task Name:", Left = 0, Top = 0, Width = 100 };
        _nameTextBox = new TextBox { Left = 110, Top = -3, Width = 220 };
        
        // Description
        var descLabel = new Label { Text = "Description:", Left = 0, Top = 30, Width = 100 };
        _descriptionTextBox = new TextBox { Left = 110, Top = 27, Width = 220, Height = 60, Multiline = true };

        // Priority
        var priorityLabel = new Label { Text = "Priority:", Left = 0, Top = 100, Width = 100 };
        _priorityComboBox = new ComboBox 
        { 
            Left = 110, 
            Top = 97, 
            Width = 150, 
            DropDownStyle = ComboBoxStyle.DropDownList 
        };
        _priorityComboBox.Items.AddRange(new object[] { "Low", "Medium", "High", "Critical" });
        _priorityComboBox.SelectedIndex = 1; // Medium

        // Status
        var statusLabel = new Label { Text = "Status:", Left = 0, Top = 130, Width = 100 };
        _statusComboBox = new ComboBox 
        { 
            Left = 110, 
            Top = 127, 
            Width = 150, 
            DropDownStyle = ComboBoxStyle.DropDownList 
        };
        _statusComboBox.Items.AddRange(new object[] { "Not Started", "In Progress", "Completed" });
        _statusComboBox.SelectedIndex = 0;

        // Target Time
        _hasTargetTimeCheckBox = new CheckBox 
        { 
            Text = "Target Completion Time:", 
            Left = 0, 
            Top = 160, 
            Width = 200 
        };
        _hasTargetTimeCheckBox.CheckedChanged += (s, e) => _targetTimePicker.Enabled = _hasTargetTimeCheckBox.Checked;

        _targetTimePicker = new DateTimePicker 
        { 
            Left = 110, 
            Top = 187, 
            Width = 220, 
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "yyyy-MM-dd HH:mm",
            Enabled = false
        };
        _targetTimePicker.Value = DateTime.Now.AddHours(1);

        // Buttons
        _saveButton = new Button { Text = "Save", Left = 140, Top = 230, Width = 80, DialogResult = DialogResult.OK };
        _cancelButton = new Button { Text = "Cancel", Left = 230, Top = 230, Width = 80, DialogResult = DialogResult.Cancel };

        panel.Controls.AddRange(new Control[] {
            nameLabel, _nameTextBox,
            descLabel, _descriptionTextBox,
            priorityLabel, _priorityComboBox,
            statusLabel, _statusComboBox,
            _hasTargetTimeCheckBox, _targetTimePicker,
            _saveButton, _cancelButton
        });

        Controls.Add(panel);

        AcceptButton = _saveButton;
        CancelButton = _cancelButton;
    }
}
