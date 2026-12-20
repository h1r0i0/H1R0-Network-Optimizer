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
        Area.Data = Rx.Data = Tx.Data = null;
        EmptyGraph.Visibility = Visibility.Visible;
        values[0].Text=values[1].Text="—";
        Source.Text = interval==3 ? "Измерения приостановлены" : "Трафик ПК · 60 секунд";
        Scale.Text = "";
    }

    void PlotLan(RouterUpdate update)
    {
        double now = (double)Stopwatch.GetTimestamp()/Stopwatch.Frequency;
        if (update.Download is double down && update.Upload is double up)
        {
            values[0].Text=$"{down:N2} Мбит/с";
            values[1].Text=$"{up:N2} Мбит/с";
            history.RemoveAll(x=>now-x.Time>60);
            history.Add((now,down,up));
            Draw(now);
        }
        else Reset();
        Source.Text=update.Details.Received==null ? "Счётчики LAN недоступны" : "LAN роутера · 60 секунд";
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

                history.RemoveAll(x=>now-x.Time>60);
                history.Add((now,down,up));
                Draw(now);
            } else Reset();
            previous = (nic.Id,stats.BytesReceived,stats.BytesSent,now,cpu);
            Source.Text = "Трафик ПК · 60 секунд";

        } catch (NetworkInformationException) { Reset(); }
    }

    void Draw(double now)
    {
        double max = Math.Max(.01, history.Max(x=>Math.Max(x.Down,x.Up)));
        Scale.Text = $"Шкала 0 – {max:N2} Мбит/с";
        EmptyGraph.Visibility=history.Count<2?Visibility.Visible:Visibility.Collapsed;
        Geometry Line(bool down, bool fill=false)
        {
            var line = new StreamGeometry();
            using (var g=line.Open())
            {
                bool start=true;
                foreach (var sample in history)
                {
                    var point = new Point(Chart.ActualWidth*(1-(now-sample.Time)/60),
                        2+(Chart.Height-4)*(1-(down?sample.Down:sample.Up)/max));
                    if(start && fill) {g.BeginFigure(new Point(point.X,Chart.Height),true,true); g.LineTo(point,false,false);}
                    else if (start) g.BeginFigure(point,false,false);
                    else g.LineTo(point,true,false);
                    start = false;
                }
                if(fill) g.LineTo(new Point(Chart.ActualWidth,Chart.Height),false,false);
            }
            line.Freeze();
            return line;
        }
        Area.Data=Line(true,true);
        Rx.Data = Line(true);
        Tx.Data = Line(false);
    }
}
