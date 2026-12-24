namespace AL_Expressions;

[AttributeUsage(AttributeTargets.Field)]
internal sealed class KeyAttribute : Attribute
{
    internal readonly string Group, Name, Hint;
    internal readonly float Low, High;
    internal KeyAttribute(string group, string name, float low=0, float high=100, string hint="")
        => (Group, Name, Low, High, Hint) = (group, name, low, high, hint);
}

// Percentages use UI units. Shader strengths and offsets use material units.
internal sealed class Tuning
{
    const string General="00 General", Cheek="01 Blush", Iris="02 Pupil constriction", Tear="03 Tears",
        Trail="04 Tear streams", Period="05 Periodic tear streams", Hurt="06 Pain reactions", V="07 Vaginal pain", A="08 Anal pain",
        Jaw="09 Mouth and tongue", Up="10 Eye roll", Down="11 Eye roll recovery", Shake="12 Eye tremor",
        Liquid="13 Face particles", Mouth="14 Saliva";

    [Key(Liquid,"Use particles for tear streams",
        hint:"On uses clear particles. Off uses the original dynamic texture. Both keep the same eye meshes and source width.")]
    public bool ParticleTears=true;
    [Key(Liquid,"Particle refraction",
        hint:"Sample the scene behind clear drops when available. Disable for reflections alone.")]
    public bool Refraction=true;
    [Key(Mouth,"Enable saliva",hint:"Use the intervals in group 05 and stream durations in group 04. A successful roll starts or extends one stream at the lower lip or a mouth corner.")]
    public bool SalivaEnabled=true;
    [Key(Mouth,"Viscous drops (%)",0,100,"Share of new saliva drops that can stretch into strands. 0 disables saliva strands. 100 uses the full previous distribution. The number of drops stays the same.")]
    public float ViscousSaliva=25;
    [Key(Mouth,"Kissing (%)",0,200,"Chance per check at minimum speed. 100 starts a stream. 150 adds an extra initial drop half the time.")]
    public float KissRate=20;
    [Key(Mouth,"Oral (%)",0,200,"Base at minimum speed. Zero disables this action.")]
    public float OralRate=40;
    [Key(Mouth,"Licking (%)",0,200,"Base at minimum speed. Zero disables this action.")]
    public float LickRate=50;
    [Key(Mouth,"Deep throat (%)",0,200,"Base at minimum speed. Zero disables this action.")]
    public float DeepRate=60;
    [Key(Mouth,"Other gauge gain (%)",0,200,"Other motions that build this character's gauge. Zero disables this action.")]
    public float OtherRate=10;
    [Key(Mouth,"Bonus per scene climax (%)",0,100,"Independent baseline even at rest. Counts up to ten climaxes for this character. Exhaustion doubles the total.")]
    public float SceneBonus=2.5f;

    [Key(General,"Enable expressions",
        hint:"Turn off to restore the game's expressions. Action counts continue to update.")]
    public bool Enabled=true;
    [Key(General,"Log events",
        hint:"Write action counts, reaction rolls and tear events to the BepInEx log.")]
    public bool Trace=true;
    [Key(Cheek,"First climax peak",0,1,
        hint:"Cheek intensity at the first climax in a scene, from 0 to 1.")]
    public float BlushFirst=.30f;
    [Key(Cheek,"Final peak",0,1,
        hint:"Cheek intensity at and after the peak climax number, from 0 to 1.")]
    public float BlushLast=.60f;
    [Key(Cheek,"Peak climax number",1,100,
        hint:"Scene climax that reaches the final blush intensity.")]
    public int BlushMaxAt=5;
    [Key(Cheek,"Recovery time (s)",0,120,
        hint:"Time to fade back to the previous peak. After the first climax, return to the starting blush.")]
    public float BlushSeconds=8;
    [Key(Cheek,"Deep-throat blush increase",0,1,
        hint:"Add this much cheek intensity during deep throat, even when the eye roll misses. Rises over 0.4 seconds and fades using Recovery time. Set to 0 to disable.")]
    public float DeepBlush=.20f;
    [Key(Cheek,"Nose blush (% of cheeks)",0,100,
        hint:"Only increase nose blush above the current or character preset opacity. Keep the original nose color.")]
    public float NoseRatio=50;

