using ArchipelagoDashboard.Models;
using ArchipelagoDashboard.Persistence;

namespace ArchipelagoDashboard.Services;

public interface INavigationService
{
    SessionsJsonRepository SessionsRepository { get; }

    RoomUrlResolver RoomUrlResolver { get; }

    IConnectionManager ConnectionManager { get; }

    IItemReceiveFeedback? ItemReceiveFeedback { get; }

    SavedMultiworldSession? PendingDashboardSession { get; }

    Task NavigateToHubAsync();

    Task NavigateToDashboardAsync(SavedMultiworldSession? launchSession = null);
}
