using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace H1R0.Network;

public partial class MainWindow
{
    RouterSnapshot? snapshot;
    bool lanMonitoring;
    CancellationTokenSource? reading;
    string endpoint = "";
    TextBlock? routerStats, routerInfo, routerFeedback;
    // 60 s slowest detail period plus allowance for the next poll and response.
    static readonly TimeSpan SnapshotLifetime = TimeSpan.FromSeconds(90);
    readonly System.Windows.Threading.DispatcherTimer expiry = new();
    readonly System.Diagnostics.Stopwatch age = new();

    void CheckAge(TimeSpan elapsed)
    {
        if (snapshot == null) return;
        var wallAge = DateTimeOffset.Now - snapshot.Captured;
        if (wallAge < TimeSpan.Zero || elapsed >= SnapshotLifetime || wallAge >= SnapshotLifetime)
        {
            ForgetSnapshot(RouterProblem.Expired);
            if (routerFeedback != null) routerFeedback.Text="Снимок устарел. Требуется новое чтение.";
            journal.Record(Activity.SnapshotExpired);
        }
    }

    void ForgetSnapshot(RouterProblem? reason=null)
    {
        expiry.Stop();
        age.Reset();
        routerFailure=reason;
        snapshot = null;
        arpSamples.Clear();
        RefreshRouterCard();
        if (reason != null && page is 1 or 2) Navigate(page);
    }

    void ShowSnapshot(RouterSnapshot result)
    {
        if (snapshot?.Captured != result.Captured)
        {
            age.Restart();
            expiry.Stop();
            expiry.Interval=SnapshotLifetime;
            expiry.Start();
            arpSamples.Enqueue(result);
            if (arpSamples.Count > 10) arpSamples.Dequeue();
        }
        routerFailure=null;
        snapshot = result;
        RefreshRouterCard();
    }

    void RefreshRouterCard()
    {
        UpdateRouterStatus();
        if (routerStats == null) return;
        if (routerInfo != null)
        {
            var info = snapshot?.SystemInfo;
            string up = info?.Uptime is int seconds ? $"{seconds/86400} д {seconds/3600%24} ч {seconds/60%60} мин" : "—";
            string free = info?.AvailableKiB is int kib ? $"{kib/1024d:N1} МиБ" : "—";
            routerInfo.Text = $"Модель · {info?.Model ?? "—"}\nСборка · {info?.Build ?? "—"}\nВремя работы · {up}\nДоступно RAM · {free}";
        }
        routerStats.Text = snapshot is { } data ?
            $"{endpoint}\n{data.Captured:dd.MM HH:mm:ss}   ·   ARP {data.Devices.Length}\n" +
            $"CPU {data.Cpu:N1}%   ·   RAM {data.Ram:N1}%\n" +
            (data.Received == null ? "Счётчики LAN недоступны" :
                $"LAN с запуска интерфейса\n↓ {data.Received:N0} Б\n↑ {data.Sent:N0} Б") :
            "Роутер ещё не подключён";
        if(snapshot!=null)
            routerStats.Text+=snapshot.SystemInfo?.Port is {} port ?
                $"\nПорт wan · с запуска интерфейса\nRX {port.rx:N0} Б · ошибок {port.rx_errors:N0}\nTX {port.tx:N0} Б · ошибок {port.tx_errors:N0}\nOffload не проверен" :
                "\nПорт wan · нет счётчиков";
    }

