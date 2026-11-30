// VEIL — cristal lapidado (diamantes recolhíveis).
// Um só passe, opaco, desenhado depois da cópia do ecrã (_CameraOpaqueTexture):
//  - refração: o que está atrás do diamante, desviado pela normal de cada faceta, com dispersão (RGB separados);
//  - reflexo: ambiente do URP + um "estúdio" procedimental (faixas de luz) que dá brilho nítido às facetas;
//  - fogo: pequenas variações de cor por faceta que mudam com o ângulo de visão;
//  - cintilação: especular muito concentrado da luz principal e contorno de Fresnel subtil.
// Sem textura de ecrã (qualidade Mobile), o interior usa só o ambiente e a cor do cristal.
Shader "VEIL/Gem"
{
    Properties
    {
        _Color ("Cor do cristal", Color) = (0.55, 0.95, 1.0, 1)
        _DeepColor ("Cor profunda", Color) = (0.05, 0.28, 0.42, 1)
        _Refraction ("Refração", Range(0, 0.15)) = 0.09
        _Dispersion ("Dispersão", Range(0, 1)) = 0.35
        _Reflection ("Reflexo", Range(0, 2)) = 1.0
        _Fire ("Fogo (cores)", Range(0, 1)) = 0.5
        _Sparkle ("Cintilação", Range(0, 8)) = 3.0
        _Emission ("Brilho próprio", Range(0, 2)) = 0.35
        _Boost ("Realce (aproximação)", Range(0, 2)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Transparent-10" }
        Pass
        {
            Name "GemForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On
            ZTest LEqual
            Blend Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _DeepColor;
                half _Refraction;
                half _Dispersion;
                half _Reflection;
                half _Fire;
                half _Sparkle;
                half _Emission;
                half _Boost;
            CBUFFER_END

            // 1 quando o URP fornece a cópia opaca do ecrã (definido por GemVisual a partir do asset de qualidade)
            float _VeilGemOpaqueTexture;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 normalOS : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.normalOS = v.normalOS;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            // "Estúdio" procedimental: céu claro, horizonte escuro e duas faixas de luz → reflexos nítidos nas facetas
            half3 Studio(float3 r)
            {
                // contraste alto: zonas quase pretas e faixas de luz nítidas (é isto que faz um diamante "cintilar")
                half sky = saturate(r.y * 0.5 + 0.5);
                half bands = smoothstep(0.86, 0.985, abs(sin(atan2(r.z, r.x) * 3.0 + r.y * 3.0)));
                half top = smoothstep(0.7, 0.97, r.y);
                return lerp(half3(0.005, 0.01, 0.02), half3(0.22, 0.3, 0.4), sky * sky * sky) + bands * 2.2 * (0.15 + sky) + top * 1.6;
            }

            half3 Hue(half h)
            {
                half3 k = saturate(abs(frac(h + half3(0, 0.6667, 0.3333)) * 6 - 3) - 1);
                return k;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 n = normalize(i.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                half ndv = saturate(dot(n, v));
                half fresnel = pow(1.0 - ndv, 4.0);

                // ---- Refração (com dispersão) através da cópia opaca do ecrã
                float2 suv = GetNormalizedScreenSpaceUV(i.positionCS);
                float3 nVS = TransformWorldToViewDir(n);
                float2 off = nVS.xy * _Refraction;
                half3 behind;
                if (_VeilGemOpaqueTexture > 0.5)
                {
                    behind.r = SampleSceneColor(suv - off * (1.0 + _Dispersion)).r;
                    behind.g = SampleSceneColor(suv - off).g;
                    behind.b = SampleSceneColor(suv - off * (1.0 - _Dispersion)).b;
                }
                else behind = Studio(refract(-v, n, 0.41)) * 0.35;

                // Interior: o que se vê através fica tingido e escurece no centro (volume/profundidade)
                half depth = saturate(1.0 - ndv * 0.85);
                half3 body = lerp(_Color.rgb, _DeepColor.rgb, depth);
                half3 inner = behind * body * 0.6;
                // reflexão interna total aproximada: o raio refratado bate no pavilhão (espelhado) e sai por outra faceta;
                // como cada faceta é plana, cada uma mostra uma "peça" diferente do estúdio → mosaico de luz e sombra
                float3 rr = refract(-v, n, 0.41);
                float3 rin = reflect(rr, normalize(float3(n.x * 0.6, -abs(n.y) - 0.6, n.z * 0.6)));
                rin = float3(rin.x, abs(rin.y), rin.z);
                inner += Studio(rin) * lerp(body, half3(1, 1, 1), 0.4) * 0.9;
                half flash = pow(saturate(dot(rin, normalize(float3(0.35, 0.85, -0.4)))), 28.0);
                inner += flash * 2.2;

                // ---- Reflexo exterior (ambiente URP + estúdio)
                float3 r = reflect(-v, n);
                half3 env = GlossyEnvironmentReflection(r, 0.04h, 1.0h) + Studio(r) * 0.6;
                half refl = lerp(0.08, 1.0, fresnel) * _Reflection;

                // ---- Fogo: cor por faceta que muda com o ângulo
                half facet = frac(dot(i.normalOS, float3(3.17, 5.41, 2.23)) + dot(v, float3(0.7, 0.2, 0.5)));
                half3 fire = Hue(facet) * _Fire * (0.35 + 0.65 * smoothstep(0.4, 0.9, ndv));

                // ---- Cintilação da luz principal (especular muito concentrado)
                Light mainLight = GetMainLight();
                float3 h = normalize(mainLight.direction + v);
                half spec = pow(saturate(dot(n, h)), 220.0) * _Sparkle;
                half3 sparkle = spec * mainLight.color * (1.0 + fire);

                half3 col = inner * (1.0 - refl * 0.6) + env * refl + fire * (0.5 + flash) + sparkle;
                col += _Color.rgb * (_Emission + _Boost * 0.6) * (0.12 + fresnel * 0.8);   // visível mesmo em salas escuras
                col *= 1.0 + _Boost * 0.35;
                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