    [Key(Iris,"First affected climax",1,100,
        hint:"Count from the start of this scene. The effect begins when this climax starts.")]
    public int PupilStart=2;
    [Key(Iris,"Final stage at climax",1,100,
        hint:"Reach the final strength and duration at this climax. Keep those values for later climaxes.")]
    public int PupilMaxAt=6;
    [Key(Iris,"Initial duration (% of animation)",
        hint:"Share of the first affected climax animation. Set to 100 for the entire animation.")]
    public float PupilTimeFirst=100;
    [Key(Iris,"Final duration (% of animation)",
        hint:"Duration at the final stage. Intermediate climaxes interpolate between the two durations.")]
    public float PupilTimeMax=100;
    [Key(Iris,"Initial strength (%)",
        hint:"Strength at the first affected climax. The eye shader also affects the iris.")]
    public float PupilFirst=50;
    [Key(Iris,"Final strength (%)",
        hint:"Shader strength at the final stage. The change in pupil size depends on the eye material.")]
    public float PupilMax=90;

    [Key(Tear,"Maximum tear opacity (%)",
        hint:"Cap the opacity of the three eye tear meshes. Lower material opacity is preserved. Flowing trails are unaffected.")]
    public float TearOpacity=40;
    [Key(Tear,"Initial oral tear chance (%)",
        hint:"Chance to gain one tear level at a deep-throat start, oral ejaculation or facial hit. Uses the character's saved oral count.")]
    public float OralFirst=90;
    [Key(Tear,"Final oral tear chance (%)",
        hint:"Tear chance once the saved oral count reaches the threshold below.")]
    public float OralLast=5;
    [Key(Tear,"Oral count for final chance",1,500,
        hint:"Number of oral starts across sessions for this character. Also sets when the oral stream multiplier reaches its final value.")]
    public int OralEnd=10;
    [Key(Tear,"First climax tear chance (%)",
        hint:"Chance to gain one tear level at the first climax in this scene.")]
    public float OrgFirst=5;
    [Key(Tear,"Final climax tear chance (%)",
        hint:"Chance at and after the climax threshold below.")]
    public float OrgLast=90;
    [Key(Tear,"Climax number for final chance",1,100,
        hint:"Scene climax that reaches the final tear chance.")]
    public int OrgEnd=6;
    [Key(Tear,"Time per tear level (s)",.1f,600,
        hint:"Lose one level after this many seconds. A new gain resets the timer, even at level 3.")]
    public float Evaporate=40;
    [Key(Tear,"Tear crossfade time (s)",0,15,
        hint:"Time to fade between tear meshes, including when tears appear or disappear.")]
    public float Fade=2;

    [Key(Trail,"Flow speed (% of water gun)",0,300,
        hint:"Sets tear speed and the refill rate for eye and mouth streams. At 0 there are no refills. Saliva keeps its normal slide speed after release.")]
    public float Speed=52.40175f;
    [Key(Trail,"Source width (% of water gun)",1,100,
        hint:"Width of each new source relative to the water gun's initial splash diameter.")]
    public float Width=25;
    [Key(Trail,"Minimum stream duration (s)",0,120,
        hint:"Choose a duration for each outlet at the time it starts. Set both durations to 0 for single drops.")]
    public float StreamMin=0;
    [Key(Trail,"Maximum stream duration (s)",0,120,
        hint:"Equal bounds give a fixed duration. After refills stop, existing trails continue to move and fade.")]
    public float StreamMax=10;
    [Key(Trail,"Initial drop volume multiplier",.1f,5,
        hint:"Scales the mobile water in the first drop. Larger drops usually travel farther. Slope and head position affect distance.")]
    public float FlowLength=5;
    [Key(Trail,"Extra trail fade time (s)",0,30,
        hint:"Extra evaporation time for a full film. Thinner edges fade sooner. Applies to this face on the next drop. Set to 0 for normal evaporation.")]
    public float EdgeSeconds=8;
    [Key(Trail,"Stream chance at level 1 (%)",
        hint:"Chance of an immediate stream from both outer eye corners when the character reaches level 1.")]
    public float Up1=5;
    [Key(Trail,"Stream chance at level 2 (%)",
        hint:"Chance of an immediate stream from both outer eye corners when the character reaches level 2.")]
    public float Up2=50;
    [Key(Trail,"Stream chance at level 3 (%)",
        hint:"Roll separately for the pair of outer corners and the pair of lower rims. A new gain at level 3 rolls again.")]
    public float Up3=80;

