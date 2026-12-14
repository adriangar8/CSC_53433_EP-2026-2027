// Scenery butterflies (KingdomButterflies): both sides drawn, wings turned about the body by _Flap (radians, 0 = flat).
// uv2.x = 1 marks wing vertices. Vertex colour alpha = 1 takes the colour from the texture instead of the vertex.
Shader "Kingdoms/Butterfly"
{
    Properties
    {
        _MainTex ("Wing texture", 2D) = "white" {}
        _Hinge ("Distance of the wing hinge from the middle", Float) = 0.03
        _Flap ("Wing angle (radians)", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" }

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            sampler2D _MainTex;
            float _Hinge;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float, _Flap)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 wing : TEXCOORD1;
                fixed4 colour : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 normal : TEXCOORD0;
                float2 uv : TEXCOORD1;
                fixed4 colour : COLOR;
                UNITY_FOG_COORDS(2)
            };

            v2f vert(appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float out_ = abs(v.vertex.x) - _Hinge;
                if (v.wing.x > 0.5 && out_ > 0)
                {
                    float s, c;
                    sincos(UNITY_ACCESS_INSTANCED_PROP(Props, _Flap), s, c);
                    float side = sign(v.vertex.x);
                    float up = v.vertex.y;
                    v.vertex.x = side * (_Hinge + out_ * c - up * s);
                    v.vertex.y = out_ * s + up * c;
                    float nx = side * v.normal.x;
                    float ny = v.normal.y;
                    v.normal.x = side * (nx * c - ny * s);
                    v.normal.y = nx * s + ny * c;
                }
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                o.colour = v.colour;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed3 base = lerp(i.colour.rgb, tex2D(_MainTex, i.uv).rgb, i.colour.a);
                // lit from either side, and never darker than the ambient light, so the colours read on film
                float direct = abs(dot(normalize(i.normal), _WorldSpaceLightPos0.xyz));
                fixed4 colour = fixed4(base * (0.55 + 0.25 * _LightColor0.rgb + 0.3 * direct * _LightColor0.rgb), 1);
                UNITY_APPLY_FOG(i.fogCoord, colour);
                return colour;
            }
            ENDCG
        }
    }
    Fallback Off
}
