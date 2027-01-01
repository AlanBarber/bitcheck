using System.Text;
using System.Text.Json;

namespace BitCheck.Database;

/// <summary>JSON-backed database coordinated by an exclusive cross-process lock.</summary>
public sealed class DatabaseService : IDatabaseService
{
    private readonly string _path;
    private readonly FileStream _lockStream;
    private readonly object _sync = new();
    private Dictionary<string, FileEntry>? _cache;
    private bool _dirty;
    private bool _disposed;
    private bool _flushFailed;
    private string _algorithm = HashAlgorithms.XxHash3;
    private int _version = 2;

    public DatabaseService(string databaseFileName, bool createIfMissing = true)
    {
        _path = Path.GetFullPath(databaseFileName);
        _lockStream = new FileStream(_path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            if (!File.Exists(_path))
            {
                if (!createIfMissing)
                    throw new FileNotFoundException("Database not found.", _path);
                var json = Serialize(new List<FileEntry>(), 2);
                using var stream = new FileStream(_path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                using var writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true);
                writer.Write(json);
                writer.Flush();
                stream.Flush(true);
            }
            var attributes = File.GetAttributes(_path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"Database cannot be a symbolic link: '{_path}'.");
            if (OperatingSystem.IsWindows())
                File.SetAttributes(_path, attributes | FileAttributes.Hidden);
            EnsureLoaded();
        }
        catch
        {
            _lockStream.Dispose();
            throw;
        }
    }

    public string HashAlgorithm { get { lock (_sync) { EnsureLoaded(); return _algorithm; } } }
    public int FormatVersion { get { lock (_sync) { EnsureLoaded(); return _version; } } }

    public FileEntry GetFileEntry(string filename)
    {
        lock (_sync)
        {
            EnsureLoaded();
            return _cache!.TryGetValue(filename, out var entry) ? entry : null!;
        }
    }

    public IEnumerable<FileEntry> GetAllEntries()
    {
        lock (_sync)
        {
            EnsureLoaded();
            return _cache!.Values.ToList();
        }
    }

    public FileEntry InsertFileEntry(FileEntry fileEntry)
    {
        lock (_sync)
        {
            ArgumentException.ThrowIfNullOrEmpty(fileEntry.FileName);
            EnsureLoaded();
            if (!_cache!.TryAdd(fileEntry.FileName, fileEntry))
                throw new InvalidOperationException($"File entry with filename '{fileEntry.FileName}' already exists.");
            _dirty = true;
            return fileEntry;
        }
    }

    public FileEntry UpdateFileEntry(FileEntry fileEntry)
    {
        lock (_sync)
        {
            ArgumentException.ThrowIfNullOrEmpty(fileEntry.FileName);
            EnsureLoaded();
            if (!_cache!.ContainsKey(fileEntry.FileName))
                throw new InvalidOperationException($"File entry with filename '{fileEntry.FileName}' not found.");
            _cache[fileEntry.FileName] = fileEntry;
            _dirty = true;
            return fileEntry;
        }
    }

    public FileEntry DeleteFileEntry(string filename)
    {
        lock (_sync)
        {
            EnsureLoaded();
            if (_cache!.Remove(filename, out var entry))
                _dirty = true;
            return entry!;
        }
    }

