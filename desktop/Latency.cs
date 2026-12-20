using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace H1R0.Network;

public partial class MainWindow
{
    CancellationTokenSource? probe;

    void ShowDiagnostics()
    {
        var panel = new StackPanel();
        Details.Children.Add(Section("Задержка до шлюза", 10,
            LabelText("10 запросов ICMP в локальной сети. Джиттер — средняя разница по модулю между соседними успешными ответами.", true),
            panel));
        try
        {
            var targets = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                    n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
                .SelectMany(n => n.GetIPProperties().GatewayAddresses.Select(g => g.Address))
                .Where(ClientChecks.LanGateway).Distinct().ToList();
            if (targets.Count == 0)
                panel.Children.Add(LabelText("Нет локального IPv4-шлюза на Ethernet или Wi-Fi."));
            foreach (var target in targets)
            {
                var report = LabelText("");
                panel.Children.Add(ActionButton($"Измерить · шлюз {targets.IndexOf(target)+1}", () => Measure(target, report)));
                panel.Children.Add(report);
            }
            if (targets.Count > 0) panel.Children.Add(ActionButton("Остановить измерение", () => probe?.Cancel()));
        }
        catch (NetworkInformationException)
        {
            panel.Children.Add(LabelText("Windows не предоставила сведения о шлюзе."));
        }
    }

    async void Measure(IPAddress address, TextBlock report)
    {
        if (probe != null || !ClientChecks.LanGateway(address)) return;
        using var session = new CancellationTokenSource();
        probe = session;
        SetLatency(null,0);
        journal.Record(Activity.Measuring);
        var times = new List<long>();
        try
        {
            using var ping = new Ping();
            for (int i=0; i<10; i++)
            {
                session.Token.ThrowIfCancellationRequested();
                report.Text = $"Запрос {i+1} из 10…";
                var reply = await ping.SendPingAsync(address, TimeSpan.FromSeconds(1),
                    new byte[16], new PingOptions(1, false), session.Token);
                session.Token.ThrowIfCancellationRequested();
                if (reply.Status == IPStatus.Success && address.Equals(reply.Address))
                    times.Add(reply.RoundtripTime);
                if (i<9) await Task.Delay(500, session.Token);
            }
            string jitter = times.Count < 2 ? "нет данных" :
                $"{times.Zip(times.Skip(1), (a,b) => Math.Abs(b-a)).Average():N1} мс";
            times.Sort();
            int n = times.Count;
            journal.Record(n == 0 ? Activity.NoReply : Activity.Measured);
            double? median = n == 0 ? null : ClientChecks.Median(times);
            SetLatency(median, 10-n);
            if (n==0) report.Text = "Потери 100%. Шлюз может фильтровать ICMP.";
            else
            {
                report.Text = $"Замер в {DateTime.Now:HH:mm:ss}\nPing · медиана {median:N1} мс\nМаксимум {times[^1]} мс\nДжиттер {jitter}\nПотери {(10-n)*10}% · без ответа {10-n} из 10";
            }
        }
        catch (OperationCanceledException) { journal.Record(Activity.Stopped); report.Text = "Измерение остановлено."; }
        catch (Exception ex) when (ex is PingException or InvalidOperationException or UnauthorizedAccessException)
        { journal.Record(Activity.MeasurementFailed); report.Text = "Измерение ICMP недоступно."; }
        finally { probe = null; }
    }
}
