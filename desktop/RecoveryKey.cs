using System;
using System.Security.Cryptography;

namespace H1R0.Network;

// Version 1 wraps a single backup key. The backup digest is authenticated, not a filename.
internal static class RecoveryKey
{
    static ReadOnlySpan<byte> Magic => "H1R0K\u0001"u8;
    const int Prefix = 22;
    internal const int Length = Prefix + VaultEnvelope.Overhead + 32;

    static byte[] Binding(ReadOnlySpan<byte> header, ReadOnlySpan<byte> blob)
    {
        if (blob.Length != VaultEnvelope.Overhead + 3) throw new CryptographicException();
        byte[] aad = new byte[Prefix + 32];
        header.CopyTo(aad);
        SHA256.HashData(blob, aad.AsSpan(Prefix));
        return aad;
    }

    static void Derive(ReadOnlySpan<char> password, ReadOnlySpan<byte> prefix, Span<byte> output)
    {
        if (password.Length is < 16 or > 256 || password.Trim().Length < 16 ||
            !prefix.StartsWith(Magic)) throw new CryptographicException();
        Rfc2898DeriveBytes.Pbkdf2(password, prefix[Magic.Length..], output, 600_000, HashAlgorithmName.SHA256);
    }

    internal static byte[] Wrap(ReadOnlySpan<char> password, ReadOnlySpan<byte> key, ReadOnlySpan<byte> blob)
    {
        if (key.Length != 32) throw new CryptographicException();
        byte[] file = new byte[Length];
        Magic.CopyTo(file);
        RandomNumberGenerator.Fill(file.AsSpan(Magic.Length, 16));
        var prefix = file.AsSpan(0, Prefix);
        Span<byte> derived = stackalloc byte[32];
        try
        {
            Derive(password, prefix, derived);
            VaultEnvelope.Seal(derived, key, Binding(prefix, blob)).CopyTo(file, Prefix);
            return file;
        }
        finally { CryptographicOperations.ZeroMemory(derived); }
    }

    internal static byte[] Unwrap(ReadOnlySpan<char> password, ReadOnlySpan<byte> file, ReadOnlySpan<byte> blob)
    {
        if (file.Length != Length) throw new CryptographicException();
        var prefix = file[..Prefix];
        Span<byte> derived = stackalloc byte[32];
        try
        {
            Derive(password, prefix, derived);
            return VaultEnvelope.Open(derived, file[Prefix..], Binding(prefix, blob));
        }
        finally { CryptographicOperations.ZeroMemory(derived); }
    }
}
