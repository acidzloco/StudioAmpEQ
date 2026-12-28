using System;
using System.Linq;
using System.Threading;
using System.Windows;

namespace StudioAmpEQ;

public partial class App : Application
{
    private const string MutexName = @"Local\StudioAmpPRO10_SingleInstance_Mutex";
    private const string WakeEventName = @"Local\StudioAmpPRO10_ShowWindow_Event";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _wakeEvent;
    private volatile bool _stopWakeListener;

    public static bool StartMinimizedToTray { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        StartMinimizedToTray = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));

        _instanceMutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            // Another instance is already running (likely in tray) -> signal it to restore!
            try
            {
                using var ev = EventWaitHandle.OpenExisting(WakeEventName);
                ev.Set();
            }
            catch { }
            Shutdown();
            return;
        }

        _wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);
        var listener = new Thread(() =>
        {
            while (!_stopWakeListener)
            {
                if (_wakeEvent.WaitOne(500) && !_stopWakeListener)
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (MainWindow is MainWindow mw)
                            mw.RestoreFromTray();
                    });
                }
            }
        })
        {
            IsBackground = true,
            Name = "SingleInstance-WakeListener"
        };
        listener.Start();

        SessionEnding += (_, _) =>
        {
            if (MainWindow is MainWindow mw)
                mw.ExitFromTray();
        };

        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _stopWakeListener = true;
        try { _wakeEvent?.Set(); } catch { }
        _wakeEvent?.Dispose();
        try { _instanceMutex?.ReleaseMutex(); } catch { }
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }
}
