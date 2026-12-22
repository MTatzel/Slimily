Shader "Slimily/SlimeMetaball"
{
    Properties
    {
        _MainTex ("Metaball RenderTexture", 2D) = "white" {}
        _FillColor ("Kern-Farbe", Color) = (1.0, 0.62, 0.82, 1.0)
        _EdgeColor ("Rand-Farbe", Color) = (0.88, 0.28, 0.58, 1.0)
        _OutlineColor ("Outline-Farbe", Color) = (0.22, 0.04, 0.14, 1.0)
        _HighlightColor ("Glanz- und Blasenfarbe", Color) = (1.0, 0.95, 0.98, 1.0)

        _BodyOpacity ("Gelee-Deckkraft", Range(0.2, 1.0)) = 0.72
        _Threshold ("Schwellenwert (Cutoff)", Range(0.1, 0.9)) = 0.42
        _OutlinePixels ("Outline-Dicke (Pixel)", Range(1.0, 6.0)) = 2.4
        _Softness ("Kanten-Glaettung", Range(0.005, 0.08)) = 0.02

        [Header(Gelee und Blaeschen)]
        _BubbleScale ("Blasen-Raster", Range(20.0, 250.0)) = 120.0
        _BubbleAmount ("Blasendichte", Range(0.0, 1.0)) = 0.45
        _BubbleSize ("Blasengroesse", Range(0.05, 0.35)) = 0.18
        _BubbleSpeed ("Blasengeschwindigkeit", Range(0.1, 5.0)) = 1.4
        _GlossStrength ("Glanz-Staerke", Range(0.0, 1.0)) = 0.75
        _GrainIntensity ("Aquarell-Koernung", Range(0.0, 0.12)) = 0.04
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+1" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _MainTex_TexelSize;

            CBUFFER_START(UnityPerMaterial)
                half4 _FillColor;
                half4 _EdgeColor;
                half4 _OutlineColor;
                half4 _HighlightColor;
                float _BodyOpacity;
                float _Threshold;
                float _OutlinePixels;
                float _Softness;

                float _BubbleScale;
                float _BubbleAmount;
                float _BubbleSize;
                float _BubbleSpeed;
                float _GlossStrength;
                float _GrainIntensity;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            float hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453123);
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv).a;

                float outerMask = smoothstep(_Threshold - _Softness, _Threshold + _Softness, a);
                if (outerMask <= 0.001) discard;

                // 8 Nachbarpixel fuer runde Outline
                float2 off = _MainTex_TexelSize.xy * _OutlinePixels;
                float2 diag = off * 0.7071;

                float aR  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(off.x, 0)).a;
                float aL  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv - float2(off.x, 0)).a;
                float aU  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(0, off.y)).a;
                float aD  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv - float2(0, off.y)).a;

                float aUR = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2( diag.x,  diag.y)).a;
                float aUL = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(-diag.x,  diag.y)).a;
                float aDR = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2( diag.x, -diag.y)).a;
                float aDL = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(-diag.x, -diag.y)).a;

                float minNeighbor = min(min(min(aR, aL), min(aU, aD)), min(min(aUR, aUL), min(aDR, aDL)));
                float innerMask = smoothstep(_Threshold - _Softness, _Threshold + _Softness, minNeighbor);

                // Weicher Verlauf vom Rand zum Kern
                float depthGrad = saturate((a - _Threshold) / max(0.01, 1.0 - _Threshold));
                half4 bodyCol = lerp(_EdgeColor, _FillColor, smoothstep(0.0, 0.75, depthGrad));
                // Rand etwas deckender als der Kern -> echter Gelee-Effekt
                bodyCol.a = lerp(min(1.0, _BodyOpacity + 0.18), _BodyOpacity, depthGrad);

                // 1. Sichtbare, aufsteigende Blaeschen (Seitenverhaeltnis korrigiert, damit sie rund sind)
                float aspect = _MainTex_TexelSize.w / max(1.0, _MainTex_TexelSize.z);
                float2 bubbleUV = float2(IN.uv.x, IN.uv.y * aspect) * _BubbleScale;
                float t = _Time.y * _BubbleSpeed;
                bubbleUV.y -= t;

                float2 gridID = floor(bubbleUV);
                float2 gridF = frac(bubbleUV) - 0.5;

                float bubbleMask = 0.0;
                [unroll]
                for (int x = -1; x <= 1; x++)
                {
                    [unroll]
                    for (int y = -1; y <= 1; y++)
                    {
                        float2 offset = float2(x, y);
                        float2 cellID = gridID + offset;
                        float h = hash(cellID);

                        if (h < _BubbleAmount)
                        {
                            float2 bPos = offset + float2(sin(t * 1.8 + h * 12.0) * 0.25, (hash(cellID + 3.1) - 0.5) * 0.45);
                            float dist = length(gridF - bPos);
                            float bRadius = _BubbleSize * (0.55 + 0.55 * hash(cellID + 1.7));

                            // Heller Ring + kleiner Glanzpunkt in der Blase
                            float ring = smoothstep(bRadius, bRadius - 0.04, dist) * (0.35 + 0.65 * smoothstep(bRadius * 0.4, bRadius * 0.9, dist));
                            float dotGlow = smoothstep(bRadius * 0.45, 0.0, length(gridF - bPos - float2(-bRadius * 0.28, bRadius * 0.28)));
                            bubbleMask = max(bubbleMask, saturate(ring * 0.55 + dotGlow * 0.75));
                        }
                    }
                }

                bubbleMask *= smoothstep(0.15, 0.55, depthGrad);
                bodyCol.rgb = lerp(bodyCol.rgb, _HighlightColor.rgb, bubbleMask * 0.75);

                // 2. Knackiger Gelee-Glanz oben links
                float2 grad = float2(aR - aL, aU - aD);
                float gradLen = length(grad);
                float lightDir = dot(grad / max(0.0001, gradLen), normalize(float2(0.7, -0.7)));
                float glossBand = smoothstep(0.35, 0.80, lightDir) * smoothstep(0.01, 0.08, gradLen) * (1.0 - smoothstep(0.45, 0.95, depthGrad));
                bodyCol.rgb = lerp(bodyCol.rgb, _HighlightColor.rgb, glossBand * _GlossStrength);

                // 3. Subtile Aquarell-Koernung
                float grain = (hash(IN.uv * 800.0) - 0.5) * _GrainIntensity;
                bodyCol.rgb = saturate(bodyCol.rgb + grain);

                // Outline bleibt voll deckend, Koerper ist halbtransparent
                half4 finalCol = lerp(_OutlineColor, bodyCol, innerMask);
                finalCol.a = outerMask * finalCol.a;
                return finalCol;
            }
            ENDHLSL
        }
    }
}