using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace H1R0.Network;

public partial class MainWindow
{
    // Keep only distinct ARP samples from the current read session, never export them.
    readonly Queue<RouterSnapshot> arpSamples = new();

    void BuildPage(int index)
    {
        switch (index)
        {
            case 1: DevicesPage(); break;
            case 2: WirelessPage(); break;
            case 3: OptimizationPage(); break;
            case 4: RouterPanel(); break;
            case 5: SecurityPage(); break;
        }
    }

    Button LockedAction(string caption)
    {
        var button = ActionButton(caption, () => { });
        button.IsEnabled = false;
        return button;
    }

    Expander Disclosure(string title, UIElement content)
    {
        var panel = new Expander {
            Header = LabelText(title), Content = content,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 5, 0, 3)
        };
        panel.SetResourceReference(Control.ForegroundProperty, "Ink");
        AutomationProperties.SetName(panel, title);
        return panel;
    }

    void RequestSnapshot(string title, int icon)
    {
        Details.Children.Add(Section(title, icon,
            LabelText("Для просмотра данных прочитайте снимок со стенда.", true),
            ActionButton("Открыть OpenWrt", () => Navigate(4))));
    }

    void DevicesPage()
    {
        if (snapshot is not { } data)
        {
            RequestSnapshot("Нет снимка ARP", 1);
            DeviceLocks();
            return;
        }

        var search = new TextBox { Padding = new Thickness(8), MaxLength = 80 };
        AutomationProperties.SetName(search, "Поиск по имени, IP или MAC");
        var named = new CheckBox { Content = LabelText("Только с именем"), Margin = new Thickness(0,8,0,4) };
        var count = LabelText("", true);
        var list = new StackPanel();
        Details.Children.Add(Section($"ARP · {data.Captured:dd.MM HH:mm:ss}", 1,
            LabelText("Запись в таблице не подтверждает, что устройство сейчас в сети.", true),
            LabelText("Имя, IP или MAC"), search, named, count, list));
        search.TextChanged += (_,_) => Filter();
        named.Checked += (_,_) => Filter();
        named.Unchecked += (_,_) => Filter();
        Filter();
        DeviceLocks();

        void Filter()
        {
            list.Children.Clear();
            string term = search.Text.Trim();
            Expander? selected = null;
            foreach (var device in data.Devices)
            {
                // Host names may contain line breaks or bidirectional formatting controls.
                string name = new string((device.name ?? "").Where(c =>
                    !char.IsControl(c) && char.GetUnicodeCategory(c) is not
                        (UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)).ToArray()).Trim();
                bool hasName = name.Length != 0;
                if (named.IsChecked == true && !hasName) continue;
                if (!$"{name} {device.ip} {device.mac}".Contains(term, StringComparison.OrdinalIgnoreCase)) continue;
                var body = new StackPanel();
                var row = Disclosure(hasName ? $"{name}\n{device.ip}" : device.ip, body);
                row.Expanded += (_,_) => {
                    if (selected != null && selected != row) selected.IsExpanded = false;
                    selected = row;
                    if (body.Children.Count != 0) return;
                    body.Children.Add(LabelText($"MAC  {device.mac}"));
                    body.Children.Add(LabelText("Трафик и лимиты не переданы.", true));
                    body.Children.Add(LabelText("ARP · до 10 последних снимков"));
                    foreach (var sample in arpSamples.Reverse())
                    {
                        var seen = sample.Devices.FirstOrDefault(d => string.Equals(d.mac, device.mac, StringComparison.OrdinalIgnoreCase));
                        if (seen != null) body.Children.Add(LabelText($"{sample.Captured:HH:mm:ss}   {seen.ip}", true));
                    }
                };
                var line = new Border { Child = row, BorderThickness = new Thickness(0,1,0,0) };
                line.SetResourceReference(Border.BorderBrushProperty, "Line");
                list.Children.Add(line);
            }
            count.Text = data.Devices.Length == 0 ? "Таблица пуста" :
                $"Найдено {list.Children.Count} из {data.Devices.Length}";
        }
    }

    void DeviceLocks()
    {
        Details.Children.Add(Section("Доступ и лимиты", 13,
            LabelText("Только чтение. Защита собственного доступа ещё не проверена.", true),
            LockedAction("Лимит загрузки"), LockedAction("Лимит отдачи"),
            LockedAction("Отключить от Wi-Fi"), LockedAction("Заблокировать постоянно")));
    }

    void WirelessPage()
    {
        if (snapshot is { } data)
            Details.Children.Add(Section("Интерфейс Wi-Fi", 2,
                LabelText(data.Wifi switch {
                    true => "Интерфейс включён", false => "Интерфейс выключен",
                    null => "Состояние недоступно" }),
                LabelText($"Снимок от {data.Captured:dd.MM HH:mm:ss}", true)));
        else RequestSnapshot("Состояние Wi-Fi", 2);

        Details.Children.Add(Section("Выбор диапазона", 12,
            LabelText("Стенд не сообщает диапазоны, каналы и уровень сигнала.", true),
            LabelText("2,4 ГГц · дальность"),
            LabelText("Если между вами и роутером несколько стен, проверьте связь в этом диапазоне.", true),
            LabelText("5 ГГц · скорость"),
            LabelText("Рядом с роутером сравните скорость и задержку на обоих диапазонах, если они доступны.", true),
            ActionButton("Проверить задержку", () => Navigate(3))));
        Details.Children.Add(Section("Настройки сети", 13,
            LabelText("Изменения могут прервать подключение к роутеру.", true), LockedAction("Изменить Wi-Fi")));
    }

    void OptimizationPage()
    {
        var profilesList = new ComboBox {
            ItemsSource = new[] { "Игры", "Баланс", "Скорость" }, SelectedIndex = 0, Padding = new Thickness(8)
        };
        AutomationProperties.SetName(profilesList, "Профиль рекомендаций");
        string[] suggestions = [
            "По возможности используйте кабель. Приостановите фоновые загрузки и сравните задержку.",
            "Проверьте стабильность звонка при обычной нагрузке на сеть.",
            "Сравните передачу одного файла по кабелю и по Wi-Fi рядом с роутером."
        ];
        var tip = LabelText(suggestions[0]);
        profilesList.SelectionChanged += (_,_) => {
            if (profilesList.SelectedIndex >= 0) tip.Text = suggestions[profilesList.SelectedIndex];
        };
        Details.Children.Add(Section("Профиль рекомендаций", 3, profilesList, tip,
            LabelText("Выбор не меняет настройки роутера.", true)));
        ShowDiagnostics();
        Details.Children.Add(Section("Очереди и SQM", 13,
            LabelText("Bufferbloat · нет замера"),
            LabelText("Для оценки роста задержки под нагрузкой нужны тесты внешнего канала. Локальный ping их не заменяет.", true),
            LabelText("Перед включением SQM нужно сравнить CAKE и fq_codel на стенде и проверить нагрузку на процессор.", true),
            LockedAction("Включить игровой режим"), LockedAction("Настроить SQM")));
    }

    void SecurityPage()
    {
        Details.Children.Add(Section("Provider Shield", 5,
            LabelText("Роутер доступен только для чтения."),
            LabelText("Изменения заблокированы до проверки отката на стенде и отдельного согласия. Автоматическое восстановление связи не проверено.", true)));
        Details.Children.Add(Section("Защита подключения", 13,
            LabelText("Не открывайте панель управления в интернете. Используйте доверенный HTTPS и отдельную учётную запись для чтения.", true),
            LabelText("Копии ниже сохраняют только настройки приложения на ПК.", true),
            LockedAction("Создать копию роутера"), LockedAction("Откатить изменения роутера")));
    }
}
