using FocusGuard.Models;
using FocusGuard.Modules.Configuration;
using FocusGuard.Modules.Overlay;
using FocusGuard.Modules.Tasks;
using FocusGuard.Modules.Timing;

namespace FocusGuard;

/// <summary>
/// Main application window with Tasks and Settings tabs
/// </summary>
public partial class MainForm : Form
{
    private readonly ITaskManager _taskManager;
    private readonly IConfigurationManager _configurationManager;
    private readonly ITimingEngine _timingEngine;
    private readonly IOverlayManager _overlayManager;
    private readonly TabControl _tabControl;
    private readonly ListView _taskListView;
    private readonly ComboBox _intervalComboBox;
    private readonly NumericUpDown _customIntervalInput;
    private readonly CheckBox _useCustomIntervalCheckBox;
    private readonly CheckBox _soundCheckBox;
    private readonly CheckBox _startupCheckBox;
    private readonly Button _saveSettingsButton;
    private readonly Button _testInterruptionButton;
    private readonly Button _addTaskButton;
    private readonly Button _editTaskButton;
    private readonly Button _deleteTaskButton;
    private readonly Button _refreshButton;
    private readonly Label _countdownLabel;
    private readonly System.Windows.Forms.Timer _countdownTimer;

    public MainForm(ITaskManager taskManager, IConfigurationManager configurationManager, ITimingEngine timingEngine, IOverlayManager overlayManager)
    {
        _taskManager = taskManager;
        _configurationManager = configurationManager;
        _timingEngine = timingEngine;
        _overlayManager = overlayManager;

        // Form setup
        Text = "FocusGuard";
        Size = new Size(600, 500);
        MinimumSize = new Size(400, 300);
        StartPosition = FormStartPosition.CenterScreen;
        FormClosing += MainForm_FormClosing;
        Shown += MainForm_Shown;

        // Create tab control
        _tabControl = new TabControl
        {
            Dock = DockStyle.Fill
        };

        // Create Tasks tab
        var tasksTab = new TabPage("Tasks");
        var tasksPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10) };

        // Task list
        _taskListView = new ListView
        {
            Dock = DockStyle.Top,
            Height = 300,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true
        };
        _taskListView.Columns.Add("ID", 40);
        _taskListView.Columns.Add("Task Name", 200);
        _taskListView.Columns.Add("Priority", 80);
        _taskListView.Columns.Add("Progress", 80);
        _taskListView.Columns.Add("Status", 100);
        _taskListView.Columns.Add("Target Time", 120);
        _taskListView.DoubleClick += TaskListView_DoubleClick;

        // Buttons panel
        var buttonsPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 40,
            Padding = new Padding(0, 5, 0, 0)
        };

        _addTaskButton = new Button { Text = "Add Task", Left = 0, Width = 80 };
        _addTaskButton.Click += AddTaskButton_Click;

        _editTaskButton = new Button { Text = "Edit", Left = 90, Width = 70 };
        _editTaskButton.Click += EditTaskButton_Click;

        _deleteTaskButton = new Button { Text = "Delete", Left = 170, Width = 70 };
        _deleteTaskButton.Click += DeleteTaskButton_Click;

        _refreshButton = new Button { Text = "Refresh", Left = 250, Width = 70 };
        _refreshButton.Click += async (s, e) => await LoadTasksAsync();

        buttonsPanel.Controls.AddRange(new Control[] { _addTaskButton, _editTaskButton, _deleteTaskButton, _refreshButton });

        tasksPanel.Controls.Add(buttonsPanel);
        tasksPanel.Controls.Add(_taskListView);
        tasksTab.Controls.Add(tasksPanel);

        // Create Settings tab
        var settingsTab = new TabPage("Settings");
        var settingsPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20) };

        // Interval setting
        var intervalLabel = new Label
        {
            Text = "Interruption Interval:",
            Left = 0,
            Top = 20,
            Width = 150
        };

        _intervalComboBox = new ComboBox
        {
            Left = 160,
            Top = 17,
            Width = 150,
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        _intervalComboBox.Items.AddRange(new object[] {
            "1 minute (testing)",
            "5 minutes",
            "15 minutes",
            "30 minutes (default)",
            "1 hour",
            "2 hours"
        });

        var intervalHint = new Label
        {
            Text = "How often FocusGuard interrupts you to check on tasks",
            Left = 160,
            Top = 45,
            Width = 300,
            ForeColor = SystemColors.GrayText
        };

        // Custom interval section
        _useCustomIntervalCheckBox = new CheckBox
        {
            Text = "Use custom time:",
            Left = 0,
            Top = 75,
            Width = 130
        };

        _customIntervalInput = new NumericUpDown
        {
            Left = 140,
            Top = 72,
            Width = 70,
            Minimum = 1,
            Maximum = 1440, // Max 24 hours in minutes
            Value = 30,
            Enabled = false
        };

        var customIntervalLabel = new Label
        {
            Text = "minutes",
            Left = 220,
            Top = 75,
            Width = 60,
            ForeColor = SystemColors.GrayText
        };

        _useCustomIntervalCheckBox.CheckedChanged += (s, e) =>
        {
            _customIntervalInput.Enabled = _useCustomIntervalCheckBox.Checked;
            _intervalComboBox.Enabled = !_useCustomIntervalCheckBox.Checked;
        };

        // Sound setting
        _soundCheckBox = new CheckBox
        {
            Text = "Play sound on interruption",
            Left = 0,
            Top = 110,
            Width = 200
        };

        // Startup setting
        _startupCheckBox = new CheckBox
        {
            Text = "Start FocusGuard when Windows starts",
            Left = 0,
            Top = 140,
            Width = 250
        };

        // Save button
        _saveSettingsButton = new Button
        {
            Text = "Save Settings",
            Left = 0,
            Top = 180,
            Width = 100
        };
        _saveSettingsButton.Click += SaveSettingsButton_Click;

        // Test interruption button
        _testInterruptionButton = new Button
        {
            Text = "Test Interruption",
            Left = 120,
            Top = 180,
            Width = 120,
            BackColor = Color.FromArgb(0, 122, 204),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
        _testInterruptionButton.FlatAppearance.BorderSize = 0;
        _testInterruptionButton.Click += TestInterruptionButton_Click;

        var testHint = new Label
        {
            Text = "Trigger an immediate test interruption",
            Left = 0,
            Top = 210,
            Width = 300,
            ForeColor = SystemColors.GrayText
        };

        // Exit button
        var exitButton = new Button
        {
            Text = "Exit Application",
            Left = 0,
            Top = 250,
            Width = 120,
            BackColor = Color.FromArgb(192, 0, 0),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
        exitButton.FlatAppearance.BorderSize = 0;
        exitButton.Click += (s, e) =>
        {
            var result = MessageBox.Show(
                "Are you sure you want to exit FocusGuard?\n\nThe application will close completely and won't interrupt you until you start it again.",
                "Exit FocusGuard",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            
            if (result == DialogResult.Yes)
            {
                Application.Exit();
            }
        };

        settingsPanel.Controls.AddRange(new Control[] {
            intervalLabel, _intervalComboBox, intervalHint,
            _useCustomIntervalCheckBox, _customIntervalInput, customIntervalLabel,
            _soundCheckBox, _startupCheckBox, _saveSettingsButton,
            _testInterruptionButton, testHint, exitButton
        });
        settingsTab.Controls.Add(settingsPanel);

        // Add tabs
        _tabControl.TabPages.Add(tasksTab);
        _tabControl.TabPages.Add(settingsTab);
        
        // Countdown label at bottom
        _countdownLabel = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 30,
            Text = "⏱ Next interruption in: --:--",
            Font = new Font("Segoe UI", 10, FontStyle.Bold),
            ForeColor = Color.FromArgb(0, 122, 204),
            BackColor = Color.FromArgb(37, 37, 38),
            TextAlign = ContentAlignment.MiddleCenter
        };
        
        Controls.Add(_countdownLabel);
        Controls.Add(_tabControl);

        // Start countdown timer
        _countdownTimer = new System.Windows.Forms.Timer();
        _countdownTimer.Interval = 1000; // Update every second
        _countdownTimer.Tick += CountdownTimer_Tick;
        _countdownTimer.Start();
    }

    private void MainForm_Shown(object? sender, EventArgs e)
    {
        // Load data when form is shown
        _ = LoadDataAsync();
    }

    private async Task LoadDataAsync()
    {
        await LoadTasksAsync();
        LoadSettings();
    }

    private async Task LoadTasksAsync()
    {
        try
        {
            var tasks = await _taskManager.GetTasksAsync();
            
            // Direct update since we're on the UI thread after await
            _taskListView.Items.Clear();
            foreach (var task in tasks)
            {
                var item = new ListViewItem(task.Id.ToString());
                item.SubItems.Add(task.Name);
                item.SubItems.Add(task.Priority.ToString());
                item.SubItems.Add($"{task.ProgressPercentage}%");
                item.SubItems.Add(task.CurrentStatus.ToString());
                item.SubItems.Add(task.TargetCompletionTime?.ToString("g") ?? "None");
                item.Tag = task;
                _taskListView.Items.Add(item);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error loading tasks: {ex.Message}", "Error", 
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void LoadSettings()
    {
        var config = _configurationManager.Current;
        
        // Set interval combo box or custom interval
        var intervalSeconds = config.IntervalSeconds;
        
        // Check if it matches a preset
        var presetText = intervalSeconds switch
        {
            60 => "1 minute (testing)",
            300 => "5 minutes",
            900 => "15 minutes",
            1800 => "30 minutes (default)",
            3600 => "1 hour",
            7200 => "2 hours",
            _ => null
        };
        
        if (presetText != null)
        {
            _intervalComboBox.SelectedItem = presetText;
            _useCustomIntervalCheckBox.Checked = false;
        }
        else
        {
            // Custom interval
            _useCustomIntervalCheckBox.Checked = true;
            _customIntervalInput.Value = intervalSeconds / 60;
        }
        
        _soundCheckBox.Checked = config.SoundEnabled;
        _startupCheckBox.Checked = config.StartWithWindows;
    }

    private async void SaveSettingsButton_Click(object? sender, EventArgs e)
    {
        try
        {
            int intervalSeconds;
            
            if (_useCustomIntervalCheckBox.Checked)
            {
                // Use custom interval in minutes
                intervalSeconds = (int)_customIntervalInput.Value * 60;
            }
            else
            {
                // Use preset interval
                intervalSeconds = _intervalComboBox.SelectedItem?.ToString() switch
                {
                    "1 minute (testing)" => 60,
                    "5 minutes" => 300,
                    "15 minutes" => 900,
                    "30 minutes (default)" => 1800,
                    "1 hour" => 3600,
                    "2 hours" => 7200,
                    _ => 1800
                };
            }

            var config = new AppConfiguration
            {
                IntervalSeconds = intervalSeconds,
                SoundEnabled = _soundCheckBox.Checked,
                StartWithWindows = _startupCheckBox.Checked
            };

            await _configurationManager.SaveAsync(config);
            
            MessageBox.Show($"Settings saved successfully!\n\nInterruption interval: {intervalSeconds / 60} minutes", "FocusGuard", 
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error saving settings: {ex.Message}", "Error", 
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void TestInterruptionButton_Click(object? sender, EventArgs e)
    {
        try
        {
            // Get current tasks
            var tasks = (await _taskManager.GetTasksAsync()).ToList();
            
            if (tasks.Count == 0)
            {
                MessageBox.Show(
                    "Please add at least one task before testing the interruption.\n\nGo to the Tasks tab and click 'Add Task'.",
                    "No Tasks",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            // Show the overlay immediately
            await _overlayManager.ShowAsync(tasks);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error triggering test interruption: {ex.Message}", "Error", 
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void AddTaskButton_Click(object? sender, EventArgs e)
    {
        using var dialog = new TaskDialog();
        if (dialog.ShowDialog() == DialogResult.OK)
        {
            try
            {
                await _taskManager.CreateTaskAsync(
                    dialog.TaskName,
                    dialog.TaskDescription,
                    dialog.TaskPriority,
                    dialog.TargetTime);
                
                await LoadTasksAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error creating task: {ex.Message}", "Error", 
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private void TaskListView_DoubleClick(object? sender, EventArgs e)
    {
        EditTaskButton_Click(sender, e);
    }

    private async void EditTaskButton_Click(object? sender, EventArgs e)
    {
        if (_taskListView.SelectedItems.Count == 0)
        {
            MessageBox.Show("Please select a task to edit.", "FocusGuard", 
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var task = (TaskItem)_taskListView.SelectedItems[0].Tag;
        
        using var dialog = new TaskDialog();
        dialog.TaskName = task.Name;
        dialog.TaskDescription = task.Description;
        dialog.TaskPriority = task.Priority;
        dialog.TargetTime = task.TargetCompletionTime;
        dialog.TaskStatus = task.CurrentStatus;
        
        if (dialog.ShowDialog() == DialogResult.OK)
        {
            try
            {
                task.Name = dialog.TaskName;
                task.Description = dialog.TaskDescription;
                task.Priority = dialog.TaskPriority;
                task.TargetCompletionTime = dialog.TargetTime;
                task.CurrentStatus = dialog.TaskStatus;
                
                await _taskManager.UpdateTaskAsync(task);
                await LoadTasksAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error updating task: {ex.Message}", "Error", 
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private async void DeleteTaskButton_Click(object? sender, EventArgs e)
    {
        if (_taskListView.SelectedItems.Count == 0)
        {
            MessageBox.Show("Please select a task to delete.", "FocusGuard", 
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var task = (TaskItem)_taskListView.SelectedItems[0].Tag;
        
        var result = MessageBox.Show(
            $"Are you sure you want to delete '{task.Name}'?",
            "Confirm Delete",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        
        if (result == DialogResult.Yes)
        {
            try
            {
                await _taskManager.DeleteTaskAsync(task.Id);
                await LoadTasksAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error deleting task: {ex.Message}", "Error", 
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        // Hide instead of close so the app keeps running in the tray
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
    }

    private void CountdownTimer_Tick(object? sender, EventArgs e)
    {
        if (_timingEngine.IsRunning)
        {
            var timeRemaining = _timingEngine.TimeUntilNextInterruption;
            
            if (timeRemaining.TotalSeconds > 0)
            {
                var minutes = (int)timeRemaining.TotalMinutes;
                var seconds = (int)timeRemaining.Seconds;
                _countdownLabel.Text = $"⏱ Next interruption in: {minutes:D2}:{seconds:D2}";
                
                // Change color based on urgency
                _countdownLabel.ForeColor = timeRemaining.TotalSeconds switch
                {
                    < 10 => Color.Red,
                    < 30 => Color.Orange,
                    < 60 => Color.Yellow,
                    _ => Color.FromArgb(0, 122, 204)
                };
            }
            else
            {
                _countdownLabel.Text = "⏱ Interruption due now...";
                _countdownLabel.ForeColor = Color.Red;
            }
        }
        else
        {
            _countdownLabel.Text = "⏱ Timer not running";
            _countdownLabel.ForeColor = Color.Gray;
        }
    }
}
