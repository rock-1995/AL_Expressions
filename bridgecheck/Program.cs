using System.Runtime.InteropServices;
using AL_Expressions;
using BepInEx.Unity.IL2CPP;
using Character;
using UnityEngine;
using Bridge = AL_FluidDynamics.FaceFluidBridge;
using N2 = System.Numerics.Vector2;
using N3 = System.Numerics.Vector3;

internal static class Program
{
    static int checks;
    static string head;
    static void Check(bool ok,string message)
    {
        if (!ok) throw new InvalidOperationException($"{head} {message}");
        checks++;
    }

    static void Main(string[] args)
    {
        string mode = args.SingleOrDefault() ?? "normal";
        if (mode is not ("normal" or "--missing" or "--legacy" or "--throw"))
            throw new ArgumentException("Expected no option, --missing, --legacy or --throw.");
        if (mode != "--missing")
            IL2CPPChainloader.Instance.Plugins.Add("local.al.fluidcontinuity",
                new(mode == "--legacy" ? new object() : new BasePlugin()));
        using var input = new BinaryReader(Console.OpenStandardInput());
        int heads = 0;
        while ((head = input.ReadString()).Length != 0)
        {
            var face = ReadMesh(input,true);
            var eyes = new[] { ReadMesh(input),ReadMesh(input),ReadMesh(input) };
            if (mode == "normal")
            {
                Forward(face,eyes);
                Fallback(face,eyes[1]);
                Switches(face,eyes[2]);
            }
            else Unavailable(face,eyes[0],mode == "--throw");
            heads++;
        }
        Check(heads != 0,"No heads received.");
        if (mode is "--missing" or "--legacy")
            Check(Bridge.Checks == 0 && Bridge.Attempts.Count == 0,"Bound an API outside the registered plugin.");
        if (mode == "--throw")
            Check(Bridge.Attempts.Count == 4*heads && Bridge.Accepted.Count == heads && Plugin.Errors.Count > 0,
                "The throwing bridge was not exercised or did not recover.");
        Check(Plugin.Errors.All(e => mode == "--throw" && e.Message == "Simulated emission failure"),
            $"Unexpected production error: {Plugin.Errors.FirstOrDefault()}");
        Console.WriteLine($"{mode}: {checks} checks across {heads} heads, {Bridge.Attempts.Count} attempts, " +
            $"{Bridge.Accepted.Count} accepted, {BeadRenderer.Submissions} local submissions.");
    }

