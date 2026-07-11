Shader "Custom/OceanShader"
{
    Properties
    {
        _ShallowColor ("Color Superficial", Color) = (0.0, 0.5, 0.8, 0.7)
        _DeepColor ("Color Profundo", Color) = (0.0, 0.1, 0.4, 1.0)
        _Glossiness ("Brillo", Range(0,1)) = 0.95
        _FresnelPower ("Fresnel Power", Range(0,10)) = 3.0
        _NormalMap ("Normal Map", 2D) = "bump" {}
        _NormalMap2 ("Normal Map 2", 2D) = "bump" {}
        _NormalStrength ("Fuerza del Normal", Range(0,2)) = 0.5
        _WaveSpeed ("Velocidad Olas", Range(0,2)) = 0.5
        _WaveSpeed2 ("Velocidad Olas 2", Range(0,2)) = 0.3
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        LOD 200
        Blend SrcAlpha OneMinusSrcAlpha

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows alpha:fade
        #pragma target 3.0

        sampler2D _NormalMap;
        sampler2D _NormalMap2;

        fixed4 _ShallowColor;
        fixed4 _DeepColor;
        half _Glossiness;
        half _FresnelPower;
        half _NormalStrength;
        half _WaveSpeed;
        half _WaveSpeed2;

        struct Input
        {
            float2 uv_NormalMap;
            float2 uv_NormalMap2;
            float3 viewDir;
            INTERNAL_DATA
        };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv1 = IN.uv_NormalMap + float2(_Time.y * _WaveSpeed, _Time.y * _WaveSpeed * 0.5);
            float2 uv2 = IN.uv_NormalMap2 + float2(-_Time.y * _WaveSpeed2, _Time.y * _WaveSpeed2 * 0.7);

            fixed3 n1 = UnpackNormal(tex2D(_NormalMap, uv1));
            fixed3 n2 = UnpackNormal(tex2D(_NormalMap2, uv2));
            fixed3 normal = normalize(fixed3(
                n1.xy * _NormalStrength + n2.xy * _NormalStrength,
                n1.z
            ));
            o.Normal = normal;

            float fresnel = pow(1.0 - saturate(dot(normalize(IN.viewDir),
                            WorldNormalVector(IN, o.Normal))), _FresnelPower);
            fixed4 color = lerp(_DeepColor, _ShallowColor, fresnel);

            o.Albedo = color.rgb;
            o.Smoothness = _Glossiness;
            o.Metallic = 0.0;
            o.Alpha = color.a;
        }
        ENDCG
    }
    FallBack "Diffuse"
}