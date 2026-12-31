using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>Hard-edged pixel glyphs drawn as UGUI quads; no texture filtering or input hitbox.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MissionAssistPixel : MaskableGraphic
    {
        internal enum Shape { Plate, Chill, Singalong, Mosh, Down, Check, Card }

        // Each row is one pixel high. Keep the silhouettes legible without their accent colors.
        static readonly string[][] Glyphs =
        {
            new[] { ".#############.", "###############", "###############", "###############", "###############", "###############", ".#############." },
            new[] { "...#...", ".#.#.#.", "..###..", "#######", "..###..", ".#.#.#.", "...#..." },
            new[] { "....##.", "...####", "...####", "...###.", "..##...", ".##....", "##....." },
            new[] { "...#.#.", ".#.#.#.", ".#.#.#.", ".#####.", "######.", ".#####.", "..###.." },
            new[] { "..###..", "..###..", "..###..", "#######", ".#####.", "..###..", "...#..." },
            new[] { "......#", ".....##", "....##.", "#..##..", "####...", ".##....", "......." },
            new[] { ".####..", ".#..##.", ".#...#.", ".#...#.", ".#...#.", ".#...#.", ".#####." },
        };

        Shape _shape;
        Color32 _rim;
        Color32 _fill;

        internal void Set(Shape shape, Color32 fill, Color32 rim)
        {
            _shape = shape;
            _fill = fill;
            _rim = rim;
            raycastTarget = false;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = GetPixelAdjustedRect();
            if (_shape == Shape.Plate)
            {
                // Match the slate's cut paper corners with four hard steps.
                const float step = 4f;
                const float border = 2f;
                SteppedPlate(mesh, rect, step, _rim);
                SteppedPlate(mesh, new Rect(rect.x + border, rect.y + border,
                    rect.width - 2f * border, rect.height - 2f * border), step, _fill);
                return;
            }

            string[] rows = Glyphs[(int)_shape];
            float unit = Mathf.Min(rect.width, rect.height) / (rows.Length + 2f);
            Vector2 start = rect.center + new Vector2(-rows[0].Length * unit / 2f, rows.Length * unit / 2f);
            for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
                if (rows[y][x] == '#')
                    Quad(mesh, start.x + x * unit - .28f * unit, start.y - (y + 1.28f) * unit, unit * 1.56f, unit * 1.56f, _rim);
            for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
                if (rows[y][x] == '#')
                    Quad(mesh, start.x + x * unit, start.y - (y + 1) * unit, unit, unit, _fill);
        }

        static void SteppedPlate(VertexHelper mesh, Rect r, float step, Color32 color)
        {
            Quad(mesh, r.x, r.y + step, r.width, r.height - 2f * step, color);
            Quad(mesh, r.x + step, r.y, r.width - 2f * step, step, color);
            Quad(mesh, r.x + step, r.yMax - step, r.width - 2f * step, step, color);
        }

        static void Quad(VertexHelper mesh, float x, float y, float w, float h, Color32 color)
        {
            if (w <= 0f || h <= 0f) return;
            int i = mesh.currentVertCount;
            mesh.AddVert(new Vector3(x, y), color, Vector2.zero);
            mesh.AddVert(new Vector3(x, y + h), color, Vector2.zero);
            mesh.AddVert(new Vector3(x + w, y + h), color, Vector2.zero);
            mesh.AddVert(new Vector3(x + w, y), color, Vector2.zero);
            mesh.AddTriangle(i, i + 1, i + 2);
            mesh.AddTriangle(i + 2, i + 3, i);
        }
    }
}
