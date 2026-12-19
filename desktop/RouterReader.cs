using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace H1R0.Network;

internal sealed record Neighbour(string? name, string ip, string mac);
internal sealed record RouterSnapshot(double Cpu, double Ram, Neighbour[] Devices,
    bool? Wifi, ulong? Received, ulong? Sent, DateTimeOffset Captured);

internal static class RouterReader
{
    internal static Uri Endpoint(string input)
    {
        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.Port < 1 ||
            uri.HostNameType != UriHostNameType.IPv4 || uri.UserInfo.Length != 0 ||
            (input != uri.GetLeftPart(UriPartial.Authority) && input != uri.AbsoluteUri) ||
            uri.PathAndQuery != "/" || uri.Fragment.Length != 0 ||
            !IPAddress.TryParse(uri.Host, out var ip) ||
            !(ClientChecks.LanGateway(ip) || ip.Equals(IPAddress.Loopback)))
            throw new ArgumentException("Expected private IPv4 HTTPS origin");
        return uri;
    }

    static async Task<JsonDocument?> Read(HttpClient client, string path, bool optional, CancellationToken token)
    {
        using var response = await client.GetAsync(path, token);
        if (optional && response.StatusCode == HttpStatusCode.ServiceUnavailable) return null;
        if (response.StatusCode != HttpStatusCode.OK ||
            response.Content.Headers.ContentType?.MediaType != "application/json" ||
            response.Headers.CacheControl?.NoStore != true)
            throw new InvalidDataException();
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token),
            new JsonDocumentOptions { MaxDepth = 5 });
    }

    static double Percent(JsonElement health, string name)
    {
        double value = health.GetProperty(name).GetDouble();
        return double.IsFinite(value) && value >= 0 && value <= 100 ? value : throw new InvalidDataException();
    }

    static Neighbour Validate(Neighbour device)
    {
        if (device is null || device.name?.Length > 80 || device.mac is not {Length:17} ||
            !PhysicalAddress.TryParse(device.mac, out var address) || address.GetAddressBytes().Length != 6 ||
            !IPAddress.TryParse(device.ip, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork ||
            ip.ToString() != device.ip)
            throw new InvalidDataException();
        return device;
    }

    internal static async Task<RouterSnapshot> Capture(string endpoint, NetworkCredential identity, CancellationToken token)
    {
        var origin = Endpoint(endpoint);
        var credentials = new CredentialCache();
        credentials.Add(origin, "Basic", identity);
        using var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false,
            Credentials = credentials, PreAuthenticate = true
        };
        using var client = new HttpClient(handler) {
            BaseAddress = origin, MaxResponseContentBufferSize = 65536
        };
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        client.DefaultRequestHeaders.Referrer = origin;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        token = deadline.Token;
        using var health = await Read(client, "/api/read_health", false, token);
        double cpu = Percent(health!.RootElement, "cpu"), ram = Percent(health.RootElement, "ram");
        if (cpu >= 85 || ram >= 90) throw new RouterBusyException();
        using var list = await Read(client, "/api/read_devices", false, token);
        if (list!.RootElement.GetArrayLength() > 256) throw new InvalidDataException();
        var devices = list.RootElement.Deserialize<Neighbour[]>() ?? throw new InvalidDataException();
        foreach (var device in devices) Validate(device);
        using var wifi = await Read(client, "/api/read_wifi", true, token);
        using var status = await Read(client, "/api/read_status", true, token);
        if (status != null && status.RootElement.GetProperty("scope").GetString() != "lan")
            throw new InvalidDataException();
        return new RouterSnapshot(cpu, ram, devices, wifi?.RootElement.GetProperty("enabled").GetBoolean(),
            status?.RootElement.GetProperty("rx_bytes").GetUInt64(),
            status?.RootElement.GetProperty("tx_bytes").GetUInt64(), DateTimeOffset.Now);
    }
}

internal sealed class RouterBusyException : Exception { }
