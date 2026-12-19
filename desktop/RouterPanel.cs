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
    CancellationTokenSource? reading;
    string endpoint = "";
    TextBlock? counters;

    void ForgetSnapshot()
    {
        snapshot = null;
        if (counters != null) counters.Text = "";
        Health.Text = "Нет данных. Откройте OpenWrt для разового чтения.";
    }

    void ShowSnapshot(RouterSnapshot result)
    {
        snapshot = result;
        Health.Text = $"{endpoint} · снимок {result.Captured:dd.MM HH:mm:ss} · CPU {result.Cpu:N1}% · RAM {result.Ram:N1}% · ARP {result.Devices.Length}";
    }

    void RouterSummary(int index)
    {
        if (snapshot is not { } data) return;
        if (index == 1)
        {
            Details.Children.Add(new TextBlock { Text = $"Таблица ARP · {data.Devices.Length} записей. Это не полный список активных устройств." });
            foreach (var device in data.Devices)
                Details.Children.Add(new TextBlock { Text = $"{device.ip}     {device.mac}", Margin = new Thickness(4,8,4,0) });
        }
        if (index == 2)
            Details.Children.Add(new TextBlock { Text = data.Wifi switch {
                true => "Обнаружен беспроводной интерфейс. Данные о диапазонах недоступны.",
                false => "Wi-Fi выключен.", null => "Нет данных о Wi-Fi." } });
        if (index == 4)
            Details.Children.Add(counters = new TextBlock { Text = data.Received is null ? "Счётчики LAN недоступны." :
                $"Счётчики LAN с момента запуска интерфейса · ↓ {data.Received:N0} Б · ↑ {data.Sent:N0} Б" });
    }

    void RouterPanel()
    {
        var host = new TextBox { Text = endpoint, Padding = new Thickness(8) };
        var password = new PasswordBox { MaxLength = 128, Padding = new Thickness(8) };
        AutomationProperties.SetName(host, "HTTPS-адрес стенда");
        AutomationProperties.SetName(password, "Пароль h1r0-reader");
        Details.Children.Add(new TextBlock { Text = "HTTPS-адрес стенда · локальный IPv4 и при необходимости порт. Требуется доверенный сертификат.", Margin = new Thickness(4,12,4,4) });
        Details.Children.Add(host);
        Details.Children.Add(new TextBlock { Text = "Пароль h1r0-reader хранится в памяти до завершения чтения или мониторинга. Не вводите пароль администратора.", Margin = new Thickness(4,12,4,4) });
        Details.Children.Add(password);
        var feedback = new TextBlock { Margin = new Thickness(4,8,4,4) };
        Details.Children.Add(ActionButton("Прочитать показатели", () => Capture(host, password, feedback)));
        Details.Children.Add(new TextBlock {
            Text = "Мониторинг действует только в этом разделе. Смена страницы, сворачивание и ошибка связи останавливают опрос. Интервал из настроек задаёт минимальную паузу.",
            Margin = new Thickness(4,8,4,4)
        });
        var gaming = new CheckBox {
            Content = "Игровой режим · опрос не чаще раза в 3 с",
            Foreground = Foreground, Margin = new Thickness(4,6,4,6)
        };
        Details.Children.Add(gaming);
        var start = ActionButton("Начать мониторинг LAN", () => Capture(host, password, feedback, gaming));
        start.IsEnabled = interval != 3;
        Details.Children.Add(start);
        if (!start.IsEnabled) feedback.Text = "Опрос приостановлен в настройках.";
        Details.Children.Add(ActionButton("Остановить и очистить данные", () => {
            reading?.Cancel();
            password.Clear();
            endpoint = "";
            journal.Record(Activity.Forgotten);
            ForgetSnapshot();
            Navigate(4);
        }));
        Details.Children.Add(feedback);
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
                gaming.IsEnabled = host.IsEnabled = password.IsEnabled = false;
                int minimum = Math.Max(interval, gaming.IsChecked == true ? 1 : 0);
                bool first = true;
                await RouterReader.Capture(endpoint, identity, operation.Token, update => {
                    if (operation.IsCancellationRequested) return;
                    if (first) journal.Record(Activity.Received);
                    first = false;
                    ShowSnapshot(update.Details);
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
        catch (ArgumentException) { journal.Record(Activity.InvalidEndpoint); feedback.Text = "Укажите только HTTPS-адрес локального IPv4 без пути и параметров."; }
        catch (RouterBusyException) { journal.Record(Activity.Overloaded); feedback.Text = "Высокая нагрузка на стенд. Остальные запросы отменены."; }
        catch (OperationCanceledException) { journal.Record(Activity.Cancelled); feedback.Text = "Чтение остановлено или время ожидания истекло."; }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or
            InvalidOperationException or JsonException or KeyNotFoundException or FormatException)
        { journal.Record(Activity.Unavailable); feedback.Text = "Снимок не получен. Проверьте адрес, сертификат, доступ читателя и формат API."; }
        finally
        {
            if (gaming != null) gaming.IsEnabled = host.IsEnabled = password.IsEnabled = true;
            reading = null;
        }
    }
}
