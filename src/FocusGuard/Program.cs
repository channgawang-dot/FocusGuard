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
    private static MainForm? _mainForm;
    private static ApplicationContext? _appContext;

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
            // Ensure we have a synchronization context for UI operations
            WindowsFormsSynchronizationContext.AutoInstall = true;
            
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

            // Use ApplicationContext to run without a visible main form
            // This ensures we have a proper synchronization context
            _appContext = new ApplicationContext();
            
            // Run the application (hidden, with system tray icon)
            Application.Run(_appContext);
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
        Log.Information("Showing main window from system tray");
        
        if (_mainForm == null || _mainForm.IsDisposed)
        {
            var taskManager = _serviceProvider!.GetRequiredService<ITaskManager>();
            var configManager = _serviceProvider.GetRequiredService<IConfigurationManager>();
            var timingEngine = _serviceProvider.GetRequiredService<ITimingEngine>();
            var overlayManager = _serviceProvider.GetRequiredService<IOverlayManager>();
            _mainForm = new MainForm(taskManager, configManager, timingEngine, overlayManager);
        }
        
        _mainForm.Show();
        _mainForm.Activate();
    }

    private static void ShowSettingsWindow()
    {
        Log.Information("Showing settings from system tray");
        ShowTaskWindow();
        
        // Switch to Settings tab
        if (_mainForm != null && !_mainForm.IsDisposed)
        {
            var mainFormType = _mainForm.GetType();
            var tabControlField = mainFormType.GetField("_tabControl", 
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (tabControlField?.GetValue(_mainForm) is TabControl tabControl)
            {
                tabControl.SelectedIndex = 1; // Settings tab
            }
        }
    }

    private static void ExitApplication()
    {
        Log.Information("Exiting application from system tray");
        _notifyIcon?.Dispose();
        Application.Exit();
    }
}
