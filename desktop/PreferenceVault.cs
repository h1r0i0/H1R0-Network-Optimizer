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

    static ReadOnlySpan<byte> TrackedKey => "H1R0/desktop/preferences/key/v2"u8;
    const int Limit = VaultEnvelope.Overhead + 3;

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

    byte[] KeyMaterial(byte[] blob, bool legacyOnly = false)
    {
        byte[] wrapped = ReadLimited(KeyFile(blob), 16384);
        if (!legacyOnly)
        {
            try { return ProtectedData.Unprotect(wrapped, TrackedKey.ToArray(), DataProtectionScope.CurrentUser); }
            catch (CryptographicException) { /* Pre-history v1 key, authenticated below. */ }
        }
        return ProtectedData.Unprotect(wrapped, Context.ToArray(), DataProtectionScope.CurrentUser);
    }

    byte[] LocalKey(byte[] blob, bool legacyOnly = false)
    {
        byte[] material = KeyMaterial(blob, legacyOnly);
        if (material.Length == 32) return material;
        try
        {
            if (material.Length != 64 || legacyOnly) throw new InvalidDataException();
            return material[..32];
        }
        finally { CryptographicOperations.ZeroMemory(material); }
    }

    byte[]? MovedHistory()
    {
        if (!File.Exists(current)) return null;
        byte[] material = KeyMaterial(ReadLimited(current, Limit));
        try { return material.Length == 64 ? material[32..] : null; }
        finally { CryptographicOperations.ZeroMemory(material); }
    }

    static byte[] Verify(byte[] key, byte[] blob)
    {
        byte[] data = VaultEnvelope.Open(key, blob, Context);
        if (data is not [<= 3, <= 2, <= 3]) throw new InvalidDataException();
        return data;
    }

    byte[] Decode(byte[] blob, bool legacyOnly = false)
    {
        byte[] key = LocalKey(blob, legacyOnly);
        try { return Verify(key, blob); }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    byte[] Digest(string path)
    {
        try { return SHA256.HashData(ReadLimited(path, Limit)); }
        catch (FileNotFoundException) { return VaultHistory.Empty; }
    }

    VaultHistory.State History(VaultHistory history)
    {
        var state = history.Load();
        if (state != null)
        {
            if (!state.Pending.AsSpan().SequenceEqual(VaultHistory.Empty))
            {
                var actual = Digest(current);
                // A stale clone in a new folder cannot cancel a pending rotation.
                if (history.NeedsBinding && !actual.AsSpan().SequenceEqual(state.Pending))
                    throw new InvalidDataException();
                state = history.Resolve(state, actual);
            }
            if (history.NeedsBinding)
            {
                Decode(CheckedBlob(state, false));
                history.Bind();
            }
            return state;
        }

        // Pin authenticated legacy files once. Never enrol a tracked file as legacy.
        byte[] Enrol(string path)
        {
            byte[] blob;
            try { blob = ReadLimited(path, Limit); }
            catch (FileNotFoundException) { return VaultHistory.Empty; }
            Decode(blob, true);
            return SHA256.HashData(blob);
        }
        var latest = Enrol(current);
        var previous = Enrol(current + ".previous");
        bool missing = latest.AsSpan().SequenceEqual(VaultHistory.Empty);
        if (missing && !previous.AsSpan().SequenceEqual(VaultHistory.Empty)) throw new InvalidDataException();
        state = new VaultHistory.State(missing ? 0 : 1, latest, previous, VaultHistory.Empty);
        if (!missing) history.Save(state);
        return state;
    }

    byte[] CheckedBlob(VaultHistory.State state, bool previous)
    {
        byte[] blob = ReadLimited(previous ? current + ".previous" : current, Limit);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(blob),
                previous ? state.Previous : state.Current)) throw new InvalidDataException();
        return blob;
    }

    internal void ExportKey(string destination, ReadOnlySpan<char> passphrase)
    {
        using var guard = new FileStream(current + ".lock", FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        var history = new VaultHistory(Keys, current, MovedHistory);
        using var lease = history.Lock();
        var blob = CheckedBlob(History(history), false);
        byte[] key = LocalKey(blob);
        try
        {
            var data = Verify(key, blob);
            var file = RecoveryKey.Wrap(passphrase, key, blob);
            WriteNew(destination, file);
            if (!CryptographicOperations.FixedTimeEquals(data, Recover(current, destination, passphrase)))
                throw new CryptographicException();
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    internal static byte[] Recover(string backup, string recovery, ReadOnlySpan<char> passphrase)
    {
        var blob = ReadLimited(backup, VaultEnvelope.Overhead + 3);
        var file = ReadLimited(recovery, RecoveryKey.Length);
        byte[] key = RecoveryKey.Unwrap(passphrase, file, blob);
        try { return Verify(key, blob); }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    internal byte[] Restore(bool previous)
    {
        using var guard = new FileStream(current + ".lock", FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        var history = new VaultHistory(Keys, current, MovedHistory);
        using var lease = history.Lock();
        return Decode(CheckedBlob(History(history), previous));
    }

    internal void Backup(byte[] preferences)
    {
        if (preferences is not [<= 3, <= 2, <= 3]) throw new InvalidDataException();
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(Keys);
        using var guard = new FileStream(current + ".lock", FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        var history = new VaultHistory(Keys, current, MovedHistory);
        using var lease = history.Lock();
        var state = History(history);
        bool exists = state.Generation != 0;
        if (exists) Decode(CheckedBlob(state, false));
        if (state.Generation == long.MaxValue) throw new InvalidDataException();
        string staged = current + "." + Guid.NewGuid().ToString("N");
        byte[] key = RandomNumberGenerator.GetBytes(32);
        try
        {
            var blob = VaultEnvelope.Seal(key, preferences, Context);
            byte[] material = [.. key, .. history.Id];
            byte[] wrapped;
            try { wrapped = ProtectedData.Protect(material, TrackedKey.ToArray(), DataProtectionScope.CurrentUser); }
            finally { CryptographicOperations.ZeroMemory(material); }
            WriteNew(KeyFile(blob), wrapped);
            WriteNew(staged, blob);
            if (!CryptographicOperations.FixedTimeEquals(Decode(ReadLimited(staged, Limit)), preferences))
                throw new CryptographicException();
            state = state with { Pending = SHA256.HashData(blob) };
            history.Save(state);
            if (exists) File.Replace(staged, current, current + ".previous");
            else File.Move(staged, current);
            var actual = Digest(current);
            if (!actual.AsSpan().SequenceEqual(state.Pending)) throw new InvalidDataException();
            history.Resolve(state, actual);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            File.Delete(staged);
        }
    }
}
