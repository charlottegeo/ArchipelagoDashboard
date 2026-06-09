using System.Windows.Controls;
using ArchipelagoDashboard.Models;
using ArchipelagoDashboard.Persistence;
using ArchipelagoDashboard.Views;

namespace ArchipelagoDashboard.Services;

public sealed class NavigationService : INavigationService
{
    private Frame? _frame;

    public NavigationService(
        SessionsJsonRepository sessionsRepository,
        RoomUrlResolver roomUrlResolver,
        IConnectionManager connectionManager,
        IItemReceiveFeedback? itemReceiveFeedback = null)
    {
        SessionsRepository = sessionsRepository;
        RoomUrlResolver = roomUrlResolver;
        ConnectionManager = connectionManager;
        ItemReceiveFeedback = itemReceiveFeedback;
    }

    public SessionsJsonRepository SessionsRepository { get; }

    public RoomUrlResolver RoomUrlResolver { get; }

    public IConnectionManager ConnectionManager { get; }

    public IItemReceiveFeedback? ItemReceiveFeedback { get; }

    public SavedMultiworldSession? PendingDashboardSession { get; private set; }

    public void Attach(Frame frame) => _frame = frame;

    public async Task NavigateToHubAsync()
    {
        PendingDashboardSession = null;
        await ConnectionManager.DisconnectAllAsync().ConfigureAwait(false);
        if (_frame is null)
            return;

        await _frame.Dispatcher.InvokeAsync(() => _frame.Navigate(new HubView(this)));
    }

    public async Task NavigateToDashboardAsync(SavedMultiworldSession? launchSession = null)
    {
        await ConnectionManager.DisconnectAllAsync().ConfigureAwait(false);
        PendingDashboardSession = launchSession;
        if (_frame is null)
            return;

        await _frame.Dispatcher.InvokeAsync(() => _frame.Navigate(new DashboardView(this)));
    }
}
