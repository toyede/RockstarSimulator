using System;
using GameJamKit;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;
using Object = UnityEngine.Object;

namespace ContextStage
{
    // Per-panel transient effects. The existing portrait/box order and click targets stay intact.
    internal sealed class DialogueStage : IDisposable
    {
        public DialogueArt Art { get; } = new DialogueArt();
        const float Fade = .18f;
        readonly Image left, right, insert;
        ArchivePlayer phone;
        TourBillboard billboard;
        bool shutter, otherAd;
        readonly Bubble[] bubbles = new Bubble[2];
        readonly Image[] motes = new Image[6];
        readonly Image[] smoke = new Image[4];

        Image actor;
        Vector3 scale;
        Quaternion rotation;
        Vector2 position;
        float age;
        string motion, prop;
        AudioClip staticNoise;
        bool smoking;
        float smokeTime;
        Vector2 origin;
        int slot;
        string previousEmote;
        string previousSpeaker;
        Vector2 anchor;

        sealed class Bubble
        {
            public Image Image;
            public DialogueArt.Clip Clip;
            public float Time;
            public float FadeStart;
        }

        public DialogueStage(Image left, Image right)
        {
            this.left = left;
            this.right = right;
            insert = Create("Dialogue insert");
            for (int i = 0; i < smoke.Length; i++)
            {
                smoke[i] = Create("Smoke");
                smoke[i].sprite = Art.Get("Smoke");
            }
            for (int i = 0; i < motes.Length; i++) motes[i] = Create("Accent");
            for (int i = 0; i < bubbles.Length; i++) bubbles[i] = new Bubble { Image = Create("Emote") };
        }

        Image Create(string label)
        {
            var image = new GameObject(label, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image))
                .GetComponent<Image>();
            var rt = image.rectTransform;
            rt.SetParent(right.transform.parent, false);
            rt.SetSiblingIndex(Math.Max(left.transform.GetSiblingIndex(), right.transform.GetSiblingIndex()) + 1);
            image.raycastTarget = false;
            image.preserveAspect = true;
            image.enabled = false;
            return image;
        }

        static void Place(Image image, Vector2 at, float size, float alpha = 1f)
        {
            var rt = image.rectTransform;
            rt.localPosition = new Vector3(Mathf.Round(at.x), Mathf.Round(at.y), 0);
            rt.sizeDelta = Vector2.one * size;
            image.color = new Color(1, 1, 1, alpha);
            image.enabled = image.sprite != null && alpha > 0;
        }

        void Restore()
        {
            if (actor == null) return;
            var rt = actor.rectTransform;
            rt.localScale = scale;
            rt.localRotation = rotation;
            rt.anchoredPosition = position;
            actor.color = Color.white;
            actor = null;
        }

        public void Leave()
        {
            Restore();
            foreach (var bubble in bubbles)
                bubble.FadeStart = Mathf.Min(bubble.Time, bubble.FadeStart);
            foreach (var image in motes) image.enabled = false;
            insert.enabled = false;
            phone?.Hide();
            if (billboard != null) billboard.Root.gameObject.SetActive(false);
            prop = null;
        }

        public void Clear()
        {
            Leave();
            previousEmote = previousSpeaker = null;
            smoking = false;
            smokeTime = 0;
            foreach (var puff in smoke) puff.enabled = false;
            foreach (var bubble in bubbles)
            {
                bubble.Clip = null;
                bubble.Image.enabled = false;
            }
        }

