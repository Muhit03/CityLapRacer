using UnityEngine;

namespace RacingGame
{
    /// <summary>
    /// All sounds are synthesised in code (no audio files needed): engine loop, rain loop,
    /// countdown beeps, thunder and crash.
    /// </summary>
    public static class SoundFX
    {
        const int Rate = 44100;
        static AudioClip engine, rain, beep, beepGo, thunder, crash;
        static AudioSource source2D;

        public static AudioClip Engine => engine != null ? engine : (engine = MakeEngine());
        public static AudioClip Rain => rain != null ? rain : (rain = MakeRain());
        public static AudioClip Beep => beep != null ? beep : (beep = MakeBeep("Beep", 660f, 0.18f));
        public static AudioClip BeepGo => beepGo != null ? beepGo : (beepGo = MakeBeep("BeepGo", 1320f, 0.5f));
        public static AudioClip Thunder => thunder != null ? thunder : (thunder = MakeThunder());
        public static AudioClip Crash => crash != null ? crash : (crash = MakeCrash());

        public static void Init(GameObject host)
        {
            source2D = host.AddComponent<AudioSource>();
            source2D.playOnAwake = false;
            source2D.spatialBlend = 0f;
        }

        public static void Play2D(AudioClip clip, float volume)
        {
            if (source2D != null && clip != null) source2D.PlayOneShot(clip, volume);
        }

        static AudioClip Create(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip MakeEngine()
        {
            // 1 second loop: integer frequencies => seamless loop
            var d = new float[Rate];
            var rng = new System.Random(1);
            float lp = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float saw1 = 2f * ((t * 55f) % 1f) - 1f;
                float saw2 = 2f * ((t * 110f) % 1f) - 1f;
                float pulse = ((t * 27f) % 1f) < 0.5f ? 1f : -1f;
                float s = 0.5f * saw1 + 0.25f * saw2 + 0.2f * pulse + 0.08f * ((float)rng.NextDouble() * 2f - 1f);
                lp += (s - lp) * 0.18f; // low-pass filter for a smoother rumble
                d[i] = lp * 0.6f;
            }
            return Create("Engine", d);
        }

        static AudioClip MakeRain()
        {
            var d = new float[Rate * 2];
            var rng = new System.Random(2);
            float lp = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float w = (float)rng.NextDouble() * 2f - 1f;
                lp += (w - lp) * 0.35f;
                float drops = rng.NextDouble() < 0.002 ? (float)rng.NextDouble() * 0.6f : 0f;
                d[i] = lp * 0.35f + drops;
            }
            // cross-fade the ends so the loop has no click
            int fade = 2000;
            for (int i = 0; i < fade; i++)
            {
                float a = i / (float)fade;
                d[i] = d[i] * a + d[d.Length - fade + i] * (1f - a);
            }
            return Create("Rain", d);
        }

        static AudioClip MakeBeep(string name, float freq, float seconds)
        {
            var d = new float[(int)(Rate * seconds)];
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Min(1f, t * 200f) * Mathf.Clamp01((seconds - t) * 20f);
                d[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.5f * env;
            }
            return Create(name, d);
        }

        static AudioClip MakeThunder()
        {
            var d = new float[Rate * 3];
            var rng = new System.Random(3);
            float brown = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                brown = Mathf.Clamp(brown + ((float)rng.NextDouble() * 2f - 1f) * 0.08f, -1f, 1f);
                float env = Mathf.Exp(-t * 1.3f) * (1f + 0.5f * Mathf.Sin(t * 9f));
                float crack = t < 0.12f ? ((float)rng.NextDouble() * 2f - 1f) * (0.12f - t) * 6f : 0f;
                d[i] = Mathf.Clamp(brown * env * 0.9f + crack, -1f, 1f);
            }
            return Create("Thunder", d);
        }

        static AudioClip MakeCrash()
        {
            var d = new float[(int)(Rate * 0.35f)];
            var rng = new System.Random(4);
            float lp = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                lp += (((float)rng.NextDouble() * 2f - 1f) - lp) * 0.25f;
                d[i] = lp * Mathf.Exp(-t * 12f) * 0.9f;
            }
            return Create("Crash", d);
        }
    }
}
