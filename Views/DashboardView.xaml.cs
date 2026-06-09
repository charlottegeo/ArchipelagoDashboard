using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Helpers;
using ArchipelagoDashboard.Models;
using ArchipelagoDashboard.Services;
using ArchipelagoDashboard.ViewModels;

namespace ArchipelagoDashboard.Views;

public partial class DashboardView : Page
{
    /// <summary>Drop identical console lines that arrive within this window (e.g. duplicate broadcasts on each slot connection).</summary>
    private static readonly long ConsoleDedupeWindowTicks = (long)(Stopwatch.Frequency * 0.75);

    private const int ConsoleDedupeRecentCap = 96;

    private readonly INavigationService _navigation;
    private readonly List<(ArchipelagoSession Session, MessageLogHelper.MessageReceivedHandler Handler)> _messageLogSubscriptions = new();

    private readonly object _consoleDedupeGate = new();
    private readonly Queue<(string Text, long Ticks)> _recentConsoleMessages = new();

    private SavedMultiworldSession? _launchSession;

    public DashboardView(INavigationService navigation)
    {
        _navigation = navigation;
        DataContext = this;
        InitializeComponent();
        Loaded += OnDashboardLoaded;
        Unloaded += OnDashboardUnloaded;
    }

    public ObservableCollection<SlotPanelViewModel> SlotPanels { get; } = new();

    private async void OnDashboardLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnDashboardLoaded;
        _launchSession = _navigation.PendingDashboardSession;
        if (_launchSession is null)
        {
            SessionContextText.Visibility = Visibility.Collapsed;
            ConnectButton.Content = "Connect to AP";
            ConnectButton.IsEnabled = true;
            return;
        }

        SessionContextText.Visibility = Visibility.Visible;
        if (_launchSession.LastResolvedHost is { Length: > 0 } host && _launchSession.LastResolvedPort is int port)
            SessionContextText.Text = $"Hub session: {_launchSession.DisplayName} → {host}:{port}";
        else
            SessionContextText.Text =
                $"Hub session: {_launchSession.DisplayName} (host/port not resolved yet — use Connect on the hub)";

        await TryConnectForLaunchSessionAsync().ConfigureAwait(true);
    }

    private void OnDashboardUnloaded(object sender, RoutedEventArgs e)
    {
        Unloaded -= OnDashboardUnloaded;
        TeardownMessageLogSubscriptions();
        ClearSlotPanels();
    }

    private async void BackToHub_Click(object sender, RoutedEventArgs e) =>
        await _navigation.NavigateToHubAsync().ConfigureAwait(true);

    private async void ConnectButton_Click(object sender, RoutedEventArgs e) =>
        await TryConnectForLaunchSessionAsync().ConfigureAwait(true);

    private async Task TryConnectForLaunchSessionAsync()
    {
        if (_launchSession is null)
        {
            SessionContextText.Visibility = Visibility.Collapsed;
            return;
        }

        if (_launchSession.LastResolvedHost is not { Length: > 0 } host
            || _launchSession.LastResolvedPort is not int port)
        {
            PrintToChat("Resolve the room from the hub before connecting.");
            return;
        }

        if (_launchSession.Slots.Count == 0)
        {
            PrintToChat("No slots configured. Use Connect on the hub to fetch the room list and choose slots.");
            ConnectButton.Content = "Connect to AP";
            ConnectButton.IsEnabled = true;
            return;
        }

        ConnectButton.Content = "Connecting…";
        ConnectButton.IsEnabled = false;
        TeardownMessageLogSubscriptions();
        ClearSlotPanels();
        ChatBox.Items.Clear();

        var result = await _navigation.ConnectionManager
            .ConnectTrackedSlotsAsync(host, port, _launchSession.Slots)
            .ConfigureAwait(true);

        if (!result.Ok)
        {
            PrintToChat(result.ErrorMessage ?? "Failed to connect.");
            ConnectButton.Content = "Retry connect";
            ConnectButton.IsEnabled = true;
            return;
        }

        WireTrackedSessions();
        PrintToChat($"Connected {_navigation.ConnectionManager.Tracked.Count} slot(s).");
        ConnectButton.Content = "Connected";
        ConnectButton.IsEnabled = false;
    }

    private void ClearSlotPanels()
    {
        foreach (SlotPanelViewModel vm in SlotPanels)
            vm.Dispose();

        SlotPanels.Clear();
    }

    private void WireTrackedSessions()
    {
        foreach (TrackedSlotConnection tracked in _navigation.ConnectionManager.Tracked)
        {
            MessageLogHelper.MessageReceivedHandler handler = message =>
            {
                string line = message?.ToString() ?? "";
                AppendGlobalConsoleLine(line, useDuplicateSuppression: true);
            };

            tracked.Session.MessageLog.OnMessageReceived += handler;
            _messageLogSubscriptions.Add((tracked.Session, handler));

            var panelVm = new SlotPanelViewModel(tracked.Profile, PersistLaunchSessionAsync, _navigation.ItemReceiveFeedback);
            panelVm.AttachSession(tracked.Session);
            SlotPanels.Add(panelVm);
        }
    }

    private void TeardownMessageLogSubscriptions()
    {
        foreach ((ArchipelagoSession session, MessageLogHelper.MessageReceivedHandler handler) in _messageLogSubscriptions)
        {
            try
            {
                session.MessageLog.OnMessageReceived -= handler;
            }
            catch
            {
                // Best-effort detach (socket may already be torn down).
            }
        }

        _messageLogSubscriptions.Clear();

        lock (_consoleDedupeGate)
            _recentConsoleMessages.Clear();
    }

    private async Task PersistLaunchSessionAsync()
    {
        if (_launchSession is null)
            return;

        IReadOnlyList<SavedMultiworldSession> all = await _navigation.SessionsRepository.LoadAsync().ConfigureAwait(false);
        List<SavedMultiworldSession> list = all.ToList();
        int idx = list.FindIndex(s => s.Id == _launchSession.Id);
        if (idx >= 0)
            list[idx] = _launchSession;
        else
            list.Add(_launchSession);

        await _navigation.SessionsRepository.SaveAsync(list).ConfigureAwait(false);
    }

    private void PrintToChat(string text) =>
        AppendGlobalConsoleLine(text, useDuplicateSuppression: false);

    private void AppendGlobalConsoleLine(string text, bool useDuplicateSuppression)
    {
        if (string.IsNullOrEmpty(text))
            return;

        if (useDuplicateSuppression && !TryAcceptConsoleLineForDedupedPrint(text))
            return;

        Application.Current.Dispatcher.Invoke(() =>
        {
            ChatBox.Items.Add(text);
            ChatBox.ScrollIntoView(ChatBox.Items[ChatBox.Items.Count - 1]);
        });
    }

    /// <summary>
    /// Returns true if the line should be printed (and records it for dedupe). Returns false if a duplicate was suppressed.
    /// </summary>
    private bool TryAcceptConsoleLineForDedupedPrint(string text)
    {
        long now = Stopwatch.GetTimestamp();
        lock (_consoleDedupeGate)
        {
            foreach ((string prior, long ticks) in _recentConsoleMessages)
            {
                if (prior == text && now - ticks < ConsoleDedupeWindowTicks)
                    return false;
            }

            _recentConsoleMessages.Enqueue((text, now));
            while (_recentConsoleMessages.Count > ConsoleDedupeRecentCap)
                _recentConsoleMessages.Dequeue();
            return true;
        }
    }
}
