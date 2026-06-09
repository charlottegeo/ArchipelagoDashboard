using System.Globalization;
using System.Windows;
using ArchipelagoDashboard.Models;
using ArchipelagoDashboard.Services;

namespace ArchipelagoDashboard.Views;

public partial class SessionEditorWindow : Window
{
    private readonly SavedMultiworldSession _session;

    public SessionEditorWindow(SavedMultiworldSession session, bool isNew)
    {
        _session = session;
        InitializeComponent();
        HeadingText.Text = isNew ? "Add session" : "Edit session";
        DisplayNameBox.Text = session.DisplayName;
        RoomUrlBox.Text = session.RoomPageUrl;
        ManualPortBox.Text = session.ManualWebSocketPort?.ToString(CultureInfo.InvariantCulture) ?? "";
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var url = RoomUrlBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(url))
        {
            MessageBox.Show(this, "Room page URL is required.", "Session", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (RoomUrlResolver.TryNormalizeRoomPageUrl(url) is null)
        {
            MessageBox.Show(
                this,
                "Room page URL must be a valid http(s) address.",
                "Session",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var portText = ManualPortBox.Text.Trim();
        int? manualPort = null;
        if (!string.IsNullOrEmpty(portText))
        {
            if (!int.TryParse(portText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p)
                || p is < 1 or > 65535)
            {
                MessageBox.Show(
                    this,
                    "Manual port must be a number between 1 and 65535, or left blank.",
                    "Session",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            manualPort = p;
        }

        _session.DisplayName = string.IsNullOrWhiteSpace(DisplayNameBox.Text)
            ? DeriveDisplayName(url)
            : DisplayNameBox.Text.Trim();
        _session.RoomPageUrl = RoomUrlResolver.TryNormalizeRoomPageUrl(url) ?? url.Trim();
        _session.ManualWebSocketPort = manualPort;

        DialogResult = true;
        Close();
    }

    private static string DeriveDisplayName(string url)
    {
        if (!Uri.TryCreate(RoomUrlResolver.TryNormalizeRoomPageUrl(url) ?? url, UriKind.Absolute, out var uri))
            return "Session";

        var last = uri.Segments.LastOrDefault(s => !string.IsNullOrWhiteSpace(s))?.TrimEnd('/');
        return string.IsNullOrEmpty(last) ? uri.Host : last;
    }
}
