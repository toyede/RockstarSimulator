using GameJamKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ContextStage
{
    // Only the base picture and explicitly registered equipment are displaced. No live audience
    // transform, physics, sorting order or random state is used for the painted crowd.
    internal sealed class VenueMotion : System.IDisposable
    {
        readonly SpriteRenderer backdrop;
        readonly Material saved;
        readonly Material surface;
        readonly SpriteRenderer kit;
        readonly Material kitSaved;
        readonly Material kitFx;
        readonly StageShowDirector show;
        readonly LiveHallLighting hall;
        readonly SpriteRenderer[] crew;
        readonly Sprite[] stride;
        readonly Texture2D strip;
        readonly AlleyWind wind;
        static readonly int Beat = Shader.PropertyToID("_Beat");
        float seconds, fever;

        public VenueMotion(string id, SpriteRenderer art, SpriteRenderer equipment, StageSet set)
        {
            int stage = id switch
            {
                "stage_01" => 1, "stage_02" => 2, "stage_03" => 3, "stage_04" => 4, "stage_05_boss" => 5, _ => 0
            };
            if (!art || !art.sprite || stage == 0) return;
            var shader = Resources.Load<Shader>("Effects/VenueMotion");
            if (!shader || !shader.isSupported) return;
            show = Object.FindFirstObjectByType<StageShowDirector>();
            backdrop = art;
            saved = art.sharedMaterial;
            hall = LiveHallLighting.TryCreate(stage, shader, set);
            surface = hall?.CreateVenue(false) ?? new Material(shader) { name = "Venue / " + id };
            if (hall == null) surface.SetFloat("_Venue", stage);
            art.sharedMaterial = surface;
            if (equipment && (stage == 3 || stage == 2 || (stage == 1 && hall != null)))
            {
                kit = equipment;
                kitSaved = kit.sharedMaterial;
                kitFx = hall?.CreateVenue(true) ?? new Material(shader) { name = "Venue / gear" };
                if (hall == null) kitFx.SetFloat("_Venue", stage + 5);
                kit.sharedMaterial = kitFx;
            }
            if (stage == 1) wind = new AlleyWind(art);
            if (hall != null || wind != null) Tick(0);
            if (stage != 4) return;
            strip = CrewSheet();
            stride = new Sprite[4];
            for (int i = 0; i < stride.Length; i++)
                stride[i] = Sprite.Create(strip, new Rect(i * 19, 0, 19, 30), new Vector2(.5f, 0), 100, 0, SpriteMeshType.FullRect);
            crew = new SpriteRenderer[2];
            for (int i = 0; i < crew.Length; i++)
            {
                var runner = new GameObject("StudioRunner" + i, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                crew[i] = runner;
                runner.transform.SetParent(backdrop.transform, false);
                runner.sortingLayerID = art.sortingLayerID;
                runner.sortingOrder = art.sortingOrder;
                runner.transform.localScale = Vector3.one * (art.sprite.bounds.size.y / 3.25f);
                runner.color = new Color32(235, 212, 213, 255);
            }
            Tick(0);
        }

        public void Tick(float dt)
        {
            if (!surface || !backdrop) return;
            bool reading = StageEventRule.ActiveReadingSeconds > 0;
            bool quiet = reading || TutorialFlow.IsRunning;
            float pace = quiet ? .12f : 1;
            if (show && show.ReducedFlashes) pace *= .48f;
            // The alley rehearsal holds the real fever while the player tries cards.
            bool lit = !reading && FeverSystem.HasInstance && FeverSystem.Instance.IsActive &&
                (!TutorialFlow.IsRunning || (wind != null && FeverSystem.Instance.IsHeld));
            fever = Mathf.MoveTowards(fever, lit ? 1 : 0, 4 * dt);
            seconds += dt * pace * (1 + fever * .28f);
            var beat = new Vector4(seconds, fever, pace, 0);
            if (wind != null && fever > 0)
            {
                // Both lamps and the band's rim use the same gentle pulse. Hold it
                // steady while reading, learning or using the reduced-flash option.
                float pulse = quiet || (show && show.ReducedFlashes) ? 0 : .1f * Mathf.Sin(seconds * 7.5f);
                beat.w = Mathf.SmoothStep(0, 1, fever) * (1 + pulse);
            }
            if (hall != null) hall.Tick(beat, surface, kitFx, show, dt);
            else
            {
                surface.SetVector(Beat, beat);
                if (kitFx) kitFx.SetVector(Beat, beat);
            }
            wind?.Tick(seconds, quiet);
            if (crew == null) return;
            Bounds b = backdrop.sprite.bounds;
            for (int i = 0; i < crew.Length; i++)
            {
                float walk = seconds * (i == 0 ? .096f : .079f) + (i == 0 ? .31f : 1.4f);
                float route = Mathf.PingPong(walk, 1);
                bool waiting = route >= .92f || route <= .08f;
                float u = Mathf.InverseLerp(.08f, .92f, route);
                float x = i == 0 ? Mathf.Lerp(.185f, .48f, u) : Mathf.Lerp(.535f, .865f, u);
                int step = waiting ? 1 : (int)(seconds * 7 + i) % 4;
                var runner = crew[i];
                runner.sprite = stride[step];
                runner.flipX = walk % 2 > 1;
                float foot = (i == 0 ? 149 : 153) - (step % 2 == 0 ? 1 : 0);
                runner.transform.localPosition = new Vector3(b.min.x + b.size.x * x,
                    b.max.y - b.size.y * (foot / 360), -.008f);
            }
        }

        public void Dispose()
        {
            wind?.Dispose();
            hall?.Dispose();
            if (backdrop && backdrop.sharedMaterial == surface) backdrop.sharedMaterial = saved;
            if (kit && kit.sharedMaterial == kitFx) kit.sharedMaterial = kitSaved;
            if (kitFx) Object.Destroy(kitFx);
            if (surface) Object.Destroy(surface);
            if (crew == null) return;
            foreach (var runner in crew)
                if (runner) { runner.enabled = false; Object.Destroy(runner.gameObject); }
            foreach (var cell in stride) Object.Destroy(cell);
            Object.Destroy(strip);
        }

        // One fixed batch behind the audience. The leaves, lamp dust and streaks
        // share the venue clock; changing stages never touches gameplay RNG.
        sealed class AlleyWind : System.IDisposable
        {
            const int Leaves = 11, Dust = 8;
            readonly SpriteRenderer[] sprites = new SpriteRenderer[Leaves + Dust + 3];
            readonly Sprite[] frames = new Sprite[6];
            readonly Texture2D atlas;
            readonly Bounds bounds;

            public AlleyWind(SpriteRenderer art)
            {
                bounds = art.sprite.bounds;
                atlas = new Texture2D(64, 16, TextureFormat.RGBA32, false)
                    {name = "Alley / copper leaves", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp};
                var pixels = new Color32[64 * 16];
                void Ink(int frame, params string[] rows)
                {
                    for (int y = 0; y < rows.Length; y++)
                    for (int x = 0; x < rows[y].Length; x++)
                    {
                        pixels[frame * 10 + x + (12 - y) * 64] = rows[y][x] switch
                        {
                            '+' => new Color32(247, 189, 109, 255),
                            'o' => new Color32(201, 125, 63, 255),
                            '-' => new Color32(123, 65, 48, 255),
                            _ => default
                        };
                    }
                    frames[frame] = Sprite.Create(atlas, new Rect(frame * 10, 5, 10, 8),
                        new Vector2(.5f,.5f), 100, 0, SpriteMeshType.FullRect);
                }
                Ink(0, "", "       ++", "    +++o-", "  +++oo-", " ooo-o--", " ---o--", "--");
                Ink(1, "", "", "      ++", "  oo+++o-", " o+ooo--", "-----");
                Ink(2, "", "", "", "    ----", " -ooo++++", "--");
                Ink(3, "", "  --", "  o---", "  +ooo--", "   ++oo--", "    +---", "        -");
                for (int i = 0; i < 28; i++)
                {
                    int y = i < 6 ? 3 : i < 17 ? 2 : i < 24 ? 1 : 0;
                    if (i != 3 && i != 4) pixels[i + y * 64] = new Color32(159, 177, 201, 255);
                }
                pixels[32] = pixels[33] = new Color32(255, 211, 152, 255);
                atlas.SetPixels32(pixels);
                atlas.Apply(false, true);
                frames[4] = Sprite.Create(atlas, new Rect(0,0,28,4), new Vector2(.5f,.5f), 100, 0, SpriteMeshType.FullRect);
                frames[5] = Sprite.Create(atlas, new Rect(32,0,2,1), new Vector2(.5f,.5f), 100, 0, SpriteMeshType.FullRect);
                for (int i = 0; i < sprites.Length; i++)
                {
                    var sr = new GameObject("Alley breeze " + i, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                    sprites[i] = sr;
                    sr.transform.SetParent(art.transform, false);
                    sr.transform.localScale = Vector3.one * (bounds.size.y / 3.6f);
                    sr.sortingLayerID = art.sortingLayerID;
                    sr.sortingOrder = art.sortingOrder;
                }
            }

            public void Tick(float seconds, bool quiet)
            {
                float t = Mathf.Floor(seconds * 30) / 30;
                float gust = Mathf.Repeat(t / 7 + .17f, 1);
                float push = Mathf.SmoothStep(0, 1, gust * 4);
                // Continuous shared wind phase. A gust adds drift rather than
                // teleporting a leaf when the seven-second period rolls over.
                float windTime = t + 2.1f * (push - gust);
                for (int i = 0; i < sprites.Length; i++)
                {
                    var sr = sprites[i];
                    int cell;
                    float x, y, alpha;
                    if (i < Leaves)
                    {
                        float phase = Mathf.Repeat(windTime / (6 + i % 4) + i * .618f, 1);
                        float stem = i % 3 == 0 ? 140 : i % 3 == 1 ? 454 : 575;
                        float sway = phase * 15 + i * 4;
                        x = stem + (i % 4 - 1.5f) * 20 - (94 + 17 * (i % 5)) * phase + 12 * Mathf.Sin(sway);
                        y = (i % 3 == 1 ? 36 : 65) + (103 + (i % 5) * 19) * phase + 6 * Mathf.Cos(sway);
                        cell = (int)(phase * 26) % 4;
                        alpha = Mathf.Min(1, Mathf.Min(phase * 12, (1 - phase) * 6)) * (i % 2 == 0 ? .76f : .5f);
                        sr.flipX = (i & 1) != 0;
                    }
                    else if (i < Leaves + Dust)
                    {
                        float phase = Mathf.Repeat(windTime / 3 + i * .618f, 1);
                        x = (i % 2 == 0 ? 192 : 504) + 19 - 38 * phase;
                        y = 58 + i % 4 * 8 + Mathf.Sin(t * 1.6f + i) * 6;
                        cell = 5;
                        alpha = Mathf.Sin(phase * Mathf.PI) * .56f;
                    }
                    else
                    {
                        int j = i - Leaves - Dust;
                        float phase = Mathf.Clamp01((gust - .035f * j) * 5);
                        x = (j == 2 ? 225 : 556) - 137 * phase + 12 * j;
                        y = (j == 2 ? 89 : 70) + 9 * j + 19 * phase;
                        cell = 4;
                        alpha = Mathf.Sin(phase * Mathf.PI) * .33f;
                    }
                    sr.enabled = alpha > .01f;
                    if (!sr.enabled) continue;
                    if (sr.sprite != frames[cell]) sr.sprite = frames[cell];
                    sr.color = new Color(1, 1, 1, alpha * (quiet ? .5f : 1));
                    sr.transform.localPosition = new Vector3(bounds.min.x + bounds.size.x * Mathf.Round(x) / 640,
                        bounds.max.y - bounds.size.y * Mathf.Round(y) / 360, -.009f);
                }
            }

            public void Dispose()
            {
                foreach (var sr in sprites) if (sr) { sr.enabled = false; Object.Destroy(sr.gameObject); }
                foreach (var sprite in frames) Object.Destroy(sprite);
                Object.Destroy(atlas);
            }
        }

        // Cap, earpiece, backstage pass and clipboard. The feet share a single registration line.
        static Texture2D CrewSheet()
        {
            string[] body = {
                "   ##     ##","   #D#####D#","   #DDDDDDD#","  #DSDDSSSDD#",
                "  #SSDDDDDDDD###","  #DD###########","  #DD#SS#DDW#",
                "  #DD#GG#DWWW##","   #D#SS#WWWDD#","    ##DDWWWW##",
                "     #######","    #SSDDDS#","   #DSD#DSDD#","   #DSS#DGD# #SS#",
                "   #DD#DDGD##SSS#","   #DD#DDWW#SSS#","   #DD#DDWW#GG#",
                "    #W#DDDD###","    #DDDDDD#","    ########"
            };
            var sheet = new Texture2D(76, 30, TextureFormat.RGBA32, false)
                { name = "Stage crew", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[76 * 30];
            void Dot(int x, int y, char key)
            {
                pixels[y * 76 + x] = key switch
                {
                    '#' => new Color32(23, 17, 35, 255),
                    'D' => new Color32(44, 37, 59, 255),
                    'S' => new Color32(78, 69, 101, 255),
                    'G' => new Color32(228, 133, 72, 255),
                    _ => new Color32(207, 183, 163, 255)
                };
            }
            for (int frame = 0; frame < 4; frame++)
            {
                int start = frame * 19;
                for (int y = 0; y < body.Length; y++)
                    for (int x = 0; x < body[y].Length; x++)
                        if (body[y][x] != ' ') Dot(start+x, 29-y, body[y][x]);
                for (int leg = -1; leg <= 1; leg += 2)
                    for (int y = 0; y < 10; y++)
                    {
                        int step = frame == 0 ? 3 : frame == 2 ? -3 : 0;
                        int x = start + 7 + leg * (1 + Mathf.RoundToInt(step * y / 9f));
                        int lift = frame % 2 == 1 && leg == frame-2 && y > 6 ? 2 : 0;
                        for (int k = -2; k <= (y > 7 ? 3 : 1); k++)
                            Dot(x+k, 9-y+lift, k == -2 || k >= 1 || y == 9 ? '#' : leg > 0 ? 'S' : 'D');
                    }
            }
            sheet.SetPixels32(pixels);
            sheet.Apply(false, true);
            return sheet;
        }
    }
}
