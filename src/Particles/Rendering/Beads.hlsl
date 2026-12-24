// D3D11, Unity 6000 URP. The builder binds only the non-instanced forward pass.
// Positions are in world space. All four vertices share a center and surface
// axis. The corner signs and absolute radius are carried by UV0.
cbuffer Frame : register(b0)
{
    float4 screen : packoffset(c3);
    float3 eye : packoffset(c21);
    float4 rtScale : packoffset(c28);
    float4x4 view : packoffset(c66);
    float4x4 vp : packoffset(c78);
};
cbuffer Bead : register(b1) { float refraction : packoffset(c6); };
Texture2D<float4> opaque : register(t1);
SamplerState bilinear : register(s0);

struct SamplePoint
{
    float4 position : SV_Position;
    float3 center : TEXCOORD0;
    float3 axis : TEXCOORD1;
    float3 delta : TEXCOORD2;
    float radius : TEXCOORD3;
    float3 end : TEXCOORD4;
};

SamplePoint VS(float4 xyz : POSITION, float3 axis : NORMAL, float2 uv : TEXCOORD0, float4 halfSpan : TANGENT)
{
    SamplePoint s;
    s.radius = abs(uv.x);
    s.axis = axis * rsqrt(max(dot(axis, axis), 1e-12));
    s.center = xyz.xyz + s.axis * (.08 * s.radius);
    bool ortho = vp._m33 == 1 && dot(vp[3].xyz, vp[3].xyz) == 0;
    float3 direction = ortho ? view[2].xyz : normalize(eye - s.center);
    float3 right = normalize(cross(view[1].xyz, direction));
    float3 up = cross(direction, right);
    s.end = halfSpan.xyz;
    float2 extra = abs(float2(dot(right,s.end),dot(up,s.end)));
    uv += sign(uv) * extra;
    s.delta = 1.02 * (uv.x * right + uv.y * up);
    s.position = mul(vp, float4(s.center + s.delta, 1));
    return s;
}

float panel(float3 R, float3 axis, float2 size, float spread){
    float3 right=normalize(cross(float3(0,1,0),axis));
    float3 up=cross(axis,right);
    float2 uv=abs(float2(dot(R,right),dot(R,up)));
    float2 mask=1-smoothstep(size-spread,size+spread,uv);
    return mask.x*mask.y*smoothstep(.1,.45,dot(R,axis));
}
// Fixed studio lights. R is a world-space reflection vector, independent of tint opacity.
float3 lightRig(float3 R){
    float3 c=lerp(float3(.06,.024,.016),float3(.48,.65,.78),smoothstep(-.4,.95,R.y));
    c*=.14+.7*smoothstep(-.15,.42,R.y);
    c+=float3(1,.93,.84)*panel(R,normalize(float3(-.79,.39,.62)),float2(.18,.63),.055)*26;
    c+=float3(.72,.89,1)*panel(R,normalize(float3(.86,.02,-.6)),float2(.125,.78),.04)*12;
    c+=float3(.99,.88,.72)*panel(R,normalize(float3(.34,-.67,.82)),float2(.37,.067),.04)*6;
    c+=float3(.6,.81,1)*panel(R,normalize(float3(-.46,.75,-.53)),float2(.81,.17),.064)*4.65;
    c+=float3(.8,.96,1)*panel(R,normalize(float3(.19,.85,.39)),float2(.72,.14),.045)*7.5;
    return c;
}

// Cast the view ray against a sphere in free flight or a flattened bead
// on skin. Its gradient and front surface depth are analytic, so gauging
// contact against opaque objects does not depend on the quad plane.
float4 PS(SamplePoint s, out float depth : SV_Depth) : SV_Target
{
    bool ortho = vp._m33 == 1 && dot(vp[3].xyz, vp[3].xyz) == 0;
    float3 V = ortho ? view[2].xyz : normalize((eye - s.center) - s.delta);
    // Scale the normal axis into a spherical coordinate system. In that
    // space, solve a cylinder first and fall back to either rounded cap.
    const float k = 1 / .66 - 1;
    float3 q = (s.delta + k * dot(s.delta,s.axis) * s.axis) / s.radius;
    float3 v = V + k * dot(V,s.axis) * s.axis;
    float3 end = (s.end + k * dot(s.end,s.axis) * s.axis) / s.radius;
    float len = length(end);
    float3 along = end / max(len, 1e-8);
    float ax = dot(q,along), av = dot(v,along);
    float3 x = q - ax * along;
    float3 y = v - av * along;
    float a = max(dot(y,y),1e-8);
    float b = dot(x,y);
    float discriminant = b*b - a * (dot(x,x)-1);
    float t = (sqrt(max(0,discriminant))-b)/a;
    float dAxis = ax + t * av;
    float3 center = along * clamp(dAxis,-len,len);
    if (abs(dAxis) > len || (len > 0 && a < 1e-6))
    {
        center = end * sign(a < 1e-6 ? av : dAxis);
        x = q - center;
        a = dot(v,v);
        b = dot(x,v);
        discriminant = b*b - a * (dot(x,x)-1);
        t = (sqrt(max(0,discriminant))-b)/a;
    }
    clip(discriminant);
    float3 hit = s.delta + s.radius * t * V;
    float4 projected = mul(vp, float4(s.center + hit, 1));
    depth = projected.z / projected.w;
    float3 surface = q + t*v - center;
    float3 N = normalize(surface + k * dot(surface,s.axis) * s.axis);
    float d = saturate(dot(V, N));
    float fresnel = .0204 + .9796 * pow(1 - d, 5);
    float3 spec = lightRig(reflect(-V, N)) * fresnel;
    float3 rgb = float3(.62, .8, .86) * .06 * (1 - fresnel) + spec;
    float alpha = 1 - .94 * (1 - fresnel);

    // Keep premultiplied transparency for cameras with no opaque copy
    // (including Unity's tiny fallback textures) or with refraction off.
    [branch] if (refraction > 0)
    {
        uint width, height;
        opaque.GetDimensions(width, height);
        [branch] if (width > 2 && height > 2)
        {
            float2 normal = mul((float3x3)view, N).xy * float2(1, -1);
            float3 nx = ddx(N), ny = ddy(N);
            float px = rsqrt(max(1e-7, max(dot(nx, nx), dot(ny, ny))));
            float2 shift = -normal * (.4 + .6 * d) * min(refraction * screen.y, 1.05 * px);
            float2 extent = all(rtScale.xy > 0) ? rtScale.xy : float2(1, 1);
            float2 uv = saturate((s.position.xy + shift) / screen.xy) * extent;
            rgb += opaque.SampleLevel(bilinear, uv, 0).rgb * (1 - alpha);
            alpha = 1;
        }
    }
    return float4(rgb, alpha);
}
