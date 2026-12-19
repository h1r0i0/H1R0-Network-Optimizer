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
        Details.Children.Add(new TextBlock {
            Text = "Задержка до локального шлюза · 10 запросов ICMP\nИзмерение охватывает участок до роутера. Скорость интернета и задержку игрового сервера оно не определяет.",
            Margin = new Thickness(4,16,4,8)
        });
        try
        {
            var targets = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                    n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
                .SelectMany(n => n.GetIPProperties().GatewayAddresses.Select(g => g.Address))
                .Where(ClientChecks.LanGateway).Distinct().ToList();
            if (targets.Count == 0)
                Details.Children.Add(new TextBlock { Text = "Нет локального IPv4-шлюза на Ethernet или Wi-Fi." });
            foreach (var target in targets)
            {
                var report = new TextBlock { Margin = new Thickness(4,4,4,12) };
                Details.Children.Add(ActionButton($"Измерить · {target}", () => Measure(target, report)));
                Details.Children.Add(report);
            }
            if (targets.Count > 0) Details.Children.Add(ActionButton("Остановить измерение", () => probe?.Cancel()));
        }
        catch (NetworkInformationException)
        {
            Details.Children.Add(new TextBlock { Text = "Windows не предоставила сведения о шлюзе." });
        }
    }

    async void Measure(IPAddress address, TextBlock report)
    {
        if (probe != null || !ClientChecks.LanGateway(address)) return;
        using var session = new CancellationTokenSource();
        probe = session;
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
            times.Sort();
            int n = times.Count;
            journal.Record(n == 0 ? Activity.NoReply : Activity.Measured);
            if (n==0) report.Text = "Нет ответов. Шлюз может фильтровать ICMP.";
            else
            {
                double median = ClientChecks.Median(times);
                report.Text = $"Медиана {median:N1} мс · максимум {times[^1]} мс · без ответа {10-n} из 10";
            }
        }
        catch (OperationCanceledException) { journal.Record(Activity.Stopped); report.Text = "Измерение остановлено."; }
        catch (Exception ex) when (ex is PingException or InvalidOperationException or UnauthorizedAccessException)
        { journal.Record(Activity.MeasurementFailed); report.Text = "Измерение ICMP недоступно."; }
        finally { probe = null; }
    }
}
