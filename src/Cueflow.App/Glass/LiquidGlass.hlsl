// Liquid glass for WPF (ps_3_0). Ported from charles-liquid-glass (kit/liquid-glass.js, GLASS shader):
// rim refraction along the rim's normal (or toward the centre for the prism look), per-channel dispersion,
// a sharp rim round a blurred middle (dome), the bevel's light, white tint, inset "lips", and the white rim.
// Added for Cueflow: a rounded-rectangle shape (signed distance, not a texture), saturation and brightness,
// a scrim for the player's content, grain, a neon rim that breathes with the bass, and an overlay mode for
// windows whose backdrop the app can't see (the system acrylic shows through and only the glass's own
// light is drawn).
//
// Lengths are in DIPs of the element; uv is 0..1 over it.

sampler2D Sharp : register(s0);   // what is behind the glass, sharp
sampler2D Soft  : register(s1);   // the same, blurred (or, in shader-blur mode, unused)

float4 Size   : register(c0);  // w, h, corner radius, edge ramp
float4 Refr   : register(c1);  // refract, bevel, curve, aim at centre (1) or along the rim normal (0)
float4 Disp   : register(c2);  // dispersion r, g, b, source (0 sharp, 1 pre-blurred, 2 blur here, 3 none: overlay)
float4 Tint   : register(c3);  // rgb, amount
float4 Light  : register(c4);  // light dir x, y, gain, reach
float4 Light2 : register(c5);  // curve, lift, saturation, brightness
float4 Rim    : register(c6);  // width, alpha, narrower at the sides, greyer at the sides
float4 Rim2   : register(c7);  // softness, wider where facing (faceWide), face dir x, y
float4 Lips   : register(c8);  // bottom lip alpha, top lip alpha, lip scale (units -> DIP), top specular
float4 Fx     : register(c9);  // grain, neon, bass 0..1, shader-blur radius
float4 NeonA  : register(c10); // rgb, rimSharp t0
float4 NeonB  : register(c11); // rgb, rimSharp t1
float4 ScrimA : register(c12); // rgb (top left), alpha
float4 ScrimB : register(c13); // rgb (bottom right), prism shimmer with the bass

static const float3 LUMA = float3(0.2126, 0.7152, 0.0722);

float boxSd(float2 p, float2 c, float r)
{
    float2 q = abs(p - c) - (c - r);
    return length(max(q, 0)) + min(max(q.x, q.y), 0) - r;
}

float3 sharpAt(float2 px) { return tex2Dlod(Sharp, float4(px / Size.xy, 0, 0)).rgb; }

float3 softAt(float2 px)
{
    float2 uv = px / Size.xy;
    if (Disp.w < 0.5) return tex2Dlod(Sharp, float4(uv, 0, 0)).rgb;
    if (Disp.w < 1.5) return tex2Dlod(Soft, float4(uv, 0, 0)).rgb;
    // Blur here (a live video behind the glass): 16 taps on a golden-angle spiral.
    float3 acc = tex2Dlod(Sharp, float4(uv, 0, 0)).rgb;
    float r = Fx.w;
    [unroll] for (int i = 1; i < 16; i++)
    {
        float a = i * 2.39996;
        float d = sqrt(i / 15.0) * r;
        acc += tex2Dlod(Sharp, float4((px + float2(cos(a), sin(a)) * d) / Size.xy, 0, 0)).rgb;
    }
    return acc / 16.0;
}

