using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace H1R0.Network;

public partial class MainWindow
{
    void UpdatePanel()
    {
        var digest = new TextBox { Padding=new Thickness(7), MaxLength=65, TextWrapping=TextWrapping.Wrap };
        AutomationProperties.SetName(digest,"SHA-256 архива обновления");
        var status = LabelText("Введите SHA-256 из доверенного источника.",true);
        AutomationProperties.SetLiveSetting(status,AutomationLiveSetting.Polite);
        var choose = ActionButton("Выбрать ZIP и проверить",()=>{});
        choose.IsEnabled=false;
        digest.TextChanged+=(_,_)=>{
            choose.IsEnabled=UpdatePackage.ValidDigest(digest.Text.Trim());
            status.Text=choose.IsEnabled?"Выберите локальный архив.":"Нужно 64 шестнадцатеричных символа.";
        };
        choose.Click+=async (_,_)=>{
            var dialog=new OpenFileDialog { Title="Проверка обновления", Filter="Пакет H1R0 (*.zip)|*.zip" };
            if (dialog.ShowDialog(this)!=true) return;
            using var pending=new CancellationTokenSource();
            void Stop(object sender,RoutedEventArgs args)=>pending.Cancel();
            choose.Unloaded+=Stop;
            choose.IsEnabled=digest.IsEnabled=false;
            status.Text="Проверяем архив и файлы клиента…";
            string expected=digest.Text.Trim(), path=dialog.FileName;
            try
            {
                await Task.Run(()=>{
                    using var stream=File.OpenRead(path);
                    UpdatePackage.Check(stream,expected,pending.Token);
                });
                status.Text="Хэши совпали. Для установки закройте клиент и запустите доверенный Update.ps1 по инструкции в README установщика.";
            }
            catch (OperationCanceledException) { status.Text="Проверка отменена."; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                or System.Text.Json.JsonException or NotSupportedException or ArgumentException or System.Security.Cryptography.CryptographicException)
            { status.Text="Пакет не подтверждён. Проверьте файл и SHA-256. Установка не выполнялась."; }
            finally
            {
                choose.Unloaded-=Stop;
                choose.IsEnabled=digest.IsEnabled=true;
            }
        };
        Details.Children.Add(Section("Обновления",6,LabelText("SHA-256 всего ZIP"),digest,choose,status));
    }
}
