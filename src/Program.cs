using System;
using System.Threading;
using System.Windows;

namespace MinimalAi;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        // One running copy per user. A second launch brings a window of the first forward and leaves.
        using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\MinimalAI.Wake", out bool first);
        if (!first) { wake.Set(); return 0; }

        var app = new Application { ShutdownMode = ShutdownMode.OnLastWindowClose };
        // A bug in one tab should never take the windows down.
        app.DispatcherUnhandledException += (_, e) => { e.Handled = true; };
        app.SessionEnding += (_, _) => Hub.Leaving = true;

        Hub.Start();
        var listener = new Thread(() =>
        {
            while (wake.WaitOne()) app.Dispatcher.BeginInvoke(new Action(Hub.ComeForward));
        }) { IsBackground = true };
        listener.Start();

        return app.Run();
    }
}
