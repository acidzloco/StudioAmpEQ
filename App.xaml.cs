using System;
using System.Linq;
using System.Windows;

namespace StudioAmpEQ;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase)))
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (MainWindow != null)
                    MainWindow.WindowState = WindowState.Minimized;
            });
        }
    }
}
