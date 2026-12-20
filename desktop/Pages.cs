using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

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
            Focusable = false, Margin = new Thickness(0, 1, 0, 1)
        };
        panel.SetResourceReference(Control.ForegroundProperty, "Ink");
        AutomationProperties.SetName(panel, title);
        panel.PreviewKeyDown += (_,args) => {
            if (Keyboard.Modifiers != ModifierKeys.None ||
                args.OriginalSource is not ToggleButton { Name: "HeaderSite" } header ||
                header.TemplatedParent != panel) return;
            switch (args.Key)
            {
                case Key.Enter: panel.IsExpanded = !panel.IsExpanded; break;
                case Key.Right: panel.IsExpanded = true; break;
                case Key.Left: case Key.Escape: panel.IsExpanded = false; break;
                default: return; // Native Space toggle and Tab navigation.
            }
            args.Handled = true;
        };
        return panel;
    }

    Expander SettingsGroup(string title, params UIElement[] controls)
    {
        var body = new StackPanel { Margin = new Thickness(6,0,6,8) };
        foreach (var control in controls) body.Children.Add(control);
        var group = Disclosure(title,body);
        ((TextBlock)group.Header).FontWeight=FontWeights.SemiBold;
        return group;
    }

    void RequestSnapshot(string title, int icon)
    {
        Details.Children.Add(Section(title, icon,
            LabelText(routerFailure==RouterProblem.Denied?"Нет прав на чтение OpenWrt.":"Сначала подключите роутер в разделе OpenWrt.", true),
            ActionButton("Открыть OpenWrt", () => Navigate(4))));
    }

    void DevicesPage()
    {
        var data = snapshot;
        var numbers = new System.Windows.Controls.Primitives.UniformGrid { Columns=3 };
        foreach (var (title, number) in new[] {
            ("В таблице",data?.Devices.Length.ToString() ?? "—"), ("Онлайн","—"), ("Недоступны","—") })
        {
            var group = new StackPanel();
            group.Children.Add(LabelText(title,true));
            group.Children.Add(new TextBlock {Text=number, FontSize=20,FontWeight=FontWeights.SemiBold});
            numbers.Children.Add(group);
        }
        Details.Children.Add(Section("Устройства",1,numbers,
            Disclosure("Как определяется статус", LabelText("Таблица ARP показывает соседей в сети. По ней нельзя узнать, кто сейчас онлайн.",true))));
        if(data is null)
        {
            var placeholder = new TextBox { IsEnabled=false,Text="Имя, IP или MAC",Padding=new Thickness(10) };
            placeholder.SetResourceReference(ForegroundProperty,"Muted");
            AutomationProperties.SetName(placeholder,"Поиск недоступен без снимка");
            Details.Children.Add(Section("Поиск по сети",11,placeholder,
                LabelText(routerFailure==RouterProblem.Denied?"Доступ отклонён. Сведения об устройствах удалены.":"Подключите роутер, чтобы увидеть устройства.",true),
                ActionButton("Подключить роутер",()=>Navigate(4))));
            DeviceLocks();
            return;
        }

        var search = new TextBox { Padding = new Thickness(8), MaxLength = 80 };
        AutomationProperties.SetName(search, "Поиск по имени, IP или MAC");
        var named = new CheckBox { Content = LabelText("Только с именем"), Margin = new Thickness(0,8,0,4) };
        var count = LabelText("", true);
        AutomationProperties.SetLiveSetting(count,AutomationLiveSetting.Polite);
        var list = new StackPanel();
        Details.Children.Add(Section($"Снимок · {data.Captured:dd.MM HH:mm:ss}", 1,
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
                if (!$"{name} {device.ip} {device.mac} {device.reachable_v6}".Contains(term, StringComparison.OrdinalIgnoreCase)) continue;
                var body = new StackPanel();
                var row = Disclosure(hasName ? $"{name}\n{device.ip}" : device.ip, body);
                AutomationProperties.SetAutomationId(row,$"DeviceRow{list.Children.Count}");
                row.Expanded += (_,_) => {
                    if (selected != null && selected != row) selected.IsExpanded = false;
                    selected = row;
                    // A previously open row may have collapsed above this header.
                    row.Dispatcher.InvokeAsync(() => {
                        if (row.IsVisible && row.IsExpanded) row.BringIntoView();
                    },System.Windows.Threading.DispatcherPriority.Loaded);
                    if (body.Children.Count != 0) return;
                    body.Children.Add(LabelText($"MAC  {device.mac}"));
                    if (device.reachable_v6 is string v6)
                        body.Children.Add(LabelText($"IPv6 · {v6}\nАктивность отмечена в кеше соседей"));
                    body.Children.Add(LabelText("Трафик и лимиты · нет данных", true));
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
            LabelText("Только чтение. Изменения отключены.", true),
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

        foreach (bool low in new[]{true,false})
        {
            var radios=snapshot?.Radios?.Where(r=>(r.mhz<3000)==low).ToArray();
            string title=low?"2,4 ГГц  ·  Дальность":"5 ГГц  ·  Скорость";
            if(radios is not {Length:>0})
                Details.Children.Add(Section(title,2,LabelText("Поддержка не подтверждена",true),
                    LabelText(low?"Этот диапазон стоит проверить, если сигнал проходит через несколько стен.":
                        "Если оба диапазона доступны, сравните скорость и задержку рядом с роутером.")));
            else foreach(var r in radios)
                Details.Children.Add(Section(title,2,LabelText(r.ssid??"SSID недоступен"),
                    LabelText($"Канал {r.channel} · {r.mhz} МГц\nШирина · {r.width?.ToString()??"—"} МГц\nПередатчик · {r.dbm?.ToString("N1")??"—"} дБм")));
        }
        Details.Children.Add(Section("Анализ эфира",10,
            LabelText("Нет данных о загрузке каналов и сигнале. Рекомендовать смену канала пока нельзя.",true),
            Disclosure("Каких данных не хватает",LabelText("Нужны замеры занятости, уровень сигнала, число клиентов и сведения о защите сети.")),
            ActionButton("Проверить задержку",()=>Navigate(3))));
        Details.Children.Add(Section("Настройки сети", 13,
            LabelText("Изменения могут прервать подключение к роутеру.", true), LockedAction("Изменить Wi-Fi")));
    }

    void OptimizationPage()
    {
        var profilesList = new StackPanel();
        string[] labels = ["Максимальная скорость","Сбалансированный режим","Игровой режим"];
        string[] suggestions = [
            "Для больших загрузок. Сравните скорость по кабелю и Wi-Fi. Быстрая загрузка может мешать звонкам.",
            "Для звонков и загрузок одновременно. Проверьте задержку во время загрузки. Скорость может снизиться.",
            "Для игр важна ровная задержка. Сравните два замера до и во время загрузки. На маршрут до сервера это не повлияет."
        ];
        var tip = LabelText(suggestions[1],true);
        void Pick(int item)
        {
            tip.Text=suggestions[item];
            for(int i=0;i<3;i++)
            {
                var choice=(Button)profilesList.Children[i];
                choice.SetResourceReference(BackgroundProperty,i==item?"Tint":"Base");
                choice.SetResourceReference(BorderBrushProperty,i==item?"Accent":"Line");
                AutomationProperties.SetItemStatus(choice,i==item?"Выбрано":"");
            }
        }
        for(int i=0;i<3;i++)
        {
            int target=i;
            var button=ActionButton(labels[i],()=>Pick(target));
            var row=new DockPanel();
            var icon=Glyph(new[]{8,10,3}[i]);
            icon.Margin=new Thickness(0,0,10,0);
            row.Children.Add(icon);
            row.Children.Add(LabelText(labels[i]));
            button.Content=row;
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            profilesList.Children.Add(button);
        }
        Pick(1);
        Details.Children.Add(Section("Профиль рекомендаций",3,profilesList,tip,
            LabelText("Это советы. Можно выбрать другой вариант. Настройки сети не меняются.",true)));
        ShowDiagnostics();
        Details.Children.Add(Section("Задержка под нагрузкой", 13,
            LabelText("Сначала сравните замеры. Изменения заблокированы до проверки восстановления."),
            Disclosure("Подробнее об очередях",new StackPanel { Children={
            LabelText("Bufferbloat · нет замера"), LabelText("SQM и аппаратное ускорение · нет данных",true),
            LabelText("Для оценки роста задержки под нагрузкой нужны тесты внешнего канала. Локальный ping их не заменяет.", true),
            LabelText("Перед включением SQM нужно сравнить CAKE и fq_codel на стенде и проверить нагрузку на процессор.", true)} }),
            LockedAction("Включить игровой режим"), LockedAction("Настроить SQM")));
    }

    void SecurityPage()
    {
        var emblem=new Border {Width=62, Height=62,CornerRadius=new CornerRadius(31), Child=Glyph(5,35,"Good")};
        emblem.SetResourceReference(BackgroundProperty,"Tint");
        var headline=LabelText("Только чтение");
        headline.FontSize=20;
        headline.FontWeight=FontWeights.SemiBold;
        headline.HorizontalAlignment=HorizontalAlignment.Center;
        var notice=LabelText("Откат на роутере ещё не проверен. Запись запрещена.");
        notice.SetResourceReference(ForegroundProperty,"Warn");
        Details.Children.Add(Section("Provider Shield",5,emblem,headline,
            LabelText("Защищены WAN и WAN6, PPPoE, VLAN, MAC, MTU, маршруты и правила межсетевого экрана.",true),notice));
        Details.Children.Add(Section("Защита подключения", 13,
            LabelText("Не открывайте панель управления в интернете. Используйте доверенный HTTPS и отдельную учётную запись для чтения.", true),
            LabelText("Копии ниже сохраняют только настройки приложения на ПК.", true),
            LockedAction("Создать копию роутера"), LockedAction("Откатить изменения роутера")));
    }
}
