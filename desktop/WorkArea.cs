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
        Width = 980 * scale;
        Height = 832 * scale;
    }
}
