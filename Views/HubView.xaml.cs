using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using ArchipelagoDashboard.Models;
using ArchipelagoDashboard.Services;

namespace ArchipelagoDashboard.Views;

public partial class HubView : Page
{
    private readonly INavigationService _navigation;

    public ObservableCollection<SavedMultiworldSession> Sessions { get; } = new();

    public HubView(INavigationService navigation)
    {
        _navigation = navigation;
        DataContext = this;
        InitializeComponent();
    }

    private async void HubView_Loaded(object sender, RoutedEventArgs e)
    {
        await ReloadSessionsAsync().ConfigureAwait(true);
    }

    private async Task ReloadSessionsAsync()
    {
        var list = await _navigation.SessionsRepository.LoadAsync().ConfigureAwait(true);
        Sessions.Clear();
        foreach (var s in list)
            Sessions.Add(s);

        SessionsList.Items.Refresh();
    }

    private async Task PersistSessionsAsync()
    {
        await _navigation.SessionsRepository.SaveAsync(Sessions.ToList()).ConfigureAwait(true);
        SessionsList.Items.Refresh();
    }

    private async void OpenDashboard_Click(object sender, RoutedEventArgs e) =>
        await _navigation.NavigateToDashboardAsync(launchSession: null).ConfigureAwait(true);

    private void AddSession_Click(object sender, RoutedEventArgs e)
    {
        var draft = new SavedMultiworldSession { Id = Guid.NewGuid() };
        var editor = new SessionEditorWindow(draft, isNew: true)
        {
            Owner = Window.GetWindow(this),
        };

        if (editor.ShowDialog() != true)
            return;

        Sessions.Add(draft);
        PersistSessionsFireAndForget();
    }

    private void EditSession_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SavedMultiworldSession session)
            return;

        var editor = new SessionEditorWindow(session, isNew: false)
        {
            Owner = Window.GetWindow(this),
        };

        if (editor.ShowDialog() != true)
            return;

        PersistSessionsFireAndForget();
        SessionsList.Items.Refresh();
    }

    private async void RemoveSession_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SavedMultiworldSession session)
            return;

        var confirm = MessageBox.Show(
            Window.GetWindow(this),
            $"Remove saved session \"{session.DisplayName}\"?",
            "Remove session",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
            return;

        Sessions.Remove(session);
        await PersistSessionsAsync().ConfigureAwait(true);
    }

    private async void ConnectSession_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SavedMultiworldSession session)
            return;

        try
        {
            var result = await _navigation.RoomUrlResolver
                .ResolveAsync(session.RoomPageUrl, session.ManualWebSocketPort)
                .ConfigureAwait(true);

            if (!result.Success)
            {
                MessageBox.Show(
                    Window.GetWindow(this),
                    result.DetailMessage,
                    "Could not resolve room",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            session.LastResolvedHost = result.Host;
            session.LastResolvedPort = result.Port;
            session.LastConnectedUtc = DateTime.UtcNow;

            await PersistSessionsAsync().ConfigureAwait(true);

            var picker = new SlotSelectionWindow(session, result.Host!, result.Port, _navigation.ConnectionManager)
            {
                Owner = Window.GetWindow(this),
            };

            if (picker.ShowDialog() != true)
                return;

            await PersistSessionsAsync().ConfigureAwait(true);
            await _navigation.NavigateToDashboardAsync(session).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                Window.GetWindow(this),
                ex.Message,
                "Resolve failed",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async void PersistSessionsFireAndForget()
    {
        try
        {
            await PersistSessionsAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                Window.GetWindow(this),
                $"Could not save sessions: {ex.Message}",
                "Save failed",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
