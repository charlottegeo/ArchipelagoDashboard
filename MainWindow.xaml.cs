using System.Windows;
using ArchipelagoDashboard.Persistence;
using ArchipelagoDashboard.Services;
using MaterialDesignThemes.Wpf;

namespace ArchipelagoDashboard;

public partial class MainWindow : Window
{
    private readonly NavigationService _navigation;

    public MainWindow()
    {
        InitializeComponent();
        var sessionsRepository = new SessionsJsonRepository();
        var roomUrlResolver = new RoomUrlResolver();
        var connectionManager = new ConnectionManager();
        var snackQueue = (SnackbarMessageQueue?)TryFindResource("MainSnackbarMessageQueue");
        var itemFeedback = new DesktopItemReceiveFeedback(snackQueue);
        _navigation = new NavigationService(sessionsRepository, roomUrlResolver, connectionManager, itemFeedback);
        Closed += (_, _) =>
        {
            roomUrlResolver.Dispose();
            _ = connectionManager.DisconnectAllAsync();
        };
        _navigation.Attach(NavFrame);
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        await _navigation.NavigateToHubAsync().ConfigureAwait(true);
    }
}
