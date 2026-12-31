Shader "RaccoonRoll/TourNight"
{
    Properties
    {
        [PerRendererData] _MainTex ("Map", 2D) = "white" {}
        _Relief ("Terrain normal and light mask", 2D) = "bump" {}
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags {"Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "CanUseSpriteAtlas"="False"}
        Stencil
        {
            Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp]
            ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask]
        }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct V { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half4 tint:COLOR; float2 local:TEXCOORD1; };
            sampler2D _MainTex,_Relief;
            float4 _ClipRect;
            float _TourTime;
            V vert(appdata_full v)
            {
                V o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.local=v.vertex.xy;
                o.tint=v.color;
                o.uv=v.texcoord.xy;
                return o;
            }
            float hash(float2 p)
            {
                float3 q=frac(p.xyx*.1031);
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float pool(float2 d, float size, float3 n)
            {
                d/=size;
                float falloff=saturate(1-dot(d,d));
                float lambert=saturate(dot(n,normalize(float3(-d.x,d.y,.48))));
                return falloff*falloff*(.2+.8*lambert);
            }
            float beam(float2 d,float height,float slope)
            {
                float h=-d.y/height;
                float x=abs(d.x+d.y*slope);
                float width=3+max(0,-d.y)*.16;
                return step(0,h)*saturate(1-h)*saturate(1-x/width)*(.42+.58*saturate(2.-h*6));
            }
            float shine(float2 p, float size, float t)
            {
                float2 d=p/size;
                d.x+=sin(floor(p.y*.23)*1.74+t)*.04;
                float wave=hash(float2(floor(p.x/18),floor(p.y/4)));
                return saturate(1-abs(d.x))*saturate(1-abs(d.y))*
                       (.12+.88*pow(saturate(.5+.5*sin(wave*15+t)),6));
            }
            half4 frag(V i):SV_Target
            {
                half4 raw=tex2D(_MainTex,i.uv);
                half4 field=tex2D(_Relief,i.uv);
                float3 n=field.rgb*2-1;
                float2 p=(floor(float2(i.uv.x,1-i.uv.y)*float2(1100,619))+.5)*3;
                float t=_TourTime;
                float3 amber=float3(1,.49,.11),cyan=float3(.08,.82,1),pink=float3(1,.12,.47);
                float3 violet=float3(.52,.24,1);
                float3 base=raw.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                base=LinearToGammaSpace(base);
                #endif
                float3 col=base*float3(.86,.91,1.06);
                float3 key=normalize(float3(-.72,.72,.85));
                col+=base*(dot(n,key)-.55)*.55;
                float3 lights=0;

                if(p.x<1600)
                {
                    lights+=amber*(.95*pool(p-float2(457,802),148,n)+.56*pool(p-float2(588,815),110,n));
                    lights+=pink*pool(p-float2(792,371),214,n)*.74;
                    lights+=cyan*pool(p-float2(949,423),156,n)*.86;
                    lights+=amber*pool(p-float2(1160,975),310,n)*.82;
                    lights+=violet*pool(p-float2(1360,905),210,n)*.92;
                    lights+=pink*beam(p-float2(1080,937),235,-.38+.52*sin(t*.86));
                    lights+=cyan*beam(p-float2(1320,950),258,.4+.52*cos(t*.73));
                }
                else if(p.x<2170)
                {
                    lights+=cyan*pool(p-float2(1868,540),308,n)*.8;
                    lights+=pink*pool(p-float2(2018,400),223,n)*.78;
                    lights+=violet*beam(p-float2(1798,396),238,-.52+.45*sin(t*.71));
                    lights+=cyan*beam(p-float2(1980,440),274,.35+.48*cos(t*.82));
                }
                else
                {
                    lights+=cyan*pool(p-float2(2540,1322),464,n)*.93;
                    lights+=pink*pool(p-float2(2802,1286),430,n)*.91;
                    lights+=amber*pool(p-float2(2632,1504),185,n)*.82;
                    lights+=cyan*beam(p-float2(2520,1350),650,-.25+.38*sin(t*.72));
                    lights+=pink*beam(p-float2(2790,1350),610,.27+.38*cos(t*.72));
                    lights+=violet*beam(p-float2(2640,1330),482,.32*sin(t*.83));
                }
                col+=lights*(.20+base*.78);
                if(field.a<.1)
                {
                    float ripple=shine(p-float2(523,986),124,t*1.8);
                    col+=amber*ripple*.49 + cyan*(.36*shine(p-float2(1938,893),196,t*1.6)
                        +.46*shine(p-float2(2580,1690),277,1.45*t));
                    col+=pink*(.45*shine(p-float2(2820,1704),193,t*1.6)+.36*shine(p-float2(1365,1270),255,t*1.6));
                    col+=cyan*max(.0,base.b-.22)*saturate(.42+.4*sin(t*1.55+p.y*.077+p.x*.04));
                }
                else
                {
                    float emissive=saturate((field.a-.25)*1.34);
                    float windowGlow=.46+.24*sin(t*1.27+hash(floor(p/12))*32);
                    col+=emissive*windowGlow*(base+.23);
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                col=GammaToLinearSpace(saturate(col));
                #endif
                half4 result=half4(col,raw.a)*i.tint;
                #ifdef UNITY_UI_CLIP_RECT
                result.a*=UnityGet2DClipping(i.local,_ClipRect);
                #endif
                return result;
            }
            ENDCG
        }
    }
}
