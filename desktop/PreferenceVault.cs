using System;
using System.IO;
using System.Security.Cryptography;

namespace H1R0.Network;

// Each backup has a fresh key bound to the current Windows user, even in portable mode.
internal sealed class PreferenceVault(string folder, string? keyDirectory = null)
{
    static ReadOnlySpan<byte> Context => "H1R0/desktop/preferences/v1"u8;
    readonly string Keys = keyDirectory ?? Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "H1R0.Network", "Keys");
    readonly string current = Path.Combine(folder, "appearance.h1vault");

    string KeyFile(byte[] blob) =>
        Path.Combine(Keys, Convert.ToHexString(SHA256.HashData(blob)) + ".dpapi");

    static byte[] ReadLimited(string path, int max)
    {
        using var input = File.OpenRead(path);
        if (input.Length < 1 || input.Length > max) throw new InvalidDataException();
        byte[] bytes = new byte[(int)input.Length];
        input.ReadExactly(bytes);
        return bytes;
    }

    static void WriteNew(string path, byte[] bytes)
    {
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        output.Write(bytes);
        output.Flush(true);
    }

    byte[] Decode(string path)
    {
        var blob = ReadLimited(path, VaultEnvelope.Overhead + 3);
        byte[] wrapped = ReadLimited(KeyFile(blob), 16384);
        byte[] key = ProtectedData.Unprotect(wrapped, Context.ToArray(), DataProtectionScope.CurrentUser);
        try
        {
            byte[] data = VaultEnvelope.Open(key, blob, Context);
            if (data is not [<= 3, <= 2, <= 3]) throw new InvalidDataException();
            return data;
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    internal byte[] Restore(bool previous) => Decode(previous ? current + ".previous" : current);

    internal void Backup(byte[] preferences)
    {
        if (preferences is not [<= 3, <= 2, <= 3]) throw new InvalidDataException();
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(Keys);
        using var guard = new FileStream(current + ".lock", FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        bool exists = File.Exists(current);
        if (exists) Decode(current); // Never replace a damaged copy or its fallback.
        string staged = current + "." + Guid.NewGuid().ToString("N");
        byte[] key = RandomNumberGenerator.GetBytes(32);
        try
        {
            var blob = VaultEnvelope.Seal(key, preferences, Context);
            var wrapped = ProtectedData.Protect(key, Context.ToArray(), DataProtectionScope.CurrentUser);
            WriteNew(KeyFile(blob), wrapped);
            WriteNew(staged, blob);
            if (!CryptographicOperations.FixedTimeEquals(Decode(staged), preferences))
                throw new CryptographicException();
            if (exists) File.Replace(staged, current, current + ".previous");
            else File.Move(staged, current);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            File.Delete(staged);
        }
    }
}
