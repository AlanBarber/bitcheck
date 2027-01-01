# BitCheck - Data Integrity Monitor

[![GitHub Release](https://img.shields.io/github/v/release/alanbarber/bitcheck)](https://github.com/AlanBarber/bitcheck/releases)
[![GitHub Actions Workflow Status](https://img.shields.io/github/actions/workflow/status/alanbarber/bitcheck/release.yml)](https://github.com/AlanBarber/bitcheck/actions/workflows/release.yml)
[![GitHub Downloads (all assets, all releases)](https://img.shields.io/github/downloads/alanbarber/bitcheck/total)](https://github.com/AlanBarber/bitcheck/releases)
[![GitHub License](https://img.shields.io/github/license/alanbarber/bitcheck)](https://github.com/AlanBarber/bitcheck/blob/main/LICENSE)

---

**Monitor your data for silent corruption (bitrot) with automated file integrity checking.**

BitCheck is a fast, cross-platform CLI tool that detects file corruption by tracking file hashes over time. Perfect for monitoring important documents, photos, backups, and archives for gradual data degradation.

## Why BitCheck?

- 🛡️ **Detect corruption early** - Find bitrot before it's too late
- ⚡ **Lightning fast** - Uses XXH3 for new databases and supports legacy XXHash64 databases
- 🎯 **Simple to use** - Just a few commands: add, check, update, delete
- 🧠 **Smart checking** - Automatically distinguishes intentional edits from corruption
- 🔒 **Safe & reliable** - Gracefully handles locked files and permission issues
- 📁 **Per-directory tracking** - Each folder maintains its own database
- 🌍 **Cross-platform** - Works on Windows, Linux, and macOS

## Quick Start

Download the executable for your platform from the [releases page](https://github.com/AlanBarber/bitcheck/releases). See the [installation guide](docs/INSTALLATION.md) for suggested locations and PATH setup.

```bash
# Run from the directory you want to monitor
bitcheck --add --recursive
bitcheck --check --recursive
```

BitCheck detects corruption but does not repair it; keep independent backups of your files and databases. The default check can update baselines for files it considers intentionally modified. Use `--strict` to report all hash mismatches.

## Migrating 1.x databases

Existing databases keep using XXHash64 until explicitly upgraded. The upgrade verifies tracked files and creates `.bitcheck.db.v1.bak` beside each migrated database. Keep these backups until verification is complete and rollback is no longer needed. Read the [migration guide](docs/MIGRATION.md) before upgrading.

## Documentation

The [documentation site](https://alanbarber.github.io/bitcheck/) will be available after GitHub Pages is configured. You can also browse the guides in this repository:

- [Installation](docs/INSTALLATION.md)
- [User guide](docs/USER_GUIDE.md) and [usage examples](docs/USAGE_EXAMPLES.md)
- [Migrating 1.x databases](docs/MIGRATION.md)
- [Building from source](docs/BUILD_INSTRUCTIONS.md), [testing](docs/TESTING.md), and [releasing](docs/RELEASE_PROCESS.md)
- [Developer guide](docs/DEVELOPMENT.md) and [documentation site development](docs/DOCUMENTATION.md)

## License

ISC License - see [LICENSE](LICENSE) file for details.
