Shader "EntropyIncluded/JobGhost"
{
    Properties { [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct Output
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 local : TEXCOORD1;
                fixed4 color : COLOR;
            };
            sampler2D _MainTex;
            Output vert(appdata_full vertex)
            {
                Output o;
                o.position=UnityObjectToClipPos(vertex.vertex);
                o.uv=vertex.texcoord;
                o.local=vertex.vertex.xy;
                o.color=vertex.color;
                return o;
            }
            fixed4 frag(Output i) : SV_Target
            {
                fixed4 color=tex2D(_MainTex,i.uv)*i.color;
                color.a*=step(.27,frac((i.local.x+i.local.y)*9));
                return color;
            }
            ENDCG
        }
    }
}
