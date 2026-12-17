using System;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ContextStage
{
    // A single off-screen print, not a second camera. Reuse its final pixels in the newspaper stencil.
    internal sealed class BandFinale : IDisposable
    {
        readonly RectTransform _frame, _canvas;
        readonly RawImage _photo;
        readonly Image _flash;
        readonly RenderTexture _film;
        readonly Material _art;
        readonly int _venue;
        readonly bool _quiet, _flags, _reduce;
        readonly float _energy;
        readonly int _last;
        readonly float _poseSeconds;
        readonly Texture2D _reel;
        readonly int _lastCell, _printCell;
        readonly float _fps, _topCrop;
        const float InkSeconds = .13f;
        const float FlashHold = .035f, PrintHold = .08f;
        float FlashRise => _reduce ? .09f : 0f;
        float FlashDecay => _reduce ? .24f : .18f;
        bool _printed, _attached, _fired;

        public float Duration => _poseSeconds + (_flash ? FlashRise + FlashHold + FlashDecay + PrintHold : InkSeconds);
        public float PaperRate => _last == 5 ? 1.55f : _quiet ? 1.17f : 1.07f;

        public static BandFinale TryCreate(ResultPresentation data, RectTransform parent, RectTransform frame)
        {
            if (!parent || !frame || data.venue < 1 ||
                !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGB32)) return null;
            var shader = Resources.Load<Shader>("Show/FrontPage");
            if (!shader || !shader.isSupported) return null;
            var reel = data.success && data.venue <= 5
                ? Resources.Load<Texture2D>("Show/Finales/Show" + data.venue) : null;
            Texture2D[] textures = null;
            if (!reel)
            {
                if (!data.photoBackground) return null;
                textures = LoadBand(data.venue);
                if (textures == null) return null;
            }
            var film = new RenderTexture(reel ? 480 : 640, reel ? 270 : 360, 0, RenderTextureFormat.ARGB32)
            {
                name = "Tour photograph", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            if (!film.Create()) { Object.Destroy(film); return null; }
            return new BandFinale(data, parent, frame, shader, film, textures, reel);
        }

        static Texture2D[] LoadBand(int venue)
        {
            string[] names = { "raccoon", "hedgehog", "skunk", "drumkit", "deck" };
            var textures = new Texture2D[names.Length];
            for (int i=0; i<names.Length; i++)
            {
                if (i == 2 && venue == 1) continue;
                textures[i] = Resources.Load<Texture2D>("Show/finale_" + names[i]);
                if (!textures[i]) return null;
            }
            return textures;
        }

        BandFinale(ResultPresentation data, RectTransform parent, RectTransform frame,
            Shader shader, RenderTexture film, Texture2D[] tex, Texture2D reel)
        {
            _frame = frame;
            _canvas = parent;
            _film = film;
            _venue = data.venue;
            _flags = data.report?.flagWaveWon == true;
            var show = Object.FindFirstObjectByType<StageShowDirector>();
            _reduce = show && show.ReducedFlashes;
            _quiet = !data.isBoss && (data.rankLabel == "C" || data.rankLabel == "D");
            _last = !data.success ? 5 : data.rankLabel == "S" ? 4 : 3;
            _poseSeconds = _last == 5 ? .86f : _last == 4 ? 1.95f : _quiet ? 1.05f : 1.6f;
            _energy = _last == 5 ? 0 : _last == 4 ? 1.45f : _quiet ? .52f : 1f;
            _art = new Material(shader);
            _reel = reel;
            if (reel)
            {
                // Last playback cell, shutter cell, fps, fraction of vertical crop above the photo.
                (_lastCell, _printCell, _fps, _topCrop) = _venue switch
                {
                    1 => (22, 22, 15f, 0f),
                    2 => (27, 19, 18f, .61f), // Lift, strike on 18, photograph the first full burst on 19.
                    3 => (12, 12, 15f, .10f), // Straight to the strings; hold at contact.
                    4 => (22, 22, 17f, .46f),
                    _ => (0, 0, 1f, 0f)    // Temporary stadium key art.
                };
                _poseSeconds = _venue == 5 ? 1.65f : _lastCell / _fps + .28f;
            }
            else SetBand(data,tex);

            _photo = new GameObject("Band Finale", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage))
                .GetComponent<RawImage>();
            _photo.raycastTarget = false;
            _photo.texture = film;
            _photo.rectTransform.SetParent(parent, false);
            _photo.enabled = false;

            // Cover the canvas, including letterboxing, without baking white into the print.
            if (data.success)
            {
                _flash = new GameObject("Photo Flash", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image))
                    .GetComponent<Image>();
                _flash.enabled = false;
                _flash.raycastTarget = false;
                var rt = _flash.rectTransform;
                rt.SetParent(parent, false);
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
            }
        }

        void SetBand(ResultPresentation data, Texture2D[] tex)
        {
            _art.SetTexture("_Guitar",tex[0]);
            _art.SetTexture("_Drummer",tex[1]);
            if (tex[2]) _art.SetTexture("_Bass",tex[2]);
            _art.SetTexture("_Kit",tex[3]);
            _art.SetTexture("_Deck",tex[4]);
            SetStage(data.photoBackground);
        }

        Texture _wall;
        void SetStage(Sprite sprite)
        {
            _wall = sprite.texture;
            // Width, height and origin in the existing stage plate (top left).
            Vector4 crop = new(1,1,0,0);
            Vector4 key = new(1,.64f,.24f,1);
            Vector4 fill = new(.54f,.69f,1,1);
            Vector4 wall = new(.64f,.68f,.88f,1);
            switch (_venue)
            {
                case 1: crop = new(.86f,.86f,.022f,0); break;
                case 2: wall = new(.51f,.38f,.59f,1); fill = new(1,.17f,.44f,1); break;
                case 3: wall = new(1,.82f,.88f,1); fill = new(.83f,.21f,.39f,1); break;
                case 4: key = new(.78f,.85f,1,1); wall = new(.64f,.61f,.74f,1); break;
                case 5:
                    crop = new(.75f,.75f,.125f,0);
                    wall = new(.41f,.42f,.72f,1);
                    if (_last==5) key = new(.13f,.31f,.45f,1);
                    else fill = new(1,.91f,.65f,1);
                    break;
            }
            _art.SetVector("_Crop",crop);
            _art.SetVector("_Wall",wall);
            _art.SetVector("_Key",key);
            _art.SetVector("_Fill",fill);
        }

        int Pose(float t)
        {
            if (_last == 5) return t < .26f ? 0 : 5;
            if (t < .16f) return 0;
            if (t < .43f) return 1;
            if (!_quiet && t < .81f) return 2;
            return _last;
        }

        public void Expose(float seconds)
        {
            if (_printed) return;
            float t = Mathf.Min(seconds,_poseSeconds);
            float shutter = seconds - _poseSeconds;
            _printed = seconds >= Duration;
            float ink = _printed ? 1f : Mathf.Clamp01(shutter / InkSeconds);
            if (_flash && shutter >= 0)
            {
                // Keep the last colour pose through the soft lead-in. Cut only under white.
                float age = shutter - FlashRise;
                float alpha;
                if (age < 0f)
                {
                    ink = 0f;
                    alpha = Mathf.SmoothStep(0, 1, shutter / FlashRise);
                }
                else
                {
                    ink = 1f;
                    // Always expose one white frame, except when Finish jumps to the print.
                    float tail = _fired ? Mathf.Clamp01((age - FlashHold) / FlashDecay) : 0f;
                    _fired = true;
                    alpha = _printed ? 0f : (1f-tail)*(1f-tail);
                }
                _flash.color = new Color(1, 1, 1, alpha);
                _flash.enabled = alpha > 0;
            }
            float fade = Mathf.SmoothStep(0,1,t/.24f);
            float zoom = _reduce ? 1 : Mathf.SmoothStep(1f,1.035f,t/1.15f);
            if (_reel)
            {
                int cell = ink >= .45f ? _printCell : Mathf.Min(_lastCell, Mathf.FloorToInt(t * _fps));
                int cols = _reel.width / 480, rows = _reel.height / 270;
                _art.SetVector("_ReelUV", new Vector4(1f/cols,1f/rows,
                    (cell%cols)/(float)cols, (rows-1-cell/cols)/(float)rows));
                _art.SetVector("_Wash",new Vector4(0,0,_venue == 5 && ink < .45f ? zoom : 1,0));
            }
            else
            {
                float a = Mathf.Clamp01(t*4);
                float b = Mathf.Clamp01((t-.12f)*4);
                if (_last==5) { a*=.25f; b*=.27f; }
                _art.SetVector("_Pose",new Vector4(Pose(t-.09f),Pose(t),Pose(t-.18f),_venue));
                _art.SetVector("_Wash",new Vector4(a,b,zoom,0));
            }
            _art.SetVector("_Cue",new Vector4(t,_energy,_flags ? 1 : 0,_reel && _venue == 3 ? ink * .32f : ink));
            var previous = RenderTexture.active;
            try { Graphics.Blit(_reel ? _reel : _wall,_film,_art); }
            finally { RenderTexture.active = previous; }
            _photo.color = new Color(1,1,1,fade);
            _photo.enabled = true;
            Place(0f);
        }

        // Shrink the aperture rather than squashing the picture. Follow even a tilted/scaled paper.
        public void Place(float progress)
        {
            if (_attached) return;
            float u = Mathf.SmoothStep(0,1,progress);
            var rt = _photo.rectTransform;
            var size = _canvas.rect.size; // Canvas units, not screen pixels.
            // Letterbox the reel; an integral display scale keeps the pixel grid even.
            float fit = Mathf.Min(size.x / _film.width, size.y / _film.height);
            float pixels = fit * _canvas.GetComponentInParent<Canvas>().rootCanvas.scaleFactor;
            float scale = Mathf.Min(3f, Mathf.Floor(pixels * .82f));
            float start = fit * (_film.width / 640f) * (scale >= 1f ? scale / pixels : .82f);
            var dst = _canvas.InverseTransformPoint(_frame.TransformPoint(_frame.rect.center));
            var w = _canvas.InverseTransformVector(_frame.TransformVector(Vector3.right*_frame.rect.width)).magnitude;
            var h = _canvas.InverseTransformVector(_frame.TransformVector(Vector3.up*_frame.rect.height)).magnitude;
            float aperture = Mathf.Lerp(1, h*640/Mathf.Max(1,w*360),u);
            rt.localPosition = Vector3.Lerp(_canvas.rect.center,dst,u);
            rt.localRotation = Quaternion.Slerp(Quaternion.identity,Quaternion.Inverse(_canvas.rotation)*_frame.rotation,u);
            rt.sizeDelta = new Vector2(640,360*aperture)*Mathf.Lerp(start,w/640,u);
            _photo.uvRect = new Rect(0,(1-aperture)*(_reel ? 1f-_topCrop : .5f),1,aperture);
            if (progress < 1f) return;
            _attached = true;
            rt.SetParent(_frame,false);
            rt.SetAsFirstSibling();
            rt.anchoredPosition = Vector2.zero;
            rt.localRotation = Quaternion.identity;
            rt.localScale = Vector3.one;
            rt.sizeDelta = _frame.rect.size;
        }

        public void Finish()
        {
            Expose(Duration);
            Place(1);
        }

        public void Dispose()
        {
            if (_flash) { _flash.enabled=false; Object.Destroy(_flash.gameObject); }
            if (_photo) { _photo.enabled=false; _photo.texture=null; Object.Destroy(_photo.gameObject); }
            if (_film) { _film.Release(); Object.Destroy(_film); }
            if (_art) Object.Destroy(_art);
        }
    }
}
