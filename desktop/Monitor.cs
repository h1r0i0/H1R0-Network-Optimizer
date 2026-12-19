using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Media;

namespace H1R0.Network;

public partial class MainWindow
{
    readonly Process process = Process.GetCurrentProcess();
    readonly List<(double Time, double Down, double Up)> history = new();
    (string Id, long Down, long Up, double Time, double Cpu)? previous;

    void Reset()
    {
        history.Clear();
        previous = null;
        Rx.Data = Tx.Data = null;
        foreach (var value in values) value.Text = "—";
        Source.Text = interval==3 ? "Измерения приостановлены" : "Нет данных об интерфейсе ПК";
        Scale.Text = "Нет измерений";
    }

    void Sample()
    {
        try {
            var nic = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
                n.OperationalStatus==OperationalStatus.Up &&
                n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211);
            if (nic==null) { Reset(); return; }
            var stats = nic.GetIPStatistics();
            double now = (double)Stopwatch.GetTimestamp()/Stopwatch.Frequency;
            process.Refresh();
            double cpu = process.TotalProcessorTime.TotalSeconds;
            if (previous is {} last && last.Id==nic.Id && stats.BytesReceived>=last.Down &&
                stats.BytesSent>=last.Up && now-last.Time <= 15)
            {
                double elapsed = now-last.Time;
                if (elapsed < .1) return;
                double down = (stats.BytesReceived-last.Down)*8e-6/elapsed;
                double up = (stats.BytesSent-last.Up)*8e-6/elapsed;
                values[0].Text = $"{down:N2} Мбит/с";
                values[1].Text = $"{up:N2} Мбит/с";
                values[2].Text = $"{(cpu-last.Cpu)/elapsed/Environment.ProcessorCount:P1}";
                history.RemoveAll(x=>now-x.Time>60);
                history.Add((now,down,up));
                Draw(now);
            } else Reset();
            previous = (nic.Id,stats.BytesReceived,stats.BytesSent,now,cpu);
            Source.Text = "ПК   ·   "+nic.Name+"   ·   весь трафик адаптера";
            values[3].Text = $"{process.WorkingSet64/1048576d:N1} МиБ";
        } catch (NetworkInformationException) { Reset(); }
    }

    void Draw(double now)
    {
        double max = Math.Max(.01, history.Max(x=>Math.Max(x.Down,x.Up)));
        Scale.Text = $"Шкала 0 – {max:N2} Мбит/с";
        Geometry Line(bool down)
        {
            var line = new StreamGeometry();
            using (var g=line.Open())
            {
                bool start=true;
                foreach (var sample in history)
                {
                    var point = new Point(Chart.ActualWidth*(1-(now-sample.Time)/60),
                        2+(Chart.Height-4)*(1-(down?sample.Down:sample.Up)/max));
                    if (start) g.BeginFigure(point,false,false);
                    else g.LineTo(point,true,false);
                    start = false;
                }
            }
            line.Freeze();
            return line;
        }
        Rx.Data = Line(true);
        Tx.Data = Line(false);
    }
}
