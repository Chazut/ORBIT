param([string]$SptRoot = $env:SPT_ROOT)
$ErrorActionPreference = 'Stop'
$previous = $env:SPT_ROOT
try {
    if ($SptRoot) { $env:SPT_ROOT = (Resolve-Path -LiteralPath $SptRoot).Path }
    dotnet run --project "$PSScriptRoot/ManagedHandoffRegression.csproj" -c Release
    exit $LASTEXITCODE
} finally {
    $env:SPT_ROOT = $previous
}
