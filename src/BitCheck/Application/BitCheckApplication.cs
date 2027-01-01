using System.IO.Hashing;
using System.Globalization;
using BitCheck.Database;

namespace BitCheck.Application
{
    /// <summary>
    /// Main application class that coordinates the BitCheck process.
    /// </summary>
    public class BitCheckApplication
    {
        private readonly AppOptions _options;
        private readonly ProcessingStats _stats = new();
        private readonly CancellationTokenSource _cts = new();
        private string? _lastPrintedDirectory;
        private readonly IgnoreRuleSet _baseIgnoreRules;

        /// <summary>
        /// Initializes a new instance of the BitCheckApplication class.
        /// </summary>
        /// <param name="options">Application options.</param>
        public BitCheckApplication(AppOptions options)
        {
            _options = options;
            _baseIgnoreRules = IgnoreRuleSet.Parse(options.IgnorePatterns);
        }

        /// <summary>
        /// Runs the BitCheck application.
        /// </summary>
        /// <returns>Exit code: 0 for success, non-zero for errors.</returns>
        public int Run()
        {
            Console.CancelKeyPress += OnCancelKeyPress;
            var startTime = DateTime.UtcNow;
            try
            {
                if (!ValidateOperations())
                {
                    return 1;
                }
                WriteHeader();

                if (_options.UpgradeDatabase)
                {
                    return new HashMigration(_cts.Token).Run(Directory.GetCurrentDirectory(), _options.Recursive, _options.SingleDatabase);
                }

                // Handle list mode (no file, shows all tracked files)
                if (_options.List)
                {
                    ListTrackedFiles();
                    return 0;
                }

                if (!string.IsNullOrEmpty(_options.File))
                {
                    ProcessSingleFile(_options.File);
                }
                else
                {
                    ProcessFullDirectory(".");
                }

                WriteSummary(DateTime.UtcNow - startTime);
                
                // Return non-zero if there were unresolved mismatches or missing files
                // If update mode is on and mismatches were fixed, that's success
                bool hasUnresolvedMismatches = _stats.FilesMismatched > 0 && !_options.Update;
                bool hasUnresolvedMissingFiles = _stats.FilesMissing > 0 && _stats.FilesRemoved == 0;
                
                if (hasUnresolvedMismatches || hasUnresolvedMissingFiles)
                {
                    return 1;
                }
                
                return 0;
            }
            catch (OperationCanceledException)
            {
                // Expected when user cancels - show summary with partial results
                WriteSummary(DateTime.UtcNow - startTime);
                return 1;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error: {ex.Message}");
                return 1;
            }
            finally
            {
                Console.CancelKeyPress -= OnCancelKeyPress;
                _cts.Dispose();
            }
        }

        /// <summary>
        /// Handles the Ctrl+C key press event.
        /// </summary>
        private void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs e)
        {
            e.Cancel = true; // Prevent immediate termination
            _cts.Cancel();
            Console.WriteLine();
            Console.WriteLine("Cancellation requested. Finishing current operation...");
        }

        /// <summary>
        /// Validates the specified operations are valid.
        /// </summary>
        /// <returns>True if at least one operation is specified, false otherwise.</returns>
        private bool ValidateOperations()
        {
            if (_options.UpgradeDatabase)
            {
                if (_options.Add || _options.Update || _options.Check || _options.Delete || _options.Info ||
                    _options.List || _options.File != null || _options.Strict || _options.Timestamps ||
                    _options.IgnorePatterns.Count != 0)
                {
                    Console.WriteLine("Error: --upgrade-db cannot be combined with file operations, filters, --strict, or --timestamps.");
                    return false;
                }
                return true;
            }
            // --delete is only valid with --file
            if (_options.Delete && string.IsNullOrEmpty(_options.File))
            {
                Console.WriteLine("Error: --delete can only be used with --file.");
                Console.WriteLine("Use --help for usage information.");
                return false;
            }

            // --info is only valid with --file
            if (_options.Info && string.IsNullOrEmpty(_options.File))
            {
                Console.WriteLine("Error: --info can only be used with --file.");
                Console.WriteLine("Use --help for usage information.");
                return false;
            }

            // --delete cannot be combined with other operations
            if (_options.Delete && (_options.Add || _options.Update || _options.Check || _options.Info || _options.List))
            {
                Console.WriteLine("Error: --delete cannot be combined with other operations.");
                Console.WriteLine("Use --help for usage information.");
                return false;
            }

            // --info cannot be combined with other operations
            if (_options.Info && (_options.Add || _options.Update || _options.Check || _options.Delete || _options.List))
            {
                Console.WriteLine("Error: --info cannot be combined with other operations.");
                Console.WriteLine("Use --help for usage information.");
                return false;
            }

            // --list cannot be combined with other operations
            if (_options.List && (_options.Add || _options.Update || _options.Check || _options.Delete || _options.Info))
            {
                Console.WriteLine("Error: --list cannot be combined with other operations.");
                Console.WriteLine("Use --help for usage information.");
                return false;
            }

            // --list cannot be used with --file
            if (_options.List && !string.IsNullOrEmpty(_options.File))
            {
                Console.WriteLine("Error: --list cannot be used with --file.");
                Console.WriteLine("Use --help for usage information.");
                return false;
            }

            // --recursive is not valid with --file
            if (!string.IsNullOrEmpty(_options.File) && _options.Recursive)
            {
                Console.WriteLine("Error: --recursive cannot be used with --file.");
                Console.WriteLine("Use --help for usage information.");
                return false;
            }

            // In delete, info, or list mode, no other operation is needed
            if (_options.Delete || _options.Info || _options.List)
            {
                return true;
            }

            if (_options.Add || _options.Update || _options.Check)
            {
                return true;
            }

            Console.WriteLine("Error: At least one operation (--add, --update, --check, --delete, --info, or --list) must be specified.");
            Console.WriteLine("Use --help for usage information.");
            return false;
        }

