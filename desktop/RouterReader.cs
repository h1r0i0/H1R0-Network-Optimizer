using System;
using System.IO;
using System.Diagnostics;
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
    bool? Wifi, ulong? Received, ulong? Sent, DateTimeOffset Captured, RouterInfo? SystemInfo = null);

internal sealed record RouterInfo(string? Model,string? Build,int? Uptime,int? AvailableKiB)
{
    internal static RouterInfo Parse(JsonElement health)
    {
        string? Text(string field, int limit, string allowed)
        {
            if (!health.TryGetProperty(field,out var prop) || prop.ValueKind!=JsonValueKind.String ||
                prop.GetString() is not {Length:>0} value || value.Length>limit ||
                !char.IsAsciiLetterOrDigit(value[0])) return null;
            foreach (char c in value)
                if (!char.IsAsciiLetterOrDigit(c) && !allowed.Contains(c)) return null;
            return value;
        }
        int? Number(string field,int max) =>
            health.TryGetProperty(field,out var prop) && prop.ValueKind==JsonValueKind.Number &&
            prop.TryGetInt32(out int n) && n>=0 && n<=max ? n : null;
        return new(Text("model",80," ._()+,-"),Text("build",64,"._+-"),
            Number("uptime_s",315576000),Number("available_kib",int.MaxValue));
    }
}

internal sealed record RouterUpdate(RouterSnapshot Details, double? Download, double? Upload,
    int SpeedSeconds, int DetailSeconds);

internal sealed class PollPolicy
{
    int level;
    internal (int Speed, int Details) Choose(double cpu, double ram, int minimum)
    {
        if (!double.IsFinite(cpu) || !double.IsFinite(ram) || cpu is <0 or >100 ||
            ram is <0 or >100 || minimum is <0 or >2) throw new InvalidDataException();
        if (cpu >= 85 || ram >= 90) throw new RouterBusyException();
        bool minimal = cpu >= 65 || ram >= 80 || level == 2 && (cpu >= 60 || ram >= 75);
        bool economy = cpu >= 40 || level >= 1 && cpu >= 35;
        level = minimal ? 2 : economy ? 1 : 0;
        return Math.Max(level, minimum) switch { 2 => (10,60), 1 => (3,20), _ => (1,10) };
    }

    internal static double? Rate(ulong? before, ulong? after, double seconds) =>
        before.HasValue && after.HasValue && after.Value >= before.Value && seconds > 0 &&
        double.IsFinite(seconds) ? (after.Value-before.Value)*8e-6/seconds : null;
}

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

    // The only constructor for requests leaving this transport. No body,
    // user-supplied path components, alternate origins or query parameters.
    internal static HttpRequestMessage ShieldedRead(Uri origin, string path)
    {
        if (path is not ("/api/read_health" or "/api/read_wifi" or
                         "/api/read_devices" or "/api/read_status"))
            throw new InvalidDataException("Provider Shield: read denied");
        return new HttpRequestMessage(HttpMethod.Get, new Uri(Endpoint(origin.OriginalString), path));
    }

    static async Task<JsonDocument?> Read(HttpClient client, string path, bool optional, CancellationToken token)
    {
        using var request = ShieldedRead(client.BaseAddress!, path);
        using var response = await client.SendAsync(request, token);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new RouterAccessException(response.StatusCode);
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

    internal static async Task<RouterSnapshot> Capture(string endpoint, NetworkCredential identity, CancellationToken token,
        Action<RouterUpdate>? report = null, int minimum = 0)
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
        var clock = Stopwatch.StartNew();
        var policy = new PollPolicy();
        RouterSnapshot? previous = null;
        double last = 0, nextDetails = 0;
        (int Speed, int Details) cadence = (10, 60);
        while (true)
        {
            token.ThrowIfCancellationRequested();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(8));
            var request = deadline.Token;
            var details = previous;
            if (details == null || clock.Elapsed.TotalSeconds >= nextDetails)
            {
                using var health = await Read(client, "/api/read_health", false, request);
                double cpu = Percent(health!.RootElement, "cpu"), ram = Percent(health.RootElement, "ram");
                cadence = policy.Choose(cpu, ram, minimum);
                using var list = await Read(client, "/api/read_devices", false, request);
                if (list!.RootElement.GetArrayLength() > 256) throw new InvalidDataException();
                var devices = list.RootElement.Deserialize<Neighbour[]>() ?? throw new InvalidDataException();
                foreach (var device in devices) Validate(device);
                using var wifi = await Read(client, "/api/read_wifi", true, request);
                details = new RouterSnapshot(cpu, ram, devices, wifi?.RootElement.GetProperty("enabled").GetBoolean(),
                    null, null, DateTimeOffset.Now, RouterInfo.Parse(health.RootElement));
                nextDetails = clock.Elapsed.TotalSeconds + cadence.Details;
            }
            using var status = await Read(client, "/api/read_status", true, request);
            if (status != null && status.RootElement.GetProperty("scope").GetString() != "lan")
                throw new InvalidDataException();
            var snapshot = details with {
                Received = status?.RootElement.GetProperty("rx_bytes").GetUInt64(),
                Sent = status?.RootElement.GetProperty("tx_bytes").GetUInt64()
            };
            request.ThrowIfCancellationRequested();
            if (report is null) return snapshot;
            double now = clock.Elapsed.TotalSeconds;
            int delay = status == null ? 10 : cadence.Speed;
            report(new RouterUpdate(snapshot,
                PollPolicy.Rate(previous?.Received, snapshot.Received, now-last),
                PollPolicy.Rate(previous?.Sent, snapshot.Sent, now-last), delay, cadence.Details));
            previous = snapshot;
            last = now;
            await Task.Delay(TimeSpan.FromSeconds(delay), token);
        }
    }
}

internal sealed class RouterBusyException : Exception { }

internal sealed class RouterAccessException(HttpStatusCode status) : Exception
{
    internal HttpStatusCode Status { get; } = status;
}
