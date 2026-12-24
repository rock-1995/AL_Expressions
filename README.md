# AL Expressions

AL Expressions adds facial reactions to Amanatsu Location. Blush follows the red gauge, tear streams follow the surface of the face, and eye and mouth movements respond to the current animation. The required [AL Action Counter](https://github.com/rock-1995/AL_ActionCounter) plugin tracks each character's progress during a scene and across saved sessions.

## Installation

This release targets **Amanatsu Location 1.0.6** on Windows with **BepInEx 6 IL2CPP**. The tear shader uses Direct3D 11.

1. Close the game. Install [AL Action Counter 0.1.2](https://github.com/rock-1995/AL_ActionCounter/releases/tag/v0.1.2) if you do not already have it. An existing `AL_ActionCounter.dll` in the AL Expressions folder works as well. Keep one copy of each plugin under `BepInEx/plugins/`.
2. Download `AL_Expressions-0.1.12.zip` from [Releases](https://github.com/rock-1995/AL_Expressions/releases/tag/v0.1.12).
3. Extract the archive into the folder containing `AmanatsuLocation.exe`. The plugin file should be at `BepInEx/plugins/AL_Expressions/AL_Expressions.dll`.
4. Start the game. Check the BepInEx log for `AL Expressions 0.1.12 loaded`.

Both D3D11 shaders are embedded in the plugin. [AL Fluid Dynamics](https://github.com/rock-1995/AL_FluidDynamics) is optional.

## Configuration

Use a compatible BepInEx configuration manager or edit `BepInEx/config/local.al.expressions.cfg` with the game closed. Upgrades keep existing values. A fresh installation or an individual reset uses the defaults below.

| Section | What to adjust |
| --- | --- |
| 00 General | Enable expressions and event logging. Both are on by default. Turn off **Log events** for a quieter BepInEx log. |
| 01 Blush | Set the first and final cheek intensity, recovery time and nose ratio. Nose blush only increases when it exceeds the existing color intensity. **Deep-throat blush increase** adds 0.20 by default over 0.4 seconds, independently of eye roll. It fades with **Recovery time (s)**. Set the increase to 0 to disable it. |
| 02 Pupil constriction | Set the starting climax, duration and strength. By default the effect lasts for the entire animation from the second climax onward. Strength rises from 50% to 90% by the sixth climax. |
| 03 Tears | Set the chance of gaining a level, opacity, fade time and time per level. **Maximum tear opacity (%)** defaults to **40**. A lower material opacity is preserved. |
| 04 Tear streams | Set the width, refill speed and duration for both tear and saliva streams. The default speed is about 52.4% of the water gun speed. Each stream lasts between 0 and 10 seconds. The initial tear volume multiplier is 5. Extra fade time stays at 8 seconds. |
| 05 Periodic tear streams | Set the time between checks for eyes and mouth. Each eye corner and the mouth have independent timers. Level 3 adds a second outlet under each eye. |
| 06 Pain reactions | Set the separate chances for clenching, tear gain, streaming and eye roll. **Clench during climax (% of animation)** defaults to **100**. Ordinary clenches last about 1.16 seconds by default. |
| 07 Vaginal pain / 08 Anal pain | Tune the chance at insertion and during movement separately. Each uses its own saved insertion count. |
| 09 Mouth and tongue | Set how far mouth opening increases and how quickly it recovers. Excess opening drives tongue extension. Oral actions and kissing retain the game's mouth movement. |
| 10 Eye roll / 11 Eye roll recovery / 12 Eye tremor | Set the gaze target, rise time, recovery rates and tremor amplitude. |
| 13 Face particles | **Use particles for tear streams** defaults to on. Turn it off to use the dynamic texture. **Particle refraction** applies to locally rendered particles. |
| 14 Saliva | Enable saliva, adjust emission rates and set **Viscous drops (%)** to control how often saliva can stretch into strands. |

### Face liquids

When AL Fluid Dynamics exposes an active face fluid bridge, it simulates and draws particle tears and saliva for the character. AL Expressions controls the switches, timing, probabilities, droplet size and emission points. Use the fluid plugin's settings for the appearance of transferred drops. Dynamic texture tears stay in AL Expressions.

The bridge is optional. If it is unavailable or inactive, AL Expressions renders new particles locally. When the bridge activates, attached drops can transfer to the shared solver. A rejected drop stays local with its original anchor and viscosity. Turning off one effect clears only its particles.

Water gun hits do not trigger tears. At the end of a scene, the mouth and eye outlets stop refilling. Existing face drops and trails keep moving and fading. With AL Fluid Dynamics 0.1.78 or later, visible water replaces the part of a tear texture that it touches. If water textures are hidden, the same hits fade that part of the trail on the water gun's timer. Untouched areas keep their own fade time.

The particle and texture modes share tear triggers, the eye meshes, outlet positions, stream durations and source width. The default width is 25% of the water gun decal diameter. Switching modes clears existing tear trails. The next trigger starts a trail in the selected mode. Saliva uses particles independently of this switch.

The local solver follows the moving face triangles. Touching drops form a group that leaves a bead on the skin while the rest slide. Drops can fall away from the lip or chin. Each character keeps up to 512 local drops across tears and saliva, including settled and airborne drops. New drops replace the oldest at that limit. The transparent material uses a studio reflection pattern and refracts the camera's opaque texture when available. It keeps the highlights if that texture is unavailable.

Particle tears always have zero viscosity. They can still pool and leave a continuous trail on the face. AL Fluid Dynamics keeps them from stretching into suspended strands.

**Viscous drops (%)** defaults to 25. Each new saliva drop has a 25% chance of receiving a viscosity sampled from zero up to the residual leakage setting. Other drops have zero viscosity. Set this to 0 to disable saliva strands or 100 to restore the previous saliva distribution. Changes apply to new drops and preserve the emission rate.

The surface walk and pooling code adapt SkinTopology and StrandPool from AL Fluid Dynamics 0.1.69 to a single face and small droplets. If the plugin is present, the particle mode reads its residual leakage viscosity and slide speed, bead spacing and positive idle lifetime. Standalone defaults are 24 per second, 0.02183406 metres per second, 0.5 spacing and 10 seconds.

### Saliva timing and chance

The mouth gets one check as soon as the chance becomes positive. The next check follows the interval in **05 Periodic tear streams**, 5 to 6 seconds by default. A successful check starts a stream at the lower lip or one mouth corner. A later success extends the same stream while it is active.

The stream uses the refill rate and duration from **04 Tear streams**. Set both durations to 0 for individual drops. Changing flow speed affects how often the mouth adds drops. Released saliva still moves at its normal speed. Pausing stops the clock, and a slow frame never adds extra trials.

The slowest rates are 20% for kissing, 40% for oral, 50% for licking, 60% for deep throat and 10% for other actions that increase the character's gauge. Only one action applies per character. Normal loops scale from 1 to 2 with speed. Strong loops multiply that by 1.5. Preparation uses 3 and the character's climax uses 4.5.

Each climax adds 2.5 percentage points even at rest, up to 25 points per character per scene. Exhaustion doubles the sum of the motion rate and this bonus. At the default settings the maximum is 590%. A rate of 150% gives one initial drop and a 50% chance of a second at the same outlet. A rate of 0% emits none.

### Other reactions

A climax selects wide eyes, a smiling squint or the original eyelid pose with equal probability. The pose lasts through the animation. Clenching still requires a successful pain reaction. A clench triggered 30% into the animation with a duration of 25% ends at 55%. At 100% it lasts until the climax ends. Set the percentage to 0 to disable these clenches.

The tear opacity setting changes the three tear meshes around the eyes. Flowing trails use separate controls. For longer-lasting edges, increase **Extra trail fade time (s)**. For longer streams, adjust the minimum and maximum durations. Set both to 0 for individual drops.

## Counts and saves

Action counts start when movement begins. Selecting a pose or leaving before movement starts does not add a count. Scene counts reset at the end of the scene. The counter tracks saved totals for each roster entry, so removing and adding a character starts a new record. Free scenes use temporary counts.

The counter stores totals beside each game save in a matching `.alactions.json` file. Back up or restore both files together. The counter checks that the two files match before using the totals. Counts from before installation cannot be reconstructed.

To keep counting with the visual effects off, clear **Enable expressions** under **00 General**. To uninstall, close the game and remove `AL_Expressions.dll`. Keep AL Action Counter if another plugin uses it. Keep the matching count files if you plan to reinstall.

For compilation and offline checks, see [BUILD.md](BUILD.md).
