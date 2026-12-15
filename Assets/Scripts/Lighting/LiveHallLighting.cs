using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ContextStage
{
    // One instance per live hall visit. The animator owns playback; even a frame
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

        public static LiveHallLighting TryCreate()
        {
            var data = Resources.Load<LiveHallSurfaces>("Lighting/LiveHallSurfaces");
            if (!data || !data.lightingShader || !data.lightingShader.isSupported ||
                !data.band || !data.equipment || data.frames == null) return null;
            return new LiveHallLighting(data);
        }

        LiveHallLighting(LiveHallSurfaces surfaces)
        {
            data = surfaces;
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

        public Material CreateVenue(bool gear) => gear
            ? Create("Venue / gear", 1, data.equipment)
            : Create("Venue / stage_02", 0, null);

        Material Create(string name, float layer, Texture2D maps)
        {
            var mat = new Material(data.lightingShader) { name = name };
            mat.SetFloat(Layer, layer);
            if (maps) mat.SetTexture(Surface, maps);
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

        public void Tick(Vector4 beat, Material backdrop, Material equipment)
        {
            // Match the display-space palette used by the sprite shading. This is
            // a vector, not a Color property: don't linearize the hint twice.
            Color color = lights ? lights.HintColor : Color.white;
            Vector4 cue = new Vector4(color.r, color.g, color.b, lights ? (float)lights.CurrentStage : 0);
            backdrop.SetVector(Cue, cue);
            if (equipment) equipment.SetVector(Cue, cue);
            foreach (var pair in band.Values)
            {
                pair.lit.SetVector(Beat, beat);
                pair.lit.SetVector(Cue, cue);
            }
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
        }
    }
}