    private static void ValidateObject(JsonElement element, string[] allowed, string[] required)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Expected a JSON object.");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!names.Add(property.Name) || !allowed.Contains(property.Name, StringComparer.Ordinal))
                throw new InvalidDataException($"Duplicate or unsupported property '{property.Name}'.");
        }
        if (required.Any(name => !names.Contains(name)))
            throw new InvalidDataException("A required database property is missing.");
    }

    private static (int Version, List<FileEntry> Entries) Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        JsonElement entriesElement;
        int version;
        if (root.ValueKind == JsonValueKind.Array)
        {
            version = 1;
            entriesElement = root;
        }
        else
        {
            ValidateObject(root, ["FormatVersion", "HashAlgorithm", "Entries"],
                ["FormatVersion", "HashAlgorithm", "Entries"]);
            if (!root.GetProperty("FormatVersion").TryGetInt32(out version) || version != 2 ||
                root.GetProperty("HashAlgorithm").GetString() != HashAlgorithms.XxHash3)
                throw new InvalidDataException("Unsupported database format or hash algorithm.");
            entriesElement = root.GetProperty("Entries");
        }
        if (entriesElement.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Database entries must be an array.");
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in entriesElement.EnumerateArray())
        {
            ValidateObject(element,
                ["FileName", "Hash", "SizeBytes", "HashDate", "LastCheckDate", "LastModified", "CreatedDate"],
                ["FileName", "Hash"]);
            var name = element.GetProperty("FileName").GetString();
            var hash = element.GetProperty("Hash").GetString();
            if (string.IsNullOrEmpty(name) || hash is not { Length: 16 } ||
                !hash.All(Uri.IsHexDigit) || !keys.Add(name))
                throw new InvalidDataException("Database contains an invalid or duplicate entry.");
            if (element.TryGetProperty("SizeBytes", out var size) &&
                (size.ValueKind != JsonValueKind.Number || !size.TryGetInt64(out var bytes) || bytes < 0))
                throw new InvalidDataException($"Database contains an invalid size for '{name}'.");
        }
        var entries = JsonSerializer.Deserialize(entriesElement, FileEntryJsonContext.Default.ListFileEntry)
            ?? throw new InvalidDataException("Database entries are invalid.");
        return (version, entries);
    }

    private void EnsureLoaded()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_flushFailed)
            throw new InvalidOperationException("The database cannot be used after a failed write; reopen it.");
        if (_cache != null) return;
        try
        {
            var (version, entries) = Parse(File.ReadAllText(_path));
            _version = version;
            _algorithm = version == 1 ? HashAlgorithms.XxHash64 : HashAlgorithms.XxHash3;
            _cache = entries.ToDictionary(entry => entry.FileName, StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException($"Cannot load database '{_path}': {ex.Message}", ex);
        }
    }

    private static string Serialize(List<FileEntry> entries, int version) =>
        version == 1
            ? JsonSerializer.Serialize(entries, FileEntryJsonContext.Default.ListFileEntry)
            : JsonSerializer.Serialize(new DatabaseDocument
            {
                FormatVersion = 2, HashAlgorithm = HashAlgorithms.XxHash3, Entries = entries
            }, FileEntryJsonContext.Default.DatabaseDocument);

    private static FileStream CreatePrivateFile(string path)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None
        };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return new FileStream(path, options);
    }

    private void WriteAtomically(string json)
    {
        // Stage, flush and validate a complete replacement before changing the database.
        var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = CreatePrivateFile(temp))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true))
            {
                writer.Write(json);
                writer.Flush();
                stream.Flush(true);
            }
            _ = Parse(File.ReadAllText(temp));
            if (OperatingSystem.IsWindows())
                File.SetAttributes(temp, File.GetAttributes(_path));
            else
                File.SetUnixFileMode(temp, File.GetUnixFileMode(_path));
            File.Move(temp, _path, true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    public void Flush()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_flushFailed)
                throw new InvalidOperationException("The database cannot be used after a failed write; reopen it.");
            if (!_dirty || _cache == null) return;
            try
            {
                WriteAtomically(Serialize(_cache.Values.ToList(), _version));
            }
            catch
            {
                // A failed explicit flush must not be retried implicitly by Dispose.
                _flushFailed = true;
                throw;
            }
            _dirty = false;
        }
    }

    internal void Migrate(List<FileEntry> entries)
    {
        lock (_sync)
        {
            EnsureLoaded();
            if (_version != 1 || _dirty)
                throw new InvalidOperationException("Only a clean legacy database can be migrated.");
            var backup = _path + ".v1.bak";
            using (var source = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var target = CreatePrivateFile(backup))
            {
                try
                {
                    source.CopyTo(target);
                    target.Flush(true);
                    if (!OperatingSystem.IsWindows())
                        File.SetUnixFileMode(backup, File.GetUnixFileMode(_path));
                }
                catch
                {
                    target.Dispose();
                    File.Delete(backup);
                    throw;
                }
            }
            WriteAtomically(Serialize(entries, 2));
            _cache = entries.ToDictionary(entry => entry.FileName, StringComparer.Ordinal);
            _version = 2;
            _algorithm = HashAlgorithms.XxHash3;
        }
    }

    public void InvalidateCache()
    {
        lock (_sync)
        {
            Flush();
            _cache = null;
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            try { if (!_flushFailed) Flush(); }
            finally { _disposed = true; _lockStream.Dispose(); }
        }
    }
}
