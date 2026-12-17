using UnityEngine;

namespace ContextStage
{
    [CreateAssetMenu(menuName = "Tour/Band Reputation Rules")]
    public sealed class BandReputationRules : ScriptableObject
    {
        public int rising = 120, maximum = 360;
        [Range(0,1)] public float bestFraction = .9f;
        public float requestOpportunitySeconds = 1;
        public Vector2 rescueThresholds = new(.25f, .5f);
        [Min(1)] public int confidenceSamples = 5;
        [Header("Choice quality / missions / rank")]
        public Vector3 musicianship = new(50, 40, 10);
        public Vector2 choiceRange = new(.3f, .9f);
        [Header("Requests / positive audience share / rescues")]
        public Vector3 rapport = new(45, 35, 20);
        public Vector2 responseRange = new(.2f, .8f);
        [Header("Fever cards per second / fevers per minute / best combo")]
        public Vector3 presence = new(45, 35, 20);
        public Vector2 burstRange = new(.5f, 3);
        public Vector2 feverRange = new(1, 7);
        public Vector2 comboRange = new(5, 25);

        static BandReputationRules _current;
        public static BandReputationRules Current
        {
            get
            {
                if (!_current) _current = Resources.Load<BandReputationRules>("Show/BandStatus/Rules");
                if (!_current) _current = CreateInstance<BandReputationRules>();
                return _current;
            }
        }

        public int Level(int xp) => xp >= maximum ? 3 : xp >= rising ? 2 : 1;
    }
}
