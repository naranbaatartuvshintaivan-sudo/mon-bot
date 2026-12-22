using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using DeskBot.App.Infrastructure;
using DeskBot.App.Infrastructure.Windows;
using DeskBot.App.Services;
using DeskBot.App.Services.Voice;
using DeskBot.App.UI.Controls;
using DeskBot.App.UI.Windows;
using DeskBot.Core.Settings;
using Microsoft.Extensions.DependencyInjection;
using Velopack;

namespace DeskBot.App;

public partial class App : Application
{
    private SingleInstance? _instance;
    private ServiceProvider? _services;
    private bool _exiting;

    [STAThread]
    private static void Main()
    {
        // During install, update and uninstall Velopack starts this exe with its own arguments and Run() ends the process.
        VelopackApp.Build()
            .SetAutoApplyOnStartup(!SingleInstance.IsRunning()) // a second launch must not replace files under the first one
            .OnBeforeUninstallFastCallback(_ => StartupRegistration.Apply(false))
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args is ["--export-face-sheet", var folder])
        {
            Shutdown(ExportFaceSheet(folder));
            return;
        }

        _instance = SingleInstance.Acquire();
        if (_instance is null)
        {
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, a) =>
        {
            OnUiException(a.Exception);
            a.Handled = true;
        };
        // The tray menu is WinForms: without this, its errors open a modal dialog instead of reaching the log.
        System.Windows.Forms.Application.ThreadException += (_, a) => OnUiException(a.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, a) => CrashLog.Write("Fatal exception", a.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, a) => { CrashLog.Write("Task exception", a.Exception); a.SetObserved(); };

        base.OnStartup(e);

        var sc = new ServiceCollection();
        sc.AddSingleton<SettingsService>();
        sc.AddSingleton(sp => sp.GetRequiredService<SettingsService>().Settings);
        sc.AddSingleton(_ => new MediaService(Dispatcher));
        sc.AddSingleton<SystemMonitorService>();
        sc.AddSingleton<ReminderService>();
        sc.AddSingleton<CompanionBrain>();
        sc.AddSingleton<VoiceService>();
        sc.AddSingleton<UpdateService>();
        sc.AddSingleton<AppServices>();
        sc.AddSingleton<IslandWindow>();
        sc.AddSingleton<TrayService>();
        _services = sc.BuildServiceProvider();

        var settings = _services.GetRequiredService<AppSettings>();
        settings.PropertyChanged += OnSettingsChanged;
        if (settings.StartWithWindows) StartupRegistration.Apply(true);

        var island = _services.GetRequiredService<IslandWindow>();
        var tray = _services.GetRequiredService<TrayService>();
        var updates = _services.GetRequiredService<UpdateService>();
        island.ExitRequested += () => ExitApp();
        tray.ExitRequested += () => ExitApp();
        updates.RestartRequested += () => ExitApp(restart: true);

        island.Show();
        tray.Show();
        _instance.Listen(() => Dispatcher.BeginInvoke(island.OpenControlCenter));

        _services.GetRequiredService<SystemMonitorService>().Start();
        _services.GetRequiredService<ReminderService>().Start();
        _services.GetRequiredService<CompanionBrain>().Start();
        _ = _services.GetRequiredService<MediaService>().InitAsync();

        updates.Start();

        CrashLog.Write($"DeskBot {updates.CurrentVersion} started");
    }

    /// <summary>One failed action must not take the companion down.</summary>
    private void OnUiException(Exception ex)
    {
        CrashLog.Write("UI exception", ex);
        _services?.GetService<CompanionBrain>()?.ReportError();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.StartWithWindows) && sender is AppSettings s)
            StartupRegistration.Apply(s.StartWithWindows);
    }

    private static int ExportFaceSheet(string folder)
    {
        try
        {
            FaceSheetExporter.Export(folder);
            return 0;
        }
        catch (Exception ex)
        {
            CrashLog.Write("Face sheet export failed", ex);
            return 1;
        }
    }

    private void ExitApp(bool restart = false)
    {
        if (_exiting) return;
        _exiting = true;
        try
        {
            _services?.GetService<SettingsService>()?.Flush();
            _services?.GetService<VoiceService>()?.Stop();
            _services?.GetService<IslandWindow>()?.Close(); // releases the hotkey and timers
        }
        catch (Exception ex) { CrashLog.Write("Exit алдаа", ex); }
        // Only here, not in OnExit: at sign-out Windows could stop the updater halfway. The next start applies it then.
        _services?.GetService<UpdateService>()?.ApplyAfterExit(restart);
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _services?.Dispose(); } // Tray icon, media, timer-уудыг dispose
        catch (Exception ex) { CrashLog.Write("Dispose алдаа", ex); }
        _instance?.Dispose();
        base.OnExit(e);
    }
}
