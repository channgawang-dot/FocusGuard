# Design Document

## Overview

FocusGuard is a Windows desktop application that enforces task accountability during gaming and leisure screen sessions. The application runs as a persistent background service, starting at Windows login, and interrupts users at configurable intervals with an unclosable verification modal that requires progress self-reporting on active tasks.

### Key Design Decisions

| Decision | Rationale |
|----------|-----------|
| **C# / .NET 8** | Native Windows integration, strong WinForms/WPF support for overlay windows, excellent SQLite support via EF Core or Dapper |
| **WinForms for Overlay** | Lowest-level window control required for fullscreen overlay behavior; WPF adds unnecessary complexity for a single modal window |
| **SQLite with Dapper** | Lightweight, no external dependencies, excellent for local-only desktop apps; Dapper provides simple micro-ORM without EF Core overhead |
| **Windows Registry for Startup** | Most reliable mechanism for auto-start on Windows 10/11 without requiring Windows Service complexity |
| **System.Timers.Timer with correction** | Sub-second precision achievable with periodic drift correction; avoids complexity of multimedia timers |

## Architecture

```mermaid
flowchart TB
    subgraph "FocusGuard Application"
        SM[Startup Manager]
        TE[Timing Engine]
        OM[Overlay Manager]
        TM[Task Manager]
        DP[Data Persistence Layer]
        
        SM --> TE
        SM --> TM
        TE --> OM
        OM --> TM
        TM --> DP
    end
    
    subgraph "Windows OS"
        REG[Windows Registry]
        WS[Window System]
        FS[File System]
    end
    
    SM --> REG
    OM --> WS
    DP --> FS
```

### Component Overview

| Component | Responsibility |
|-----------|----------------|
| **Startup Manager** | Registers application for Windows auto-start, initializes all other components on launch |
| **Timing Engine** | Maintains precise interval timing, triggers interruption events, handles sleep/hibernate transitions |
| **Overlay Manager** | Creates and manages the unclosable verification modal, handles window focus and z-order |
| **Task Manager** | Manages CRUD operations for tasks, handles progress self-reporting, enforces daily reset |
| **Data Persistence Layer** | Provides SQLite-based storage, handles transactions and crash recovery |

## Components and Interfaces

### Startup Manager

**Purpose**: Ensures FocusGuard launches automatically on Windows startup and orchestrates component initialization.

```csharp
public interface IStartupManager
{
    /// <summary>
    /// Registers the application to start on Windows login.
    /// </summary>
    /// <returns>True if registration succeeded, false otherwise.</returns>
    Task<bool> RegisterStartupAsync();
    
    /// <summary>
    /// Removes the application from Windows startup.
    /// </summary>
    /// <returns>True if unregistration succeeded, false otherwise.</returns>
    Task<bool> UnregisterStartupAsync();
    
    /// <summary>
    /// Checks if the application is registered for startup.
    /// </summary>
    bool IsRegisteredForStartup { get; }
    
    /// <summary>
    /// Initializes all application components.
    /// </summary>
    Task InitializeAsync(CancellationToken cancellationToken);
}
```

**Registry Location**: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`

**Initialization Sequence**:
1. Load configuration from SQLite
2. Initialize Data Persistence Layer
3. Initialize Task Manager (load tasks from database)
4. Initialize Timing Engine (start interval timer)
5. Initialize Overlay Manager (prepare but don't show)

### Timing Engine

**Purpose**: Provides deterministic interval timing with sub-second precision and handles system power state transitions.

```csharp
public interface ITimingEngine
{
    /// <summary>
    /// Gets or sets the interruption interval in seconds.
    /// </summary>
    int IntervalSeconds { get; set; }
    
    /// <summary>
    /// Starts the timing engine.
    /// </summary>
    void Start();
    
    /// <summary>
    /// Stops the timing engine.
    /// </summary>
    void Stop();
    
    /// <summary>
    /// Event raised when an interruption should occur.
    /// </summary>
    event EventHandler<InterruptionEventArgs> InterruptionTriggered;
    
    /// <summary>
    /// Gets the current jitter in milliseconds.
    /// </summary>
    double CurrentJitterMs { get; }
}
```

**Drift Correction Algorithm**:
```
On each timer tick:
  actualElapsed = currentTime - lastTickTime
  drift = actualElapsed - targetInterval
  nextInterval = targetInterval - drift
  scheduleNextTick(nextInterval)
