using GameJamKit;
using UnityEngine;

namespace ContextStage
{
    // Short, non-streaming one shots, sharing the existing SFX volume and mute controls.
    internal static class ShowAudio
    {
        const int Rate = 44100;
        static AudioClip tick, rank, miss, hit;

        public static void Tick(int second)
        {
            if (!tick) tick = Clip("Clock • escapement", .067f, t =>
                Note(t, 1660, 105) + .52f * Note(t, 3110, 185) + .45f * Note(t-.009f, 970, 112));
            Sound.PlayClip(tick, second <= 3 ? .60f : .42f, (second & 1) == 0 ? 1 : .83f);
        }

        public static void Rank(int tier)
        {
            if (!rank) rank = Clip("Rank • amp chime", .52f, t =>
                Bell(t, 587.33f) + Bell(t-.072f, 880) + Bell(t-.144f, 1174.66f));
            Sound.PlayClip(rank, .68f, 1 + .035f * Mathf.Clamp(tier - 1, 0, 4));
        }

        public static void Hit()
        {
            if (!hit) hit = Clip("Bullseye • double bell", .31f, t => Bell(t, 880) + Bell(t-.049f, 1320));
            Sound.PlayClip(hit, .57f);
        }

        public static void Miss(float gain)
        {
            if (!miss) miss = Clip("Miss • tom", .29f, t =>
                Note(t, 168 - 214*t, 14) + .38f * Note(t, 335 - 428*t, 23) + .8f * Note(t, 1024, 122));
            Sound.PlayClip(miss, gain);
        }

        static float Bell(float t, float hz) => Note(t,hz,13) + .33f*Note(t,hz*2.01f,24);
        static float Note(float t, float hz, float decay) => t <= 0 ? 0 :
            Mathf.Min(1, t*1500) * Mathf.Sin(2*Mathf.PI*hz*t) * Mathf.Exp(-t*decay);

        static AudioClip Clip(string name, float length, System.Func<float,float> sample)
        {
            var data = new float[Mathf.CeilToInt(length*Rate)];
            for (int i = 0; i < data.Length; i++)
                data[i] = .42f * sample(i/(float)Rate) * Mathf.Clamp01((data.Length-i-1)/360f);
            AudioClip clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
