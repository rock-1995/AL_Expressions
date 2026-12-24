extern alias counter;

// Use the released counter's data types while the visual tests supply
// their own character lookup in place of the Unity scene.
global using ActorCounts = counter::ALActionCounter.ActorCounts;
global using Counts = counter::ALActionCounter.Counts;
global using ActionKind = counter::ALActionCounter.ActionKind;
