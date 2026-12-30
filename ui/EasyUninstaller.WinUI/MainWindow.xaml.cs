using System.Diagnostics;
using System.Runtime.InteropServices;
using EasyUninstaller.WinUI.Pages;
using EasyUninstaller.WinUI.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
using WinRT.Interop;

namespace EasyUninstaller.WinUI;

public sealed partial class MainWindow : Window
{
    private const int SW_SHOWNORMAL = 1;
    private const int SW_RESTORE = 9;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private static readonly IntPtr HWND_NOTOPMOST = new(-2);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("user32.dll")]
    private static extern void SwitchToThisWindow(IntPtr hWnd, bool fAltTab);

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            if (File.Exists(iconPath))
            {
                AppWindow.SetIcon(iconPath);
            }
            AppWindow.Resize(new SizeInt32(1280, 820));
        }
        catch
        {
            // Ignore icon/resize failures on restricted displays
        }

        ElevationInfoBar.IsOpen = !AppState.Current.EngineInfo.IsAdmin;

        AppState.Current.NavigateToLeftoversRequested += OnNavigateToLeftoversRequested;
        AppState.Current.CloseLeftoversRequested += OnCloseLeftoversRequested;

        NavView.SelectedItem = AppsNavItem;
        ContentFrame.Navigate(typeof(AppsPage));
    }

    /// <summary>
    /// Ensures the window opens restored and in the foreground even when launched
    /// via the elevated Windows Scheduled Task (which otherwise can start minimized/backgrounded).
    /// </summary>
    public void BringToFrontOnLaunch()
    {
        EnsureVisibleAndForeground();

        // Run a follow-up pass after the first WinUI frame in case Task Scheduler's
        // initial STARTUPINFO show state minimized or backgrounded the window during activation.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            EnsureVisibleAndForeground();
        });

        _ = Task.Delay(150).ContinueWith(_ =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                EnsureVisibleAndForeground();
            });
        }, TaskScheduler.Default);
    }

    private void EnsureVisibleAndForeground()
    {
        try
        {
            if (AppWindow.Presenter is OverlappedPresenter presenter &&
                presenter.State == OverlappedPresenterState.Minimized)
            {
                presenter.Restore();
            }

            AppWindow.Show(true);

            var hwnd = WindowNative.GetWindowHandle(this);
            if (hwnd == IntPtr.Zero) return;

            ShowWindow(hwnd, IsIconic(hwnd) ? SW_RESTORE : SW_SHOWNORMAL);
            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);

            if (GetForegroundWindow() != hwnd)
            {
                // Briefly raise Z-order and immediately clear TOPMOST so Windows brings the
                // Task-Scheduler-launched window cleanly into view without keeping it pinned on top.
                SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                SwitchToThisWindow(hwnd, true);
                SetForegroundWindow(hwnd);
            }
        }
        catch
        {
            // Ignore foreground focus restrictions
        }
    }

    public void UpdateLeftoversBadge(int count)
    {
        if (count > 0)
        {
            LeftoversBadge.Value = count;
            LeftoversBadge.Visibility = Visibility.Visible;
        }
        else
        {
            LeftoversBadge.Value = 0;
            LeftoversBadge.Visibility = Visibility.Collapsed;
        }
    }

    private void OnNavigateToLeftoversRequested()
    {
        LeftoversNavItem.Visibility = Visibility.Visible;
        UpdateLeftoversBadge(AppState.Current.DetectedLeftovers.Count);
        NavView.SelectedItem = LeftoversNavItem;
        ContentFrame.Navigate(typeof(LeftoversPage));
    }

    private void OnCloseLeftoversRequested()
    {
        UpdateLeftoversBadge(0);
        LeftoversNavItem.Visibility = Visibility.Collapsed;
        NavView.SelectedItem = AppsNavItem;
        ContentFrame.Navigate(typeof(AppsPage));
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.IsSettingsSelected)
        {
            ContentFrame.Navigate(typeof(SettingsPage));
            return;
        }

        if (args.SelectedItemContainer is NavigationViewItem item && item.Tag is string tag)
        {
            switch (tag)
            {
                case "apps":
                    ContentFrame.Navigate(typeof(AppsPage));
                    break;
                case "leftovers":
                    ContentFrame.Navigate(typeof(LeftoversPage));
                    break;
                case "startup":
                    ContentFrame.Navigate(typeof(StartupPage));
                    break;
            }
        }
    }

    private void RestartAsAdmin_Click(object sender, RoutedEventArgs e)
    {
        TryRestartElevated();
    }

    public static void TryRestartElevated()
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath)) return;

            Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = "--no-elevate",
                UseShellExecute = true,
                Verb = "runas"
            });
            Application.Current.Exit();
        }
        catch
        {
            // User declined UAC prompt
        }
    }
}