    [Key(Period,"Minimum roll interval (s)",.1f,120,
        hint:"Each eye corner has its own timer during oral activity and gauge increases. Level 3 adds lower rim timers. Saliva uses a separate timer with these same bounds.")]
    public float IntervalMin=5;
    [Key(Period,"Maximum roll interval (s)",.1f,120,
        hint:"Time between rolls, independent of how long a stream lasts. Equal bounds give a fixed interval.")]
    public float IntervalMax=6;
    [Key(Period,"Base chance at level 1 (%)",
        hint:"Per-outlet chance before applying the oral or rising gauge multiplier.")]
    public float Base1=5;
    [Key(Period,"Base chance at level 2 (%)",
        hint:"Per-outlet chance before applying the oral or rising gauge multiplier.")]
    public float Base2=15;
    [Key(Period,"Base chance at level 3 (%)",
        hint:"Per-outlet chance for both corners and both lower rims. Each outlet rolls independently.")]
    public float Base3=30;
    [Key(Period,"Initial oral multiplier (%)",0,200,
        hint:"Multiply the base chance by this percentage at the first oral start.")]
    public float OralFactorFirst=100;
    [Key(Period,"Final oral multiplier (%)",0,200,
        hint:"Uses the oral count threshold in Tears. Set to 100 to keep the base chance unchanged at that threshold.")]
    public float OralFactorLast=50;
    [Key(Period,"Deep-throat multiplier",0,10,
        hint:"Additional multiplier during deep throat. The resulting chance cannot exceed 100%.")]
    public float DeepMultiplier=2;
    [Key(Period,"Gauge multiplier starts at climax",0,100,
        hint:"Use the initial multiplier through this scene climax count when the red gauge is rising.")]
    public int GaugeStart=2;
    [Key(Period,"Gauge multiplier ends at climax",0,100,
        hint:"Use the final multiplier from this scene climax count onward.")]
    public int GaugeEnd=7;
    [Key(Period,"Initial gauge multiplier (%)",0,200,
        hint:"Percentage of the base chance while the red gauge rises, up to the starting count.")]
    public float GaugeFirst=50;
    [Key(Period,"Final gauge multiplier (%)",0,200,
        hint:"Percentage of the base chance while the red gauge rises, at or above the final count.")]
    public float GaugeLast=100;

