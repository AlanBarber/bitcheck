using System.IO.Hashing;
using BitCheck.Database;

namespace BitCheck.Application;

/// <summary>Verifies every legacy entry before replacing a database with XXH3 hashes.</summary>
internal sealed class HashMigration(CancellationToken cancellationToken)
{
    public int Run(string root, bool recursive, bool singleDatabase)
    {
        var failed = false;
        var found = false;

        void Visit(string directory)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = Path.Combine(directory, BitCheckConstants.DatabaseFileName);
            if (File.Exists(path))
            {
                found = true;
                if (!MigrateDatabase(path))
                    failed = true;
            }
            else if (!recursive || singleDatabase)
            {
                Console.WriteLine($"[ERROR] Database not found: {path}");
                failed = true;
            }

            if (!recursive || singleDatabase) return;
            try
            {
                foreach (var child in FileSystemUtilities.GetEligibleDirectories(directory))
                {
                    if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0)
                    {
                        Console.WriteLine($"[SKIP] Symbolic-link directory: {child}");
                        continue;
                    }
                    Visit(child);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.WriteLine($"[ERROR] Cannot enumerate {directory}: {ex.Message}");
                failed = true;
            }
        }

        Visit(Path.GetFullPath(root));
        if (!found && !failed)
        {
            Console.WriteLine("[ERROR] No databases found.");
            failed = true;
        }
        return failed ? 1 : 0;
    }

    private bool MigrateDatabase(string path)
    {
        Console.WriteLine($"Database: {path}");
        try
        {
            using var database = new DatabaseService(path, createIfMissing: false);
            if (database.FormatVersion == 2)
            {
                Console.WriteLine("[SKIP] Already uses XXH3-64.");
                return true;
            }

            var root = Path.GetDirectoryName(path)!;
            var migrated = new List<FileEntry>();
            var failed = false;
            // Stage every converted entry; none are written unless all entries verify.
            foreach (var entry in database.GetAllEntries())
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var filePath = ResolveSafePath(root, entry.FileName);
                    var (legacyHash, newHash, sizeBytes) = HashStableFile(filePath);
                    if (!string.Equals(entry.Hash, legacyHash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("XXHash64 does not match the stored baseline.");

                    var now = DateTime.UtcNow;
                    migrated.Add(new FileEntry
                    {
                        FileName = entry.FileName,
                        Hash = newHash,
                        SizeBytes = sizeBytes,
                        HashDate = now,
                        LastCheckDate = now,
                        LastModified = entry.LastModified,
                        CreatedDate = entry.CreatedDate
                    });
                    Console.WriteLine($"[VERIFIED] {entry.FileName}");
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    Console.WriteLine($"[ERROR] {entry.FileName}: {ex.Message}");
                    failed = true;
                }
            }

            if (failed)
            {
                Console.WriteLine("[BLOCKED] Resolve all errors manually before retrying; database unchanged.");
                return false;
            }
            cancellationToken.ThrowIfCancellationRequested();
            database.Migrate(migrated);
            Console.WriteLine($"[MIGRATED] {path} (backup: {path}.v1.bak)");
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.WriteLine($"[ERROR] {path}: {ex.Message}");
            return false;
        }
    }

    // Reject links and traversal rather than following a database entry outside its root.
    private static string ResolveSafePath(string root, string key)
    {
        if (Path.IsPathRooted(key))
            throw new InvalidDataException("Absolute paths are not allowed.");
        var parts = key.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Any(part => part is "." or ".."))
            throw new InvalidDataException("Invalid relative path.");

        var current = root;
        foreach (var part in parts)
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Symbolic links are not supported during migration.");
        }
        return current;
    }

    private (string Legacy, string New, long SizeBytes) HashStableFile(string path)
    {
        var before = new FileInfo(path);
        var length = before.Length;
        var modified = before.LastWriteTimeUtc;
        var created = before.CreationTimeUtc;
        var oldHasher = new XxHash64();
        var newHasher = new XxHash3();
        long totalBytes = 0;
        // Feed both algorithms the same bytes from one read of the file.
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var buffer = new byte[81920];
            int count;
            while ((count = stream.Read(buffer, 0, buffer.Length)) != 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                oldHasher.Append(buffer.AsSpan(0, count));
                newHasher.Append(buffer.AsSpan(0, count));
                totalBytes += count;
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        var after = new FileInfo(path);
        if (!after.Exists || after.Length != length || after.LastWriteTimeUtc != modified || after.CreationTimeUtc != created)
            throw new IOException("File changed while it was being read.");
        return (Convert.ToHexString(oldHasher.GetCurrentHash()), Convert.ToHexString(newHasher.GetCurrentHash()), totalBytes);
    }
}
