# Fika exfil regression checks for SPT 5

Build ORBIT with a matching Fika installation so that the client DLL contains the
`ORBIT.Fika.Integration.dll` resource. Run the harness once per matching installation.

```powershell
$env:SPT_ROOT = 'D:\Games\SPT5'
dotnet run -c Release --project tests/FikaExfilRegression
```

The harness takes `ORBIT_CLIENT_DLL` and `FIKA_DLL` overrides. With no overrides it reads
`BepInEx/plugins/ORBIT/ORBIT.dll` and `BepInEx/plugins/Fika/Fika.Core.dll`. Exit code 2
indicates a missing fixture and does not count as a successful test. You can also pass
the root, client DLL, Fika DLL and optional expected assembly version explicitly after
`--`. The checks load the supplied assemblies and cover patch injection, rollback, packet
registration and scene cleanup. They do not run a multiplayer raid.
