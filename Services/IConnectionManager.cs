using Archipelago.MultiClient.Net;
using ArchipelagoDashboard.Models;

namespace ArchipelagoDashboard.Services;

public interface IConnectionManager
{
    IReadOnlyList<TrackedSlotConnection> Tracked { get; }

    Task<ProbeSlotsResult> ProbeSlotsAsync(
        string host,
        int port,
        string game,
        string slotName,
        string? password,
        CancellationToken cancellationToken = default);

    Task<ConnectSlotsResult> ConnectTrackedSlotsAsync(
        string host,
        int port,
        IReadOnlyList<SlotProfile> slots,
        CancellationToken cancellationToken = default);

    Task DisconnectAllAsync(CancellationToken cancellationToken = default);
}

public sealed record TrackedSlotConnection(SlotProfile Profile, ArchipelagoSession Session);

public sealed record ProbeSlotsResult(bool Ok, string? ErrorMessage, IReadOnlyList<DiscoveredRoomSlot> Slots);

public sealed record ConnectSlotsResult(bool Ok, string? ErrorMessage);
