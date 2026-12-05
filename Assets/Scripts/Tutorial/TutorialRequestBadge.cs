using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>One stamp for both ends of a special request. The silhouette stays readable without color.</summary>
    public sealed class TutorialRequestBadge : MaskableGraphic
    {
        static readonly string[] Moon = { "..###..", ".###...", ".##....", ".##....", ".###...", "..####.", "...###." };
        static readonly string[] Note = { "...###.", "...#.#.", "...###.", "...#...", ".###...", "####...", ".##...." };
        static readonly string[] Bolt = { "...###.", "..###..", ".###...", ".#####.", "...##..", "..##...", "..#...." };
        HeatStage _stage;
        public void SetStage(HeatStage stage)
        {
            if (_stage == stage) return;
            _stage = stage;
            SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r = GetPixelAdjustedRect();
            float p = Mathf.Min(r.width,r.height)/11f;
            Vector2 origin = r.center - Vector2.one*(5.5f*p);
            void Tile(int x, int y, int w, int h, Color32 tint)
            {
                int first = mesh.currentVertCount;
                Vector2 a = origin + new Vector2(x,y)*p, b = a+new Vector2(w,h)*p;
                mesh.AddVert(a,tint,Vector2.zero); mesh.AddVert(new Vector2(a.x,b.y),tint,Vector2.zero);
                mesh.AddVert(b,tint,Vector2.zero); mesh.AddVert(new Vector2(b.x,a.y),tint,Vector2.zero);
                mesh.AddTriangle(first,first+1,first+2); mesh.AddTriangle(first+2,first+3,first);
            }
            Color32 rim = new Color32(243,231,199,255), ink = new Color32(35, 25, 39,255);
            Tile(1,0,9,11,rim); Tile(0,1,11,9,rim); Tile(1,1,9,9,ink);
            var glyph = _stage.Select(Moon,Note,Bolt);
            var hue = _stage.Select(new Color32(78,234,222,255),new Color32(204,163,255,255),new Color32(255,105,87,255));
            for (int y=0;y<7;y++) for (int x=0;x<7;x++)
                if (glyph[y][x]=='#') Tile(x+2,8-y,1,1,hue);
        }
    }
}
