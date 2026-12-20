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
        SourceInitialized += (_,_) => {
            ((System.Windows.Interop.HwndSource)PresentationSource.FromVisual(this)).AddHook(DisplayMessage);
            Fit();
        };
        Loaded += (_,_) => FitToDesktop();
        LocationChanged += (_,_) => Fit();
        DpiChanged += (_,_) => Dispatcher.BeginInvoke(FitToDesktop);
        profiles = new ProfileStore(folder);
        LoadLocalPreferences();
        Theme();
        InitShell();
        UpdateRouterStatus();
#if VISUAL_QA
        ContentRendered += VisualRun;
#endif
        latencyExpiry.Tick += (_,_) => SetLatency(null,0);
        expiry.Tick += (_,_) => CheckAge(age.Elapsed);
        timer.Tick += (_,_) => Sample();
        clock.Tick += (_,_) => Theme();
        StateChanged += (_,_) => { CheckAge(age.Elapsed); Schedule(); };
        IsVisibleChanged += (_,_) => Schedule();
        Closed += (_,_) => { feedLifetime.Cancel(); SubscribeToAvailability(false); reading?.Cancel(); probe?.Cancel(); timer.Stop(); clock.Stop(); expiry.Stop(); latencyExpiry.Stop(); process.Dispose(); };
        if (Environment.GetCommandLineArgs() is [_, "--verify-startup"])
        {
            // Installer accepts only an explicit first-render acknowledgement.
            ShowInTaskbar = false;
            ContentRendered += (_, _) => Application.Current.Shutdown(42);
        }
        else if (publisher!=null) ContentRendered+=StartupUpdate;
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
        if (!lanMonitoring || index!=0) reading?.Cancel();
        probe?.Cancel();
        page = index;
        foreach (Button item in Rail.Children)
        {
            bool selected = Rail.Children[index] == item;
            item.SetResourceReference(Control.ForegroundProperty, selected ? "OnAccent" : "Muted");
            item.SetResourceReference(Control.BackgroundProperty, selected ? "Accent" : "Base");
            AutomationProperties.SetItemStatus(item, selected?"Выбрано":"");
            if(selected) Fade(item);
        }
        Selector.SelectedIndex=index;
        Home.Visibility = page==0 ? Visibility.Visible : Visibility.Collapsed;
        Details.Children.Clear();
        Scroll.ScrollToTop();
        if(index is >0 and <6) BuildPage(index);
        if(page==5) { ShowVault(); HistoryPanel(); }
        if(page==6)
        {
            var samples = new System.Windows.Controls.Primitives.UniformGrid { Columns=3 };
            foreach(int i in Enumerable.Range(0,3))
            {
                var swatch=ActionButton(Palettes[i][0],()=>{palette=i; Save(); Navigate(6);});
                swatch.Margin=new Thickness(2);
                var content=new StackPanel();
                content.Children.Add(new Border { Background=(Brush)new BrushConverter().ConvertFromString(Palettes[i][dark?3:5])!, CornerRadius=new CornerRadius(5),Height=13,Width=57,Margin=new Thickness(0,0,0,5) });
                content.Children.Add(new TextBlock{Text=Palettes[i][0],FontSize=13});
                swatch.Content=content;
                swatch.Padding=new Thickness(2,7,2,7);
                if(palette==i)swatch.SetResourceReference(Control.BorderBrushProperty,"Accent");
                AutomationProperties.SetItemStatus(swatch,palette==i?"Выбрано":"");
                samples.Children.Add(swatch);
            }
            Details.Children.Add(Section("Палитра",6,samples));
            var modes = new System.Windows.Controls.Primitives.UniformGrid { Columns=2 };
            string[] labels = ["Светлая","Тёмная","Системная","По времени"];
            foreach(int i in Enumerable.Range(0,labels.Length))
            {
                var button = ActionButton(labels[i],()=>{ mode=i; Save(); Navigate(6); });
                button.Margin = new Thickness(2);
                button.SetResourceReference(BackgroundProperty,mode==i?"Accent":"Base");
                button.SetResourceReference(ForegroundProperty,mode==i?"OnAccent":"Ink");
                AutomationProperties.SetItemStatus(button,mode==i?"Выбрано":"");
                modes.Children.Add(button);
            }
            Details.Children.Add(Section("Тема · светло с 07 до 19 ч",14,modes));
            var timing = new ComboBox {
                ItemsSource = new[] { "Обычный · 1 с","Экономный · 3 с","Минимальный · 10 с","Пауза" },
                SelectedIndex = interval
            };
            AutomationProperties.SetName(timing,"Интервал измерений на ПК");
            timing.SelectionChanged += (_,_) => { interval=timing.SelectedIndex; Save(); };
            var groups = new StackPanel();
            groups.Children.Add(SettingsGroup("Мониторинг",LabelText("Интервал измерений на ПК"),timing));
            ProfilePanel(groups);
            groups.Children.Add(SettingsGroup("Хранение и резервные копии",
                LabelText(folder,true),ActionButton("Открыть копии в Безопасности",()=>Navigate(5))));
            groups.Children.Add(UpdatePanel());
            groups.Children.Add(SettingsGroup("Дополнительно",ActionButton("Журнал в Безопасности",()=>Navigate(5))));
            Details.Children.Add(new Border { Style=(Style)FindResource("Card"),Child=groups });
        }
        Schedule();
    }

    void Save()
    {
        Theme();
        Schedule();
        try {
            profiles.Save(0, mode, palette, interval);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            journal.Record(Activity.PreferencesTemporary);
            WaveDialog("Настройки","Настройки действуют только до закрытия окна. Нет доступа к папке данных.");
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
        Set("Accent", dark?p[3]:p[5], SystemColors.HighlightBrush);
        Set("Ink", dark?"#FAFAFA":"#151521", SystemColors.WindowTextBrush);
        Set("Muted",dark?"#C1C3CD":"#525666",SystemColors.WindowTextBrush);
        Set("Line",dark?"#40424C":"#DADDE6",SystemColors.WindowTextBrush);
        Set("Tint",dark?new[]{"#322B48","#183E50","#1B4438"}[palette]:new[]{"#ECE6FD","#DDF1F7","#D9F1E8"}[palette],SystemColors.WindowBrush);
        Set("Good",dark?"#62DDB0":"#14694E",SystemColors.WindowTextBrush);
        Set("Warn",dark?"#FFCB77":"#8B4500",SystemColors.WindowTextBrush);
        Set("OnAccent",dark?"#111114":"#FFFFFF",SystemColors.HighlightTextBrush);
        Quick.Content = Icon(dark?14:15,19);
        Quick.ToolTip = dark?"Светлая тема":"Тёмная тема";
    }

    void Schedule()
    {
        timer.Stop();
        clock.Stop();
        if (!IsVisible || WindowState==WindowState.Minimized) { reading?.Cancel(); probe?.Cancel(); Reset(); return; }
        clock.Start();
        if (page!=0 || interval==3) { Reset(); return; }
        if (lanMonitoring)
        {
            Reset();
            Source.Text="LAN роутера · 60 секунд";
            return;
        }
        timer.Interval = TimeSpan.FromSeconds(new[] {1,3,10}[interval]);
        Sample();
        timer.Start();
    }

    void ExitWindow(object s, RoutedEventArgs e) => Close();
    void MinimizeWindow(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void MoveWindow(object s, MouseButtonEventArgs e) { DragMove(); FitToDesktop(); }
    void ToggleTheme(object s, RoutedEventArgs e) { mode = dark?0:1; Save(); Fade(Quick); if (page==6) Navigate(6); }
}
