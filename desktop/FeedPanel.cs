using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace H1R0.Network;

public partial class MainWindow
{
    readonly CancellationTokenSource feedLifetime=new();
    readonly PublisherFeed? publisher=BuildChannel();

    static PublisherFeed? BuildChannel()
    {
        var app=typeof(MainWindow).Assembly;
        var metadata=app.GetCustomAttributes<AssemblyMetadataAttribute>().ToList();
        string? Pin(string key)=>metadata.FirstOrDefault(e=>e.Key==key)?.Value;
        if (Pin("PublisherOrigin") is not string root || Pin("PublisherKey") is not string key)
            return null;
        try { return new PublisherFeed(root,key,app.GetName().Version!); }
        catch(Exception e) when (e is ArgumentException or FormatException or InvalidDataException)
        { return null; }
    }

    async void StartupUpdate(object? sender,EventArgs args)
    {
        ContentRendered-=StartupUpdate;
        if (publisher==null || !profiles.CheckUpdates) return;
        try
        {
            var offer=await publisher.Check(feedLifetime.Token);
            if (feedLifetime.IsCancellationRequested) return;
            Notice.Text=$"Доступна версия {offer.Version} · Настройки → Обновления";
            NoticePanel.Visibility=Visibility.Visible;
        }
        catch(Exception e) when (PublisherFeed.ExpectedFailure(e))
        {
            if (feedLifetime.IsCancellationRequested) return;
            Notice.Text="Проверка обновлений не удалась. Повторите в настройках.";
            NoticePanel.Visibility=Visibility.Visible;
        }
    }

    StackPanel ChannelControls()
    {
        var group=new StackPanel();
        if (publisher==null)
        {
            group.Children.Add(LabelText("Канал отключён. В сборке нет ключа издателя. SHA-256 проверяет только целостность.",true));
            return group;
        }
        var status=LabelText("",true);
        var auto=ActionButton("",()=>{});
        void Caption()=>auto.Content=LabelText(profiles.CheckUpdates?"Отключить проверку при запуске":"Проверять при запуске");
        Caption();
        auto.Click+=(_,_)=>{
            try { profiles.CheckUpdates=!profiles.CheckUpdates; Caption(); }
            catch(Exception e) when (e is IOException or UnauthorizedAccessException)
            { status.Text="Не удалось сохранить выбор."; }
        };
        var check=ActionButton("Проверить обновления",()=>{});
        var download=ActionButton("Скачать и проверить",()=>{});
        var stop=ActionButton("Отменить",()=>{});
        PublisherFeed.Offer? offer=null;
        CancellationTokenSource? active=null;
        stop.IsEnabled=download.IsEnabled=false;
        stop.Click+=(_,_)=>active?.Cancel();
        group.Unloaded+=(_,_)=>active?.Cancel();
        async void Run(bool fetch)
        {
            if (active!=null) return;
            using var op=CancellationTokenSource.CreateLinkedTokenSource(feedLifetime.Token);
            active=op;
            check.IsEnabled=download.IsEnabled=false;
            stop.IsEnabled=true;
            status.Text="Проверка…";
            try
            {
                if (!fetch)
                {
                    offer=await publisher.Check(op.Token);
                    status.Text=$"{offer.Version} · {offer.Bytes/1048576d:N2} МиБ\n{offer.Notes}";
                }
                else if (offer!=null)
                {
                    var path=await publisher.Download(offer,Path.Combine(folder,"Cache","Updates"),op.Token);
                    status.Text=$"Проверен {path}\nSHA-256 {offer.Digest}\nУстановка вручную через доверенный Update.ps1.";
                }
            }
            catch(Exception e) when (PublisherFeed.ExpectedFailure(e))
            {
                offer=null;
                status.Text=op.IsCancellationRequested?"Отменено.":"Не удалось получить или проверить обновление.";
            }
            finally
            {
                active=null;
                check.IsEnabled=true;
                download.IsEnabled=offer!=null;
                stop.IsEnabled=false;
            }
        }
        check.Click+=(_,_)=>Run(false);
        download.Click+=(_,_)=>Run(true);
        foreach (var item in new UIElement[]{auto,check,download,stop,status}) group.Children.Add(item);
        return group;
    }
}