```

**Power State Handling**:
- Subscribe to `SystemEvents.PowerModeChanged`
- On suspend: record remaining time
- On resume: calculate elapsed time and trigger if overdue, or adjust next trigger

### Overlay Manager

**Purpose**: Creates and manages the unclosable verification modal that appears above all other windows including fullscreen games.

```csharp
public interface IOverlayManager
{
    /// <summary>
    /// Shows the verification modal overlay.
    /// </summary>
    /// <param name="tasks">The list of tasks to display for progress reporting.</param>
    Task ShowAsync(IEnumerable<TaskItem> tasks);
    
    /// <summary>
    /// Hides the verification modal overlay.
    /// </summary>
    void Hide();
    
    /// <summary>
    /// Event raised when the user completes progress reporting.
    /// </summary>
    event EventHandler<ProgressReportEventArgs> ProgressReportCompleted;
}
```

**Window Properties for Fullscreen Override**:
```csharp
// WinForms Form properties
FormBorderStyle = FormBorderStyle.None;
WindowState = FormWindowState.Maximized;
TopMost = true;
ShowInTaskbar = false;
```

**Win32 API Calls for Game Overlay**:
```csharp
[DllImport("user32.dll")]
static extern bool SetForegroundWindow(IntPtr hWnd);

[DllImport("user32.dll")]
static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, 
    int X, int Y, int cx, int cy, uint uFlags);

static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
const uint SWP_NOSIZE = 0x0001;
const uint SWP_NOMOVE = 0x0002;
const uint SWP_SHOWWINDOW = 0x0040;
```

**Dismissal Resistance**:
- Override `WndProc` to ignore `WM_CLOSE` (0x0010)
- Set `KeyPreview = true` and handle Alt+F4, Escape
- No minimize/maximize buttons
- No system menu

### Task Manager

**Purpose**: Manages the daily task roster and handles progress self-reporting.

```csharp
public interface ITaskManager
{
    /// <summary>
    /// Gets all tasks for the current day.
    /// </summary>
    Task<IEnumerable<TaskItem>> GetTasksAsync();
    
    /// <summary>
    /// Creates a new task.
    /// </summary>
    Task<TaskItem> CreateTaskAsync(string name, string description, 
        Priority priority, DateTime? targetCompletionTime);
    
    /// <summary>
    /// Updates an existing task.
    /// </summary>
    Task UpdateTaskAsync(TaskItem task);
    
    /// <summary>
    /// Deletes a task.
    /// </summary>
    Task DeleteTaskAsync(int taskId);
    
    /// <summary>
    /// Records progress for a task.
    /// </summary>
    Task RecordProgressAsync(int taskId, TaskStatus status, string notes);
    
    /// <summary>
    /// Resets progress for all tasks (called at midnight).
    /// </summary>
    Task ResetDailyProgressAsync();
}
```

### Data Persistence Layer

**Purpose**: Provides SQLite-based storage with crash recovery support.

```csharp
public interface IDataPersistence
{
    /// <summary>
    /// Initializes the database schema.
    /// </summary>
    Task InitializeAsync();
    
    /// <summary>
    /// Executes a query and returns mapped results.
    /// </summary>
    Task<IEnumerable<T>> QueryAsync<T>(string sql, object param = null);
    
    /// <summary>
    /// Executes a command and returns affected rows.
    /// </summary>
    Task<int> ExecuteAsync(string sql, object param = null);
    
