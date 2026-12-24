# Building AL Expressions

Use Windows, a .NET SDK with the .NET 6 targeting pack, and a local installation of Amanatsu Location 1.0.6 with BepInEx 6 IL2CPP. Generate the BepInEx interop assemblies once before building. Install [AL Action Counter 0.1.2](https://github.com/rock-1995/AL_ActionCounter/releases/tag/v0.1.2) or provide a path to its DLL.

## Build

In PowerShell, start in the directory containing this file and set `GameRoot` to the directory containing `AmanatsuLocation.exe`.

```powershell
$env:GameRoot = 'C:\Games\AmanatsuLocation'
dotnet build src/AL_Expressions.csproj -c Release
```

The build looks for `Assembly-CSharp.dll` in `BepInEx/interop-AmanatsuLocation/interop` and falls back to `BepInEx/interop`. For another layout, set `$env:InteropDir` to the directory containing that assembly before building.

The project looks for `AL_ActionCounter.dll` under `BepInEx/plugins/AL_ActionCounter/` and then `BepInEx/plugins/AL_Expressions/`. To use another copy, set `$env:ActionCounterPath` to the full DLL path before running any build or test. You can also pass `-p:ActionCounterPath="C:\Plugins\AL_ActionCounter.dll"` to a single build.

Copy `src/bin/Release/net6.0/AL_Expressions.dll` to `BepInEx/plugins/AL_Expressions/` with the game closed. Install the counter separately. The build embeds `src/Water/TearMix.bundle` and `src/Particles/Rendering/Beads.bundle`.

## Offline checks

Run these commands in the same shell. The loader check stops after BepInEx resolves dependencies. It does not initialize Unity or run the plugins.

```powershell
dotnet run -c Release --project tests
dotnet run -c Release --project tests --no-build -- --loader src/bin/Release/net6.0
dotnet run -c Release --project eventcheck
```

The loader check stages the counter from the test build together with the compiled expression plugin in a temporary test folder.

### Graphics and mesh checks

Use Python 3 with UnityPy and NumPy, Windows D3D11 WARP and PowerShell 7.4 or newer. The projection check streams binary mesh data through the PowerShell pipeline. The tongue check measures intersections against the outer lip and chin on stock head meshes. Character-specific bone scaling and live animation can change the result.

```powershell
python -B watercheck/shader_check.py
python -B watercheck/length_check.py "$env:GameRoot"
dotnet build watercheck/geometry/Geo.csproj -c Release
python -B watercheck/geometry/assets.py "$env:GameRoot" | dotnet watercheck/geometry/bin/Release/net6.0/Geo.dll
dotnet build particlecheck/Check.csproj -c Release
python -B watercheck/geometry/assets.py "$env:GameRoot" | dotnet particlecheck/bin/Release/net6.0/Check.dll
python -B tests/tongue_geometry.py --lib "$env:GameRoot\lib" --heads 00 01 006_00 007_00 16 --steps 40 --modes raised18
```

After editing `src/Water/TearMix.hlsl`, run `python -B src/Water/build_mix.py "$env:GameRoot"` to regenerate the shader bundle before rebuilding the plugin. The script uses the installed game's Unity serialization layout and compiles both shader stages with the Windows HLSL compiler.

After editing `Beads.hlsl`, run `python -B src/Particles/Rendering/build_beads.py "$env:GameRoot"`. Both shader sources target the D3D11 renderer. The particle check runs the managed solver and geometry generator on the stock meshes with a repeatable motion trace. Its timings exclude Unity skinning, interop, draw submission and GPU execution.

See [the bridge check](bridgecheck/README.md) to test ownership changes, per-drop fallback and cleanup against a simulated fluid plugin. Its output is a test assembly. Distribute only `AL_Expressions.dll` from the main project.

## Optional face fluid API

AL Expressions discovers the registered `local.al.fluidcontinuity` plugin and binds the following public static methods on `AL_FluidDynamics.FaceFluidBridge` once. No reference to the fluid DLL is required at build time.

```csharp
bool IsActive(Character.Human human)
bool TryEmit(Character.Human human, bool tear, int triangleOffset,
    UnityEngine.Vector3 barycentric, float radiusWorld, float volumeScale,
    float viscosity, float slideSpeed, float lifetime, int track)
void Clear(Character.Human human, bool tears, bool saliva)
// Optional in AL Fluid Dynamics 0.1.78 and later
bool HasDrops(Character.Human human)
Character.Human CurrentHuman(Character.Human human)
```

The offset points to the first of three indices in the combined face triangle buffer. The weights follow that index order. Sample the current face pose at those weights. The radius is in game units (ten per metre), volume is a multiplier, speed is in metres per second including the tear speed factor, and lifetime is in seconds. Tracks 1-3 are lip outlets, 4-5 are eye corners and later tracks are lower eyelid outlets. The sender sets viscosity to zero for all tears and samples it once per saliva drop. The receiver should preserve zero viscosity. Returning true transfers ownership of that drop. Returning false leaves it with the local solver.

`HasDrops` reports live and queued face drops after the sender's nominal lifetime expires. `CurrentHuman` follows a character across high and low detail models. Existing versions without these two methods still use the original transfer API.

For water gun hits, call `AL_Expressions.WaterWash.Apply(Character.Human human, UnityEngine.RenderTexture mask, bool visible)` on the main thread. The caller retains the face UV0 texture. Positive alpha gives the water amount. Visible water replaces covered pixels in the private trail. Hidden water limits their liquid amount to the water remaining after one evaporation step. Dry pixels are unaffected.

## Source layout

- `src/Events` identifies motion phases, participants and contacts.
- [AL Action Counter](https://github.com/rock-1995/AL_ActionCounter) tracks per-scene and per-save counts and writes the save companion files.
- `src/Expression.cs` handles reaction probabilities, timing and interpolation.
- `src/Tuning.cs` defines configuration keys, ranges, defaults and descriptions.
- `src/Visuals.cs` applies reversible material changes and facial poses.
- `src/Water` projects outlets onto the face and handles tear opacity, flow and evaporation.
- `src/Particles` samples the live face mesh, simulates drops and builds the transparent surface geometry.
