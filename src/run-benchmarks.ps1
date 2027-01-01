param(
    [switch]$All,
    [switch]$Quick
)

$filter = if ($All) { "*" } else { "*XxHash*" }
$benchmarkArgs = @("--filter", $filter)
if ($Quick) {
    $benchmarkArgs += @("--job", "short")
}

Push-Location $PSScriptRoot
try {
    & dotnet run --project (Join-Path $PSScriptRoot "BitCheck.Benchmarks/BitCheck.Benchmarks.csproj") -c Release -- @benchmarkArgs
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
