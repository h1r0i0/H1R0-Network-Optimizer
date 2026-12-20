using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace H1R0.Network;

// Trusted state lives with the user's DPAPI keys, outside portable Data.
// A pending digest permits recovery on either side of the atomic file replacement.
internal sealed class VaultHistory
{
    internal sealed record State(long Generation, byte[] Current, byte[] Previous, byte[] Pending);
    internal static byte[] Empty => new byte[32];
    readonly byte[] purpose;
    internal ReadOnlySpan<byte> Id => purpose;
    readonly string binding;
    readonly byte[] location;
    readonly string path;

    internal VaultHistory(string keys, string file, Func<byte[]?>? movedId = null)
    {
        location = SHA256.HashData(Encoding.UTF8.GetBytes(
            "H1R0/desktop/history/v1/" + Path.GetFullPath(file).ToUpperInvariant()));
        binding = Path.Combine(keys, Convert.ToHexString(location) + ".binding.dpapi");
        purpose = location;
        if (!File.Exists(Path.Combine(keys, Convert.ToHexString(location) + ".history.dpapi")))
        {
            if (File.Exists(binding))
            {
                var bytes = ReadProtected(binding, location);
                if (bytes.Length != 32) throw new InvalidDataException();
                purpose = bytes;
            }
            else if (movedId?.Invoke() is byte[] id) purpose = id;
        }
        path = Path.Combine(keys, Convert.ToHexString(purpose) + ".history.dpapi");
    }

    internal bool NeedsBinding => !location.AsSpan().SequenceEqual(purpose) && !File.Exists(binding);

    internal void Bind()
    {
        if (location.AsSpan().SequenceEqual(purpose) || File.Exists(binding)) return;
        // Only after verifying the latest digest under the original lineage lock.
        WriteProtected(binding, location, purpose, false);
    }

    internal FileStream Lock() => new(path + ".lock", FileMode.OpenOrCreate,
        FileAccess.ReadWrite, FileShare.None);

    static byte[] ReadProtected(string source, byte[] entropy)
    {
        using var stream = File.OpenRead(source);
        if (stream.Length is < 1 or > 16384) throw new InvalidDataException();
        var input = new byte[(int)stream.Length];
        stream.ReadExactly(input);
        return ProtectedData.Unprotect(input, entropy, DataProtectionScope.CurrentUser);
    }

    internal State? Load()
    {
        byte[] bytes;
        try { bytes = ReadProtected(path, purpose); }
        catch (FileNotFoundException) when (location.AsSpan().SequenceEqual(purpose)) { return null; }
        if (bytes.Length != 104 || BitConverter.ToInt64(bytes) < 0) throw new InvalidDataException();
        return new State(BitConverter.ToInt64(bytes), bytes[8..40], bytes[40..72], bytes[72..]);
    }

    internal void Save(State state)
    {
        byte[] data = [.. BitConverter.GetBytes(state.Generation), .. state.Current,
            .. state.Previous, .. state.Pending];
        WriteProtected(path, purpose, data, true);
    }

    static void WriteProtected(string path, byte[] entropy, byte[] data, bool replace)
    {
        var wrapped = ProtectedData.Protect(data, entropy, DataProtectionScope.CurrentUser);
        string staged = path + "." + Guid.NewGuid().ToString("N") + ".dpapi";
        try
        {
            using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(wrapped);
                output.Flush(true);
            }
            File.Move(staged, path, replace);
        }
        finally { File.Delete(staged); }
    }

    internal State Resolve(State state, byte[] actual)
    {
        if (state.Pending.AsSpan().SequenceEqual(Empty)) return state;
        if (state.Pending.AsSpan().SequenceEqual(actual))
        {
            if (state.Generation == long.MaxValue) throw new InvalidDataException();
            state = new State(state.Generation + 1, actual, state.Current, Empty);
        }
        else if (state.Current.AsSpan().SequenceEqual(actual)) state = state with { Pending = Empty };
        else throw new InvalidDataException();
        Save(state);
        return state;
    }
}
