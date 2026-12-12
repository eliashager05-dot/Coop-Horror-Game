// Full-screen look for the player camera (Built-in pipeline, OnRenderImage):
// chromatic fringes towards the edges, desaturated cold/warm split toning, contrast,
// slightly lifted blacks, heavy vignette and animated film grain that is strongest in the
// dark. _Fear (0..1) pushes everything further when the Hollow is close.
// Lives in Resources so it is included in player builds.
Shader "Hidden/Nachtwache/ScreenFx"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Grain, _Vignette, _Aberration, _Desat, _Contrast, _Lift, _Seed, _Fear, _Pulse;
            float4 _ShadowTint, _HighTint;

            float hash(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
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
    }
    Fallback Off
}
