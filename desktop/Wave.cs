using System.Windows.Documents;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Input;
using System.Windows.Automation;
using Path = System.Windows.Shapes.Path;

namespace H1R0.Network;

public partial class MainWindow
{
    static readonly string[] Symbols = [
        "M3 3H10V10H3Z M14 3H21V10H14Z M3 14H10V21H3Z M14 14H21V21H14Z",
        "M13 16H4Q2 16 2 14V5Q2 3 4 3H18Q20 3 20 5V7M9 16V20M6 20H12M15 10H22V22H15Z M18 19H19",
        "M2 8Q12 -1 22 8 M5 12Q12 5 19 12 M8 16Q12 12 16 16 M11.5 20H12.5",
        "M3 19A10 10 0 1 1 21 19H3Z M12 14L17 8M6 12L5 11M12 7V6 M11 15A1 1 0 1 1 13 15A1 1 0 1 1 11 15",
        "M4 13H20Q22 13 22 15V19Q22 21 20 21H4Q2 21 2 19V15Q2 13 4 13M12 13V9M6 5Q12 0 18 5M9 8Q12 5 15 8M6 17H7M10 17H11",
        "M12 2L21 6V12Q21 18 12 22Q3 18 3 12V6Z M8 12L11 15L16 9",
        "M10 2H14L15 5L18 5L21 9L19 12L21 15L18 19L15 19L14 22H10L9 19L6 19L3 15L5 12L3 9L6 5L9 5Z M9 12A3 3 0 1 1 15 12A3 3 0 1 1 9 12",
        "M9 5A3 3 0 1 1 15 5A3 3 0 1 1 9 5Z M2 19A3 3 0 1 1 8 19A3 3 0 1 1 2 19Z M16 19A3 3 0 1 1 22 19A3 3 0 1 1 16 19Z M12 8V12 M5 16V14Q5 12 7 12H17Q19 12 19 14V16",
        "M12 3V20M5 13L12 20L19 13", "M12 21V4 M5 11L12 4L19 11",
        "M2 12H7L10 4L14 20L17 12H22",
        "M2 4H22V17H2Z M12 17V21M7 21H17",
        "M2 12A10 10 0 1 1 22 12A10 10 0 1 1 2 12M12 11V16M12 7V7.5",
        "M5 10H19V21H5Z M8 10V7A4 4 0 1 1 16 7V10M12 14V17",
        "M7 12A5 5 0 1 1 17 12A5 5 0 1 1 7 12M12 1V3M12 21V23M1 12H3M21 12H23M4 4L6 6M18 18L20 20M4 20L6 18M18 6L20 4",
        "M21 14A9 9 0 0 1 10 3A9.2 9.2 0 1 0 21 14Z",
        "M4 12H20","M5 5L19 19M19 5L5 19","M5 12L10 17L20 7"
    ];

