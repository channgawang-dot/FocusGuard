using System.Diagnostics;
using FocusGuard.Models;
using FocusGuard.Modules.Configuration;
using FocusGuard.Modules.Overlay;
using FocusGuard.Modules.Persistence;
using FocusGuard.Modules.Startup;
using FocusGuard.Modules.Tasks;
using FocusGuard.Modules.Timing;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace FocusGuard;

internal static class Program
{
    private static IServiceProvider? _serviceProvider;
    private static NotifyIcon? _notifyIcon;

    [STAThread]
    static void Main()
    {
        // Configure Serilog
        var logPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FocusGuard", "logs", "focusguard-.log");

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.File(logPath, rollingInterval: RollingInterval.Day)
            .CreateLogger();

        Log.Information("FocusGuard starting...");

        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        try
        {
            // Configure dependency injection
            var services = new ServiceCollection();
            ConfigureServices(services);
            _serviceProvider = services.BuildServiceProvider();

            // Create system tray icon
            CreateNotifyIcon();

            // Initialize the application
            var startupManager = _serviceProvider.GetRequiredService<IStartupManager>();
            startupManager.InitializeAsync().Wait();

            // Register for startup if not already registered
            if (!startupManager.IsRegisteredForStartup)
            {
                startupManager.RegisterStartupAsync().Wait();
            }

            // Run the application (hidden, with system tray icon)
            Application.Run();
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Application terminated unexpectedly");
            MessageBox.Show($"Fatal error: {ex.Message}", "FocusGuard Error", 
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            Log.CloseAndFlush();
            _notifyIcon?.Dispose();
        }
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        // Configuration
        var config = new AppConfiguration();
        services.AddSingleton(config);

        // Persistence
        services.AddSingleton<IDataPersistence>(sp => 
            new SQLitePersistence(config.DatabasePath));

        // Modules
        services.AddSingleton<ITaskManager, TaskManager>();
        services.AddSingleton<ITimingEngine>(sp => 
            new TimingEngine(config.IntervalSeconds));
        services.AddSingleton<IOverlayManager, OverlayManager>();
        services.AddSingleton<IConfigurationManager>(sp =>
            new ConfigurationManager(
                sp.GetRequiredService<IDataPersistence>(),
                sp.GetRequiredService<ITimingEngine>(),
                config));
        services.AddSingleton<IStartupManager>(sp =>
            new StartupManager(
                sp.GetRequiredService<IDataPersistence>(),
                sp.GetRequiredService<ITaskManager>(),
                sp.GetRequiredService<ITimingEngine>(),
                sp.GetRequiredService<IOverlayManager>(),
                sp.GetRequiredService<IConfigurationManager>()));
    }

    private static void CreateNotifyIcon()
    {
        _notifyIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "FocusGuard",
            Visible = true
        };

        var contextMenu = new ContextMenuStrip();

        contextMenu.Items.Add("Show Tasks", null, (s, e) => ShowTaskWindow());
        contextMenu.Items.Add("Settings", null, (s, e) => ShowSettingsWindow());
        contextMenu.Items.Add("-");
        contextMenu.Items.Add("Exit", null, (s, e) => ExitApplication());

        _notifyIcon.ContextMenuStrip = contextMenu;

        // Double-click shows tasks
        _notifyIcon.DoubleClick += (s, e) => ShowTaskWindow();
    }

    private static void ShowTaskWindow()
    {
        Log.Information("Showing task window from system tray");
        // TODO: Implement task management window
        MessageBox.Show("Task management window coming soon!", "FocusGuard", 
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static void ShowSettingsWindow()
    {
        Log.Information("Showing settings window from system tray");
        // TODO: Implement settings window
        MessageBox.Show("Settings window coming soon!", "FocusGuard", 
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static void ExitApplication()
    {
        Log.Information("Exiting application from system tray");
        _notifyIcon?.Dispose();
        Application.Exit();
    }
}
