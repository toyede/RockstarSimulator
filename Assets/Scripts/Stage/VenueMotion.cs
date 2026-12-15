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
        static readonly int Beat = Shader.PropertyToID("_Beat");
        float seconds, fever;

        public VenueMotion(string id, SpriteRenderer art, SpriteRenderer equipment)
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
            if (stage == 2) hall = LiveHallLighting.TryCreate();
            surface = hall?.CreateVenue(false) ?? new Material(shader) { name = "Venue / " + id };
            if (hall == null) surface.SetFloat("_Venue", stage);
            art.sharedMaterial = surface;
            if (equipment && (stage == 3 || stage == 2))
            {
                kit = equipment;
                kitSaved = kit.sharedMaterial;
                kitFx = hall?.CreateVenue(true) ?? new Material(shader) { name = "Venue / gear" };
                if (hall == null) kitFx.SetFloat("_Venue", stage + 5);
                kit.sharedMaterial = kitFx;
            }
            if (hall != null) Tick(0);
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
            bool quiet = StageEventRule.ActiveReadingSeconds > 0 || TutorialFlow.IsRunning;
            float pace = quiet ? .12f : 1;
            if (show && show.ReducedFlashes) pace *= .48f;
            fever = Mathf.MoveTowards(fever, !quiet && FeverSystem.HasInstance && FeverSystem.Instance.IsActive ? 1 : 0, 4 * dt);
            seconds += dt * pace * (1 + fever * .28f);
            var beat = new Vector4(seconds, fever, pace, 0);
            surface.SetVector(Beat, beat);
            if (kitFx) kitFx.SetVector(Beat, beat);
            hall?.Tick(beat, surface, kitFx);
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
