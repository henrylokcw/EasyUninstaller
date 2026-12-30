using System.Diagnostics;
using System.Runtime.InteropServices;
using EasyUninstaller.WinUI.Services;
using Microsoft.UI.Xaml;

namespace EasyUninstaller.WinUI;

public partial class App : Application
{
    public static MainWindow? MainWindowInstance { get; private set; }
    private const string ElevatedTaskName = @"\EasyUninstaller\LaunchElevated";
    private const int ASFW_ANY = -1;

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int dwProcessId);

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        AppState.Current.Initialize();

        // If installed with the no-UAC Scheduled Task and launched non-elevated,
        // hand off silently to the elevated Scheduled Task so Windows grants full admin with zero UAC prompt.
        var cmdArgs = Environment.GetCommandLineArgs();
        bool skipAutoElevate = cmdArgs.Any(a => a.Equals("--no-elevate", StringComparison.OrdinalIgnoreCase));

        if (!AppState.Current.EngineInfo.IsAdmin && !skipAutoElevate && TryLaunchViaElevatedTask())
        {
            Exit();
            return;
        }

        MainWindowInstance = new MainWindow();
        AppState.Current.Theme.Initialize(MainWindowInstance, AppState.Current.Settings.Theme);
        MainWindowInstance.Activate();
        MainWindowInstance.BringToFrontOnLaunch();
    }

    private static bool TryLaunchViaElevatedTask()
    {
        try
        {
            // Explicitly allow the elevated instance spawned by Task Scheduler to take foreground focus.
            AllowSetForegroundWindow(ASFW_ANY);

            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = $"/Run /TN \"{ElevatedTaskName}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (proc is null) return false;
            if (!proc.WaitForExit(4000)) return false;
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
