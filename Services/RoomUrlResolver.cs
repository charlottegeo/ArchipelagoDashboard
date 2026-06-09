using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;

namespace ArchipelagoDashboard.Services;

public sealed class RoomUrlResolver : IDisposable
{
    private static readonly Regex ConnectLineRegex = new(
        """/connect\s+([^\s<'"]+):(\d{2,5})\b""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(250));

    private static readonly Regex WebSocketUrlRegex = new(
        """wss?://([^/'"\s]+):(\d{2,5})\b""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(250));

    private static readonly Regex ArchipelagoHostPortRegex = new(
        """\barchipelago\.gg:(\d{2,5})\b""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(250));

    private readonly HttpClient _http;
    private readonly bool _ownsClient;

    public RoomUrlResolver(HttpClient? httpClient = null)
    {
        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsClient = false;
            return;
        }

        _ownsClient = true;
        _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(25),
        };
        _http.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("ArchipelagoDashboard", "1.0"));
    }

    public void Dispose()
    {
        if (_ownsClient)
            _http.Dispose();
    }

    public static string? TryNormalizeRoomPageUrl(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return null;

        var trimmed = input.Trim();
        if (!trimmed.Contains("://", StringComparison.Ordinal))
            trimmed = "https://" + trimmed;

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return null;

        if (uri.Scheme is not ("http" or "https"))
            return null;

        return uri.ToString();
    }

    public async Task<RoomResolveResult> ResolveAsync(
        string roomPageUrl,
        int? manualWebSocketPort,
        CancellationToken cancellationToken = default)
    {
        var normalized = TryNormalizeRoomPageUrl(roomPageUrl);
        if (normalized is null)
            return RoomResolveResult.Fail("Enter a valid room page URL (http or https).");

        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var pageUri))
            return RoomResolveResult.Fail("Could not parse the room page URL.");

        if (manualWebSocketPort is int manual)
        {
            if (manual is < 1 or > 65535)
                return RoomResolveResult.Fail("Manual port must be between 1 and 65535.");

            var host = pageUri.Host.Trim();
            if (string.IsNullOrEmpty(host))
                return RoomResolveResult.Fail("Room URL has no host; cannot apply manual port.");

            return RoomResolveResult.Ok(host, manual, "Using manual WebSocket port (room HTML was not scraped).");
        }

        string html;
        try
        {
            using var response = await _http.GetAsync(normalized, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return RoomResolveResult.Fail("Room page returned 404. Check the URL or whether the room still exists.");

            response.EnsureSuccessStatusCode();
            html = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return RoomResolveResult.Fail("Timed out while loading the room page. Try again or set a manual port.");
        }
        catch (HttpRequestException ex)
        {
            return RoomResolveResult.Fail($"Could not load the room page: {ex.Message}");
        }

        if (TryParseFromConnectLine(html, out var connectHost, out var connectPort))
            return RoomResolveResult.Ok(connectHost, connectPort, "Parsed /connect host:port from the room page.");

        if (TryParseWebSocketUrl(html, out var wsHost, out var wsPort))
            return RoomResolveResult.Ok(wsHost, wsPort, "Parsed a ws(s):// URL from the room page.");

        if (TryParseArchipelagoGgPort(html, out var apPort))
        {
            var host = "archipelago.gg";
            return RoomResolveResult.Ok(host, apPort, "Parsed archipelago.gg:port from page text (host assumed archipelago.gg).");
        }

        return RoomResolveResult.Fail(
            "Could not find a WebSocket port on the room page. The site layout may have changed, or the room server " +
            "is not ready yet. Enter the port shown on the room page under \"Server / Host\" and use Manual port.");
    }

    private static bool TryParseFromConnectLine(string html, out string host, out int port)
    {
        host = "";
        port = 0;
        var m = ConnectLineRegex.Match(html);
        if (!m.Success)
            return false;

        host = m.Groups[1].Value.Trim();
        return int.TryParse(m.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out port)
               && port is >= 1 and <= 65535
               && !string.IsNullOrEmpty(host);
    }

    private static bool TryParseWebSocketUrl(string html, out string host, out int port)
    {
        host = "";
        port = 0;
        var m = WebSocketUrlRegex.Match(html);
        if (!m.Success)
            return false;

        host = m.Groups[1].Value.Trim();
        return int.TryParse(m.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out port)
               && port is >= 1 and <= 65535
               && !string.IsNullOrEmpty(host);
    }

    private static bool TryParseArchipelagoGgPort(string html, out int port)
    {
        port = 0;
        var m = ArchipelagoHostPortRegex.Match(html);
        if (!m.Success)
            return false;

        return int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out port)
               && port is >= 1 and <= 65535;
    }
}

public readonly record struct RoomResolveResult(bool Success, string Host, int Port, string DetailMessage)
{
    public static RoomResolveResult Ok(string host, int port, string detailMessage) =>
        new(true, host, port, detailMessage);

    public static RoomResolveResult Fail(string message) =>
        new(false, "", 0, message);
}
