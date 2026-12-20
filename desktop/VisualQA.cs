#if VISUAL_QA
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;

namespace H1R0.Network;

// Only compiled into the standalone test build. No credentials or real connection.
public partial class MainWindow
{
    static readonly string Output=System.IO.Path.GetFullPath("evidence/windows-qa");
    static void Check(bool ok,string reason)
    {
        if(!ok) throw new InvalidDataException(reason);
    }
    static System.Collections.Generic.IEnumerable<T> Controls<T>(DependencyObject root) where T:DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T control) yield return control;
            foreach (var nested in Controls<T>(child)) yield return nested;
        }
    }

    void CaptureFrame(string name, Window? target=null)
    {
        target ??= this;
        target.UpdateLayout();
        var dpi=VisualTreeHelper.GetDpi(target);
        var bmp=new RenderTargetBitmap((int)Math.Round(target.ActualWidth*dpi.DpiScaleX),
            (int)Math.Round(target.ActualHeight*dpi.DpiScaleY),dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
        bmp.Render(target);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var file=File.Create(System.IO.Path.Combine(Output,name+".png"));
        png.Save(file);
    }

    async void VisualRun(object? sender, EventArgs e)
    {
        ContentRendered -= VisualRun;
        Directory.CreateDirectory(Output);
        try
        {
            await Task.Delay(350);
            Check(IsVisible && new WindowInteropHelper(this).Handle!=IntPtr.Zero,"No native window");
            var dpi=VisualTreeHelper.GetDpi(this);
            if (Environment.GetCommandLineArgs() is [_, "--verify-preferences"])
            {
                Check(mode==1 && dark && palette==2 && profiles.Load(0)==(mode,palette,interval)
                    && ((SolidColorBrush)FindResource("Base")).Color.ToString().EndsWith(Palettes[2][1][1..]),
                    "Restart preferences");
                CaptureFrame("extra-restart");
                File.WriteAllText(Output+"/restart.txt","Graphite Dark restored in second process");
                Application.Current.Shutdown(0);
                return;
            }
            File.WriteAllText(Output+"/monitor.txt",$"{SystemParameters.PrimaryScreenWidth*dpi.DpiScaleX:F0}x{SystemParameters.PrimaryScreenHeight*dpi.DpiScaleY:F0} · {dpi.PixelsPerInchX:F0} DPI");
            Check(ActualWidth<ActualHeight && Math.Abs(ActualWidth/ActualHeight-450d/836)<.01,"Window proportions");
            Check(Rail.Children.Count==7 && Rail.Width<55 && Tools.Columns==2 && Tools.Rows==3 &&
                Metrics.Columns==2 && Metrics.Rows==2 && Tools.Children.Count==6,"Structure");
            Check(ResizeMode==ResizeMode.CanMinimize && WindowStyle==WindowStyle.None,"Chrome");
            void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Point At(UIElement el) => el.TranslatePoint(new Point(),Stage);
            Check(At(Chrome).Y<At(StatusLine).Y && At(StatusLine).Y<At(Selector).Y &&
                  At(Rail).X<At(Selector).X && At(Selector).Y<At(NetworkCard).Y &&
                  At(NetworkCard).Y<At(Metrics).Y && At(Metrics).Y<At(Chart).Y &&
                  At(Chart).Y<At(Tools).Y,"Design Lock component order");
            for(int n=0;n<6;n++)
            {
                var cell=Tools.Children[n];
                Check(Math.Abs(At(cell).X-At(Tools.Children[n%2]).X)<2 &&
                    Math.Abs(At(cell).Y-At(Tools.Children[n/2*2]).Y)<2,"Tile alignment");
            }
            for(int p=0;p<3;p++)
            {
                palette=p; mode=1; Theme();
                for(int t=0;t<2;t++)
                {
                    Click(Quick);
                    Check(palette==p && mode==t && dark==(t==1),"Toggle state");
                    Check(((SolidColorBrush)FindResource("Base")).Color.ToString().EndsWith(Palettes[p][dark?1:4][1..]),"Palette not applied");
                    for(int i=0;i<7;i++)
                    {
                        Click((Button)Rail.Children[i]);
                        await Task.Delay(i==0?550:280);
                        UpdateLayout();
                        Check(page==i && Selector.SelectedIndex==i && (string)Selector.SelectedItem==Pages[i] &&
                            (i==0 ? Home.IsVisible : Details.Children.Count>0 && !Home.IsVisible),"Navigation");
                        File.AppendAllText(Output+"/geometry.txt",$"{p} {t} {i} {Pages[i]} | {ActualWidth:F1}x{ActualHeight:F1} DIP | scroll {Scroll.ScrollableHeight:F1} | horizontal {Scroll.ScrollableWidth:F1}\n");
                        CaptureFrame($"p{p}-t{t}-s{i}");
                    }
                }
            }
            Navigate(0);
            for(int i=0;i<6;i++)
            {
                Click((Button)Tools.Children[i]);
                Check(page==i+1,"Tile");
                Navigate(0);
            }
            double w=ActualWidth,h=ActualHeight;
            for(int i=0;i<100;i++)
            {
                bool was=dark;
                Click(Quick);
                await Task.Delay(12);
                Check(dark!=was && palette==2 && ActualWidth==w && ActualHeight==h &&
                      profiles.Load(0)==(mode,palette,interval),"Theme cycle");
            }
            await Task.Delay(280);
            await Task.Delay(4200);
            CaptureFrame("extra-sampling");
            SetLatency(42,0);
            Check(latencyExpiry.IsEnabled && StateTitle.Text=="Повышенная задержка","Latency state");
            SetLatency(null,0);
            Check(!latencyExpiry.IsEnabled && values[2].Text=="—","Stale latency");
            ForgetSnapshot(RouterProblem.Overloaded);
            UpdateRouterStatus();
            Check(StateTitle.Text=="Перегрузка","Overload state");
            CaptureFrame("extra-overload");
            ForgetSnapshot(RouterProblem.Unavailable);
            UpdateRouterStatus();
            Check(StateTitle.Text=="Нет подключения","Disconnected state");
            CaptureFrame("extra-unavailable");
            ForgetSnapshot();
            Selector.SelectedIndex=1;
            Check(page==1,"Section selector");
            Click(SettingsButton);
            Check(page==6,"Settings shortcut");
            Check(Quick.Focus() && Quick.IsKeyboardFocused,"Quick switch focus");
            CaptureFrame("extra-focus");
            Scroll.ScrollToEnd();
            await Task.Delay(250);
            CaptureFrame("extra-settings-end");
            var digest=Controls<TextBox>(Details).Single(t=>System.Windows.Automation.AutomationProperties.GetName(t)=="SHA-256 архива обновления");
            var verify=Controls<Button>(Details).Single(t=>System.Windows.Automation.AutomationProperties.GetName(t)=="Выбрать ZIP и проверить");
            digest.Text=new string('x',64);
            Check(!verify.IsEnabled,"Malformed archive digest");
            digest.Text=new string('a',64);
            Check(verify.IsEnabled,"Valid digest length");
            digest.Clear();
            Check(!verify.IsEnabled,"Empty digest");
            var label = (TextBlock)Controls<CheckBox>(Details).Single().Content;
            Check(label.TextWrapping==TextWrapping.Wrap && label.ActualWidth>0 &&
                label.TranslatePoint(new Point(label.ActualWidth,0),Scroll).X<=Scroll.ViewportWidth+1,
                "Notification caption overflows");
            // RFC 5737 addresses, locally administered MACs. Test data never enters the transport.
            ShowSnapshot(new RouterSnapshot(5,32,[
                new Neighbour("QA Laptop","192.0.2.10","02:00:00:00:00:10"),
                new Neighbour(null,"192.0.2.11","02:00:00:00:00:11")
            ],null,null,null,DateTimeOffset.UtcNow,new RouterInfo("Lab Router","r1234-abc",90061,32768)));
            Navigate(4);
            await Task.Delay(280);
            Check(routerInfo?.Text.Contains("Lab Router")==true && routerInfo.Text.Contains("1 д 1 ч 1 мин"),"Router details");
            CaptureFrame("extra-synthetic-router");
            Navigate(1);
            await Task.Delay(260);
            Check(Controls<Expander>(Details).Count()==2,"Device rows");
            var named = Controls<CheckBox>(Details).Single();
            named.IsChecked=true;
            Check(Controls<Expander>(Details).Count()==1,"Named filter");
            var search = Controls<TextBox>(Details).Single();
            search.Text="192.0.2.11";
            Check(!Controls<Expander>(Details).Any(),"Combined filter");
            named.IsChecked=false;
            var row=Controls<Expander>(Details).Single();
            row.IsExpanded=true;
            await Task.Delay(240);
            Check(Controls<TextBlock>(row).Any(t=>t.Text.Contains("02:00:00:00:00:11")),"Selected device");
            CaptureFrame("extra-synthetic-device");
            var fresh=snapshot!;
            CheckAge(TimeSpan.FromSeconds(89));
            Check(snapshot!=null,"Premature expiry");
            CheckAge(SnapshotLifetime);
            await Task.Delay(240);
            Check(snapshot==null && arpSamples.Count==0 && !expiry.IsEnabled &&
                !Controls<Expander>(Details).Any() && StateTitle.Text=="Снимок устарел","Stale device rows");
            Navigate(0);
            await Task.Delay(260);
            CaptureFrame("extra-expired");
            Navigate(4);
            ShowSnapshot(fresh);
            ForgetSnapshot(RouterProblem.Denied);
            Check(routerInfo!=null && !routerInfo.Text.Contains("Lab Router") && arpSamples.Count==0,"Leaked snapshot");
            Navigate(1);
            await Task.Delay(260);
            Check(Connection.Text=="Нет доступа" && !Controls<Expander>(Details).Any(),"Access denied");
            CaptureFrame("extra-access-denied");
            ForgetSnapshot();
            var saved = (mode,palette,interval);
            bool inspected = false;
            inspectDialog = (dialog,cancel) => {
                inspected = cancel.IsDefault && cancel.IsCancel && cancel.IsKeyboardFocused;
                CaptureFrame("extra-restore-dialog",dialog);
                Click(cancel);
            };
            try { ApplyPreferences([0,0,0], imported:true); }
            finally { inspectDialog=null; }
            Check(inspected && saved==(mode,palette,interval),"Cancel restore without changing preferences");
            Navigate(4);
            using (var pending = new System.Threading.CancellationTokenSource())
            {
                reading = pending;
                Navigate(0);
                Check(pending.IsCancellationRequested,"Navigation did not stop reading");
                reading=null;
            }
            using (var pending = new System.Threading.CancellationTokenSource())
            {
                reading=pending;
                WindowState=WindowState.Minimized;
                await Task.Delay(180);
                Check(pending.IsCancellationRequested && !timer.IsEnabled && !clock.IsEnabled,"Minimize did not stop monitoring");
                reading=null;
                WindowState=WindowState.Normal;
                await Task.Delay(250);
                Check(timer.IsEnabled && clock.IsEnabled && reading==null,"Resume created a router session");
            }
            File.WriteAllText(Output+"/checks.txt","42 rendered WPF frames; 100 manual toggles, persisted indices, palette, 6 tiles, 7 actual sections, navigation cancellation and minimize/resume. Human review required.");
            Application.Current.Shutdown(0);
        }
        catch(Exception ex)
        {
            File.WriteAllText(Output+"/failure.txt",ex.ToString());
            Application.Current.Shutdown(1);
        }
    }
}
#endif
