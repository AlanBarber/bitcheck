using System.IO.Hashing;
using System.Diagnostics;
using System.Text.Json;
using BitCheck.Application;
using BitCheck.Database;

namespace BitCheck.Tests.ApplicationTests;

[TestClass]
public class HashMigrationTests : ApplicationTestBase
{
    private static AppOptions Options(bool migrate = false, bool add = false, bool check = false,
        bool recursive = false, bool singleDatabase = false, bool update = false) =>
        new(recursive, add, update, check, false, false, false, singleDatabase,
            null, false, false, false, UpgradeDatabase: migrate);

    private string CreateLegacyDatabase(string directory, params string[] names)
    {
        Directory.CreateDirectory(directory);
        var entries = names.Select(name =>
        {
            var file = Path.Combine(directory, name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, $"content: {name}");
            var info = new FileInfo(file);
            return new FileEntry
            {
                FileName = name,
                Hash = Convert.ToHexString(XxHash64.Hash(File.ReadAllBytes(file))),
                HashDate = DateTime.UtcNow.AddDays(-2),
                LastCheckDate = DateTime.UtcNow.AddDays(-1),
                LastModified = info.LastWriteTimeUtc,
                CreatedDate = info.CreationTimeUtc
            };
        }).ToArray();
        var database = Path.Combine(directory, BitCheckConstants.DatabaseFileName);
        File.WriteAllText(database, JsonSerializer.Serialize(entries));
        return database;
    }

    [TestMethod]
    public void Migration_VerifiesEntriesAndPreservesLegacyBackup()
    {
        var dbPath = CreateLegacyDatabase(_testDir, "first.txt", Path.Combine("sub", "second.txt"));
        var original = File.ReadAllText(dbPath);
        var previous = JsonSerializer.Deserialize<FileEntry[]>(original)!;

        Assert.AreEqual(0, RunAppWithExitCode(Options(migrate: true, singleDatabase: true), _testDir));
        Assert.AreEqual(original, File.ReadAllText(dbPath + ".v1.bak"));
        using (var db = new DatabaseService(dbPath))
        {
            Assert.AreEqual(2, db.FormatVersion);
            Assert.AreEqual(HashAlgorithms.XxHash3, db.HashAlgorithm);
            foreach (var old in previous)
            {
                var entry = db.GetFileEntry(old.FileName);
                Assert.AreEqual(Convert.ToHexString(XxHash3.Hash(File.ReadAllBytes(Path.Combine(_testDir, old.FileName)))), entry.Hash);
                Assert.AreEqual(new FileInfo(Path.Combine(_testDir, old.FileName)).Length, entry.SizeBytes);
                Assert.AreEqual(old.LastModified, entry.LastModified);
                Assert.AreEqual(old.CreatedDate, entry.CreatedDate);
                Assert.IsTrue(entry.HashDate > old.HashDate);
            }
        }
        Assert.AreEqual(0, RunAppWithExitCode(Options(migrate: true, singleDatabase: true), _testDir));
        Assert.AreEqual(0, RunAppWithExitCode(Options(check: true, recursive: true, singleDatabase: true), _testDir));
    }

    [TestMethod]
    public void Migration_MismatchOrMissingFile_LeavesEntireDatabaseUntouched()
    {
        var dbPath = CreateLegacyDatabase(_testDir, "ok.txt", "changed.txt", "missing.txt");
        var original = File.ReadAllText(dbPath);
        File.WriteAllText(Path.Combine(_testDir, "changed.txt"), "changed");
        File.Delete(Path.Combine(_testDir, "missing.txt"));
        using var output = new StringWriter();

        Assert.AreEqual(1, RunAppWithExitCode(Options(migrate: true), _testDir, output));
        Assert.AreEqual(original, File.ReadAllText(dbPath));
        Assert.IsFalse(File.Exists(dbPath + ".v1.bak"));
        StringAssert.Contains(output.ToString(), "changed.txt");
        StringAssert.Contains(output.ToString(), "missing.txt");

        File.WriteAllText(Path.Combine(_testDir, "changed.txt"), "content: changed.txt");
        File.WriteAllText(Path.Combine(_testDir, "missing.txt"), "content: missing.txt");
        Assert.AreEqual(0, RunAppWithExitCode(Options(migrate: true), _testDir));
    }

