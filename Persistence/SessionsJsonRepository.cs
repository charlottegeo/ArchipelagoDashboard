using System.Collections.ObjectModel;
using System.IO;
using ArchipelagoDashboard.Models;
using Newtonsoft.Json;

namespace ArchipelagoDashboard.Persistence;

public sealed class SessionsJsonRepository
{
    private const string DefaultFolderName = "ArchipelagoDashboard";
    private const string DefaultFileName = "sessions.json";

    private static readonly JsonSerializerSettings SerializerSettings = new()
    {
        Formatting = Formatting.Indented,
        NullValueHandling = NullValueHandling.Ignore,
        DefaultValueHandling = DefaultValueHandling.Ignore
    };

    private readonly string _filePath;
    private readonly SemaphoreSlim _ioLock = new(1, 1);

    public SessionsJsonRepository(string? filePath = null)
    {
        _filePath = filePath ?? GetDefaultFilePath();
    }

    public static string GetDefaultFilePath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            DefaultFolderName,
            DefaultFileName);

    public static string GetDefaultDirectoryPath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            DefaultFolderName);

    public string FilePath => _filePath;

    public async Task<IReadOnlyList<SavedMultiworldSession>> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_filePath))
                return ReadOnlyCollection<SavedMultiworldSession>.Empty;

            var json = await File.ReadAllTextAsync(_filePath, cancellationToken).ConfigureAwait(false);
            var document = JsonConvert.DeserializeObject<SessionsDocument>(json, SerializerSettings)
                           ?? new SessionsDocument();

            SessionsDocumentMigrator.MigrateToCurrent(document);
            return document.Sessions;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public IReadOnlyList<SavedMultiworldSession> Load()
    {
        return LoadAsync().GetAwaiter().GetResult();
    }

    public async Task SaveAsync(IReadOnlyList<SavedMultiworldSession> sessions, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessions);

        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var document = new SessionsDocument
            {
                SchemaVersion = SessionsSchema.CurrentVersion,
                Sessions = sessions.ToList()
            };

            var json = JsonConvert.SerializeObject(document, SerializerSettings);
            await WriteAllTextAtomicAsync(_filePath, json, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public void Save(IReadOnlyList<SavedMultiworldSession> sessions) =>
        SaveAsync(sessions).GetAwaiter().GetResult();

    private static async Task WriteAllTextAtomicAsync(string path, string contents, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(path);
        var fileName = Path.GetFileName(path);
        if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(fileName))
            throw new ArgumentException("Path must include a directory and file name.", nameof(path));

        var tempPath = Path.Combine(directory, $".{fileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllTextAsync(tempPath, contents, cancellationToken).ConfigureAwait(false);
            if (File.Exists(path))
                File.Replace(tempPath, path, destinationBackupFileName: null, ignoreMetadataErrors: true);
            else
                File.Move(tempPath, path);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
