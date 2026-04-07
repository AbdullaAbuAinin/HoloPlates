Shader "Custom/VideoKeyBlackToTransparent"
{
    Properties
    {
        _MainTex ("Video Texture", 2D) = "white" {}
        _Threshold ("Black Threshold", Range(0, 0.2)) = 0.05
        _Softness ("Edge Softness", Range(0.0001, 0.2)) = 0.03
        _AlphaBoost ("Alpha Boost", Range(0, 2)) = 1.0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Lighting Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;

            float _Threshold;
            float _Softness;
            float _AlphaBoost;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv     : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv  : TEXCOORD0;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv);

                // Luminance (brightness)
                fixed lum = dot(c.rgb, fixed3(0.2126, 0.7152, 0.0722));

                // Alpha: black => 0, non-black => 1 (soft edge)
                fixed a = smoothstep(_Threshold, _Threshold + _Softness, lum);
                a = saturate(a * _AlphaBoost);

                return fixed4(c.rgb, a);
            }
            ENDCG
        }
    }
}
