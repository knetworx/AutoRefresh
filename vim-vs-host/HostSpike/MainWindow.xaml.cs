using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using static HostSpike.NativeMethods;

namespace HostSpike;

public partial class MainWindow : Window
{
    private readonly GvimHost _host;
    private readonly string _logPath = Path.Combine(AppContext.BaseDirectory, "hostspike.log");
    private readonly DispatcherTimer _focusPoll;
    private string _lastFocusLine = "";
    private (int Width, int Height) _containerSize;

    public MainWindow(LaunchOptions options)
    {
        InitializeComponent();

        Log($"HostSpike starting. gvim={options.GvimPath} servername={options.ServerName} log={_logPath}");
        Log($"OS={Environment.OSVersion} 64bit={Environment.Is64BitProcess} WPF DPI at startup pending");

        _host = new GvimHost(options, Log);
        _host.VimExited += (_, code) => { Log($"[event] VimExited code={code}"); UpdateStatus(); };
        _host.ContainerResized += (_, size) => { _containerSize = size; UpdateStatus(); };
        HostSlot.Child = _host;

        Activated += (_, _) => Log("[window] Activated");
        Deactivated += (_, _) => Log("[window] Deactivated (alt-tab away, or another window took foreground)");
        StateChanged += (_, _) => Log($"[window] StateChanged -> {WindowState}");
        Loaded += (_, _) =>
        {
            var dpi = VisualTreeHelper_Dpi();
            Log($"[window] Loaded, WPF DPI scale x={dpi.DpiScaleX:0.00} y={dpi.DpiScaleY:0.00}");
            UpdateStatus();
        };
        Closing += (_, _) => Log("[window] Closing");

        // Polls who actually owns keyboard focus. GetFocus() is per-thread, so we use
        // GetGUIThreadInfo on the foreground thread to see cross-process focus.
        _focusPoll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _focusPoll.Tick += (_, _) => PollFocus();
        _focusPoll.Start();
    }

    private DpiScale VisualTreeHelper_Dpi() => System.Windows.Media.VisualTreeHelper.GetDpi(this);

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Log($"[window] OnDpiChanged {oldDpi.PixelsPerInchX:0} -> {newDpi.PixelsPerInchX:0} ppi. Check that gvim text scales sensibly.");
        UpdateStatus();
    }

    // ---------------------------------------------------------------------------------------------
    // Toolbar actions
    // ---------------------------------------------------------------------------------------------

    private void FocusVim_Click(object sender, RoutedEventArgs e) => _host.FocusVim("button");

    private void Refit_Click(object sender, RoutedEventArgs e) => _host.FitVimToContainer();

    private void ModalDialog_Click(object sender, RoutedEventArgs e)
    {
        Log("[test] modal dialog in 3s: click into gvim and start typing now");
        RunLater(TimeSpan.FromSeconds(3), () =>
        {
            Log("[test] showing modal MessageBox (owner = this window)");
            MessageBox.Show(this,
                "Keep typing in gvim behind this dialog. Does gvim still get keys? Does either process hang?\n\n" +
                "Close this dialog and confirm focus returns to gvim.",
                "HostSpike modal test", MessageBoxButton.OK, MessageBoxImage.Information);
            Log("[test] modal MessageBox closed");
            _host.FocusVim("after modal dialog");
        });
    }

    private void ModelessWindow_Click(object sender, RoutedEventArgs e)
    {
        Log("[test] modeless window in 3s: click into gvim and start typing now");
        RunLater(TimeSpan.FromSeconds(3), () =>
        {
            var w = new Window
            {
                Owner = this,
                Title = "HostSpike modeless test",
                Width = 380,
                Height = 160,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new TextBox
                {
                    Margin = new Thickness(12),
                    AcceptsReturn = true,
                    Text = "This window stole focus. Type here, then click back into gvim.",
                },
            };
            w.Closed += (_, _) => { Log("[test] modeless window closed"); _host.FocusVim("after modeless window"); };
            w.Show();
            Log("[test] modeless window shown");
        });
    }

    private void Detach_Click(object sender, RoutedEventArgs e) => _host.DetachToDesktop("button");

    private void Kill_Click(object sender, RoutedEventArgs e) => _host.KillVim();

    private void RunLater(TimeSpan delay, Action action)
    {
        var t = new DispatcherTimer { Interval = delay };
        t.Tick += (_, _) => { t.Stop(); action(); };
        t.Start();
    }

    // ---------------------------------------------------------------------------------------------
    // Diagnostics
    // ---------------------------------------------------------------------------------------------

    private void PollFocus()
    {
        var fg = GetForegroundWindow();
        var info = new GUITHREADINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<GUITHREADINFO>() };
        var ok = GetGUIThreadInfo(0, ref info);
        var focus = ok ? info.hwndFocus : IntPtr.Zero;

        var line = $"fg=0x{fg:X} ({ClassNameOf(fg)}) focus=0x{focus:X} ({ClassNameOf(focus)})";
        if (line == _lastFocusLine) return;
        _lastFocusLine = line;
        Log($"[focus] {line}");
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        var alive = _host.IsVimAlive ? "alive" : "not running";
        var dpi = VisualTreeHelper_Dpi();
        StatusText.Text =
            $"gvim {alive}  pid={_host.VimPid?.ToString() ?? "-"}  hwnd=0x{_host.VimHwnd:X}  " +
            $"container={_containerSize.Width}x{_containerSize.Height}px  wpfDpi={dpi.PixelsPerInchX:0}  {_lastFocusLine}";
    }

    private void Log(string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} {message}";
        System.Diagnostics.Debug.WriteLine(line);
        try { File.AppendAllText(_logPath, line + Environment.NewLine); } catch { /* best effort */ }

        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => AppendToLogBox(line));
            return;
        }
        AppendToLogBox(line);
    }

    private void AppendToLogBox(string line)
    {
        if (LogBox is null) return;
        LogBox.AppendText(line + Environment.NewLine);
        LogBox.ScrollToEnd();
    }
}
