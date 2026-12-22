using System;
using System.Threading;

namespace DeskBot.App.Infrastructure.Windows;

/// <summary>One DeskBot per Windows session. A second launch asks the first one to come forward.</summary>
internal sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\DeskBot.SingleInstance";
    private const string SignalName = @"Local\DeskBot.Activate";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _signal;
    private RegisteredWaitHandle? _wait;

    private SingleInstance(Mutex mutex)
    {
        _mutex = mutex;
        _signal = new EventWaitHandle(false, EventResetMode.AutoReset, SignalName);
    }

    /// <summary>Null when another instance already runs; it has then been signalled.</summary>
    public static SingleInstance? Acquire()
    {
        var mutex = new Mutex(true, MutexName, out var created);
        if (created) return new SingleInstance(mutex);
        mutex.Dispose();
        // The user started this process, so it may hand its right to take the focus to the first one.
        NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
        if (EventWaitHandle.TryOpenExisting(SignalName, out var signal))
            using (signal) signal.Set();
        return null;
    }

    public static bool IsRunning()
    {
        if (!Mutex.TryOpenExisting(MutexName, out var mutex)) return false;
        mutex.Dispose();
        return true;
    }

    /// <param name="activated">Called on a thread-pool thread.</param>
    public void Listen(Action activated) =>
        _wait = ThreadPool.RegisterWaitForSingleObject(_signal, (_, _) => activated(), null, Timeout.Infinite, executeOnlyOnce: false);

    public void Dispose()
    {
        _wait?.Unregister(null);
        _signal.Dispose();
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
