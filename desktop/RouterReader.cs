using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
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

internal sealed record Neighbour(string? name, string ip, string mac, string? reachable_v6=null);
internal sealed record WanPort(ulong rx,ulong tx,ulong rx_errors,ulong tx_errors);
internal sealed record Radio(int mhz,int channel,int? width,double? dbm,string? ssid)
{
    internal static Radio[]? Parse(JsonElement? wifi)
    {
        if(wifi is not {} w || !w.TryGetProperty("radios",out var list)) return null;
        if(!w.GetProperty("enabled").GetBoolean() || list.GetArrayLength() is <1 or >8)
            throw new InvalidDataException();
        var radios=list.Deserialize<Radio[]>() ?? throw new InvalidDataException();
        foreach(var r in radios)
            if(r is null || r.channel is <1 or >196 ||
               (r.mhz!= (r.channel==14 ? 2484 : r.channel<=13 ? 2407+5*r.channel : 5000+5*r.channel)) ||
               r.mhz>5895 || r.width is not (null or 20 or 40 or 80 or 160) ||
               r.dbm is <0 or >60 || r.ssid is {Length:0 or >32} ||
               r.ssid?.Any(c=>!char.IsAsciiLetterOrDigit(c) && !"._-".Contains(c))==true)
               throw new InvalidDataException();
        return radios;
    }
}
internal sealed record RouterSnapshot(double Cpu, double Ram, Neighbour[] Devices,
    bool? Wifi, ulong? Received, ulong? Sent, DateTimeOffset Captured, RouterInfo? SystemInfo = null, int? BootSeconds = null, int? InterfaceIndex = null, Radio[]? Radios=null);

internal sealed record RouterInfo(string? Model,string? Build,int? Uptime,int? AvailableKiB, WanPort? Port=null)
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
        WanPort? port=null;
        if(health.TryGetProperty("wan_port",out var obj))
        {
            ulong Bytes(string key) => obj.GetProperty(key).TryGetUInt64(out ulong value)
                && value<=9007199254740991UL ? value : throw new InvalidDataException();
            port=new(Bytes("rx"),Bytes("tx"),Bytes("rx_errors"),Bytes("tx_errors"));
        }
        return new(Text("model",80," ._()+,-"),Text("build",64,"._+-"),
            Number("uptime_s",315576000),Number("available_kib",int.MaxValue),port);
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

    internal static bool Continuous(RouterSnapshot? a, RouterSnapshot b, double seconds) =>
        a != null && a.InterfaceIndex == b.InterfaceIndex &&
        a.BootSeconds.HasValue == b.BootSeconds.HasValue &&
        (a.BootSeconds == null || b.BootSeconds >= a.BootSeconds &&
            Math.Abs((b.BootSeconds.Value-a.BootSeconds.Value)-seconds) <= 2) &&
        seconds is > 0 and <= 20 && b.Received >= a.Received && b.Sent >= a.Sent;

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

    static async Task<JsonDocument?> Read(HttpClient client, string path, bool optional, CancellationToken token)
    {
        using var response = await client.GetAsync(path, token);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new RouterAccessException(response.StatusCode);
        if (optional && response.StatusCode == HttpStatusCode.ServiceUnavailable) return null;
        if (response.StatusCode != HttpStatusCode.OK ||
            response.Content.Headers.ContentType?.MediaType != "application/json" ||
            response.Headers.CacheControl?.NoStore != true)
            throw new InvalidDataException();
        return Parse(await response.Content.ReadAsByteArrayAsync(token));
    }

    internal static JsonDocument Parse(byte[] bytes)
    {
        static void ValidateKeys(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Array)
                foreach (var child in element.EnumerateArray()) ValidateKeys(child);
            if (element.ValueKind != JsonValueKind.Object) return;
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var prop in element.EnumerateObject())
            {
                if (!keys.Add(prop.Name)) throw new InvalidDataException();
                ValidateKeys(prop.Value);
            }
        }
        var result = JsonDocument.Parse(bytes,new JsonDocumentOptions { MaxDepth = 5 });
        try { ValidateKeys(result.RootElement); return result; }
        catch { result.Dispose(); throw; }
    }

    internal static RouterSnapshot Counters(RouterSnapshot details, JsonElement? status)
    {
        int? Optional(string key,int min,int max) =>
            status is {} s && s.TryGetProperty(key,out var v)
                ? v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) && n>=min && n<=max
                    ? n : throw new InvalidDataException() : null;
        ulong? Bytes(string key) => status is {} s
            ? s.GetProperty(key).TryGetUInt64(out ulong n) && n<=9007199254740991UL
                ? n : throw new InvalidDataException() : null;
        if (status is {} root && (root.GetProperty("scope").GetString()!="lan" ||
            root.TryGetProperty("connected",out var connected) &&
            connected.ValueKind is not (JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null)))
            throw new InvalidDataException();
        return details with { Received=Bytes("rx_bytes"), Sent=Bytes("tx_bytes"),
            BootSeconds=Optional("uptime_s",0,315576000), InterfaceIndex=Optional("ifindex",1,int.MaxValue) };
    }

    static double Percent(JsonElement health, string name)
    {
        double value = health.GetProperty(name).GetDouble();
        return double.IsFinite(value) && value >= 0 && value <= 100 ? value : throw new InvalidDataException();
    }

    static Neighbour Validate(Neighbour device)
    {
        if (device is null || device.name?.Length > 80 || device.name?.Any(c=>char.IsControl(c) || c is '\u061c' or '\u200e' or '\u200f' or >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069')==true || device.mac?.Count(c=>c==':')!=5 || device.mac is not {Length:17} ||
            !PhysicalAddress.TryParse(device.mac, out var address) || address.GetAddressBytes().Length != 6 ||
            !IPAddress.TryParse(device.ip, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork ||
            ip.ToString() != device.ip)
            throw new InvalidDataException();
        if (device.reachable_v6 is {} v6 && (v6.Length>39 ||
            v6.Any(c=>c!=':' && !char.IsAsciiHexDigit(c)) || !IPAddress.TryParse(v6,out var addr) ||
            addr.AddressFamily!=AddressFamily.InterNetworkV6 || addr.IsIPv6Multicast || addr.IsIPv6LinkLocal && addr.ScopeId!=0 ||
            addr.Equals(IPAddress.IPv6Any) || addr.Equals(IPAddress.IPv6Loopback))) throw new InvalidDataException();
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
                var seen=new HashSet<(string,string)>();
                foreach (var device in devices)
                {
                    Validate(device);
                    if (!seen.Add((device.ip,device.mac.ToUpperInvariant()))) throw new InvalidDataException();
                }
                foreach (var item in list.RootElement.EnumerateArray())
                    if (item.TryGetProperty("online",out var online) &&
                        online.ValueKind is not (JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null))
                        throw new InvalidDataException();
                using var wifi = await Read(client, "/api/read_wifi", true, request);
                details = new RouterSnapshot(cpu, ram, devices, wifi?.RootElement.GetProperty("enabled").GetBoolean(),
                    null, null, DateTimeOffset.Now, RouterInfo.Parse(health.RootElement),Radios:Radio.Parse(wifi?.RootElement));
                nextDetails = clock.Elapsed.TotalSeconds + cadence.Details;
            }
            using var status = await Read(client, "/api/read_status", true, request);
            var snapshot = Counters(details,status?.RootElement);
            request.ThrowIfCancellationRequested();
            if (report is null) return snapshot;
            double now = clock.Elapsed.TotalSeconds;
            int delay = status == null ? 10 : cadence.Speed;
            if (!PollPolicy.Continuous(previous,snapshot,now-last)) previous=null;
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