// A CSS-style inset shadow of the shape moved by dy and blurred by sigma: 0 deep inside, up to 1 at the rim.
float lip(float2 p, float2 c, float r, float dy, float sigma)
{
    float sd = boxSd(p - float2(0, dy), c, r);
    return 1 - saturate(0.5 - sd / (2.5 * sigma));
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 size = Size.xy;
    float2 p = uv * size;
    float2 c = size * 0.5;
    float R = min(Size.z, min(c.x, c.y));
    float sd = boxSd(p, c, R);
    float cover = saturate(0.5 - sd / Size.w);
    if (cover <= 0) return float4(0, 0, 0, 0);
    float e = max(-sd, 0);                       // DIPs in from the rim

    // The rim's outward normal, from a rounder copy of the shape so the bevel bends smoothly round corners.
    float Rn = min(max(R, Refr.y), min(c.x, c.y));
    float2 qn = abs(p - c) - (c - Rn);
    float2 nl = (qn.x > 0 && qn.y > 0) ? normalize(qn) : (qn.x > qn.y ? float2(1, 0) : float2(0, 1));
    float2 sgn = float2(p.x < c.x ? -1 : 1, p.y < c.y ? -1 : 1);
    float2 n = nl * sgn;

    bool overlay = Disp.w > 2.5;
    float3 col = 0;
    float bodyA = 1;
    if (!overlay)
    {
        // Refraction: look further in, more the nearer the rim.
        float t = saturate(1 - e / max(Refr.y, 1e-3));
        float k = Refr.x * pow(t, Refr.z);
        float2 toC = p - c;
        float2 aim = Refr.w > 0.5 ? toC / max(length(toC), 1e-3) : n;
        float3 disp = 1 + (Disp.rgb - 1) * (1 + ScrimB.a * Fx.z);
        if (Disp.w > 1.5)
        {
            col = softAt(p - aim * k);
        }
        else
        {
            col = float3(softAt(p - aim * k * disp.r).r, softAt(p - aim * k * disp.g).g, softAt(p - aim * k * disp.b).b);
        }
        // The dome: the band where the rim bends reads the sharp page, bent the same way.
        if (NeonB.a > 0)
        {
            float3 s = float3(sharpAt(p - aim * k * disp.r).r, sharpAt(p - aim * k * disp.g).g, sharpAt(p - aim * k * disp.b).b);
            col = lerp(col, s, smoothstep(NeonA.a, NeonB.a, t));
        }

        // The bevel's light, then saturation, brightness and the look's tint.
        float bev = pow(saturate(1 - e / max(Light.w, 1e-3)), Light2.x);
        col = saturate(col + Light.z * bev * dot(n, Light.xy) + Light2.y * bev);
        float l = dot(col, LUMA);
        col = saturate(lerp(l.xxx, col, Light2.z) * Light2.w);
        col = lerp(col, Tint.rgb, Tint.a);
    }

    // The scrim the player's text sits on: a diagonal gradient (the album's colours).
    float3 scrim = lerp(ScrimA.rgb, ScrimB.rgb, saturate((uv.x + uv.y) * 0.5));
    if (overlay)
    {
        col = scrim;
        bodyA = ScrimA.a;
    }
    else
    {
        col = lerp(col, scrim, ScrimA.a);
    }

    // Grain (velvet).
    float g = frac(sin(dot(floor(p), float2(12.9898, 78.233))) * 43758.5453) - 0.5;
    col = saturate(col + g * Fx.x);

    // The lips: bright inset shadows inside the bottom and the top of the rim, and the top specular.
    float s1 = Lips.z;
    float lipB = Lips.x * lip(p, c, R, -11.88 * s1, 7.77 * s1);
    float lipT = Lips.y * lip(p, c, R, 5.36 * s1, 4.62 * s1);
    float spec = Lips.w * pow(saturate(1 - e / max(Rim.x * 4, 1)), 2) * saturate(-n.y);
    float white = saturate(lipB + lipT + spec);

    // The rim: a white stroke, a little narrower and greyer at the sides; neon tints it and glows inward.
    float nx4 = nl.x * nl.x; nx4 *= nx4;
    float facing = dot(n, Rim2.zw);
    float rw = Rim.x * (1 - Rim.z * nx4) * (1 + Rim2.y * max(facing, 0));
    float core = saturate((rw - e) / (2 * max(Rim2.x, 0.05)) + 0.5) * Rim.y;
    float3 rimCol = (1 - Rim.w * nx4).xxx;
    float3 glow = 0;
    if (Fx.y > 0)
    {
        float ang = atan2(p.y - c.y, p.x - c.x) / 6.28318 + 0.5;
        float3 neon = lerp(NeonA.rgb, NeonB.rgb, 0.5 + 0.5 * sin(ang * 6.28318 * 2 + Fx.z * 1.5));
        float beat = 0.55 + 0.45 * Fx.z;
        rimCol = lerp(rimCol, neon * (0.8 + 0.6 * Fx.z), Fx.y);
        glow = neon * Fx.y * beat * exp(-e / max(rw * 5, 1)) * 0.9;
    }

    // Compose (premultiplied).
    float3 rgb = col * bodyA;
    float a = bodyA;
    rgb = rgb * (1 - white) + white;            a = a * (1 - white) + white;
    rgb += glow;                                a = saturate(a + dot(glow, LUMA));
    rgb = rgb * (1 - core) + rimCol * core;     a = a * (1 - core) + core;
    return float4(saturate(rgb) * cover, saturate(a) * cover);
}
