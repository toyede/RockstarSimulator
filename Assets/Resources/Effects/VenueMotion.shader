Shader "ContextStage/VenueMotion"
{
    Properties
    {
        [PerRendererData] _MainTex ("Backdrop", 2D) = "white" {}
        _Venue ("Venue", Float) = 1
        _Beat ("Seconds / fever / intensity", Vector) = (0,0,1,0)
        [NoScaleOffset] _Surface ("Normal XY / material / emission", 2D) = "black" {}
        _Mapped ("Use local surface map", Float) = 0
        _Layer ("Background / gear / rival / speakers / torch", Float) = 0
        _HallCue ("Audience RGB / preference", Vector) = (1,1,1,0)
        _VenueFx ("Rain / cue / blackout / drop", Vector) = (0,0,0,0)
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "CanUseSpriteAtlas"="False" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"

            struct App { float4 vertex:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Data { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            sampler2D _MainTex;
            sampler2D _Surface;
            float _Mapped, _Layer;
            float4 _HallCue, _VenueFx;
            float _Venue;
            float4 _Beat;
            half4 _RendererColor;
            Data vert(App v)
            {
                Data o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.uv;
                o.color=v.color*_RendererColor;
                return o;
            }

            // Layout coordinates are thirds of source pixels, measured from the top left.
            float maskAt(float2 p,float2 center,float2 radius)
            {
                float2 v=(p-center)/radius;
                return saturate(1-dot(v,v));
            }
            float boxAt(float2 p,float2 center,float2 r)
            {
                float2 d=r-abs(p-center);
                return saturate(min(d.x,d.y)*.5);
            }
            float flag(float2 p,float2 c,float h,float t)
            {
                return boxAt(p,c,float2(9,h)) * saturate((c.y+h-p.y)/(2*h))
                    * sin(t*3.5+p.y*.21+c.x);
            }

            float stepLight(float x) { return floor(saturate(x)*7+.5)/7; }

            // Broaden each street lamp towards the band. Only the painted
            // background receives the shafts; audience sprites stay readable.
            float alleyGold(float2 p,float2 lamp,float lean,float heat)
            {
                float2 v=p-lamp;
                float halo=maskAt(v,0,float2(64,62)*(0.6+.65*heat));
                float reach=saturate(v.y/167);
                float x=v.x-v.y*lean;
                float width=6+reach*(36+60*heat);
                float shaft=stepLight(1-abs(x)/width)*smoothstep(0,12,v.y)*(1-smoothstep(95,196,v.y));
                float pool=maskAt(float2(x,v.y),float2(0,122),float2(113,79)*(.58+.53*heat));
                return halo*halo*.39+shaft*.21+pool*pool*.20;
            }

            // The lamp sources are pinned to the painting, not the camera or
            // majority cue. Oblique cobbles pick up the elongated pool below.
            float3 alley(float3 a,float3 n,float2 p,bool bg,float spec,float emission,float t)
            {
                float3 amber=float3(1,.70,.39);
                float3 dusk=float3(.59,.69,.84);
                float3 key=normalize(float3(-.38,.84,.43));
                float3 c=a*dusk*(.87+.27*stepLight(dot(n,key)));
                c+=float3(.32,.49,.78)*spec*.23*stepLight(pow(saturate(dot(n,normalize(key+float3(0,0,1)))),20));
                if(bg)
                {
                    float2 lamp=p.x<340 ? float2(192,65) : float2(505,68);
                    float2 delta=lamp-floor(p);
                    float3 L=normalize(float3(delta.x,-delta.y,36));
                    float halo=maskAt(p,lamp,float2(32,33));
                    float pool=maskAt(p,lamp+float2(0,84),float2(80,34));
                    float spill=maskAt(p,lamp,float2(79,113));
                    float intensity=1+.035*_Beat.z*sin(t*2.1+lamp.x);
                    c+=amber*intensity*(halo*halo*.16 + a*spill*spill*.24
                        +pool*pool*(a*.65+.044+spec*.23)*(.2+.8*stepLight(dot(n,L))));
                    float heat=_Beat.w;
                    if(heat>0)
                    {
                        float2 pixel=floor(p);
                        float gold=alleyGold(pixel,float2(192,65),.55,heat)
                                  +alleyGold(pixel,float2(505,68),-.76,heat);
                        c+=float3(1,.76,.29)*heat*gold;
                    }
                }
                // Lights on the far houses and the amp stay softly lit.
                c=lerp(c,a*float3(1.07,.97,.83)+amber*.15,emission);
                return c;
            }

            // A few sparse, pixel-snapped rings over the floor only. Their phase
            // uses the venue's pausable clock; no particle or per-frame spawns.
            float rings(float2 p, float t)
            {
                float2 grid=floor(p)/float2(41,16);
                float seed=frac(dot(floor(grid),float2(.3179,.4587)));
                float phase=frac(t*1.75+seed);
                float2 v=frac(grid)-.5+(frac(seed*float2(8,11))-.5)*.32;
                return step(abs(length(v)-.31*phase),.043)*(1-phase)*step(.72,seed);
            }

            float3 shade(float3 baseRGB,float2 uv,float2 p,float t,float f)
            {
                float4 s=tex2D(_Surface,uv);
                float2 xy=s.rg*2-1;
                float3 n=float3(xy,sqrt(saturate(1-dot(xy,xy))));
                uint b=(uint)round(255*s.b);
                float spec=float(b&7u)/7, gloss=float((b>>3)&7u)/7, metal=float(b>>6)*.5;
                float3 a=baseRGB;
                #ifndef UNITY_COLORSPACE_GAMMA
                a=LinearToGammaSpace(a);
                #endif
                float3 tint=_HallCue.rgb;
                tint*=min(1.43,1/max(.01,max(tint.r,max(tint.g,tint.b))));
                float3 cue=lerp(tint,float3(1,.80,.2),f);
                float3 key=float3(1,.96,.93);
                float2 q=floor(p)/float2(640,360);
                bool bg=_Layer<.5;
                float emphasis=_VenueFx.y*_Beat.z;
                float wet=0, detail=0, gain=.87, bloom=.12, coverage=1;
                float speed=1.256637;
                if (_Venue<1.5)
                {
                    float3 night=alley(a,n,p,bg,spec,s.a,t);
                    night=lerp(night,a*float3(.14,.18,.29),_VenueFx.z);
                    #ifndef UNITY_COLORSPACE_GAMMA
                    night=GammaToLinearSpace(saturate(night));
                    #endif
                    return night;
                }
                else if (_Venue<3.5)
                {
                    key=float3(1,.73,.64);
                    if(bg) coverage=max(smoothstep(.365,.39,q.y),saturate(spec*7+s.a));
                    wet=_VenueFx.x*(bg?smoothstep(.39,.47,q.y):.12);
                    spec=lerp(spec,.72,wet);
                    gloss=lerp(gloss,.6,wet);
                    if(wet>.1 && bg) detail=wet*rings(p,t)*.49*_Beat.z;
                    gain=.94+.24*emphasis;
                    bloom=.16+.24*f+.15*emphasis;
                }
                else if (_Venue<4.5)
                {
                    key=float3(.92,.96,1);
                    speed=1.5;
                    float tally=1-abs(frac(t*1.1)*2-1);
                    gain=.86+.24*emphasis*tally;
                    bloom=.13+emphasis*(.16+.32*tally)+f*.18;
                    if(bg && p.y>152) spec=max(spec,.41);
                }
                else
                {
                    // Use the mural's UV, never camera height: the two ends
                    // keep their own palettes through the entire Tab move.
                    float rival=bg?1-smoothstep(190,346,p.y):1;
                    float3 rivalGel=lerp(float3(1,.17,.48),float3(.10,1,.86),smoothstep(.42,.58,q.x));
                    cue=lerp(cue,rivalGel,rival);
                    key=lerp(key,float3(.71,.81,1),rival);
                    float drop=_VenueFx.w*rival*_Beat.z;
                    gain=1.12+drop*.87;
                    bloom=.19+drop*.72;
                    if(_Layer==3)
                        detail=drop*spec*.73;
                }
                float phase=t*speed+.314;
                float x=.5+.36*sin(phase);
                float sweep=saturate(1-abs(q.x-x)*2.6);
                float3 L=normalize(float3((x-q.x)*2.4,.56+.24*cos(phase),.5));
                float3 H=normalize(L+float3(0,0,1));
                float shine=stepLight(pow(saturate(dot(n,H)),exp2(3+4*gloss)))*spec;
                float relief=stepLight(dot(n,L));
                float3 reflected=lerp(key,cue,.65);
                float3 c=a*(.65-.12*wet)+gain*(a*relief*lerp(key,cue,.46)*(.58+.27*sweep)
                         +shine*reflected*lerp(1,a+.38,metal)*(.68+.44*sweep)
                         +cue*(.038+.09*spec)*stepLight(sweep)+reflected*detail);
                c=lerp(c,a*(1+bloom)+key*bloom*.56,s.a);
                c=lerp(a,c,coverage);
                c=lerp(c,a*float3(.14,.18,.29)+s.a*float3(.05,.02,.01),_VenueFx.z);
                #ifndef UNITY_COLORSPACE_GAMMA
                c=GammaToLinearSpace(saturate(c));
                #endif
                return c;
            }

            // 1016_art studio: isolated portrait islands in original 1920px
            // coordinates. Fade to zero at the shoulders, before the seat rim.
            float nod(float2 pixel,float2 head,float t,float f)
            {
                float2 rel=pixel-head;
                float island=boxAt(rel,float2(0,-3),float2(19,17))*(1-smoothstep(3,12,rel.y));
                float seed=frac(head.x*.319+head.y*.071);
                float beat=frac(t*(.32+.22*seed)+seed);
                float lobe=saturate(1-abs(beat-.45)*3.4);
                return island*(2.8+1.7*f)*smoothstep(0,1,lobe);
            }

            half4 frag(Data i) : SV_Target
            {
                float2 size=float2(640,_Venue>4.5 ? 600 : 360);
                float2 p=float2(i.uv.x,1-i.uv.y)*size;
                float t=_Beat.x, f=_Beat.y;
                float2 d=0;
                float3 light=0;
                if (_Layer==4 || _Venue>7.5)
                {
                    float heat=saturate((91-p.y)/35);
                    d.x=heat*2.1*sin(t*10+p.y*.24+floor(p.x/200));
                    d.y=heat*(4*f+2*sin(t*14+p.y*.16));
                }
                else if (_Layer>.5) { d=0; }
                else if (_Venue < 1.5) { d=0; } // rigid tree silhouettes; animated leaves use their own layer
                else if (_Venue < 2.5)
                {
                    if(p.y<190)
                    {
                        float bar=boxAt(p,float2(527,87),float2(34,21));
                        float door=boxAt(p,float2(329,90),float2(26,34));
                        float neon=.63+.21*sin(t*2.3)+.16*sin(t*7.3)+.55*f;
                        light+=float3(1,.22,.095)*bar*neon*.21;
                        light+=float3(.19,.33,1)*door*neon*max(.1,(124-p.y)/64)*.16;
                        float2 haze = floor(p*.5);
                        float streak=sin(haze.x*.037+t)+sin(haze.y*.31+haze.x*.062-t*.58);
                        light+=float3(.48,.31,.65)*saturate(.52+streak*.24)*(.095+.11*f)
                               *maskAt(p,float2(307,117),float2(280,65));
                    }
                }
                else if (_Venue < 3.5)
                {
                    // The sun, skyline, tent roofs and flagpoles never slide with the cloud bands.
                    if (p.y<65)
                    {
                        float sky=(1-smoothstep(35,56,p.y))*smoothstep(0,55,min(p.x,640-p.x));
                        d.x=sky*lerp(23*sin(t*.19),13*sin(t*.26+.94),smoothstep(12,42,p.y));
                    }
                    if (p.y>50 && p.y<125)
                    {
                        d.x+=(1.45+.9*f+.8*_VenueFx.y)*(flag(p,float2(97,79),26,t)+flag(p,float2(129,81),28,t)
                            +flag(p,float2(235,103),21,t)+flag(p,float2(420,106),15,t)
                            +flag(p,float2(471,100),23,t)+flag(p,float2(558,94),32,t));
                        float wire=maskAt(p,float2(123,88),float2(118,19))+
                            maskAt(p,float2(601,94),float2(42,15));
                        light+=float3(1,.5,.07)*(.5+.5*sin(t*3+floor(p.x/6)))*wire*.17;
                    }
                }
                else if (_Venue < 4.5)
                {
                    if (p.y < 146)
                    {
                        if(p.y>30 && p.y<85)
                        {
                            float2 px=p*3;
                            float bob;
                            if(px.x<600)
                                bob=nod(px,float2(39,152),t,f)+nod(px,float2(152,154),t,f)+nod(px,float2(295,138),t,f);
                            else if(px.x<1100)
                                bob=nod(px,float2(694,125),t,f)+nod(px,float2(787,125),t,f)+nod(px,float2(878,125),t,f);
                            else if(px.x<1450)
                                bob=nod(px,float2(1190,185),t,f)+nod(px,float2(1276,185),t,f);
                            else
                                bob=nod(px,float2(1647,157),t,f)+nod(px,float2(1744,157),t,f)+nod(px,float2(1844,157),t,f);
                            d.y=bob/3;
                        }
                        float tv=boxAt(p,float2(95,117),float2(14,9))+boxAt(p,float2(583,117),float2(12,8))
                               +boxAt(p,float2(127,125),float2(8,6))+boxAt(p,float2(150,125),float2(8,6));
                        d.x+=tv*floor(2*sin(t*3)+sin(floor(p.y)*17+t*34));
                        light+=tv*float3(.27,.5,1)*(.08+.22*step(.81,frac(p.y/19-t*1.2))+.1*f);
                    }
                }
                else if (_Venue > 6.5)
                {
                    float spike=pow(saturate(cos(t*12.566)),4)*(.65+.7*f);
                    // Unmapped hall fallback: pulse the face, never move the case.
                    float u=min(p.x,640-p.x)-78.5;
                    float2 face=float2(u,p.y+.35*u-256);
                    float cone=maskAt(face,0,float2(10,11));
                    light+=float3(.024,.013,.007)*cone*spike;
                }
                else
                {
                    float2 px=floor(p);
                    float led=boxAt(px,float2(320,52),float2(210,54));
                    float2 cell=floor(px/float2(11,6));
                    float gap=step(2,fmod(px.x,11))*step(1,fmod(px.y,6));
                    float sweep=pow(saturate(.5+.5*cos(cell.x*.62+cell.y*.44+t*2.35)),4);
                    float drop=abs(_VenueFx.w*2-1);
                    float collapse=saturate(1-abs(abs(px.x-320)/210-drop)*5)*smoothstep(0,.12,_VenueFx.w);
                    float3 gel=lerp(float3(.95,.12,.38),float3(.05,.92,.80),smoothstep(295,345,px.x));
                    light+=gel*led*gap*(sweep*.13+collapse*.38);
                    float aisle=min(p.x,640-p.x);
                    if(aisle < 95 && p.y<215 && p.y>43)
                    {
                        float2 grid=float2(aisle/19,(p.y+aisle*.56)/33);
                        float phase=t*4+floor(grid.x)+floor(grid.y)*.69;
                        float2 stick=frac(grid)-.5;
                        float glow=boxAt(stick*float2(19,33),float2(5+2*sin(phase),-5+cos(phase)),float2(1.6,4.8));
                        light+=float3(.33,.85,1)*glow*(.55+.65*f);
                    }
                }
                float2 uv=i.uv+round(d*3)*float2(1,-1)/(size*3);
                half4 col=tex2D(_MainTex,uv);
                if (_Mapped>.5) col.rgb=shade(col.rgb,uv,p,t,f);
                else if (_Venue<1.5) col.rgb=alley(col.rgb,float3(0,0,1),p,_Layer<.5,0,0,t);
                col.rgb+=light*_Beat.z*(1-_VenueFx.z);
                return col*i.color;
            }
            ENDHLSL
        }
    }
}
