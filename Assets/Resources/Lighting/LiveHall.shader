Shader "ContextStage/Lighting/Live Hall"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite", 2D) = "white" {}
        [NoScaleOffset] _Surface("Normal XY, material, edge vector", 2D) = "black" {}
        _Cell("Frame scale and offset", Vector) = (1,1,0,0)
        _Layer("Backdrop / stage / performer", Float) = 0
        _Venue("Venue", Float) = 2
        _BandLightStrength("Band direct light", Range(0,1)) = 0.68
        _Mapped("Has surface", Float) = 0
        [HideInInspector] _SurfaceInset("Half texel", Vector) = (0,0,0,0)
        _VenueFx("Rain / cue / blackout / drop", Vector) = (0,0,0,0)
        _HallCue("Audience RGB / preference", Vector) = (1,1,1,0)
        _Beat("Performance clock", Vector) = (0,0,1,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "CanUseSpriteAtlas"="False" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_Surface); SAMPLER(sampler_Surface);
            CBUFFER_START(UnityPerMaterial)
            float4 _SurfaceInset, _Cell, _Beat, _HallCue;
            float _Layer, _Mapped, _Venue;
            float4 _VenueFx;
            float _BandLightStrength;
            CBUFFER_END
            struct A { float4 pos:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct V { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; float4 screen:TEXCOORD1; };
            V Vert(A i)
            {
                V o;
                SetUpSpriteInstanceProperties();
                i.pos.xyz = UnityFlipSprite(i.pos.xyz, unity_SpriteProps.xy);
                o.pos = TransformObjectToHClip(i.pos.xyz);
                o.screen = ComputeScreenPos(o.pos);
                o.uv = i.uv;
                o.color = i.color * unity_SpriteColor;
                return o;
            }

            float boxAt(float2 p, float2 center, float2 r)
            {
                float2 d = r - abs(p-center);
                return saturate(min(d.x,d.y)*.5);
            }
            float sq(float x){return x*x;}
            // Rear PAR pair: only on the wall texture, never over faces or
            // audience outlines. Width opens on fever, hue comes from the rig.
            float rearPair(float2 art,float time,float strength,float fever,float chase)
            {
                float2 p=floor(art);
                float y=saturate((p.y-19)/108);
                float reach=404+46*sin(time*.96)+fever*41;
                float2 d=abs(p.x-float2(137+reach*y,503-reach*y));
                float2 path=saturate(1-d/(3+y*(21+fever*24)));
                float cone=floor((path.x+path.y)*6+.5)/6;
                float envelope=smoothstep(17,25,p.y)*(1-smoothstep(73,124,p.y));
                float x=floor(p.x/14);
                float blink=saturate(1-abs(x-lerp(4,42,chase))/4)*smoothstep(0,.08,chase)*(1-smoothstep(.86,1,chase));
                float row=step(9,x)*step(x,36)*step(3,fmod(p.x,14))*step(fmod(p.x,14),10);
                float bulbs=row*boxAt(p,float2(320,37),float2(203,2.7));
                return (cone*.205*envelope+blink*(bulbs*.53+.1*envelope))*lerp(.5,1,strength);
            }
            float3 band(float3 d,float n){return floor(n*d+.5)/n;}
            float band(float d,float n){return floor(n*d+.5)/n;}
            float beam(float2 p,float src,float dst,float size) {
                float h=p.y+.06;
                float d=abs(p.x-lerp(src,dst,h)) / (.018+h*size);
                return saturate(1-d*.82)*(1-smoothstep(.87,1.1,d));
            }
            float3 light(float3 a,float3 n,float4 m,float2 edge,float3 L,float3 col,float strength,
                         float angular,float bow){
                float d=dot(n,L);
                float3 halfDir=normalize(float3(0,0,1)+L);
                float lobe=pow(saturate(dot(n,halfDir)),exp2(2.8+4.5*m.g));
                float facing=saturate(dot(edge,normalize(L.xy)));
                float rim=pow(facing,.66)*m.a;
                float3 refl=lerp(1,lerp(float3(.4,.36,.32),a*1.38,.81),m.b);
                if(bow>.5){
                   float glint=pow(abs(cos(angular+atan2(L.y,L.x)*1.28)),11);
                   lobe=(.28*lobe+glint*.94)*saturate(d*1.6);
                   refl=float3(1,.85,.41);
                }
                float spec=band(lobe,5)*m.r;
                float3 diffuse=a*(.038+band(saturate(d),7)*1.05);
                float3 sheen=(refl*spec*1.28+band(rim,7)*(.57+.74*saturate(d)));
                return (diffuse+sheen)*col*strength;
            }

            half4 Frag(V i) : SV_Target
            {
                float2 uv=i.uv;
                float2 p=i.screen.xy/i.screen.w;
                p.y=1-p.y;
                float2 art=float2(uv.x,1-uv.y)*float2(640,360);
                bool actor=_Layer>1.5;
                bool stage=_Layer>.5;
                float time=_Beat.x;
                float fever=_Beat.y;
                float grille=0, lamps=0;
                if(stage && !actor){
                    // Fold the two mirrored front panels onto one local plane.
                    // Only the cone bulges; the handle, frame and adjacent road
                    // cases never move. Sample the matching surface at the same UV.
                    float u=min(art.x,640-art.x)-78.5;
                    float2 face=float2(u,art.y+.35*u-256);
                    float spike=pow(saturate(cos(time*12.566)),4)*(.78+.37*fever);
                    float cone=1-smoothstep(.54,1,length(face/float2(10,11)));
                    grille=spike*cone;
                    lamps=spike*boxAt(face,float2(0,-15.3),float2(10,2.3));
                    float2 nudge=float2(u*(art.x<320?1:-1),-face.y+.35*u);
                    uv-=round(3*nudge*.21*grille)/float2(1920,1080);
                }
                half4 sprite=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,uv);
                clip(sprite.a-.001);
                // Posterize in the palette's display space, then blend in the project color space.
                float3 a=sprite.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                a=LinearToSRGB(a);
                #endif
                float3 n=float3(0,0,1);
                float4 m=float4(0,0,0,1);
                float2 edge=0;
                float angle=0;
                float cym=0;
                float emit=0;
                if(stage || _Mapped>.5){
                    float2 inset=_SurfaceInset.xy;
                    float2 local=clamp(uv*_Cell.xy,inset,_Cell.xy-inset);
                    float4 raw=SAMPLE_TEXTURE2D(_Surface,sampler_Surface,_Cell.zw+local);
                    if(!stage || raw.a>0){
                        float2 xy=raw.rg*2-1;
                        n=float3(xy,sqrt(saturate(1-dot(xy,xy))));
                        // B: 3 specular bits, 3 gloss bits, 2 metal bits (3 = cymbal).
                        // A: signed 4+4 bit silhouette slopes, zero reserved for empty.
                        uint2 bytes=(uint2)round(raw.ba*255);
                        uint metal=bytes.x>>6;
                        m.rgb=float3(float(bytes.x&7u)/7, float((bytes.x>>3)&7u)/7, saturate(metal*.5));
                        if(stage) edge=(float2(bytes.y&15u,bytes.y>>4)-8)/7;
                        else emit=raw.a;
                        if(metal==3u){
                            cym=1;
                            angle=atan2(.63-n.y+.0001,n.x);
                        }
                    }
                }else{
                    if(art.y>124) n=normalize(float3(0,.67,.74));
                    else if(art.x<80 || art.x>560) n=normalize(float3(sign(320-art.x)*.64,0,1));
                    else if(abs(art.y-21)<13) {
                        n=normalize(float3(0,(21-art.y)/11,.72));
                        m.rgb=float3(.16,.4,.6);
                    }
                }
                if(actor && _Venue<1.5)
                {
                    // The alley lamps warm the rim, not the whole sprite.
                    float3 sky=normalize(float3(-.30,.89,.34));
                    float lampsRight=smoothstep(.3,.79,p.x);
                    float3 street=normalize(float3(.93,.47,.19));
                    float3 amber=float3(1,.75,.47)+_Beat.w*float3(.66,.43,.09);
                    float3 cNight=a*float3(.61,.66,.75)+_BandLightStrength*(
                        light(a,n,m,edge,sky,float3(.78,.86,1),.53,angle,cym)
                       +light(a,n,m,edge,street,amber,.41*lampsRight,angle,cym)
                       +light(a,n,m,edge,street*float3(-1,1,1),amber,.41*(1-lampsRight),angle,cym));
                    #ifndef UNITY_COLORSPACE_GAMMA
                    cNight=SRGBToLinear(saturate(cNight));
                    #endif
                    return half4(cNight,sprite.a)*i.color;
                }
                float t=.314+time*1.256637;
                float2 pp=(floor(p*float2(640,360))+.5)/float2(640,360);
                float x1=.32+.265*sin(t-.6);
                float x2=.68+.265*sin(t+.65);
                float x3=.5+.14*sin(t*2);
                float f1=beam(pp,.19,x1,.17),f2=beam(pp,.81,x2,.17),f3=beam(pp,.50,x3,.145);
                // One hue for the rig, haze, bounced light and silhouette. Keep a
                // neutral key so dark fur and the natural metal colors stay legible.
                float3 tint=_HallCue.rgb;
                float value=max(tint.r,max(tint.g,tint.b));
                tint*=min(1.43,1/max(.01,value));
                float3 cue=lerp(tint,float3(1,.80,.20),fever);
                float3 key=lerp(float3(1,.97,.93),cue,.22+.30*fever);
                float3 leftGel=lerp(.56,cue,.88)*1.14;
                float3 rightGel=lerp(.81,cue,.69)*1.05;
                float3 baseAmb=float3(.335,.32,.36)+.065*cue;
                float3 c;
                float3 l=normalize(float3(-.81+.64*sin(t),.46+.3*cos(t),.24));
                float3 r=normalize(float3(.81+.64*sin(t+1.15),.47-.27*cos(t),.24));
                float3 top=normalize(float3(.88*sin(t*2),1,.54));
                float s1=.16+.63*saturate(1.15-p.x*1.35)+.74*f1;
                float s2=.14+.58*saturate(p.x*1.29-.16)+.78*f2;
                float s3=(.14+.87*f3)*saturate(1.3-abs(p.x-.5)*3);
                float3 lit=light(a,n,m,edge,l,leftGel,s1,angle,cym)
                      +light(a,n,m,edge,r,rightGel,s2,angle,cym)
                      +light(a,n,m,edge,top,key,s3,angle,cym);
                if(actor) {
                   float3 kicker=normalize(float3(1.2*sin(t+.84),.31,.48));
                   float3 kc=lerp(key,cue,.62);
                   lit+=light(a,n,m,edge,kicker,kc,.34,angle,cym);
                   lit*=_BandLightStrength;
                }
                c=a*baseAmb+lit;
                c+=cue*.097*grille+float3(1,.69,.32)*.36*lamps*smoothstep(.27,.63,a.r);
                // The active rig handles the floor. The secondary crossed pair
                // is sampled on the back wall only, behind the performers.
                if(!stage)c=lerp(c,a*.77,.29)+.024+.037*cue;
                if(!stage)c=lerp(c,a*(1+.24*fever)+.13*key,emit);
                float3 shaft=(f1+f2+f3)*cue;
                if(stage && !actor && p.y>.63 && abs(p.x-.5)<.36 && n.y>.5){
                   c+=.14*m.r*shaft;
                }
                float mist=exp(-sq((p.x-.21)/.23))+exp(-sq((p.x-.79)/.23));
                float pulse=1+.08*sin(time*(1.6+_HallCue.w*1.85))*saturate(_Beat.z);
                c+=cue*mist*(stage?.012:.12)*pulse*exp(-sq((p.y-.38)/.3));
                c*=1-.24*pow(length(p-.5)*1.45,3);
                // Reserve some headroom for the game's bloom on the crown and cymbals.
                c=min(c,.78)+.18*(1-exp(-max(c-.78,0)*5.55));
                if(!stage && art.y<190){
                    c+=cue*rearPair(art,time,saturate(_Beat.z),fever,_Beat.w);
                    float bar=boxAt(art,float2(527,87),float2(34,21));
                    float door=boxAt(art,float2(329,90),float2(26,34));
                    float neon=.63+.21*sin(time*2.3)+.16*sin(time*7.3)+.55*fever;
                    float2 haze=floor(art*.5);
                    float streak=sin(haze.x*.037+time)+sin(haze.y*.31+haze.x*.062-time*.58);
                    float2 d=(art-float2(307,117))/float2(280,65);
                    c+=_Beat.z*(key*bar*neon*.16+
                        cue*door*neon*max(.1,(124-art.y)/64)*.16+
                        cue*saturate(.52+streak*.24)*(.069+.11*fever)*saturate(1-dot(d,d)));
                }
                if(_VenueFx.z>0) c=lerp(c,a*(actor?.56:.17),_VenueFx.z);
                #ifndef UNITY_COLORSPACE_GAMMA
                c=SRGBToLinear(saturate(c));
                #endif
                return half4(c,sprite.a)*i.color;
            }
            ENDHLSL
        }
    }
}
