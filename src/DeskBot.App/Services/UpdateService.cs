using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Threading;
using DeskBot.App.Infrastructure;
using DeskBot.Core.Settings;
using DeskBot.Core.Updates;
using Velopack;
using Velopack.Sources;

namespace DeskBot.App.Services;

public enum UpdateState
{
    /// <summary>Started from an unpacked zip or a developer build: nothing here can replace the files.</summary>
    NotInstalled,
    Idle,
    Checking,
    Downloading,
    UpToDate,
    Ready,
    Failed,
}

/// <summary>
/// Finds and downloads new versions in the background. A downloaded version is put in place when the app closes
/// (or at the next start), never while it is in use. Lives on the UI thread.
/// </summary>
public sealed class UpdateService : IDisposable
{
    private static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan Poll = TimeSpan.FromHours(1);

    private readonly AppSettings _settings;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _timer = new() { Interval = FirstCheckDelay };
    private readonly UpdateManager? _manager;
    private VelopackAsset? _ready;

    public UpdateState State { get; private set; } = UpdateState.NotInstalled;
    /// <summary>Download progress, 0 to 100.</summary>
    public int Progress { get; private set; }
    public string? NewVersion => _ready?.Version.ToString();
    public string CurrentVersion { get; }

    public event Action? Changed;
    /// <summary>The user asked to restart into the new version.</summary>
    public event Action? RestartRequested;

    public UpdateService(AppSettings settings)
    {
        _settings = settings;
        CurrentVersion = Metadata("DisplayVersion");
        try
        {
            var manager = new UpdateManager(Source(Metadata("UpdateFeed")));
            if (manager is { IsInstalled: true, IsPortable: false })
            {
                _manager = manager;
                CurrentVersion = manager.CurrentVersion?.ToString() ?? CurrentVersion;
                _ready = manager.UpdatePendingRestart;
                State = _ready is null ? UpdateState.Idle : UpdateState.Ready;
            }
        }
        catch (Exception ex) { CrashLog.Write("Updater unavailable", ex); }
        _timer.Tick += OnTick;
    }

    public void Start()
    {
        if (_manager is not null) _timer.Start();
    }

    private async void OnTick(object? sender, EventArgs e)
    {
        _timer.Interval = Poll;
        if (UpdateSchedule.IsDue(_settings.AutoUpdate, _settings.LastUpdateCheck, DateTimeOffset.Now)) await CheckAsync();
    }

    /// <summary>Looks for a newer version and downloads it. Never throws.</summary>
    public async Task CheckAsync()
    {
        if (_manager is null || State is UpdateState.Checking or UpdateState.Downloading) return;
        Set(UpdateState.Checking);
        try
        {
            var found = await Task.Run(_manager.CheckForUpdatesAsync);
            if (found is not null && found.TargetFullRelease.Version != _ready?.Version)
            {
                Progress = 0;
                Set(UpdateState.Downloading);
                await Task.Run(() => _manager.DownloadUpdatesAsync(found, p => _dispatcher.BeginInvoke(() => Report(p))));
                _ready = found.TargetFullRelease;
                CrashLog.Write($"Update {_ready.Version} downloaded");
            }
            _settings.LastUpdateCheck = DateTimeOffset.Now;
            Set(_ready is null ? UpdateState.UpToDate : UpdateState.Ready);
        }
        catch (Exception ex)
        {
            // Being offline is normal: no error face, only a line in Settings and in the log.
            CrashLog.Write("Update check failed: " + ex.Message);
            Set(_ready is null ? UpdateState.Failed : UpdateState.Ready);
        }
    }

    public void RequestRestart()
    {
        if (_ready is not null) RestartRequested?.Invoke();
    }

    /// <summary>Hands a downloaded version to the updater, which waits until this process has ended.</summary>
    public void ApplyAfterExit(bool restart)
    {
        if (_manager is null || _ready is null) return;
        try { _manager.WaitExitThenApplyUpdates(_ready, silent: true, restart: restart); }
        catch (Exception ex) { CrashLog.Write("Could not start the updater", ex); }
    }

    private void Report(int percent)
    {
        if (State != UpdateState.Downloading || percent == Progress) return;
        Progress = percent;
        Changed?.Invoke();
    }

    private void Set(UpdateState state)
    {
        State = state;
        Changed?.Invoke();
    }

    /// <summary>The address is fixed at build time, so nothing on the PC can point the updater elsewhere.</summary>
    private static IUpdateSource Source(string feed) =>
        feed.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)
            ? new GithubSource(feed, accessToken: null, prerelease: false)
            : new SimpleWebSource(feed);

    private static string Metadata(string key) =>
        typeof(UpdateService).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == key).Value ?? "";

    public void Dispose() => _timer.Stop();
}
