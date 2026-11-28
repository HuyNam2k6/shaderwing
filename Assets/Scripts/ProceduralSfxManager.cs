using UnityEngine;

namespace Shaderwing
{
    /// <summary>
    /// Bộ tổng hợp Âm Thanh Chiến Đấu & Nhặt Đồ 100% Procedural (sạch bản quyền tuyệt đối).
    /// Tự động đồng bộ theo thanh Master / SFX Volume trong GameSettingsManager.
    /// </summary>
    public class ProceduralSfxManager : MonoBehaviour
    {
        private static ProceduralSfxManager _instance;
        private AudioSource _source;

        private AudioClip _swordSlashClip;
        private AudioClip _redSwordSlashClip;
        private AudioClip _punchClip;
        private AudioClip _critClip;
        private AudioClip _coinClip;
        private AudioClip _redDropClip;
        private AudioClip _dragonRoarClip;
        private AudioClip _passiveProcClip;

        private float _lastCoinTime;
        private int _coinStreak;

        public static ProceduralSfxManager Ensure()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("__ProceduralSfxManager");
            go.hideFlags = HideFlags.DontSave;
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<ProceduralSfxManager>();
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f; // 2D rõ nét

            BuildAllClips();
        }

        private void BuildAllClips()
        {
            _swordSlashClip = GenerateWhooshClip(0.16f, 920f, 240f, 0.45f, false);
            _redSwordSlashClip = GenerateWhooshClip(0.22f, 680f, 130f, 0.58f, true);
            _punchClip = GenerateImpactClip(0.18f, 150f, 42f, 0.65f);
            _critClip = GenerateCritClip(0.14f);
            _coinClip = GenerateCoinClip(0.20f);
            _redDropClip = GenerateRedDropClip(0.55f);
            _dragonRoarClip = GenerateDragonRoarClip(1.15f);
            _passiveProcClip = GenerateImpactClip(0.32f, 260f, 55f, 0.72f);
        }

