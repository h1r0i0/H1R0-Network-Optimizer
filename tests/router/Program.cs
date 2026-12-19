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
var uri = RouterReader.Endpoint(args[0]);
if (uri.Host != "127.0.0.1") throw new Exception("Loopback test only");
var identity = new NetworkCredential("h1r0-reader", Console.ReadLine());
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
