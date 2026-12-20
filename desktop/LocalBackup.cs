using System;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;

namespace H1R0.Network;

public partial class MainWindow
{
    void ShowVault()
    {
        Details.Children.Add(new TextBlock {
            Text = "Secure Vault · настройки клиента\nТема, палитра и частота опроса. Локальный ключ привязан к текущему профилю Windows.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4,16,4,8)
        });
        Details.Children.Add(ActionButton("Сохранить защищённую копию", () => LocalBackup(null)));
        Details.Children.Add(ActionButton("Восстановить последнюю копию", () => LocalBackup(false)));
        Details.Children.Add(ActionButton("Восстановить предыдущую копию", () => LocalBackup(true)));
        RecoveryPanel();
    }

    void LocalBackup(bool? previous)
    {
        var vault = new PreferenceVault(folder);
        try
        {
            if (previous is null)
            {
                vault.Backup([(byte)mode, (byte)palette, (byte)interval]);
                journal.Record(Activity.Backup);
                WaveDialog("Secure Vault", "Копия настроек клиента создана и проверена.");
                return;
            }
            byte[] data = vault.Restore(previous.Value);
            ApplyPreferences(data);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or
            UnauthorizedAccessException or CryptographicException or NotSupportedException)
        {
            journal.Record(Activity.VaultFailure);
            WaveDialog("Secure Vault", "Операция отменена. Проверьте доступ к файлам, профиль Windows и целостность копии.");
        }
    }

    void ApplyPreferences(byte[] data, bool imported=false)
    {
        if (!WaveDialog("Secure Vault", (imported ? "Версия внешней копии не сверяется с локальной историей.\n" : "") + "Заменить тему, палитру и интервал измерений на ПК?",
            "Восстановить")) return;
        (mode, palette, interval) = (data[0], data[1], data[2]);
        journal.Record(Activity.Restored);
        Save();
    }
}
