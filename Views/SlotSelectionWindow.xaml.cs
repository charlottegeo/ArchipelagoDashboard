using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using ArchipelagoDashboard.Models;
using ArchipelagoDashboard.Services;

namespace ArchipelagoDashboard.Views;

public partial class SlotSelectionWindow : Window
{
    private readonly SavedMultiworldSession _session;
    private readonly string _host;
    private readonly int _port;
    private readonly IConnectionManager _connections;

    public ObservableCollection<SlotPickRow> Rows { get; } = new();

    public SlotSelectionWindow(
        SavedMultiworldSession session,
        string host,
        int port,
        IConnectionManager connections)
    {
        _session = session;
        _host = host;
        _port = port;
        _connections = connections;
        InitializeComponent();
        SlotsList.ItemsSource = Rows;

        var probe = _session.Slots.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s.GameName)
                                                        && !string.IsNullOrWhiteSpace(s.SlotName));
        if (probe is not null)
        {
            ProbeGameBox.Text = probe.GameName;
            ProbeSlotNameBox.Text = probe.SlotName;
            if (!string.IsNullOrEmpty(probe.Password))
                ProbePasswordBox.Password = probe.Password!;
        }
    }

    private async void FetchSlots_Click(object sender, RoutedEventArgs e)
    {
        var game = ProbeGameBox.Text.Trim();
        var name = ProbeSlotNameBox.Text.Trim();
        if (string.IsNullOrEmpty(game) || string.IsNullOrEmpty(name))
        {
            StatusText.Text = "Enter game and slot name for the probe login.";
            return;
        }

        StatusText.Text = "Fetching…";
        FetchSlotsButtonDisable(sender, disabled: true);

        try
        {
            var result = await _connections
                .ProbeSlotsAsync(_host, _port, game, name, ProbePasswordBox.Password)
                .ConfigureAwait(true);

            if (!result.Ok)
            {
                StatusText.Text = result.ErrorMessage ?? "Probe failed.";
                return;
            }

            Rows.Clear();
            foreach (var slot in result.Slots)
            {
                var existing = _session.Slots.FirstOrDefault(p =>
                    p.Team == slot.Team && p.SlotId == slot.Slot);

                Rows.Add(new SlotPickRow(slot, existing)
                {
                    IsSelected = existing is not null,
                    Password = existing?.Password ?? "",
                });
            }

            StatusText.Text = Rows.Count == 0
                ? "No player slots returned (empty room?)."
                : $"Found {Rows.Count} slot(s).";
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
        }
        finally
        {
            FetchSlotsButtonDisable(sender, disabled: false);
        }
    }

    private static void FetchSlotsButtonDisable(object sender, bool disabled)
    {
        if (sender is System.Windows.Controls.Button b)
            b.IsEnabled = !disabled;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var chosen = Rows.Where(r => r.IsSelected).ToList();
        if (chosen.Count == 0)
        {
            StatusText.Text = "Select at least one slot, or cancel.";
            return;
        }

        var profiles = new List<SlotProfile>();
        foreach (var row in chosen)
        {
            profiles.Add(new SlotProfile
            {
                Team = row.Slot.Team,
                SlotId = row.Slot.Slot,
                SlotName = row.Slot.SlotName,
                GameName = row.Slot.GameName,
                Password = string.IsNullOrEmpty(row.Password) ? null : row.Password,
                ExecutablePathOrUrl = row.ExistingProfile?.ExecutablePathOrUrl ?? "",
            });
        }

        _session.Slots = profiles;
        DialogResult = true;
        Close();
    }

    public sealed class SlotPickRow : INotifyPropertyChanged
    {
        public DiscoveredRoomSlot Slot { get; }
        public SlotProfile? ExistingProfile { get; }

        private bool _isSelected;
        private string _password = "";

        public SlotPickRow(DiscoveredRoomSlot slot, SlotProfile? existingProfile)
        {
            Slot = slot;
            ExistingProfile = existingProfile;
        }

        public string Summary =>
            $"{Slot.GameName} — {Slot.SlotName} (team {Slot.Team}, slot {Slot.Slot})";

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value)
                    return;
                _isSelected = value;
                OnPropertyChanged();
            }
        }

        public string Password
        {
            get => _password;
            set
            {
                if (_password == value)
                    return;
                _password = value;
                OnPropertyChanged();
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
