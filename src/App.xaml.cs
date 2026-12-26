using System.IO;
using System.Windows;

namespace SensorWidget;

/// <summary>
/// JinnSensorWidget.exe                      starts the widget
///   --settings                              also opens the settings
///   --quit                                  closes the running widget (used by the installer)
///   --startup on|off                        starts with Windows or not (used by the installer)
///   --report file.txt                       writes a list of all sensors, for problem reports
///   --demo file.png, --demo-laptop file.png   saves a picture with made-up readings
/// </summary>
public partial class App : System.Windows.Application
{
    // Also used by the version before the Jinn Widgets name, so the two never run together.
    private const string InstanceName = "SensorWidget.SingleInstance", QuitName = "JinnSensorWidget.Quit";

    private Mutex? _single;
    private EventWaitHandle? _quit;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string[] args = e.Args;
        if (args.Length > 0 && args[0] != "--settings")
        {
            int code;
            try { code = RunCommand(args[0], args.ElementAtOrDefault(1) ?? "") ? 0 : 1; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { code = 1; }
            Shutdown(code);
            return;
        }

        _single = new Mutex(true, InstanceName, out bool first);
        if (!first)
        {
            Shutdown();
            return;
        }
        _quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitName);
        ThreadPool.RegisterWaitForSingleObject(_quit, (_, _) => Dispatcher.BeginInvoke(() => MainWindow?.Close()), null, Timeout.Infinite, true);

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        if (args.Length > 0) window.OpenSettings();
    }

    private static bool RunCommand(string command, string value)
    {
        switch (command)
        {
            case "--quit":
                if (!EventWaitHandle.TryOpenExisting(QuitName, out EventWaitHandle? quit)) return true;
                using (quit) quit.Set();
                for (int i = 0; i < 100; i++)
                {
                    if (!Mutex.TryOpenExisting(InstanceName, out Mutex? running)) return true;
                    running.Dispose();
                    Thread.Sleep(100);
                }
                return false;
            case "--startup" when value is "on" or "off":
                return value == "on" ? StartupTask.Enable() : StartupTask.Disable();
            case "--report" when value != "":
                File.WriteAllText(value, SensorService.Report());
                return true;
            case "--demo" or "--demo-laptop" when value != "":
                var window = new MainWindow(demo: true);
                window.Show();
                window.SaveDemo(value, command == "--demo-laptop");
                window.Close();
                return true;
            default:
                return false;
        }
    }
}
