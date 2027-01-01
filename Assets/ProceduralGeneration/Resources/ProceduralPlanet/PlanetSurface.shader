// Built-in render pipeline surface shader for ProceduralPlanet meshes.
// Albedo comes from vertex colour RGB, smoothness from vertex colour alpha.
// Terrain Detail mode: meshes built with PlanetSurfaceMode.TerrainDetail carry UV3 =
// (sea-level radius, rock, signed curvature, water). When UV3 is absent (x == 0) the output is exactly the
// plain vertex-colour look. Detail is evaluated per pixel in object space divided by the radius, so it is
// continuous (no longitude seam), independent of mesh resolution and identical at any planet size.
Shader "Procedural Generation/Planet Surface"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _Glossiness ("Smoothness Scale", Range(0,1)) = 1
        _Metallic ("Metallic", Range(0,1)) = 0

        [Header(Terrain Detail mode only)]
        _DetailScale ("Detail Scale (per radius)", Range(1, 200)) = 40
        _DetailStrength ("Detail Strength", Range(0, 1)) = 0.7
        _BlendNoise ("Border Breakup", Range(0, 1)) = 0.6
        _RockColor ("Rock Tint (A = amount)", Color) = (0.42, 0.39, 0.36, 0.6)
        _StrataFrequency ("Rock Strata (per radius)", Range(0, 400)) = 120
        _DepositColor ("Deposit Tint (A = amount)", Color) = (0.74, 0.66, 0.48, 0.45)
        _HighlightStrength ("Ridge Highlight", Range(0, 1)) = 0.4
        _SoilDetail ("Soil Detail (optional, grey = neutral)", 2D) = "grey" {}
        _RockDetail ("Rock Detail (optional, grey = neutral)", 2D) = "grey" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0

        fixed4 _Color;
        half _Glossiness;
        half _Metallic;

        float _DetailScale;
        half _DetailStrength;
        half _BlendNoise;
        half4 _RockColor;
        float _StrataFrequency;
        half4 _DepositColor;
        half _HighlightStrength;
        sampler2D _SoilDetail;
        float4 _SoilDetail_ST;
        sampler2D _RockDetail;
        float4 _RockDetail_ST;

        struct Input
        {
            float4 color : COLOR;
            float3 worldNormal;
            float3 detailPos;   // object position / sea-level radius
            float4 terrain;     // x = enabled (0/1), y = rock, z = signed curvature, w = water
        };

        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            float radius = v.texcoord3.x;
            float enabled = radius > 1e-6 ? 1.0 : 0.0;
            o.detailPos = v.vertex.xyz / max(radius, 1e-6) * enabled;
            o.terrain = float4(enabled, v.texcoord3.yzw * enabled);
        }

        float Hash13 (float3 p)
        {
            p = frac(p * float3(0.1731, 0.1377, 0.1997) + 0.123);
            p += dot(p, p.zxy + 31.32);
            return frac((p.x + p.y) * p.z * 1.731);
        }

        float ValueNoise (float3 p)
        {
            float3 i = floor(p);
            float3 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float x00 = lerp(Hash13(i),                  Hash13(i + float3(1, 0, 0)), f.x);
            float x10 = lerp(Hash13(i + float3(0, 1, 0)), Hash13(i + float3(1, 1, 0)), f.x);
            float x01 = lerp(Hash13(i + float3(0, 0, 1)), Hash13(i + float3(1, 0, 1)), f.x);
            float x11 = lerp(Hash13(i + float3(0, 1, 1)), Hash13(i + float3(1, 1, 1)), f.x);
            return lerp(lerp(x00, x10, f.y), lerp(x01, x11, f.y), f.z);
        }

        float Fbm (float3 p) // 0..1
        {
            float sum = 0.0, amp = 0.5;
            for (int k = 0; k < 4; k++)
            {
                sum += amp * ValueNoise(p);
                p = p * 2.03 + 17.1;
                amp *= 0.5;
            }
            return sum / 0.9375;
        }

        half3 Triplanar (sampler2D tex, float4 st, float3 p, float3 w)
        {
            return tex2D(tex, p.yz * st.xy + st.zw).rgb * w.x
                 + tex2D(tex, p.xz * st.xy + st.zw).rgb * w.y
                 + tex2D(tex, p.xy * st.xy + st.zw).rgb * w.z;
        }

        // Perturbs only the transition zone of a weight: 0 and 1 stay exact.
        float BreakUp (float w, float n)
        {
            return saturate(w + (n - 0.5) * _BlendNoise * w * (1.0 - w) * 4.0);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            half3 baseCol = IN.color.rgb;
            half baseSmooth = IN.color.a;
            o.Albedo = baseCol * _Color.rgb;
            o.Smoothness = baseSmooth * _Glossiness;
            o.Metallic = _Metallic;
            o.Alpha = 1;

            UNITY_BRANCH
            if (IN.terrain.x <= 0.5) return;

            float3 dp = IN.detailPos;
            float3 p = dp * _DetailScale;
            float n = Fbm(p);
            float nf = Fbm(p * 4.13 + 31.7);
            half k = _DetailStrength;

            // Triplanar weights from the object-space surface normal.
            float3 objN = mul(IN.worldNormal, (float3x3)unity_ObjectToWorld);
            float3 tw = pow(abs(objN), 4.0);
            tw /= max(dot(tw, 1.0), 1e-5);
            float3 tp = p * 0.25;
            half3 soilTex = Triplanar(_SoilDetail, _SoilDetail_ST, tp, tw) * unity_ColorSpaceDouble.rgb;
            half3 rockTex = Triplanar(_RockDetail, _RockDetail_ST, tp, tw) * unity_ColorSpaceDouble.rgb;

            float rock = BreakUp(IN.terrain.y, n);
            float deposit = BreakUp(saturate(IN.terrain.z), nf) * (1.0 - rock);
            float ridge = saturate(-IN.terrain.z);
            float water = BreakUp(IN.terrain.w, nf);
            half lum = dot(baseCol, half3(0.299, 0.587, 0.114));

            // Flat soil: mottled base colour.
            half3 col = baseCol * lerp(1.0, 0.72 + 0.56 * (0.65 * n + 0.35 * nf), k) * soilTex;

            // Steep rock: tinted, banded by height above the core, fine grain.
            float strata = 0.5 + 0.5 * sin((length(dp) * _StrataFrequency + n * 1.5) * 6.2831853);
            half3 rockCol = lerp(baseCol, _RockColor.rgb * (0.6 + 0.8 * lum), _RockColor.a)
                          * lerp(1.0, (0.7 + 0.3 * strata) * (0.75 + 0.5 * nf), k) * rockTex;
            col = lerp(col, rockCol, rock);

            // Hollows collect smooth deposits; convex ridges catch light.
            half3 depositCol = lerp(baseCol, _DepositColor.rgb, _DepositColor.a) * lerp(1.0, 0.9 + 0.2 * n, k) * soilTex;
            col = lerp(col, depositCol, deposit);
            col = lerp(col, lerp(col, lum, 0.35) * 1.35 + 0.03, ridge * _HighlightStrength);

            // Water keeps its gradient colour with faint ripples.
            col = lerp(col, baseCol * lerp(1.0, 0.9 + 0.2 * nf, k), water);

            half smooth = lerp(baseSmooth, baseSmooth * 0.45, rock);
            smooth = lerp(smooth, baseSmooth * lerp(1.0, 0.85 + 0.15 * nf, k), water);

            o.Albedo = saturate(col) * _Color.rgb;
            o.Smoothness = smooth * _Glossiness;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
