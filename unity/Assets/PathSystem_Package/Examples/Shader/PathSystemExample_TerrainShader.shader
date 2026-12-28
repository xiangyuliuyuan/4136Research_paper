Shader "Matej Vanco/PathSystemExample/PathSystemExample_TerrainShader"
{
    // Example shader for terrain in example scenes of Path System
    // by Matej Vanco 2022, July

    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo 1", 2D) = "white" {}
        _MainTex2 ("Albedo 2", 2D) = "white" {}
        _Emiss ("Emission", 2D) = "white" {}
        _Normal ("Normal 2", 2D) = "bump" {}
        _NormalPower("Normal 2 Power", Float) = 0.5
        _Mask ("Mask", 2D) = "white" {}
        _Blend("Blend Between Albedos", Range(0.0,1.0)) = 0.5
        [Toggle] _Revert("Revert", Int) = 0
        [Space]
        _Glossiness ("Smoothness", Range(0,1)) = 0.5
        _Metallic ("Metallic", Range(0,1)) = 0.0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200

        CGPROGRAM

        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _MainTex2;
        sampler2D _Mask;
        sampler2D _Normal;
        sampler2D _Emiss;
        half _NormalPower;

        struct Input
        {
            float2 uv_MainTex;
            float2 uv_MainTex2;
            float2 uv_Mask;
            float2 uv_Emiss;
        };

        half _Glossiness;
        half _Metallic;
        half _Blend;
        fixed4 _Color;
        half _Revert;

        UNITY_INSTANCING_BUFFER_START(Props)
        UNITY_INSTANCING_BUFFER_END(Props)

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D (_MainTex, IN.uv_MainTex);
            fixed4 c2 = tex2D (_MainTex2, IN.uv_MainTex2);
             fixed4 m = tex2D (_Mask, IN.uv_Mask);
            fixed4 f = lerp(_Revert ? c2 : c, _Revert ? c : c2, m.r * _Blend) * _Color;
            o.Albedo = f.rgb;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Normal = UnpackNormal(tex2D(_Normal, IN.uv_MainTex) * _NormalPower);
            o.Emission = tex2D (_Emiss, IN.uv_Emiss);
            o.Alpha = f.a;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
