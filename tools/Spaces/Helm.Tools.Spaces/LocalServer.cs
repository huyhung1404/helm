using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Helm.Tools.Spaces;

/// <summary>
/// Spaces' tiny HTTP/1.1 server on 127.0.0.1 (no URL ACL, no web stack), for two callers:
/// <list type="bullet">
/// <item><c>POST /helm/spaces/hook</c>: Claude Code's <c>http</c> hooks, with the bearer token; never from a browser (a
/// request with an <c>Origin</c> header is refused). Answered <c>{}</c> at once: Claude never waits.</item>
/// <item><c>POST /helm/spaces/browser</c> and <c>GET /helm/spaces/ping</c>: the Helm browser extension, accepted only from
/// an extension's origin (<c>chrome-extension://…</c>): web pages cannot send it.</item>
/// </list>
/// It takes the first free port of <see cref="Ports"/>, which the extension tries in turn.
/// </summary>
internal sealed class LocalServer : IAsyncDisposable
{
    public static readonly int[] Ports = [47391, 47392, 47393, 47394, 47395];
    public const string HookPath = "/helm/spaces/hook";
    private const int MaxHeader = 16 * 1024, MaxBody = 4 * 1024 * 1024;

    private readonly TcpListener _listener;
    private readonly byte[] _bearer;
    private readonly Action<JsonElement> _onHook;
    private readonly Action<JsonElement> _onBrowser;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;

    private LocalServer(TcpListener listener, string token, Action<JsonElement> onHook, Action<JsonElement> onBrowser, ILogger logger)
    {
        _listener = listener;
        _bearer = Encoding.ASCII.GetBytes("Bearer " + token);
        _onHook = onHook;
        _onBrowser = onBrowser;
        _logger = logger;
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>Listens on the first free port of <see cref="Ports"/> (null: all taken).</summary>
    public static LocalServer? Start(string token, Action<JsonElement> onHook, Action<JsonElement> onBrowser, ILogger logger)
    {
        foreach (var port in Ports)
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ExclusiveAddressUse, true);
            try
            {
                listener.Start();
            }
            catch (SocketException)
            {
                continue;
            }
            var server = new LocalServer(listener, token, onHook, onBrowser, logger);
            server._loop = server.AcceptAsync(server._stop.Token);
            return server;
        }
        return null;
    }

    private async Task AcceptAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (SocketException e)
            {
                _logger.LogDebug(e, "Spaces server: accept failed");
                continue;
            }
            _ = ServeAsync(client, ct);
        }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken ct)
    {
        using var _ = client;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            var stream = client.GetStream();
            var request = await ReadAsync(stream, timeout.Token).ConfigureAwait(false);
            if (request is null) return;
            var (status, body, origin) = Handle(request.Value);
            var headers = new StringBuilder()
                .Append($"HTTP/1.1 {status} {(status == 200 ? "OK" : status == 204 ? "No Content" : "Forbidden")}\r\n")
                .Append("Content-Type: application/json\r\nConnection: close\r\n");
            if (origin is not null)
                headers.Append($"Access-Control-Allow-Origin: {origin}\r\nAccess-Control-Allow-Methods: GET, POST\r\nAccess-Control-Allow-Headers: Content-Type\r\n");
            var bytes = Encoding.UTF8.GetBytes(body);
            headers.Append($"Content-Length: {bytes.Length}\r\n\r\n");
            await stream.WriteAsync(Encoding.ASCII.GetBytes(headers.ToString()), timeout.Token).ConfigureAwait(false);
            await stream.WriteAsync(bytes, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or SocketException)
        {
            // A caller gone or too slow: nothing to answer.
        }
    }

    private (int Status, string Body, string? Origin) Handle(Request r)
    {
        var origin = r.Header("origin");
        var fromExtension = origin is not null && (origin.StartsWith("chrome-extension://", StringComparison.Ordinal) || origin.StartsWith("extension://", StringComparison.Ordinal));
        switch (r.Method, r.Path)
        {
            case ("POST", HookPath):
                if (origin is not null || !Equal(r.Header("authorization"), _bearer)) return (403, "{}", null);
                Parse(r.Body, _onHook);
                return (200, "{}", null);
            case ("OPTIONS", _) when fromExtension:
                return (204, "", origin);
            // An extension's GET carries no Origin (its host permission makes it same-origin): the ping answers anyone,
            // it only says that Spaces listens here. What the extension sends (POST) still needs the extension's origin.
            case ("GET", "/helm/spaces/ping") when origin is null || fromExtension:
                return (200, "\"helm-spaces\"", origin);
            case ("POST", "/helm/spaces/browser") when fromExtension:
                Parse(r.Body, _onBrowser);
                return (200, "{}", origin);
            default:
                return (403, "{}", null);
        }
    }

    private void Parse(byte[] body, Action<JsonElement> handle)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            handle(doc.RootElement.Clone());
        }
        catch (JsonException e)
        {
            _logger.LogDebug(e, "Spaces server: a body that is not JSON");
        }
    }

    private static bool Equal(string? header, byte[] expected) =>
        header is not null && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(header), expected);

    private readonly record struct Request(string Method, string Path, Dictionary<string, string> Headers, byte[] Body)
    {
        public string? Header(string name) => Headers.GetValueOrDefault(name);
    }

    private static async Task<Request?> ReadAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[8192];
        var data = new MemoryStream();
        int end;
        while ((end = IndexOfHeaderEnd(data)) < 0)
        {
            if (data.Length > MaxHeader) return null;
            var n = await stream.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (n == 0) return null;
            data.Write(buffer, 0, n);
        }
        var all = data.ToArray();
        var head = Encoding.ASCII.GetString(all, 0, end).Split("\r\n");
        var first = head[0].Split(' ');
        if (first.Length < 2) return null;
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in head.Skip(1))
        {
            var colon = line.IndexOf(':');
            if (colon > 0) headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
        }
        var length = headers.TryGetValue("content-length", out var l) && int.TryParse(l, out var n2) ? n2 : 0;
        if (length is < 0 or > MaxBody) return null;
        var body = new MemoryStream();
        body.Write(all, end + 4, all.Length - end - 4);
        while (body.Length < length)
        {
            var n = await stream.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (n == 0) break;
            body.Write(buffer, 0, n);
        }
        var path = first[1].Split('?')[0];
        return new Request(first[0], path, headers, body.ToArray()[..Math.Min(length, (int)body.Length)]);
    }

    private static int IndexOfHeaderEnd(MemoryStream data)
    {
        var b = data.GetBuffer();
        for (var i = 3; i < data.Length; i++)
            if (b[i - 3] == '\r' && b[i - 2] == '\n' && b[i - 1] == '\r' && b[i] == '\n') return i - 3;
        return -1;
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _listener.Stop();
        if (_loop is not null) await _loop.ConfigureAwait(false);
    }
}
