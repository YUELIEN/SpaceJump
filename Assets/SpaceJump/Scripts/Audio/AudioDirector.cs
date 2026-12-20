using UnityEngine;

namespace SpaceJump.Audio
{
    /// <summary>The two volume knobs. Settings screens write here; every source reads from here.</summary>
    public static class AudioGain
    {
        public static float Music = 0.55f;
        public static float Sfx = 0.9f;
    }

    public enum Sfx { Land, Success, Fail, Boost, BeatHit, Star, Tick, Go, Punch, Whoosh }

    /// <summary>
    /// Placeholder audio, generated in code: a fixed-tempo music loop that starts exactly on the
    /// level clock, a drum layer for beat jumping, and a few short cues.
    /// Replace the clips with real ones later; the scheduling stays the same.
    /// </summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        const int Rate = 44100;
        const int LoopBeats = 16;

        AudioSource _music;
        AudioSource _drums;
        AudioSource _sfx;
        AudioClip[] _clips;
        double _beatInterval = 60.0 / 110.0;
        float _drumTarget;

        public void Init(double beatInterval)
        {
            _beatInterval = beatInterval;
            _music = NewSource("Music", true);
            _drums = NewSource("Drums", true);
            _sfx = NewSource("Sfx", false);
            _music.clip = MakeMusicLoop();
            _drums.clip = MakeDrumLoop();
            _drums.volume = 0f;

            _clips = new AudioClip[System.Enum.GetValues(typeof(Sfx)).Length];
            _clips[(int)Sfx.Land] = Tone("land", 0.07f, 180f, 90f, 0.5f, noise: 0.25f);
            _clips[(int)Sfx.Success] = Chime("success", new[] { 660f, 880f, 1320f }, 0.09f, 0.5f);
            _clips[(int)Sfx.Fail] = Tone("fail", 0.22f, 220f, 150f, 0.35f);
            _clips[(int)Sfx.Boost] = Tone("boost", 0.6f, 300f, 1200f, 0.4f);
            _clips[(int)Sfx.BeatHit] = Tone("beat", 0.08f, 990f, 990f, 0.35f);
            _clips[(int)Sfx.Star] = Chime("star", new[] { 784f, 1175f }, 0.12f, 0.5f);
            _clips[(int)Sfx.Tick] = Tone("tick", 0.09f, 520f, 520f, 0.4f);
            _clips[(int)Sfx.Go] = Chime("go", new[] { 523f, 784f, 1047f }, 0.07f, 0.55f);
            _clips[(int)Sfx.Punch] = Thump("punch");
            _clips[(int)Sfx.Whoosh] = Rush("whoosh", 0.16f, 0.3f);
        }

        AudioSource NewSource(string name, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            return src;
        }

        void Update()
        {
            if (_music == null) return;
            _music.volume = AudioGain.Music;
            _drums.volume = Mathf.MoveTowards(_drums.volume, _drumTarget * AudioGain.Music, Time.unscaledDeltaTime * 3f);
        }

        public void Play(Sfx cue, float volume = 1f)
        {
            if (_sfx == null) return;
            _sfx.PlayOneShot(_clips[(int)cue], volume * AudioGain.Sfx);
        }

        /// <summary>Start the music so that its beat grid lines up with the level clock.</summary>
        /// <param name="dspStart">The DSP time at which playback begins.</param>
        /// <param name="levelTime">The level time that DSP time corresponds to.</param>
        public void StartMusic(double dspStart, double levelTime)
        {
            double loopSeconds = LoopBeats * _beatInterval;
            double offset = levelTime % loopSeconds;
            if (offset < 0) offset += loopSeconds;
            Schedule(_music, dspStart, offset);
            Schedule(_drums, dspStart, offset);
        }

        static void Schedule(AudioSource src, double dspStart, double offsetSeconds)
        {
            src.Stop();
            src.timeSamples = Mathf.Clamp((int)(offsetSeconds * Rate), 0, src.clip.samples - 1);
            src.PlayScheduled(dspStart);
        }

        public void StopMusic()
        {
            if (_music == null) return;
            _music.Stop();
            _drums.Stop();
        }

        /// <summary>Bring the drum layer in or out (used during beat jumping).</summary>
        public void SetDrums(bool on)
        {
            _drumTarget = on ? 1f : 0f;
        }

        // ── Clip synthesis ───────────────────────────────────────────────

        AudioClip MakeMusicLoop()
        {
            int beatSamples = (int)(_beatInterval * Rate);
            int total = beatSamples * LoopBeats;
            var data = new float[total];
            // A soft kick on every beat, a quiet tick between beats, and a slow pentatonic line.
            float[] notes = { 220f, 261.6f, 329.6f, 392f, 329.6f, 261.6f, 293.7f, 392f };
            for (int b = 0; b < LoopBeats; b++)
            {
                int start = b * beatSamples;
                AddKick(data, start, 0.5f);
                AddNoiseTick(data, start + beatSamples / 2, 0.05f);
                AddNote(data, start, notes[(b / 2) % notes.Length], beatSamples * 2, 0.11f);
            }
            return ToClip("music", data);
        }

