using System;
using System.Security.Cryptography;
using H1R0.Network;

if (args is ["--check-package", var filename, var digest])
{
    try
    {
        using var input = System.IO.File.OpenRead(filename);
        UpdatePackage.Check(input,digest,System.Threading.CancellationToken.None);
    }
    catch (System.IO.InvalidDataException) { Environment.ExitCode=3; }
    return;
}
FeedTests.Run().GetAwaiter().GetResult();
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
foreach (var (w,h) in new[] {(2560,1400),(1920,1040),(1024,728),(900,650),(1280,800)})
{
    double scale = ClientChecks.WindowScale(w/dpi, h/dpi);
    if (scale<=0 || scale>1.22 || 450*scale*dpi>w || 836*scale*dpi>h)
        throw new Exception("Invalid window size");
}
var journal = new SessionLog();
foreach (var code in Enum.GetValues<Activity>()) journal.Record(code);
if (journal.Lines().Length != Enum.GetValues<Activity>().Length) throw new Exception("Missing events");
try { journal.Record((Activity)999); throw new Exception("Unknown event logged"); }
catch (ArgumentOutOfRangeException) { }
for (int i=0; i<100; i++) journal.Record(Activity.Measuring);
journal.Record(Activity.Stopped);
var lines = journal.Lines();
if (lines.Length != 100 || !lines[0].EndsWith("отменено") || !lines[99].EndsWith("запущена"))
    throw new Exception("Bounded log order");
if (decoded.Length == 3)
{
    char[] phrase = Console.ReadLine()!.ToCharArray();
    var portable = VaultEnvelope.Seal(key, new byte[] {3,1,2}, "H1R0/desktop/preferences/v1"u8);
    Console.WriteLine(Convert.ToBase64String(portable));
    Console.WriteLine(Convert.ToBase64String(RecoveryKey.Wrap(phrase, key, portable)));
    var wrapped = RecoveryKey.Wrap(phrase, key, blob);
    if (!RecoveryKey.Unwrap(phrase, wrapped, blob).AsSpan().SequenceEqual(key))
        throw new Exception("Recovery key mismatch");
    void MustReject(char[] input, byte[] file, byte[] record)
    {
        try { RecoveryKey.Unwrap(input, file, record); throw new Exception("Invalid recovery accepted"); }
        catch (CryptographicException) { }
    }
    MustReject(phrase[..8], wrapped, blob);
    MustReject(phrase, wrapped[..^1], blob);
    MustReject(phrase, wrapped, VaultEnvelope.Seal(key, decoded, context));
    wrapped[^1] ^= 1;
    MustReject(phrase, wrapped, blob);
    wrapped[^1] ^= 1;
    phrase[0] = '!';
    MustReject(phrase, wrapped, blob);
    Array.Clear(phrase);
    Console.Error.WriteLine("PASS recovery envelope, wrong passphrase, substituted backup and file corruption");
}
if (decoded.Length == 0)
{
    var temp = System.IO.Directory.CreateTempSubdirectory("h1r0-profiles-");
    try
    {
        var store = new ProfileStore(temp.FullName);
        for (int i=0; i<=3; i++)
            store.Save(i,i,i%3,3-i);
        for (int i=0; i<=3; i++)
            if (store.Load(i) != (i,i%3,3-i)) throw new Exception("Profile mismatch");
        store.Alerts = true;
        store.Save(2, 1, 0, 3);
        if (!new ProfileStore(temp.FullName).Alerts || store.Load(2) != (1,0,3))
            throw new Exception("Preferences not persisted");
        store.Alerts = false;
        if (store.Alerts) throw new Exception("Notification opt out failed");
        try { store.Save(4,0,0,0); throw new Exception("Invalid slot accepted"); }
        catch (ArgumentOutOfRangeException) { }
        try { store.Save(1,1,3,1); throw new Exception("Invalid palette accepted"); }
        catch (ArgumentOutOfRangeException) { }
        System.IO.File.WriteAllText(System.IO.Path.Combine(temp.FullName,"profile-3.txt"), "0010");
        try { store.Load(3); throw new Exception("Invalid profile accepted"); }
        catch (System.IO.InvalidDataException) { }
        Console.Error.WriteLine("PASS profile isolation, overwrite, malformed values, notification persistence");
    }
    finally { temp.Delete(true); }
}
