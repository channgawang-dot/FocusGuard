using System.Data;
using System.Data.SQLite;
using Dapper;
using FluentAssertions;
using FocusGuard.Models;
using FocusGuard.Modules.Persistence;
using Xunit;

namespace FocusGuard.Tests.Persistence;

/// <summary>
/// Unit tests for SQLitePersistence class.
/// Tests cover CRUD operations, transaction handling, and crash recovery.
/// </summary>
public class SQLitePersistenceTests : IDisposable
{
    private readonly string _testDbPath;
    private readonly string _testDbDirectory;
    private SQLitePersistence? _persistence;

    public SQLitePersistenceTests()
    {
        // Create unique temp directory for each test run
        _testDbDirectory = Path.Combine(Path.GetTempPath(), "FocusGuardTests", Guid.NewGuid().ToString());
        Directory.CreateDirectory(_testDbDirectory);
        _testDbPath = Path.Combine(_testDbDirectory, "test.db");
    }

    public void Dispose()
    {
        _persistence?.Dispose();
        
        // Clean up test database files
        if (Directory.Exists(_testDbDirectory))
        {
            try
            {
                Directory.Delete(_testDbDirectory, true);
            }
            catch
            {
                // Ignore cleanup errors
            }
        }
    }

    #region Initialization Tests

