namespace AL_Expressions;

// Per-frame counts. A corner has one fixed anchor per eye; each rim
// hit needs its own independent sample along that eye's lower edge.
internal struct TearBatch
{
    internal int LeftCorner, RightCorner, LeftRim, RightRim;
    internal readonly bool Corners => LeftCorner+RightCorner>0;
    internal readonly bool Rims => LeftRim+RightRim>0;
    internal readonly bool Empty => !Corners && !Rims;
    internal readonly int FixedCount => (LeftCorner>0?1:0)+(RightCorner>0?1:0);
    internal readonly int Points => FixedCount+LeftRim+RightRim;
    internal readonly int Side(int i) => i<FixedCount
        ? (i==0 && LeftCorner>0 ? -1 : 1)
        : (i-FixedCount<LeftRim ? -1 : 1);
    internal readonly int Copies(int i) => i>=FixedCount ? 1 : Side(i)<0 ? LeftCorner : RightCorner;
}
