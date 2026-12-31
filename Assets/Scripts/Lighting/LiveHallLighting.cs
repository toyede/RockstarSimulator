using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ContextStage
{
    // One instance per venue visit. The animator owns playback; even a frame
    // changed outside Update (one-shot or pause) selects its own normal field.
    internal sealed class LiveHallLighting : System.IDisposable
    {
        static readonly int Surface = Shader.PropertyToID("_Surface");
        static readonly int Cell = Shader.PropertyToID("_Cell");
        static readonly int Layer = Shader.PropertyToID("_Layer");
        static readonly int Beat = Shader.PropertyToID("_Beat");
        static readonly int Cue = Shader.PropertyToID("_HallCue");
        readonly StageLightController lights;
        readonly Dictionary<Texture2D, Vector4> cells = new();
        readonly Dictionary<SpriteRenderer, (Material previous, Material lit)> band = new();
        readonly LiveHallSurfaces data;
        static readonly int Effects = Shader.PropertyToID("_VenueFx");
        readonly int stage;
        readonly Shader world;
        readonly List<(SpriteRenderer target, Material previous, Material lit)> props = new();
        readonly List<Texture2D> owned = new();
        readonly RivalStagePlaceholder rival;
        bool duoBound;
        float wet, accent;
        bool highCombo;
        float chaseAge = 2;

        public static LiveHallLighting TryCreate(int stage, Shader shader, StageSet set)
        {
            var data = Resources.Load<LiveHallSurfaces>("Lighting/LiveHallSurfaces");
            if (!data || !data.lightingShader || !data.lightingShader.isSupported ||
                !data.band || !data.equipment || data.frames == null) return null;
            return new LiveHallLighting(data, stage, shader, set);
        }

        LiveHallLighting(LiveHallSurfaces surfaces, int venue, Shader shader, StageSet set)
        {
            data = surfaces;
            stage = venue;
            world = shader;
            if (stage == 5)
                rival = Object.FindFirstObjectByType<RivalStagePlaceholder>(FindObjectsInactive.Include);
            if (set)
            {
                foreach (var sr in set.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    switch (stage, sr.name)
                    {
                        case (1, "ST01_FG_AmpLeft"): Bind(sr, "A1", 1); break;
                        case (1, "ST01_FG_GuitarCaseRight"): Bind(sr, "C1", 1); break;
                        case (3, "stage4_stage_overlay_v2"): Bind(sr, "F3", 1); break;
                        case (4, "BroadcastFloorOverlay"): Bind(sr, "G4", 1); break;
                        case (5, "LUX_Truss"): Bind(sr, "G5", 2); break;
                        case (5, "BossSpeaker_Left"): Bind(sr, "S5", 3); break;
                        case (5, "BossSpeaker_Right"): Bind(sr, "R5", 3); break;
                    }
                }
            }
            lights = Object.FindFirstObjectByType<StageLightController>();
            foreach (var frame in data.frames)
                if (frame.source) cells[frame.source] = frame.scaleOffset;

            foreach (var player in Object.FindObjectsByType<SpriteSheetAnimator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!player.TryGetComponent<RaccoonAnimator>(out _) &&
                    !player.TryGetComponent<CompanionPerformanceAnimator>(out _)) continue;
                if (!player.TryGetComponent<SpriteRenderer>(out var target)) continue;
                var material = Create("Band / " + player.name, 2, data.band);
                band.Add(target, (target.sharedMaterial, material));
                target.RegisterSpriteChangeCallback(OnFrame);
                OnFrame(target);
            }
        }

        Texture2D Load(string key)
        {
            var map = Resources.Load<Texture2D>("Lighting/Venues/" + key);
            if (map) owned.Add(map);
            return map;
        }

        void Bind(SpriteRenderer target, string key, int layer)
        {
            var mat = Mapped(key, layer);
            props.Add((target, target.sharedMaterial, mat));
            target.sharedMaterial = mat;
        }

        Material Mapped(string key, int layer)
        {
            var mat = new Material(world) { name = "Venue / " + key };
            mat.SetFloat("_Venue", stage);
            mat.SetFloat(Layer, layer);
            var map = Load(key);
            if (map)
            {
                mat.SetTexture(Surface, map);
                mat.SetFloat("_Mapped", 1);
            }
            return mat;
        }

        public Material CreateVenue(bool gear)
        {
            if (stage == 2)
                return gear ? Create("Venue / gear", 1, data.equipment)
                            : Create("Venue / stage_02", 0, Load("V2"));
            // The festival torches use layer 4 so only their tips sway.
            return Mapped((gear ? "G" : "V") + stage, gear ? (stage == 3 ? 4 : 1) : 0);
        }

        Material Create(string name, float layer, Texture2D maps)
        {
            var mat = new Material(data.lightingShader) { name = name };
            mat.SetFloat(Layer, layer);
            mat.SetFloat("_Venue", stage);
            mat.SetFloat("_Mapped", maps ? 1 : 0);
            if (maps)
            {
                mat.SetTexture(Surface, maps);
                // Unity's 2D batcher does not support automatic _TexelSize properties.
                mat.SetVector("_SurfaceInset", new Vector4(.5f / maps.width, .5f / maps.height, 0, 0));
            }
            return mat;
        }

        void OnFrame(SpriteRenderer target)
        {
            if (!target || !band.TryGetValue(target, out var pair)) return;
            var sprite = target.sprite;
            if (sprite && sprite.texture && cells.TryGetValue(sprite.texture, out var transform))
            {
                pair.lit.SetVector(Cell, transform);
                if (target.sharedMaterial != pair.lit) target.sharedMaterial = pair.lit;
            }
            else if (target.sharedMaterial == pair.lit) target.sharedMaterial = pair.previous;
        }

        public void Tick(Vector4 beat, Material backdrop, Material equipment, StageShowDirector show, float dt)
        {
            if (!duoBound && rival && rival.DuoRenderer)
            {
                Bind(rival.DuoRenderer, "B5", 2);
                duoBound = true;
            }
            string active = show ? show.ActiveVenueEvent : null;
            wet = Mathf.MoveTowards(wet, active == "festival_rain_shower" ? 1 : 0, dt * 1.6f);
            bool mark = active is "festival_flag_wave" or "arena_big_screen";
            accent = Mathf.MoveTowards(accent, mark ? 1 : 0, dt * 4);
            float age = show ? show.DropAge : -1;
            float hit = age < 0 ? 0 : Mathf.Clamp01(1 - age / 1.6f);
            if (stage == 2)
            {
                // A single rear-light chase on entry, not on each combo tick.
                bool high = ComboSystem.HasInstance && ComboSystem.Instance.CurrentMultiplier >= 4;
                if (high && !highCombo && !TutorialFlow.IsRunning && StageEventRule.ActiveReadingSeconds <= 0)
                    chaseAge = 0;
                highCombo = high;
                chaseAge = Mathf.Min(2, chaseAge + dt);
                beat.w = Mathf.Clamp01(chaseAge / (show && show.ReducedFlashes ? 1.45f : .85f));
            }
            var fx = new Vector4(wet, accent, lights ? lights.BlackoutBlend : 0, hit);
            // Match the display-space palette used by the sprite shading. This is
            // a vector, not a Color property: don't linearize the hint twice.
            Color color = lights ? lights.HintColor : Color.white;
            Vector4 cue = new Vector4(color.r, color.g, color.b, lights ? (float)lights.CurrentStage : 0);
            void Apply(Material mat)
            {
                mat.SetVector(Cue, cue);
                mat.SetVector(Effects, fx);
                mat.SetVector(Beat, beat);
            }
            Apply(backdrop);
            if (equipment) Apply(equipment);
            foreach (var prop in props) Apply(prop.lit);
            foreach (var pair in band.Values) Apply(pair.lit);
        }

        public void Dispose()
        {
            foreach (var item in band)
            {
                var target = item.Key;
                var pair = item.Value;
                if (target)
                {
                    target.UnregisterSpriteChangeCallback(OnFrame);
                    if (target.sharedMaterial == pair.lit) target.sharedMaterial = pair.previous;
                }
                Object.Destroy(pair.lit);
            }
            band.Clear();
            foreach (var p in props)
            {
                if (p.target && p.target.sharedMaterial == p.lit) p.target.sharedMaterial = p.previous;
                Object.Destroy(p.lit);
            }
            props.Clear();
            // The per-visit maps live in a private Resources folder. Never unload
            // the shared animation atlas, live hall gear or the original sprites.
            foreach (var map in owned) if (map) Resources.UnloadAsset(map);
            owned.Clear();
        }
    }
}
