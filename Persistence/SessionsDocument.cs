using ArchipelagoDashboard.Models;
using Newtonsoft.Json;

namespace ArchipelagoDashboard.Persistence;

public sealed class SessionsDocument
{
    [JsonProperty("schemaVersion")]
    public int SchemaVersion { get; set; } = SessionsSchema.CurrentVersion;

    [JsonProperty("sessions")]
    public List<SavedMultiworldSession> Sessions { get; set; } = new();
}
