// Affiche les VFX vidéo de BOLT en mode "Écran" : le noir de la vidéo devient transparent,
// les couleurs éclaircissent ce qu'il y a dessous (comme le mode de fusion Écran de Photoshop / After Effects).
// À placer dans Assets/Resources/BOLT/ (le dossier Resources garantit qu'il est inclus dans le build mobile).
Shader "BOLT/Ecran"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "black" {}
        _Seuil ("Seuil du noir (efface le bruit de compression)", Range(0, 0.2)) = 0.03
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend OneMinusDstColor One

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float _Seuil;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed3 c = tex2D(_MainTex, i.uv).rgb;
                c = saturate((c - _Seuil) / (1 - _Seuil)); // le noir devient totalement transparent
                c *= i.color.rgb * i.color.a;              // couleur et fondu de la RawImage
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
}
