using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using static HostSpike.NativeMethods;

namespace HostSpike;

/// <summary>
/// Hosts a live gvim.exe window inside WPF.
///
/// Approach: create a plain Win32 child window (the "container") that WPF owns, launch gvim,
/// wait for its main window (class "Vim"), convert it from a top-level WS_POPUP window into a
/// WS_CHILD window, and SetParent it into the container. Every resize of the container refits gvim.
///
/// Cross-process SetParent is officially unsupported by Microsoft. It works in practice, but the two
/// threads' input queues get attached implicitly, which is exactly the behaviour this spike exists to
/// observe. Everything interesting is logged.
/// </summary>
public sealed class GvimHost : HwndHost
{
    private readonly LaunchOptions _options;
    private readonly Action<string> _log;
    private readonly DispatcherTimer _refitTimer;
    private int _refitsRemaining;

    private IntPtr _container;
    private Process? _process;
    private bool _detached;

    public IntPtr VimHwnd { get; private set; }
    public int? VimPid => _process?.Id;
    public bool IsVimAlive => _process is { HasExited: false } && VimHwnd != IntPtr.Zero && IsWindow(VimHwnd);

    /// <summary>Raised on the UI thread when the gvim process exits for any reason.</summary>
    public event EventHandler<int>? VimExited;

    /// <summary>Raised on the UI thread with the container's client size in device pixels.</summary>
    public event EventHandler<(int Width, int Height)>? ContainerResized;

    public GvimHost(LaunchOptions options, Action<string> log)
    {
        _options = options;
        _log = log;
        Focusable = true;

        // gvim sizes its own window during startup (vimrc 'lines'/'columns', guiheadroom, etc.),
        // which can land after our first fit. A few delayed refits paper over that race.
        _refitTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
        _refitTimer.Tick += (_, _) =>
        {
            FitVimToContainer();
            if (--_refitsRemaining <= 0) _refitTimer.Stop();
        };

        GotKeyboardFocus += (_, _) => FocusVim("WPF GotKeyboardFocus");
    }

    // ---------------------------------------------------------------------------------------------
    // HwndHost plumbing
    // ---------------------------------------------------------------------------------------------

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        TryEnableMixedDpiHosting(_log);

