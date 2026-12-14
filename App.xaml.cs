using System.Threading;
using System.Windows;

namespace Ember;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    const string InstanceMutexName = @"Local\EmberPoE2.SingleInstance";
    const string ShowEventName = @"Local\EmberPoE2.ShowInstance";

    Mutex? singleInstance;
    EventWaitHandle? showSignal;
    RegisteredWaitHandle? signalWait;

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) =>
        {
            Diagnostics.Write("UI thread", args.Exception);
            args.Handled = true;
            MessageBox.Show(
                "Ember hit an unexpected error. Details were saved locally in:\n\n" + Diagnostics.LogPath +
                "\n\nThe window is still open. If something looks wrong, restart Ember.",
                "Ember", MessageBoxButton.OK, MessageBoxImage.Warning);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception error) Diagnostics.Write("AppDomain", error);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Diagnostics.Write("Background task", args.Exception);
            args.SetObserved();
        };

        singleInstance = new Mutex(true, InstanceMutexName, out bool isFirst);
        if (!isFirst)
        {
            try
            {
                using var existing = EventWaitHandle.OpenExisting(ShowEventName);
                existing.Set();
            }
            catch { }
            singleInstance.Dispose();
            singleInstance = null;
            Shutdown(0);
            return;
        }

        showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        signalWait = ThreadPool.RegisterWaitForSingleObject(
            showSignal,
            (_, _) => Dispatcher.BeginInvoke(() => (MainWindow as MainWindow)?.RestoreOverlay()),
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);

        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        signalWait?.Unregister(null);
        showSignal?.Dispose();
        if (singleInstance != null)
        {
            try { singleInstance.ReleaseMutex(); } catch { }
            singleInstance.Dispose();
        }
        base.OnExit(e);
    }
}

