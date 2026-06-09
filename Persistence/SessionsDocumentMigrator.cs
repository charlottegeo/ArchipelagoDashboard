using System.Collections.ObjectModel;
using System.IO;
using ArchipelagoDashboard.Models;

namespace ArchipelagoDashboard.Persistence;

public static class SessionsDocumentMigrator
{
    public static SessionsDocument MigrateToCurrent(SessionsDocument document)
    {
        if (document.SchemaVersion < 0)
            document.SchemaVersion = 0;

        if (document.SchemaVersion > SessionsSchema.CurrentVersion)
            throw new InvalidDataException(
                $"Sessions file schemaVersion {document.SchemaVersion} is newer than this app supports ({SessionsSchema.CurrentVersion}).");

        while (document.SchemaVersion < SessionsSchema.CurrentVersion)
        {
            document = document.SchemaVersion switch
            {
                0 => Migrate0To1(document),
                1 => Migrate1To2(document),
                _ => throw new InvalidDataException($"Unhandled sessions schema migration from version {document.SchemaVersion}.")
            };
        }

        EnsureGoalLinesPresent(document);

        return document;
    }

    private static void EnsureGoalLinesPresent(SessionsDocument document)
    {
        foreach (SavedMultiworldSession session in document.Sessions ?? [])
        {
            foreach (SlotProfile slot in session.Slots ?? [])
                slot.GoalLines ??= new ObservableCollection<SlotGoalLine>();
        }
    }

    private static SessionsDocument Migrate0To1(SessionsDocument document)
    {
        document.SchemaVersion = 1;
        document.Sessions ??= new();
        return document;
    }

    private static SessionsDocument Migrate1To2(SessionsDocument document)
    {
        document.SchemaVersion = 2;
        foreach (SavedMultiworldSession session in document.Sessions ?? [])
        {
            foreach (SlotProfile slot in session.Slots ?? [])
                slot.GoalLines ??= new ObservableCollection<SlotGoalLine>();
        }

        return document;
    }
}
