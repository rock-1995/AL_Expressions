using System.Numerics;
using PoolPhase=AL_Expressions.StrandPool.Phase;

namespace AL_Expressions;

internal readonly record struct LiquidSettings(float Viscosity,float SlideSpeed,float Spacing,float Lifetime)
{
    internal static readonly LiquidSettings Default=new(24,.02183406f,.5f,10);
}

// Skin points are in posed face coordinates, free drops in world coordinates.
// The fluid plugin uses metres. AL uses ten scene units per metre.
internal sealed class FaceLiquid
{
    internal const int Capacity=512;
    internal struct Drop
    {
        internal SkinPoint Point;
        internal Vector3 Position,Normal,Velocity;
        internal float Radius,Viscosity,SpeedScale,Age,Life,AirTime,Volume,Idle;
        internal int Track;
        internal bool Tear,Air;
        internal PoolPhase State;
    }
    struct Outlet
    {
        internal SkinPoint Point;
        internal int Corner,Track;
        internal float Radius,Left,Credit;
    }
    readonly List<Outlet> outlets=new(4);
    readonly FaceWalk face;
    readonly Random random;
    readonly StrandPool pool=new();
    readonly SkinPoint[] lips=new SkinPoint[3];
    readonly int lipCount;
    readonly Drop[] drops=new Drop[Capacity];
    readonly BeadVisual[] visible=new BeadVisual[Capacity];
    int count,oldest;
    int lastRim=5;
    internal delegate bool Transfer(SkinPoint point,float radius,int track,float scale,
        float lifetime,float viscosity,float speed);
    internal Transfer Forward;
    internal bool HasLocal=>count>0;
    internal void StopStreams() => outlets.Clear();
    internal bool Busy=>count>0 || outlets.Count>0;
    internal ReadOnlySpan<Drop> Particles=>drops.AsSpan(0,count);
    internal int Streams=>outlets.Count;

    // When the shared solver takes over, transfer each already attached
    // drop once. Keep rejected drops and airborne drops in the local solver.
    internal void TransferAttached(Transfer send,Tuning options,LiquidSettings liquid)
    {
        int kept=0;
        for(int i=0;i<count;i++)
        {
            ref var d=ref drops[i];
            float speed=liquid.SlideSpeed*(d.Tear?options.Speed*.01f:1);
            if(!d.Air && send(d.Point,d.Radius,d.Track,d.Volume/(d.Radius*d.Radius*d.Radius),
                d.Life-d.Idle,d.Viscosity,speed)) continue;
            if(kept!=i) drops[kept]=d;
            kept++;
        }
        count=kept;
        oldest=0;
    }

    internal FaceLiquid(FaceWalk face,ReadOnlySpan<Vector2> uv,Random random)
    {
        this.face=face;
        this.random=random;
        foreach(var target in new[]{new Vector2(.5f,.25844f),new Vector2(.463f,.263f),new Vector2(.537f,.263f)})
            if(face.AttachUV(uv,target,out lips[lipCount])) lipCount++;
    }

    void Emit(SkinPoint point,float radius,int track,float volume,float lifetime,float maxViscosity,float speed,
        float viscousShare=1)
    {
        // Keep one draw per drop. Rescale the selected interval so viscous
        // saliva retains its full range, including on local fallback.
        float sample=random.NextSingle();
        float viscosity=sample<viscousShare ? maxViscosity*(sample/viscousShare) : 0;
        if(Forward?.Invoke(point,radius,track,volume,lifetime,viscosity,speed)==true) return;
        // Replace the oldest on saturation. Compact once after all outlets.
        int index=count<Capacity ? count++ : oldest++;
        if(oldest==Capacity) oldest=0;
        drops[index]=new Drop { Point=point,Radius=radius,Track=track,Tear=track>3,Volume=volume*radius*radius*radius,
            Life=lifetime,Viscosity=viscosity,SpeedScale=1 };
    }

    internal void StartTear(SkinPoint point,int corner,int copies,float radius,Tuning t,LiquidSettings liquid)
    {
        float duration=0;
        int track=corner==0?++lastRim:corner<0?4:5;
        for(int i=0;i<copies;i++)
        {
            Emit(point,radius,track,t.FlowLength,liquid.Lifetime+t.EdgeSeconds,0,liquid.SlideSpeed*t.Speed*.01f);
            duration=Math.Max(duration,t.StreamMin+random.NextSingle()*(t.StreamMax-t.StreamMin));
        }
        if(duration<=0 || t.Speed==0) return;
        // A new hit on a fixed corner extends that stream. Independent rim
        // samples can coexist for the same eye.
        if(corner!=0)
            for(int i=0;i<outlets.Count;i++)
            {
                var old=outlets[i];
                if(old.Corner!=corner) continue;
                old.Point=point;
                old.Left=Math.Max(old.Left,duration);
                old.Radius=radius;
                outlets[i]=old;
                return;
            }
        outlets.Add(new Outlet{Point=point,Corner=corner,Track=track,Left=duration,Radius=radius});
    }