    void RouterPanel()
    {
        routerInfo = LabelText("");
        routerStats = LabelText("");
        routerInfo.Unloaded += (sender, _) => { if (sender == routerInfo) routerStats = routerInfo = routerFeedback = null; };
        RefreshRouterCard();
        Details.Children.Add(Section("Роутер OpenWrt", 4, routerInfo,
            LabelText("WAN и аппаратная ревизия не проверены.", true), Disclosure("Системные показатели", routerStats)));

        var host = new TextBox { Text = endpoint, Padding = new Thickness(8) };
        var password = new PasswordBox { MaxLength = 128, Padding = new Thickness(8) };
        password.Unloaded += (_,_) => password.Clear();
        AutomationProperties.SetName(host, "Адрес роутера (HTTPS)");
        AutomationProperties.SetName(password, "Пароль h1r0-reader");
        var feedback = routerFeedback = LabelText("");
        AutomationProperties.SetLiveSetting(feedback, AutomationLiveSetting.Polite);
        Details.Children.Add(Section("Подключение", 7,
            LabelText("Адрес роутера (HTTPS)"), host,
            LabelText("Введите адрес защищённой страницы роутера с https://. Нужен доверенный сертификат.", true),
            LabelText("Пароль h1r0-reader"), password,
            LabelText("Не вводите пароль администратора. Пароль читателя остаётся в памяти до окончания запроса или мониторинга.", true),
            ActionButton("Проверить подключение", () => Capture(host, password, feedback)), feedback));

        var gaming = new CheckBox {
            Content = LabelText("Экономия во время игры · опрос не чаще раза в 3 с"),
            Margin = new Thickness(0,6,0,6)
        };
        var start = ActionButton("Начать мониторинг LAN", () => Capture(host, password, feedback, gaming));
        start.IsEnabled = interval != 3;
        if (!start.IsEnabled) feedback.Text = "Опрос приостановлен в настройках.";
        Details.Children.Add(Section("Мониторинг LAN", 10,
            LabelText("Перейдите на главную для графика LAN. Другие разделы, сворачивание и ошибка связи остановят опрос. Минимальный интервал задан в настройках.", true),
            gaming, start,
            ActionButton("Остановить и очистить данные", () => {
                reading?.Cancel();
                password.Clear();
                endpoint = "";
                journal.Record(Activity.Forgotten);
                ForgetSnapshot();
                Navigate(4);
            })));

        var technical = new StackPanel();
        technical.Children.Add(LabelText("Сборка OpenWrt не подтверждает аппаратную ревизию. Доступны запросы HTTPS к API стенда. Доступ к ubus, UCI, SSH и сведения о пакетах, DHCP, DNS, firewall и SQM не проверены.", true));
        var client = LabelText("");
        void ReadProcess()
        {
            try
            {
                process.Refresh();
                var uptime = DateTime.UtcNow - process.StartTime.ToUniversalTime();
                var cpu = process.TotalProcessorTime.TotalSeconds / Math.Max(.001, uptime.TotalSeconds) / Environment.ProcessorCount;
                client.Text = $"Приложение на ПК\nCPU в среднем с запуска {cpu:P1}\nRAM {process.WorkingSet64 / 1048576d:N1} МиБ";
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            { client.Text = "Windows не предоставила данные процесса."; }
        }
        technical.Children.Add(client);
        technical.Children.Add(ActionButton("Обновить данные ПК", ReadProcess));
        var more = Disclosure("Технические сведения", technical);
        more.Expanded += (_,_) => ReadProcess();
        Details.Children.Add(Section("Возможности", 12, more, LockedAction("Изменить конфигурацию")));
    }

    async void Capture(TextBox host, PasswordBox password, TextBlock feedback, CheckBox? gaming = null)
    {
        if (reading != null) { feedback.Text = "Дождитесь завершения предыдущего запроса."; return; }
        using var secret = password.SecurePassword;
        password.Clear();
        if (secret.Length == 0) { feedback.Text = "Введите пароль читателя."; return; }
        using var operation = new CancellationTokenSource();
        reading = operation;
        ForgetSnapshot();
        feedback.Text = "Чтение показателей…";
        try
        {
            endpoint = RouterReader.Endpoint(host.Text.Trim()).AbsoluteUri;
            journal.Record(Activity.Reading);
            var identity = new NetworkCredential("h1r0-reader", secret);
            if (gaming != null)
            {
                lanMonitoring=true;
                gaming.IsEnabled = host.IsEnabled = password.IsEnabled = false;
                int minimum = Math.Max(interval, gaming.IsChecked == true ? 1 : 0);
                bool first = true;
                await RouterReader.Capture(endpoint, identity, operation.Token, update => {
                    if (operation.IsCancellationRequested) return;
                    if (first) journal.Record(Activity.Received);
                    first = false;
                    ShowSnapshot(update.Details);
                    if (page==0) PlotLan(update);
                    string rates = update.Download != null && update.Upload != null
                        ? $"LAN · ↓ {update.Download:N2} Мбит/с · ↑ {update.Upload:N2} Мбит/с"
                        : update.Details.Received == null ? "Счётчики LAN недоступны" : "Ожидание следующего замера LAN";
                    feedback.Text = $"{rates}\nСкорость каждые {update.SpeedSeconds} с · сведения об устройствах каждые {update.DetailSeconds} с";
                }, minimum);
                return;
            }
            var result = await RouterReader.Capture(endpoint, identity, operation.Token);
            if (operation.IsCancellationRequested) return;
            ShowSnapshot(result);
            journal.Record(Activity.Received);
            reading = null;
            Navigate(4);
        }
        catch (Exception ex) when (operation.IsCancellationRequested &&
            ex is (OperationCanceledException or IOException or HttpRequestException or RouterBusyException or InvalidDataException or JsonException))
        {
            journal.Record(Activity.Cancelled);
            feedback.Text="Чтение остановлено.";
        }
        catch (RouterAccessException ex)
        {
            ForgetSnapshot(RouterProblem.Denied);
            journal.Record(Activity.AccessDenied);
            feedback.Text = ex.Status==HttpStatusCode.Unauthorized
                ? "Вход отклонён. Проверьте пароль читателя."
                : "Нет разрешения на чтение. Проверьте права h1r0-reader и адрес API.";
        }
        catch (ArgumentException) { ForgetSnapshot(RouterProblem.Unavailable); journal.Record(Activity.InvalidEndpoint); feedback.Text = "Укажите только HTTPS-адрес локального IPv4 без пути и параметров."; }
        catch (RouterBusyException) { ForgetSnapshot(RouterProblem.Overloaded); journal.Record(Activity.Overloaded); feedback.Text = "Высокая нагрузка на стенд. Остальные запросы отменены."; }
        catch (OperationCanceledException) { if (!operation.IsCancellationRequested) ForgetSnapshot(RouterProblem.Unavailable); journal.Record(Activity.Cancelled); feedback.Text = "Чтение остановлено или время ожидания истекло."; }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or
            InvalidOperationException or JsonException or KeyNotFoundException or FormatException)
        { ForgetSnapshot(RouterProblem.Unavailable); journal.Record(Activity.Unavailable); feedback.Text = "Снимок не получен. Проверьте адрес, сертификат, доступ читателя и формат API."; }
        finally
        {
            if (gaming != null) gaming.IsEnabled = host.IsEnabled = password.IsEnabled = true;
            reading = null;
            if (lanMonitoring)
            {
                lanMonitoring=false;
                if (page==0 && IsVisible) { Reset(); Schedule(); }
            }
            UpdateRouterStatus();
        }
    }
}