    static SkinnedMeshRenderer ReadMesh(BinaryReader input,bool face = false)
    {
        var m = new Mesh { vertices = new Vector3[input.ReadInt32()] };
        for (int i=0;i<m.vertices.Length;i++)
            m.vertices[i] = new(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
        if (face)
        {
            m.uv = new Vector2[m.vertices.Length];
            for (int i=0;i<m.uv.Length;i++) m.uv[i] = new(input.ReadSingle(),input.ReadSingle());
            m.triangles = new int[input.ReadInt32()];
            for (int i=0;i<m.triangles.Length;i++) m.triangles[i] = input.ReadInt32();
        }
        return new() { sharedMesh = m };
    }

    static Tuning Settings() => Plugin.Options = new Tuning
    {
        StreamMin = 0, StreamMax = 0, FlowLength = 3, Width = 25, EdgeSeconds = 4, Speed = 50
    };

    static void Validate(Bridge.Drop d,Human human,Mesh face,Mesh corner)
    {
        int i = d.Offset;
        var w = d.Weights.Value;
        var tri = face.triangles;
        Check(d.Owner == human && i >= 0 && i % 3 == 0 && i+2 < tri.Length,"Invalid owner or triangle offset.");
        Check(w.X >= 0 && w.Y >= 0 && w.Z >= 0 && Math.Abs(w.X+w.Y+w.Z-1) < .00001f,"Invalid barycentric weights.");
        var uv = MemoryMarshal.Cast<Vector2,N2>(face.uv.AsSpan());
        N2 source = w.X*uv[tri[i]]+w.Y*uv[tri[i+1]]+w.Z*uv[tri[i+2]];
        if (!d.Tear)
        {
            var target = d.Track switch
            {
                1 => new N2(.5f,.25844f),
                2 => new N2(.463f,.263f),
                3 => new N2(.537f,.263f),
                _ => throw new InvalidOperationException($"Unexpected mouth track {d.Track}")
            };
            Check(N2.Distance(source,target) < .00001f,"Wrong lower lip anchor.");
        }
        else if (d.Track is 4 or 5)
        {
            // Compare against the dynamic-texture projector, independent of FaceWalk.
            var rim = MemoryMarshal.Cast<Vector3,N3>(corner.vertices.AsSpan());
            var expected = new TearSurface.Seed[] { new() { Point = TearSurface.Rim(rim,d.Track == 4 ? -1 : 1,1) } };
            TearSurface.Project(expected,MemoryMarshal.Cast<Vector3,N3>(face.vertices.AsSpan()),uv,tri);
            Check(N2.Distance(source,expected[0].UV) < .0001f,"Wrong outer eye anchor.");
        }
        else Check(d.Track > 5,"Rim track collided with a fixed source.");
        Check(Math.Abs(d.Radius-.01f) < .000001f && d.Volume == (d.Tear ? 3 : 1),"Incorrect radius or volume.");
        Check(d.Lifetime == (d.Tear ? 11 : 7) && Math.Abs(d.Slide-(d.Tear ? .02f : .04f)) < .000001f,
            $"Incorrect lifetime or slide speed: {d}.");
        Check(d.Tear ? d.Viscosity == 0 : d.Viscosity >= 0 && d.Viscosity <= 18,"Unexpected viscosity.");
    }

    static void Forward(SkinnedMeshRenderer face,SkinnedMeshRenderer[] eyes)
    {
        var t = Settings();
        var human = new Human { Face = new(face) };
        Bridge.Active.Add(human);
        var flow = new ParticleFlow(human);
        var batch = new TearBatch { LeftCorner=2, RightCorner=1, LeftRim=1, RightRim=1 };
        int draws = BeadRenderer.Submissions;
        foreach (var corner in eyes)
        {
            var extra = eyes[2];
            int before = Bridge.Accepted.Count, bakes = face.Bakes, a = corner.Bakes, b = extra.Bakes, probes = Bridge.Checks;
            flow.Render(.016f,corner,extra,batch,t,2);
            var frame = Bridge.Accepted.Skip(before).ToArray();
            Check(Bridge.Checks > probes && frame.Length == 7,"Mixed frame must send seven drops through the API.");
            Check(frame.Count(d => d.Tear && d.Track == 4) == 2 && frame.Count(d => d.Tear && d.Track == 5) == 1
                && frame.Where(d => d.Tear && d.Track > 5).Select(d => d.Track).Distinct().Count() == 2
                && frame.Count(d => !d.Tear) == 2,"Lost a copy or merged distinct rim tracks.");
            foreach (var d in frame) Validate(d,human,face.sharedMesh,corner.sharedMesh);
            Check(face.Bakes == bakes+1 && corner.Bakes == a+1 && extra.Bakes == b+1,
                "Project all sources with one bake per distinct mesh.");
            Check(flow.Busy,"External particles still need option and teardown handling.");
        }
        int warm = face.Bakes, sent = Bridge.Accepted.Count;
        for (int i=0;i<20;i++) flow.Render(.016f,null,null,default,t,i%2);
        Check(Bridge.Accepted.Count == sent+10,"Idle frames or saliva-only frames emitted an incorrect number of drops.");
        t.ViscousSaliva=0;
        flow.Render(.016f,null,null,default,t,10);
        Check(Bridge.Accepted.Count==sent+20 && Bridge.Accepted.TakeLast(10).All(d=>!d.Tear && d.Viscosity==0),
            "Zero viscous share should preserve all ten saliva drops without strands.");
        t.ViscousSaliva=100;
        Check(face.Bakes == warm,"A cached lip anchor or idle frame triggered a face bake.");
        Check(BeadRenderer.Submissions == draws && BeadRenderer.Visible.Length == 0,"Accepted drops were drawn locally.");
        t.ParticleTears = false;
        int eyeBakes = eyes.Sum(e => e.Bakes);
        // Water can supply both renderers while dynamic textures handle the eyes.
        flow.Render(.016f,eyes[0],eyes[2],default,t,1);
        Check(eyeBakes == eyes.Sum(e => e.Bakes) && warm == face.Bakes,
            "Saliva with texture-based tears baked a mesh without an eye source.");
        Check(Bridge.Cleared.LastOrDefault() == (human,true,false)
            && Bridge.Live.Any(d => d.Owner == human && !d.Tear) && Bridge.Live.All(d => d.Owner != human || !d.Tear),
            "Disabling particle tears must preserve saliva.");
        int clears = Bridge.Cleared.Count;
        flow.Render(.016f,null,null,default,t,0);
        Check(Bridge.Cleared.Count == clears,"Repeated clear on an unchanged setting.");
        t.ParticleTears = true;
        flow.Render(.016f,eyes[0],null,new TearBatch { LeftCorner=1 },t,0);
        t.SalivaEnabled = false;
        flow.Render(.016f,null,null,default,t,2);
        Check(Bridge.Cleared.LastOrDefault() == (human,false,true)
            && Bridge.Live.Count(d => d.Owner == human) == 1 && Bridge.Live.Single(d => d.Owner == human).Tear,
            "Disabling saliva must preserve the new tear.");
        flow.Dispose();
        Check(!flow.Busy && !Bridge.Live.Any(d => d.Owner == human),"Disposal left an external drop active.");
    }

    static void Unavailable(SkinnedMeshRenderer face,SkinnedMeshRenderer corner,bool throwing)
    {
        var human = new Human { Face = new(face) };
        Bridge.Active.Add(human);
        var flow = new ParticleFlow(human);
        var t = Settings();
        Bridge.Throw = throwing;
        flow.Render(.016f,corner,null,new TearBatch { LeftCorner=1 },t,2);
        Check(BeadRenderer.Visible.Length == 3 && BeadRenderer.Visible.Count(d => d.Track == 4) == 1,
            "Failed dispatch must draw every drop locally once.");
        flow.Render(.016f,null,null,default,t,0);
        Check(BeadRenderer.Visible.Length == 3 && flow.Busy,"Local fallback lost existing drops on an idle frame.");
        if (throwing)
        {
            Bridge.Throw = false;
            flow.Render(.016f,null,null,default,t,1);
            Check(Bridge.Live.Count(d => d.Owner == human) == 1 && BeadRenderer.Visible.Length == 3,
                "The next successful call should not duplicate the three local fallback drops.");
        }
        flow.Dispose();
        Check(!flow.Busy && BeadRenderer.Visible.Length == 0 && Bridge.Live.Count == 0,"Incomplete release after fallback.");
    }

    static void Fallback(SkinnedMeshRenderer face,SkinnedMeshRenderer corner)
    {
        var t = Settings();
        var human = new Human { Face = new(face) };
        var flow = new ParticleFlow(human);
        int before = Bridge.Attempts.Count, probes = Bridge.Checks;
        flow.Render(.016f,null,null,default,t,1);
        Check(Bridge.Checks > probes && Bridge.Attempts.Count == before && BeadRenderer.Visible.Length == 1,
            "An inactive human should use the local path.");
        flow.Dispose();
        Bridge.Active.Add(human);
        flow = new ParticleFlow(human);
        Bridge.RejectAt = Bridge.Attempts.Count+2;
        flow.Render(.016f,corner,null,new TearBatch { LeftCorner=1 },t,2);
        int accepted = Bridge.Live.Count(d => d.Owner == human);
        Check(Bridge.Attempts.Count == before+3 && BeadRenderer.Visible.Length == 1 && accepted == 2,
            "Partial rejection lost or duplicated a drop.");
        var rejected = Bridge.Attempts[before+1];
        var field = typeof(ParticleFlow).GetField("liquid",System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance);
        var liquid = (FaceLiquid)field.GetValue(flow);
        Check(liquid.Particles.Length == 1 && liquid.Particles[0].Viscosity == rejected.Viscosity
            && liquid.Particles[0].Track == rejected.Track && liquid.Particles[0].Point.Index == rejected.Offset
            && liquid.Particles[0].Point.Weights == rejected.Weights.Value,"Fallback resampled the rejected drop.");
        Bridge.RejectAt = -1;
        flow.Dispose();
        Check(!Bridge.Live.Any(d => d.Owner == human) && BeadRenderer.Visible.Length == 0,"Mixed teardown failed.");
    }

    static void Switches(SkinnedMeshRenderer face,SkinnedMeshRenderer corner)
    {
        var human = new Human { Face = new(face) };
        var flow = new ParticleFlow(human);
        var t = Settings();
        t.StreamMin = t.StreamMax = .3f;
        flow.Render(.016f,corner,null,new TearBatch { LeftCorner=1 },t,1);
        Check(BeadRenderer.Visible.Length == 2,"Local tear and saliva missing before activation.");
        Bridge.Active.Add(human);
        int warm = face.Bakes, draws = BeadRenderer.Submissions;
        flow.Render(.06f,null,null,default,t,1);
        Check(BeadRenderer.Submissions == draws && BeadRenderer.Visible.Length == 0,
            "Activation left the previous local mesh visible.");
        Check(face.Bakes == warm && Bridge.Live.Count == 5 && Bridge.Live.Count(d=>d.Tear)==2 &&
            Bridge.Live.Any(d=>d.Tear && d.Volume==1) && Bridge.Live.Any(d=>d.Tear && Math.Abs(d.Volume-3)<.0001f),
            "Activation lost existing drops or skipped an outlet refill.");
        int clears=Bridge.Cleared.Count;
        Bridge.Active.Remove(human);
        flow.Render(.06f,null,null,default,t,1);
        Check(Bridge.Cleared.Count==clears && Bridge.Live.Count == 5,
            "Deactivation cleared particles already owned by the shared solver.");
        Check(BeadRenderer.Visible.Length == 3 && BeadRenderer.Visible.Count(d => d.Track == 4) == 1,
            "The same two outlets should continue locally after deactivation.");
        Bridge.Active.Add(human);
        flow.Render(.06f,null,null,default,t,0);
        Check(BeadRenderer.Visible.Length == 0 && Bridge.Live.Count == 10 && Bridge.Live.Where(d=>d.Tear).All(d=>d.Viscosity==0),
            "Activation must transfer local drops once and refill the same two outlets.");
        flow.StopStreams();
        flow.Render(.06f,null,null,default,t,0);
        Check(Bridge.Live.Count==10,"A scene exit must not add more drops.");
        flow.Render(12,null,null,default,t,0);
        Check(flow.Busy,"Active solver drops must outlive the sender's nominal lease.");
        t.ParticleTears = false;
        flow.Render(.016f,null,null,default,t,0);
        Check(Bridge.Cleared.LastOrDefault() == (human,true,false) && Bridge.Live.Count == 6 && flow.Busy,
            "Turning off tears should leave draining saliva alone.");
        Bridge.Live.Clear();
        flow.Render(.016f,null,null,default,t,0);
        Check(!flow.Busy,"Empty solver kept ownership polling alive.");
        var other=Bridge.Replacement=new Human { Face=new(face) };
        Check(FluidBridge.CurrentHuman(human)==other,"The high/low model lookup did not bind.");
        flow.Rebind(other);
        Bridge.Replacement=null;
        Bridge.Active.Add(other);
        flow.Render(.016f,null,null,default,t,1);
        Check(Bridge.Live.Single().Owner==other,"New submission still used the old model.");
        flow.Dispose();
        Check(Bridge.Live.Count==0,"Explicit plugin disable must still clear all owned drops.");
    }
}