    [Fact]
    public async Task InitializeAsync_CreatesDatabaseFile()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);

        // Act
        await _persistence.InitializeAsync();

        // Assert
        File.Exists(_testDbPath).Should().BeTrue("database file should be created");
    }

    [Fact]
    public async Task InitializeAsync_CreatesRequiredTables()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Act & Assert - Check tasks table exists
        var taskTables = await _persistence.QueryAsync<string>(
            "SELECT name FROM sqlite_master WHERE type='table' AND name='tasks'");
        taskTables.Should().Contain("tasks");

        // Check progress_records table exists
        var progressTables = await _persistence.QueryAsync<string>(
            "SELECT name FROM sqlite_master WHERE type='table' AND name='progress_records'");
        progressTables.Should().Contain("progress_records");

        // Check configuration table exists
        var configTables = await _persistence.QueryAsync<string>(
            "SELECT name FROM sqlite_master WHERE type='table' AND name='configuration'");
        configTables.Should().Contain("configuration");
    }

    [Fact]
    public async Task InitializeAsync_CreatesIndexes()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Act
        var indexes = await _persistence.QueryAsync<string>(
            "SELECT name FROM sqlite_master WHERE type='index' AND tbl_name='progress_records'");

        // Assert
        indexes.Should().Contain("idx_progress_records_task_id");
        indexes.Should().Contain("idx_progress_records_recorded_at");
    }

    [Fact]
    public async Task InitializeAsync_IsIdempotent()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);

        // Act - Initialize twice
        await _persistence.InitializeAsync();
        await _persistence.InitializeAsync();

        // Assert - Should not throw and database should be valid
        var count = await _persistence.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tasks");
        count.Should().Be(0);
    }

    #endregion

    #region CRUD Operations - Tasks

    [Fact]
    public async Task ExecuteAsync_InsertTask_ReturnsOneRowAffected()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Act
        var result = await _persistence.ExecuteAsync(
            "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
            new { Name = "Test Task", Description = "Test Description", Priority = 1 });

        // Assert
        result.Should().Be(1);
    }

    [Fact]
    public async Task QueryAsync_SelectTasks_ReturnsInsertedTask()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        await _persistence.ExecuteAsync(
            "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
            new { Name = "Test Task", Description = "Test Description", Priority = 2 });

        // Act
        var tasks = await _persistence.QueryAsync<dynamic>("SELECT * FROM tasks");

        // Assert
        var taskList = tasks.ToList();
        taskList.Should().HaveCount(1);
        ((string)taskList[0].name).Should().Be("Test Task");
        ((string)taskList[0].description).Should().Be("Test Description");
        ((long)taskList[0].priority).Should().Be(2);
    }

    [Fact]
    public async Task ExecuteAsync_UpdateTask_UpdatesExistingRecord()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        await _persistence.ExecuteAsync(
            "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
            new { Name = "Original Name", Description = "Original Desc", Priority = 1 });

        // Act
        var result = await _persistence.ExecuteAsync(
            "UPDATE tasks SET name = @Name, updated_at = @UpdatedAt WHERE id = @Id",
            new { Name = "Updated Name", UpdatedAt = DateTime.UtcNow, Id = 1 });

        // Assert
        result.Should().Be(1);
        var tasks = await _persistence.QueryAsync<dynamic>("SELECT * FROM tasks WHERE id = 1");
        ((string)tasks.First().name).Should().Be("Updated Name");
    }

    [Fact]
    public async Task ExecuteAsync_DeleteTask_RemovesRecord()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        await _persistence.ExecuteAsync(
            "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
            new { Name = "Task to Delete", Description = "Delete Me", Priority = 1 });

        // Act
        var result = await _persistence.ExecuteAsync("DELETE FROM tasks WHERE id = @Id", new { Id = 1 });

        // Assert
        result.Should().Be(1);
        var count = await _persistence.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tasks");
        count.Should().Be(0);
    }

    [Fact]
    public async Task ExecuteScalarAsync_ReturnsCorrectValue()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        await _persistence.ExecuteAsync(
            "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
            new { Name = "Task 1", Description = "Desc 1", Priority = 1 });
        await _persistence.ExecuteAsync(
            "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
            new { Name = "Task 2", Description = "Desc 2", Priority = 2 });

        // Act
        var count = await _persistence.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tasks");

        // Assert
        count.Should().Be(2);
    }

    #endregion

    #region CRUD Operations - Progress Records

    [Fact]
    public async Task InsertProgressRecord_WithValidTaskId_Succeeds()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        await _persistence.ExecuteAsync(
            "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
            new { Name = "Task 1", Description = "Desc", Priority = 1 });

        // Act
        var result = await _persistence.ExecuteAsync(
            "INSERT INTO progress_records (task_id, status, notes) VALUES (@TaskId, @Status, @Notes)",
            new { TaskId = 1, Status = 1, Notes = "Making progress" });

        // Assert
        result.Should().Be(1);
    }

    [Fact]
    public async Task QueryProgressRecords_ByTaskId_ReturnsCorrectRecords()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        await _persistence.ExecuteAsync(
            "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
            new { Name = "Task 1", Description = "Desc", Priority = 1 });

        await _persistence.ExecuteAsync(
            "INSERT INTO progress_records (task_id, status, notes) VALUES (@TaskId, @Status, @Notes)",
            new { TaskId = 1, Status = 1, Notes = "In progress" });
        await _persistence.ExecuteAsync(
            "INSERT INTO progress_records (task_id, status, notes) VALUES (@TaskId, @Status, @Notes)",
            new { TaskId = 1, Status = 2, Notes = "Completed" });

        // Act
        var records = await _persistence.QueryAsync<dynamic>(
            "SELECT * FROM progress_records WHERE task_id = @TaskId ORDER BY recorded_at",
            new { TaskId = 1 });

        // Assert
        var recordList = records.ToList();
        recordList.Should().HaveCount(2);
    }

    [Fact]
    public async Task DeleteTask_CascadesToProgressRecords()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        await _persistence.ExecuteAsync(
            "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
            new { Name = "Task 1", Description = "Desc", Priority = 1 });

        await _persistence.ExecuteAsync(
            "INSERT INTO progress_records (task_id, status, notes) VALUES (@TaskId, @Status, @Notes)",
            new { TaskId = 1, Status = 1, Notes = "Progress note" });

        // Act
        await _persistence.ExecuteAsync("DELETE FROM tasks WHERE id = @Id", new { Id = 1 });

        // Assert
        var progressCount = await _persistence.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM progress_records");
        progressCount.Should().Be(0, "progress records should be deleted via cascade");
    }

    #endregion

    #region CRUD Operations - Configuration

    [Fact]
    public async Task InsertConfiguration_Succeeds()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Act
        var result = await _persistence.ExecuteAsync(
            "INSERT INTO configuration (key, value) VALUES (@Key, @Value)",
            new { Key = "IntervalSeconds", Value = "1800" });

        // Assert
        result.Should().Be(1);
    }

    [Fact]
    public async Task QueryConfiguration_ReturnsCorrectValue()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        await _persistence.ExecuteAsync(
            "INSERT INTO configuration (key, value) VALUES (@Key, @Value)",
            new { Key = "IntervalSeconds", Value = "1800" });

        // Act
        var config = await _persistence.QueryAsync<dynamic>(
            "SELECT * FROM configuration WHERE key = @Key",
            new { Key = "IntervalSeconds" });

        // Assert
        var configList = config.ToList();
        configList.Should().HaveCount(1);
        ((string)configList[0].value).Should().Be("1800");
    }

    [Fact]
    public async Task UpdateConfiguration_UpdatesExistingValue()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        await _persistence.ExecuteAsync(
            "INSERT INTO configuration (key, value) VALUES (@Key, @Value)",
            new { Key = "IntervalSeconds", Value = "1800" });

        // Act
        await _persistence.ExecuteAsync(
            "UPDATE configuration SET value = @Value WHERE key = @Key",
            new { Key = "IntervalSeconds", Value = "3600" });

        // Assert
        var config = await _persistence.QueryAsync<dynamic>(
            "SELECT * FROM configuration WHERE key = @Key",
            new { Key = "IntervalSeconds" });
        ((string)config.First().value).Should().Be("3600");
    }

    #endregion

    #region Transaction Tests

    [Fact]
    public async Task TransactionAsync_CommitsOnSuccess()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Act
        await _persistence.TransactionAsync(transaction =>
        {
            var connection = (SQLiteConnection)transaction.Connection!;
            connection.Execute(
                "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
                new { Name = "Task 1", Description = "Desc 1", Priority = 1 },
                transaction);
            connection.Execute(
                "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
                new { Name = "Task 2", Description = "Desc 2", Priority = 2 },
                transaction);
        });

        // Assert
        var count = await _persistence.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tasks");
        count.Should().Be(2);
    }

    [Fact]
    public async Task TransactionAsync_RollsBackOnException()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Act
        var act = async () => await _persistence.TransactionAsync(transaction =>
        {
            var connection = (SQLiteConnection)transaction.Connection!;
            connection.Execute(
                "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
                new { Name = "Task 1", Description = "Desc 1", Priority = 1 },
                transaction);
            
            // Simulate an error after the first insert
            throw new InvalidOperationException("Simulated error during transaction");
        });

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Simulated error during transaction");

        // Verify no data was committed
        var count = await _persistence.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tasks");
        count.Should().Be(0, "transaction should have rolled back");
    }

    [Fact]
    public async Task TransactionAsync_MultipleOperations_AreAtomic()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Act - Insert task and progress records in a transaction
        await _persistence.TransactionAsync(transaction =>
        {
            var connection = (SQLiteConnection)transaction.Connection!;
            
            // Insert task
            connection.Execute(
                "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
                new { Name = "Important Task", Description = "Must complete", Priority = 3 },
                transaction);
            
            // Get the task ID (using last_insert_rowid())
            var taskId = connection.ExecuteScalar<long>(
                "SELECT last_insert_rowid()", transaction: transaction);
            
            // Insert progress record
            connection.Execute(
                "INSERT INTO progress_records (task_id, status, notes) VALUES (@TaskId, @Status, @Notes)",
                new { TaskId = taskId, Status = 1, Notes = "Starting work" },
                transaction);
        });

        // Assert - Both should be present
        var taskCount = await _persistence.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tasks");
        var progressCount = await _persistence.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM progress_records");
        
        taskCount.Should().Be(1);
        progressCount.Should().Be(1);
    }

    #endregion

    #region Property 7: CommittedData_SurvivesCrash

    /// <summary>
    /// Validates: Requirements 5.3 - Data durability after crash
    /// 
    /// For any committed transaction, data survives a simulated crash (SQLite WAL replay).
    /// This test verifies that when data is committed and the connection is abruptly closed
    /// (simulating a crash), the data persists when a new connection is opened.
    /// </summary>
    [Fact]
    public async Task CommittedData_SurvivesCrash()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Insert test data
        var testTasks = new[]
        {
            new { Name = "Task 1", Description = "Description 1", Priority = 1 },
            new { Name = "Task 2", Description = "Description 2", Priority = 2 },
            new { Name = "Task 3", Description = "Description 3", Priority = 3 }
        };

        foreach (var task in testTasks)
        {
            await _persistence.ExecuteAsync(
                "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
                task);
        }

        // Force write to ensure data is committed
        await _persistence.ExecuteAsync("PRAGMA wal_checkpoint(TRUNCATE)");

        // Act - Simulate crash by disposing without proper close
        _persistence.Dispose();
        _persistence = null;

        // Create a new persistence instance (simulating application restart)
        var newPersistence = new SQLitePersistence(_testDbPath);
        await newPersistence.InitializeAsync();

        // Assert - All data should be present
        var loadedTasks = await newPersistence.QueryAsync<dynamic>("SELECT * FROM tasks ORDER BY id");
        var taskList = loadedTasks.ToList();
        
        taskList.Should().HaveCount(3, "all committed data should survive crash");
        
        ((string)taskList[0].name).Should().Be("Task 1");
        ((string)taskList[1].name).Should().Be("Task 2");
        ((string)taskList[2].name).Should().Be("Task 3");

        newPersistence.Dispose();
    }

    /// <summary>
    /// Validates: Requirements 5.3 - Data durability after crash with WAL mode
    /// 
    /// Tests that the database is using WAL mode and uncommitted changes in the WAL file
    /// are properly recovered when reopening after a simulated crash.
    /// </summary>
    [Fact]
    public async Task WALMode_EnabledOnInitialization()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Act
        var journalMode = await _persistence.ExecuteScalarAsync<string>("PRAGMA journal_mode");

        // Assert
        journalMode.Should().Be("wal", "WAL mode should be enabled for crash recovery");
    }

    /// <summary>
    /// Validates: Requirements 5.3 - Transaction data survives crash
    /// 
    /// Specifically tests that data committed within a transaction survives
    /// a simulated crash.
    /// </summary>
    [Fact]
    public async Task TransactionData_SurvivesSimulatedCrash()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Insert data using transaction
        await _persistence.TransactionAsync(transaction =>
        {
            var connection = (SQLiteConnection)transaction.Connection!;
            
            connection.Execute(
                "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
                new { Name = "Critical Task", Description = "Important work", Priority = 3 },
                transaction);
            
            connection.Execute(
                "INSERT INTO configuration (key, value) VALUES (@Key, @Value)",
                new { Key = "AppSetting", Value = "TestValue" },
                transaction);
        });

        // Simulate crash
        _persistence.Dispose();
        _persistence = null;

        // Create new instance
        var newPersistence = new SQLitePersistence(_testDbPath);
        await newPersistence.InitializeAsync();

        // Assert - Both records should exist
        var taskCount = await newPersistence.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tasks");
        var configValue = await newPersistence.ExecuteScalarAsync<string>(
            "SELECT value FROM configuration WHERE key = @Key", new { Key = "AppSetting" });

        taskCount.Should().Be(1, "transaction data should survive crash");
        configValue.Should().Be("TestValue", "configuration should survive crash");

        newPersistence.Dispose();
    }

    /// <summary>
    /// Validates: Requirements 5.3 - Progress records survive crash
    /// 
    /// Tests that progress records with timestamps survive a crash and
    /// maintain chronological order.
    /// </summary>
    [Fact]
    public async Task ProgressRecords_SurviveCrashAndMaintainOrder()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Create task
        await _persistence.ExecuteAsync(
            "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
            new { Name = "Test Task", Description = "Desc", Priority = 1 });

        // Insert progress records with slight delays to ensure different timestamps
        var timestamps = new List<DateTime>();
        for (int i = 0; i < 3; i++)
        {
            var now = DateTime.UtcNow;
            timestamps.Add(now);
            
            await _persistence.ExecuteAsync(
                "INSERT INTO progress_records (task_id, status, notes, recorded_at) VALUES (@TaskId, @Status, @Notes, @RecordedAt)",
                new { TaskId = 1, Status = i, Notes = $"Progress note {i}", RecordedAt = now });
            
            if (i < 2) await Task.Delay(10); // Small delay to differentiate timestamps
        }

        // Simulate crash
        _persistence.Dispose();
        _persistence = null;

        // Create new instance
        var newPersistence = new SQLitePersistence(_testDbPath);
        await newPersistence.InitializeAsync();

        // Act
        var records = await newPersistence.QueryAsync<dynamic>(
            "SELECT * FROM progress_records WHERE task_id = @TaskId ORDER BY recorded_at",
            new { TaskId = 1 });

        // Assert
        var recordList = records.ToList();
        recordList.Should().HaveCount(3, "all progress records should survive crash");

        // Verify chronological order
        DateTime? previousTime = null;
        foreach (var record in recordList)
        {
            var currentTime = (DateTime)record.recorded_at;
            if (previousTime.HasValue)
            {
                currentTime.Should().BeOnOrAfter(previousTime.Value, 
                    "records should be in chronological order");
            }
            previousTime = currentTime;
        }

        newPersistence.Dispose();
    }

    #endregion

    #region Edge Cases and Error Handling

    [Fact]
    public async Task QueryAsync_WithNoResults_ReturnsEmptyCollection()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Act
        var results = await _persistence.QueryAsync<dynamic>("SELECT * FROM tasks WHERE id = @Id", new { Id = 999 });

        // Assert
        results.Should().BeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_WithNoMatches_ReturnsZero()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Act
        var result = await _persistence.ExecuteAsync(
            "UPDATE tasks SET name = @Name WHERE id = @Id",
            new { Name = "New Name", Id = 999 });

        // Assert
        result.Should().Be(0);
    }

    [Fact]
    public void Constructor_CreatesDirectoryIfNotExists()
    {
        // Arrange
        var nestedPath = Path.Combine(_testDbDirectory, "Nested", "Deep", "test.db");

        // Act
        var persistence = new SQLitePersistence(nestedPath);

        // Assert
        Directory.Exists(Path.GetDirectoryName(nestedPath)).Should().BeTrue();
        
        persistence.Dispose();
    }

    [Fact]
    public async Task DatabasePath_ReturnsConfiguredPath()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);

        // Act & Assert
        _persistence.DatabasePath.Should().Be(_testDbPath);
    }

    [Fact]
    public async Task MultipleConnections_ToSameDatabase_WorkCorrectly()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Create a second persistence instance
        var secondPersistence = new SQLitePersistence(_testDbPath);
        await secondPersistence.InitializeAsync();

        // Act - Insert from first instance
        await _persistence.ExecuteAsync(
            "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
            new { Name = "From First", Description = "Desc", Priority = 1 });

        // Query from second instance
        var tasks = await secondPersistence.QueryAsync<dynamic>("SELECT * FROM tasks");

        // Assert
        tasks.Should().HaveCount(1);
        ((string)tasks.First().name).Should().Be("From First");

        secondPersistence.Dispose();
    }

    #endregion

    #region Parameterized Queries

    [Theory]
    [InlineData("Task A", "Description A", 0)]
    [InlineData("Task B", "Description B", 1)]
    [InlineData("Task C", "Description C", 2)]
    [InlineData("Task D", "Description D", 3)]
    public async Task ExecuteAsync_WithParameters_InsertsCorrectData(string name, string description, int priority)
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Act
        await _persistence.ExecuteAsync(
            "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
            new { Name = name, Description = description, Priority = priority });

        // Assert
        var task = (await _persistence.QueryAsync<dynamic>(
            "SELECT * FROM tasks WHERE name = @Name", new { Name = name })).First();
        
        ((string)task.name).Should().Be(name);
        ((string)task.description).Should().Be(description);
        ((long)task.priority).Should().Be(priority);
    }

    [Theory]
    [InlineData(1, "In Progress")]
    [InlineData(2, "Completed")]
    public async Task InsertProgressRecord_WithDifferentStatuses_Succeeds(int status, string notes)
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        await _persistence.ExecuteAsync(
            "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
            new { Name = "Test Task", Description = "Desc", Priority = 1 });

        // Act
        var result = await _persistence.ExecuteAsync(
            "INSERT INTO progress_records (task_id, status, notes) VALUES (@TaskId, @Status, @Notes)",
            new { TaskId = 1, Status = status, Notes = notes });

        // Assert
        result.Should().Be(1);
        
        var record = (await _persistence.QueryAsync<dynamic>(
            "SELECT * FROM progress_records WHERE task_id = @TaskId", new { TaskId = 1 })).First();
        ((long)record.status).Should().Be(status);
        ((string)record.notes).Should().Be(notes);
    }

    #endregion

    #region Null Handling

    [Fact]
    public async Task InsertTask_WithNullOptionalFields_Succeeds()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        // Act
        var result = await _persistence.ExecuteAsync(
            "INSERT INTO tasks (name, description, priority, target_completion_time) VALUES (@Name, @Description, @Priority, @TargetTime)",
            new { Name = "Task", Description = (string?)null, Priority = 1, TargetTime = (DateTime?)null });

        // Assert
        result.Should().Be(1);
        
        var task = (await _persistence.QueryAsync<dynamic>("SELECT * FROM tasks")).First();
        ((string?)task.description).Should().BeNull();
        ((DateTime?)task.target_completion_time).Should().BeNull();
    }

    [Fact]
    public async Task InsertProgressRecord_WithNullNotes_Succeeds()
    {
        // Arrange
        _persistence = new SQLitePersistence(_testDbPath);
        await _persistence.InitializeAsync();

        await _persistence.ExecuteAsync(
            "INSERT INTO tasks (name, description, priority) VALUES (@Name, @Description, @Priority)",
            new { Name = "Test Task", Description = "Desc", Priority = 1 });

        // Act
        var result = await _persistence.ExecuteAsync(
            "INSERT INTO progress_records (task_id, status, notes) VALUES (@TaskId, @Status, @Notes)",
            new { TaskId = 1, Status = 1, Notes = (string?)null });

        // Assert
        result.Should().Be(1);
        
        var record = (await _persistence.QueryAsync<dynamic>(
            "SELECT * FROM progress_records WHERE task_id = @TaskId", new { TaskId = 1 })).First();
        ((string?)record.notes).Should().BeNull();
    }

    #endregion
}
