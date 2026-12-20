using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;

namespace H1R0.Network;

internal static class UpdatePackage
{
    const int MaxZip = 64 * 1024 * 1024;
    const int MaxFile = 16 * 1024 * 1024;
    internal static bool ValidDigest(string digest) => digest.Length == 64 && digest.All(char.IsAsciiHexDigit);

    internal static void Check(Stream input, string digest, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!ValidDigest(digest) || input.Length is < 1 or > MaxZip) throw new InvalidDataException();
        input.Position = 0;
        if (!SHA256.HashData(input).AsSpan().SequenceEqual(Convert.FromHexString(digest)))
            throw new InvalidDataException();
        input.Position = 0;
        using var archive = new ZipArchive(input,ZipArchiveMode.Read,true);
        if (archive.Entries.Count > 64) throw new InvalidDataException();
        ZipArchiveEntry Entry(string name,int max)
        {
            string path = "installer/publish/"+name;
            var entries = archive.Entries.Where(e=>e.FullName.Equals(path,StringComparison.OrdinalIgnoreCase)).ToArray();
            if (entries.Length!=1 || entries[0].FullName!=path || entries[0].Length<1 || entries[0].Length>max)
                throw new InvalidDataException();
            return entries[0];
        }

        var manifest = Entry("checksums.json",16384);
        using var file = manifest.Open();
        byte[] data = new byte[(int)manifest.Length];
        file.ReadExactly(data);
        if (file.ReadByte()!=-1) throw new InvalidDataException();
        using var document = JsonDocument.Parse(data,new JsonDocumentOptions {MaxDepth=2});
        var hashes = document.RootElement;
        if (hashes.ValueKind!=JsonValueKind.Object) throw new InvalidDataException();
        byte[] buffer = new byte[65536];
        foreach(string suffix in new[]{"exe","dll","runtimeconfig.json","deps.json"})
        {
            string name = "H1R0.Network."+suffix;
            if (hashes.EnumerateObject().Count(p=>p.Name.Equals(name,StringComparison.OrdinalIgnoreCase))!=1 ||
                !hashes.TryGetProperty(name,out var value) || value.ValueKind!=JsonValueKind.String ||
                value.GetString() is not string expected || !ValidDigest(expected)) throw new InvalidDataException();
            var entry = Entry(name,MaxFile);
            using var stream = entry.Open();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long size = 0;
            int read;
            while ((read=stream.Read(buffer))>0)
            {
                token.ThrowIfCancellationRequested();
                size+=read;
                if (size>entry.Length) throw new InvalidDataException();
                hash.AppendData(buffer,0,read);
            }
            if (size!=entry.Length || !hash.GetHashAndReset().AsSpan().SequenceEqual(Convert.FromHexString(expected)))
                throw new InvalidDataException();
        }
    }
}
