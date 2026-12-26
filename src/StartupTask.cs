using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace SensorWidget;

/// <summary>Start with Windows. A scheduled task is used because the widget needs administrator rights.</summary>
public static class StartupTask
{
    private const string Name = "Jinn Sensor Widget";
    private const string OldName = "SensorWidget"; // before the Jinn Widgets name

    public static bool IsEnabled() => Run("/Query", "/TN", Name);

    public static bool Enable()
    {
        string user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        string exe = SecurityElement.Escape(Environment.ProcessPath!);
        // ExecutionTimeLimit PT0S: otherwise Windows would stop the widget after 3 days.
        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId><Delay>PT10S</Delay></LogonTrigger></Triggers>
              <Principals><Principal id="Author"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
              </Settings>
              <Actions Context="Author"><Exec><Command>{exe}</Command></Exec></Actions>
            </Task>
            """;
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode);
            if (!Run("/Create", "/F", "/TN", Name, "/XML", file)) return false;
            // Otherwise the old copy would start as well.
            if (Run("/Query", "/TN", OldName)) Run("/Delete", "/F", "/TN", OldName);
            return true;
        }
        finally
        {
            File.Delete(file);
        }
    }

    public static bool Disable() => !IsEnabled() || Run("/Delete", "/F", "/TN", Name);

    private static bool Run(params string[] arguments)
    {
        var info = new ProcessStartInfo("schtasks.exe") { UseShellExecute = false, CreateNoWindow = true };
        foreach (string argument in arguments) info.ArgumentList.Add(argument);
        using Process? process = Process.Start(info);
        return process != null && process.WaitForExit(10000) && process.ExitCode == 0;
    }
}