        /// <summary>
        /// Writes the header information to the console.
        /// </summary>
        private void WriteHeader()
        {
            Console.WriteLine("BitCheck - Data Integrity Monitor");
            Console.WriteLine($"Mode: {BuildModeDescription()}");
            if (!string.IsNullOrEmpty(_options.File))
            {
                Console.WriteLine($"Single File: {_options.File}");
            }
            else
            {
                Console.WriteLine($"Recursive: {_options.Recursive}");
            }
            if (_options.SingleDatabase)
            {
                Console.WriteLine("Single Database: True");
            }

            Console.WriteLine();
        }

        /// <summary>
        /// Builds a description of the current mode based on the specified operations.
        /// </summary>
        /// <returns>A string representing the mode description.</returns>
        private string BuildModeDescription()
        {
            var modes = new List<string>(6);
            if (_options.Add) modes.Add("Add");
            if (_options.Update) modes.Add("Update");
            if (_options.Check) modes.Add("Check");
            if (_options.Delete) modes.Add("Delete");
            if (_options.Info) modes.Add("Info");
            if (_options.List) modes.Add("List");
            if (_options.UpgradeDatabase) modes.Add("Upgrade database");
            return modes.Count == 0 ? "None" : string.Join(' ', modes);
        }

        /// <summary>
        /// Writes the summary information to the console.
        /// </summary>
        /// <param name="elapsed">The time elapsed during the operation.</param>
        private void WriteSummary(TimeSpan elapsed)
        {
            Console.WriteLine();
            if (_cts.IsCancellationRequested)
            {
                Console.WriteLine("=== Summary (Cancelled) ===");
            }
            else
            {
                Console.WriteLine("=== Summary ===");
            }
            Console.WriteLine($"Files processed: {_stats.FilesProcessed}");
            if (_options.Add) Console.WriteLine($"Files added: {_stats.FilesAdded}");
            if (_options.Update) Console.WriteLine($"Files updated: {_stats.FilesUpdated}");
            if (_options.Check)
            {
                Console.WriteLine($"Files checked: {_stats.FilesChecked}");
                Console.WriteLine($"Mismatches: {_stats.FilesMismatched}");
            }

            if (_stats.FilesMissing > 0)
            {
                Console.WriteLine($"Files missing: {_stats.FilesMissing}");
            }

            if (_stats.FilesRemoved > 0)
            {
                Console.WriteLine($"Files removed from database: {_stats.FilesRemoved}");
            }

            Console.WriteLine($"Files skipped: {_stats.FilesSkipped}");
            Console.WriteLine($"Total bytes read: {FormatBytes(_stats.TotalBytesProcessed)}");
            Console.WriteLine($"Time elapsed: {elapsed.Hours:D2}:{elapsed.Minutes:D2}:{elapsed.Seconds:D2}");

            if (_stats.FilesMismatched > 0 || _stats.FilesMissing > 0)
            {
                Console.WriteLine();
                if (_stats.FilesMismatched > 0)
                {
                    Console.WriteLine($"WARNING: {_stats.FilesMismatched} file(s) failed integrity check!");
                }

                if (_stats.FilesMissing > 0 && _stats.FilesRemoved == 0)
                {
                    Console.WriteLine($"WARNING: {_stats.FilesMissing} file(s) are missing! Use --update to remove them from the database.");
                }
            }
        }