    [Key(Hurt,"Clench chance (%)",
        hint:"Chance to clench the teeth after a pain event. The other reactions roll independently.")]
    public float BiteChance=60;
    [Key(Hurt,"Clench duration outside climax (s)",0,5,
        hint:"Duration of a clench triggered outside a climax. Set to 0 to disable these clenches.")]
    public float BiteTime=1.1572053f;
    [Key(Hurt,"Clench during climax (% of animation)",
        hint:"Duration from the trigger as a share of the full animation. Clenching stops at the end of the climax. Set to 0 to disable these clenches.")]
    public float BiteClimaxPercent=100;
    [Key(Hurt,"Clench mouth pattern ID",0,28,
        hint:"Internal mouth pattern. ID 5 matches preset 5 in the character editor. The closed shape is used. Some patterns have identical open and closed shapes.")]
    public int BitePattern=5;
    [Key(Hurt,"Tear level gain chance (%)",
        hint:"Chance to gain one tear level after a pain event.")]
    public float PainTear=80;
    [Key(Hurt,"Direct stream chance (%)",
        hint:"Separate from streams caused by a tear level gain. Can trigger even without a level gain.")]
    public float PainFlow=20;
    [Key(Hurt,"Eye roll chance (%)",
        hint:"Chance to roll the eyes upward after a pain event.")]
    public float PainEye=20;
    [Key(Hurt,"Eye roll step (%)",
        hint:"Share of the remaining distance to the eye roll target.")]
    public float PainStep=20;
    [Key(Hurt,"Minimum pain check interval (s)",.1f,120,
        hint:"Minimum interval between pain checks during penetration. Vaginal and anal activity use independent timers.")]
    public float PainMin=3;
    [Key(Hurt,"Maximum pain check interval (s)",.1f,120,
        hint:"Maximum interval between pain checks during penetration.")]
    public float PainMax=5;
    [Key(V,"First insertion chance (%)",
        hint:"Pain chance on the first vaginal insertion for this character in this save.")]
    public float VFirst=100;
    [Key(V,"Repeat insertion chance (%)",
        hint:"Pain chance on later vaginal insertions in the first session. This is the starting value for later sessions.")]
    public float VNext=80;
    [Key(V,"First insertion activity chance (%)",
        hint:"Pain chance per timed check during the first vaginal insertion.")]
    public float VLoopFirst=80;
    [Key(V,"Repeat activity chance (%)",
        hint:"Pain chance per timed check during subsequent vaginal insertions in the first session.")]
    public float VLoopNext=60;
    [Key(V,"Final insertion chance (%)",
        hint:"Pain chance on insertion once the saved vaginal insertion count reaches the threshold.")]
    public float VLow=5;
    [Key(V,"Final activity chance (%)",
        hint:"Pain chance per timed check once the saved vaginal insertion count reaches the threshold.")]
    public float VLoopLow=3;
    [Key(V,"Insertion count for final chances",1,500,
        hint:"After the first session, both pain chances decline with the saved vaginal insertion count.")]
    public int VEnd=20;
    [Key(A,"First insertion chance (%)",
        hint:"Pain chance on the first anal insertion for this character in this save.")]
    public float AFirst=80;
    [Key(A,"Repeat insertion chance (%)",
        hint:"Pain chance on later anal insertions in the first session. This is the starting value for later sessions.")]
    public float ANext=60;
    [Key(A,"First insertion activity chance (%)",
        hint:"Pain chance per timed check during the first anal insertion.")]
    public float ALoopFirst=60;
    [Key(A,"Repeat activity chance (%)",
        hint:"Pain chance per timed check during subsequent anal insertions in the first session.")]
    public float ALoopNext=60;
    [Key(A,"Final insertion chance (%)",
        hint:"Pain chance on insertion once the saved anal insertion count reaches the threshold.")]
    public float ALow=20;
    [Key(A,"Final activity chance (%)",
        hint:"Pain chance per timed check once the saved anal insertion count reaches the threshold.")]
    public float ALoopLow=10;
    [Key(A,"Insertion count for final chances",1,500,
        hint:"After the first session, both pain chances decline with the saved anal insertion count.")]
    public int AEnd=20;

    [Key(Jaw,"First affected climax",1,100,
        hint:"Start increasing mouth opening at this scene climax count. Oral activity and kissing use the game's mouth controls.")]
    public int MouthStart=1;
    [Key(Jaw,"Climax count for full boost",1,100,
        hint:"Reach the full increase at this count. The mouth has its own counter that can decay.")]
    public int MouthEnd=20;
    [Key(Jaw,"Maximum opening increase (%)",0,1000,
        hint:"300 adds three times the original opening for a total of four times. Excess above the animation limit drives tongue extension.")]
    public float MouthBoost=300;
    [Key(Jaw,"Time per count lost (s)",.1f,600,
        hint:"While the character is not exhausted, reduce the mouth counter by one after each interval.")]
    public float MouthDecay=50;
    [Key(Jaw,"Decay transition time (s)",0,30,
        hint:"Blend the mouth opening toward its new value after the counter drops.")]
    public float MouthFade=2;

