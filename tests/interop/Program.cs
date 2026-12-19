using System;
using System.Security.Cryptography;
using H1R0.Network;

byte[] key = Convert.FromBase64String(Console.ReadLine()!);
byte[] blob = Convert.FromBase64String(Console.ReadLine()!);
var context = "synthetic/test"u8;
byte[] decoded = VaultEnvelope.Open(key, blob, context);
for (int i = 0; i < blob.Length; ++i)
{
    blob[i] ^= 1;
    try
    {
        VaultEnvelope.Open(key, blob, context);
        throw new Exception("Corruption accepted");
    }
    catch (CryptographicException) { }
    blob[i] ^= 1;
}
try
{
    VaultEnvelope.Open(key, blob, "other"u8);
    throw new Exception("Context mismatch accepted");
}
catch (CryptographicException) { }
Console.WriteLine(Convert.ToBase64String(VaultEnvelope.Seal(key, decoded, context)));
foreach (var value in new[] {"10.0.0.1", "172.16.0.1", "172.31.0.1", "192.168.1.1"})
    if (!ClientChecks.LanGateway(System.Net.IPAddress.Parse(value))) throw new Exception("LAN rejected");
foreach (var value in new[] {"::1", "172.15.0.1", "172.32.0.1", "192.0.2.1", "127.0.0.1", "169.254.0.1"})
    if (ClientChecks.LanGateway(System.Net.IPAddress.Parse(value))) throw new Exception("Invalid probe target");
if (ClientChecks.Median([1, 2, 5, 6]) != 3.5 || ClientChecks.Median([1, 2, 10]) != 2)
    throw new Exception("Incorrect median");
foreach (double dpi in new[] {1, 1.25, 1.5, 2})
foreach (var (w,h) in new[] {(2560,1400),(1920,1040),(1024,728)})
{
    double scale = ClientChecks.WindowScale(w/dpi, h/dpi);
    if (scale<=0 || scale>1 || 980*scale*dpi>w || 832*scale*dpi>h)
        throw new Exception("Invalid window size");
}
