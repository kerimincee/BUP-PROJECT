Shader "Hidden/BUP/WinterDepthFog"
{
    Properties { _MainTex ("Camera", 2D) = "white" {} }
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
            float4 _MainTex_TexelSize;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float4 _Mist;
            float _Visibility;

            fixed4 frag(v2f_img input) : SV_Target
            {
                float2 depthUv = input.uv;
                #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0) depthUv.y = 1 - depthUv.y;
                #endif
                float distance = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, depthUv));
                float fog = smoothstep(5.0, _Visibility, distance);
                fixed4 scene = tex2D(_MainTex, input.uv);
                return fixed4(lerp(scene.rgb, _Mist.rgb, fog), scene.a);
            }
            ENDCG
        }
    }
}
