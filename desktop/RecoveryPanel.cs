using Microsoft.Win32;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace H1R0.Network;

public partial class MainWindow
{
    bool keyBusy;

    void RecoveryPanel()
    {
        var controls = new StackPanel();
        var panel = new Expander { Header = "Восстановление на другом ПК", Content = controls,
            Margin = new Thickness(4,12,4,8) };
        panel.SetResourceReference(Control.ForegroundProperty, "Ink");
        controls.Children.Add(new TextBlock {
            Text = "До переноса папки сохраните копию и экспортируйте ключ. История доступна только в текущем профиле Windows. Сохраните файл appearance.h1vault до следующего резервирования. Для каждой копии нужен свой ключ .h1key. Храните их отдельно.\n\nВведите уникальную парольную фразу от 16 символов. При её потере перенос станет невозможным.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4,8,4,8)
        });
        PasswordBox Field(string caption)
        {
            var field = new PasswordBox { MaxLength = 256, Padding = new Thickness(8) };
            AutomationProperties.SetName(field, caption);
            controls.Children.Add(new TextBlock { Text = caption, Margin = new Thickness(4) });
            controls.Children.Add(field);
            return field;
        }
        var phrase = Field("Парольная фраза");
        var repeat = Field("Повторите фразу только при создании ключа");
        controls.Children.Add(ActionButton("Сохранить ключ последней копии", () => Transfer(true)));
        controls.Children.Add(ActionButton("Открыть копию с ключом", () => Transfer(false)));
        panel.Collapsed += (_,_) => { phrase.Clear(); repeat.Clear(); };
        Details.Children.Add(panel);

        async void Transfer(bool export)
        {
            if (keyBusy) return;
            keyBusy = true;
            controls.IsEnabled = false;
            char[] chars = [], confirmation = [];
            try
            {
                chars = ReadPhrase(phrase);
                confirmation = ReadPhrase(repeat);
                if (chars.AsSpan().Trim().Length < 16 || (export && !chars.AsSpan().SequenceEqual(confirmation)))
                {
                    WaveDialog("Secure Vault", "Нужно не менее 16 символов. При сохранении введите одинаковые фразы.");
                    return;
                }
                const string filter = "Ключ восстановления (*.h1key)|*.h1key";
                if (export)
                {
                    var save = new SaveFileDialog { Filter = filter, FileName = "appearance.h1key",
                        OverwritePrompt = false, Title = "Сохранить ключ в новый файл отдельно от копии" };
                    if (save.ShowDialog(this) != true) return;
                    string path = save.FileName;
                    if (!Path.GetExtension(path).Equals(".h1key", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException();
                    await Task.Run(() => new PreferenceVault(folder).ExportKey(path, chars));
                    journal.Record(Activity.Exported);
                    if (IsVisible) WaveDialog("Secure Vault", "Ключ сохранён и проверен. Исходная копия находится в " +
                        Path.Combine(folder, "appearance.h1vault"));
                }
                else
                {
                    var backup = new OpenFileDialog { Filter = "Копия настроек|*.h1vault;*.h1vault.previous" };
                    var key = new OpenFileDialog { Filter = filter };
                    if (backup.ShowDialog(this) != true || key.ShowDialog(this) != true) return;
                    string source = backup.FileName, path = key.FileName;
                    var data = await Task.Run(() => PreferenceVault.Recover(source, path, chars));
                    if (IsVisible && page == 5) ApplyPreferences(data, imported:true);
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                or CryptographicException or NotSupportedException or ArgumentException)
            {
                journal.Record(Activity.VaultFailure);
                if (IsVisible) WaveDialog("Secure Vault", "Не удалось проверить ключ. Проверьте фразу, пару файлов и доступ к папке. Для экспорта укажите новое имя.");
            }
            finally
            {
                Array.Clear(chars);
                Array.Clear(confirmation);
                phrase.Clear();
                repeat.Clear();
                controls.IsEnabled = true;
                keyBusy = false;
            }
        }
    }

    static char[] ReadPhrase(PasswordBox box)
    {
        using var secret = box.SecurePassword;
        box.Clear();
        var buffer = new char[secret.Length];
        var pointer = Marshal.SecureStringToGlobalAllocUnicode(secret);
        try { Marshal.Copy(pointer, buffer, 0, buffer.Length); return buffer; }
        finally { Marshal.ZeroFreeGlobalAllocUnicode(pointer); }
    }
}