    /// <summary>
    /// Executes a transaction with multiple commands.
    /// </summary>
    Task TransactionAsync(Action<IDbTransaction> action);
}
```

## Data Models

### Entity Relationship Diagram

```mermaid
erDiagram
    TASKS ||--o{ PROGRESS_RECORDS : has
    TASKS {
        int id PK
        string name
        string description
        int priority
        datetime target_completion_time
        datetime created_at
        datetime updated_at
    }
    PROGRESS_RECORDS {
        int id PK
        int task_id FK
        int status
        string notes
        datetime recorded_at
    }
    CONFIGURATION {
        string key PK
        string value
        datetime updated_at
    }
```

### TaskItem Model

```csharp
public class TaskItem
{
    public int Id { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public Priority Priority { get; set; }
    public DateTime? TargetCompletionTime { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public TaskStatus CurrentStatus { get; set; }
}

public enum Priority
{
    Low = 0,
    Medium = 1,
    High = 2,
    Critical = 3
}

public enum TaskStatus
{
    NotStarted = 0,
    InProgress = 1,
    Completed = 2
}
```

### ProgressRecord Model

```csharp
public class ProgressRecord
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public TaskStatus Status { get; set; }
    public string Notes { get; set; }
    public DateTime RecordedAt { get; set; }
}
```

### Configuration Model

```csharp
public class AppConfiguration
{
    public int IntervalSeconds { get; set; } = 1800; // 30 minutes default
    public bool SoundEnabled { get; set; } = true;
    public bool StartWithWindows { get; set; } = true;
}
```

## Database Schema

```sql
CREATE TABLE tasks (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    name TEXT NOT NULL,
    description TEXT,
    priority INTEGER NOT NULL DEFAULT 1,
    target_completion_time DATETIME,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE progress_records (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    task_id INTEGER NOT NULL,
    status INTEGER NOT NULL,
    notes TEXT,
    recorded_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (task_id) REFERENCES tasks(id) ON DELETE CASCADE
);

CREATE TABLE configuration (
    key TEXT PRIMARY KEY,
    value TEXT NOT NULL,
    updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
);

CREATE INDEX idx_progress_records_task_id ON progress_records(task_id);
CREATE INDEX idx_progress_records_recorded_at ON progress_records(recorded_at);
```

## Error Handling

### Exception Handling Strategy

| Component | Error Type | Handling Strategy |
|-----------|------------|-------------------|
| Startup Manager | Registry access denied | Log error, display user notification, offer manual startup option |
| Timing Engine | Timer failure | Attempt restart, log error, if persistent show system tray notification |
| Overlay Manager | Window creation failure | Retry with exponential backoff, log error, fallback to system notification |
| Task Manager | Invalid input | Return validation error to caller (no exception) |
| Data Persistence | SQLite error | Log error, attempt database recovery, notify user if unrecoverable |

### Logging

```csharp
public interface ILogger
{
    void LogDebug(string message, params object[] args);
    void LogInfo(string message, params object[] args);
    void LogWarning(string message, params object[] args);
    void LogError(string message, Exception exception = null);
}
```

Log file location: `%LOCALAPPDATA%\FocusGuard\logs\focusguard.log`

### Crash Recovery

- SQLite WAL (Write-Ahead Logging) mode for durability
- On startup, check for incomplete transactions
- All critical writes wrapped in transactions
- Progress records written before marking task status changed

## Testing Strategy

### Unit Tests

- Test each module in isolation using interfaces and mocks
- Use xUnit as testing framework
- Use Moq for mocking dependencies
- Target 80% code coverage for core logic

### Integration Tests

- Test component interactions
- Test SQLite database operations with in-memory database
- Test window creation and focus behavior (requires interactive session)

### Performance Tests

- Verify CPU utilization < 1% during idle
- Verify timing jitter < 100ms over 24-hour period
- Verify database operations complete < 50ms

### Manual Testing Checklist

- [ ] Application starts on Windows login
- [ ] Overlay appears over running games
- [ ] Alt+F4, Escape, and click-outside don't dismiss overlay
- [ ] Tasks persist after application restart
- [ ] Progress records are time-stamped correctly
- [ ] Application runs without admin privileges

## Correctness Properties

### Property 1: Timing Precision

For any configured interval `I`, the actual trigger time `T_actual` satisfies:
`|T_actual - T_expected| < 100ms`

**Validates: Requirements 2.1, 2.2**

```csharp
[Property]
public void Timing_Precision_WithinBounds(PositiveInt intervalSeconds)
{
    // Generate intervals from 60 to 3600 seconds
    var interval = Math.Clamp(intervalSeconds.Item, 60, 3600);
    
    // Property: actual trigger time is within 100ms of expected
    Assert.True(Math.Abs(actualTriggerTime - expectedTriggerTime) < 100);
}
```

### Property 2: Modal Dismissal Resistance

For any dismissal action `A` in the set {Alt+F4, Escape, Click Outside}, the modal remains visible and focused.

**Validates: Requirements 3.2, 3.4**

```csharp
[Property]
public void Modal_ResistsDismissal_Actions(Gen<DismissalAction> actionGen)
{
    // Generate arbitrary dismissal actions
    // Property: modal visibility remains true after any action
    Assert.True(modal.IsVisible);
    Assert.True(modal.IsFocused);
}
```

### Property 3: Task Round-Trip Persistence

For any valid task `T`, after save-reload cycle, all field values are preserved exactly.

**Validates: Requirements 4.2, 4.4**

```csharp
[Property]
public void Task_RoundTrip_PreservesAllFields(TaskItem task)
{
    // Generate arbitrary valid task
    var saved = taskManager.CreateTaskAsync(task).Result;
    var loaded = taskManager.GetTaskAsync(saved.Id).Result;
    
    Assert.Equal(task.Name, loaded.Name);
    Assert.Equal(task.Description, loaded.Description);
    Assert.Equal(task.Priority, loaded.Priority);
    Assert.Equal(task.TargetCompletionTime, loaded.TargetCompletionTime);
}
```

### Property 4: Progress Record Chronological Order

For any sequence of progress records, retrieval returns them in chronological order with monotonically increasing timestamps.

**Validates: Requirements 5.2**

```csharp
[Property]
public void ProgressRecords_RetrievedInChronologicalOrder(List<ProgressRecord> records)
{
    // Generate arbitrary sequence of progress records
    var saved = records.Select(r => persistence.SaveProgressAsync(r).Result).ToList();
    var loaded = persistence.GetProgressHistoryAsync(taskId).Result.ToList();
    
    // Property: timestamps are monotonically increasing
    for (int i = 1; i < loaded.Count; i++)
    {
        Assert.True(loaded[i].RecordedAt >= loaded[i-1].RecordedAt);
    }
}
```

### Property 5: Modal Dismissal Condition

For any set of tasks, the modal is dismissible if and only if all tasks have a reported status.

**Validates: Requirements 3.5**

```csharp
[Property]
public void Modal_Dismissible_WhenAllTasksReported(List<TaskItem> tasks)
{
    // Generate arbitrary task list
    var allReported = tasks.All(t => t.CurrentStatus != TaskStatus.NotStarted || 
                                      progressRecords.ContainsKey(t.Id));
    
    if (allReported)
    {
        Assert.True(modal.CanDismiss);
    }
    else
    {
        Assert.False(modal.CanDismiss);
    }
}
```

### Property 6: Daily Progress Reset

At midnight transition, all task statuses reset to 'NotStarted' while all other fields remain unchanged.

**Validates: Requirements 4.5**

```csharp
[Property]
public void DailyReset_PreservesTaskDefinitions_ResetsProgress(TaskItem task)
{
    // Generate arbitrary task with progress
    var beforeReset = taskManager.GetTaskAsync(task.Id).Result;
    taskManager.ResetDailyProgressAsync();
    var afterReset = taskManager.GetTaskAsync(task.Id).Result;
    
    // Property: status resets, other fields preserved
    Assert.Equal(TaskStatus.NotStarted, afterReset.CurrentStatus);
    Assert.Equal(beforeReset.Name, afterReset.Name);
    Assert.Equal(beforeReset.Description, afterReset.Description);
    Assert.Equal(beforeReset.Priority, afterReset.Priority);
}
```

### Property 7: Data Durability After Crash

For any committed transaction, data survives a simulated crash (SQLite WAL replay).

**Validates: Requirements 5.3**

```csharp
[Property]
public void CommittedData_SurvivesCrash(List<TaskItem> tasks)
{
    // Generate arbitrary tasks and commit
    foreach (var task in tasks)
    {
        taskManager.CreateTaskAsync(task).Wait();
    }
    
    // Simulate crash by closing connection without proper shutdown
    persistence.SimulateCrash();
    
    // Reopen and verify
    var reopened = new DataPersistence(dbPath);
    var loaded = reopened.QueryAsync<TaskItem>("SELECT * FROM tasks").Result;
    
    Assert.Equal(tasks.Count, loaded.Count());
}
```

## Technology Stack

| Category | Technology | Version |
|----------|------------|---------|
| Language | C# | 12.0 |
| Framework | .NET | 8.0 |
| UI Framework | WinForms | 8.0 |
| Database | SQLite | 3.45+ |
| ORM | Dapper | 2.1+ |
| Testing | xUnit | 2.6+ |
| Mocking | Moq | 4.20+ |
| Logging | Serilog | 3.1+ |
| JSON | System.Text.Json | 8.0 |

## File Structure

```
FocusGuard/
├── src/
│   ├── FocusGuard/
│   │   ├── Program.cs
│   │   ├── AppConfiguration.cs
│   │   ├── Modules/
│   │   │   ├── Startup/
│   │   │   │   ├── IStartupManager.cs
│   │   │   │   └── StartupManager.cs
│   │   │   ├── Timing/
│   │   │   │   ├── ITimingEngine.cs
│   │   │   │   └── TimingEngine.cs
│   │   │   ├── Overlay/
│   │   │   │   ├── IOverlayManager.cs
│   │   │   │   ├── OverlayManager.cs
│   │   │   │   └── VerificationModalForm.cs
│   │   │   ├── Tasks/
│   │   │   │   ├── ITaskManager.cs
│   │   │   │   └── TaskManager.cs
│   │   │   └── Persistence/
│   │   │       ├── IDataPersistence.cs
│   │   │       ├── SQLitePersistence.cs
│   │   │       └── Migrations/
│   │   ├── Models/
│   │   │   ├── TaskItem.cs
│   │   │   ├── ProgressRecord.cs
│   │   │   └── Enums.cs
│   │   └── Native/
│   │       └── User32.cs
│   └── FocusGuard.Tests/
│       ├── Timing/
│       ├── Tasks/
│       ├── Persistence/
│       └── Properties/
└── FocusGuard.sln
```
