Shader "BUP/WinterRoadSnow"
{
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct Input { float4 vertex : POSITION; float2 road : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 pos : SV_POSITION; float2 road : TEXCOORD0; UNITY_FOG_COORDS(1) UNITY_VERTEX_OUTPUT_STEREO };
            Output vert(Input input)
            {
                Output output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_OUTPUT(Output, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.pos = UnityObjectToClipPos(input.vertex);
                output.road = input.road;
                UNITY_TRANSFER_FOG(output, output.pos);
                return output;
            }
            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise(float2 p)
            {
                float2 tile = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash(tile), hash(tile + float2(1, 0)), f.x),
                    lerp(hash(tile + float2(0, 1)), hash(tile + 1), f.x), f.y);
            }
            fixed4 frag(Output input) : SV_Target
            {
                float lane = abs(input.road.x + 4.5 * step(input.road.x, -2.25));
                float track = 1 - smoothstep(0.14, 0.43, abs(lane - 0.78));
                float drift = noise(input.road * float2(1.4, 0.28));
                float grain = noise(input.road * float2(12, 9));
                float coverage = (0.62 + 0.34 * drift) * (1 - track * (0.67 + 0.18 * drift));
                coverage *= smoothstep(0, 5, input.road.y);
                fixed4 snow = fixed4(float3(0.58, 0.67, 0.76) * (0.84 + 0.19 * grain), coverage);
                UNITY_APPLY_FOG(input.fogCoord, snow);
                return snow;
            }
            ENDCG
        }
    }
}
