using System.Diagnostics;
using System.Runtime.InteropServices;
using FocusGuard.Models;
using Serilog;

namespace FocusGuard.Modules.Overlay;

/// <summary>
/// User actions that must not dismiss the verification modal.
/// </summary>
public enum ModalDismissalAction
{
    AltF4,
    Escape,
    ClickOutside
}

/// <summary>
/// Unclosable verification modal form that appears above all windows
/// </summary>
public partial class VerificationModalForm : Form
{
    private const int WmClose = 0x0010;
    private const int WmSysCommand = 0x0112;
    private const int ScClose = 0xF060;

    private List<TaskItem> _tasks = new();
    private Dictionary<int, ComboBox> _statusComboBoxes = new();
    private Dictionary<int, TextBox> _notesTextBoxes = new();
    private Button _submitBtn = null!;
    private bool _canDismiss;
    private bool _allowClose;
    private bool _intentionalHide;
    private bool _reassertingFocus;

    /// <summary>
    /// True when every displayed task has a reported status, which is the only
    /// condition that allows the modal to be dismissed.
    /// </summary>
    internal bool CanDismiss => _canDismiss;

    /// <summary>
    /// True after the modal has taken focus and after it reasserts focus following
    /// a dismissal attempt. Cleared when the modal is intentionally hidden.
    /// </summary>
    internal bool IsFocused { get; private set; }

    /// <summary>
    /// Tests set this so showing the modal does not force HWND_TOPMOST.
    /// Production leaves it false.
    /// </summary>
    internal bool SuppressTopmostForTests { get; set; }

    public event EventHandler<ProgressReportEventArgs>? ProgressReportCompleted;

    public VerificationModalForm()
    {
        InitializeComponent();
        SetupWindowProperties();
    }

    private void InitializeComponent()
    {
        this.SuspendLayout();

        // Main layout
        var mainPanel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(45, 45, 48),
            Padding = new Padding(20)
        };

        // Title
        var titleLabel = new Label
        {
            Text = "⏰ Time Check-In Required",
            Font = new Font("Segoe UI", 24, FontStyle.Bold),
            ForeColor = Color.White,
            AutoSize = false,
            Dock = DockStyle.Top,
            Height = 60,
            TextAlign = ContentAlignment.MiddleCenter
        };

        // Subtitle
        var subtitleLabel = new Label
        {
            Text = "Please report your progress on the following tasks:",
            Font = new Font("Segoe UI", 12),
            ForeColor = Color.LightGray,
            AutoSize = false,
            Dock = DockStyle.Top,
            Height = 30,
            TextAlign = ContentAlignment.MiddleCenter
        };

