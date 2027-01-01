# Developer Guide

### Technical Details

- **Hash Algorithm**: XXH3-64 for new databases; XXHash64 for legacy databases (both non-cryptographic)
- **Database**: JSON with in-memory Dictionary cache
- **Concurrency**: Thread-safe with lock-based synchronization
- **Platform**: Cross-platform (.NET 10.0)
- **Testing**: MSTest framework

### Build from Source

Requires .NET 10.0 SDK:

```bash
# Clone repository
git clone https://github.com/alanbarber/bitcheck.git
cd bitcheck

# Build
dotnet build -c Release src/BitCheck.sln

# Run tests
dotnet test src/BitCheck.sln

# Publish self-contained executable
dotnet publish src/BitCheck/BitCheck.csproj -c Release -r win-x64 --self-contained
```

### Test Coverage

The project includes tests covering:
- Application logic and integration scenarios
- Database operations (CRUD, persistence, caching)
- File system utilities and access validation
- File hashing and legacy-to-XXH3 migration
- Hidden file and directory filtering (cross-platform)
- File access and error handling (locked files, permissions, I/O errors)
- Missing file detection and removal
- Single file mode operations
- Info and list query modes
- Data models and validation

### Performance Characteristics

- **Hashing speed**: Run the benchmark project to measure performance on your hardware
- **Memory usage**: Minimal per-file overhead
- **Lookup time**: O(1) dictionary lookups
- **Startup time**: Database entries are loaded when the database is opened
- **Disk-bound**: Performance primarily limited by disk read speed, not CPU

### Operation Logic

**Add Mode (`--add`)**
- New files: Added to database with current hash
- Existing files: Skipped (unless combined with other modes)

**Check Mode (`--check`)**
- New files: Skipped (use `--add` to include them)
- Existing files: Hash computed and compared
  - Match: Updates `LastCheckDate` (silent unless `--verbose`)
  - Hash mismatch: Reports both hashes and their byte counts

**Update Mode (`--update`)**
- Standalone: Updates hash for any file that differs from database
- With `--check`: Only updates after reporting mismatch
- New files: Skipped (use `--add` to include them)

### Database Format

- **File**: `.bitcheck.db` (JSON format, hidden on Unix-like systems)
- **Location**: One per directory
- **Auto-flush**: Changes saved automatically
- **Persistence**: Writes use a flushed temporary file and same-directory replacement.
  Atomicity depends on filesystem support; directory metadata is not explicitly
  flushed, so power-loss durability is not guaranteed.
- **File sizes**: The hash baseline includes the number of bytes hashed.
  Hash mismatches report the expected and current sizes with comma grouping.
  Existing entries without a stored size report `Unknown` until their hash
  is updated; matching checks and timestamp-only updates do not backfill it.
  Migration records sizes when it replaces the legacy hashes.

**Version 2 structure** (legacy databases are arrays of entries without an envelope):
```json
{
  "FormatVersion": 2,
  "HashAlgorithm": "XXH3-64",
  "Entries": [{
    "FileName": "document.pdf",
    "Hash": "0123456789ABCDEF",
    "SizeBytes": 1234567,
    "HashDate": "2025-11-05T12:00:00Z",
    "LastCheckDate": "2025-11-05T12:30:00Z",
    "LastModified": "2025-11-05T11:45:00Z",
    "CreatedDate": "2025-11-01T10:00:00Z"
  }]
}
```

**Fields:**
- `FileName`: Name of the file (not full path)
- `Hash`: 64-bit digest in big-endian byte order as 16 uppercase hexadecimal
  characters (XXH3 uses the default seed 0)
- `SizeBytes`: Optional nonnegative byte count associated with the stored hash
- `HashDate`: When the hash was computed or last updated
- `LastCheckDate`: When the file was last checked for integrity
- `LastModified`: File system modification date (LastWriteTimeUtc)
- `CreatedDate`: File system creation date (CreationTimeUtc) - always tracked, verified only with `--timestamps`

Older BitCheck binaries may reject entries with `SizeBytes` or discard the
field when rewriting legacy databases. Use a current binary to preserve sizes.

### Documentation

Additional documentation:

- [Build Instructions](BUILD_INSTRUCTIONS.md) - How to build from source
- [Release Process](RELEASE_PROCESS.md) - Creating GitHub releases
- [Testing Guide](TESTING.md) - Running and writing tests
- [Usage Examples](USAGE_EXAMPLES.md) - Detailed usage scenarios
- [Documentation Site](DOCUMENTATION.md) - Previewing and publishing the site

### Contributing

Contributions are welcome! Please ensure:
- All tests pass (`dotnet test`)
- Code follows existing style
- New features include tests
- Documentation is updated