        /// <summary>
        /// Processes a single file specified by the --file option.
        /// </summary>
        /// <param name="filePath">The path to the file to process.</param>
        private void ProcessSingleFile(string filePath)
        {
            // Resolve the file path - on macOS this resolves symlinks like /var -> /private/var
            var fullFilePath = new FileInfo(filePath).FullName;
            var directory = Path.GetDirectoryName(fullFilePath);
            var fileName = Path.GetFileName(fullFilePath);

            if (directory == null)
            {
                Console.WriteLine($"Error: Invalid file path: {filePath}");
                return;
            }

            // Determine database path based on single-db mode
            string dbPath;
            string databaseKey;

            if (_options.SingleDatabase)
            {
                // In single-db mode, use the database in the current directory with relative path as key
                // Use DirectoryInfo.FullName to resolve symlinks consistently with FileInfo above
                var rootPath = new DirectoryInfo(Directory.GetCurrentDirectory()).FullName;
                dbPath = Path.Combine(rootPath, BitCheckConstants.DatabaseFileName);
                databaseKey = Path.GetRelativePath(rootPath, fullFilePath);
            }
            else
            {
                // In per-directory mode, use the database in the file's directory with filename as key
                dbPath = Path.Combine(directory, BitCheckConstants.DatabaseFileName);
                databaseKey = fileName;
            }

            // For info mode, database doesn't need to exist
            if (_options.Info && !File.Exists(dbPath))
            {
                Console.WriteLine($"[NOT TRACKED] {fileName}");
                Console.WriteLine("  No database found in this location.");
                return;
            }

            using var db = OpenDatabase(dbPath);

            // Handle info mode
            if (_options.Info)
            {
                ShowFileInfo(db, databaseKey, fileName, fullFilePath);
                return;
            }

            // Handle delete mode
            if (_options.Delete)
            {
                DeleteFileFromDatabase(db, databaseKey, fileName);
                db.Flush();
                return;
            }

            // Check if file exists for non-delete operations
            if (!File.Exists(fullFilePath))
            {
                Console.WriteLine($"Error: File not found: {fullFilePath}");
                return;
            }

            // Process the file with standard operations
            ProcessFile(db, fullFilePath, databaseKey, fileName);
            db.Flush();
        }

        /// <summary>
        /// Deletes a file entry from the database.
        /// </summary>
        /// <param name="db">The database service to use.</param>
        /// <param name="databaseKey">The database key for the file.</param>
        /// <param name="displayName">The display name for the file.</param>
        private void DeleteFileFromDatabase(IDatabaseService db, string databaseKey, string displayName)
        {
            var existingEntry = db.GetFileEntry(databaseKey);
            if (existingEntry == null)
            {
                Console.WriteLine($"[NOT FOUND] {displayName} - Not in database");
                return;
            }

            db.DeleteFileEntry(databaseKey);
            Console.WriteLine($"[DELETED] {displayName} - Removed from database");
            _stats.FilesRemoved++;
        }

