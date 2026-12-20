using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace H1R0.Network;

public partial class MainWindow
{
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct DisplayInfo { public int Size; public Bounds Monitor, Work; public uint Flags; }

    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", EntryPoint="GetMonitorInfoW")]
    static extern bool GetMonitorInfo(IntPtr monitor, ref DisplayInfo info);

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr window, out Bounds bounds);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    void FitToDesktop()
    {
        if (WindowState != WindowState.Normal) return;
        Fit();
        var handle = new WindowInteropHelper(this).Handle;
        var info = new DisplayInfo { Size = Marshal.SizeOf<DisplayInfo>() };
        if (handle == IntPtr.Zero || !GetMonitorInfo(MonitorFromWindow(handle, 2), ref info)
            || !GetWindowRect(handle, out var r)) return;
        var a = info.Work;
        int x = Math.Clamp(r.Left, a.Left, Math.Max(a.Left, a.Right - (r.Right - r.Left)));
        int y = Math.Clamp(r.Top, a.Top, Math.Max(a.Top, a.Bottom - (r.Bottom - r.Top)));
        const uint keepSizeOrderAndFocus = 1 | 4 | 16;
        if (x != r.Left || y != r.Top) SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, keepSizeOrderAndFocus);
    }

    IntPtr DisplayMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message is 0x7e or 0x1a) // WM_DISPLAYCHANGE, WM_SETTINGCHANGE
            Dispatcher.BeginInvoke(() => { FitToDesktop(); Theme(); });
        return IntPtr.Zero;
    }

    void Fit()
    {
        var area = SystemParameters.WorkArea;
        var handle = new WindowInteropHelper(this).Handle;
        var info = new DisplayInfo { Size = Marshal.SizeOf<DisplayInfo>() };
        if (handle != IntPtr.Zero && GetMonitorInfo(MonitorFromWindow(handle, 2), ref info))
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            area = new Rect(0, 0, (info.Work.Right - info.Work.Left) / dpi.DpiScaleX,
                (info.Work.Bottom - info.Work.Top) / dpi.DpiScaleY);
        }
        double scale = ClientChecks.WindowScale(area.Width, area.Height);
        Width = 450 * scale;
        Height = 836 * scale;
    }
}
