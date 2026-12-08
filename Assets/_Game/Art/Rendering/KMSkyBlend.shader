// Skybox that crossfades two HDRI cubemaps (day -> sunset -> night), driven by DayLighting.
Shader "KurdiMart/SkyBlend"
{
    Properties
    {
        [NoScaleOffset] _TexA ("Sky A (HDR)", Cube) = "grey" {}
        [NoScaleOffset] _TexB ("Sky B (HDR)", Cube) = "grey" {}
        _Blend ("Blend A -> B", Range(0, 1)) = 0
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Exposure ("Exposure", Range(0, 8)) = 1
        _Rotation ("Rotation", Range(0, 360)) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"

            samplerCUBE _TexA;
            samplerCUBE _TexB;
            half4 _TexA_HDR;
            half4 _TexB_HDR;
            half _Blend;
            half4 _Tint;
            half _Exposure;
            float _Rotation;

            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            float3 RotateY(float3 v, float degrees)
            {
                float r = degrees * UNITY_PI / 180.0;
                float s, c;
                sincos(r, s, c);
                return float3(c * v.x - s * v.z, v.y, s * v.x + c * v.z);
            }

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(float4(RotateY(v.vertex.xyz, _Rotation), v.vertex.w));
                o.dir = v.vertex.xyz;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                half3 a = DecodeHDR(texCUBE(_TexA, i.dir), _TexA_HDR);
                half3 b = DecodeHDR(texCUBE(_TexB, i.dir), _TexB_HDR);
                half3 c = lerp(a, b, _Blend) * _Tint.rgb * _Exposure;
                return half4(c, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
