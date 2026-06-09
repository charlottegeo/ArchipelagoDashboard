using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Colors;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Helpers;
using Archipelago.MultiClient.Net.Models;
using ArchipelagoDashboard.Models;
using ArchipelagoDashboard.Services;
using MediaColor = System.Windows.Media.Color;

namespace ArchipelagoDashboard.ViewModels;

public sealed class SlotPanelViewModel : INotifyPropertyChanged, IDisposable
{
    public const int HeuristicBkCheckThreshold = 20;

    private const int SubstringRedundancyMinChars = 6;

    private readonly Func<Task> _persistSessionAsync;
    private readonly IItemReceiveFeedback? _itemReceiveFeedback;
    private ArchipelagoSession? _session;
    private bool _disposed;
    private string _hintWarning = "";
    private string _hintText = "";
    private readonly Dictionary<string, InventoryRowViewModel> _inventoryByKey = new();
    private int _checksSinceLastProgression;
    private bool _allowLocationBkCounting;
    private DispatcherTimer? _locationBkGraceTimer;
    private string _heuristicBkStatus = "";
    private string _launchTarget = "";
    private string _hintPointsDisplay = "Hint points: —";
    private string _chatCommandText = "";
    private DispatcherTimer? _hintPointsPollTimer;

    public SlotPanelViewModel(
        SlotProfile profile,
        Func<Task> persistSessionAsync,
        IItemReceiveFeedback? itemReceiveFeedback = null)
    {
        Profile = profile;
        _persistSessionAsync = persistSessionAsync;
        _itemReceiveFeedback = itemReceiveFeedback;
        GoalLines = profile.GoalLines;
        _launchTarget = Profile.ExecutablePathOrUrl ?? "";
        LaunchCommand = new RelayCommand(Launch, CanLaunch);
        BrowseLaunchCommand = new RelayCommand(_ => BrowseLaunchExecutable());
        SendHintCommand = new RelayCommand(SendHint, () => _session is not null);
        SendChatCommand = new RelayCommand(SendChat, CanSendChat);
        AddGoalCommand = new RelayCommand(AddGoal);
    }

    public SlotProfile Profile { get; }

    public ObservableCollection<SlotGoalLine> GoalLines { get; }

    public ObservableCollection<InventoryRowViewModel> ProgressionInventory { get; } = new();

    public ObservableCollection<InventoryRowViewModel> OtherInventory { get; } = new();

    public ObservableCollection<string> HintSuggestions { get; } = new();

    public ICommand LaunchCommand { get; }

    public ICommand BrowseLaunchCommand { get; }

    public ICommand SendHintCommand { get; }

    public ICommand SendChatCommand { get; }

    public ICommand AddGoalCommand { get; }

    public string HeaderText => $"{Profile.SlotName} — {Profile.GameName}";

