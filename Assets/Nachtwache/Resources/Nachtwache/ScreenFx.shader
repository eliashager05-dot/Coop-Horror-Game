// Full-screen look for the player camera (Built-in pipeline, OnRenderImage):
// bloom around bright lights, a soft highlight roll-off, chromatic fringes towards the edges,
// desaturated cold/warm split toning, contrast, slightly lifted blacks, heavy vignette and
// animated film grain that is strongest in the dark. _Fear (0..1) pushes everything further
// when the Hollow is close.
// Pass 0 = final image, passes 1-3 build the bloom (bright pass, downsample, upsample).
// Lives in Resources so it is included in player builds.
Shader "Hidden/Nachtwache/ScreenFx"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _BloomTex ("Bloom", 2D) = "black" {}
        _BaseTex ("Base", 2D) = "black" {}
    }

    CGINCLUDE
    #include "UnityCG.cginc"

    sampler2D _MainTex;
    float4 _MainTex_TexelSize;
    sampler2D _BloomTex;
    sampler2D _BaseTex;
    float _Threshold, _Knee;

    // bright pass: only what is brighter than the threshold glows, with a soft knee
    // (4 taps, averaged with weights that tame single very bright pixels so the glow does not sparkle)
    half4 fragPrefilter(v2f_img i) : SV_Target
    {
        float4 o = _MainTex_TexelSize.xyxy * float4(-0.5, -0.5, 0.5, 0.5);
        half3 a = tex2D(_MainTex, i.uv + o.xy).rgb;
        half3 b = tex2D(_MainTex, i.uv + o.zy).rgb;
        half3 c = tex2D(_MainTex, i.uv + o.xw).rgb;
        half3 d = tex2D(_MainTex, i.uv + o.zw).rgb;
        half wa = 1.0 / (1.0 + max(a.r, max(a.g, a.b)));
        half wb = 1.0 / (1.0 + max(b.r, max(b.g, b.b)));
        half wc = 1.0 / (1.0 + max(c.r, max(c.g, c.b)));
        half wd = 1.0 / (1.0 + max(d.r, max(d.g, d.b)));
        half3 col = (a * wa + b * wb + c * wc + d * wd) / max(wa + wb + wc + wd, 1e-4);
        // a single invalid pixel (NaN/Inf, e.g. from a broken tangent) would otherwise be
        // spread by the blur into a large bright or black blob
        if (any(isnan(col)) || any(isinf(col))) col = 0;
        col = min(col, 32.0);

        half br = max(col.r, max(col.g, col.b));
        half soft = clamp(br - _Threshold + _Knee, 0.0, 2.0 * _Knee);
        soft = soft * soft / (4.0 * _Knee + 1e-4);
        half contrib = max(soft, br - _Threshold) / max(br, 1e-4);
        return half4(col * contrib, 1.0);
    }

    // downsample: centre plus four diagonal taps (dual filter)
    half4 fragDown(v2f_img i) : SV_Target
    {
        float2 t = _MainTex_TexelSize.xy;
        half3 s = tex2D(_MainTex, i.uv).rgb * 4.0;
        s += tex2D(_MainTex, i.uv + t * float2(-1, -1)).rgb;
        s += tex2D(_MainTex, i.uv + t * float2( 1, -1)).rgb;
        s += tex2D(_MainTex, i.uv + t * float2(-1,  1)).rgb;
        s += tex2D(_MainTex, i.uv + t * float2( 1,  1)).rgb;
        return half4(s / 8.0, 1.0);
    }

    // upsample the smaller level with a tent filter and add the level of this size
    half4 fragUp(v2f_img i) : SV_Target
    {
        float2 t = _MainTex_TexelSize.xy;
        half3 s = tex2D(_MainTex, i.uv).rgb * 4.0;
        s += tex2D(_MainTex, i.uv + t * float2(-1,  0)).rgb * 2.0;
        s += tex2D(_MainTex, i.uv + t * float2( 1,  0)).rgb * 2.0;
        s += tex2D(_MainTex, i.uv + t * float2( 0, -1)).rgb * 2.0;
        s += tex2D(_MainTex, i.uv + t * float2( 0,  1)).rgb * 2.0;
        s += tex2D(_MainTex, i.uv + t * float2(-1, -1)).rgb;
        s += tex2D(_MainTex, i.uv + t * float2( 1, -1)).rgb;
        s += tex2D(_MainTex, i.uv + t * float2(-1,  1)).rgb;
        s += tex2D(_MainTex, i.uv + t * float2( 1,  1)).rgb;
        return half4(s / 16.0 + tex2D(_BaseTex, i.uv).rgb, 1.0);
    }
    ENDCG

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        // 0: final image
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag

            float _Grain, _Vignette, _Aberration, _Desat, _Contrast, _Lift, _Seed, _Fear, _Pulse, _Bloom;
            float4 _ShadowTint, _HighTint;

            float hash(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            // leaves everything below 0.75 untouched and rolls brighter values off smoothly
            // towards white instead of clipping them (bloom and lamp bulbs go above 1)
            float3 shoulder(float3 c)
            {
                const float k = 0.75;
                float3 over = max(c - k, 0.0);
                return min(c, k) + (1.0 - k) * (1.0 - exp(-over / (1.0 - k)));
            }

            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 uv = i.uv;
                float2 d = uv - 0.5;
                float r2 = dot(d, d);

                // chromatic aberration, grows towards the edges and with fear
                float ca = _Aberration * (1.0 + _Fear * 2.5) * r2;
                float3 c;
                c.r = tex2D(_MainTex, uv - d * ca).r;
                c.g = tex2D(_MainTex, uv).g;
                c.b = tex2D(_MainTex, uv + d * ca).b;
                if (any(isnan(c)) || any(isinf(c))) c = 0; // never let an invalid pixel through

                // bloom (our own render texture: flip it when the camera image is upside down,
                // which happens on Direct3D with anti-aliasing)
                float2 buv = uv;
                #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0) buv.y = 1.0 - buv.y;
                #endif
                c += tex2D(_BloomTex, buv).rgb * _Bloom;
                c = shoulder(c);

                // grading (gamma space)
                float l = dot(c, float3(0.299, 0.587, 0.114));
                c = lerp(c, l.xxx, saturate(_Desat + _Fear * 0.3));
                c *= lerp(_ShadowTint.rgb, _HighTint.rgb, saturate(l * 1.8));
                c = saturate((c - 0.2) * _Contrast + 0.2); // pivot low: keeps the darks readable
                c = c * (1.0 - _Lift) + _Lift * _ShadowTint.rgb;

                // vignette (pulses with the heartbeat when afraid)
                float vig = r2 * _Vignette * (1.0 + _Fear * 0.25 + _Pulse * _Fear * 0.2);
                c *= 1.0 - 0.85 * smoothstep(0.12, 0.85, vig);

                // film grain, stronger in the dark
                float n = hash(floor(i.uv * _ScreenParams.xy) + _Seed * 131.0) - 0.5;
                c += n * _Grain * (1.25 - l) * (1.0 + _Fear * 0.8);

                return fixed4(saturate(c), 1.0);
            }
            ENDCG
        }

        // 1: bloom bright pass
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragPrefilter
            ENDCG
        }

        // 2: bloom downsample
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragDown
            ENDCG
        }

        // 3: bloom upsample
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragUp
            ENDCG
        }
    }
    Fallback Off
}
