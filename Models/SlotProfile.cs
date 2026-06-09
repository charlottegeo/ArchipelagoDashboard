using System.Collections.ObjectModel;
using ArchipelagoDashboard.Persistence;
using Newtonsoft.Json;

namespace ArchipelagoDashboard.Models;

public sealed class SlotProfile
{
    public int Team { get; set; }

    public int SlotId { get; set; }

    public string SlotName { get; set; } = "";

    public string GameName { get; set; } = "";

    public string ExecutablePathOrUrl { get; set; } = "";

    [JsonConverter(typeof(DpapiPersistedStringConverter))]
    public string? Password { get; set; }

    public ObservableCollection<SlotGoalLine> GoalLines { get; set; } = new();
}
