// The face shader reads UV0. The water simulation stores unpremultiplied
// color in RGB and liquid amount (not opacity) in A.
cbuffer Draw : register(b0) { float4x4 objectToWorld; }
cbuffer Frame : register(b1) { float4x4 viewProjection : packoffset(c17); }
struct Vertex { float4 position : SV_Position; float2 uv : TEXCOORD0; };
Vertex VS(float4 xyz : POSITION, float2 uv : TEXCOORD0)
{
    Vertex o;
    o.position = mul(viewProjection, mul(objectToWorld, float4(xyz.xyz, 1)));
    o.uv = uv;
    return o;
}

Texture2D tears : register(t0);
Texture2D source : register(t1);
SamplerState sampleTears : register(s1);
SamplerState sampleMain : register(s0);
cbuffer Parameters : register(b0)
{
    float4 point2 : packoffset(c0);
    float4 point3 : packoffset(c1);
    float4 point4 : packoffset(c2);
    float4 pointRadius : packoffset(c3);
    float4 colorAmount : packoffset(c4);
    float operation : packoffset(c5);
    float fade : packoffset(c5.y);
    float film : packoffset(c5.z);
    float filmRate : packoffset(c5.w);
}
float evaporate(float amount, float loss)
{
    // Split a step crossing the retention threshold. The portion above
    // the film evaporates normally, even during multi-step catch-up.
    float remaining = amount - loss;
    float filmLoss = clamp(film - remaining, 0, loss);
    return max(0, remaining + filmLoss * (1 - filmRate));
}
float seed(float2 uv, float4 p)
{
    float2 delta = (uv - p.xy) * p.zw;
    return 1 - smoothstep(.075, 1, dot(delta, delta));
}
float mergeCoverage(float a, float b, bool refill)
{
    return refill ? max(a,b) : a+b;
}
float4 PS(Vertex i) : SV_Target
{
    float4 a = source.Sample(sampleMain, i.uv);
    // Visible water replaces the covered part of the private trail.
    // Hidden water can only reduce the trail's amount. Account for the
    // last evaporation step before the mask returns to zero.
    if (operation >= 9)
    {
        float water = tears.SampleLevel(sampleTears, i.uv, 0).a;
        if (water <= 0) return a;
        if (operation == 9) return float4(0,0,0,0);
        a.w = min(a.w, max(0, water - fade));
        return a;
    }
    if (operation < 0)
    {
        a.w = evaporate(a.w, -operation);
        return a;
    }
    float4 b;
    [branch] if (operation > 0)
    {
        // 1..4 add new drops. 5..8 replenish existing sources only up
        // to their target, even on a flat face or at overlapping outlets.
        bool refill = operation > 4;
        float count = refill ? operation - 4 : operation;
        a.w = evaporate(a.w, fade);
        float coverage = seed(i.uv, pointRadius);
        if (count > 1) coverage = mergeCoverage(coverage, seed(i.uv, point2), refill);
        if (count > 2) coverage = mergeCoverage(coverage, seed(i.uv, point3), refill);
        if (count > 3) coverage = mergeCoverage(coverage, seed(i.uv, point4), refill);
        float target = colorAmount.w * coverage;
        b = float4(colorAmount.rgb, refill ? max(0, target - a.w) : target);
    }
    else b = tears.SampleLevel(sampleTears, i.uv, 0);
    float amount = a.a + b.a;
    return float4(lerp(a.rgb, b.rgb, b.a / max(1e-6, amount)), amount);
}
