Shader "ContextStage/VenueMotion"
{
    Properties
    {
        [PerRendererData] _MainTex ("Backdrop", 2D) = "white" {}
        _Venue ("Venue", Float) = 1
        _Beat ("Seconds / fever / intensity", Vector) = (0,0,1,0)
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
            #include "UnityCG.cginc"

            struct App { float4 vertex:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Data { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            sampler2D _MainTex;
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

            half4 frag(Data i) : SV_Target
            {
                float2 size=float2(640,_Venue>4.5 ? 600 : 360);
                float2 p=float2(i.uv.x,1-i.uv.y)*size;
                float t=_Beat.x, f=_Beat.y;
                float2 d=0;
                float3 light=0;
                if (_Venue < 1.5)
                {
                    if (p.y<132)
                    {
                        float trees=maskAt(p,float2(145,57),float2(39,32))+
                            maskAt(p,float2(444,21),float2(82,39))+maskAt(p,float2(585,63),float2(39,32));
                        d.x=trees*(1.8+f)*sin(t*2+p.y*.15)+
                            maskAt(p,float2(274,10),float2(98,64))*sin(t*.24)*9;
                        float lamps=maskAt(p,float2(192,65),float2(22,23))+maskAt(p,float2(505,69),float2(23,24));
                        float windows=boxAt(p,float2(313,99),float2(139,9)) +
                            boxAt(p,float2(60,28),float2(46,12))+boxAt(p,float2(551,37),float2(9,11));
                        light=float3(1,.68,.27)*(lamps*(.09+.035*sin(4*t+p.x*.027)+.1*f)
                            +windows*(.045+.09*f)*(.5+.5*sin(t*1.7+floor(p.x/14))));
                        float2 dust=frac((p+float2(8*sin(t*.9+p.y*.01),t*5))/float2(34,45))-.5;
                        light+=float3(1,.8,.4)*step(dot(dust,dust),.00036)*trees*.45;
                    }
                }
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
                        d.x+=(1.45+.9*f)*(flag(p,float2(97,79),26,t)+flag(p,float2(129,81),28,t)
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
                        float heads=boxAt(p,float2(277,67),float2(57,32))+
                            boxAt(p,float2(413,79),float2(40,23))+
                            boxAt(p,float2(575,73),float2(44,26))+
                            boxAt(p,float2(100,71),float2(63,31));
                        float crane=1-smoothstep(4,9,abs(p.y-119+.492*p.x));
                        float row=floor((p.y+2)/14);
                        float sway=t*2.65+row*1.4+floor(p.x/42)*.64;
                        heads*=1-crane;
                        d.x=heads*(1.3+.85*f)*sin(sway);
                        d.y=heads*(.58+.65*f)*sin(sway*2);
                        float lens=maskAt(p,float2(194,61),float2(14,12))+
                                   maskAt(p,float2(441,50),float2(14,12));
                        d.x+=lens*1.6*sin(t*1.7);
                        float tv=boxAt(p,float2(95,117),float2(14,9))+boxAt(p,float2(583,117),float2(12,8))
                               +boxAt(p,float2(127,125),float2(8,6))+boxAt(p,float2(150,125),float2(8,6));
                        d.x+=tv*floor(2*sin(t*3)+sin(floor(p.y)*17+t*34));
                        light+=tv*float3(.27,.5,1)*(.08+.22*step(.81,frac(p.y/19-t*1.2))+.1*f);
                        light+=float3(.8,.28,.17)*heads*pow(saturate(sin(sway)),10)*(.025+.12*f);
                    }
                }
                else if (_Venue > 7.5)
                {
                    float heat=saturate((91-p.y)/35);
                    d.x=heat*2.1*sin(t*10+p.y*.24+floor(p.x/200));
                    d.y=heat*(4*f+2*sin(t*14+p.y*.16));
                }
                else if (_Venue > 6.5)
                {
                    float spike=pow(saturate(cos(t*12.566)),4)*(.65+.7*f);
                    float amp=boxAt(p,float2(72,248),float2(24,37))+boxAt(p,float2(566,248),float2(24,37));
                    d.y=amp*spike*1.9;
                }
                else
                {
                    float led=boxAt(p,float2(316,52),float2(210,54));
                    float sweep=pow(saturate(.5+.5*cos(p.x*.056+t*3.5)),4);
                    light+=lerp(float3(.03,.62,1),float3(.91,.14,1),.5+.5*sin(p.x*.024+t))
                        *led*sweep*(.16+.35*f)*(.5+.5*step(.3,frac(p.y/6)));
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
                col.rgb+=light*_Beat.z;
                return col*i.color;
            }
            ENDHLSL
        }
    }
}
