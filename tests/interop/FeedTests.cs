using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using H1R0.Network;

internal sealed class FeedTests : HttpMessageHandler
{
    byte[] signed=[];
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
            Content=new ByteArrayContent(request.RequestUri!.AbsolutePath=="/stable.signed"?signed:new byte[8]) });
    }

    internal static async Task Run()
    {
        using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var transport=new FeedTests();
        var now=DateTimeOffset.UtcNow;
        byte[] Sign(string version="1.0.0.2",int days=1,string product="H1R0.Network/win-x64/net8/v1")
        {
            byte[] data=JsonSerializer.SerializeToUtf8Bytes(new {product,version,bytes=8,
                notes="Fixes",sha256=new string('a',64),expires=now.UtcDateTime.AddDays(days)});
            return [..key.SignData(data,HashAlgorithmName.SHA256),..data];
        }
        var feed=new PublisherFeed("https://updates.invalid/",Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()),
            new Version(1,0,0,1),transport);
        transport.signed=Sign();
        var offer=await feed.Check(default);
        foreach (var bad in new[]{Sign("1.0.0.1"),Sign("0.9.9.9"),Sign(days:-1),Sign(product:"other"),Sign()})
        {
            if (bad.AsSpan(64).SequenceEqual(transport.signed.AsSpan(64))) bad[^1]^=1;
            try { feed.Verify(bad,now); throw new Exception("Invalid update accepted"); }
            catch(Exception e) when (e is InvalidDataException or CryptographicException) {}
        }
        string dir=Directory.CreateTempSubdirectory().FullName;
        try
        {
            try { await feed.Download(offer,dir,default); throw new Exception("Bad download accepted"); }
            catch(InvalidDataException){}
            try { await feed.Download(offer,dir,new CancellationToken(true)); throw new Exception("Cancellation ignored"); }
            catch(OperationCanceledException){}
            if (Directory.GetFiles(dir).Length!=0) throw new Exception("Partial update retained");
        }
        finally { Directory.Delete(dir); }
    }
}
