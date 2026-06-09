using System.Windows;
using System.Windows.Controls;
using ArchipelagoDashboard.Models;
using ArchipelagoDashboard.ViewModels;

namespace ArchipelagoDashboard.Controls;

public partial class SlotPanel : UserControl
{
    public SlotPanel()
    {
        InitializeComponent();
    }

    private async void LaunchTarget_LostFocus(object sender, RoutedEventArgs e)
    {
        if (DataContext is SlotPanelViewModel vm)
            await vm.PersistLaunchTargetAsync().ConfigureAwait(true);
    }

    private async void GoalLine_Changed(object sender, RoutedEventArgs e)
    {
        if (DataContext is SlotPanelViewModel vm)
            await vm.OnGoalEditedAsync().ConfigureAwait(true);
    }

    private async void GoalLine_LostFocus(object sender, RoutedEventArgs e)
    {
        if (DataContext is SlotPanelViewModel vm)
            await vm.OnGoalEditedAsync().ConfigureAwait(true);
    }

    private async void RemoveGoal_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not SlotGoalLine line)
            return;

        if (DataContext is SlotPanelViewModel vm)
            await vm.RemoveGoalAsync(line).ConfigureAwait(true);
    }
}
