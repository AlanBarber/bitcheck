# BitCheck

**Find silent file corruption before it reaches your only good copy.**

Files can go bad without any warning. A failing drive, a flaky cable, or plain
bitrot can change a photo or document you haven't opened in years. If nobody
notices, your backups may eventually hold nothing but the damaged version.

BitCheck records a fingerprint of each file and tells you when the contents no
longer match, so you can restore a good copy while you still have one.

**[Get started in three steps](#quick-start)** ·
**[Download the latest release](https://github.com/AlanBarber/bitcheck/releases)**

## Why BitCheck?

| Feature | What you get |
|---|---|
| **One file, no setup** | A self-contained executable. No .NET runtime, services, or configuration files to install. |
| **Fast** | New databases use XXH3-64, so speed is usually limited by your disk. |
| **Smart about edits** | Tells apart files you changed from files that changed without a new modification date. |
| **Leaves your files alone** | Your files are only read. BitCheck writes just its own database files. |
| **Easy to automate** | Returns a nonzero exit code for unresolved mismatches and missing files. |
| **Cross-platform** | Runs on Windows, Linux, and macOS. |

It's a good fit for photo and video libraries, document archives, media
collections, backup drives, and NAS shares.

## Quick start

### 1. Install

**Linux (x64)**

```bash
curl -fLO https://github.com/AlanBarber/bitcheck/releases/latest/download/bitcheck-linux-x64
sudo install -m 755 bitcheck-linux-x64 /usr/local/bin/bitcheck
```

**macOS (Apple Silicon; use `bitcheck-osx-x64` on Intel)**

```bash
curl -fLO https://github.com/AlanBarber/bitcheck/releases/latest/download/bitcheck-osx-arm64
sudo mkdir -p /usr/local/bin
sudo install -m 755 bitcheck-osx-arm64 /usr/local/bin/bitcheck
```

**Windows (PowerShell)**

```powershell
Invoke-WebRequest https://github.com/AlanBarber/bitcheck/releases/latest/download/bitcheck-win-x64.exe -OutFile bitcheck.exe
.\bitcheck.exe --version
```

On Windows, follow the [installation guide](INSTALLATION.md) to add BitCheck to
your `PATH`, so you can run `bitcheck` from any folder. The guide also covers
installing without administrator access.

### 2. Record your files

Go to the folder you want to protect and create the baseline:

```bash
bitcheck --add --recursive
```

BitCheck creates a hidden `.bitcheck.db` file in each folder. Hidden files and
folders are skipped.

### 3. Check them regularly

```bash
bitcheck --check --recursive
```

If a file's contents changed but its modification date didn't, you'll see
something like this:

```text
[MISMATCH] data.xlsx
  Expected hash: 0123456789ABCDEF
  Got hash:      FEDCBA9876543210
  Expected size: 1,234,567 bytes
  Current size:  1,234,567 bytes
  File modification date unchanged: 2025-11-05 12:00:00 UTC
  Possible corruption detected!
  Last successful check: 2025-11-06 08:30:00 UTC
```

Restore that file from a known good backup, then check again.

> **Archives that should never change:** by default, a changed file with a new
> modification date is treated as an intentional edit, and its stored hash is
> updated. Add `--strict` to report every mismatch instead.

## Common tasks

| I want to... | Command |
|---|---|
| Add new files and check existing ones | `bitcheck --add --check --recursive` |
| Check an archive that should never change | `bitcheck --check --recursive --strict` |
| Accept changes I've reviewed | `bitcheck --update --recursive` |
| Keep one database for a whole folder tree | `bitcheck --add --recursive --single-db` |
| Check a single file | `bitcheck --file photo.jpg --check` |
| Skip temporary files | `bitcheck --add --recursive --ignore-pattern "*.tmp"` |
| See what's being tracked | `bitcheck --list --recursive` |

`--update` also removes entries for missing files, so review the results of a
check first. If you create a database with `--single-db`, use that option on
every later run.

## Run it on a schedule

For example, this `cron` entry checks an archive every Sunday at 2 AM and saves
the results to a log:

```text
0 2 * * 0 cd /data/archive && /usr/local/bin/bitcheck --check --recursive --strict >> "$HOME/bitcheck.log" 2>&1
```

See [usage examples](USAGE_EXAMPLES.md) for more scripts and scenarios.

## Upgrading from 1.x?

Existing databases keep working with XXHash64 until you choose to upgrade them.
Read the [migration guide](MIGRATION.md) first: older versions of BitCheck must
not open an upgraded database.

## Keep backups

BitCheck **detects** corruption; it doesn't repair it. Keep independent backups
of your files and databases.

## Learn more

- [Installation](INSTALLATION.md): suggested locations and `PATH` setup
- [User guide](USER_GUIDE.md): every option and how checking works
- [Usage examples](USAGE_EXAMPLES.md): real-world scenarios
- [Developer guide](DEVELOPMENT.md) and [documentation site](DOCUMENTATION.md): for contributors
