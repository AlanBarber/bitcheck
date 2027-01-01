# Installation

## Quick Start

### 1. Download

Get the latest release for your platform from the [Releases page](https://github.com/alanbarber/bitcheck/releases):

| Platform | Download |
|----------|----------|
| Windows | `bitcheck-win-x64.exe` |
| Linux | `bitcheck-linux-x64` |
| macOS (Intel) | `bitcheck-osx-x64` |
| macOS (Apple Silicon) | `bitcheck-osx-arm64` |

### 2. Install

The following are suggested locations, not requirements. Run the commands
from the directory containing the downloaded release.

**Linux:** Install for all users in `/usr/local/bin`:

```bash
sudo mkdir -p /usr/local/bin
sudo install -m 755 ./bitcheck-linux-x64 /usr/local/bin/bitcheck
```

**macOS:** `/usr/local/bin` is also a suitable location for a manually
installed executable:

```bash
sudo mkdir -p /usr/local/bin
sudo install -m 755 ./bitcheck-osx-arm64 /usr/local/bin/bitcheck
```

For an Intel Mac, use `bitcheck-osx-x64` instead. On either system, make sure
`/usr/local/bin` is on your `PATH`. If it is not, add
`export PATH="/usr/local/bin:$PATH"` to your shell configuration
(`~/.zshrc` for zsh or `~/.bashrc` for bash) and reopen your terminal.

For a per-user Linux or macOS install without `sudo`, use `~/.local/bin`
instead, for example:

```bash
mkdir -p "$HOME/.local/bin"
install -m 755 ./bitcheck-linux-x64 "$HOME/.local/bin/bitcheck"
```

Use your platform's downloaded filename. If needed, add
`export PATH="$HOME/.local/bin:$PATH"` to your shell configuration.

**Windows:** A per-user location is `%LOCALAPPDATA%\Programs\BitCheck`. In
PowerShell:

```powershell
$installDir = Join-Path $env:LOCALAPPDATA "Programs\BitCheck"
New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Copy-Item .\bitcheck-win-x64.exe (Join-Path $installDir "bitcheck.exe")
$env:Path += ";$installDir"  # Current PowerShell session only
```

To make `bitcheck` available in future terminals, add that directory to your
user `Path` in Windows Environment Variables, then open a new terminal.
For all users, `C:\Program Files\BitCheck` is an alternative; copying there
and updating the system `Path` require administrator access.

Verify the installation with `bitcheck --help`. Release executables can also
be run directly without installing them.

### 3. Start Monitoring Your Files

```bash
# Add all files in current directory to database
bitcheck --add --recursive

# Check for corruption
bitcheck --check --recursive
```

That's it! BitCheck will create a `.bitcheck.db` file in each directory to track file integrity.