    [TestMethod]
    public void Migration_IncludesHiddenTrackedFiles_AndEmptyDatabases()
    {
        var dbPath = CreateLegacyDatabase(_testDir, ".hidden");
        File.WriteAllText(Path.Combine(_testDir, ".bitcheckignore"), "*");
        Assert.AreEqual(0, RunAppWithExitCode(Options(migrate: true), _testDir));
        using (var db = new DatabaseService(dbPath))
            Assert.AreEqual(HashAlgorithms.XxHash3, db.HashAlgorithm);

        var emptyDir = Path.Combine(_testDir, "empty");
        var emptyDb = CreateLegacyDatabase(emptyDir);
        Assert.AreEqual(0, RunAppWithExitCode(Options(migrate: true), emptyDir));
        using var migrated = new DatabaseService(emptyDb);
        Assert.AreEqual(0, migrated.GetAllEntries().Count());
        Assert.AreEqual(2, migrated.FormatVersion);
    }

    [TestMethod]
    public void Migration_SymbolicLink_IsBlocked()
    {
        if (OperatingSystem.IsWindows())
            Assert.Inconclusive("Creating symbolic links may require elevated Windows privileges.");
        var dbPath = CreateLegacyDatabase(_testDir, "file.txt");
        var file = Path.Combine(_testDir, "file.txt");
        var target = Path.Combine(_testDir, "target.txt");
        File.Move(file, target);
        File.CreateSymbolicLink(file, target);
        var before = File.ReadAllText(dbPath);

        Assert.AreEqual(1, RunAppWithExitCode(Options(migrate: true), _testDir));
        Assert.AreEqual(before, File.ReadAllText(dbPath));
        Assert.IsFalse(File.Exists(dbPath + ".v1.bak"));
    }

    [TestMethod]
    public void Migration_Recursive_ContinuesAfterDatabaseFailure()
    {
        var rootDb = CreateLegacyDatabase(_testDir, "root.txt");
        var childDir = Path.Combine(_testDir, "child");
        var childDb = CreateLegacyDatabase(childDir, "child.txt");
        var rootOriginal = File.ReadAllText(rootDb);
        File.WriteAllText(Path.Combine(_testDir, "root.txt"), "changed");

        Assert.AreEqual(1, RunAppWithExitCode(Options(migrate: true, recursive: true), _testDir));
        Assert.AreEqual(rootOriginal, File.ReadAllText(rootDb));
        using var migrated = new DatabaseService(childDb);
        Assert.AreEqual(2, migrated.FormatVersion);
    }

    [TestMethod]
    public void Migration_ExistingBackupAndInvalidPath_BlockWithoutOverwriting()
    {
        var dbPath = CreateLegacyDatabase(_testDir, "file.txt");
        var original = File.ReadAllText(dbPath);
        File.WriteAllText(dbPath + ".v1.bak", "existing backup");
        Assert.AreEqual(1, RunAppWithExitCode(Options(migrate: true), _testDir));
        Assert.AreEqual(original, File.ReadAllText(dbPath));
        Assert.AreEqual("existing backup", File.ReadAllText(dbPath + ".v1.bak"));

        File.WriteAllText(dbPath, "[{\"FileName\":\"../outside\",\"Hash\":\"0000000000000000\"}]");
        var invalid = File.ReadAllText(dbPath);
        Assert.AreEqual(1, RunAppWithExitCode(Options(migrate: true), _testDir));
        Assert.AreEqual(invalid, File.ReadAllText(dbPath));
    }

    [TestMethod]
    public void Migration_MatchingHashWithChangedTimestamp_PreservesStoredTimestamp()
    {
        var dbPath = CreateLegacyDatabase(_testDir, "file.txt");
        var before = JsonSerializer.Deserialize<FileEntry[]>(File.ReadAllText(dbPath))![0];
        File.SetLastWriteTimeUtc(Path.Combine(_testDir, "file.txt"), before.LastModified.AddDays(1));

        Assert.AreEqual(0, RunAppWithExitCode(Options(migrate: true), _testDir));
        using var db = new DatabaseService(dbPath);
        Assert.AreEqual(before.LastModified, db.GetFileEntry("file.txt").LastModified);
    }

    [TestMethod]
    public void LegacyCheck_PreservesUnknownSizeUntilMigration()
    {
        var dbPath = CreateLegacyDatabase(_testDir, "file.txt");
        Assert.AreEqual(0, RunAppWithExitCode(Options(check: true), _testDir));
        using (var legacy = new DatabaseService(dbPath))
            Assert.IsNull(legacy.GetFileEntry("file.txt").SizeBytes);
        Assert.DoesNotContain("\"SizeBytes\"", File.ReadAllText(dbPath));

        Assert.AreEqual(0, RunAppWithExitCode(Options(migrate: true), _testDir));
        using var migrated = new DatabaseService(dbPath);
        Assert.AreEqual(new FileInfo(Path.Combine(_testDir, "file.txt")).Length, migrated.GetFileEntry("file.txt").SizeBytes);
    }