    internal void Begin(float dt,Tuning t,LiquidSettings liquid)
    {
        face.BeginFrame();
        int n=0;
        for(int i=0;i<count;i++)
        {
            ref var d=ref drops[i];
            if(d.Tear ? !t.ParticleTears : !t.SalivaEnabled) continue;
            d.Age+=dt;
            if(d.State==PoolPhase.Flowing && d.Velocity.LengthSquared()>0) d.Idle=0;
            else d.Idle+=dt;
            if(d.Idle>=d.Life || (d.Air && (d.AirTime+=dt)>=.4f)) continue;
            if(n!=i) drops[n]=d;
            n++;
        }
        count=n;
        for(int i=outlets.Count-1;i>=0;i--)
        {
            var o=outlets[i];
            bool mouth=o.Track<=3;
            o.Left-=dt;
            if(o.Left<=0 || !(mouth?t.SalivaEnabled:t.ParticleTears)) { outlets.RemoveAt(i); continue; }
            // Use the eye stream's radius-based supply clock for both
            // sources. A released mouth drop keeps its normal slide speed.
            float speed=liquid.SlideSpeed*t.Speed*.01f;
            o.Credit+=dt*speed*10;
            if(o.Credit>=o.Radius)
            {
                if(mouth) Emit(o.Point,o.Radius,o.Track,1,liquid.Lifetime,liquid.Viscosity,liquid.SlideSpeed,t.ViscousSaliva*.01f);
                else Emit(o.Point,o.Radius,o.Track,1,liquid.Lifetime+t.EdgeSeconds,0,speed);
                o.Credit%=o.Radius;
            }
            outlets[i]=o;
        }
    }

    internal void EmitSaliva(LiquidSettings liquid,int saliva,float radius,Tuning t)
    {
        if(saliva<=0 || lipCount==0 || !t.SalivaEnabled) return;
        int existing=-1;
        for(int i=0;i<outlets.Count;i++)
            if(outlets[i].Track<=3) { existing=i; break; }
        int source=existing>=0 ? outlets[existing].Track-1 : random.Next(lipCount);
        for(int i=0;i<saliva;i++)
            Emit(lips[source],radius,source+1,1,liquid.Lifetime,liquid.Viscosity,liquid.SlideSpeed,t.ViscousSaliva*.01f);
        float duration=t.StreamMin+random.NextSingle()*(t.StreamMax-t.StreamMin);
        if(duration<=0 || liquid.SlideSpeed<=0 || t.Speed==0) return;
        var outlet=existing>=0 ? outlets[existing] : new Outlet {Point=lips[source],Track=source+1};
        outlet.Left=Math.Max(outlet.Left,duration);
        outlet.Radius=radius;
        if(existing>=0) outlets[existing]=outlet;
        else outlets.Add(outlet);
    }

    internal ReadOnlySpan<BeadVisual> Step(ReadOnlySpan<Vector3> vertices,Vector3 origin,Quaternion rotation,
        float dt,Tuning t,LiquidSettings liquid,int saliva,float radius)
    {
        EmitSaliva(liquid,saliva,radius,t);
        if(oldest>0)
        {
            // Rotate the overflow prefix behind the surviving older drops.
            drops.AsSpan(0,oldest).Reverse();
            drops.AsSpan(oldest).Reverse();
            drops.AsSpan().Reverse();
            oldest=0;
        }
        for(int i=0;i<count;i++)
        {
            ref var d=ref drops[i];
            if(!d.Air) face.Sample(vertices,d.Point,out d.Position,out d.Normal);
        }
        pool.Resolve(drops.AsSpan(0,count),liquid.Spacing);
        Vector3 down=Vector3.Transform(-Vector3.UnitY,Quaternion.Conjugate(rotation));
        for(int i=0;i<count;i++)
        {
            ref var d=ref drops[i];
            if(d.Air)
            {
                d.Position+=d.Velocity*dt-Vector3.UnitY*(49.05f*dt*dt);
                d.Velocity.Y-=98.1f*dt;
            }
            else if(dt>0 && d.Age>0 && d.State!=PoolPhase.Bead && (!d.Tear || t.Speed>0))
            {
                float slope=Vector3.Dot(down,d.Normal);
                float speed=liquid.SlideSpeed*10*d.SpeedScale*(d.Tear?t.Speed*.01f:1);
                // The relative damping term uses the fluid plugin's inverse
                // seconds. More viscous drops lag behind the local flow.
                var target=(down-d.Normal*slope)*speed;
                float damping=1-MathF.Exp(-d.Viscosity*dt);
                d.Velocity=Vector3.Lerp(target,d.Velocity,damping);
                var shift=d.Velocity*dt;
                // Underside of the lip or chin. Tackier drops hang longer.
                bool free=slope>.84f && d.Age>.04f+.007f*d.Viscosity;
                if(!free && shift.LengthSquared()>0)
                {
                    free=!face.Move(vertices,ref d.Point,shift);
                    face.Sample(vertices,d.Point,out d.Position,out d.Normal);
                }
                if(free)
                {
                    d.Air=true;
                    d.Position=origin+Vector3.Transform(d.Position+d.Normal*d.Radius,rotation);
                    d.Normal=default;
                    d.Velocity=Vector3.Transform(d.Velocity,rotation);
                }
            }
            float fade=Math.Min(1,(d.Life-d.Idle)/Math.Min(1,d.Life));
            if(d.Air) fade=Math.Min(fade,(.4f-d.AirTime)/.1f);
            visible[i]=new BeadVisual(d.Air?d.Position:origin+Vector3.Transform(d.Position,rotation),
                d.Air?default:Vector3.Transform(d.Normal,rotation),fade*d.Radius,d.Track);
        }
        return visible.AsSpan(0,count);
    }
}
