Shader "Hidden/ContextStage/FrontPage"
{
    Properties {
        _MainTex ("Venue", 2D) = "black" {}
        _Guitar ("Guitar", 2D) = "black" {}
        _Drummer ("Drummer", 2D) = "black" {}
        _Bass ("Bass", 2D) = "black" {}
        _Kit ("Kit", 2D) = "black" {}
        _Deck ("Deck", 2D) = "black" {}
    }
    SubShader
    {
        Pass
        {
            ZTest Always Cull Off ZWrite Off
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Guitar, _Drummer, _Bass, _Kit, _Deck;
            float4 _Pose; // guitar, drums, bass, venue
            float4 _Cue;  // time, charge, flags, ink
            float4 _Wash; // left, right, zoom, shutter
            float4 _Crop;
            float4 _Wall;
            float4 _Key;
            float4 _Fill;
            float4 _ReelUV; // atlas cell: scale.xy and bottom-left.zw, zero for the live fallback
            float hash(float n) {return frac(52.982 * frac(.06711056*n + .00583715*n*n));}
            float inside(float2 st) {return all(st>=0) && all(st<1) ? 1 : 0;}
            float4 cell(sampler2D atlas, float2 pt, float2 size, float pose)
            {
                float2 st = pt / size;
                float2 index = float2(fmod(pose,3),floor(pose/3));
                float4 art = tex2Dlod(atlas,float4((index+st)*float2(1./3.,-.5)+float2(0,1),0,0));
                art.a *= inside(st);
                return art;
            }
            float4 prop(sampler2D atlas, float2 st)
            {
                float4 art = tex2Dlod(atlas,float4(st.x,1-st.y,0,0));
                art.a *= inside(st);
                return art;
            }
            float3 over(float3 back,float4 top) {return lerp(back,top.rgb,top.a);}
            float cone(float2 p,float x,float slope) {
                float r = abs(p.x-x-p.y*slope) / max(1.,p.y*.19 + 9);
                return floor(6*saturate(1.17-r)*saturate((310-p.y)/230.))/6.;
            }
            // 3x5 studio tally pixels wrapped in a dim equipment bezel.
            float3 tally(float2 p, float3 behind, float lamp)
            {
                float2 q = p - float2(210,120);
                if (abs(q.x)>34 || abs(q.y)>12) return behind;
                float3 box = abs(q.x)>32 || abs(q.y)>10 ? float3(.24,.19,.21) : float3(.058,.014,.028);
                float2 px = floor((q+float2(23,5))*.5);
                if (any(px<0) || px.y>4 || px.x>=23) return box;
                int letter = (int)floor(px.x/4);
                int bits = letter==0 ? 31599 : letter==1 ? 23549 : letter==3 ? 23530 :
                    letter==4 ? 29847 : letter==5 ? 23275 : 0;
                int col = (int)fmod(px.x,4);
                float bit = fmod(floor(bits/exp2(3*px.y+col)),2);
                return col<3 && bit>.5 ? float3(1,.22,.07)*lamp : box;
            }
            float3 venue(float2 p)
            {
                float n=_Pose.w, t=_Cue.x;
                float2 st=p/float2(640,360);
                float2 uv=st*_Crop.xy+_Crop.zw;
                float3 wall = tex2D(_MainTex,float2(uv.x,1-uv.y)).rgb*_Wall.rgb;
                float2 side = float2(abs(p.x-320),p.y);
                float a = _Wash.x, b = _Wash.y;
                float3 beam = 0;
                if(n==1)
                {
                    float pool = saturate(1-length((p-float2(207,85))/float2(116,124)));
                    wall += _Key.rgb*pool*pool*.64*a;
                }
                else if(n==3)
                {
                    wall += _Key.rgb*.32*saturate(1-length((p-float2(320,148))/146))*a;
                    if(_Cue.z>.5 && side.x>244 && side.x<300 && p.y>85)
                    {
                        float2 flag=float2(side.x-246,p.y-91-3*round(sin(t*5+side.x*.13)));
                        if(abs(side.x-246)<2) wall=.18;
                        else if(flag.y>0 && flag.y<45-flag.x*.34)
                            wall = lerp(_Key.rgb,_Fill.rgb,step(320,p.x))*(abs(flag.y-10)<3 ? 1.1:.48);
                    }
                }
                else
                {
                    float slope = .79+.52*sin(t*2.3);
                    if(n==4) slope = .42;
                    if(n==5) {
                        float2 bulbs=floor(p/float2(9,6));
                        if(p.y<165 && fmod(p.x,9)<6 && fmod(p.y,6)<3)
                            wall += _Fill.rgb*(.07+step(.53,hash(bulbs.x+23*bulbs.y))*.15)*b;
                    }
                    beam = cone(p, 90, slope)*a*_Key.rgb + cone(p,550,-slope)*b*_Fill.rgb;
                    float d = length((side-float2(230,16))/float2(56,73));
                    float lamp = p.x < 320 ? a : b;
                    wall += beam*.32 + _Key.rgb*pow(saturate(1-d),2)*lamp*.45;
                    if(n==4 && abs(side.x-230)<34 && abs(side.y-18)<11)
                        wall = float3(.88,.91,1)*lamp;
                    if(n==4) wall=tally(p,wall,a);
                }
                return wall * (.52+.48*saturate(1-dot(st-.5,st-.5)*2.5));
            }
            // Low foreground silhouettes keep the performers' eyes and the photo caption clear.
            float3 crowd(float3 color,float2 p,float t,float n,float power)
            {
                if(p.y<244) return color;
                float i=floor(p.x/49);
                float f=hash(i+4);
                float rise=round(power*(5+f*13)*abs(sin(4*t+17*f)));
                float x=fmod(p.x,49)-23;
                float y=p.y-342+rise;
                if(n==1 && abs(i-6)>1) return color;
                float2 q=float2(x,y+29*f);
                float3 ink=float3(.009,.006,.019);
                if(q.y>9 || length(q)<19 || length(float2(abs(x)-13,q.y+12))<7)
                    color = ink+.014*f;
                if(f>.47 || n==1) {
                    q.x += floor(sin(4*t+i)*3)*power;
                    q.y += 26+floor(11*f);
                    if((q.y>1 && abs(q.x)<6) || (abs(q.x)<9 && abs(q.y)<8)
                        || (q.y>-17 && q.y<-5 && abs(abs(q.x)-6)<2.5))
                        color = ink*.54;
                }
                return color;
            }
            float4 printPhoto(float3 c, float2 xy)
            {
                c += _Wash.w * saturate(1.15-length(xy-float2(320,146))/278);
                float l = sqrt(saturate(dot(c,float3(.25,.64,.11))));
                float dots = fmod(floor(xy.x)+floor(xy.y),2.)-.5;
                float tone = .055+.89*floor(saturate(l*1.12+.08+dots*.09)*3.999)/3.;
                float3 ink = float3(1,.943,.823)*tone*tone + float3(.014,.011,.021);
                return float4(lerp(c,ink,_Cue.w),1);
            }
            float4 frag(v2f_img i) : SV_Target
            {
                float2 xy = floor(float2(i.uv.x,1-i.uv.y)*float2(640,360))+.5;
                if (_ReelUV.x > 0)
                {
                    float2 uv = (i.uv-.5)/_Wash.z+.5;
                    float3 color = tex2Dlod(_MainTex,float4(uv*_ReelUV.xy+_ReelUV.zw,0,0)).rgb;
                    return printPhoto(color,xy);
                }
                float2 p = floor((xy-float2(320,175))/_Wash.z+float2(320,175))+.5;
                float n=_Pose.w, t=_Cue.x, energy=_Cue.y;
                bool duo=n==1;
                float3 c = venue(p);
                float4 deck = prop(_Deck,(p-float2(0,264))/float2(640,96));
                deck.rgb *= _Wall.rgb+.36;
                c = over(c,deck);
                float2 drum = float2(duo ? 416:320, 86);
                float2 guitar = float2(duo ? 218:156,104);
                float2 bass = float2(476,101);
                float shade = max(saturate(1-length((p-float2(guitar.x,277))/float2(75,9))),
                                    saturate(1-length((p-float2(drum.x,282))/float2(124,13))));
                if(!duo) shade = max(shade,saturate(1-length((p-float2(466,272))/float2(84,12))));
                c *= 1-.72*shade;
                float4 drummer = cell(_Drummer,p-drum+float2(88,0),float2(176,176),_Pose.y);
                float2 kit = p-drum +float2(106,-98);
                if(kit.y < 35) kit.y+=round(energy*sin(t*42)*saturate(1-abs(t-.52)*4)*1.4);
                float4 drums = prop(_Kit, kit/float2(212,108));
                float4 guitarArt = cell(_Guitar,p-guitar+float2(79,0),float2(160,176),_Pose.x);
                float4 bassArt = cell(_Bass,p-bass+float2(92,0),float2(192,176),_Pose.z);
                c = over(over(over(c,drummer),drums),guitarArt);
                if(!duo) c = over(c,bassArt);
                if(energy<.1) c*=float3(.62,.66,.84);
                if(!duo && energy>.88)
                {
                    float2 k = float2(p.x+floor(8*sin(3*t+p.y*.046)),p.y-floor(t*69));
                    float2 id=floor(k/float2(39,54));
                    float v=hash(id.x+id.y*29);
                    float2 flake=k-id*float2(39,54)-float2(6+25*v,5+34*hash(v*8));
                    if(v*energy>.59 && abs(flake.x)<2 && abs(flake.y)<3.5 && (abs(p.x-320)>221 || abs(p.y-165)>82))
                        c=lerp(_Key.rgb,float3(1,.57,.15),v);
                }
                c = crowd(c,p,t,n,energy);
                return printPhoto(c,xy);
            }
            ENDCG
        }
    }
}
