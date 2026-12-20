param([string]$SptRoot = $env:SPT_ROOT)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path "$PSScriptRoot/../..").Path
if (-not $SptRoot) { $SptRoot = Join-Path $repo 'refs/4.1' }
$managed = "$SptRoot/EscapeFromTarkov_Data/Managed"
$core = "$SptRoot/BepInEx/core"
$plugins = "$SptRoot/BepInEx/plugins"
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$sdk = dotnet --list-sdks | Select-Object -Last 1
if ($sdk -notmatch '^([^ ]+) \[(.+)\]$') { throw 'Could not locate the .NET SDK compiler' }
$compiler = Join-Path $Matches[2] "$($Matches[1])/Roslyn/bincore/csc.dll"
$exe = Join-Path (New-Item -ItemType Directory -Force "$PSScriptRoot/bin").FullName 'SniperDecisions.exe'
$references = @("$framework/mscorlib.dll","$framework/System.dll","$framework/System.Core.dll","$managed/netstandard.dll",
    "$managed/Assembly-CSharp.dll","$managed/UnityEngine.CoreModule.dll","$managed/UnityEngine.AIModule.dll","$core/0Harmony.dll","$core/Mono.Cecil.dll")
dotnet $compiler /nologo /noconfig /nostdlib "/out:$exe" ($references | ForEach-Object { "/r:$_" }) "$PSScriptRoot/SniperDecisions.cs" "$repo/Orbit/Patches/SniperSainDecisionPatch.cs" "$repo/Orbit/Patches/SniperSainAlertPatch.cs"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
# Give each decision signature its own process and its own shared enums.
foreach ($folder in @("$repo/refs/4.1/BepInEx/plugins/SAIN","$plugins/SAIN") | Select-Object -Unique) {
    & $exe $folder $core "$plugins/spt" $plugins $managed
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
