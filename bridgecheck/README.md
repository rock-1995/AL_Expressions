# Face particle bridge check

This .NET 6 console test compiles the production particle flow, bridge, face solver
and tear projection code. It reads stock head geometry from standard input.
Unity, the plugin registry and the receiving API are test doubles. The executable
uses the name `AL_FluidDynamics` for reflection tests. Keep it out of the game.

Run from the AL Expressions source root in PowerShell 7.4 or newer with Python,
UnityPy and `GameRoot` set as in `BUILD.md`.

```powershell
dotnet build bridgecheck/Check.csproj -c Release
foreach ($mode in 'normal','--missing','--legacy','--throw') {
    python -B watercheck/geometry/assets.py "$env:GameRoot" |
        dotnet bridgecheck/bin/Release/net6.0/AL_FluidDynamics.dll $mode
    if ($LASTEXITCODE) { throw "Bridge check failed in $mode" }
}
```

Each process starts with a fresh static binding. The same binary mesh stream can
be replayed from an existing `heads.bin` for each run.

| Mode | Checks |
| --- | --- |
| `normal` | Owner and triangle data, lip and eye anchors, profile values, single-drop rejection, independent switches, solver handoff, stream continuity, cleanup and mesh bake counts |
| `--missing` | Unregistered plugin and local rendering |
| `--legacy` | Registered instance whose assembly lacks the bridge API |
| `--throw` | Exceptions during emission, local fallback and recovery on the next successful call |

Submission counts measure calls with visible particles. Actual GPU rendering,
IL2CPP memory access and the receiving fluid simulation require separate tests.
