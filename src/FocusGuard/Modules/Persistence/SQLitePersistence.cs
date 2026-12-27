using System.Data;
using System.Data.SQLite;
using Dapper;
using Serilog;

namespace FocusGuard.Modules.Persistence;

/// <summary>
/// SQLite-based implementation of data persistence
/// </summary>
public class SQLitePersistence : IDataPersistence, IDisposable
{
    static SQLitePersistence()
    {
        // Schema columns are snake_case (current_status, task_id, recorded_at).
        DefaultTypeMap.MatchNamesWithUnderscores = true;
    }

    private readonly string _databasePath;
    private SQLiteConnection? _connection;
    private bool _disposed;

    public string DatabasePath => _databasePath;

    public SQLitePersistence(string databasePath)
    {
        _databasePath = databasePath;
        EnsureDirectoryExists();
    }

    private void EnsureDirectoryExists()
    {
        var directory = Path.GetDirectoryName(_databasePath);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    private async Task<SQLiteConnection> GetConnectionAsync()
    {
        if (_connection == null)
        {
            var connectionString = new SQLiteConnectionStringBuilder
            {
                DataSource = _databasePath,
                Version = 3,
                JournalMode = SQLiteJournalModeEnum.Wal, // Enable WAL for crash recovery
                SyncMode = SynchronizationModes.Normal,
                ForeignKeys = true // Enable foreign key constraints for ON DELETE CASCADE
            }.ToString();

            _connection = new SQLiteConnection(connectionString);
            await _connection.OpenAsync();
            Log.Information("SQLite database opened at {Path}", _databasePath);
        }
        return _connection;
    }

    public async Task InitializeAsync()
    {
        var connection = await GetConnectionAsync();
        
        var createTablesSql = @"
            CREATE TABLE IF NOT EXISTS tasks (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL,
                description TEXT,
                priority INTEGER NOT NULL DEFAULT 1,
                target_completion_time DATETIME,
                current_status INTEGER NOT NULL DEFAULT 0,
                progress_percentage INTEGER NOT NULL DEFAULT 0,
                created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
            );

            CREATE TABLE IF NOT EXISTS progress_records (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                task_id INTEGER NOT NULL,
                status INTEGER NOT NULL,
                progress_percentage INTEGER NOT NULL DEFAULT 0,
                notes TEXT,
                recorded_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                FOREIGN KEY (task_id) REFERENCES tasks(id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS configuration (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL,
                updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
            );

            CREATE INDEX IF NOT EXISTS idx_progress_records_task_id ON progress_records(task_id);
            CREATE INDEX IF NOT EXISTS idx_progress_records_recorded_at ON progress_records(recorded_at);
        ";

        await connection.ExecuteAsync(createTablesSql);
        
        // Migration: Add progress_percentage column if it doesn't exist
        await MigrateAddProgressPercentageAsync(connection);
        
        Log.Information("Database schema initialized");
    }

    private async Task MigrateAddProgressPercentageAsync(SQLiteConnection connection)
    {
        // Check if progress_percentage column exists in tasks table
        var columns = await connection.QueryAsync<string>(
            "SELECT name FROM pragma_table_info('tasks')");
        
        if (!columns.Any(c => c == "progress_percentage"))
        {
            Log.Information("Migrating database: adding progress_percentage column to tasks");
            await connection.ExecuteAsync(
                "ALTER TABLE tasks ADD COLUMN progress_percentage INTEGER NOT NULL DEFAULT 0");
        }
        
        // Check if progress_percentage column exists in progress_records table
        var progressColumns = await connection.QueryAsync<string>(
            "SELECT name FROM pragma_table_info('progress_records')");
        
        if (!progressColumns.Any(c => c == "progress_percentage"))
        {
            Log.Information("Migrating database: adding progress_percentage column to progress_records");
            await connection.ExecuteAsync(
                "ALTER TABLE progress_records ADD COLUMN progress_percentage INTEGER NOT NULL DEFAULT 0");
        }
    }

    public async Task<IEnumerable<T>> QueryAsync<T>(string sql, object? param = null)
    {
        var connection = await GetConnectionAsync();
        return await connection.QueryAsync<T>(sql, param);
    }

    public async Task<int> ExecuteAsync(string sql, object? param = null)
    {
        var connection = await GetConnectionAsync();
        return await connection.ExecuteAsync(sql, param);
    }

    public async Task<T?> ExecuteScalarAsync<T>(string sql, object? param = null)
    {
        var connection = await GetConnectionAsync();
        var result = await connection.ExecuteScalarAsync<T>(sql, param);
        return result;
    }

    public async Task TransactionAsync(Action<IDbTransaction> action)
    {
        var connection = await GetConnectionAsync();
        using var transaction = connection.BeginTransaction();
        try
        {
            action(transaction);
            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _connection?.Close();
            _connection?.Dispose();
            _disposed = true;
        }
    }
}
