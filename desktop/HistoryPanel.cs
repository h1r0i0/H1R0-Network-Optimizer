using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace H1R0.Network;

public partial class MainWindow
{
    readonly SessionLog journal = new();
    readonly TextBlock historyText = new() { Margin = new Thickness(4,8,4,0) };

    void HistoryPanel()
    {
        Details.Children.Add(new TextBlock {
            Text = "История сеанса · последние 100 событий\nАдреса, имена устройств и пароли не записываются. Журнал хранится в памяти до закрытия окна.",
            Margin = new Thickness(4,20,4,8)
        });
        Details.Children.Add(ActionButton("Сохранить журнал в новый файл", ExportHistory));
        Details.Children.Add(historyText);
    }

    void ExportHistory()
    {
        var dialog = new SaveFileDialog {
            Filter = "Текст (*.txt)|*.txt",
            FileName = $"H1R0-{DateTime.Now:yyyyMMdd-HHmmss}.txt",
            Title = "Выберите новое имя файла", OverwritePrompt = false
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            using var stream = new FileStream(dialog.FileName, FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(stream);
            foreach (var line in journal.Lines()) writer.WriteLine(line);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        { MessageBox.Show(this, "Не удалось создать журнал. Выберите доступную папку и новое имя файла."); }
    }
}