        AudioClip MakeDrumLoop()
        {
            int beatSamples = (int)(_beatInterval * Rate);
            int total = beatSamples * LoopBeats;
            var data = new float[total];
            for (int b = 0; b < LoopBeats; b++)
            {
                AddKick(data, b * beatSamples, 0.75f);
                AddNoiseTick(data, b * beatSamples, 0.25f);
            }
            return ToClip("drums", data);
        }

        static void AddKick(float[] data, int start, float gain)
        {
            int len = (int)(0.16f * Rate);
            double phase = 0;
            for (int i = 0; i < len && start + i < data.Length; i++)
            {
                float t = i / (float)len;
                float freq = Mathf.Lerp(130f, 48f, t);
                phase += 2 * Mathf.PI * freq / Rate;
                data[start + i] += Mathf.Sin((float)phase) * (1f - t) * (1f - t) * gain;
            }
        }

        static void AddNoiseTick(float[] data, int start, float gain)
        {
            int len = (int)(0.03f * Rate);
            var rng = new System.Random(start);
            for (int i = 0; i < len && start + i < data.Length; i++)
            {
                float t = i / (float)len;
                data[start + i] += ((float)rng.NextDouble() * 2f - 1f) * (1f - t) * gain;
            }
        }

        static void AddNote(float[] data, int start, float freq, int len, float gain)
        {
            for (int i = 0; i < len; i++)
            {
                int idx = (start + i) % data.Length;
                float t = i / (float)len;
                float env = Mathf.Sin(Mathf.PI * t);
                float s = Mathf.Sin(2 * Mathf.PI * freq * i / Rate) + 0.3f * Mathf.Sin(2 * Mathf.PI * freq * 2f * i / Rate);
                data[idx] += s * env * gain;
            }
        }

        static AudioClip Tone(string name, float seconds, float fromHz, float toHz, float gain, float noise = 0f)
        {
            int len = (int)(seconds * Rate);
            var data = new float[len];
            var rng = new System.Random(len);
            double phase = 0;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                phase += 2 * Mathf.PI * Mathf.Lerp(fromHz, toHz, t) / Rate;
                float env = Mathf.Min(1f, t * 40f) * (1f - t);
                data[i] = (Mathf.Sin((float)phase) + noise * ((float)rng.NextDouble() * 2f - 1f)) * env * gain;
            }
            return ToClip(name, data);
        }

        // A heavy blow: a crack of noise on top of a low thud that drops in pitch, and a rattle of rubble after.
        static AudioClip Thump(string name)
        {
            int len = (int)(0.42f * Rate);
            var data = new float[len];
            var rng = new System.Random(11);
            double phase = 0;
            float low = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)Rate;
                phase += 2 * Mathf.PI * Mathf.Lerp(150f, 42f, Mathf.Clamp01(t / 0.12f)) / Rate;
                float thud = Mathf.Sin((float)phase) * Mathf.Exp(-t * 11f);
                float white = (float)rng.NextDouble() * 2f - 1f;
                float crack = white * Mathf.Exp(-t * 55f);
                // The rubble: noise with the top taken off, in a tail that dies away.
                low += (white - low) * 0.18f;
                float rubble = low * Mathf.Exp(-t * 9f) * Mathf.Clamp01(t / 0.03f);
                float attack = Mathf.Min(1f, t * 900f);
                data[i] = (float)System.Math.Tanh((thud * 1.5f + crack * 0.8f + rubble * 0.9f) * attack * 1.3f) * 0.9f;
            }
            return ToClip(name, data);
        }

        // Air rushing past: soft noise that swells and goes.
        static AudioClip Rush(string name, float seconds, float gain)
        {
            int len = (int)(seconds * Rate);
            var data = new float[len];
            var rng = new System.Random(23);
            float low = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float white = (float)rng.NextDouble() * 2f - 1f;
                low += (white - low) * Mathf.Lerp(0.08f, 0.45f, t);
                data[i] = low * Mathf.Sin(Mathf.PI * t) * Mathf.Sin(Mathf.PI * t) * gain * 2.2f;
            }
            return ToClip(name, data);
        }

        static AudioClip Chime(string name, float[] freqs, float step, float gain)
        {
            int stepSamples = (int)(step * Rate);
            int tail = (int)(0.35f * Rate);
            var data = new float[stepSamples * freqs.Length + tail];
            for (int n = 0; n < freqs.Length; n++)
            {
                int start = n * stepSamples;
                for (int i = 0; i < tail && start + i < data.Length; i++)
                {
                    float t = i / (float)tail;
                    float env = Mathf.Min(1f, t * 60f) * (1f - t) * (1f - t);
                    data[start + i] += Mathf.Sin(2 * Mathf.PI * freqs[n] * i / Rate) * env * gain;
                }
            }
            return ToClip(name, data);
        }

        static AudioClip ToClip(string name, float[] data)
        {
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f);
            AudioClip clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
