#!/usr/bin/env bash
set -euo pipefail

usage() {
    echo "Usage: $0 [linux-x64|linux-arm64|osx-x64|osx-arm64]"
    echo "Without an argument, builds for the current macOS or Linux system."
}

if [[ $# -gt 1 ]]; then
    usage >&2
    exit 1
fi

if [[ ${1:-} == "-h" || ${1:-} == "--help" ]]; then
    usage
    exit 0
fi

case "$(uname -s)" in
    Linux) os=linux ;;
    Darwin) os=osx ;;
    *) echo "Unsupported operating system; use macOS or Linux." >&2; exit 1 ;;
esac

case "$(uname -m)" in
    x86_64|amd64) arch=x64 ;;
    arm64|aarch64) arch=arm64 ;;
    *) echo "Unsupported host architecture: $(uname -m)" >&2; exit 1 ;;
esac

host_runtime="$os-$arch"
runtime="${1:-$host_runtime}"
case "$runtime" in
    linux-x64|linux-arm64|osx-x64|osx-arm64) ;;
    *) echo "Unsupported runtime: $runtime" >&2; usage >&2; exit 1 ;;
esac

if ! command -v dotnet >/dev/null 2>&1; then
    echo "The .NET 10 SDK is required to build BitCheck." >&2
    exit 1
fi

script_dir="$(cd "$(dirname "$0")" && pwd -P)"
project="$script_dir/BitCheck/BitCheck.csproj"
output_dir="$script_dir/BitCheck/bin/Release/publish/$runtime"
executable="$output_dir/BitCheck"

echo "Building BitCheck for $runtime..."
dotnet publish "$project" -c Release -r "$runtime" --self-contained true -o "$output_dir"

if [[ ! -x "$executable" ]]; then
    echo "Build failed: executable not found or not executable: $executable" >&2
    exit 1
fi

if [[ "$runtime" == "$host_runtime" ]]; then
    echo "Testing the executable..."
    "$executable" --help
else
    echo "Skipping executable test for non-native target $runtime."
fi

echo "Build successful: $executable"