        _container = CreateWindowEx(
            0, "STATIC", "",
            (uint)(WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN),
            0, 0, 10, 10,
            hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

        if (_container == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateWindowEx for container failed");

        _log($"container hwnd=0x{_container:X} parent=0x{hwndParent.Handle:X} dpi={GetDpiForWindow(_container)}");

        try
        {
            LaunchAndAttach();
        }
        catch (Exception ex)
        {
            _log($"launch/attach failed: {ex.Message}");
        }

        return new HandleRef(this, _container);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        _refitTimer.Stop();
        DetachToDesktop("DestroyWindowCore");
        ShutdownVim();
        DestroyWindow(hwnd.Handle);
        _container = IntPtr.Zero;
    }

    protected override IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM_SETFOCUS:
                // WPF gave Win32 focus to our container; hand it on to gvim.
                FocusVim("container WM_SETFOCUS");
                break;
            case WM_SIZE:
                FitVimToContainer();
                break;
            case WM_DPICHANGED:
                _log($"container WM_DPICHANGED newDpi={(int)wParam & 0xFFFF}");
                FitVimToContainer();
                break;
        }
        return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
    }

    protected override void OnWindowPositionChanged(Rect rcBoundingBox)
    {
        base.OnWindowPositionChanged(rcBoundingBox);
        FitVimToContainer();
    }

    protected override bool TabIntoCore(TraversalRequest request)
    {
        if (!IsVimAlive) return false;
        FocusVim("TabIntoCore");
        return true;
    }

    // ---------------------------------------------------------------------------------------------
    // Launch / attach / detach
    // ---------------------------------------------------------------------------------------------

    private void LaunchAndAttach()
    {
        var psi = new ProcessStartInfo(_options.GvimPath) { UseShellExecute = false };
        psi.ArgumentList.Add("--servername");
        psi.ArgumentList.Add(_options.ServerName);
        foreach (var a in _options.ExtraArgs) psi.ArgumentList.Add(a);

        _log($"launching: \"{_options.GvimPath}\" {string.Join(' ', psi.ArgumentList)}");
        var sw = Stopwatch.StartNew();

        _process = Process.Start(psi) ?? throw new InvalidOperationException("Process.Start returned null");
        _process.EnableRaisingEvents = true;
        _process.Exited += OnProcessExited;

        // gvim's main window class is "Vim" (VIM_CLASSW in gui_w32.c).
        VimHwnd = FindWindowForProcess(_process.Id, "Vim", TimeSpan.FromSeconds(10), _log);
        if (VimHwnd == IntPtr.Zero)
        {
            _log($"no 'Vim' window found for pid {_process.Id} after 10s. Is this really gvim.exe?");
            return;
        }

        _log($"gvim pid={_process.Id} hwnd=0x{VimHwnd:X} found after {sw.ElapsedMilliseconds}ms, dpi={GetDpiForWindow(VimHwnd)}");
        AttachToContainer();
    }

    private void AttachToContainer()
    {
        // Per SetParent docs: clear WS_POPUP and set WS_CHILD *before* calling SetParent when moving
        // a top-level window under a parent. Also strip the frame so it fills the container cleanly.
        long style = GetWindowLongPtr(VimHwnd, GWL_STYLE).ToInt64();
        long newStyle = (style & ~(WS_POPUP | WS_CAPTION | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU)) | WS_CHILD;
        SetWindowLongPtr(VimHwnd, GWL_STYLE, new IntPtr(newStyle));

        long ex = GetWindowLongPtr(VimHwnd, GWL_EXSTYLE).ToInt64();
        long newEx = ex & ~(WS_EX_APPWINDOW | WS_EX_WINDOWEDGE | WS_EX_CLIENTEDGE | WS_EX_STATICEDGE | WS_EX_DLGMODALFRAME);
        SetWindowLongPtr(VimHwnd, GWL_EXSTYLE, new IntPtr(newEx));

        _log($"style 0x{style:X8} -> 0x{newStyle:X8}, exstyle 0x{ex:X8} -> 0x{newEx:X8}");

        var previousParent = SetParent(VimHwnd, _container);
        if (previousParent == IntPtr.Zero)
        {
            _log($"SetParent failed: Win32 error {Marshal.GetLastWin32Error()}");
            return;
        }

        _detached = false;
        FitVimToContainer();
        ShowWindow(VimHwnd, SW_SHOW);
        _log("attached gvim to container");

        _refitsRemaining = 4;
        _refitTimer.Start();
    }

    /// <summary>Reverses the reparenting so gvim becomes a normal top-level window again.</summary>
    public void DetachToDesktop(string reason)
    {
        if (_detached || VimHwnd == IntPtr.Zero || !IsWindow(VimHwnd)) return;
        _detached = true;
        _refitTimer.Stop();

        SetParent(VimHwnd, IntPtr.Zero);

        long style = GetWindowLongPtr(VimHwnd, GWL_STYLE).ToInt64();
        long newStyle = (style & ~WS_CHILD) | WS_POPUP | WS_CAPTION | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU;
        SetWindowLongPtr(VimHwnd, GWL_STYLE, new IntPtr(newStyle));

        long ex = GetWindowLongPtr(VimHwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(VimHwnd, GWL_EXSTYLE, new IntPtr(ex | WS_EX_APPWINDOW | WS_EX_WINDOWEDGE));

        SetWindowPos(VimHwnd, IntPtr.Zero, 100, 100, 900, 600, SWP_NOZORDER | SWP_FRAMECHANGED | SWP_SHOWWINDOW);
        _log($"detached gvim to desktop ({reason})");
    }

    /// <summary>Asks gvim to close politely, then kills it if it doesn't within two seconds.</summary>
    public void ShutdownVim()
    {
        if (_process is null || _process.HasExited) return;

        if (VimHwnd != IntPtr.Zero && IsWindow(VimHwnd))
        {
            PostMessage(VimHwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            _log("posted WM_CLOSE to gvim");
        }

        if (!_process.WaitForExit(2000))
        {
            _log("gvim did not exit within 2s (unsaved buffers?), killing it");
            try { _process.Kill(); } catch (Exception ex) { _log($"kill failed: {ex.Message}"); }
        }
    }

    public void KillVim()
    {
        if (_process is null || _process.HasExited) return;
        try { _process.Kill(); _log("killed gvim"); }
        catch (Exception ex) { _log($"kill failed: {ex.Message}"); }
    }

    private void OnProcessExited(object? sender, EventArgs e)
    {
        var code = _process?.ExitCode ?? -1;
        Dispatcher.BeginInvoke(() =>
        {
            _log($"gvim exited with code {code}");
            VimHwnd = IntPtr.Zero;
            _refitTimer.Stop();
            VimExited?.Invoke(this, code);
        });
    }

    // ---------------------------------------------------------------------------------------------
    // Sizing and focus
    // ---------------------------------------------------------------------------------------------

    public void FitVimToContainer()
    {
        if (_container == IntPtr.Zero || _detached || VimHwnd == IntPtr.Zero || !IsWindow(VimHwnd)) return;
        if (!GetClientRect(_container, out var rc)) return;

        SetWindowPos(VimHwnd, IntPtr.Zero, 0, 0, rc.Width, rc.Height, SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        ContainerResized?.Invoke(this, (rc.Width, rc.Height));
    }

    /// <summary>
    /// Moves Win32 keyboard focus to gvim. SetFocus normally refuses cross-process targets, but
    /// reparenting attaches the input queues, so it usually works. If it doesn't, we fall back to an
    /// explicit AttachThreadInput and log which path succeeded, since that's a Gate 1 finding.
    /// </summary>
    public void FocusVim(string reason)
    {
        if (!IsVimAlive || _detached) return;

        var result = SetFocus(VimHwnd);
        if (result != IntPtr.Zero || Marshal.GetLastWin32Error() == 0)
        {
            _log($"SetFocus(gvim) ok [{reason}]");
            return;
        }

        var err = Marshal.GetLastWin32Error();
        var me = GetCurrentThreadId();
        var vimThread = GetWindowThreadId(VimHwnd);
        AttachThreadInput(me, vimThread, true);
        var retry = SetFocus(VimHwnd);
        AttachThreadInput(me, vimThread, false);
        _log($"SetFocus(gvim) direct failed (err {err}), via AttachThreadInput: {(retry != IntPtr.Zero ? "ok" : "failed")} [{reason}]");
    }
}
