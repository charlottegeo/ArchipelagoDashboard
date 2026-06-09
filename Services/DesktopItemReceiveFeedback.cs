using System.Windows;
using MaterialDesignThemes.Wpf;
using Microsoft.Toolkit.Uwp.Notifications;

namespace ArchipelagoDashboard.Services;

public sealed class DesktopItemReceiveFeedback : IItemReceiveFeedback
{
    private readonly SnackbarMessageQueue? _snackbarQueue;

    public DesktopItemReceiveFeedback(SnackbarMessageQueue? snackbarQueue) =>
        _snackbarQueue = snackbarQueue;

    public void OnItemReceived(string slotDisplayName, string itemDisplayName, bool isProgression)
    {
        if (Application.Current?.Dispatcher is null)
            return;

        Application.Current.Dispatcher.Invoke(() =>
        {
            PlaySound(isProgression);
            ShowSnackbar(slotDisplayName, itemDisplayName, isProgression);
            TryShowToast(slotDisplayName, itemDisplayName, isProgression);
        });
    }

    private static void PlaySound(bool isProgression)
    {
        try
        {
            if (isProgression)
                System.Media.SystemSounds.Hand.Play();
            else
                System.Media.SystemSounds.Asterisk.Play();
        }
        catch
        {
        }
    }

    private void ShowSnackbar(string slotDisplayName, string itemDisplayName, bool isProgression)
    {
        if (_snackbarQueue is null)
            return;

        string message = isProgression
            ? $"★ Progression — {slotDisplayName}: {itemDisplayName}"
            : $"{slotDisplayName}: {itemDisplayName}";

        try
        {
            _snackbarQueue.Enqueue(message);
        }
        catch
        {
        }
    }

    private static void TryShowToast(string slotDisplayName, string itemDisplayName, bool isProgression)
    {
        try
        {
            new ToastContentBuilder()
                .AddText(isProgression ? "Archipelago — progression item" : "Archipelago — item received")
                .AddText(slotDisplayName)
                .AddText(itemDisplayName)
                .Show();
        }
        catch
        {
        }
    }
}