        public void Enter(DialogueBeat beat)
        {
            age = 0;
            var line = beat.Line;
            bool isLeft = line.side == DialogueSpeakerSide.Left;
            // The right slot can keep listening while the raccoon talks.
            if (!right.enabled || !isLeft)
            {
                smoking = right.enabled && line.speakerId == "skunk";
                if (!smoking) smokeTime = 0;
            }
            actor = isLeft ? left : right;
            if (line.speakerId.Length == 0 || !actor.enabled) actor = null;
            motion = beat.Motion;
            prop = beat.Insert;
            if (TourBillboard.IsFinale(beat.Id))
            {
                billboard ??= new TourBillboard(insert.transform.parent);
                billboard.Root.SetSiblingIndex(insert.transform.GetSiblingIndex());
                billboard.Root.gameObject.SetActive(true);
                otherAd = beat.Id == "ALLS-06";
                billboard.Show(!otherAd, otherAd);
                shutter = beat.Id == "ALLS-15";
            }
            if (actor != null)
            {
                var rt = actor.rectTransform;
                scale = rt.localScale;
                position = rt.anchoredPosition;
                rotation = rt.localRotation;
                // Anchor to the visible image, not the padded full-height UI rectangle.
                float ratio = actor.sprite.rect.width / actor.sprite.rect.height;
                float h = Mathf.Min(rt.rect.height, rt.rect.width / ratio);
                Vector2 point = line.speakerId switch
                {
                    "raccoon" => new Vector2(.213f, .36f),
                    "hedgehog" => new Vector2(-.201f, .366f),
                    "skunk" => new Vector2(-.253f, .35f),
                    _ => new Vector2(-.24f, .36f)
                };
                if (beat.Emote == "Sweat") point.y -= .039f;
                if (beat.Face == "Raccoon_Startled" || beat.Face == "Skunk_Rage") point.y += .021f;
                anchor = rt.rect.center + point * h;
                origin = ActorAnchor();
            }
            else origin = Midpoint();
            if (prop.Length > 0)
            {
                if (prop is "phone" or "phoneStill")
                    phone ??= new ArchivePlayer(insert.rectTransform);
                else insert.sprite = Art.Insert(prop);
                if (prop == "tv") PlayStatic();
            }
            // On a rapid advance, a fading mark must never point at the next speaker.
            bool repeated = previousSpeaker == line.speakerId && previousEmote == beat.Emote;
            previousEmote = beat.Emote;
            previousSpeaker = line.speakerId;
            foreach (var old in bubbles)
            {
                old.Clip = null;
                old.Image.enabled = false;
            }
            var clip = repeated ? null : Art.Animation(beat.Emote);
            if (clip != null && actor != null)
            {
                Bubble b = bubbles[slot];
                slot = 1 - slot;
                b.Time = 0;
                b.FadeStart = clip.Duration;
                b.Clip = clip;
                b.Image.rectTransform.localScale = new Vector3(!isLeft && beat.Emote == "Attention" ? -1 : 1, 1, 1);
                b.Image.sprite = clip.At(0);
                Place(b.Image, origin, 120);
            }
            var particle = repeated && beat.Emote.Length > 0 ? null : Art.Get(beat.Burst);
            foreach (var image in motes) image.sprite = particle;
            Tick(0);
        }

        Vector2 Midpoint()
        {
            return (Vector2)(left.rectTransform.localPosition + right.rectTransform.localPosition) * .5f +
                Vector2.up * (right.rectTransform.rect.height * .28f);
        }

        internal static float Opacity(float elapsed, float fadeAt) =>
            1f - Mathf.SmoothStep(0, 1, (elapsed - fadeAt) / Fade);

        Vector2 ActorAnchor()
        {
            var rt = actor.rectTransform;
            return rt.localPosition + rt.localRotation * Vector3.Scale(anchor, rt.localScale);
        }