    [TestMethod]
    public void LegacyHashUpdate_StoresSizeWithoutChangingFormat()
    {
        var dbPath = CreateLegacyDatabase(_testDir, "file.txt");
        File.WriteAllBytes(Path.Combine(_testDir, "file.txt"), new byte[123]);

        Assert.AreEqual(0, RunAppWithExitCode(Options(update: true), _testDir));
        using var legacy = new DatabaseService(dbPath);
        Assert.AreEqual(1, legacy.FormatVersion);
        Assert.AreEqual(123L, legacy.GetFileEntry("file.txt").SizeBytes);
    }

    [TestMethod]
    public void Migration_UnknownFormat_BlocksWithoutOverwriting()
    {
        var dbPath = Path.Combine(_testDir, BitCheckConstants.DatabaseFileName);
        const string unsupported = "{\"FormatVersion\":3,\"HashAlgorithm\":\"XXH3-64\",\"Entries\":[]}";
        File.WriteAllText(dbPath, unsupported);

        Assert.AreEqual(1, RunAppWithExitCode(Options(migrate: true), _testDir));
        Assert.AreEqual(unsupported, File.ReadAllText(dbPath));
        Assert.IsFalse(File.Exists(dbPath + ".v1.bak"));
    }

    [TestMethod]
    public void Migration_LockedDatabase_FailsWithoutOverwriting()
    {
        var dbPath = CreateLegacyDatabase(_testDir, "file.txt");
        var before = File.ReadAllText(dbPath);
        using (var locked = new DatabaseService(dbPath))
        {
            Assert.AreEqual(1, RunAppWithExitCode(Options(migrate: true), _testDir));
            Assert.AreEqual(before, File.ReadAllText(dbPath));
        }
        Assert.AreEqual(0, RunAppWithExitCode(Options(migrate: true), _testDir));
    }

