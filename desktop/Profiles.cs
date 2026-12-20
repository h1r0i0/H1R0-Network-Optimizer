using System;
using System.IO;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace H1R0.Network;

public partial class MainWindow
{
    readonly ProfileStore profiles;
    bool alerts;
    bool monitoringAvailability;

    void LoadLocalPreferences()
    {
        try { (mode,palette,interval) = profiles.Load(0); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { }
        try { alerts = profiles.Alerts; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { }
        SubscribeToAvailability(alerts);
    }

    void SubscribeToAvailability(bool enabled)
    {
        if (monitoringAvailability == enabled) return;
        try
        {
            if (enabled) NetworkChange.NetworkAvailabilityChanged += AvailabilityChanged;
            else NetworkChange.NetworkAvailabilityChanged -= AvailabilityChanged;
            monitoringAvailability = enabled;
        }
        catch (NetworkInformationException)
        {
            alerts = false;
            journal.Record(Activity.AlertsUnavailable);
        }
    }

    void AvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e)
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.InvokeAsync(() => {
            if (!alerts || !monitoringAvailability) return;
            Notice.Text = e.IsAvailable ? "Windows · доступно сетевое подключение" :
                "Windows · нет доступного сетевого подключения";
            NoticePanel.Visibility = Visibility.Visible;
            journal.Record(e.IsAvailable ? Activity.LinkUp : Activity.LinkDown);
        });
    }

    void DismissNotice(object sender, RoutedEventArgs args) => NoticePanel.Visibility = Visibility.Collapsed;

    void ProfilePanel(StackPanel groups)
    {
        var profile = new StackPanel();
        profile.Children.Add(new TextBlock {
            Text = "Профиль хранит тему, палитру и интервал измерений на ПК.",
            Margin = new Thickness(4,0,4,8)
        });
        var slot = new ComboBox { ItemsSource = new[] { "Профиль 1","Профиль 2","Профиль 3" },
            SelectedIndex = 0, Padding = new Thickness(8) };
        AutomationProperties.SetName(slot, "Профиль настроек клиента");
        profile.Children.Add(slot);
        var status = new TextBlock { Margin = new Thickness(4,6,4,6) };
        slot.SelectionChanged += (_,_) => status.Text = "";
        profile.Children.Add(ActionButton("Сохранить текущие настройки в профиль", () => {
            if (slot.SelectedIndex < 0) return;
            if (!WaveDialog("Профили", "Записать текущие настройки в выбранный профиль? Прежние значения будут заменены.",
                "Записать")) return;
            try
            {
                profiles.Save(slot.SelectedIndex + 1, mode, palette, interval);
                status.Text = "Профиль сохранён.";
                journal.Record(Activity.ProfileSaved);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { status.Text = "Не удалось записать профиль."; }
        }));
        profile.Children.Add(ActionButton("Применить профиль", () => {
            if (slot.SelectedIndex < 0) return;
            try
            {
                (mode, palette, interval) = profiles.Load(slot.SelectedIndex + 1);
                Save();
                journal.Record(Activity.ProfileLoaded);
                Navigate(6);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            { status.Text = "Профиль отсутствует или повреждён."; }
        }));
        profile.Children.Add(status);
        groups.Children.Add(SettingsGroup("Профили",profile));
        var notice = LabelText("",true);
        AutomationProperties.SetLiveSetting(notice,AutomationLiveSetting.Polite);
        var option = new CheckBox {
            Content = LabelText("Уведомлять о доступности сети Windows в окне приложения"),
            IsChecked = alerts, Margin = new Thickness(4,12,4,6)
        };
        AutomationProperties.SetName(option,"Уведомления о доступности сети Windows");
        option.SetResourceReference(Control.ForegroundProperty, "Ink");
        option.Click += (_,_) => {
            notice.Text = "";
            bool requested = option.IsChecked == true;
            SubscribeToAvailability(requested);
            alerts = requested && monitoringAvailability;
            option.IsChecked = alerts;
            if (!alerts) NoticePanel.Visibility = Visibility.Collapsed;
            if (alerts != requested) notice.Text = "Уведомления Windows недоступны.";
            try { profiles.Alerts = alerts; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { notice.Text = "Выбор уведомлений действует только в этом сеансе."; }
        };
        groups.Children.Add(SettingsGroup("Уведомления",option,notice));
    }
}
