using GameJamKit;
using UnityEngine;

namespace ContextStage
{
    internal static class AudienceCues
    {
        static AudioClip pull, snap;
        static float lastStamp = -1f;

        public static void Reveal()
        {
            if (!pull) pull = Resources.Load<AudioClip>("Show/Night/HoverPull");
            if (pull && AudioManager.HasInstance) Sound.PlayClip(pull, .68f, 1.08f);
        }

        public static bool Stamp(float pitch)
        {
            if (!snap) snap = Resources.Load<AudioClip>("Show/Night/DiscoverySnap");
            if (!snap || !AudioManager.HasInstance) return false;
            float now = Time.unscaledTime;
            if (now >= lastStamp && now - lastStamp < .08f) return true;
            lastStamp = now;
            Sound.PlayClip(snap, .95f, Mathf.Clamp(pitch, .94f, 1.1f));
            return true;
        }
    }
}