        // Tasks panel (will be populated dynamically)
        var tasksPanel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(37, 37, 38),
            AutoScroll = true,
            Padding = new Padding(10)
        };

        // Submit button
        _submitBtn = new Button
        {
            Text = "Continue",
            Font = new Font("Segoe UI", 14, FontStyle.Bold),
            BackColor = Color.FromArgb(0, 122, 204),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Size = new Size(200, 50),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
            Enabled = false
        };
        _submitBtn.FlatAppearance.BorderSize = 0;
        _submitBtn.Click += OnSubmitClick;

        // Button panel
        var buttonPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 70,
            BackColor = Color.FromArgb(45, 45, 48)
        };
        buttonPanel.Controls.Add(_submitBtn);

        // Add controls to main panel
        mainPanel.Controls.Add(buttonPanel);
        mainPanel.Controls.Add(tasksPanel);
        mainPanel.Controls.Add(subtitleLabel);
        mainPanel.Controls.Add(titleLabel);

        this.Controls.Add(mainPanel);
        this.ResumeLayout(false);

        _tasksPanel = tasksPanel;
    }

    private Panel _tasksPanel = null!;

    private void SetupWindowProperties()
    {
        // Make the form cover the entire screen
        this.FormBorderStyle = FormBorderStyle.None;
        this.WindowState = FormWindowState.Maximized;
        this.TopMost = true;
        this.ShowInTaskbar = false;
        this.StartPosition = FormStartPosition.CenterScreen;
        this.BackColor = Color.FromArgb(30, 30, 30);

        // No system menu, and no minimize or maximize affordance.
        this.ControlBox = false;
        this.MinimizeBox = false;
        this.MaximizeBox = false;

        // Enable key preview to intercept keyboard shortcuts
        this.KeyPreview = true;
        this.KeyDown += OnKeyDown;

        Log.Debug("VerificationModalForm initialized with fullscreen properties");
    }

    public void SetTasks(List<TaskItem> tasks)
    {
        _tasks = tasks;
        _statusComboBoxes.Clear();
        _notesTextBoxes.Clear();
        _canDismiss = false;

        // Clear existing task controls
        _tasksPanel.Controls.Clear();

        var yPos = 10;

        foreach (var task in tasks)
        {
            var taskPanel = CreateTaskPanel(task, yPos);
            _tasksPanel.Controls.Add(taskPanel);
            yPos += 90;
        }

        UpdateSubmitButtonState();
        Log.Debug("Set {Count} tasks in verification modal", tasks.Count);
    }

    private Panel CreateTaskPanel(TaskItem task, int yPos)
    {
        var panel = new Panel
        {
            Location = new Point(10, yPos),
            Size = new Size(_tasksPanel.Width - 40, 80),
            BackColor = Color.FromArgb(50, 50, 52),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };

        // Task name
        var nameLabel = new Label
        {
            Text = task.Name,
            Font = new Font("Segoe UI", 12, FontStyle.Bold),
            ForeColor = Color.White,
            Location = new Point(10, 5),
            AutoSize = true
        };

        // Priority indicator
        var priorityLabel = new Label
        {
            Text = $"[{task.Priority}]",
            Font = new Font("Segoe UI", 10),
            ForeColor = GetPriorityColor(task.Priority),
            Location = new Point(10, 30),
            AutoSize = true
        };

        // Status dropdown
        var statusCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Location = new Point(150, 25),
            Size = new Size(150, 30),
            BackColor = Color.FromArgb(63, 63, 70),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Tag = task.Id
        };
        statusCombo.Items.AddRange(new object[] { "Not Started", "In Progress", "Completed" });
        statusCombo.SelectedIndex = (int)task.CurrentStatus;
        statusCombo.SelectedIndexChanged += (s, e) => UpdateSubmitButtonState();

        _statusComboBoxes[task.Id] = statusCombo;

        // Notes textbox
        var notesBox = new TextBox
        {
            Location = new Point(320, 25),
            Size = new Size(panel.Width - 350, 50),
            BackColor = Color.FromArgb(63, 63, 70),
            ForeColor = Color.White,
            PlaceholderText = "Add notes (optional)...",
            Multiline = true,
            Tag = task.Id
        };

        _notesTextBoxes[task.Id] = notesBox;

        panel.Controls.Add(nameLabel);
        panel.Controls.Add(priorityLabel);
        panel.Controls.Add(statusCombo);
        panel.Controls.Add(notesBox);

        return panel;
    }

    private Color GetPriorityColor(Priority priority)
    {
        return priority switch
        {
            Priority.Critical => Color.Red,
            Priority.High => Color.Orange,
            Priority.Medium => Color.Yellow,
            Priority.Low => Color.Green,
            _ => Color.Gray
        };
    }

    private void UpdateSubmitButtonState()
    {
        // Dismissible iff every task has a reported status. "Not Started" means the
        // task was left unreported. An empty roster is vacuously fully reported.
        var allReported = _statusComboBoxes.Values.All(combo => combo.SelectedIndex > 0);
        _canDismiss = allReported;
        _submitBtn.Enabled = allReported;
        _submitBtn.BackColor = allReported ? Color.FromArgb(0, 122, 204) : Color.Gray;
    }

    /// <summary>
    /// Records a status for one task and reevaluates whether the modal can be dismissed.
    /// </summary>
    internal void ReportTaskStatus(int taskId, TaskProgressStatus status)
    {
        if (!_statusComboBoxes.TryGetValue(taskId, out var combo))
        {
            throw new ArgumentOutOfRangeException(nameof(taskId), taskId, "Task is not on the modal.");
        }

        combo.SelectedIndex = (int)status;
        UpdateSubmitButtonState();
    }

    /// <summary>
    /// Attempts to dismiss the modal the same way the Continue button does.
    /// No-op when any task is still unreported.
    /// </summary>
    internal void TrySubmitReport() => OnSubmitClick(_submitBtn, EventArgs.Empty);

    /// <summary>
    /// Hides the modal without treating the hide as a user dismissal to resist.
    /// </summary>
    internal void HideIntentional()
    {
        _intentionalHide = true;
        IsFocused = false;
        try
        {
            Hide();
        }
        finally
        {
            _intentionalHide = false;
        }
    }

    /// <summary>
    /// Applies a dismissal attempt through the key and window-message handlers.
    /// Returns true when the modal stayed visible and focused.
    /// </summary>
    internal bool ApplyDismissalAction(ModalDismissalAction action)
    {
        switch (action)
        {
            case ModalDismissalAction.AltF4:
                var altF4 = new KeyEventArgs(Keys.Alt | Keys.F4);
                OnKeyDown(this, altF4);
                if (!altF4.Handled)
                {
                    return false;
                }

                Close();
                break;

            case ModalDismissalAction.Escape:
                var escape = new KeyEventArgs(Keys.Escape);
                OnKeyDown(this, escape);
                if (!escape.Handled)
                {
                    return false;
                }

                break;

            case ModalDismissalAction.ClickOutside:
                OnDeactivate(EventArgs.Empty);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown dismissal action.");
        }

        return Visible && !IsDisposed && IsFocused && WindowState != FormWindowState.Minimized;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        // Block Alt+F4
        if (e.Alt && e.KeyCode == Keys.F4)
        {
            e.Handled = true;
            Log.Debug("Blocked Alt+F4 in verification modal");
        }

        // Block Escape
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            Log.Debug("Blocked Escape in verification modal");
        }
    }

    protected override void WndProc(ref Message m)
    {
        // Block WM_CLOSE (0x0010) and WM_SYSCOMMAND with SC_CLOSE (0xF060).
        // Dispose sets _allowClose so the form can still be destroyed.
        if (!_allowClose &&
            (m.Msg == WmClose || (m.Msg == WmSysCommand && m.WParam.ToInt32() == ScClose)))
        {
            Log.Debug("Blocked close message in verification modal");
            return;
        }

        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        _allowClose = true;
        base.Dispose(disposing);
    }

    private void OnSubmitClick(object? sender, EventArgs e)
    {
        if (!_canDismiss) return;

        var args = new ProgressReportEventArgs
        {
            CompletedAt = DateTime.UtcNow
        };

        foreach (var task in _tasks)
        {
            if (_statusComboBoxes.TryGetValue(task.Id, out var combo))
            {
                args.TaskStatuses[task.Id] = (TaskProgressStatus)combo.SelectedIndex;
            }

            if (_notesTextBoxes.TryGetValue(task.Id, out var textBox))
            {
                args.TaskNotes[task.Id] = textBox.Text;
            }
        }

        ProgressReportCompleted?.Invoke(this, args);
        HideIntentional();
        Log.Information("Verification modal dismissed by user");
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);

        if (!SuppressTopmostForTests)
        {
            // Force topmost using Win32 API
            SetWindowPos(this.Handle, HWND_TOPMOST, 0, 0, 0, 0,
                SWP_NOSIZE | SWP_NOMOVE | SWP_SHOWWINDOW);
            this.Activate();
        }

        IsFocused = true;

        Log.Debug("Verification modal shown and set to topmost");
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);

        if (_intentionalHide || _reassertingFocus || !Visible)
        {
            if (_intentionalHide)
            {
                IsFocused = false;
            }

            return;
        }

        // Clicking outside deactivates the modal. That must not dismiss it.
        IsFocused = false;
        ReassertFocus();
    }

    private void ReassertFocus()
    {
        if (_reassertingFocus || IsDisposed || !Visible)
        {
            return;
        }

        _reassertingFocus = true;
        try
        {
            // Mark focused before the Win32 calls so a failed foreground switch
            // (common in an unattended test session) still records the modal's intent.
            IsFocused = true;

            if (IsHandleCreated && !SuppressTopmostForTests)
            {
                SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0,
                    SWP_NOSIZE | SWP_NOMOVE | SWP_SHOWWINDOW);
                SetForegroundWindow(Handle);
                Activate();
                Focus();
            }

            Log.Debug("Reasserted verification modal focus after a dismissal attempt");
        }
        finally
        {
            _reassertingFocus = false;
        }
    }

    #region Win32 API

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_SHOWWINDOW = 0x0040;

    #endregion
}
