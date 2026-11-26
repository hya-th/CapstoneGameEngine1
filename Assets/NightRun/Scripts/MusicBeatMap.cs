using UnityEngine;

namespace NightRun
{
    [CreateAssetMenu(menuName = "Night Run/Music beat map")]
    public class MusicBeatMap : ScriptableObject
    {
        public AudioClip clip;
        public string sourceHash;
        public float bpm;
        public float gridOffset;
        public int phraseOffset;
        public float confidence;
        public float[] beats;
        public float[] strength;
        public float[] energy;
        // Low-frequency attack strength for each beat; empty for older maps.
        public float[] lowStrength;
        // Closest detected low-frequency attack for each beat.
        public float[] lowTimes;
        // Mid-frequency transients approximate keyboard attacks in the full mix.
        public float[] keyOnsets;
        public float[] keyStrength;
        public float[] keyEnergy;
        public float[] onsets;
    }
}
