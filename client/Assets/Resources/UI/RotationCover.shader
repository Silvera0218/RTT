// Galaxy field ported from index.html: Wr + Rf (galaxyField, galaxyPhase, galaxyColor).
// Keep the source's flow and rotation. Presentation omits ripple and pixel quantization.
Shader "Rotation/Background/HtmlGalaxy"
{
 Properties
 {
  _Color1 ("Arm Highlight", Color) = (.8118,.8706,.2314,1)
  _Color2 ("Background Start", Color) = (.2314,.4235,.9647,1)
  _Color3 ("Background End", Color) = (.3451,.8,.9373,1)
  _Shade ("Center Shade", Color) = (.0863,.302,.9412,1)
  _RotationSpeed ("Clockwise Rotation Multiplier", Range(0,3)) = 1
  _FlowSpeed ("Flow Speed Multiplier", Range(0,3)) = 1
  _FlowStrength ("Flow Strength", Range(0,2)) = 1
  _GapFlow ("Gap Flow", Range(0,2)) = 1
  _Brightness ("Brightness", Range(.5,2)) = 1
  _Saturation ("Saturation", Range(0,1)) = .45
 }
 SubShader
 {
  Cull Off ZWrite Off ZTest Always
  Pass
  {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.0
   #include "UnityCG.cginc"
   float4 _Resolution;
   float _MotionTime,_RotationSpeed,_FlowSpeed,_FlowStrength,_GapFlow,_Brightness;
   half _Saturation;
   float4 _Color1,_Color2,_Color3,_Shade;
   struct v2f { float4 vertex:SV_POSITION; float2 orbit:TEXCOORD0; };
   v2f vert(appdata_img input)
   {
    v2f output;
    output.vertex=UnityObjectToClipPos(input.vertex);
    float2 p=(input.texcoord-.5)*_Resolution.xy/min(_Resolution.x,_Resolution.y);
    float s,c; sincos(_MotionTime*.035*_RotationSpeed,s,c);
    output.orbit=float2(c*p.x-s*p.y,s*p.x+c*p.y);
    return output;
   }

 float starHash(float2 p){
  float3 q=frac(float3(p.xyx)*float3(.1031,.1030,.0973));
  q+=dot(q,q.yxz+33.33);return frac((q.x+q.y)*q.z);
 }
 float starNoise(float2 p){
  float2 i=floor(p),f=frac(p);f=f*f*(3.0-2.0*f);
  return lerp(lerp(starHash(i),starHash(i+float2(1,0)),f.x),lerp(starHash(i+float2(0,1)),starHash(i+float2(1,1)),f.x),f.y);
 }
 float4 galaxyField(float2 orbit,float time){
  float t=time*.32,radius=length(orbit);
  float2 curl=float2(sin(orbit.y*7.0+t)+cos(orbit.x*5.0-t*.7),cos(orbit.x*6.0-t)-sin(orbit.y*4.0+t*.8));
  float2 flow=orbit+curl*.045*smoothstep(.12,.32,radius);
  float cloud=starNoise(flow*7.0+float2(t*.13,-t*.08))*.6+starNoise(flow*19.0+17.0-t*.1)*.3+starNoise(flow*43.0+t*.12)*.1;
  return float4(flow,cloud,curl.y);
 }
 float galaxyPhase(float radius,float angle,float cloud){
  return 3.0*(angle-2.35*log(radius+.16))+.35*sin(angle*2.0+radius*7.0)+(cloud-.5)*1.8;
 }

 float3 galaxyColor(float2 orbit) {
  float flowTime=3.6+_MotionTime*.42*_FlowSpeed;
  float3 color1=_Color1.rgb,color2=_Color2.rgb,color3=_Color3.rgb,shade=_Shade.rgb;
  #ifdef UNITY_COLORSPACE_GAMMA
   color1=GammaToLinearSpace(color1);color2=GammaToLinearSpace(color2);
   color3=GammaToLinearSpace(color3);shade=GammaToLinearSpace(shade);
  #endif
  float radius=length(orbit),angle=atan2(orbit.y,orbit.x + 0.000001);

  float t=flowTime*.32;
  float4 field=galaxyField(orbit,flowTime);
  float2 flow=lerp(orbit,field.xy,_FlowStrength);
  field.z=.5+(field.z-.5)*_FlowStrength;
  float cloud=field.z,phase=galaxyPhase(radius,angle,cloud);
  float ridge=pow(.5+.5*cos(phase),6.0);
  float outer=exp(-radius*1.15);
  float clearCenter=smoothstep(.16,.32,radius);
  float arms=ridge*outer*clearCenter;
  float haze=pow(.5+.5*cos(phase),1.5)*outer*clearCenter;
  float knots=smoothstep(.2,.73,cloud);

  float3 violet=lerp(color2,color3.brg,.6);
  float3 rose=lerp(color2.brg,color3,.22);
  float3 teal=lerp(color3,color1.gbr,.18);
  float3 gold=lerp(color1,color3,.2);
  float pigment=.5+.5*sin(radius*7.0+cloud*5.0+flow.x*3.0-t*.6);
  float warm=starNoise(flow*3.0+float2(9.0,t*.07));
  float3 nebula=lerp(violet,teal,smoothstep(.12,.86,pigment));
  nebula=lerp(nebula,rose,smoothstep(.46,.8,warm)*.72);
  nebula=lerp(nebula,gold,smoothstep(.62,.83,cloud)*.6);
  float3 color=lerp(shade,color2,.45)*(.18+.13*exp(-radius*radius*3.0));

  float gap=(1.0-smoothstep(.08,.65,ridge))*(.14+.86*clearCenter);
  float drift=flow.x*10.0-flow.y*6.0+cloud*7.0+sin(radius*9.0-t*.4);
  float veil=.5+.5*sin(drift-t*.42);
  float rivulet=pow(.5+.5*sin(drift*2.0+field.w-t*.3),6.0);
  float undertow=gap*(.55+.45*outer)*(.025+veil*.075+rivulet*.085);
  float3 gapColor=lerp(color2,violet,.3+warm*.35);
  gapColor=lerp(gapColor,teal,smoothstep(.35,.85,veil)*.38);
  color+=gapColor*undertow*_GapFlow;
  color+=lerp(color2,violet,warm)*haze*.28;
  float dust=arms*(.32+knots*.85);
  color+=nebula*dust*.92;

  float filament=pow(.5+.5*sin(phase*2.0+cloud*12.0-t*.65),7.0)*arms*knots;
  color+=lerp(nebula,color3,.3)*filament*.26;
  color+=lerp(color3,violet,.3)*exp(-radius*radius*24.0)*.075;

  float2 cell=floor(orbit*125.0);
  float seed=starHash(cell+41.0),speck=starHash(cell+83.0);
  float density=.006+arms*(.09+.22*knots);
  float star=smoothstep(1.0-density-.008,1.0-density+.008,seed)*(.25+.75*speck);
  float twinkle=.78+.22*sin(flowTime*.8+seed*71.0);
  float3 starColor=lerp(nebula,float3(.82,.94,1.0),.45+speck*.4);
  starColor=lerp(starColor,color1,step(.92,speck)*.8);
  color+=starColor*star*twinkle*(.3+.7*clearCenter);
  return clamp(color*_Brightness,0.0,1.0);
 }

   fixed4 frag(v2f input):SV_Target
   {
    float3 color=galaxyColor(input.orbit);
    float gray=dot(color,float3(.2126,.7152,.0722));
    color=lerp(gray.xxx,color,_Saturation);
    #ifdef UNITY_COLORSPACE_GAMMA
     color=LinearToGammaSpace(color);
    #endif
    return float4(color,1);
   }
   ENDCG
  }
 }
 Fallback Off
}
