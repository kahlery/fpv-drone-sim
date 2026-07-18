// Fullscreen UI overlay that mimics an analog 5.8GHz FPV video link:
// constant scanlines/static, plus row-tearing glitches that get more
// frequent as _SignalQuality drops or _GlitchBoost is kicked (impacts).
// Drawn as a raycastTarget=false Image on top of the whole HUD canvas so
// the OSD text underneath is "baked into" the transmitted picture too,
// same as a real analog goggle feed.
Shader "FPV/AnalogOverlay"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _TintColor ("Analog Tint", Color) = (0.85, 1.0, 0.85, 1)
        _SignalQuality ("Signal Quality (1 = clean)", Range(0,1)) = 1
        _GlitchBoost ("Glitch Boost (impact kick)", Range(0,1)) = 0
        _ScanlineIntensity ("Scanline Intensity", Range(0,1)) = 0.16
        _NoiseIntensity ("Base Noise Intensity", Range(0,1)) = 0.05
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float2 texcoord : TEXCOORD0;
                float4 color : COLOR;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 texcoord : TEXCOORD0;
                float4 color : COLOR;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _TintColor;
            float _SignalQuality;
            float _GlitchBoost;
            float _ScanlineIntensity;
            float _NoiseIntensity;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.color = v.color;
                return o;
            }

            float hash(float2 p)
            {
                return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float t = _Time.y;
                float staticAmount = saturate(1.0 - _SignalQuality);
                float glitchDrive = saturate(staticAmount + _GlitchBoost);

                // Row-tearing glitch: the screen is split into horizontal
                // bands, re-rolled ~14 times a second; on a clean signal
                // (glitchDrive ~ 0) the chance is ~0 so nothing streaks -
                // it only kicks in as the link degrades or right after an
                // impact.
                float band = floor(i.texcoord.y * 40.0);
                float tick = floor(t * 14.0);
                float bandSeed = hash(float2(band, tick));
                float glitchChance = glitchDrive * glitchDrive * 0.12;
                float glitchActive = step(1.0 - glitchChance, bandSeed);

                // Constant static speckle, denser as signal degrades.
                float speckle = hash(i.texcoord * _ScreenParams.xy + t * 97.0);
                float noise = (speckle - 0.5) * (_NoiseIntensity + staticAmount * 0.5 + _GlitchBoost * 0.6);

                // Faint horizontal scanlines.
                float scan = sin(i.texcoord.y * _ScreenParams.y * 3.14159);
                float scanline = scan * _ScanlineIntensity;

                fixed4 col = _TintColor;
                col.rgb += noise;
                col.rgb -= scanline * 0.5;
                col.rgb = lerp(col.rgb, fixed3(1, 1, 1), glitchActive * 0.4);

                float alpha = 0.03 + abs(noise) * 0.6 + abs(scanline) * 0.5;
                alpha += glitchActive * 0.3;
                alpha += staticAmount * staticAmount * 0.15;
                alpha += _GlitchBoost * 0.2;
                col.a = saturate(alpha) * i.color.a;

                return col;
            }
            ENDCG
        }
    }
}
