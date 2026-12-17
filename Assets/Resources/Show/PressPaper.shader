Shader "ContextStage/PressPaper"
{
    Properties
    {
        [PerRendererData] _MainTex("Paper",2D)="white"{}
        _Edition("Edition",Float)=1
        _Trim("Photo trim",Float)=0
        _Photo("Photo size",Vector)=(810,340,0,0)
        _Ink("Ink",Color)=(0,0,0,1)
        _Spot("Spot",Color)=(1,0,0,1)
        _Stock("Stock",Color)=(1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off Cull Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct V {float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half4 col:COLOR;};
            V vert(appdata_full v) {
                V o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.texcoord.xy; o.col=v.color; return o;
            }
            sampler2D _MainTex;
            float _Edition, _Trim;
            float4 _Photo;
            half4 _Ink,_Spot,_Stock;
            float grain(float2 p) {
                float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float tear(float x) {
                float t=floor(x/3);
                return 8*grain(floor(t/12))+4*grain(floor(t/4))+6*grain(t);
            }
            // Inset trim lives over the photograph, so the entire edge can be non-rectangular.
            half4 trim(float2 p) {
                float2 b=_Photo.xy*.5;
                float2 d=b-abs(p);
                float u=min(d.x,d.y);
                half3 ink=_Ink.rgb, paper=_Stock.rgb, spot=_Spot.rgb;
                if(_Edition==1) {
                    float r=36;
                    u=r-length(max(0,r-d));
                    if(u>3) discard;
                    float stud=length(d-18);
                    return half4(stud<4?ink:u<-8?paper:u<-6?ink:u<-2?paper:ink,1);
                }
                if(_Edition==2) {
                    if(u>1)discard;
                    float perforation=abs(frac((p.x+12)/24)-.5);
                    return half4(d.y<-4 && d.y>-14 && perforation<.24 && d.x>0?paper:ink,1);
                }
                if(_Edition==3) {
                    float cut=min(u,(d.x+d.y-24)*.707);
                    if(cut>2)discard;
                    return half4(cut<-10?paper:cut<-7?ink:cut<-2?spot:ink,1);
                }
                if(_Edition==4) {
                    float2 t=float2(tear(p.y+sign(p.x)*37),tear(p.x+sign(p.y)*92));
                    float raw=min(d.x-t.x,d.y-t.y);
                    if(raw>-3) discard;
                    half3 edge=raw<-20?paper:raw<-15?spot:raw<-12?ink:half3(.99,.98,.9);
                    return half4(edge,1);
                }
                float corner=length(d);
                u=min(u,corner-24);
                if(u>1)discard;
                float diamond=abs(d.x-9)+abs(d.y-9);
                return half4(diamond<6?spot:u<-12?paper:u<-9?ink:u<-5?paper:u<-2?spot:ink,1);
            }
            // Sample only the masthead of the supplied issue; the typesetting below is shared.
            half4 mast(float2 p) {
                half4 a=tex2D(_MainTex,float2(p.x/1672,1-p.y/941));
                #ifndef UNITY_COLORSPACE_GAMMA
                    a.rgb=LinearToGammaSpace(a.rgb);
                #endif
                return a;
            }
            half redLogo(float2 p) {
                half3 c=mast(p).rgb;
                return saturate((c.r-c.g-.035)*3.3);
            }
            half4 frag(V i):SV_Target {
                float2 uv=float2(i.uv.x,1-i.uv.y);
                if(_Trim>.5) return trim((uv-.5)*(_Photo.xy+40))*i.col;
                float2 q=floor(uv*float2(1672,941));
                float2 p=q-float2(836,0);
                float x=abs(p.x),y=q.y;
                half4 orig=mast(q);
                half3 paper=_Stock.rgb, ink=_Ink.rgb, spot=_Spot.rgb;
                float n=grain(floor(q/2));
                float vignette=pow(saturate(max(x/750,abs(y-470)/437)),8);
                half3 c=paper*(1.016-.09*vignette+(n-.5)*.049);
                // Stage editions use the existing illustrated logotypes. Preserve the deckle.
                if(_Edition==3) {
                    float screen=step(.76,frac((q.x+q.y)/8))*step(.6,frac((q.x-q.y)/8));
                    c+=spot*(.024+screen*.09)*saturate(.26+x/620);
                    if(y<223 && y>83 && x<604) {
                        float2 m=float2(p.x*.944+836,(y-154)*1.19+174);
                        float face=redLogo(m);
                        float shadow=redLogo(m-float2(6,9));
                        float rim=max(max(redLogo(m+float2(3,0)),redLogo(m-float2(3,0))),
                                      max(redLogo(m+float2(0,3)),redLogo(m-float2(0,3))));
                        c=lerp(c,spot*.46,shadow);
                        c=lerp(c,ink,rim);
                        c=lerp(c,spot,face);
                    }
                } else if(y<227 && y>69) {
                    float2 m=q;
                    float span=665;
                    if(_Edition==1)m.y=158+(y-146)*.89;
                    if(_Edition==2)m.y=159+(y-146)*.86;
                    if(_Edition==4){m.y=179+(y-146)*1.09;span=635;}
                    if(_Edition==5)m.y=165+(y-146)*1.05;
                    half3 a=mast(m).rgb;
                    if(x<span && (_Edition!=4 || (m.y>103 && m.y<259))){
                        float alpha=saturate((.72-dot(a,half3(.25,.6,.15)))*1.95);
                        c=lerp(c,ink,alpha);
                        if(max(a.r,a.b)-a.g>.14||a.r-a.b>.20)c=spot;
                    }
                }
                if(x<652) {
                    if(abs(y-229)<2 || abs(y-333)<2 || abs(y-705)<2 || abs(y-786)<2 || abs(y-857)<2) c=ink;
                    if(abs(y-224)<1 || abs(y-861)<1)c=ink;
                    if(y>=708 && y<784){
                        c=lerp(c,ink,.052);
                        if(abs(x-217)<1.5 && y>717 && y<774)c=ink;
                        if(abs(x-217)<4 && abs(y-745)<4)c=spot;
                    }
                    if(y>349 && y<691 && abs(p.x-184)<1.8)c=ink;
                    if(y>475 && y<478 && p.x>218)c=ink;
                    if(y>649 && y<652 && p.x>218)c=ink;
                    if(y>=334 && y<342 && _Edition==3)c=spot;
                    if(_Edition==4 && y>=231 && y<330 && p.x<350) c=lerp(c,spot,.14);
                    if(y>=794 && y<=849 && p.x < -630)c=spot;
                    if(_Edition==5 && y>850 && y<=853)c=spot;
                }
                return half4(c,orig.a)*i.col;
            }
            ENDCG
        }
    }
}

