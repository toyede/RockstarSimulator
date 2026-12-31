using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ContextStage
{
    // Lossless PNG payloads: Web and desktop use the same integer pixel rectangles.
    internal sealed class DialogueArt : IDisposable
    {
        internal sealed class Clip
        {
            public readonly Sprite[] Frames;
            public readonly float[] Ends;
            public float Duration => Ends[Ends.Length - 1];

            public Clip(Sprite[] frames, float[] ends)
            {
                Frames = frames;
                Ends = ends;
            }

            public Sprite At(float time)
            {
                for (int i = 0; i < Ends.Length; i++)
                    if (time < Ends[i]) return Frames[i];
                return Frames[Frames.Length - 1];
            }
        }

        readonly Dictionary<string, Texture2D> sheets = new Dictionary<string, Texture2D>();
        readonly Dictionary<string, Sprite> stills = new Dictionary<string, Sprite>();
        readonly Dictionary<string, Clip> clips = new Dictionary<string, Clip>();
        readonly Dictionary<string, int> faces = new Dictionary<string, int>();

        static IEnumerable<string[]> Table(string key, TextAsset table = null)
        {
            if (table == null) table = Resources.Load<TextAsset>(DialogueBeat.Root + key);
            if (table == null) yield break;
            using var reader = new StringReader(table.text);
            while (reader.ReadLine() is string row)
                if (row.Length > 0) yield return row.Split('\t');
        }

        Texture2D Sheet(string name, TextAsset png = null)
        {
            if (sheets.TryGetValue(name, out var tex)) return tex;
            if (png == null) png = Resources.Load<TextAsset>(DialogueBeat.Root + name);
            if (png == null) return null;
            tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(png.bytes, true))
            {
                Object.Destroy(tex);
                return null;
            }
            tex.name = name;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Point;
            sheets.Add(name, tex);
            return tex;
        }

        static Sprite Cut(Texture2D tex, int x, int y, int width, int height)
        {
            return Sprite.Create(tex, new Rect(x, tex.height - y - height, width, height),
                new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
        }

        public DialogueArt()
        {
            foreach (var row in Table("Faces"))
                faces.Add(row[0], int.Parse(row[1]));
            var tex = Sheet("Comic");
            if (tex == null) return;
            foreach (var row in Table("Frames"))
            {
                int start = int.Parse(row[1]);
                if (row.Length == 2)
                {
                    stills.Add(row[0], Cut(tex, start * 16, 288, 16, 16));
                    continue;
                }
                var frames = new Sprite[row.Length - 2];
                var ends = new float[frames.Length];
                float time = 0;
                for (int i = 0; i < frames.Length; i++)
                {
                    int index = start + i;
                    frames[i] = Cut(tex, index % 8 * 48, index / 8 * 48, 48, 48);
                    ends[i] = time += int.Parse(row[i + 2]) * .001f;
                }
                clips.Add(row[0], new Clip(frames, ends));
            }
        }

        public Clip Animation(string id) => clips.TryGetValue(id, out var clip) ? clip : null;

        public Sprite Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (stills.TryGetValue(id, out var sprite)) return sprite;
            if (faces.TryGetValue(id, out int slot))
            {
                var tex = Sheet(id.Substring(0, id.IndexOf('_')));
                if (tex == null) return null;
                return stills[id] = Cut(tex, slot % 4 * 512, slot / 4 * 768, 512, 768);
            }
            return null;
        }

        public Sprite Insert(string id)
        {
            if (!sheets.ContainsKey("Inserts"))
            {
                // Inserts.bytes and Inserts.txt share a Resources key and TextAsset type.
                TextAsset image = null, rects = null;
                foreach (var asset in Resources.LoadAll<TextAsset>(DialogueBeat.Root + "Inserts"))
                {
                    var bytes = asset.GetData<byte>();
                    if (bytes.Length >= 4 && bytes[0] == 0x89 && bytes[1] == 'P' &&
                        bytes[2] == 'N' && bytes[3] == 'G') image = asset;
                    else rects = asset;
                }
                if (image == null || rects == null) return null;
                var tex = Sheet("Inserts", image);
                if (tex == null) return null;
                foreach (var row in Table("Inserts", rects))
                    stills.Add(row[0], Cut(tex, int.Parse(row[1]), int.Parse(row[2]),
                        int.Parse(row[3]), int.Parse(row[4])));
            }
            return Get(id);
        }

        public void Dispose()
        {
            foreach (var clip in clips.Values)
                foreach (var frame in clip.Frames) Object.Destroy(frame);
            foreach (var sprite in stills.Values) Object.Destroy(sprite);
            foreach (var tex in sheets.Values) Object.Destroy(tex);
            clips.Clear();
            stills.Clear();
            sheets.Clear();
        }
    }
}