    [Key(Up,"Target height",0,.5f,
        hint:"Vertical eye material offset. Higher values move the eyes farther up. An already higher gaze is left alone.")]
    public float Target=.15f;
    [Key(Up,"Rise time (s)",0,10,
        hint:"Time to move from the current gaze to the new position.")]
    public float Rise=.4f;
    [Key(Up,"Initial oral eye roll chance (%)",
        hint:"Independent eye roll chance at a deep-throat start, oral ejaculation or facial hit.")]
    public float EyeOralFirst=90;
    [Key(Up,"Final oral eye roll chance (%)",
        hint:"Eye roll chance at and above the saved oral count threshold below.")]
    public float EyeOralLast=5;
    [Key(Up,"Oral count for final chance",1,500,
        hint:"Saved oral starts for this character. The tear chance has a separate threshold.")]
    public int EyeOralEnd=10;
    [Key(Up,"Oral eye roll step (%)",
        hint:"Share of the remaining distance to the target after a successful oral event roll.")]
    public float OralStep=20;
    [Key(Up,"First affected climax",1,100,
        hint:"First scene climax that raises the gaze.")]
    public int EyeStart=4;
    [Key(Up,"Final step at climax",1,100,
        hint:"Scene climax that reaches the final upward step.")]
    public int EyeEnd=8;
    [Key(Up,"Initial climax step (%)",
        hint:"Share of the remaining distance to the target at the first affected climax.")]
    public float EyeFirst=20;
    [Key(Up,"Final climax step (%)",
        hint:"Share of the remaining distance to the target at the final stage.")]
    public float EyeLast=100;
    [Key(Down,"Initial recovery rate (% per second)",0,200,
        hint:"Percentage points of the eye roll effect removed per second. Recovery pauses during active deep throat.")]
    public float ReturnFast=20;
    [Key(Down,"Final recovery rate (% per second)",0,200,
        hint:"Recovery rate at the end of either slowdown curve. The greater slowdown applies.")]
    public float ReturnSlow=1;
    [Key(Down,"Ejaculations for final rate",1,100,
        hint:"Ejaculations in one uninterrupted deep-throat sequence needed to reach the final recovery rate.")]
    public int DeepEnd=8;
    [Key(Down,"First climax to slow recovery",1,100,
        hint:"Scene climax where recovery first slows down.")]
    public int SlowStart=4;
    [Key(Down,"Climax number for final rate",1,100,
        hint:"Scene climax where recovery reaches its final rate.")]
    public int SlowEnd=15;
    [Key(Shake,"Deep-throat amplitude",0,.05f,
        hint:"Base eye movement during an uninterrupted deep-throat sequence, in material offset units.")]
    public float DeepShake=.006f;
    [Key(Shake,"Increase per internal ejaculation",0,.02f,
        hint:"Amplitude added after each internal ejaculation during deep throat. Resets when the sequence ends.")]
    public float InsideShake=.0015f;
    [Key(Shake,"Increase per climax",0,.02f,
        hint:"Amplitude added for each scene climax through the peak count.")]
    public float OrgShake=.001f;
    [Key(Shake,"Peak climax number",1,100,
        hint:"Scene climax where the tremor reaches its peak.")]
    public int ShakeEnd=10;
    [Key(Shake,"Decrease per climax after peak",0,.02f,
        hint:"Amplitude removed at each later climax. The climax contribution cannot fall below zero.")]
    public float ShakeDown=.001f;
    [Key(Shake,"Horizontal frequency (Hz)",0,30,
        hint:"Horizontal oscillations per second. The vertical motion uses a slightly faster rhythm.")]
    public float Hertz=12;
}