    new static FrameworkElement Icon(int index, double size=18)
    {
        var path = new Path { Data=Geometry.Parse(Symbols[index]), StrokeThickness=2,
            StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round, StrokeLineJoin=PenLineJoin.Round };
        path.SetBinding(Path.StrokeProperty, new System.Windows.Data.Binding {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.Self),
            Path = new PropertyPath(TextElement.ForegroundProperty)
        });
        var canvas = new Canvas { Width=24, Height=24 };
        canvas.Children.Add(path);
        return new Viewbox { Width=size, Height=size, Child=canvas, HorizontalAlignment=HorizontalAlignment.Center };
    }

    static FrameworkElement Glyph(int index, double size=18, string color="Accent")
    {
        var icon = Icon(index,size);
        icon.SetResourceReference(TextElement.ForegroundProperty,color);
        return icon;
    }

    static TextBlock LabelText(string text, bool muted=false)
    {
        var label = new TextBlock { Text=text, Margin=new Thickness(0,3,0,3), TextWrapping=TextWrapping.Wrap };
        label.SetResourceReference(TextBlock.ForegroundProperty,muted?"Muted":"Ink");
        return label;
    }

    Border Section(string title, int icon, params UIElement[] children)
    {
        var body = new StackPanel();
        var header = new DockPanel { Margin=new Thickness(0,0,0,7) };
        var mark = Glyph(icon,20);
        mark.Margin = new Thickness(0,0,9,0);
        header.Children.Add(mark);
        header.Children.Add(new TextBlock { Text=title, FontSize=15, FontWeight=FontWeights.SemiBold });
        body.Children.Add(header);
        foreach (var child in children) body.Children.Add(child);
        return new Border { Style=(Style)FindResource("Card"), Child=body };
    }

    void Fade(UIElement target)
    {
        bool animate=SystemParameters.ClientAreaAnimation;
#if VISUAL_QA
        animate |= exerciseAnimation;
#endif
        if (animate && !SystemParameters.HighContrast)
            target.BeginAnimation(OpacityProperty,new DoubleAnimation(target.Opacity < 1 ? target.Opacity : .68,1,TimeSpan.FromMilliseconds(220)) { FillBehavior=FillBehavior.Stop });
    }

    void NavigateKey(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key >= Key.D1 && e.Key <= Key.D7)
        {
            Navigate(e.Key-Key.D1);
            Rail.Children[page].Focus();
            e.Handled = true;
        }
    }

    void InitShell()
    {
        Logo.Child=Glyph(7,21,"OnAccent");
        MinButton.Content=Icon(16);
        CloseButton.Content=Icon(17);
        SettingsButton.Content=Icon(6);
        SettingsButton.Click+=(_,_)=>Navigate(6);
        Selector.ItemsSource=Pages;
        Selector.SelectionChanged+=(_,_)=>{ if(Selector.SelectedIndex>=0 && page!=Selector.SelectedIndex) Navigate(Selector.SelectedIndex); };
        string[] labels = ["Загрузка","Отдача","Задержка","Устройства"];
        for(int i=0; i<4; i++)
        {
            var box=new StackPanel {Margin=new Thickness(0,1,0,i<2?6:1)};
            var line=new StackPanel {Orientation=Orientation.Horizontal};
            if (i<2)
            {
                var key = new Path { Data=Geometry.Parse("M0 1H19"), VerticalAlignment=VerticalAlignment.Center,
                    StrokeThickness=2, StrokeDashArray=i==0?null:new DoubleCollection {3,2} };
                key.SetResourceReference(Path.StrokeProperty,i==0?"Accent":"Good");
                line.Children.Add(key);
            }
            else line.Children.Add(Glyph(i==2?10:1,16,"Muted"));
            line.Children.Add(new TextBlock {Text=labels[i],Margin=new Thickness(4,0,0,0)});
            ((TextBlock)line.Children[1]).SetResourceReference(ForegroundProperty,"Muted");
            box.Children.Add(line);
            values[i]=new TextBlock {Text="—",FontSize=19,FontWeight=FontWeights.SemiBold};
            if(i<2)values[i].SetResourceReference(ForegroundProperty,i==0?"Accent":"Good");
            AutomationProperties.SetName(values[i],labels[i]);
            box.Children.Add(new Viewbox {
                Child=values[i], StretchDirection=System.Windows.Controls.StretchDirection.DownOnly,
                HorizontalAlignment=HorizontalAlignment.Left
            });
            Metrics.Children.Add(box);
        }
        string[] hints=["","Доступ и скорость","Каналы и сигнал","Пинг и режимы","Данные роутера","Защита и копии","Тема и профили"];
        for(int i=0;i<Pages.Length;i++)
        {
            int target=i;
            var button=ActionButton(Pages[i],()=>Navigate(target));
            button.Width=button.Height=40;
            button.Padding=new Thickness(0);
            button.Content=Icon(i,22);
            button.ToolTip=Pages[i]+"   Ctrl+"+(i+1);
            button.Margin=new Thickness(0,0,0,9);
            AutomationProperties.SetAutomationId(button,"Nav"+i);
            Rail.Children.Add(button);
            if(i==0)continue;
            var tile=ActionButton(Pages[i],()=>Navigate(target));
            var content=new StackPanel();
            var glyph=Glyph(i,22);
            glyph.HorizontalAlignment=HorizontalAlignment.Left;
            content.Children.Add(glyph);
            content.Children.Add(new TextBlock{Text=Pages[i],FontWeight=FontWeights.SemiBold,FontSize=14,Margin=new Thickness(0,5,0,0)});
            var hint=LabelText(hints[i],true);
            hint.FontSize=13;
            hint.Margin=new Thickness(0,1,0,0);
            content.Children.Add(hint);
            tile.Content=content;
            tile.HorizontalContentAlignment=HorizontalAlignment.Left;
            tile.Margin=new Thickness(4);
            tile.MinHeight=80;
            tile.Padding=new Thickness(10,6,10,6);
            tile.SetResourceReference(BackgroundProperty,"Surface");
            tile.SetResourceReference(BorderBrushProperty,"Line");
            Tools.Children.Add(tile);
        }
    }

    enum RouterProblem { Unavailable, Overloaded, Denied, Expired }
    RouterProblem? routerFailure;
    readonly System.Windows.Threading.DispatcherTimer latencyExpiry = new() { Interval=TimeSpan.FromMinutes(1) };
    double? lastDelay;
    int noReply;
    void SetLatency(double? median, int lost)
    {
        latencyExpiry.Stop();
        if (median.HasValue) latencyExpiry.Start();
        lastDelay=median;
        noReply=lost;
        UpdateRouterStatus();
    }

    void UpdateRouterStatus()
    {

        var connected=snapshot!=null && routerFailure==null;
        var loading=reading!=null && !connected && routerFailure==null;
        bool slow=lastDelay>=30;
        var (status,title,message) = routerFailure switch {
            RouterProblem.Denied => ("Нет доступа","Доступ отклонён","Проверьте учётную запись читателя"),
            RouterProblem.Expired => ("Нет данных","Снимок устарел","Повторите чтение в OpenWrt"),
            RouterProblem.Overloaded => ("Перегрузка","Перегрузка","Опрос остановлен"),
            RouterProblem.Unavailable => ("Нет связи","Нет подключения","Проверьте доступ к OpenWrt"),
            _ when loading => ("Подключение…","Подключение…","Запрашиваем данные OpenWrt"),
            _ when slow => (connected?"Снимок получен":"Нет данных","Повышенная задержка","До локального шлюза от 30 мс"),
            _ when connected => ("Снимок получен","Только чтение","Снимок "+snapshot!.Captured.ToString("HH:mm:ss")+" · WAN не проверен"),
            _ => ("Нет данных","Нет данных","Для проверки сети подключите OpenWrt")
        };
        Connection.Text=status;
        StateTitle.Text=title;
        Health.Text=message;
        Lamp.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,connected?"Good":routerFailure!=null?"Warn":"Muted");
        Ring.Child=Glyph(routerFailure!=null?12:slow?10:connected?5:12,30);
        if(values[2]!=null)
        {
            values[2].Text=lastDelay.HasValue?$"{lastDelay:N1} мс":"—";
            values[2].ToolTip=lastDelay.HasValue?$"Последний замер до шлюза · без ответа {noReply} из 10":"Запустите измерение в Оптимизации";
            values[3].ToolTip="ARP не подтверждает, что устройства онлайн";
        }
    }
}
