using UnityEngine;

namespace Kiy
{
    /// <summary>Table sounds, synthesised at start-up so the build carries no audio files yet.</summary>
    public sealed class Sfx
    {
        const int Rate = 44100;
        readonly AudioSource _source;
        readonly AudioClip _click, _cushion, _pocket, _cue;

        public Sfx(GameObject host)
        {
            _source = host.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _click = Make("click", 0.045f, (t, n) =>
                (Mathf.Sin(t * 2 * Mathf.PI * 2350) * 0.55f + Mathf.Sin(t * 2 * Mathf.PI * 4100) * 0.3f + n * 0.25f) * Mathf.Exp(-t * 150));
            _cue = Make("cue", 0.06f, (t, n) =>
                (Mathf.Sin(t * 2 * Mathf.PI * 820) * 0.6f + Mathf.Sin(t * 2 * Mathf.PI * 1650) * 0.25f + n * 0.2f) * Mathf.Exp(-t * 95));
            _cushion = Make("cushion", 0.11f, (t, n) =>
                (Mathf.Sin(t * 2 * Mathf.PI * 150) * 0.8f + Mathf.Sin(t * 2 * Mathf.PI * 310) * 0.25f + n * 0.08f) * Mathf.Exp(-t * 48));
            _pocket = Make("pocket", 0.5f, (t, n) =>
            {
                float rumble = Mathf.Sin(t * 2 * Mathf.PI * 95) * Mathf.Exp(-t * 9) * 0.55f;
                float knocks = 0f;
                foreach (float at in new[] { 0.0f, 0.09f, 0.2f, 0.29f })
                    if (t >= at) knocks += Mathf.Sin((t - at) * 2 * Mathf.PI * 480) * Mathf.Exp(-(t - at) * 70) * 0.45f;
                return rumble + knocks + n * 0.05f * Mathf.Exp(-t * 14);
            });
        }

        static AudioClip Make(string name, float seconds, System.Func<float, float, float> wave)
        {
            int count = Mathf.CeilToInt(seconds * Rate);
            var data = new float[count];
            uint seed = 2463534242u;
            for (int i = 0; i < count; i++)
            {
                seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                float noise = (seed & 0xFFFF) / 32768f - 1f;
                data[i] = Mathf.Clamp(wave(i / (float)Rate, noise), -1f, 1f);
            }
            var clip = AudioClip.Create(name, count, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public void BallHit(float speed) { Play(_click, speed / 4.5f, 0.92f + Mathf.Clamp01(speed / 8f) * 0.16f); }
        public void Cushion(float speed) { Play(_cushion, speed / 4f, 1f); }
        public void Pocket(float speed) { Play(_pocket, 0.55f + speed / 6f, 1f); }
        public void CueHit(float power) { Play(_cue, 0.25f + power * 0.75f, 0.95f + power * 0.1f); }

        void Play(AudioClip clip, float volume, float pitch)
        {
            _source.pitch = pitch;
            _source.PlayOneShot(clip, Mathf.Clamp(volume, 0.04f, 1f));
        }
    }
}
