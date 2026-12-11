Shader "Shattered Meridian/Geology"
{
    Properties
    {
        _MainTex ("Regolith", 2D) = "white" {}
        _Color ("Region tint", Color) = (1,1,1,1)
        _Cliff ("Cliff face", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Lambert finalcolor:surveyFog noforwardadd
        #pragma target 3.0
        sampler2D _MainTex, _MeridianVisibility;
        fixed4 _Color;
        half _Cliff;
        float4 _MeridianMapScale;
        struct Input
        {
            float3 worldPos;
            fixed4 color : COLOR;
        };
        void surf(Input i, inout SurfaceOutput o)
        {
            float2 p = i.worldPos.xz;
            float2 uv = p * 0.055 + i.worldPos.y * float2(0.08, 0.16);

            // A second, oblique scale breaks up repeating plates on long sightlines.
            fixed3 dust = tex2D(_MainTex, float2(p.x + p.y, p.y - p.x) * 0.021).rgb;
            fixed3 bed = tex2D(_MainTex, uv + (dust.rg - 0.4) * 0.38).rgb;
            half basin = smoothstep(0.24, 0.65, dust.r);
            o.Albedo = lerp(bed * lerp(fixed3(.72,.81,.91), fixed3(1.12,1.02,.89), basin), dust, .16) * _Color.rgb * i.color.rgb;
            o.Alpha = 1;
        }
        void surveyFog(Input i, SurfaceOutput o, inout fixed4 c)
        {
            if (_Cliff > 0.5)
            {
                fixed4 fog = tex2D(_MeridianVisibility, i.worldPos.xz * _MeridianMapScale.xy);
                c.rgb = lerp(c.rgb, fog.rgb, fog.a * _MeridianMapScale.z);
            }
        }
        ENDCG
    }
    FallBack "Diffuse"
}
