param([string]$SptRoot = $env:SPT_ROOT)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path "$PSScriptRoot/../..").Path
if (-not $SptRoot) { $SptRoot = Join-Path $repo 'refs/4.1' }
$managed = "$SptRoot/EscapeFromTarkov_Data/Managed"
$core = "$SptRoot/BepInEx/core"
$plugins = "$SptRoot/BepInEx/plugins"
$build = "$repo/Orbit/bin/Release/netstandard2.1"
# Use the desktop CLR for Harmony's standalone test process, even when called from PowerShell 7.
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$sdk = (dotnet --list-sdks | Select-Object -Last 1)
if ($sdk -notmatch '^([^ ]+) \[(.+)\]$') { throw 'Could not locate the .NET SDK compiler' }
$compiler = Join-Path $Matches[2] "$($Matches[1])/Roslyn/bincore/csc.dll"
$exe = Join-Path (New-Item -ItemType Directory -Force "$PSScriptRoot/bin").FullName 'ManagedHandoff.exe'
dotnet $compiler /nologo /noconfig /nostdlib "/out:$exe" "/r:$framework/mscorlib.dll" "/r:$framework/System.dll" "/r:$framework/System.Core.dll" "/r:$managed/netstandard.dll" "/r:$managed/Assembly-CSharp.dll" "/r:$managed/UnityEngine.CoreModule.dll" "/r:$core/0Harmony.dll" "$PSScriptRoot/Program.cs"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& $exe "$plugins/DrakiaXYZ-BigBrain.dll" "$build/ORBIT.dll" $core "$plugins/spt" $plugins $managed
exit $LASTEXITCODE