    public string LaunchTarget
    {
        get => _launchTarget;
        set
        {
            if (_launchTarget == value)
                return;

            _launchTarget = value;
            Profile.ExecutablePathOrUrl = value ?? "";
            OnPropertyChanged();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public string HintPointsDisplay
    {
        get => _hintPointsDisplay;
        private set => SetField(ref _hintPointsDisplay, value);
    }

    public string ChatCommandText
    {
        get => _chatCommandText;
        set
        {
            if (_chatCommandText == value)
                return;

            _chatCommandText = value;
            OnPropertyChanged();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public string HeuristicBkStatus
    {
        get => _heuristicBkStatus;
        private set => SetField(ref _heuristicBkStatus, value);
    }

    public string HintWarning
    {
        get => _hintWarning;
        private set => SetField(ref _hintWarning, value);
    }

    public string HintText
    {
        get => _hintText;
        set
        {
            if (_hintText == value)
                return;

            _hintText = value;
            OnPropertyChanged();
            UpdateHintWarningForInput(value);
        }
    }

    public void AttachSession(ArchipelagoSession session)
    {
        if (_session is not null)
            throw new InvalidOperationException("Session already attached.");

        _session = session;
        RefreshHintSuggestions();

        foreach (ItemInfo item in session.Items.AllItemsReceived)
            ApplyItemReceived(item, fromInitialSync: true);

        session.Items.ItemReceived += OnItemReceived;
        session.Locations.CheckedLocationsUpdated += OnCheckedLocationsUpdated;

        _locationBkGraceTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _locationBkGraceTimer.Tick += (_, _) =>
        {
            _allowLocationBkCounting = true;
            _locationBkGraceTimer?.Stop();
        };
        _locationBkGraceTimer.Start();

        RefreshHintPointsDisplay();
        _hintPointsPollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _hintPointsPollTimer.Tick += (_, _) => RefreshHintPointsDisplay();
        _hintPointsPollTimer.Start();

        CommandManager.InvalidateRequerySuggested();
    }

    public async Task PersistLaunchTargetAsync()
    {
        Profile.ExecutablePathOrUrl = LaunchTarget.Trim();
        await SafePersistAsync().ConfigureAwait(false);
    }

    private void RefreshHintPointsDisplay()
    {
        if (_disposed || _session is null)
            return;

        try
        {
            int pts = _session.RoomState.HintPoints;
            int cost = _session.RoomState.HintCost;
            HintPointsDisplay = cost > 0
                ? $"Hint points: {pts} (cost per hint: {cost})"
                : $"Hint points: {pts}";
        }
        catch
        {
            HintPointsDisplay = "Hint points: —";
        }
    }

    private void BrowseLaunchExecutable()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Choose application to launch for this slot",
            Filter = "Programs (*.exe)|*.exe|Shortcuts (*.lnk)|*.lnk|All files|*.*",
            CheckFileExists = true,
        };

        if (dlg.ShowDialog(Application.Current.MainWindow) == true)
        {
            LaunchTarget = dlg.FileName;
            _ = PersistLaunchTargetAsync();
        }
    }

    private bool CanSendChat() =>
        _session is not null && ChatCommandText.Trim().Length > 0;

    private void SendChat()
    {
        if (_session is null)
            return;

        string text = ChatCommandText.Trim();
        if (text.Length == 0)
            return;

        try
        {
            _session.Say(text);
            ChatCommandText = "";
            CommandManager.InvalidateRequerySuggested();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                Application.Current.MainWindow,
                ex.Message,
                "Send failed",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void OnItemReceived(ReceivedItemsHelper helper)
    {
        ItemInfo? pending = helper.PeekItem();
        helper.DequeueItem();
        if (pending is null)
            return;

        Application.Current.Dispatcher.Invoke(() =>
        {
            _allowLocationBkCounting = true;
            ApplyItemReceived(pending, fromInitialSync: false);
        });
    }

    private void OnCheckedLocationsUpdated(ReadOnlyCollection<long> newCheckedLocations)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            if (_session is null || !_allowLocationBkCounting)
                return;

            int forOurGame = 0;
            string game = Profile.GameName;
            foreach (long id in newCheckedLocations)
            {
                string? name = _session.Locations.GetLocationNameFromId(id, game);
                if (!string.IsNullOrWhiteSpace(name))
                    forOurGame++;
            }

            if (forOurGame == 0)
                return;

            _checksSinceLastProgression += forOurGame;
            UpdateHeuristicBkStatus();
            RefreshHintPointsDisplay();
        });
    }

    private void ApplyItemReceived(ItemInfo pending, bool fromInitialSync)
    {
        string itemName = pending.ItemDisplayName ?? pending.ItemName ?? $"Item {pending.ItemId}";
        string key = InventoryKey(pending, itemName);
        bool progression = pending.Flags.HasFlag(ItemFlags.Advancement);
        var brush = BrushFromItem(pending);

        RegisterCollectedForHints(itemName);

        if (_inventoryByKey.TryGetValue(key, out InventoryRowViewModel? row))
        {
            row.IncrementCount();
            RebuildInventoryLists();
            UpdateHintWarningForInput(HintText);
            return;
        }

        if (progression)
            _checksSinceLastProgression = 0;

        row = new InventoryRowViewModel(key, itemName, brush, progression);
        _inventoryByKey[key] = row;
        RebuildInventoryLists();

        if (!fromInitialSync)
            _itemReceiveFeedback?.OnItemReceived(HeaderText, itemName, progression);

        UpdateHeuristicBkStatus();
        UpdateHintWarningForInput(HintText);
    }

    private void RebuildInventoryLists()
    {
        var orderedProg = _inventoryByKey.Values
            .Where(r => r.IsProgression)
            .OrderBy(r => r.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var orderedOther = _inventoryByKey.Values
            .Where(r => !r.IsProgression)
            .OrderBy(r => r.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();

        ProgressionInventory.Clear();
        foreach (var r in orderedProg)
            ProgressionInventory.Add(r);

        OtherInventory.Clear();
        foreach (var r in orderedOther)
            OtherInventory.Add(r);
    }

    private void UpdateHeuristicBkStatus()
    {
        if (_checksSinceLastProgression >= HeuristicBkCheckThreshold)
        {
            HeuristicBkStatus =
                $"Heuristic BK: {_checksSinceLastProgression} location(s) checked since last progression item (approximate; not full logic).";
        }
        else
        {
            HeuristicBkStatus = _checksSinceLastProgression > 0
                ? $"Checks since last progression: {_checksSinceLastProgression} (threshold {HeuristicBkCheckThreshold})."
                : "";
        }
    }

    private readonly HashSet<string> _collectedNormalized = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _collectedSubstringHaystacks = new(StringComparer.OrdinalIgnoreCase);

    private void RegisterCollectedForHints(string itemDisplayName)
    {
        string normalized = NormalizeHintToken(itemDisplayName);
        if (normalized.Length > 0)
            _collectedNormalized.Add(normalized);

        if (normalized.Length >= SubstringRedundancyMinChars)
            _collectedSubstringHaystacks.Add(normalized);
    }

    private void RefreshHintSuggestions()
    {
        if (_session is null)
            return;

        HintSuggestions.Clear();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string game = Profile.GameName;

        foreach (long id in _session.Locations.AllLocations)
        {
            string? name = _session.Locations.GetLocationNameFromId(id, game);
            if (string.IsNullOrWhiteSpace(name) || !seen.Add(name))
                continue;

            HintSuggestions.Add(name);
        }

        try
        {
            Dictionary<string, string[]> groups = _session.DataStorage.GetItemNameGroups(game);
            foreach (string[] names in groups.Values)
            {
                foreach (string name in names)
                {
                    if (string.IsNullOrWhiteSpace(name) || !seen.Add(name))
                        continue;

                    HintSuggestions.Add(name);
                }
            }
        }
        catch
        {
        }

        var ordered = HintSuggestions.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
        HintSuggestions.Clear();
        foreach (var s in ordered)
            HintSuggestions.Add(s);
    }

    private static string InventoryKey(ItemInfo info, string displayLabel) =>
        $"{info.ItemGame ?? ""}\u0000{info.ItemId}";

    private static Brush BrushFromItem(ItemInfo info)
    {
        if (Application.Current is null)
            return BrushFromItemLegacy(info);

        if (info.Flags.HasFlag(ItemFlags.Trap)
            && Application.Current.TryFindResource("ArchipelagoItemTrapBrush") is Brush trap)
            return trap;

        if (info.Flags.HasFlag(ItemFlags.Advancement)
            && Application.Current.TryFindResource("ArchipelagoItemMajorBrush") is Brush major)
            return major;

        if (info.Flags.HasFlag(ItemFlags.NeverExclude)
            && Application.Current.TryFindResource("ArchipelagoItemUsefulBrush") is Brush useful)
            return useful;

        if (Application.Current.TryFindResource("ArchipelagoItemFillerBrush") is Brush filler)
            return filler;

        return BrushFromItemLegacy(info);
    }

    private static Brush BrushFromItemLegacy(ItemInfo info)
    {
        PaletteColor? palette = ColorUtils.GetColor(info);
        Archipelago.MultiClient.Net.Models.Color ap = BuiltInPalettes.Dark[palette ?? default];
        return new SolidColorBrush(MediaColor.FromRgb(ap.R, ap.G, ap.B));
    }

    private bool CanLaunch() =>
        !string.IsNullOrWhiteSpace(LaunchTarget?.Trim());

    private void Launch()
    {
        string path = LaunchTarget.Trim();
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                Application.Current.MainWindow,
                $"Could not start \"{path}\":\n{ex.Message}",
                "Launch failed",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    public void UpdateHintWarningForInput(string? raw)
    {
        if (_session is null)
        {
            HintWarning = "";
            return;
        }

        string token = NormalizeHintToken(raw ?? "");
        if (token.Length == 0)
        {
            HintWarning = "";
            return;
        }

        HintWarning = IsHintRedundant(token)
            ? "That matches an item already in this slot's inventory; a hint is probably redundant."
            : "";
    }

    private bool IsHintRedundant(string token)
    {
        if (token.Length == 0)
            return false;

        if (_collectedNormalized.Contains(token))
            return true;

        if (token.Length < SubstringRedundancyMinChars)
            return false;

        foreach (string hay in _collectedSubstringHaystacks)
        {
            if (hay.Contains(token, StringComparison.Ordinal) || token.Contains(hay, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private void SendHint()
    {
        if (_session is null)
            return;

        string text = HintText.Trim();
        if (text.Length == 0)
            return;

        string token = NormalizeHintToken(text);
        if (IsHintRedundant(token))
            return;

        if (HintWarning.Length > 0)
            return;

        try
        {
            _session.Say("!hint " + text);
            HintText = "";
            RefreshHintPointsDisplay();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                Application.Current.MainWindow,
                ex.Message,
                "Hint failed",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private static string NormalizeHintToken(string s) =>
        s.Trim().ToLowerInvariant();

    private void AddGoal()
    {
        Profile.GoalLines.Add(new SlotGoalLine { Text = "New goal" });
        _ = SafePersistAsync();
    }

    public async Task RemoveGoalAsync(SlotGoalLine line)
    {
        Profile.GoalLines.Remove(line);
        await SafePersistAsync().ConfigureAwait(false);
    }

    public async Task OnGoalEditedAsync()
    {
        await SafePersistAsync().ConfigureAwait(false);
    }

    private async Task SafePersistAsync()
    {
        try
        {
            await _persistSessionAsync().ConfigureAwait(false);
        }
        catch
        {
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_locationBkGraceTimer is not null)
        {
            _locationBkGraceTimer.Stop();
            _locationBkGraceTimer = null;
        }

        if (_hintPointsPollTimer is not null)
        {
            _hintPointsPollTimer.Stop();
            _hintPointsPollTimer = null;
        }

        if (_session is null)
            return;

        _session.Items.ItemReceived -= OnItemReceived;
        _session.Locations.CheckedLocationsUpdated -= OnCheckedLocationsUpdated;
        _session = null;
        CommandManager.InvalidateRequerySuggested();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private void SetField(ref string field, string value, [CallerMemberName] string? propertyName = null)
    {
        if (field == value)
            return;

        field = value;
        OnPropertyChanged(propertyName);
    }
}

public sealed class InventoryRowViewModel : INotifyPropertyChanged
{
    private int _count = 1;
    private string _displayText;

    public InventoryRowViewModel(string key, string label, Brush foreground, bool isProgression)
    {
        Key = key;
        Label = label;
        _displayText = label;
        Foreground = foreground;
        IsProgression = isProgression;
    }

    public string Key { get; }

    public string Label { get; }

    public bool IsProgression { get; }

    public Brush Foreground { get; }

    public string DisplayText
    {
        get => _displayText;
        private set => SetField(ref _displayText, value);
    }

    public void IncrementCount()
    {
        _count++;
        DisplayText = _count <= 1 ? Label : $"{Label} x{_count}";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private void SetField(ref string field, string value, [CallerMemberName] string? propertyName = null)
    {
        if (field == value)
            return;

        field = value;
        OnPropertyChanged(propertyName);
    }
}
