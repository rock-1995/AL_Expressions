namespace AL_Expressions;

internal enum SalivaAction { None, Other, Kiss, Oral, Lick, Deep }

internal readonly record struct FaceFrame(bool Active, bool Oral, bool Deep, bool Vaginal, bool Anal,
    bool MouthBusy, bool Exhausted, float Gauge, float ClimaxProgress, bool DeepChain = false,
    SalivaAction Saliva = SalivaAction.None, float SalivaMotion = 1f, bool SalivaClimax = false,
    bool OffStage = false);

internal enum Signal
{
    OralStart, DeepStart, VaginalStart, AnalStart, Climax, OralInside, FaceShot, DeepEjaculation
}
