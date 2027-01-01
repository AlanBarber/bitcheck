# BitCheck Quick Start Guide

New databases use XXH3-64. Existing 1.x databases continue to use XXHash64
until explicitly migrated. Normal runs notify you when they open an older database.
See [Migrating 1.x databases](README.md#migrating-1x-databases)
before upgrading an existing database; older BitCheck versions must not open
the migrated format. Upgrades keep a `.bitcheck.db.v1.bak` beside each
upgraded database; retain it until you've verified your files and no longer
need to roll back.

## 5-Minute Setup

### 1. Download and Install

Download the executable for your platform and follow the
[installation instructions](README.md#2-install) for suggested locations and
PATH setup. You can also build from source; see the
[build instructions](docs/BUILD_INSTRUCTIONS.md).

### 2. First Use - Protect Your Files

```bash
# Navigate to the folder you want to protect (use a Windows path on Windows)
cd /path/to/important-data

# Create initial database
bitcheck --add --recursive

# Output:
# BitCheck - Data Integrity Monitor
# Mode: Add 
# Recursive: True
# 
# 
# Directory: C:\ImportantData
# [ADD] document.pdf
# [ADD] photo.jpg
# 
# Directory: C:\ImportantData\Photos
# [ADD] vacation.jpg
# [ADD] family.png
# 
# Directory: C:\ImportantData\Documents
# [ADD] report.pdf
# [ADD] data.xlsx
# ...
# 
# === Summary ===
# Files processed: 150
# Files added: 150
# Files skipped: 0
# Total bytes read: 1.23 GB
# Time elapsed: 00:00:00
```

### 3. Regular Check (Weekly/Monthly)

```bash
cd /path/to/important-data
bitcheck --check --recursive

# Output if all OK:
# === Summary ===
# Files processed: 150
# Files checked: 150
# Mismatches: 0
# Files skipped: 0
# Total bytes read: 1.23 GB
# Time elapsed: 00:00:00

# Output if corruption detected:
# 
# 
# Directory: C:\ImportantData\Documents
# [MISMATCH] data.xlsx
#   Expected hash: 0123456789ABCDEF
#   Got hash:      FEDCBA9876543210
#   Expected size: 1,234,567 bytes
#   Current size:  1,235,000 bytes
#   File modification date unchanged: 2025-11-05 12:00:00 UTC
#   Possible corruption detected!
#   Last successful check: 2025-11-06 08:30:00 UTC
# 
# === Summary ===
# Files processed: 150
# Files checked: 150
# Mismatches: 1
# Files skipped: 0
# Total bytes read: 1.23 GB
# Time elapsed: 00:00:00
# 
# WARNING: 1 file(s) failed integrity check!
```

Hash mismatches show the stored and current sizes in bytes. Older entries
without a recorded size show `Unknown` until their stored hash is updated.

## Common Commands

```bash
# Initial setup
bitcheck --add --recursive

# Check for corruption
bitcheck --check --recursive

# Add new files to existing database
bitcheck --add

# Update hashes after editing files
bitcheck --check --update

# See everything (debugging)
bitcheck --check --verbose

# Use single database for entire tree (easier management)
bitcheck --add --recursive --single-db
bitcheck --check --recursive --single-db

# Process a single file
bitcheck --file myfile.txt --add
bitcheck --file myfile.txt --check
bitcheck --file myfile.txt --update
bitcheck --file myfile.txt --delete   # Remove from database only
bitcheck --file myfile.txt --info     # Show file status

# List tracked files
bitcheck --list                       # Current directory
bitcheck --list --recursive           # All directories
bitcheck --list --single-db           # Single database mode

# Ignore parity/temp files (via .bitcheckignore or inline patterns)
bitcheck --add --recursive --ignore-pattern *.par2 --ignore-pattern *.tmp
```

## What Gets Created

### Normal Mode (Default)
```
YourFolder/
├── .bitcheck.db          ← Database file (hidden on Unix)
├── file1.txt
├── file2.txt
└── SubFolder/
    ├── .bitcheck.db      ← Separate database for subfolder
    └── file3.txt
```

### Single Database Mode (`--single-db`)
```
YourFolder/
├── .bitcheck.db          ← Single database for all files
├── file1.txt
├── file2.txt
└── SubFolder/
    └── file3.txt         ← No separate database needed
```

**Normal mode:** Each directory gets its own database  
**Single database mode:** One database in root tracks all files with relative paths

**Important:** Keep the `.bitcheck.db` files with your data!

## Automation

### Windows Task Scheduler

1. Open Task Scheduler
2. Create Basic Task
3. Name: "BitCheck Weekly"
4. Trigger: Weekly
5. Action: Start a program
6. Program: `C:\path\to\BitCheck.exe`
7. Arguments: `--check --recursive`
8. Start in: `C:\ImportantData`

### Linux Cron

```bash
# Edit crontab
crontab -e

# Add line (check every Sunday at 2 AM)
0 2 * * 0 cd /data/important && /usr/local/bin/bitcheck --check --recursive
```

## Troubleshooting

### "Error: At least one operation must be specified"

You need to use at least one of: `--add`, `--check`, `--update`, or `--delete` (with `--file`)

```bash
# Wrong
bitcheck --recursive

# Right
bitcheck --check --recursive

# For single file delete
bitcheck --file myfile.txt --delete
```

### "Could not compute hash"

File is locked or inaccessible. Use `--verbose` to see which files:

```bash
bitcheck --check --verbose
```

### Want to start over

```bash
# Delete database and recreate
del .bitcheck.db
bitcheck --add --recursive
```

## Tips

1. **Run initial setup once** - `--add --recursive` to baseline all files
2. **Schedule regular checks** - Weekly or monthly `--check --recursive`
3. **Keep databases** - Don't delete `.bitcheck.db` files
4. **Backup databases** - Include them in your backups
5. **Use verbose sparingly** - Only for debugging
6. **Use `--single-db` for archives** - Easier to manage one database for backup sets or portable collections
7. **Be consistent** - If you start with `--single-db`, always use it for that directory
8. **Use `--file` for targeted operations** - Process specific files without scanning directories
9. **Use `--delete` to clean up** - Remove obsolete entries from database without deleting actual files
10. **Use `--info` to check status** - See if a file is tracked and its database details
11. **Use `--list` to audit** - See all files currently tracked in the database
12. **Use `--ignore-pattern` or `.bitcheckignore`** - Skip parity files, temp files, or other clutter from tracking

## Help

```bash
bitcheck --help
```

## Documentation

- **README.md** - Complete user guide
- **USAGE_EXAMPLES.md** - Detailed scenarios with output
- **OPERATION_LOGIC.md** - How the flags work together
- **PERSISTENCE_COMPARISON.md** - Database performance analysis

## That's It!

You're now protecting your files from bitrot. Run checks regularly to detect corruption early.

**Remember:** BitCheck detects corruption, it doesn't fix it. Keep backups!
