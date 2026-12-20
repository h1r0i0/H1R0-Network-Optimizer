using System;
using System.IO;
using System.Text;

namespace H1R0.Network;

// Only non-secret display choices are allowed here. Preserve the existing three-byte format.
internal sealed class ProfileStore(string root)
{
    string Slot(int index) => Path.Combine(root, index switch {
        0 => "appearance.txt", 1 => "profile-1.txt", 2 => "profile-2.txt",
        3 => "profile-3.txt", _ => throw new ArgumentOutOfRangeException(nameof(index))
    });

    static string Read(string path, int length)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length != length) throw new InvalidDataException();
        byte[] bytes = new byte[length];
        stream.ReadExactly(bytes);
        return Encoding.ASCII.GetString(bytes);
    }

    void Write(string path, string value)
    {
        Directory.CreateDirectory(root);
        string temporary = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(Encoding.ASCII.GetBytes(value));
                stream.Flush(true);
            }
            File.Move(temporary, path, true);
        }
        finally { File.Delete(temporary); }
    }

    internal (int Mode, int Palette, int Interval) Load(int index)
    {
        var pref = Read(Slot(index), 3);
        if (pref is not [>= '0' and <= '3', >= '0' and <= '2', >= '0' and <= '3'])
            throw new InvalidDataException();
        return (pref[0]-'0', pref[1]-'0', pref[2]-'0');
    }

    internal void Save(int index, int mode, int palette, int interval)
    {
        if (mode is <0 or >3 || palette is <0 or >2 || interval is <0 or >3)
            throw new ArgumentOutOfRangeException();
        Write(Slot(index), $"{mode}{palette}{interval}");
    }

    internal bool CheckUpdates
    {
        get
        {
            try { return Read(Path.Combine(root,"check-updates.txt"),1)=="1"; }
            catch(Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            { return false; }
        }
        set=>Write(Path.Combine(root,"check-updates.txt"),value?"1":"0");
    }

    string NotificationFile => Path.Combine(root, "network-alerts.txt");
    internal bool Alerts
    {
        get => Read(NotificationFile, 1) switch { "1" => true, "0" => false, _ => throw new InvalidDataException() };
        set => Write(NotificationFile, value ? "1" : "0");
    }
}
