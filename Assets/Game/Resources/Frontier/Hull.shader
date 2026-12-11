Shader "Shattered Meridian/Hull"
{
    Properties
    {
        _Color ("Paint", Color) = (1,1,1,1)
        _MainTex ("Livery", 2D) = "white" {}
        _Metallic ("Metal", Range(0,1)) = 0.25
        _Glossiness ("Finish", Range(0,1)) = 0.48
        _TeamColor ("Team paint", Color) = (1,1,1,1)
        _Livery ("Masked team livery", Float) = 0
        _Signal ("Signal light", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows noforwardadd
        #pragma target 3.0
        sampler2D _MainTex;
        fixed4 _Color, _TeamColor;
        half _Metallic, _Glossiness, _Signal, _Livery;
        struct Input { float2 uv_MainTex; float3 viewDir; };
        void surf(Input i, inout SurfaceOutputStandard o)
        {
            fixed4 texel = tex2D(_MainTex, i.uv_MainTex);
            fixed3 pigment = texel.rgb * _Color.rgb * lerp(1, _TeamColor.rgb, texel.a * _Livery);
            half lamp = _Livery * smoothstep(0.28, 0.48, texel.g - texel.r);
            half edge = 1 - saturate(normalize(i.viewDir).z);
            o.Albedo = pigment;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Emission = pigment * (_Signal + lamp * 0.75) + edge * edge * fixed3(0.045, 0.080, 0.10);
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
