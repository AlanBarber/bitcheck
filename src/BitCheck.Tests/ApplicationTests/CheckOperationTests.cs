using BitCheck.Application;
using BitCheck.Database;
using System.Globalization;

namespace BitCheck.Tests.ApplicationTests
{
    [TestClass]
    public class CheckOperationTests : ApplicationTestBase
    {
        private static AppOptions SizeOptions(bool add = false, bool check = false, bool update = false, bool timestamps = false, bool strict = false) =>
            new(false, add, update, check, false, strict, timestamps, true, null, false, false, false);

        [TestMethod]
        public void Add_StoresEmptyAndLargeFileSizes()
        {
            File.WriteAllBytes(Path.Combine(_testDir, "empty.bin"), Array.Empty<byte>());
            File.WriteAllBytes(Path.Combine(_testDir, "large.bin"), new byte[1_234_567]);

            Assert.AreEqual(0, RunAppWithExitCode(SizeOptions(add: true), _testDir));

            using var db = new DatabaseService(Path.Combine(_testDir, BitCheckConstants.DatabaseFileName));
            Assert.AreEqual(0L, db.GetFileEntry("empty.bin").SizeBytes);
            Assert.AreEqual(1_234_567L, db.GetFileEntry("large.bin").SizeBytes);
        }

        [TestMethod]
        public void CheckAndUpdate_ReportsPreviousAndCurrentSizesWithCommas()
        {
            var filePath = Path.Combine(_testDir, "data.bin");
            File.WriteAllBytes(filePath, new byte[1_234]);
            RunApp(SizeOptions(add: true), _testDir);
            File.WriteAllBytes(filePath, new byte[5_678]);

            using var output = new StringWriter();
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                Assert.AreEqual(0, RunAppWithExitCode(SizeOptions(check: true, update: true, strict: true), _testDir, output));
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }

            StringAssert.Contains(output.ToString(), "Expected size: 1,234 bytes");
            StringAssert.Contains(output.ToString(), "Current size:  5,678 bytes");
            using var db = new DatabaseService(Path.Combine(_testDir, BitCheckConstants.DatabaseFileName));
            Assert.AreEqual(5_678L, db.GetFileEntry("data.bin").SizeBytes);
        }

        [TestMethod]
        public void Check_LeavesUnknownSizeUnknown_AndReportsItOnMismatch()
        {
            var filePath = Path.Combine(_testDir, "data.bin");
            var dbPath = Path.Combine(_testDir, BitCheckConstants.DatabaseFileName);
            File.WriteAllBytes(filePath, new byte[4]);
            RunApp(SizeOptions(add: true), _testDir);
            using (var db = new DatabaseService(dbPath))
            {
                var entry = db.GetFileEntry("data.bin");
                entry.SizeBytes = null;
                db.UpdateFileEntry(entry);
            }
            Assert.AreEqual(0, RunAppWithExitCode(SizeOptions(check: true), _testDir));
            Assert.AreEqual(0, RunAppWithExitCode(SizeOptions(update: true), _testDir));
            using (var db = new DatabaseService(dbPath))
                Assert.IsNull(db.GetFileEntry("data.bin").SizeBytes);

            File.WriteAllBytes(filePath, new byte[1_001]);
            using var output = new StringWriter();
            Assert.AreEqual(1, RunAppWithExitCode(SizeOptions(check: true, strict: true), _testDir, output));
            StringAssert.Contains(output.ToString(), "Expected size: Unknown");
            StringAssert.Contains(output.ToString(), "Current size:  1,001 bytes");
            using var unchanged = new DatabaseService(dbPath);
            Assert.IsNull(unchanged.GetFileEntry("data.bin").SizeBytes);
        }

        [TestMethod]
        public void Check_Reports64BitBaselineSize()
        {
            var filePath = Path.Combine(_testDir, "data.bin");
            var dbPath = Path.Combine(_testDir, BitCheckConstants.DatabaseFileName);
            File.WriteAllBytes(filePath, new byte[1]);
            RunApp(SizeOptions(add: true), _testDir);
            using (var db = new DatabaseService(dbPath))
            {
                var entry = db.GetFileEntry("data.bin");
                entry.SizeBytes = 5_000_000_000;
                db.UpdateFileEntry(entry);
            }
            File.WriteAllBytes(filePath, new byte[2]);

            using var output = new StringWriter();
            Assert.AreEqual(1, RunAppWithExitCode(SizeOptions(check: true, strict: true), _testDir, output));
            StringAssert.Contains(output.ToString(), "Expected size: 5,000,000,000 bytes");
            using var unchanged = new DatabaseService(dbPath);
            Assert.AreEqual(5_000_000_000L, unchanged.GetFileEntry("data.bin").SizeBytes);
        }

        [TestMethod]
        public void Check_AutomaticHashUpdate_UpdatesSize()
        {
            var filePath = Path.Combine(_testDir, "data.bin");
            var dbPath = Path.Combine(_testDir, BitCheckConstants.DatabaseFileName);
            File.WriteAllBytes(filePath, new byte[4]);
            RunApp(SizeOptions(add: true), _testDir);
            File.WriteAllBytes(filePath, new byte[10]);
            using (var db = new DatabaseService(dbPath))
            {
                var entry = db.GetFileEntry("data.bin");
                entry.CreatedDate = default;
                db.UpdateFileEntry(entry);
            }

            Assert.AreEqual(0, RunAppWithExitCode(SizeOptions(check: true), _testDir));
            using var updated = new DatabaseService(dbPath);
            Assert.AreEqual(10L, updated.GetFileEntry("data.bin").SizeBytes);
        }

        [TestMethod]
        public void MissingFiles_WithCheckOnly_RetainEntries()
        {
            var filePath = Path.Combine(_testDir, "orphan.txt");
            File.WriteAllText(filePath, "data");

            var addOptions = new AppOptions(
                Recursive: false,
                Add: true,
                Update: false,
                Check: false,
                Verbose: false,
                Strict: false,
                Timestamps: false,
                SingleDatabase: true,
                File: null,
                Delete: false,
                Info: false,
                List: false);

            RunApp(addOptions, _testDir);

            File.Delete(filePath);

            var checkOptions = new AppOptions(
                Recursive: false,
                Add: false,
                Update: false,
                Check: true,
                Verbose: false,
                Strict: false,
                Timestamps: false,
                SingleDatabase: true,
                File: null,
                Delete: false,
                Info: false,
                List: false);

            RunApp(checkOptions, _testDir);

            var dbPath = Path.Combine(_testDir, BitCheckConstants.DatabaseFileName);
            using var db = new DatabaseService(dbPath);
            var entry = db.GetFileEntry(Path.GetFileName(filePath));
            Assert.IsNotNull(entry, "Entry should remain when update is false");
            Assert.AreEqual(4L, entry.SizeBytes);
        }
    }
}