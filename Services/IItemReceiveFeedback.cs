namespace ArchipelagoDashboard.Services;

public interface IItemReceiveFeedback
{
    void OnItemReceived(string slotDisplayName, string itemDisplayName, bool isProgression);
}
