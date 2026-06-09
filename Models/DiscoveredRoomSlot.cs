namespace ArchipelagoDashboard.Models;

public sealed class DiscoveredRoomSlot
{
    public int Team { get; init; }
    public int Slot { get; init; }
    public string SlotName { get; init; } = "";
    public string GameName { get; init; } = "";
}