    private (int ExitCode, string Output, string Errors) RunCli(params string[] args)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = _testDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        var testAssembly = typeof(HashMigrationTests).Assembly.Location;
        start.ArgumentList.Add("exec");
        start.ArgumentList.Add("--runtimeconfig");
        start.ArgumentList.Add(Path.ChangeExtension(testAssembly, ".runtimeconfig.json"));
        start.ArgumentList.Add("--depsfile");
        start.ArgumentList.Add(Path.ChangeExtension(testAssembly, ".deps.json"));
        start.ArgumentList.Add(typeof(BitCheckApplication).Assembly.Location);
        foreach (var arg in args)
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorsTask = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(15000))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("The second process did not exit.");
        }
        return (process.ExitCode, outputTask.GetAwaiter().GetResult(), errorsTask.GetAwaiter().GetResult());
    }

    [TestMethod]
    [DataRow("--check")]
    [DataRow("--add")]
    [DataRow("--update")]
    [DataRow("--list")]
    public void NormalRecursiveRun_NoticesEachLegacyDatabaseOnce(string operation)
    {
        var rootDb = CreateLegacyDatabase(_testDir, "root.txt");
        var childDir = Path.Combine(_testDir, "child");
        var childDb = CreateLegacyDatabase(childDir, "child.txt");
        var currentDir = Path.Combine(_testDir, "current");
        Directory.CreateDirectory(currentDir);
        var currentDb = Path.Combine(currentDir, BitCheckConstants.DatabaseFileName);
        using (var db = new DatabaseService(currentDb)) { }

        var result = RunCli(operation, "--recursive");

        Assert.AreEqual(0, result.ExitCode, result.Output + result.Errors);
        Assert.AreEqual(2, result.Errors.Split("[NOTICE]").Length - 1);
        Assert.AreEqual(1, result.Errors.Split(rootDb).Length - 1);
        Assert.AreEqual(1, result.Errors.Split(childDb).Length - 1);
        StringAssert.Contains(result.Errors, $"From directory: {_testDir}");
        StringAssert.Contains(result.Errors, $"From directory: {childDir}");
        StringAssert.Contains(result.Errors, "XXHash64");
        StringAssert.Contains(result.Errors, "To upgrade, run: bitcheck --upgrade-db");
        Assert.DoesNotContain(currentDb, result.Errors);
        Assert.DoesNotContain("[NOTICE]", result.Output);
        Assert.IsFalse(File.Exists(rootDb + ".v1.bak"));
        Assert.IsFalse(File.Exists(childDb + ".v1.bak"));
        using var root = new DatabaseService(rootDb);
        using var child = new DatabaseService(childDb);
        Assert.AreEqual(1, root.FormatVersion);
        Assert.AreEqual(1, child.FormatVersion);
    }

    [TestMethod]
    [DataRow("--check")]
    [DataRow("--list")]
    public void SingleDatabaseRecursiveRun_NoticesOnceWithSingleDatabaseCommand(string operation)
    {
        var dbPath = CreateLegacyDatabase(_testDir, "root.txt", Path.Combine("child", "nested.txt"));

        var result = RunCli(operation, "--recursive", "--single-db");

        Assert.AreEqual(0, result.ExitCode, result.Output + result.Errors);
        Assert.AreEqual(1, result.Errors.Split("[NOTICE]").Length - 1);
        StringAssert.Contains(result.Errors, dbPath);
        StringAssert.Contains(result.Errors, $"From directory: {_testDir}");
        StringAssert.Contains(result.Errors, "To upgrade, run: bitcheck --upgrade-db --single-db");
    }

    [TestMethod]
    [DataRow("--check")]
    [DataRow("--info")]
    [DataRow("--delete")]
    public void SingleFileRun_NoticesDatabaseInFileDirectory(string operation)
    {
        var childDir = Path.Combine(_testDir, "child");
        var dbPath = CreateLegacyDatabase(childDir, "file.txt");

        var result = RunCli("--file", Path.Combine("child", "file.txt"), operation);

        Assert.AreEqual(0, result.ExitCode, result.Output + result.Errors);
        Assert.AreEqual(1, result.Errors.Split("[NOTICE]").Length - 1);
        StringAssert.Contains(result.Errors, dbPath);
        StringAssert.Contains(result.Errors, $"From directory: {childDir}");
        StringAssert.Contains(result.Errors, "To upgrade, run: bitcheck --upgrade-db");
        Assert.DoesNotContain("--single-db", result.Errors);
    }

    [TestMethod]
    public void SingleFileInSharedDatabase_ShowsRootDirectoryAndSingleDatabaseCommand()
    {
        var file = Path.Combine("child", "file.txt");
        var dbPath = CreateLegacyDatabase(_testDir, file);

        var result = RunCli("--file", file, "--info", "--single-db");

        Assert.AreEqual(0, result.ExitCode, result.Output + result.Errors);
        StringAssert.Contains(result.Output, "[TRACKED]");
        Assert.AreEqual(1, result.Errors.Split("[NOTICE]").Length - 1);
        StringAssert.Contains(result.Errors, dbPath);
        StringAssert.Contains(result.Errors, $"From directory: {_testDir}");
        StringAssert.Contains(result.Errors, "To upgrade, run: bitcheck --upgrade-db --single-db");
    }

    [TestMethod]
    public void UpgradeAndCurrentDatabase_DoNotShowLegacyNotice()
    {
        CreateLegacyDatabase(_testDir, "file.txt");

        var upgrade = RunCli("--upgrade-db");
        Assert.AreEqual(0, upgrade.ExitCode, upgrade.Output + upgrade.Errors);
        Assert.DoesNotContain("[NOTICE]", upgrade.Errors);

        var check = RunCli("--check");
        Assert.AreEqual(0, check.ExitCode, check.Output + check.Errors);
        Assert.DoesNotContain("[NOTICE]", check.Errors);
    }

    [TestMethod]
    public void Migration_LockBlocksAnotherProcess()
    {
        var dbPath = CreateLegacyDatabase(_testDir, "file.txt");
        var before = File.ReadAllText(dbPath);
        using var locked = new DatabaseService(dbPath);
        var result = RunCli("--upgrade-db");
        Assert.AreNotEqual(0, result.ExitCode, result.Output + result.Errors);
        StringAssert.Contains(result.Output, "[ERROR]", StringComparison.Ordinal, result.Errors);
        StringAssert.Contains(result.Output, ".lock");
        Assert.AreEqual(before, File.ReadAllText(dbPath));
    }

    [TestMethod]
    public void UpgradeDatabase_CliValidatesOptionsAndUpgradesRecursively()
    {
        var rootDb = CreateLegacyDatabase(_testDir, "root.txt");
        var childDb = CreateLegacyDatabase(Path.Combine(_testDir, "child"), "child.txt");
        var originalRoot = File.ReadAllText(rootDb);
        var originalChild = File.ReadAllText(childDb);

        var help = RunCli("--help");
        Assert.AreEqual(0, help.ExitCode);
        StringAssert.Contains(help.Output, "--upgrade-db");
        Assert.DoesNotContain("--migrate-hash", help.Output);

        var invalid = RunCli("--upgrade-db", "--check");
        Assert.AreNotEqual(0, invalid.ExitCode);
        StringAssert.Contains(invalid.Output, "Error: --upgrade-db cannot be combined");
        Assert.AreEqual(originalRoot, File.ReadAllText(rootDb));

        var oldOption = RunCli("--migrate-hash");
        Assert.AreNotEqual(0, oldOption.ExitCode);
        Assert.AreEqual(originalRoot, File.ReadAllText(rootDb));

        var result = RunCli("--upgrade-db", "--recursive");
        Assert.AreEqual(0, result.ExitCode, result.Output + result.Errors);
        Assert.AreEqual(originalRoot, File.ReadAllText(rootDb + ".v1.bak"));
        Assert.AreEqual(originalChild, File.ReadAllText(childDb + ".v1.bak"));
        using var root = new DatabaseService(rootDb);
        using var child = new DatabaseService(childDb);
        Assert.AreEqual(2, root.FormatVersion);
        Assert.AreEqual(2, child.FormatVersion);
    }

    [TestMethod]
    public void UpgradeDatabase_CliUpgradesSingleDatabase()
    {
        var dbPath = CreateLegacyDatabase(_testDir, Path.Combine("child", "file.txt"));
        var original = File.ReadAllText(dbPath);

        var result = RunCli("--upgrade-db", "--single-db");

        Assert.AreEqual(0, result.ExitCode, result.Output + result.Errors);
        Assert.AreEqual(original, File.ReadAllText(dbPath + ".v1.bak"));
        Assert.IsFalse(File.Exists(Path.Combine(_testDir, "child", BitCheckConstants.DatabaseFileName)));
        using var db = new DatabaseService(dbPath);
        Assert.AreEqual(2, db.FormatVersion);
    }

    [TestMethod]
    public void UpgradeDatabase_CliBlocksHashMismatch()
    {
        var dbPath = CreateLegacyDatabase(_testDir, "file.txt");
        var original = File.ReadAllText(dbPath);
        File.WriteAllText(Path.Combine(_testDir, "file.txt"), "changed");

        var result = RunCli("--upgrade-db");

        Assert.AreNotEqual(0, result.ExitCode);
        StringAssert.Contains(result.Output, "[BLOCKED]");
        Assert.AreEqual(original, File.ReadAllText(dbPath));
        Assert.IsFalse(File.Exists(dbPath + ".v1.bak"));
    }

    [TestMethod]
    public void Migration_InvalidHashAndUnknownEntryProperty_AreRejected()
    {
        var dbPath = Path.Combine(_testDir, BitCheckConstants.DatabaseFileName);
        foreach (var json in new[]
        {
            "[{\"FileName\":\"file.txt\",\"Hash\":\"BAD\"}]",
            "[{\"FileName\":\"file.txt\",\"Hash\":\"0000000000000000\",\"Extra\":1}]"
        })
        {
            File.WriteAllText(dbPath, json);
            Assert.AreEqual(1, RunAppWithExitCode(Options(migrate: true), _testDir));
            Assert.AreEqual(json, File.ReadAllText(dbPath));
            Assert.IsFalse(File.Exists(dbPath + ".v1.bak"));
        }
    }

    [TestMethod]
    public void NewDatabase_UsesXxh3_LegacyDatabaseRemainsXxhash64()
    {
        File.WriteAllText(Path.Combine(_testDir, "new.txt"), "");
        Assert.AreEqual(0, RunAppWithExitCode(Options(add: true), _testDir));
        var dbPath = Path.Combine(_testDir, BitCheckConstants.DatabaseFileName);
        using (var db = new DatabaseService(dbPath))
        {
            Assert.AreEqual(HashAlgorithms.XxHash3, db.HashAlgorithm);
            Assert.AreEqual("2D06800538D394C2", db.GetFileEntry("new.txt").Hash);
            Assert.AreEqual(0L, db.GetFileEntry("new.txt").SizeBytes);
        }

        File.Delete(dbPath);
        File.WriteAllText(dbPath, "[]");
        Assert.AreEqual(0, RunAppWithExitCode(Options(add: true), _testDir));
        using var legacy = new DatabaseService(dbPath);
        Assert.AreEqual(1, legacy.FormatVersion);
        Assert.AreEqual("EF46DB3751D8E999", legacy.GetFileEntry("new.txt").Hash);
        Assert.AreEqual(0L, legacy.GetFileEntry("new.txt").SizeBytes);
        Assert.StartsWith("[", File.ReadAllText(dbPath));
    }
}
