using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace H1R0.Network;

// Pins and directory come exclusively from the trusted application build.
// Wire format: P-256 P1363 signature (64 bytes) followed by the exact UTF-8 manifest.
internal sealed class PublisherFeed
{
    internal sealed record Offer(Version Version,int Bytes,string Digest,string Notes,DateTimeOffset Until);
    readonly Uri directory;
    readonly byte[] pin;
    readonly Version installed;
    readonly HttpMessageHandler? testTransport;

    internal PublisherFeed(string root,string spki,Version current,HttpMessageHandler? test=null)
    {
        directory=new Uri(root,UriKind.Absolute);
        if (directory.Scheme!="https" || !directory.IsDefaultPort || directory.UserInfo!="" ||
            directory.HostNameType!=UriHostNameType.Dns || directory.Query!="" || directory.Fragment!="" ||
            !root.EndsWith('/') || directory.AbsoluteUri!=root) throw new InvalidDataException();
        pin=Convert.FromBase64String(spki);
        installed=current;
        testTransport=test;
    }

    internal static bool ExpectedFailure(Exception e) => e is IOException or InvalidDataException or
        UnauthorizedAccessException or HttpRequestException or OperationCanceledException or
        CryptographicException or JsonException or FormatException or InvalidOperationException or
        ArgumentException or System.Collections.Generic.KeyNotFoundException or OverflowException;

    internal Offer Verify(byte[] signed,DateTimeOffset now)
    {
        if (signed.Length is <=64 or >16384) throw new InvalidDataException();
        using var verifier=ECDsa.Create();
        verifier.ImportSubjectPublicKeyInfo(pin,out int used);
        if (used!=pin.Length || verifier.ExportParameters(false).Curve.Oid.Value!="1.2.840.10045.3.1.7" ||
            !verifier.VerifyData(signed.AsSpan(64),signed.AsSpan(0,64),HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) throw new CryptographicException();
        using var json=JsonDocument.Parse(signed.AsMemory(64),new JsonDocumentOptions{MaxDepth=2});
        var doc=json.RootElement;
        string Read(string key)=>doc.GetProperty(key).GetString() ?? throw new InvalidDataException();
        if (doc.EnumerateObject().Count()!=6 || Read("product")!="H1R0.Network/win-x64/net8/v1")
            throw new InvalidDataException();
        string version=Read("version"), digest=Read("sha256"), notes=Read("notes");
        int bytes=doc.GetProperty("bytes").GetInt32();
        var until=doc.GetProperty("expires").GetDateTimeOffset();
        if (!Version.TryParse(version,out var next) || next.Revision<0 || next.ToString()!=version ||
            next<=installed || !UpdatePackage.ValidDigest(digest) || bytes is <1 or >67108864 ||
            notes.Length is <1 or >1024 || notes.Any(c=>char.IsControl(c) ||
                char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format) ||
            !Read("expires").EndsWith('Z') || until<=now || until>now.AddDays(31))
            throw new InvalidDataException();
        return new(next,bytes,digest,notes,until);
    }

    HttpClient Client() => new(testTransport ?? new HttpClientHandler {
        AllowAutoRedirect=false,UseProxy=false,UseCookies=false },testTransport==null) {
        BaseAddress=directory,MaxResponseContentBufferSize=16384
    };

    internal async Task<Offer> Check(CancellationToken token)
    {
        using var client=Client();
        client.Timeout=TimeSpan.FromSeconds(10);
        using var response=await client.GetAsync("stable.signed",token);
        if (response.StatusCode!=HttpStatusCode.OK) throw new InvalidDataException();
        return Verify(await response.Content.ReadAsByteArrayAsync(token),DateTimeOffset.UtcNow);
    }

    internal async Task<string> Download(Offer offer,string folder,CancellationToken cancel)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(TimeSpan.FromMinutes(3));
        var token=deadline.Token;
        if (offer.Until<=DateTimeOffset.UtcNow) throw new InvalidDataException();
        using var client=Client();
        string name=$"H1R0-{offer.Version}.zip";
        using var response=await client.GetAsync(name,HttpCompletionOption.ResponseHeadersRead,token);
        if (response.StatusCode!=HttpStatusCode.OK || response.Content.Headers.ContentLength!=offer.Bytes)
            throw new InvalidDataException();
        Directory.CreateDirectory(folder);
        string temporary=Path.Combine(folder,Guid.NewGuid().ToString("N")+".part");
        string target=Path.Combine(folder,name);
        await using var source=await response.Content.ReadAsStreamAsync(token);
        var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,true);
        try
        {
            await using (file)
            {
                byte[] buffer=new byte[65536];
                int size=0,count;
                while ((count=await source.ReadAsync(buffer,token))!=0)
                {
                    if ((size+=count)>offer.Bytes) throw new InvalidDataException();
                    await file.WriteAsync(buffer.AsMemory(0,count),token);
                }
                if (size!=offer.Bytes) throw new InvalidDataException();
                await Task.Run(()=>UpdatePackage.Check(file,offer.Digest,token),token);
            }
            token.ThrowIfCancellationRequested();
            if (offer.Until<=DateTimeOffset.UtcNow) throw new InvalidDataException();
            File.Move(temporary,target,true);
            return target;
        }
        finally { File.Delete(temporary); }
    }
}
