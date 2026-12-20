// C# 5 for the framework compiler that ships with Windows 10 and 11.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("H1R0 Network Setup")]
[assembly: AssemblyVersion("1.0.0.0")]

internal static class Package
{
    internal const string Exe = "H1R0.Network.exe";
    internal static readonly string Profile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "H1R0.Network");

    internal static bool RuntimeAvailable()
    {
        string root = Environment.GetEnvironmentVariable("DOTNET_ROOT_X64") ??
            Environment.GetEnvironmentVariable("DOTNET_ROOT");
        if (String.IsNullOrEmpty(root) || !File.Exists(Path.Combine(root, "dotnet.exe")))
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet");
        string shared = Path.Combine(root, "shared", "Microsoft.WindowsDesktop.App");
        if (Directory.Exists(shared))
            foreach (string dir in Directory.GetDirectories(shared, "8.0.*"))
            {
                Version version;
                if (Version.TryParse(Path.GetFileName(dir), out version) &&
                    File.Exists(Path.Combine(dir, "PresentationFramework.dll"))) return true;
            }
        return false;
    }

    internal static string LocalFolder(string value)
    {
        if (value.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || value.Length < 4 || value[1] != ':' || value[2] != '\\' ||
            value.Substring(2).IndexOfAny(new char[] { ':', '*', '?', '[', ']' }) >= 0)
            throw new IOException("Выберите отдельную папку на локальном диске.");
        string path = Path.GetFullPath(value).TrimEnd('\\');
        if (path.Length < 4 || path != value.TrimEnd('\\') ||
            new DriveInfo(path.Substring(0, 3)).DriveType == DriveType.Network)
            throw new IOException("Проверьте полный путь и диск.");
        for (DirectoryInfo d = new DirectoryInfo(path); d != null; d = d.Parent)
            if (d.Exists && (d.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Укажите папку без символических ссылок и точек соединения.");
        return path;
    }

    static Stream Asset(string name)
    {
        return typeof(Package).Assembly.GetManifestResourceStream(name);
    }

    static void Invoke(string script, string dest, bool portable, bool shortcut, bool repair)
    {
        // Run only the embedded script. User-supplied paths are bound as data.
        using (var runspace = RunspaceFactory.CreateRunspace())
        using (var ps = PowerShell.Create())
        using (var source = new StreamReader(Asset(script)))
        {
            runspace.ThreadOptions = PSThreadOptions.UseCurrentThread;
            runspace.Open();
            ps.Runspace = runspace;
            ps.AddScript(source.ReadToEnd()).AddParameter("Destination", dest);
            if (script == "Uninstall.ps1")
            {
                ps.AddParameter("Confirm", false).Invoke();
                return;
            }

            var temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(temp);
            try
            {
                foreach (string file in new [] { Exe, "H1R0.Network.dll", "H1R0.Network.deps.json",
                    "H1R0.Network.runtimeconfig.json", "checksums.json" })
                using (var input = Asset(file))
                using (var output = new FileStream(Path.Combine(temp, file), FileMode.CreateNew, FileAccess.Write))
                    input.CopyTo(output);
                using (var manifest = Asset("checksums.json"))
                using (var sha = SHA256.Create())
                    ps.AddParameter("ManifestHash", BitConverter.ToString(sha.ComputeHash(manifest)).Replace("-", ""));
                ps.AddParameter("Source", temp).AddParameter("CheckStartup");
                if (portable) ps.AddParameter("Portable");
                if (shortcut) ps.AddParameter("Shortcut");
                if (repair) ps.AddParameter("Repair");
                var result = ps.Invoke();
                if (result.Count == 0 || !result[result.Count - 1].ToString().StartsWith("Installed ", StringComparison.Ordinal))
                    throw new IOException("Сценарий не подтвердил установку.");
            }
            finally { Directory.Delete(temp, true); }
        }
    }

    internal enum Action { Install, Repair, Remove }

    internal static void Apply(Action action, string path, bool portable, bool shortcut, bool reset)
    {
        using (var gate = new Mutex(false, "H1R0.Network.Package"))
        {
            // The embedded scripts re-enter this mutex on the same thread.
            try { if (!gate.WaitOne(0)) throw new IOException("Уже выполняется установка."); }
            catch (AbandonedMutexException) { }
            try
            {
                string dest = LocalFolder(path);
                string exe = Path.Combine(dest, Exe);
                bool pending = Directory.Exists(dest) && Directory.GetDirectories(dest, ".install-*").Length > 0;
                if (action == Action.Repair && !pending && !File.Exists(exe))
                    throw new IOException("Выберите папку установленной программы.");
                bool marker = File.Exists(Path.Combine(dest, "portable.flag"));
                if (action == Action.Remove && reset && marker != portable)
                    throw new IOException("Режим установки изменился. Проверьте папку и повторите.");
                if (action == Action.Remove || File.Exists(exe) || pending)
                    portable = marker;
                string root = portable ? dest : Profile;
                string data = LocalFolder(Path.Combine(root, "Data"));
                LocalFolder(Path.Combine(root, "Cache"));
                if (action != Action.Remove)
                {
                    if (!RuntimeAvailable()) throw new IOException("Установите .NET 8 Desktop Runtime x64 и повторите.");
                    Invoke("Install.ps1", dest, portable, shortcut && !portable, action == Action.Repair && pending);
                    if (!File.Exists(exe)) throw new IOException("Установка не завершена.");
                    return;
                }
                if (reset && !File.Exists(Path.Combine(dest, "H1R0.Network.runtimeconfig.json")))
                    throw new IOException("Сначала восстановите программу или сохраните настройки.");
                Invoke("Uninstall.ps1", dest, false, false, false);
                if (File.Exists(exe)) throw new IOException("Удаление не завершено.");
                if (reset && Directory.Exists(data))
                {
                    // This location can contain unrelated or encrypted files. Never recursively delete it.
                    LocalFolder(data);
                    foreach (string file in new [] { "appearance.txt", "network-alerts.txt", "check-updates.txt",
                        "profile-1.txt", "profile-2.txt", "profile-3.txt" })
                        File.Delete(Path.Combine(data, file));
                }
            }
            finally { gate.ReleaseMutex(); }
        }
    }
}

internal sealed class Wizard : Form
{
    readonly ComboBox action = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly TextBox folder = new TextBox { AccessibleName = "Папка приложения" };
    readonly CheckBox portable = new CheckBox { Text = "Portable • настройки рядом с программой" };
    readonly CheckBox shortcut = new CheckBox { Text = "Создать ярлык в меню «Пуск»", Checked = true };
    readonly CheckBox reset = new CheckBox { Text = "Удалить профили, оформление и настройки уведомлений" };
    readonly Label status = new Label { ForeColor = Color.FromArgb(25, 74, 128) };
    readonly Button apply = new Button();
    bool busy;

    internal Wizard()
    {
        Text = "H1R0 Network • Мастер установки";
        Font = new Font("Segoe UI", 10);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(550, 455);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScroll = true;
        BackColor = Color.White;
        Label title = new Label { Text = "H1R0 Network", Font = new Font(Font.FontFamily, 20, FontStyle.Bold) };
        title.ForeColor = Color.FromArgb(21, 47, 86);
        Place(title, 24, 16, 500, 48);
        Place(new Label { Text = "Действие" }, 26, 78, 118, 26);
        action.AccessibleName = "Действие";
        action.Items.AddRange(new [] { "Установить или обновить", "Восстановить", "Удалить" });
        Place(action, 147, 74, 375, 30);
        Place(new Label { Text = "Диск и папка приложения" }, 26, 119, 460, 23);
        folder.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "H1R0.Network");
        Place(folder, 28, 145, 385, 29);
        var browse = new Button { Text = "Обзор…" };
        browse.Click += delegate {
            using (var picker = new FolderBrowserDialog())
            {
                picker.Description = "Укажите папку приложения. Для новой установки выберите пустую папку.";
                if (picker.ShowDialog(this) == DialogResult.OK)
                    folder.Text = picker.SelectedPath;
            }
        };
        Place(browse, 422, 142, 100, 32);
        Place(portable, 28, 186, 496, 28);
        Place(shortcut, 28, 216, 496, 28);
        Place(reset, 28, 186, 496, 32);
        Place(status, 28, 258, 495, 82);
        var runtime = new LinkLabel { Text = "Скачать .NET 8 Desktop Runtime x64 на сайте Microsoft" };
        runtime.LinkClicked += delegate {
            try { Process.Start("https://dotnet.microsoft.com/download/dotnet/8.0"); }
            catch { MessageBox.Show(this, "https://dotnet.microsoft.com/download/dotnet/8.0"); }
        };
        Place(runtime, 28, 342, 495, 30);
        apply.BackColor = Color.FromArgb(25, 82, 171);
        apply.ForeColor = Color.White;
        apply.FlatStyle = FlatStyle.Flat;
        Place(apply, 210, 390, 195, 40);
        var close = new Button { Text = "Закрыть", DialogResult = DialogResult.Cancel };
        Place(close, 415, 390, 107, 40);
        CancelButton = close;
        FormClosing += delegate(object sender, FormClosingEventArgs e) { e.Cancel = busy; };
        apply.Click += Submit;
        action.SelectedIndexChanged += delegate { reset.Checked = false; UpdateOptions(); };
        folder.TextChanged += delegate { reset.Checked = false; UpdateOptions(); };
        portable.CheckedChanged += delegate { shortcut.Visible = !portable.Checked && action.SelectedIndex != 2; };
        action.SelectedIndex = 0;
    }

    void Place(Control control, int x, int y, int width, int height)
    {
        control.SetBounds(x, y, width, height);
        Controls.Add(control);
    }

    void UpdateOptions()
    {
        bool remove = action.SelectedIndex == 2;
        bool existing = folder.Text.IndexOfAny(Path.GetInvalidPathChars()) < 0 &&
            File.Exists(Path.Combine(folder.Text, Package.Exe));
        portable.Visible = shortcut.Visible = !remove;
        portable.Enabled = !existing && action.SelectedIndex == 0;
        if (existing) portable.Checked = File.Exists(Path.Combine(folder.Text, "portable.flag"));
        shortcut.Visible = !remove && !portable.Checked;
        reset.Visible = remove;
        apply.Text = new [] { "Установить", "Восстановить", "Удалить" }[action.SelectedIndex];
        status.Text = remove
            ? "По умолчанию сохраняются все данные. Резервные копии, ключи и кэш останутся даже при удалении настроек."
            : "Закройте приложение. Выберите пустую папку или папку H1R0 Network. " +
                (Package.RuntimeAvailable() ? "Среда .NET 8 Desktop x64 найдена." : "Для запуска нужна среда .NET 8 Desktop x64.");
    }

    async void Submit(object sender, EventArgs e)
    {
        string path = folder.Text;
        var mode = (Package.Action)action.SelectedIndex;
        bool local = portable.Checked, link = shortcut.Checked, wipe = reset.Checked;
        try { path = Package.LocalFolder(path); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); return; }
        if (mode == Package.Action.Remove)
            local = File.Exists(Path.Combine(path, "portable.flag"));
        if (mode == Package.Action.Remove && MessageBox.Show(this,
            "Удалить H1R0 Network из папки\n" + path + "?\n\n" + (wipe ?
            "Профили и настройки будут удалены безвозвратно. Обычные установки используют общие настройки.\n" +
            Path.Combine(local ? path : Package.Profile, "Data") :
            "Все настройки сохранятся."), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        busy = true;
        Enabled = false;
        UseWaitCursor = true;
        status.Text = mode == Package.Action.Remove ? "Удаляем приложение…" : "Проверяем файлы и запуск программы…";
        try
        {
            await Task.Run(delegate { Package.Apply(mode, path, local, link, wipe); });
            UpdateOptions();
            status.Text = mode == Package.Action.Remove ? "Программа удалена." : "Готово. Запуск приложения проверен.";
            reset.Checked = false;
        }
        catch (Exception ex) { status.Text = "Операция не завершена."; MessageBox.Show(this, ex.Message, Text); }
        finally { Enabled = true; UseWaitCursor = false; busy = false; }
    }

    static void Smoke()
    {
        string dir = Path.Combine(Path.GetTempPath(), "H1R0 тест ' " + Guid.NewGuid());
        dir = Directory.CreateDirectory(dir).FullName;
        try
        {
            Package.Apply(Package.Action.Install, dir, true, false, false);
            if (!File.Exists(Path.Combine(dir, "portable.flag"))) throw new IOException("Missing portable flag");
            var file = Path.Combine(dir, "Data", "appearance.txt");
            var other = Path.Combine(dir, "Data", "other.txt");
            File.WriteAllText(file, "010");
            File.WriteAllText(other, "keep");
            File.Delete(Path.Combine(dir, "H1R0.Network.dll"));
            Package.Apply(Package.Action.Repair, dir, true, false, false);
            string pending = Directory.CreateDirectory(Path.Combine(dir, ".install-" + Guid.NewGuid())).FullName;
            File.WriteAllText(Path.Combine(pending, "checksums.json"), "{}");
            File.Move(Path.Combine(dir, Package.Exe), Path.Combine(pending, "previous.bin"));
            Package.Apply(Package.Action.Repair, dir, true, false, false);
            if (Directory.Exists(pending)) throw new IOException("Pending install not recovered");
            Package.Apply(Package.Action.Remove, dir, true, false, false);
            if (File.ReadAllText(file) != "010") throw new IOException("Profile not retained");
            Package.Apply(Package.Action.Install, dir, true, false, false);
            Package.Apply(Package.Action.Remove, dir, true, false, true);
            if (File.Exists(file) || File.ReadAllText(other) != "keep") throw new IOException("Reset failed");
        }
        finally { Directory.Delete(dir, true); }
    }

    [STAThread]
    static int Main(string[] args)
    {
        // Resolve cmdlets from the Windows installation, never a user-supplied module path.
        Environment.SetEnvironmentVariable("PSModulePath",
            Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules"));
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            using (var wizard = new Wizard())
            {
                if (args.Length == 1 && args[0] == "--smoke")
                {
                    wizard.Show();
                    wizard.Update();
                    using (var frame = new Bitmap(wizard.Width, wizard.Height))
                    {
                        wizard.DrawToBitmap(frame, new Rectangle(0,0,wizard.Width,wizard.Height));
                        using (var output = new FileStream("setup.png", FileMode.CreateNew, FileAccess.Write))
                            frame.Save(output, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    Task.Run((Action)Smoke).GetAwaiter().GetResult();
                }
                else Application.Run(wizard);
            }
            return 0;
        }
        catch (Exception ex)
        {
            if (args.Length == 0) MessageBox.Show(ex.Message, "H1R0 Network");
            else Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