        private static AudioClip GenerateWhooshClip(float dur, float fStart, float fEnd, float amp, bool fiery)
        {
            int sr = 22050;
            int len = Mathf.Max(1, Mathf.RoundToInt(sr * dur));
            float[] data = new float[len];
            var rng = new System.Random(fiery ? 913 : 421);
            float phase = 0f;
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float env = Mathf.Sin(t * Mathf.PI) * Mathf.Pow(1f - t, 0.6f);
                float freq = Mathf.Lerp(fStart, fEnd, t);
                phase += (2f * Mathf.PI * freq) / sr;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, noise, fiery ? 0.16f : 0.28f);
                float tone = Mathf.Sin(phase) * (fiery ? 0.45f : 0.25f);
                data[i] = Mathf.Clamp((lp * 0.75f + tone) * env * amp, -1f, 1f);
            }
            var clip = AudioClip.Create(fiery ? "Sfx_RedSlash" : "Sfx_Slash", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip GenerateImpactClip(float dur, float fStart, float fEnd, float amp)
        {
            int sr = 22050;
            int len = Mathf.Max(1, Mathf.RoundToInt(sr * dur));
            float[] data = new float[len];
            var rng = new System.Random(777);
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float env = Mathf.Pow(1f - t, 1.8f);
                float freq = Mathf.Lerp(fStart, fEnd, Mathf.Pow(t, 0.55f));
                phase += (2f * Mathf.PI * freq) / sr;
                float sub = Mathf.Sin(phase) * 0.85f;
                float crack = (t < 0.18f) ? (float)(rng.NextDouble() * 2.0 - 1.0) * (1f - t / 0.18f) * 0.55f : 0f;
                data[i] = Mathf.Clamp((sub + crack) * env * amp, -1f, 1f);
            }
            var clip = AudioClip.Create("Sfx_Impact", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip GenerateCritClip(float dur)
        {
            int sr = 22050;
            int len = Mathf.Max(1, Mathf.RoundToInt(sr * dur));
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float env = Mathf.Pow(1f - t, 2.0f);
                float s1 = Mathf.Sin(2f * Mathf.PI * 1320f * (i / (float)sr));
                float s2 = Mathf.Sin(2f * Mathf.PI * 1980f * (i / (float)sr)) * 0.5f;
                data[i] = Mathf.Clamp((s1 + s2) * env * 0.36f, -1f, 1f);
            }
            var clip = AudioClip.Create("Sfx_Crit", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip GenerateCoinClip(float dur)
        {
            int sr = 22050;
            int len = Mathf.Max(1, Mathf.RoundToInt(sr * dur));
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float sec = i / (float)sr;
                float freq = t < 0.35f ? 1480f : 2220f; // Tiếng "leng-keng" 2 nốt sáng!
                float env = Mathf.Pow(1f - t, 1.45f);
                float wave = Mathf.Sin(2f * Mathf.PI * freq * sec) * 0.65f + Mathf.Sin(2f * Mathf.PI * freq * 2f * sec) * 0.25f;
                data[i] = Mathf.Clamp(wave * env * 0.42f, -1f, 1f);
            }
            var clip = AudioClip.Create("Sfx_Coin", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip GenerateRedDropClip(float dur)
        {
            int sr = 22050;
            int len = Mathf.Max(1, Mathf.RoundToInt(sr * dur));
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float sec = i / (float)sr;
                float env = Mathf.Pow(1f - t, 1.3f);
                float boom = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(110f, 38f, t) * sec) * 0.7f;
                float chime = (Mathf.Sin(2f * Mathf.PI * 523.25f * sec) + Mathf.Sin(2f * Mathf.PI * 783.99f * sec) * 0.6f + Mathf.Sin(2f * Mathf.PI * 1046.5f * sec) * 0.4f) * 0.35f;
                data[i] = Mathf.Clamp((boom + chime) * env * 0.65f, -1f, 1f);
            }
            var clip = AudioClip.Create("Sfx_RedDrop", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip GenerateDragonRoarClip(float dur)
        {
            int sr = 22050;
            int len = Mathf.Max(1, Mathf.RoundToInt(sr * dur));
            float[] data = new float[len];
            var rng = new System.Random(2026);
            float phase = 0f;
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float env = Mathf.Sin(Mathf.Min(1f, t / 0.15f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 0.9f);
                float f = Mathf.Lerp(145f, 58f, t) + Mathf.Sin(t * 28f) * 14f;
                phase += (2f * Mathf.PI * f) / sr;
                float growl = Mathf.Sin(phase) * 0.6f + Mathf.Sin(phase * 2.02f) * 0.35f;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.14f);
                data[i] = Mathf.Clamp((growl + lp * 0.7f) * env * 0.68f, -1f, 1f);
            }
            var clip = AudioClip.Create("Sfx_DragonRoar", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void PlayClip(AudioClip clip, float volMul, float pitchMin, float pitchMax)
        {
            if (_source == null || clip == null) return;
            float vol = GameSettingsManager.EffectiveSfxVolume * volMul;
            if (vol <= 0.001f) return;
            _source.pitch = Random.Range(pitchMin, pitchMax);
            _source.PlayOneShot(clip, vol);
        }

        public static void PlaySwordSlash(bool isRedBlade)
        {
            var s = Ensure();
            s.PlayClip(isRedBlade ? s._redSwordSlashClip : s._swordSlashClip, isRedBlade ? 0.85f : 0.72f, 0.92f, 1.12f);
        }

        public static void PlayPunchImpact(bool heavy)
        {
            var s = Ensure();
            s.PlayClip(s._punchClip, heavy ? 0.92f : 0.70f, heavy ? 0.80f : 0.94f, heavy ? 0.95f : 1.12f);
        }

        public static void PlayCritHit()
        {
            var s = Ensure();
            s.PlayClip(s._critClip, 0.62f, 0.96f, 1.14f);
        }

        public static void PlayCoinPickup()
        {
            var s = Ensure();
            if (Time.unscaledTime - s._lastCoinTime < 0.75f)
                s._coinStreak = Mathf.Min(12, s._coinStreak + 1);
            else
                s._coinStreak = 0;
            s._lastCoinTime = Time.unscaledTime;
            float p = 0.96f + s._coinStreak * 0.045f;
            s.PlayClip(s._coinClip, 0.68f, p, p + 0.02f);
        }

        public static void PlayRedLootDrop()
        {
            var s = Ensure();
            s.PlayClip(s._redDropClip, 0.95f, 0.98f, 1.03f);
        }

        public static void PlayDragonRoar()
        {
            var s = Ensure();
            s.PlayClip(s._dragonRoarClip, 0.92f, 0.94f, 1.04f);
        }

        public static void PlayPassiveProc()
        {
            var s = Ensure();
            s.PlayClip(s._passiveProcClip, 0.86f, 0.95f, 1.08f);
        }
    }
}
