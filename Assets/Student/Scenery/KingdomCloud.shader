// Scenery clouds (KingdomClouds): flat-shaded, see-through, no shadows, fading out as the camera rises to their height.
Shader "Kingdoms/Cloud"
{
    Properties
    {
        _TopColour ("Top colour", Color) = (1, 0.98, 0.95, 1)
        _BottomColour ("Underside colour", Color) = (0.68, 0.74, 0.84, 1)
        _Opacity ("Opacity from below", Range(0, 1)) = 0.85
        _OpacityFromAbove ("Opacity from above", Range(0, 1)) = 0.05
        _FadeStart ("Camera height where the fade starts", Float) = 123
        _FadeEnd ("Camera height where the fade ends", Float) = 192
    }

    SubShader
    {
        // After the other see-through things (the river), which lie below the clouds.
        Tags { "Queue" = "Transparent+10" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        // Depth first, so that only a cloud's outer surface shows, not the balls overlapping inside it.
        Pass
        {
            ZWrite On
            ColorMask 0
        }

        Pass
        {
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            fixed4 _TopColour, _BottomColour;
            float _Opacity, _OpacityFromAbove, _FadeStart, _FadeEnd;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 normal : TEXCOORD0;
                UNITY_FOG_COORDS(1)
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 colour = lerp(_BottomColour, _TopColour, normalize(i.normal).y * 0.5 + 0.5);
                float above = smoothstep(_FadeStart, _FadeEnd, _WorldSpaceCameraPos.y);
                colour.a = lerp(_Opacity, _OpacityFromAbove, above);
                UNITY_APPLY_FOG(i.fogCoord, colour);
                return colour;
            }
            ENDCG
        }
    }
    Fallback Off
}
