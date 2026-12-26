using Microsoft.Win32;

namespace FocusGuard.Modules.Startup;

/// <summary>
/// Read/write access to the Windows per-user Run key used for login startup.
/// Production uses <see cref="WindowsStartupRegistry"/>. Tests supply a fake.
/// </summary>
internal interface IStartupRegistry
{
    /// <summary>
    /// Returns the stored command for <paramref name="name"/>, or null when absent.
    /// </summary>
    object? GetValue(string name);

    /// <summary>
    /// Stores <paramref name="value"/> under <paramref name="name"/>.
    /// </summary>
    void SetValue(string name, string value);

    /// <summary>
    /// Removes <paramref name="name"/>. Missing key or value is not an error.
    /// </summary>
    void DeleteValue(string name);
}

/// <summary>
/// HKCU\Software\Microsoft\Windows\CurrentVersion\Run.
/// </summary>
internal sealed class WindowsStartupRegistry : IStartupRegistry
{
    internal const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public object? GetValue(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key?.GetValue(name);
    }

    public void SetValue(string name, string value)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        if (key == null)
        {
            throw new InvalidOperationException("Could not open registry key for startup registration");
        }

        key.SetValue(name, value);
    }

    public void DeleteValue(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        if (key == null)
        {
            return;
        }

        key.DeleteValue(name, throwOnMissingValue: false);
    }
}