        public void Tick(float dt)
        {
            age += dt;
            if (actor != null && age - dt <= .32f)
            {
                MovePortrait();
                origin = ActorAnchor();
            }
            foreach (var b in bubbles)
            {
                if (b.Clip == null) continue;
                b.Time += dt;
                float a = Opacity(b.Time, b.FadeStart);
                if (a <= 0)
                {
                    b.Image.enabled = false;
                    b.Clip = null;
                    continue;
                }
                b.Image.sprite = b.Clip.At(b.Time);
                Place(b.Image, origin, 120, a);
            }
            if (billboard != null && billboard.Root.gameObject.activeSelf)
            {
                if (otherAd && age >= .08f) billboard.Show(false, false);
                billboard.Tick(age);
                billboard.Root.localPosition = Midpoint();
                billboard.Root.localScale = Vector3.one * (2f + .2f*Mathf.SmoothStep(0,1,age/.45f));
                if (shutter && age < .18f)
                {
                    insert.sprite = null;
                    Place(insert, Midpoint(), 820, 1f - age/.18f);
                    insert.rectTransform.sizeDelta = new Vector2(820,320);
                    insert.enabled = true;
                }
                else insert.enabled = false;
            }
            else if (!string.IsNullOrEmpty(prop)) AnimateInsert();
            if (motes[0].sprite != null && prop != null && age - dt <= .7f) Burst();
            if (smoking) smokeTime += dt;
            for (int i = 0; i < smoke.Length; i++)
            {
                float t = (smokeTime - i * .39f) / 1.56f;
                if (!smoking || t < 0)
                {
                    smoke[i].enabled = false;
                    continue;
                }
                t -= Mathf.Floor(t);
                var rt = right.rectTransform;
                // Lit tip on the original 1024x1536 sheet: (254, 363).
                float height = Mathf.Min(rt.rect.height, rt.rect.width * 1.5f);
                Vector2 tip = rt.localRotation * Vector3.Scale(new Vector3(-.168f, .264f) * height, rt.localScale);
                var drift = new Vector2(-t * 30 + Mathf.Sin(t * 8) * 8, t * 108);
                Place(smoke[i], (Vector2)rt.localPosition + tip + drift, 13 + t * 28,
                    Mathf.Sin(t * Mathf.PI) * .38f * (right == actor ? 1 : .55f));
            }
        }

