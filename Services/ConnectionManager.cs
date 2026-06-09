using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Helpers;
using ArchipelagoDashboard.Models;

namespace ArchipelagoDashboard.Services;

public sealed class ConnectionManager : IConnectionManager
{
    private readonly object _gate = new();
    private readonly List<TrackedSlotConnection> _tracked = new();

    public IReadOnlyList<TrackedSlotConnection> Tracked
    {
        get
        {
            lock (_gate)
                return _tracked.ToArray();
        }
    }

    public Task<ProbeSlotsResult> ProbeSlotsAsync(
        string host,
        int port,
        string game,
        string slotName,
        string? password,
        CancellationToken cancellationToken = default) =>
        Task.Run(() => ProbeSlotsCore(host, port, game, slotName, password), cancellationToken);

    public Task<ConnectSlotsResult> ConnectTrackedSlotsAsync(
        string host,
        int port,
        IReadOnlyList<SlotProfile> slots,
        CancellationToken cancellationToken = default) =>
        Task.Run(() => ConnectTrackedSlotsCore(host, port, slots), cancellationToken);

    public async Task DisconnectAllAsync(CancellationToken cancellationToken = default)
    {
        List<ArchipelagoSession> sessions;
        lock (_gate)
        {
            sessions = _tracked.Select(t => t.Session).ToList();
            _tracked.Clear();
        }

        foreach (var session in sessions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await DisconnectSessionSafeAsync(session).ConfigureAwait(false);
        }
    }

    private static ProbeSlotsResult ProbeSlotsCore(
        string host,
        int port,
        string game,
        string slotName,
        string? password)
    {
        ArchipelagoSession? session = null;
        try
        {
            session = ArchipelagoSessionFactory.CreateSession(host, port);
            LoginResult login = session.TryConnectAndLogin(
                game,
                slotName,
                ItemsHandlingFlags.NoItems,
                version: null,
                tags: null,
                uuid: null,
                password: password ?? "",
                requestSlotData: false);

            if (!login.Successful)
                return new ProbeSlotsResult(false, login.ToString(), Array.Empty<DiscoveredRoomSlot>());

            var list = new List<DiscoveredRoomSlot>();
            foreach (PlayerInfo p in session.Players.AllPlayers)
            {
                if (p.Slot == 0)
                    continue;

                list.Add(new DiscoveredRoomSlot
                {
                    Team = p.Team,
                    Slot = p.Slot,
                    SlotName = p.Name,
                    GameName = p.Game,
                });
            }

            list.Sort((a, b) =>
            {
                int c = a.Team.CompareTo(b.Team);
                return c != 0 ? c : a.Slot.CompareTo(b.Slot);
            });

            return new ProbeSlotsResult(true, null, list);
        }
        catch (Exception ex)
        {
            return new ProbeSlotsResult(false, ex.Message, Array.Empty<DiscoveredRoomSlot>());
        }
        finally
        {
            if (session is not null)
                DisconnectSessionSafeAsync(session).GetAwaiter().GetResult();
        }
    }

    private ConnectSlotsResult ConnectTrackedSlotsCore(string host, int port, IReadOnlyList<SlotProfile> slots)
    {
        var staged = new List<TrackedSlotConnection>();

        try
        {
            foreach (SlotProfile profile in slots)
            {
                var session = ArchipelagoSessionFactory.CreateSession(host, port);
                LoginResult login = session.TryConnectAndLogin(
                    profile.GameName,
                    profile.SlotName,
                    ItemsHandlingFlags.AllItems,
                    version: null,
                    tags: null,
                    uuid: null,
                    password: profile.Password ?? "",
                    requestSlotData: true);

                if (!login.Successful)
                {
                    foreach (var t in staged)
                        DisconnectSessionSafeAsync(t.Session).GetAwaiter().GetResult();

                    staged.Clear();
                    return new ConnectSlotsResult(
                        false,
                        $"Could not connect as \"{profile.SlotName}\" ({profile.GameName}): {login}");
                }

                staged.Add(new TrackedSlotConnection(profile, session));
            }

            List<TrackedSlotConnection> previous;
            lock (_gate)
            {
                previous = _tracked.ToList();
                _tracked.Clear();
            }

            foreach (var existing in previous)
                DisconnectSessionSafeAsync(existing.Session).GetAwaiter().GetResult();

            lock (_gate)
                _tracked.AddRange(staged);

            staged.Clear();

            return new ConnectSlotsResult(true, null);
        }
        catch (Exception ex)
        {
            foreach (var t in staged)
                DisconnectSessionSafeAsync(t.Session).GetAwaiter().GetResult();

            return new ConnectSlotsResult(false, ex.Message);
        }
    }

    private static async Task DisconnectSessionSafeAsync(ArchipelagoSession session)
    {
        try
        {
            await session.Socket.DisconnectAsync().ConfigureAwait(false);
        }
        catch
        {
        }
    }
}
