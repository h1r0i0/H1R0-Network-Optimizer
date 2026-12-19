using System;
using System.Security.Cryptography;

namespace H1R0.Network;

// Binary format shared with src/vault.py. Only the caller supplies the trusted context.
internal static class VaultEnvelope
{
    internal const int Header = 49, Overhead = Header + 16, Limit = 16 * 1024 * 1024;
    static ReadOnlySpan<byte> Magic => "H1R0\u0001"u8;

    static byte[] Authenticate(ReadOnlySpan<byte> header, ReadOnlySpan<byte> context)
    {
        if (context.Length is < 1 or > 256 || !header.StartsWith(Magic))
            throw new CryptographicException();
        byte[] aad = new byte[Header + context.Length];
        header.CopyTo(aad);
        context.CopyTo(aad.AsSpan(Header));
        return aad;
    }

    static AesGcm Cipher(ReadOnlySpan<byte> key, ReadOnlySpan<byte> header)
    {
        if (key.Length != 32) throw new CryptographicException();
        Span<byte> derived = stackalloc byte[32];
        try
        {
            HKDF.DeriveKey(HashAlgorithmName.SHA256, key, derived, header.Slice(5, 32), Magic);
            return new AesGcm(derived, 16);
        }
        finally { CryptographicOperations.ZeroMemory(derived); }
    }

    internal static byte[] Seal(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data, ReadOnlySpan<byte> context)
    {
        if (data.Length > Limit) throw new CryptographicException();
        byte[] blob = new byte[Overhead + data.Length];
        var header = blob.AsSpan(0, Header);
        Magic.CopyTo(header);
        RandomNumberGenerator.Fill(header[5..]);
        using var cipher = Cipher(key, header);
        cipher.Encrypt(header[^12..], data, blob.AsSpan(Header, data.Length), blob.AsSpan(blob.Length - 16),
            Authenticate(header, context));
        return blob;
    }

    internal static byte[] Open(ReadOnlySpan<byte> key, ReadOnlySpan<byte> blob, ReadOnlySpan<byte> context)
    {
        if (blob.Length is < Overhead or > Overhead + Limit) throw new CryptographicException();
        var header = blob[..Header];
        var aad = Authenticate(header, context);
        using var cipher = Cipher(key, header);
        byte[] clear = new byte[blob.Length - Overhead];
        cipher.Decrypt(header[^12..], blob.Slice(Header, clear.Length), blob[^16..], clear, aad);
        return clear;
    }
}