        /// <summary>
        /// Shows information about a file from the database.
        /// </summary>
        /// <param name="db">The database service to use.</param>
        /// <param name="databaseKey">The database key for the file.</param>
        /// <param name="displayName">The display name for the file.</param>
        /// <param name="fullFilePath">The full path to the file.</param>
        private void ShowFileInfo(IDatabaseService db, string databaseKey, string displayName, string fullFilePath)
        {
            var entry = db.GetFileEntry(databaseKey);
            if (entry == null)
            {
                Console.WriteLine($"[NOT TRACKED] {displayName}");
                Console.WriteLine("  File is not in the database.");
                return;
            }

            Console.WriteLine($"[TRACKED] {displayName}");
            Console.WriteLine($"  Hash:          {entry.Hash}");
            Console.WriteLine($"  Algorithm:     {db.HashAlgorithm} (format {db.FormatVersion})");
            Console.WriteLine($"  Hash Date:     {entry.HashDate:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"  Last Check:    {entry.LastCheckDate:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"  Last Modified: {entry.LastModified:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"  Created Date:  {entry.CreatedDate:yyyy-MM-dd HH:mm:ss} UTC");

            // Show current file status if file exists
            if (File.Exists(fullFilePath))
            {
                var fileInfo = new FileInfo(fullFilePath);
                Console.WriteLine();
                Console.WriteLine("  Current File Status:");
                Console.WriteLine($"    Size:        {FormatBytes(fileInfo.Length)}");
                Console.WriteLine($"    Modified:    {fileInfo.LastWriteTimeUtc:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"    Created:     {fileInfo.CreationTimeUtc:yyyy-MM-dd HH:mm:ss} UTC");

                // Check if timestamps match
                bool modifiedMatch = entry.LastModified.ToString("yyyy-MM-dd HH:mm:ss") == fileInfo.LastWriteTimeUtc.ToString("yyyy-MM-dd HH:mm:ss");
                bool createdMatch = entry.CreatedDate.ToString("yyyy-MM-dd HH:mm:ss") == fileInfo.CreationTimeUtc.ToString("yyyy-MM-dd HH:mm:ss");

                if (!modifiedMatch || !createdMatch)
                {
                    Console.WriteLine("    Timestamps:  Changed since last hash");
                }
                else
                {
                    Console.WriteLine("    Timestamps:  Match database");
                }
            }
            else
            {
                Console.WriteLine();
                Console.WriteLine("  Current File Status: FILE NOT FOUND");
            }
        }

        /// <summary>
        /// Lists all files tracked in the database(s).
        /// </summary>
        private void ListTrackedFiles()
        {
            var rootPath = Path.GetFullPath(".");

            if (_options.SingleDatabase)
            {
                var dbPath = Path.Combine(rootPath, BitCheckConstants.DatabaseFileName);
                if (!File.Exists(dbPath))
                {
                    Console.WriteLine("No database found.");
                    return;
                }

                using var db = OpenDatabase(dbPath);
                var entries = db.GetAllEntries().OrderBy(e => e.FileName).ToList();

                Console.WriteLine($"Database: {dbPath}");
                Console.WriteLine($"Algorithm: {db.HashAlgorithm} (format {db.FormatVersion})");
                Console.WriteLine($"Total files tracked: {entries.Count}");
                Console.WriteLine();

                foreach (var entry in entries)
                {
                    var fullPath = Path.Combine(rootPath, entry.FileName);
                    var exists = File.Exists(fullPath);
                    var status = exists ? "" : " [MISSING]";
                    Console.WriteLine($"  {entry.FileName}{status}");
                }
            }
            else
            {
                ListTrackedFilesRecursive(rootPath);
            }
        }

        /// <summary>
        /// Recursively lists tracked files from per-directory databases.
        /// </summary>
        /// <param name="directoryPath">The directory to process.</param>
        private void ListTrackedFilesRecursive(string directoryPath)
        {
            var dbPath = Path.Combine(directoryPath, BitCheckConstants.DatabaseFileName);

            if (File.Exists(dbPath))
            {
                using var db = OpenDatabase(dbPath);
                var entries = db.GetAllEntries().OrderBy(e => e.FileName).ToList();

                Console.WriteLine($"Directory: {directoryPath}");
                Console.WriteLine($"  Algorithm: {db.HashAlgorithm} (format {db.FormatVersion})");
                Console.WriteLine($"  Files tracked: {entries.Count}");

                foreach (var entry in entries)
                {
                    var fullPath = Path.Combine(directoryPath, entry.FileName);
                    var exists = File.Exists(fullPath);
                    var status = exists ? "" : " [MISSING]";
                    Console.WriteLine($"    {entry.FileName}{status}");
                }

                Console.WriteLine();
            }

            // Process subdirectories if recursive
            if (_options.Recursive)
            {
                foreach (var subdir in FileSystemUtilities.GetEligibleDirectories(directoryPath))
                {
                    ListTrackedFilesRecursive(subdir);
                }
            }
        }

        /// <summary>
        /// Processes directories using either a single shared database or per-directory databases.
        /// </summary>
        /// <param name="rootPath">The root path to begin processing.</param>
        private void ProcessFullDirectory(string rootPath)
        {
            var fullRootPath = Path.GetFullPath(rootPath);

            if (_options.SingleDatabase)
            {
                var dbPath = Path.Combine(fullRootPath, BitCheckConstants.DatabaseFileName);
                if (_options.Verbose)
                {
                    Console.WriteLine($"Using single database: {dbPath}");
                }

                using var db = OpenDatabase(dbPath);
                ProcessDirectory(fullRootPath, fullRootPath, db, _baseIgnoreRules);

                if (!_cts.IsCancellationRequested && (_options.Check || _options.Update))
                {
                    CheckForMissingFilesSingleDb(db, fullRootPath);
                }

                db.Flush();
            }
            else
            {
                ProcessDirectory(fullRootPath, fullRootPath, null, _baseIgnoreRules);
            }
        }

        /// <summary>
        /// Processes a directory, optionally using a shared database when operating in single database mode.
        /// </summary>
        /// <param name="rootPath">The root path for relative key calculations.</param>
        /// <param name="currentPath">The current directory being processed.</param>
        /// <param name="sharedDatabase">An optional shared database instance.</param>
        /// <param name="inheritedIgnoreRules">Ignore rules inherited from ancestor directories and CLI patterns.</param>
        private void ProcessDirectory(string rootPath, string currentPath, IDatabaseService? sharedDatabase, IgnoreRuleSet inheritedIgnoreRules)
        {
            var fullPath = Path.GetFullPath(currentPath);
            if (_options.Verbose)
            {
                Console.WriteLine($"Processing: {fullPath}");
            }

            var ignoreRules = IgnoreRuleSet.Combine(inheritedIgnoreRules, IgnoreRuleSet.Load(fullPath));
            var files = FileSystemUtilities.GetEligibleFiles(fullPath)
                .Where(f => !ignoreRules.IsIgnored(Path.GetFileName(f)))
                .ToArray();
            var database = sharedDatabase ?? CreateDatabase(fullPath);
            var ownsDatabase = sharedDatabase is null;
            var useRelativePaths = sharedDatabase != null && _options.SingleDatabase;

            try
            {
                foreach (var file in files)
                {
                    if (_cts.IsCancellationRequested)
                    {
                        break;
                    }

                    var fullFilePath = Path.GetFullPath(file);
                    var databaseKey = useRelativePaths
                        ? Path.GetRelativePath(rootPath, fullFilePath)
                        : Path.GetFileName(fullFilePath);

                    var displayName = useRelativePaths
                        ? databaseKey
                        : Path.GetFileName(fullFilePath);

                    ProcessFile(database, file, databaseKey, displayName);
                }

                if (!_cts.IsCancellationRequested && ownsDatabase && (_options.Check || _options.Update))
                {
                    CheckForMissingFiles(database, fullPath, files);
                }
            }
            finally
            {
                if (ownsDatabase)
                {
                    database.Dispose();
                }
            }

            if (_options.Recursive && !_cts.IsCancellationRequested)
            {
                foreach (var subdir in FileSystemUtilities.GetEligibleDirectories(fullPath)
                    .Where(d => !ignoreRules.IsIgnored(Path.GetFileName(d))))
                {
                    if (_cts.IsCancellationRequested)
                    {
                        break;
                    }

                    ProcessDirectory(rootPath, subdir, sharedDatabase, ignoreRules);
                }
            }
        }

        /// <summary>
        /// Creates a new database service instance for the specified directory.
        /// </summary>
        /// <param name="directoryPath">The directory path to create the database for.</param>
        /// <returns>A new <see cref="DatabaseService"/> instance.</returns>
        private IDatabaseService CreateDatabase(string directoryPath)
        {
            var dbPath = Path.Combine(directoryPath, BitCheckConstants.DatabaseFileName);
            return OpenDatabase(dbPath);
        }

        private DatabaseService OpenDatabase(string dbPath)
        {
            var database = new DatabaseService(dbPath);
            try
            {
                if (database.FormatVersion == 1)
                {
                    var fullPath = Path.GetFullPath(dbPath);
                    var directory = Path.GetDirectoryName(fullPath)!;
                    var command = _options.SingleDatabase
                        ? "bitcheck --upgrade-db --single-db"
                        : "bitcheck --upgrade-db";
                    Console.Error.WriteLine($"[NOTICE] Legacy database uses XXHash64: {fullPath}");
                    Console.Error.WriteLine($"  From directory: {directory}");
                    Console.Error.WriteLine($"  To upgrade, run: {command}");
                }
                return database;
            }
            catch
            {
                database.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Processes a single file using the specified database service.
        /// </summary>
        /// <param name="db">The database service to use.</param>
        /// <param name="filePath">The file path to process.</param>
        /// <param name="databaseKey">The database key for the file.</param>
        /// <param name="displayName">The display name for the file.</param>
        private void ProcessFile(IDatabaseService db, string filePath, string databaseKey, string displayName)
        {
            try
            {
                var existingEntry = db.GetFileEntry(databaseKey);

                // Fast path: if only --add is set (no --check or --update), skip files already in DB
                if (existingEntry != null && _options.Add && !_options.Check && !_options.Update)
                {
                    if (_options.Verbose)
                    {
                        Console.WriteLine($"[SKIP] {displayName} - Already in database");
                    }

                    _stats.FilesSkipped++;
                    return;
                }

                if (!FileSystemUtilities.CanReadFile(filePath, out var errorReason))
                {
                    if (_options.Verbose)
                    {
                        Console.WriteLine($"[SKIP] {displayName} - {errorReason}");
                    }

                    _stats.FilesSkipped++;
                    return;
                }

                var currentHash = FileSystemUtilities.ComputeHashWithSize(filePath, _cts.Token, db.HashAlgorithm);
                if (currentHash == null)
                {
                    if (_options.Verbose)
                    {
                        Console.WriteLine($"[SKIP] {displayName} - Could not compute hash");
                    }

                    _stats.FilesSkipped++;
                    return;
                }

                _stats.FilesProcessed++;
                
                _stats.TotalBytesProcessed += currentHash.SizeBytes;

                if (existingEntry == null)
                {
                    HandleMissingEntry(db, filePath, databaseKey, displayName, currentHash);
                }
                else
                {
                    HandleExistingEntry(db, existingEntry, filePath, displayName, currentHash);
                }
            }
            catch (OperationCanceledException)
            {
                throw; // Re-throw to allow clean cancellation
            }
            catch (UnauthorizedAccessException)
            {
                if (_options.Verbose)
                {
                    Console.WriteLine($"[SKIP] {displayName} - Access denied");
                }

                _stats.FilesSkipped++;
            }
            catch (IOException ex)
            {
                if (_options.Verbose)
                {
                    Console.WriteLine($"[SKIP] {displayName} - I/O error: {ex.Message}");
                }

                _stats.FilesSkipped++;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR] {displayName} - {ex.Message}");
                _stats.FilesSkipped++;
            }
        }

        /// <summary>
        /// Handles a missing entry in the database.
        /// </summary>
        /// <param name="db">The database service to use.</param>
        /// <param name="filePath">The file path to process.</param>
        /// <param name="databaseKey">The database key for the file.</param>
        /// <param name="displayName">The display name for the file.</param>
        /// <param name="currentHash">The current hash of the file.</param>
        private void HandleMissingEntry(IDatabaseService db, string filePath, string databaseKey, string displayName, FileHashResult currentHash)
        {
            if (!_options.Add)
            {
                if (_options.Verbose)
                {
                    Console.WriteLine($"[SKIP] {displayName} - Not in database (use --add)");
                }

                _stats.FilesSkipped++;
                return;
            }

            var fileInfo = new FileInfo(filePath);
            var newEntry = new FileEntry
            {
                FileName = databaseKey,
                Hash = currentHash.Hash,
                SizeBytes = currentHash.SizeBytes,
                HashDate = DateTime.UtcNow,
                LastCheckDate = DateTime.UtcNow,
                LastModified = fileInfo.LastWriteTimeUtc,
                CreatedDate = fileInfo.CreationTimeUtc
            };

            db.InsertFileEntry(newEntry);
            PrintDirectoryHeaderIfNeeded(filePath);
            Console.WriteLine($"[ADD] {displayName}");
            _stats.FilesAdded++;
        }

        /// <summary>
        /// Handles an existing entry in the database.
        /// </summary>
        /// <param name="db">The database service to use.</param>
        /// <param name="existingEntry">The existing entry in the database.</param>
        /// <param name="filePath">The file path to process.</param>
        /// <param name="displayName">The display name for the file.</param>
        /// <param name="currentHash">The current hash of the file.</param>
        private void HandleExistingEntry(IDatabaseService db, FileEntry existingEntry, string filePath, string displayName, FileHashResult currentHash)
        {
            bool hashMatches = string.Equals(existingEntry.Hash, currentHash.Hash, StringComparison.OrdinalIgnoreCase);
            bool needsTimestampInfo = _options.Timestamps && (_options.Check || _options.Update);
            FileInfo? fileInfo = needsTimestampInfo ? new FileInfo(filePath) : null;
            DateTime currentModified = fileInfo?.LastWriteTimeUtc ?? default;
            DateTime currentCreated = fileInfo?.CreationTimeUtc ?? default;
            bool timestampMismatch = _options.Timestamps && fileInfo != null && !TimestampsMatch(existingEntry, currentModified, currentCreated);

            if (_options.Check)
            {
                _stats.FilesChecked++;
                bool timestampsMatch = !_options.Timestamps || !timestampMismatch;

                if (hashMatches && timestampsMatch)
                {
                    if (_options.Verbose)
                    {
                        Console.WriteLine($"[OK] {displayName}");
                    }

                    existingEntry.LastCheckDate = DateTime.UtcNow;
                    db.UpdateFileEntry(existingEntry);
                    return;
                }

                HandleMismatch(db, existingEntry, filePath, displayName, currentHash, currentModified, currentCreated, hashMatches);
                return;
            }

            if (_options.Update && !hashMatches)
            {
                UpdateEntry(db, existingEntry, filePath, displayName, currentHash);
                return;
            }

            if (_options.Update && _options.Timestamps && timestampMismatch)
            {
                UpdateEntry(db, existingEntry, filePath, displayName, currentHash);
            }
            else
            {
                if (_options.Verbose)
                {
                    Console.WriteLine($"[SKIP] {displayName} - Already in database");
                }

                _stats.FilesSkipped++;
            }
        }

        /// <summary>
        /// Handles a mismatch between the existing entry and the current file.
        /// </summary>
        /// <param name="db">The database service to use.</param>
        /// <param name="existingEntry">The existing entry in the database.</param>
        /// <param name="filePath">The file path to process.</param>
        /// <param name="displayName">The display name for the file.</param>
        /// <param name="currentHash">The current hash of the file.</param>
        /// <param name="currentModified">The current modified date of the file.</param>
        /// <param name="currentCreated">The current created date of the file.</param>
        /// <param name="hashMatches">True if the hash matches, false otherwise.</param>
        private void HandleMismatch(
            IDatabaseService db,
            FileEntry existingEntry,
            string filePath,
            string displayName,
            FileHashResult currentHash,
            DateTime currentModified,
            DateTime currentCreated,
            bool hashMatches)
        {
            bool modificationDateChanged = !AreDatesClose(existingEntry.LastModified, currentModified);
            bool creationDateChanged = !AreDatesClose(existingEntry.CreatedDate, currentCreated);
            bool isIntentionalChange = modificationDateChanged && !_options.Strict && !_options.Timestamps && !creationDateChanged;

            if (isIntentionalChange)
            {
                PrintDirectoryHeaderIfNeeded(filePath);
                Console.WriteLine($"[UPDATED] {displayName} - File modified ({currentModified:yyyy-MM-dd HH:mm:ss} UTC)");
                UpdateEntryInternal(db, existingEntry, currentHash, currentModified, currentCreated);
                _stats.FilesUpdated++;
                return;
            }

            PrintDirectoryHeaderIfNeeded(filePath);
            Console.WriteLine($"[MISMATCH] {displayName}");

            if (!hashMatches)
            {
                Console.WriteLine($"  Expected hash: {existingEntry.Hash}");
                Console.WriteLine($"  Got hash:      {currentHash.Hash}");
                var expectedSize = existingEntry.SizeBytes.HasValue
                    ? $"{existingEntry.SizeBytes.Value.ToString("N0", CultureInfo.InvariantCulture)} bytes"
                    : "Unknown";
                Console.WriteLine($"  Expected size: {expectedSize}");
                Console.WriteLine($"  Current size:  {currentHash.SizeBytes.ToString("N0", CultureInfo.InvariantCulture)} bytes");
            }

            if (_options.Timestamps)
            {
                if (!modificationDateChanged)
                {
                    Console.WriteLine($"  File modification date unchanged: {existingEntry.LastModified:yyyy-MM-dd HH:mm:ss} UTC");
                }
                else
                {
                    Console.WriteLine($"  Expected modified: {existingEntry.LastModified:yyyy-MM-dd HH:mm:ss} UTC");
                    Console.WriteLine($"  Got modified:      {currentModified:yyyy-MM-dd HH:mm:ss} UTC");
                }

                if (creationDateChanged)
                {
                    Console.WriteLine($"  Expected created:  {existingEntry.CreatedDate:yyyy-MM-dd HH:mm:ss} UTC");
                    Console.WriteLine($"  Got created:       {currentCreated:yyyy-MM-dd HH:mm:ss} UTC");
                    if (_options.Strict)
                    {
                        Console.WriteLine("  Creation date change detected (strict mode prevents auto-update)");
                    }
                }
            }
            else if (!modificationDateChanged)
            {
                Console.WriteLine($"  File modification date unchanged: {existingEntry.LastModified:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine("  Possible corruption detected!");
            }

            Console.WriteLine($"  Last successful check: {existingEntry.LastCheckDate:yyyy-MM-dd HH:mm:ss} UTC");
            _stats.FilesMismatched++;

            if (_options.Update)
            {
                UpdateEntryInternal(db, existingEntry, currentHash, currentModified, currentCreated);
                Console.WriteLine("  [UPDATED] Database entry updated");
                _stats.FilesUpdated++;
            }
        }

        /// <summary>
        /// Updates the entry in the database.
        /// </summary>
        /// <param name="db">The database service to use.</param>
        /// <param name="existingEntry">The existing entry in the database.</param>
        /// <param name="filePath">The file path to process.</param>
        /// <param name="displayName">The display name for the file.</param>
        /// <param name="currentHash">The current hash of the file.</param>
        private void UpdateEntry(IDatabaseService db, FileEntry existingEntry, string filePath, string displayName, FileHashResult currentHash)
        {
            var fileInfo = new FileInfo(filePath);
            UpdateEntryInternal(db, existingEntry, currentHash, fileInfo.LastWriteTimeUtc, fileInfo.CreationTimeUtc);
            PrintDirectoryHeaderIfNeeded(filePath);
            Console.WriteLine($"[UPDATE] {displayName}");
            _stats.FilesUpdated++;
        }

        /// <summary>
        /// Checks if the timestamps of the file match the timestamps in the database entry.
        /// </summary>
        /// <param name="entry">The database entry to compare against.</param>
        /// <param name="currentModified">The current modified date of the file.</param>
        /// <param name="currentCreated">The current created date of the file.</param>
        private static bool TimestampsMatch(FileEntry entry, DateTime currentModified, DateTime currentCreated) =>
            AreDatesClose(entry.LastModified, currentModified) && AreDatesClose(entry.CreatedDate, currentCreated);

        /// <summary>
        /// Checks if two dates are close to each other.
        /// </summary>
        /// <param name="first">The first date to compare.</param>
        /// <param name="second">The second date to compare.</param>
        private static bool AreDatesClose(DateTime first, DateTime second) =>
            Math.Abs((first - second).TotalSeconds) <= 1;

        /// <summary>
        /// Updates the entry in the database.
        /// </summary>
        /// <param name="db">The database service to use.</param>
        /// <param name="entry">The existing entry in the database.</param>
        /// <param name="hash">The current hash and byte count of the file.</param>
        /// <param name="lastModified">The current modified date of the file.</param>
        /// <param name="created">The current created date of the file.</param>
        private void UpdateEntryInternal(IDatabaseService db, FileEntry entry, FileHashResult hash, DateTime lastModified, DateTime created)
        {
            if (!string.Equals(entry.Hash, hash.Hash, StringComparison.OrdinalIgnoreCase))
            {
                entry.SizeBytes = hash.SizeBytes;
            }
            entry.Hash = hash.Hash;
            entry.HashDate = DateTime.UtcNow;
            entry.LastCheckDate = DateTime.UtcNow;
            entry.LastModified = lastModified;
            entry.CreatedDate = created;
            db.UpdateFileEntry(entry);
        }

        /// <summary>
        /// Checks for missing files in the database.
        /// </summary>
        /// <param name="db">The database service to use.</param>
        /// <param name="directoryPath">The directory path to check.</param>
        /// <param name="existingFiles">The existing files in the directory.</param>
        private void CheckForMissingFiles(IDatabaseService db, string directoryPath, string[] existingFiles)
        {
            var existingFileNames = new HashSet<string>(existingFiles.Select(f => Path.GetFileName(f)), StringComparer.OrdinalIgnoreCase);

            foreach (var entry in db.GetAllEntries())
            {
                if (existingFileNames.Contains(entry.FileName))
                {
                    continue;
                }

                _stats.FilesMissing++;
                var missingFilePath = Path.Combine(directoryPath, entry.FileName);

                if (_options.Update)
                {
                    db.DeleteFileEntry(entry.FileName);
                    _stats.FilesRemoved++;
                    PrintDirectoryHeaderIfNeeded(missingFilePath);
                    Console.WriteLine($"[REMOVED] {entry.FileName} - File no longer exists");
                }
                else
                {
                    PrintDirectoryHeaderIfNeeded(missingFilePath);
                    Console.WriteLine($"[MISSING] {entry.FileName} - File not found in directory");
                }
            }
        }

        /// <summary>
        /// Checks for missing files in the database.
        /// </summary>
        /// <param name="db">The database service to use.</param>
        /// <param name="rootPath">The root path to check.</param>
        private void CheckForMissingFilesSingleDb(IDatabaseService db, string rootPath)
        {
            var fullRootPath = Path.GetFullPath(rootPath);

            foreach (var entry in db.GetAllEntries())
            {
                var fullFilePath = Path.Combine(fullRootPath, entry.FileName);
                if (File.Exists(fullFilePath))
                {
                    continue;
                }

                _stats.FilesMissing++;

                if (_options.Update)
                {
                    db.DeleteFileEntry(entry.FileName);
                    _stats.FilesRemoved++;
                    PrintDirectoryHeaderIfNeeded(fullFilePath);
                    Console.WriteLine($"[REMOVED] {entry.FileName} - File no longer exists");
                }
                else
                {
                    PrintDirectoryHeaderIfNeeded(fullFilePath);
                    Console.WriteLine($"[MISSING] {entry.FileName} - File not found");
                }
            }
        }

        /// <summary>
        /// Prints a directory header if needed.
        /// </summary>
        /// <param name="filePath">The file path to process.</param>
        private void PrintDirectoryHeaderIfNeeded(string filePath)
        {
            if (_options.Verbose)
            {
                return;
            }

            var directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (directory != null && directory != _lastPrintedDirectory)
            {
                Console.WriteLine();
                Console.WriteLine($"Directory: {directory}");
                _lastPrintedDirectory = directory;
            }
        }

        /// <summary>
        /// Formats a byte count into a human-readable string with appropriate unit.
        /// </summary>
        /// <param name="bytes">The number of bytes to format.</param>
        /// <returns>A formatted string with 2 decimal places and appropriate unit (PB, TB, GB, MB, KB, or B).</returns>
        private static string FormatBytes(long bytes)
        {
            const long KB = 1024;
            const long MB = KB * 1024;
            const long GB = MB * 1024;
            const long TB = GB * 1024;
            const long PB = TB * 1024;

            if (bytes >= PB)
                return $"{bytes / (double)PB:F2} PB";
            if (bytes >= TB)
                return $"{bytes / (double)TB:F2} TB";
            if (bytes >= GB)
                return $"{bytes / (double)GB:F2} GB";
            if (bytes >= MB)
                return $"{bytes / (double)MB:F2} MB";
            if (bytes >= KB)
                return $"{bytes / (double)KB:F2} KB";
            
            return $"{bytes} B";
        }

    }
}