        void MovePortrait()
        {
            float t = Mathf.Clamp01(age / .32f);
            float pulse = Mathf.Sin(t * Mathf.PI);
            var rt = actor.rectTransform;
            float x = 0, y = 0, angle = 0, grow = 0;
            switch (motion)
            {
                case "pop":
                    grow = .078f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t * 1.4f));
                    y = 19 * pulse;
                    if (age < .09f) actor.color = new Color(1, 1, 1, 1 - .34f * Mathf.Sin(age * Mathf.PI / .09f));
                    else actor.color = Color.white;
                    break;
                case "nod": y = -10 * pulse; break;
                case "tilt": angle = (actor == left ? -4 : 4) * pulse; break;
                case "tremble": x = Mathf.Sin(6 * Mathf.PI * t) * 11 * (1 - t); break;
                case "lean": x = (actor == left ? 17 : -17) * pulse; break;
                case "dip": y = -16 * pulse; grow = -.022f * pulse; break;
            }
            rt.anchoredPosition = position + new Vector2(x, y);
            rt.localScale = scale * (1 + grow);
            rt.localRotation = rotation * Quaternion.Euler(0, 0, angle);
        }

        void Burst()
        {
            for (int i = 0; i < motes.Length; i++)
            {
                float t = Mathf.Clamp01((age - .026f * i) / .53f);
                float angle = (i * 60 + 8) * Mathf.Deg2Rad;
                Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (42 + 78 * t);
                offset.y += t * (28 - 42 * t);
                Place(motes[i], origin + offset, 23 - t * 8, t >= 1 ? 0 : Mathf.Sin(t * Mathf.PI));
            }
        }

        void AnimateInsert()
        {
            string frame = prop;
            switch (prop)
            {
                case "tv":
                    if (age < .23f) frame = (int)(age * 24) % 2 == 0 ? "noiseA" : "noiseB";
                    break;
                case "phone":
                case "phoneStill":
                    if (phone.Show(age, prop == "phoneStill")) return;
                    break;
                case "bass": if (age > .31f) frame = "rest"; break;
            }

            insert.sprite = Art.Insert(frame);
            if (insert.sprite == null) return;
            var size = insert.sprite.rect.size;
            float w = Mathf.Min(860f, Mathf.Min(size.x * 2.55f, 442f * size.x / size.y));
            float t = Mathf.SmoothStep(0, 1, age / .14f);
            float jump = prop == "amp" || prop == "bass" ? Mathf.Sin(age * 84) * Mathf.Max(0, 1 - age * 4) * 8 : 0;
            Place(insert, Midpoint() + new Vector2(jump, -18 * (1 - t)), w * (.94f + .06f * t), t);
        }

        // Shares the normal insert's layer, but the still is a stopped player, not a second drawing.
        sealed class ArchivePlayer
        {
            readonly Sprite[] frames = new Sprite[4];
            readonly RectTransform host, box, shell, fill, thumb;
            readonly Image screen, state;
            readonly CanvasGroup fade;
            readonly Sprite play, pause;

            public ArchivePlayer(RectTransform anchor)
            {
                for (int i = 0; i < frames.Length; i++)
                {
                    frames[i] = Resources.Load<Sprite>("Show/Night/Archive" + i);
                    if (!frames[i]) return; // Original insert remains the fallback in stripped content.
                }
                host = (RectTransform)anchor.parent;
                box = host.Find("DialogueBox") as RectTransform;
                shell = RoadKit.Add(host,"O12",1056,602,0,0,8).rectTransform;
                shell.name = "ArchivePhone";
                shell.SetSiblingIndex(anchor.GetSiblingIndex());
                fade = shell.gameObject.AddComponent<CanvasGroup>();
                fade.interactable = fade.blocksRaycasts = false;
                var speaker = RoadKit.Add(shell,"O06",95,12,-506,0,1);
                speaker.rectTransform.localRotation = Quaternion.Euler(0,0,90);
                RoadKit.Add(shell,"M031",24,24,501);

                screen = new GameObject("ArchiveFootage", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                screen.transform.SetParent(shell, false);
                RoadKit.Place(screen,0,10,960,540);
                screen.preserveAspect = true;
                screen.raycastTarget = false;
                play = RoadKit.Art("play");
                pause = RoadKit.Art("pause");
                state = RoadKit.Add(shell,"play",20,20,-466,-272);
                state.name = "ArchiveState";
                var rail = RoadKit.Add(shell,"O03",906,5,25,-272);
                rail.color = new Color32(114,107,143,255);
                fill = RoadKit.Add(rail.transform,"O03",906,5).rectTransform;
                fill.anchorMin = fill.anchorMax = fill.pivot = new Vector2(0,.5f);
                thumb = RoadKit.Add(rail.transform,"M030",18,18).rectTransform;
                thumb.anchorMin = thumb.anchorMax = fill.pivot;
            }

            public void Hide()
            {
                if (shell) shell.gameObject.SetActive(false);
            }

            public bool Show(float time, bool still)
            {
                if (!shell) return false;
                shell.gameObject.SetActive(true);
                float t = Mathf.SmoothStep(0,1,time/.14f);
                fade.alpha = t;
                // Center above the real dialogue box even on a wider-than-16:9 canvas.
                float bottom = (box ? box.localPosition.y + box.rect.yMax : host.rect.yMin + 390) + 28;
                float top = host.rect.yMax - 28;
                float fit = Mathf.Min(1f, Mathf.Min((host.rect.width-56)/1056, (top-bottom)/602));
                shell.localScale = Vector3.one * Mathf.Max(.01f,fit);
                shell.localPosition = new Vector3(0, Mathf.Round((top+bottom)*.5f-12*(1-t)),0);
                int frame = still ? 2 : (int)(time * 5f) % frames.Length;
                screen.sprite = frames[frame];
                state.sprite = still ? pause : play;
                float progress = still ? .69f : Mathf.Repeat(.21f+time/12f,1f);
                float x = Mathf.Round(progress*453f)*2;
                fill.sizeDelta = new Vector2(x,5);
                thumb.anchoredPosition = new Vector2(x,0);
                return true;
            }
        }

        void PlayStatic()
        {
            // Short, deterministic receiver crackle, routed through the game's SFX bus.
            if (staticNoise == null)
            {
                var samples = new float[9600];
                var random = new System.Random(401);
                float last = 0;
                for (int i = 0; i < samples.Length; i++)
                {
                    float t = i / (float)samples.Length;
                    float value = (float)random.NextDouble() - .5f;
                    samples[i] = (value - last) * Mathf.Min(1, t * 40) * (1 - t) *
                        (t > .38f && t < .56f ? .08f : .52f);
                    last = value;
                }
                staticNoise = AudioClip.Create("Receiver", samples.Length, 1, 44100, false);
                staticNoise.SetData(samples, 0);
            }
            Sound.PlayClip(staticNoise, .28f);
        }

        public void Dispose()
        {
            if (staticNoise != null) Object.Destroy(staticNoise);
            Art.Dispose();
        }
    }
}
