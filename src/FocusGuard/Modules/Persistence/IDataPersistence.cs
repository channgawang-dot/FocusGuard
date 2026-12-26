using System.Data;

namespace FocusGuard.Modules.Persistence;

/// <summary>
/// Interface for data persistence operations using SQLite
/// </summary>
public interface IDataPersistence
{
    /// <summary>
    /// Initializes the database schema
    /// </summary>
    Task InitializeAsync();

    /// <summary>
    /// Executes a query and returns mapped results
    /// </summary>
    Task<IEnumerable<T>> QueryAsync<T>(string sql, object? param = null);

    /// <summary>
    /// Executes a command and returns affected rows
    /// </summary>
    Task<int> ExecuteAsync(string sql, object? param = null);

    /// <summary>
    /// Executes a scalar query and returns the first result
    /// </summary>
    Task<T?> ExecuteScalarAsync<T>(string sql, object? param = null);

    /// <summary>
    /// Executes a transaction with multiple commands
    /// </summary>
    Task TransactionAsync(Action<IDbTransaction> action);

    /// <summary>
    /// Gets the database file path
    /// </summary>
    string DatabasePath { get; }
}
