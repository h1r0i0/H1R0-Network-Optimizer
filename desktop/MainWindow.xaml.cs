using Microsoft.Win32;
using System;
using System.Diagnostics;
using Activity = H1R0.Network.Activity;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace H1R0.Network;

public partial class MainWindow : Window
{
    static readonly string[] Pages = ["Главная", "Устройства", "Wi-Fi", "Оптимизация", "OpenWrt", "Безопасность", "Настройки"];
    static readonly string[][] Palettes = [
        ["Aura Nexus","#111114","#1E1E25","#A78BFA","#F5F4F8","#6945B8"],
        ["Deep Ocean","#0D151D","#172630","#5CC8E8","#EDF5F8","#087C9B"],
        ["Graphite","#141615","#222725","#70D5AE","#F1F4F2","#167654"]];
    readonly DispatcherTimer timer = new();
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromMinutes(1) };
    readonly TextBlock[] values = new TextBlock[4];
    readonly string folder = File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.flag"))
        ? Path.Combine(AppContext.BaseDirectory, "Data")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "H1R0.Network", "Data");
    int mode = 2, palette, interval, page;
    bool dark;

    public MainWindow()
    {
        InitializeComponent();
        journal.Changed += () => historyText.Text = string.Join(Environment.NewLine, journal.Lines());
        journal.Record(Activity.Locked);
        Fit();
        ForgetSnapshot();
        SourceInitialized += (_,_) => Fit();
        LocationChanged += (_,_) => Fit();
        DpiChanged += (_,_) => Dispatcher.BeginInvoke(Fit);
        try {
            string pref = File.ReadAllText(Path.Combine(folder, "appearance.txt"));
            if (pref is [>= '0' and <= '3', >= '0' and <= '2', >= '0' and <= '3'])
                (mode, palette, interval) = (pref[0]-'0', pref[1]-'0', pref[2]-'0');
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        Theme();
        string[] labels = ["↓ Приём", "↑ Передача", "CPU клиента", "Память клиента"];
        for (int i=0; i<4; i++)
        {
            values[i] = new TextBlock { FontSize=22, FontWeight=FontWeights.SemiBold, Text="—" };
            var box = new StackPanel();
            box.Children.Add(new TextBlock { Text=labels[i] });
            box.Children.Add(values[i]);
            Metrics.Children.Add(new Border { Style=(Style)FindResource("Card"), Child=box });
        }
        foreach (int i in Enumerable.Range(0, Pages.Length)) {
            var link = ActionButton(Pages[i], () => Navigate(i));
            link.HorizontalContentAlignment = HorizontalAlignment.Left;
            Rail.Children.Add(link);
            if (i>0) Tools.Children.Add(ActionButton(Pages[i], () => Navigate(i)));
        }
        timer.Tick += (_,_) => Sample();
        clock.Tick += (_,_) => Theme();
        StateChanged += (_,_) => Schedule();
        IsVisibleChanged += (_,_) => Schedule();
        Closed += (_,_) => { reading?.Cancel(); probe?.Cancel(); timer.Stop(); clock.Stop(); process.Dispose(); };
        if (Environment.GetCommandLineArgs() is [_, "--verify-startup"])
        {
            // Installer accepts only an explicit first-render acknowledgement.
            ShowInTaskbar = false;
            ContentRendered += (_, _) => Application.Current.Shutdown(42);
        }
        Navigate(0);
    }

    static Button ActionButton(string title, Action run)
    {
        var button = new Button { Content = new TextBlock { Text=title } };
        AutomationProperties.SetName(button, title);
        button.Click += (_,_) => run();
        return button;
    }

    void Navigate(int index)
    {
        reading?.Cancel();
        probe?.Cancel();
        page = index;
        foreach (Button item in Rail.Children)
        {
            bool selected = Rail.Children[index] == item;
            item.FontWeight = selected ? FontWeights.Bold : FontWeights.Normal;
            item.SetResourceReference(Control.ForegroundProperty, selected ? "Accent" : "Ink");
            item.SetResourceReference(Control.BackgroundProperty, selected ? "Surface" : "Base");
        }
        Heading.Text = Pages[index];
        Home.Visibility = page==0 ? Visibility.Visible : Visibility.Collapsed;
        Details.Children.Clear();
        Scroll.ScrollToTop();
        if (index is >0 and <6)
        {
            string[] info = ["", "Для чтения таблицы ARP откройте OpenWrt.", "Для чтения состояния интерфейса откройте OpenWrt.",
                "Профили очередей требуют испытаний с проверкой задержки и скорости.",
                "Ревизия R4A и версия прошивки неизвестны.",
                "Provider Shield · роутер только для чтения."];
            string[][] locked = [[], ["Ограничить скорость", "Отключить устройство"], ["Изменить Wi-Fi"],
                ["Включить игровой режим"], ["Изменить конфигурацию"], ["Создать копию роутера", "Откатить изменения роутера"]];
            Details.Children.Add(new TextBlock { Text=info[index]+" Изменения заблокированы до проверки отката на стенде и явного согласия.", Margin=new Thickness(4,4,4,16) });
            foreach (var label in locked[index]) Details.Children.Add(new Button { Content=label, IsEnabled=false });
        }
        RouterSummary(index);
        if (page == 4) RouterPanel();
        if (page == 3) ShowDiagnostics();
        if (page == 5) { ShowVault(); HistoryPanel(); }
        if (page == 6)
        {
            Choice("Палитра", Palettes.Select(p=>p[0]).ToArray(), palette, i=>palette=i);
            Choice("Тема · светлое время с 07 до 19 ч", ["Светлая","Тёмная","Системная","По времени"], mode, i=>mode=i);
            Choice("Интервал измерений на ПК", ["Обычный · 1 с","Экономный · 3 с","Минимальный · 10 с","Пауза"], interval, i=>interval=i);
            Details.Children.Add(new TextBlock { Text="Папка настроек\n"+folder, Margin=new Thickness(4,20,4,0) });
        }
        Schedule();
    }

    void Choice(string label, string[] items, int current, Action<int> apply)
    {
        Details.Children.Add(new TextBlock { Text=label, Margin=new Thickness(4,12,4,4) });
        var choice = new ComboBox { ItemsSource=items, SelectedIndex=current, Padding=new Thickness(10) };
        AutomationProperties.SetName(choice,label);
        choice.SelectionChanged += (_,_) => { apply(choice.SelectedIndex); Save(); };
        Details.Children.Add(choice);
    }

    void Save()
    {
        Theme();
        Schedule();
        try {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "appearance.txt"), $"{mode}{palette}{interval}");
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            journal.Record(Activity.PreferencesTemporary);
            MessageBox.Show(this,"Настройки действуют только до закрытия окна. Нет доступа к папке данных.");
        }
    }

    void Theme()
    {
        dark = mode switch {
            0 => false, 1 => true, 3 => DateTime.Now.Hour is <7 or >=19,
            _ => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1) is 0
        };
        var p = Palettes[palette];
        void Set(string key, string hex, Brush system) =>
            Resources[key] = SystemParameters.HighContrast ? system : new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        Set("Base", dark?p[1]:p[4], SystemColors.WindowBrush);
        Set("Surface", dark?p[2]:"#FFFFFF", SystemColors.WindowBrush);
        Set("Accent", dark?p[3]:p[5], SystemColors.HotTrackBrush);
        Set("Ink", dark?"#FAFAFA":"#151521", SystemColors.WindowTextBrush);
        Quick.Content = dark ? "☀ Светлая" : "☾ Тёмная";
    }

    void Schedule()
    {
        timer.Stop();
        clock.Stop();
        if (!IsVisible || WindowState==WindowState.Minimized) { reading?.Cancel(); probe?.Cancel(); Reset(); return; }
        clock.Start();
        if (page!=0 || interval==3) { Reset(); return; }
        timer.Interval = TimeSpan.FromSeconds(new[] {1,3,10}[interval]);
        Sample();
        timer.Start();
    }

    void ExitWindow(object s, RoutedEventArgs e) => Close();
    void MinimizeWindow(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void MoveWindow(object s, MouseButtonEventArgs e) => DragMove();
    void ToggleTheme(object s, RoutedEventArgs e) { mode = dark?0:1; Save(); if (page==6) Navigate(6); }
}
