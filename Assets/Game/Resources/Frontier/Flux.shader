Shader "Shattered Meridian/Flux"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Output { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Output vert(appdata_base v)
            {
                Output o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                return o;
            }
            fixed4 frag(Output i) : SV_Target
            {
                float2 p = (i.uv - 0.5) * 2;
                half radius = length(p);
                clip(1 - radius);
                half wave = sin(19 * radius + p.x * 2.8 - _Time.y * 1.65);
                half veins = smoothstep(.70, .98, wave) * (1 - smoothstep(.78, 1, radius));
                fixed3 water = lerp(fixed3(.19,.43,.25), fixed3(.63,.93,.38), (1 - saturate(radius)) + .22 * veins);
                water += veins * fixed3(.09,.18,.08);
                return fixed4(water, 1);
            }
            ENDCG
        }
    }
    FallBack "Unlit/Color"
}
