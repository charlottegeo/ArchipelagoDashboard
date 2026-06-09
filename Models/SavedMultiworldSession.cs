using Newtonsoft.Json;

namespace ArchipelagoDashboard.Models;

public sealed class SavedMultiworldSession
{
    public Guid Id { get; set; }

    public string DisplayName { get; set; } = "";

    public string RoomPageUrl { get; set; } = "";

    public string? LastResolvedHost { get; set; }

    public int? LastResolvedPort { get; set; }

    public int? ManualWebSocketPort { get; set; }

    public DateTime? LastConnectedUtc { get; set; }

    public List<SlotProfile> Slots { get; set; } = new();

    [JsonIgnore]
    public string ResolvedEndpointSummary =>
        LastResolvedHost is { Length: > 0 } h && LastResolvedPort is int p
            ? $"{h}:{p}"
            : "Not resolved yet";

    [JsonIgnore]
    public string ManualPortSummary =>
        ManualWebSocketPort is int mp
            ? mp.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : "Scrape from room page";
}
