Shader "RaccoonRoll/ShowFlash"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Phase ("Age", Range(0,1)) = 0
        _Win ("Gold", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Overlay" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct V { float4 p : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            V vert(appdata_full input)
            {
                V o;
                o.p = UnityObjectToClipPos(input.vertex);
                o.uv = input.texcoord.xy;
                o.color = input.color;
                return o;
            }
            float _Phase, _Win;
            half4 frag(V i) : SV_Target
            {
                float2 q = floor(i.uv * float2(384,216)) / float2(384,216);
                float2 d = abs(q - .5) * 2;
                float rim = smoothstep(.54,1,max(d.x,d.y));
                if (_Win < .5)
                    return half4(1,.065,.048, (.045 + rim*.57)*i.color.a);
                float2 v = (q-float2(.5,.81))*float2(1.78,1);
                float r = length(v);
                float spoke = step(.68,cos(atan2(v.y,v.x+.00001)*22 + _Phase*3));
                float aura = (1-smoothstep(.02,.67,r))*(.16+.23*spoke);
                float sweep = 1-smoothstep(0,.11,abs(q.x-.23*q.y-1.55*_Phase+.36));
                return half4(lerp(half3(1,.57,.045),half3(1,.96,.54),sweep),
                             (aura + rim*.25 + sweep*.23)*i.color.a);
            }
            ENDHLSL
        }
    }
}
