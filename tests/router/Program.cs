using H1R0.Network;
using System;
using System.Net;
using System.Threading;

foreach (string invalid in new[] {
    "http://192.168.0.1", "https://test.invalid", "https://192.0.2.1",
    "https://192.168.0.1/api/", "https://user@192.168.1.1", "https://192.168.0.1/?a=1",
    "https://192.168.1.1/#data", "https://[::1]", "https://127.1", "https://127.0.0.1:0",
    "https://192.168.1.1/api/.."
})
{
    try { RouterReader.Endpoint(invalid); throw new Exception("Invalid endpoint accepted"); }
    catch (ArgumentException) { }
}
foreach (string valid in new[] {"https://10.0.0.1", "https://172.31.0.1:8443/", "https://192.168.0.1/"})
    RouterReader.Endpoint(valid);
using (var validInfo = System.Text.Json.JsonDocument.Parse("""{"model":"Test (R4A)","build":"r12-abc","uptime_s":90,"available_kib":512}"""))
    if (RouterInfo.Parse(validInfo.RootElement)!=new RouterInfo("Test (R4A)","r12-abc",90,512))
        throw new Exception("System information mismatch");
using (var badInfo = System.Text.Json.JsonDocument.Parse("""{"model":"<bad>","build":"1/x","uptime_s":-1,"available_kib":false}"""))
    if (RouterInfo.Parse(badInfo.RootElement)!=new RouterInfo(null,null,null,null))
        throw new Exception("Invalid optional data accepted");
var origin = RouterReader.Endpoint("https://127.0.0.1:8443");
foreach (string op in new[] {"health","devices","status","wifi"})
{
    using var read = RouterReader.ShieldedRead(origin, "/api/read_" + op);
    if (read.Method != System.Net.Http.HttpMethod.Get || read.Content != null ||
        read.RequestUri?.AbsoluteUri != origin.AbsoluteUri + "api/read_" + op)
        throw new Exception("Unexpected read");
}
foreach (string path in new[] {"", "/api/write", "/api/read_wifi?set=1", "/api/read_health#",
    "/api/read_status/", "/api/read_devices\n", "/api/read_Health", "//example.invalid/api/read_status",
    "/api/read_wifi/../read_status", "/api/read_%77ifi"})
{
    try { RouterReader.ShieldedRead(origin, path); throw new Exception("Unexpected route"); }
    catch (System.IO.InvalidDataException) { }
}
if (args is ["--offline"])
{
    Console.WriteLine("PASS endpoint, metadata and Provider Shield offline");
    return;
}
var uri = RouterReader.Endpoint(args[0]);
if (uri.Host != "127.0.0.1") throw new Exception("Loopback test only");
var identity = new NetworkCredential("h1r0-reader", Console.ReadLine());
if (args is [_, "401" or "403"])
{
    try
    {
        await RouterReader.Capture(args[0], identity, CancellationToken.None);
        throw new Exception("Access rejection ignored");
    }
    catch (RouterAccessException error) when ((int)error.Status == int.Parse(args[1]))
    {
        Console.WriteLine($"PASS .NET HTTP {args[1]} distinguished without further reads");
    }
    return;
}
if (args is [_, "cancel" or "timeout"])
{
    using var pending = new CancellationTokenSource();
    var watch = System.Diagnostics.Stopwatch.StartNew();
    var operation = RouterReader.Capture(args[0], identity, pending.Token,
        _ => throw new Exception("Unexpected report after cancellation"));
    if (args[1]=="cancel")
    {
        if (Console.ReadLine()!="cancel") throw new Exception("Missing server barrier");
        pending.Cancel();
    }
    try
    {
        await operation;
        throw new Exception("Reader ignored cancellation");
    }
    catch (OperationCanceledException)
    {
        if (args[1]=="timeout" && (pending.IsCancellationRequested || watch.Elapsed.TotalSeconds < 7.9))
            throw new Exception("Unexpected timeout origin");
        Console.WriteLine($"PASS .NET {args[1]} while awaiting HTTPS, {watch.Elapsed.TotalSeconds:F2} s");
    }
    return;
}
using var cancelled = new CancellationTokenSource();
cancelled.Cancel();
try
{
    await RouterReader.Capture(args[0], identity, cancelled.Token);
    throw new Exception("Cancellation failed");
}
catch (OperationCanceledException) { }
var snapshot = await RouterReader.Capture(args[0], identity, CancellationToken.None);
if (snapshot.Ram is <0 or >100 || snapshot.Cpu is <0 or >100)
    throw new Exception("Invalid telemetry");
Console.WriteLine("PASS .NET reader TLS, origin validation, cancellation and authenticated snapshot");
var policy = new PollPolicy();
foreach (var (cpu,ram,min,fast,slow) in new[] {
    (20,30,0,1,10), (40,20,0,3,20), (37,20,0,3,20), (34,20,0,1,10),
    (65,20,0,10,60), (60,20,0,10,60), (59,20,0,3,20), (0,80,0,10,60),
    (0,75,0,10,60), (0,74,0,1,10), (0,10,1,3,20), (0,10,2,10,60)
})
    if (policy.Choose(cpu,ram,min) != (fast,slow)) throw new Exception("Polling policy failed");
try { policy.Choose(1,90,0); throw new Exception("Overload accepted"); }
catch (RouterBusyException) { }
try { policy.Choose(double.NaN,20,0); throw new Exception("Invalid load accepted"); }
catch (System.IO.InvalidDataException) { }
if (PollPolicy.Rate(5,125005,1) != 1 || PollPolicy.Rate(5,4,1) != null ||
    PollPolicy.Rate(null,100,1) != null || PollPolicy.Rate(0,100,0) != null)
    throw new Exception("Invalid LAN rates");
using var active = new CancellationTokenSource();
int samples = 0;
try
{
    await RouterReader.Capture(args[0], identity, active.Token, update => {
        if (update.Download != null || update.Upload != null) throw new Exception("Invalid initial rate");
        samples++;
        active.Cancel();
    });
    throw new Exception("Monitor ignored cancellation");
}
catch (OperationCanceledException) when (active.IsCancellationRequested && samples == 1) { }
Console.WriteLine("PASS adaptive monitor hysteresis, overload, rate validation, stop during delay");
