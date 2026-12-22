Shader "EntropyIncluded/GameplayGrid" {
Properties { _DirtTex("Dissolved nitrogen",2D)="black" {}  _MainTex("State",2D)="white" {} _OldTex("Previous",2D)="white" {} _OldDataTex("Old data",2D)="black" {} _DataTex("Data",2D)="black" {} _Blend("Blend",Float)=1 _Flow("Flow",Float)=0 _Materials("Materials",Float)=1 _LiquidOverlay("Colour liquids by overlay",Float)=0 _Width("Width",Float)=100 _Height("Height",Float)=100 }
SubShader { Tags { "Queue"="Geometry" "RenderType"="Opaque" } Cull Off ZWrite On
Pass { CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
sampler2D _DirtTex,_MainTex,_OldTex,_DataTex,_OldDataTex; float _Blend,_Flow,_Materials,_LiquidOverlay,_Width,_Height;
struct appdata { float4 vertex:POSITION;float2 uv:TEXCOORD0;};
struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
v2f vert(appdata v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;return o;}
float4 State(float2 uv){float4 d=tex2D(_DataTex,uv),old=tex2D(_OldDataTex,uv);if(abs(d.z-old.z)<.1){d.w=lerp(old.w,d.w,saturate(_Blend));if(d.z>2.5)d.xy=lerp(old.xy,d.xy,saturate(_Blend));}return d;}
// Overlay hues carry the same value as the gas/solid colour scale. Brightness
// variation and light edges identify liquid without substituting a blue/red hue.
float3 LiquidColour(float3 overlay,float3 materialColour,float2 worldPosition){
 float3 baseColour=lerp(materialColour,overlay,saturate(_LiquidOverlay));
 float ripple=.86+.05*sin(worldPosition.y*25+sin(worldPosition.x*9+_Time.y*.6));
 return baseColour*lerp(1,ripple,saturate(_LiquidOverlay));
}
fixed4 frag(v2f i):SV_Target {
 float4 d=State(i.uv);float4 c=lerp(tex2D(_OldTex,i.uv),tex2D(_MainTex,i.uv),saturate(_Blend));
 float3 overlayColour=c.rgb;
 float2 worldPosition=i.uv*float2(_Width,_Height);
 float4 liquids=tex2D(_DirtTex,i.uv);
 float dirty=saturate(liquids.r);
 float3 richWater=lerp(float3(.38,.42,.13),float3(.19,.63,.23),saturate(_Materials));
 float3 waterColour=lerp(float3(.16,.36,.81),richWater,sqrt(dirty));
 float2 p=frac(i.uv*float2(_Width,_Height))-.5;
 if(_Flow>.5 && (d.z<.5 || (d.z>1.5 && d.z<2.5)) && d.w+liquids.g<.05 && dot(d.xy,d.xy)>1e-10){
 float speed=length(d.xy);
 float scale=lerp(.22,1,sqrt(saturate(speed/1.0)));
 float2 dir=d.xy/speed;
 float2 q=float2(dot(p,dir),dot(p,float2(-dir.y,dir.x)))/scale;
 float shaft=step(abs(q.y),.055)*step(abs(q.x),.32);
 float head=step(abs(q.y),(.38-q.x)*.7)*step(.05,q.x)*step(q.x,.38);
 c.rgb*=lerp(.25,1,saturate(shaft+head));
 }
 // Material/composition views retain water and magma identity colours. Numeric
 // overlays tint both phases; the level, surface and bubbles retain liquid identity.
 float magma=step(2.5,d.z);
 float ice=magma>.5?liquids.b:saturate(-d.z);
 if(ice>0){
 float vein=step(.91,frac((worldPosition.x+worldPosition.y)*6));
 float3 iceColour=lerp(float3(.78,.9,.98),lerp(overlayColour*.83,float3(1,1,1),vein*.35),saturate(_LiquidOverlay));
 float iceBottom=magma*d.w;
 c.rgb=lerp(c.rgb,iceColour,step(iceBottom,p.y+.5)*step(p.y+.5,iceBottom+ice));
 }
 if(d.z<.5 || d.z>2.5){
 float2 cell=1/float2(_Width,_Height);
 float4 l=State(i.uv-float2(cell.x,0)),r=State(i.uv+float2(cell.x,0));
 float carbonate=liquids.a;
 float centre=d.w+(1-magma)*(ice+carbonate);
 const float fullThreshold=.995;
 bool full=centre>=fullThreshold;
 float lHeight=saturate(-l.z)+l.w+tex2D(_DirtTex,i.uv-float2(cell.x,0)).a;
 float rHeight=saturate(-r.z)+r.w+tex2D(_DirtTex,i.uv+float2(cell.x,0)).a;
 float left=((l.z>.5 && l.z<2.5) || l.z<-.01 || lHeight>=fullThreshold || abs(step(2.5,l.z)-step(2.5,d.z))>.5)?centre:lHeight;
 float right=((r.z>.5 && r.z<2.5) || r.z<-.01 || rHeight>=fullThreshold || abs(step(2.5,r.z)-step(2.5,d.z))>.5)?centre:rHeight;
 // Smooth partial surfaces. Full tiles have a flat, sealed top edge.
 float level=full?1:lerp((left+centre)*.5,(centre+right)*.5,smoothstep(0,1,p.x+.5));
 float3 mineralColour=lerp(float3(.32,.30,.28),float3(.95,.15,.025),saturate(d.y));
 float3 liquidColour=LiquidColour(overlayColour,magma>.5?mineralColour:waterColour,worldPosition);
 float liquidMask=step(1e-7,d.w)*step(p.y+.5,level)*step((1-magma)*ice,p.y+.5);
 // Only a liquid surface has a meniscus.
 float surface=(1-smoothstep(.004,.024,abs(p.y+.5-level)))*step(level,.99)*(1-magma+magma*saturate(d.y));
 liquidColour=lerp(liquidColour,float3(1,1,1),surface*.3);
 c.rgb=lerp(c.rgb,liquidColour,liquidMask);
 if(magma>.5 && d.x>0){
  float bottom=d.w+ice;
  float top=bottom+d.x;
  float waterMask=step(bottom,p.y+.5)*step(p.y+.5,top>=fullThreshold?1:top);
  c.rgb=lerp(c.rgb,LiquidColour(overlayColour,waterColour,worldPosition),waterMask);
 }
 }
 if(d.z>1.5 && d.z<2.5){
 float fill=saturate(max(d.w,liquids.g));float2 grid=floor(i.uv*float2(_Width,_Height));
 float seed=frac(sin(dot(grid,float2(12.9898,78.233)))*43758.5453);
 float visual=fill>0?max(.35,sqrt(saturate(fill*10000))):0; // Even a very small bulk droplet is visible.
 float dropRadius=lerp(.018,.16,sqrt(fill));
 float2 q=float2(p.x-(seed-.5)*.5,frac(p.y+_Time.y*2+seed)-.5);
 float drop=1-smoothstep(.8,1,dot(q/float2(dropRadius,dropRadius*2.2),q/float2(dropRadius,dropRadius*2.2)));
 float phase=sin((p.y+_Time.y*2)*13+seed*6);
 float streamWidth=lerp(.03,.5,smoothstep(.1,.8,fill));
 float ribbon=1-smoothstep(streamWidth-.01,streamWidth+.01,abs(p.x-phase*.05*(1-fill)));
 float2 bubbleQ=float2(frac((p.x+.5)*3+seed)-.5,frac((p.y+.5)*3-_Time.y+seed)-.5);
 float bubbleRadius=lerp(.008,.14,sqrt(1-fill));
 float bubbles=(1-smoothstep(bubbleRadius*.7,bubbleRadius,length(bubbleQ)))*saturate((1-fill)*8);
 float3 liquid=LiquidColour(overlayColour,liquids.g>d.w?float3(.59,.46,.87):waterColour,worldPosition);
 float3 bubbleColour=lerp(float3(.68,.85,.97),lerp(liquid,float3(1,1,1),.65),saturate(_LiquidOverlay));
 // A light rim keeps tiny drops legible even when their overlay value is
 // identical to the surrounding gas. It gives way to bubbles for full streams.
 float dropRim=smoothstep(.5,.9,length(q/float2(dropRadius,dropRadius*2.2)))*(1-smoothstep(.08,.3,fill));
 liquid=lerp(liquid,float3(1,1,1),dropRim*.4*saturate(_LiquidOverlay));
 float3 bubbly=lerp(liquid,bubbleColour,bubbles);
 float mask=lerp(drop*visual,ribbon,smoothstep(.08,.5,fill));
 mask=lerp(mask,1,smoothstep(.65,.95,fill));
 c.rgb=lerp(c.rgb,bubbly,mask);
 }
 if(liquids.g>0 && d.z!=1 && (d.z<1.5 || d.z>2.5)){
 float bottom=liquids.b+liquids.a+(d.z<.5?d.w:magma>.5?d.w+d.x:0);
 float top=bottom+max(.012,liquids.g);
 float level=top>=.995?1:saturate(top);
 float edge=(1-smoothstep(.005,.02,abs(p.y+.5-level)))*step(level,.99);
 float3 cryo=LiquidColour(overlayColour,float3(.59,.46,.87),worldPosition);
 c.rgb=lerp(c.rgb,lerp(cryo,float3(.92,.88,1),edge*.5),step(bottom,p.y+.5)*step(p.y+.5,level));
 }
 if(_Materials>.5 && liquids.a>0){
  // Keep thin mineral deposits legible at normal zoom.
  float top=max(.015,liquids.a);
  float layers=.94+.06*step(.30,frac((p.y+.5)*23));
  c.rgb=lerp(c.rgb,float3(.97,.98,1)*layers,1-smoothstep(top,top+.003,p.y+.5));
 }
 return float4(c.rgb,1);
}
ENDCG } } }
