using UnityEngine;
using UnityEngine.SceneManagement;
using Shaderwing.Procedural;

namespace Shaderwing
{
    public enum BgmContext
    {
        None = 0,
        MainMenu = 1,
        Map1_Sakura = 2,
        Map2_Volcanic = 3,
        BossBattle = 4,
        SupremeOverlordBoss = 5
    }

    /// <summary>
    /// Bộ tổng hợp Nhạc Nền (BGM 4 bối cảnh Crossfade) & Âm Thanh Hiệu Ứng (SFX) 100% Procedural sạch bản quyền.
    /// Đồng bộ tức thì theo Master / BGM / SFX / Mute trong GameSettingsManager mỗi frame (Zero-GC).
    /// </summary>
    public class ProceduralSfxManager : MonoBehaviour
    {
        private const int SfxSampleRate = 22050;
        private const int BgmSampleRate = 22050;
        private const int LutSize = 4096;
        private const int LutMask = LutSize - 1;

        private static ProceduralSfxManager _instance;
        private static float[] _sinLut;
        private static bool _isQuitting;

        // SFX AudioSources (tách kênh chiến đấu, kênh Đại Boss trầm lực và kênh UI/Chuông giữ chuẩn cao độ)
        private AudioSource _source;
        private AudioSource _bossSource;
        private AudioSource _uiSource;

        // Dual-Deck BGM Crossfade AudioSources
        private AudioSource _bgmDeckA;
        private AudioSource _bgmDeckB;
        private bool _activeIsDeckA = true;
        private BgmContext _currentBgmContext = BgmContext.None;
        private BgmContext _previousBgmContext = BgmContext.None;
        private BgmContext? _manualBgmOverride;
        private float _crossfadeT = 1f;
        private float _crossfadeDuration = 1.6f;

        private float _bossCombatHoldTimer;
        private BgmContext _heldBossBgmType = BgmContext.BossBattle;
        private bool _isSceneMap2;
        private Transform _cachedPlayerTr;
        private float _nextPlayerLookupTime;

        // Cached BGM AudioClips (5 bản nhạc hoàn toàn tách biệt: Menu, Map 1, Map 2, Boss Khu Vực, Đại Boss Tối Thượng)
        private readonly AudioClip[] _bgmClips = new AudioClip[6];
        private static readonly float[] BgmTrackGain = { 0f, 0.66f, 0.62f, 0.70f, 0.76f, 0.82f };

        // Cached Combat, Dragon Boss & Loot SFX Clips
        private AudioClip _swordSlashClip;
        private AudioClip _redSwordSlashClip;
        private AudioClip _punchClip;
        private AudioClip _critClip;
        private AudioClip _coinClip;
        private AudioClip _redDropClip;
        private AudioClip _dragonRoarClip;
        private AudioClip _dragonColossalRoarClip;
        private AudioClip _dragonLandQuakeClip;
        private AudioClip _dragonSkyDescentClip;
        private AudioClip _dragonWingFlapClip;
        private AudioClip _skillExplosionClip;
        private AudioClip _passiveProcClip;

        // Cached Movement SFX Clips (Chạy, Nhảy, Khinh Công Không Bộ, Lướt Tốc Biến)
        private AudioClip _footstepClip;
        private AudioClip _jumpClip;
        private AudioClip _airStepBoomClip;
        private AudioClip _dashBurstClip;

        // Cached 3 Hero Classes Skill Suite (Tu La / Kiếm Thánh / Long Tộc)
        private AudioClip _asuraFistClip;
        private AudioClip _asuraMeteorSlamClip;
        private AudioClip _asuraSusanooAwakenClip;
        private AudioClip _bladeJudgementCutClip;
        private AudioClip _bladeDomainOpenClip;
        private AudioClip _bladeRiftSeverClip;
        private AudioClip _dragonkinFireClawClip;
        private AudioClip _dragonkinBreathSurgeClip;
        private AudioClip _dragonkinCannonBarrageClip;

        // Cached Monster & Boss Species SFX Clips (Map 1 & Map 2)
        private AudioClip _mobSkeletonClangClip;
        private AudioClip _mobThunderZapClip;
        private AudioClip _mobFlameSprayClip;
        private AudioClip _mobWraithScytheClip;
        private AudioClip _mobGolemCrushClip;
        private AudioClip _mobDeathBurstClip;

        // Cached Menu / Progression / Death / Portal SFX Clips
        private AudioClip _uiClickClip;
        private AudioClip _enhanceSuccessClip;
        private AudioClip _enhanceFailClip;
        private AudioClip _playerDeathClip;
        private AudioClip _playerReviveClip;
        private AudioClip _portalWarpClip;

        private float _lastCoinTime;
        private int _coinStreak;
        private float _lastUiClickTime = -10f;
        private float _lastFootstepTime = -10f;
        private float _lastMobSfxTime = -10f;

        public static BgmContext CurrentBgmContext => _instance != null ? _instance._currentBgmContext : BgmContext.None;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
            _sinLut = null;
            _isQuitting = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootAfterSceneLoad()
        {
            if (Application.isPlaying)
                Ensure();
        }

        public static ProceduralSfxManager Ensure()
        {
            if (_instance != null) return _instance;
            if (_isQuitting) return null;

            _instance = FindAnyObjectByType<ProceduralSfxManager>();
            if (_instance != null) return _instance;

            var go = new GameObject("__ProceduralSfxManager");
            go.hideFlags = HideFlags.DontSave;
            if (Application.isPlaying)
                DontDestroyOnLoad(go);
            _instance = go.AddComponent<ProceduralSfxManager>();
            return _instance;
        }

        private static void EnsureSinLut()
        {
            if (_sinLut != null) return;
            _sinLut = new float[LutSize];
            const float step = (Mathf.PI * 2f) / LutSize;
            for (int i = 0; i < LutSize; i++)
                _sinLut[i] = Mathf.Sin(i * step);
        }

        private static float FastSin01(float phase01)
        {
            int idx = ((int)(phase01 * LutSize)) & LutMask;
            return _sinLut[idx];
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            EnsureSinLut();

            _source = Create2DAudioSource(false);
            _bossSource = Create2DAudioSource(false);
            _uiSource = Create2DAudioSource(false);
            _bgmDeckA = Create2DAudioSource(true);
            _bgmDeckB = Create2DAudioSource(true);

            RefreshSceneThemeFlag(SceneManager.GetActiveScene());
            BuildAllSfxClips();

            // Tắt hoàn toàn nhạc nền BGM theo yêu cầu — chỉ giữ hiệu ứng âm thanh chiến đấu, di chuyển, Boss & UI sắc gọn!
            _currentBgmContext = BgmContext.None;
            if (_bgmDeckA != null) { _bgmDeckA.Stop(); _bgmDeckA.volume = 0f; }
            if (_bgmDeckB != null) { _bgmDeckB.Stop(); _bgmDeckB.volume = 0f; }
        }

        private AudioSource Create2DAudioSource(bool loop)
        {
            var src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            src.ignoreListenerVolume = true; // Tránh nhân đôi MasterVolume từ AudioListener.volume
            src.volume = loop ? 0f : 1f;
            return src;
        }

        private void OnEnable()
        {
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
        }

        private void OnDisable()
        {
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
        }

        private void OnApplicationQuit()
        {
            _isQuitting = true;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void OnActiveSceneChanged(Scene oldScene, Scene newScene)
        {
            RefreshSceneThemeFlag(newScene);
            _cachedPlayerTr = null;
            _bossCombatHoldTimer = 0f;
        }

        private void RefreshSceneThemeFlag(Scene scene)
        {
            _isSceneMap2 = scene.IsValid() && scene.name == ScenePortalTransition.SceneMap2Volcanic;
        }

        // =====================================================================
        // HỆ THỐNG BGM THEO BỐI CẢNH & ĐỒNG BỘ ÂM LƯỢNG REAL-TIME (ZERO-GC)
        // =====================================================================

        public static void SetBgmOverride(BgmContext? overrideContext)
        {
            var s = Ensure();
            if (s == null) return;
            s._manualBgmOverride = overrideContext;
        }

        public static void ClearBgmOverride()
        {
            SetBgmOverride(null);
        }

        public static void ForceBgmContext(BgmContext context, bool instant = false)
        {
            // BGM đã tắt hoàn toàn — chỉ giữ SFX chiến đấu
        }

        private void Update()
        {
            if (_bgmDeckA != null && _bgmDeckA.isPlaying) _bgmDeckA.Stop();
            if (_bgmDeckB != null && _bgmDeckB.isPlaying) _bgmDeckB.Stop();
        }

        private BgmContext ResolveDesiredBgmContext()
        {
            if (_manualBgmOverride.HasValue && _manualBgmOverride.Value != BgmContext.None)
                return _manualBgmOverride.Value;

            if (GameFlowAndMenuUI.IsMainMenuOpen)
                return BgmContext.MainMenu;

            BgmContext bossCtx = ResolveNearbyBossBgmContext();
            if (bossCtx != BgmContext.None)
                return bossCtx;

            if (ProceduralSkyIslandMap.IsVolcanicMap2 || _isSceneMap2)
                return BgmContext.Map2_Volcanic;

            return BgmContext.Map1_Sakura;
        }

        private BgmContext ResolveNearbyBossBgmContext()
        {
            if (ProceduralEnemy.IsMap1DragonIntroActive)
            {
                _bossCombatHoldTimer = 4.5f;
                _heldBossBgmType = BgmContext.SupremeOverlordBoss;
                return BgmContext.SupremeOverlordBoss;
            }

            var enemies = ProceduralEnemy.ActiveEnemies;
            int count = enemies.Count;
            if (count == 0) return BgmContext.None;

            Transform playerTr = ResolvePlayerTransform();
            bool hasPlayer = playerTr != null;
            Vector3 playerPos = hasPlayer ? playerTr.position : Vector3.zero;
            bool anyLivingBoss = false;
            BgmContext bestMatch = BgmContext.None;

            for (int i = 0; i < count; i++)
            {
                var e = enemies[i];
                if (e == null || !e.isActiveAndEnabled || !e.IsBoss || e.IsDead || e.currentHp <= 0f)
                    continue;

                anyLivingBoss = true;
                if (!hasPlayer) continue;

                float sqrDist = (e.transform.position - playerPos).sqrMagnitude;
                bool bossDamaged = e.currentHp < e.maxHp - 1f;
                bool isSupreme = e.enemyType == EnemyType.AncientDragonBoss || e.isOverlordBoss;
                float engageRadius = isSupreme
                    ? (bossDamaged ? 82f : 64f)
                    : Mathf.Clamp(e.aggroRange + (bossDamaged ? 18f : 12f), 42f, 60f);

                if (sqrDist <= engageRadius * engageRadius)
                {
                    if (isSupreme)
                    {
                        _bossCombatHoldTimer = 4.5f;
                        _heldBossBgmType = BgmContext.SupremeOverlordBoss;
                        return BgmContext.SupremeOverlordBoss;
                    }
                    bestMatch = BgmContext.BossBattle;
                }
            }

            if (bestMatch != BgmContext.None)
            {
                _bossCombatHoldTimer = 4.0f;
                _heldBossBgmType = bestMatch;
                return bestMatch;
            }

            return (anyLivingBoss && _bossCombatHoldTimer > 0f) ? _heldBossBgmType : BgmContext.None;
        }

        private Transform ResolvePlayerTransform()
        {
            var players = MultiClassPlayerController.ActivePlayers;
            if (players.Count > 0 && players[0] != null)
            {
                _cachedPlayerTr = players[0].transform;
                return _cachedPlayerTr;
            }

            if (_cachedPlayerTr != null) return _cachedPlayerTr;

            if (Time.unscaledTime >= _nextPlayerLookupTime)
            {
                _nextPlayerLookupTime = Time.unscaledTime + 1.0f;
                var stats = FindAnyObjectByType<PlayerStats>();
                if (stats != null) _cachedPlayerTr = stats.transform;
            }
            return _cachedPlayerTr;
        }

        private void SwitchToBgmContext(BgmContext target, bool instant)
        {
            if (target == BgmContext.None) return;

            AudioClip clip = GetOrBuildBgmClip(target);
            if (clip == null) return;

            _previousBgmContext = _currentBgmContext;
            _currentBgmContext = target;
            _crossfadeDuration = (target == BgmContext.BossBattle || target == BgmContext.SupremeOverlordBoss) ? 0.75f : 1.55f;

            if (instant || _previousBgmContext == BgmContext.None)
            {
                AudioSource active = _activeIsDeckA ? _bgmDeckA : _bgmDeckB;
                AudioSource inactive = _activeIsDeckA ? _bgmDeckB : _bgmDeckA;
                inactive.Stop();
                inactive.volume = 0f;

                active.clip = clip;
                if (!active.isPlaying) active.Play();
                _crossfadeT = 1f;
                UpdateBgmDecksVolume(0f);
                return;
            }

            _activeIsDeckA = !_activeIsDeckA;
            AudioSource nextDeck = _activeIsDeckA ? _bgmDeckA : _bgmDeckB;
            nextDeck.clip = clip;
            nextDeck.volume = 0f;
            nextDeck.time = 0f;
            nextDeck.Play();
            _crossfadeT = 0f;
        }

        private void UpdateBgmDecksVolume(float dt)
        {
            if (_bgmDeckA == null || _bgmDeckB == null) return;

            if (_crossfadeT < 1f)
            {
                _crossfadeT = Mathf.MoveTowards(_crossfadeT, 1f, dt / Mathf.Max(0.15f, _crossfadeDuration));
            }

            float effectiveBgm = GameSettingsManager.EffectiveBgmVolume;
            AudioSource active = _activeIsDeckA ? _bgmDeckA : _bgmDeckB;
            AudioSource fading = _activeIsDeckA ? _bgmDeckB : _bgmDeckA;

            float activeGain = BgmTrackGain[(int)_currentBgmContext];
            float prevGain = BgmTrackGain[(int)_previousBgmContext];

            // Equal-power cosine/sine crossfade giữ năng lượng âm nhạc dày và mượt
            float fadeIn = _crossfadeT >= 0.999f ? 1f : Mathf.Sin(_crossfadeT * Mathf.PI * 0.5f);
            float fadeOut = _crossfadeT >= 0.999f ? 0f : Mathf.Cos(_crossfadeT * Mathf.PI * 0.5f);

            active.volume = effectiveBgm * activeGain * fadeIn;
            fading.volume = effectiveBgm * prevGain * fadeOut;

            if (_crossfadeT >= 0.999f && fading.isPlaying)
            {
                fading.Stop();
            }
        }

        private AudioClip GetOrBuildBgmClip(BgmContext ctx)
        {
            int idx = (int)ctx;
            if (idx <= 0 || idx >= _bgmClips.Length) return null;
            if (_bgmClips[idx] != null) return _bgmClips[idx];

            EnsureSinLut();
            AudioClip built;
            switch (ctx)
            {
                case BgmContext.MainMenu:
                    built = LoadWavResourceOrFallback("Audio/bgm_main_menu", BuildMainMenuBgmClip);
                    break;
                case BgmContext.Map1_Sakura:
                    built = LoadWavResourceOrFallback("Audio/bgm_map1_sakura", BuildSakuraAncientBgmClip);
                    break;
                case BgmContext.Map2_Volcanic:
                    built = LoadWavResourceOrFallback("Audio/bgm_map2_volcanic", BuildVolcanicAbyssBgmClip);
                    break;
                case BgmContext.BossBattle:
                    built = LoadWavResourceOrFallback("Audio/bgm_boss_guardian", BuildBossWarDrumBgmClip);
                    break;
                case BgmContext.SupremeOverlordBoss:
                    built = LoadWavResourceOrFallback("Audio/bgm_boss_overlord", BuildBossWarDrumBgmClip);
                    break;
                default:
                    return null;
            }

            if (built != null)
                built.hideFlags = HideFlags.DontSave;
            _bgmClips[idx] = built;
            return built;
        }

        // =====================================================================
        // BỘ TỔNG HỢP NHẠC CỤ CỔ PHONG / EPIC (SEAMLESS TAIL-WRAPPED LOOPS)
        // =====================================================================

        private static float MidiToFreq(int midi)
        {
            return 440f * Mathf.Pow(2f, (midi - 69) / 12f);
        }

        private static AudioClip FinalizeSeamlessLoopClip(string clipName, float[] buffer, int loopSamples, int tailSamples)
        {
            // Cộng phần ngân đuôi (tail) vòng ngược về đầu nhịp 1 để điểm lặp mượt tuyệt đối 0 tiếng click
            int wrap = Mathf.Min(loopSamples, tailSamples);
            for (int i = 0; i < wrap; i++)
            {
                buffer[i] += buffer[loopSamples + i];
            }

            // Soft-saturation ấm kiểu analog (tanh xấp xỉ) tránh clip cứng kiểu điện tử
            float[] finalData = new float[loopSamples];
            float lp = buffer[loopSamples - 1];
            for (int i = 0; i < loopSamples; i++)
            {
                float x = buffer[i];
                lp += (x - lp) * 0.58f; // Làm dịu gai tần số cao
                float soft = lp / (1f + Mathf.Abs(lp) * 0.45f);
                finalData[i] = Mathf.Clamp(soft * 1.12f, -0.96f, 0.96f);
            }

            var clip = AudioClip.Create(clipName, loopSamples, 1, BgmSampleRate, false);
            clip.SetData(finalData, 0);
            return clip;
        }

        private static void AddWarmPadNote(float[] buf, float startSec, float durSec, float freq, float amp)
        {
            int start = Mathf.Max(0, Mathf.RoundToInt(startSec * BgmSampleRate));
            int len = Mathf.RoundToInt(durSec * BgmSampleRate);
            int end = Mathf.Min(buf.Length, start + len);
            if (end <= start) return;

            float p1 = 0f, p2 = 0.23f, p3 = 0.51f;
            float dp1 = freq / BgmSampleRate;
            float dp2 = (freq * 1.004f) / BgmSampleRate; // Detune nhẹ tạo độ dày dàn dây / hợp xướng
            float dp3 = (freq * 1.997f) / BgmSampleRate;
            float invLen = 1f / Mathf.Max(1, len);

            for (int i = start; i < end; i++)
            {
                float u = (i - start) * invLen;
                float attack = Mathf.Clamp01(u / 0.24f);
                float release = Mathf.Clamp01((1f - u) / 0.28f);
                float env = attack * attack * (3f - 2f * attack) * release;

                float s = FastSin01(p1) * 0.58f + FastSin01(p2) * 0.28f + FastSin01(p3) * 0.14f;
                buf[i] += s * env * amp;

                p1 += dp1; if (p1 >= 1f) p1 -= 1f;
                p2 += dp2; if (p2 >= 1f) p2 -= 1f;
                p3 += dp3; if (p3 >= 1f) p3 -= 1f;
            }
        }

        private static void AddGuzhengPluck(float[] buf, float startSec, float durSec, float freq, float amp)
        {
            int start = Mathf.Max(0, Mathf.RoundToInt(startSec * BgmSampleRate));
            int len = Mathf.RoundToInt(durSec * BgmSampleRate);
            int end = Mathf.Min(buf.Length, start + len);
            if (end <= start) return;

            float p1 = 0f, p2 = 0f, p3 = 0f, p4 = 0f;
            float dp1 = freq / BgmSampleRate;
            float dp2 = (freq * 2f) / BgmSampleRate;
            float dp3 = (freq * 3.002f) / BgmSampleRate;
            float dp4 = (freq * 4.005f) / BgmSampleRate;
            float invLen = 1f / Mathf.Max(1, len);

            for (int i = start; i < end; i++)
            {
                float u = (i - start) * invLen;
                float atk = Mathf.Clamp01(u / 0.008f);
                float bodyDecay = Mathf.Exp(-u * 4.4f);
                float brightDecay = Mathf.Exp(-u * 13.5f);

                float tone = FastSin01(p1) * 0.62f * bodyDecay
                           + FastSin01(p2) * 0.24f * bodyDecay
                           + FastSin01(p3) * 0.12f * brightDecay
                           + FastSin01(p4) * 0.06f * brightDecay;
                buf[i] += tone * atk * amp;

                p1 += dp1; if (p1 >= 1f) p1 -= 1f;
                p2 += dp2; if (p2 >= 1f) p2 -= 1f;
                p3 += dp3; if (p3 >= 1f) p3 -= 1f;
                p4 += dp4; if (p4 >= 1f) p4 -= 1f;
            }
        }

        private static void AddBambooFluteNote(float[] buf, float startSec, float durSec, float freq, float amp, int seed)
        {
            int start = Mathf.Max(0, Mathf.RoundToInt(startSec * BgmSampleRate));
            int len = Mathf.RoundToInt(durSec * BgmSampleRate);
            int end = Mathf.Min(buf.Length, start + len);
            if (end <= start) return;

            uint rng = (uint)(seed * 747796405 + 2891336453u);
            float p1 = 0f, p2 = 0f, vibP = 0f, breathLp = 0f;
            float vibStep = 5.2f / BgmSampleRate;
            float invLen = 1f / Mathf.Max(1, len);

            for (int i = start; i < end; i++)
            {
                float u = (i - start) * invLen;
                float atk = Mathf.Clamp01(u / 0.14f);
                float rel = Mathf.Clamp01((1f - u) / 0.22f);
                float env = Mathf.Sin(atk * Mathf.PI * 0.5f) * rel;

                float vibrato = 1f + FastSin01(vibP) * 0.0065f * Mathf.Clamp01(u * 2.2f);
                float dp = (freq * vibrato) / BgmSampleRate;

                rng = rng * 1664525u + 1013904223u;
                float white = ((rng & 0xFFFF) / 32768f) - 1f;
                breathLp += (white - breathLp) * 0.12f;

                float wave = FastSin01(p1) * 0.72f + FastSin01(p2) * 0.18f + breathLp * 0.09f;
                buf[i] += wave * env * amp;

                p1 += dp; if (p1 >= 1f) p1 -= 1f;
                p2 += dp * 2f; while (p2 >= 1f) p2 -= 1f;
                vibP += vibStep; if (vibP >= 1f) vibP -= 1f;
            }
        }

        private static void AddTaikoDrum(float[] buf, float startSec, float durSec, float fStart, float fEnd, float amp, bool rimHit, int seed)
        {
            int start = Mathf.Max(0, Mathf.RoundToInt(startSec * BgmSampleRate));
            int len = Mathf.RoundToInt(durSec * BgmSampleRate);
            int end = Mathf.Min(buf.Length, start + len);
            if (end <= start) return;

            uint rng = (uint)(seed * 196314165 + 907633515u);
            float p = 0f;
            float lp = 0f;
            float invLen = 1f / Mathf.Max(1, len);

            for (int i = start; i < end; i++)
            {
                float u = (i - start) * invLen;
                rng = rng * 1664525u + 1013904223u;
                float n = ((rng & 0xFFFF) / 32768f) - 1f;
                lp += (n - lp) * (rimHit ? 0.42f : 0.18f);

                if (rimHit)
                {
                    float env = Mathf.Exp(-u * 22f);
                    float wood = FastSin01(p) * 0.55f + lp * 0.65f;
                    buf[i] += wood * env * amp;
                    p += 690f / BgmSampleRate;
                    if (p >= 1f) p -= 1f;
                }
                else
                {
                    float pitchDrop = Mathf.Lerp(fStart, fEnd, Mathf.Pow(u, 0.35f));
                    p += pitchDrop / BgmSampleRate;
                    if (p >= 1f) p -= 1f;

                    float bodyEnv = Mathf.Exp(-u * 6.2f);
                    float slapEnv = Mathf.Exp(-u * 32f);
                    float skin = FastSin01(p) * 0.82f + FastSin01((p * 1.58f) % 1f) * 0.22f;
                    buf[i] += (skin * bodyEnv + lp * 0.48f * slapEnv) * amp;
                }
            }
        }

        private static void AddBronzeBell(float[] buf, float startSec, float durSec, float freq, float amp)
        {
            int start = Mathf.Max(0, Mathf.RoundToInt(startSec * BgmSampleRate));
            int len = Mathf.RoundToInt(durSec * BgmSampleRate);
            int end = Mathf.Min(buf.Length, start + len);
            if (end <= start) return;

            float p1 = 0f, p2 = 0f, p3 = 0f;
            float dp1 = freq / BgmSampleRate;
            float dp2 = (freq * 2.41f) / BgmSampleRate; // Bội âm chuông đồng cổ
            float dp3 = (freq * 3.98f) / BgmSampleRate;
            float invLen = 1f / Mathf.Max(1, len);

            for (int i = start; i < end; i++)
            {
                float u = (i - start) * invLen;
                float atk = Mathf.Clamp01(u / 0.012f);
                float e1 = Mathf.Exp(-u * 2.8f);
                float e2 = Mathf.Exp(-u * 6.5f);
                float e3 = Mathf.Exp(-u * 12.0f);
                float s = FastSin01(p1) * 0.62f * e1 + FastSin01(p2) * 0.25f * e2 + FastSin01(p3) * 0.13f * e3;
                buf[i] += s * atk * amp;

                p1 += dp1; while (p1 >= 1f) p1 -= 1f;
                p2 += dp2; while (p2 >= 1f) p2 -= 1f;
                p3 += dp3; while (p3 >= 1f) p3 -= 1f;
            }
        }

        private static void AddBrassOstinatoNote(float[] buf, float startSec, float durSec, float freq, float amp)
        {
            int start = Mathf.Max(0, Mathf.RoundToInt(startSec * BgmSampleRate));
            int len = Mathf.RoundToInt(durSec * BgmSampleRate);
            int end = Mathf.Min(buf.Length, start + len);
            if (end <= start) return;

            float p1 = 0f, p2 = 0f, p3 = 0f, p4 = 0f;
            float dp1 = freq / BgmSampleRate;
            float invLen = 1f / Mathf.Max(1, len);

            for (int i = start; i < end; i++)
            {
                float u = (i - start) * invLen;
                float atk = Mathf.Clamp01(u / 0.06f);
                float rel = Mathf.Clamp01((1f - u) / 0.18f);
                float env = atk * rel * Mathf.Exp(-u * 1.4f);

                // Kèn đồng / Cello trầm giàu họa âm bậc 1..4
                float s = FastSin01(p1) * 0.48f + FastSin01(p2) * 0.30f + FastSin01(p3) * 0.15f + FastSin01(p4) * 0.07f;
                buf[i] += s * env * amp;

                p1 += dp1; if (p1 >= 1f) p1 -= 1f;
                p2 += dp1 * 2f; while (p2 >= 1f) p2 -= 1f;
                p3 += dp1 * 3f; while (p3 >= 1f) p3 -= 1f;
                p4 += dp1 * 4f; while (p4 >= 1f) p4 -= 1f;
            }
        }

        /// <summary>
        /// 1. MainMenu BGM (16.0s): Trầm hùng, huyền bí (D Dorian / Pentatonic: Drone trầm + Chuông đồng cổ + Tiêu xa xăm + Nhịp trống tim).
        /// </summary>
        private static AudioClip BuildMainMenuBgmClip()
        {
            const float loopSec = 16.0f;
            const float tailSec = 2.5f;
            int loopSamples = Mathf.RoundToInt(loopSec * BgmSampleRate);
            int tailSamples = Mathf.RoundToInt(tailSec * BgmSampleRate);
            float[] buf = new float[loopSamples + tailSamples];

            // 4 ô nhịp × 4.0s: Dm -> Bbmaj7/D -> Gm/D -> Asus4
            int[][] chords =
            {
                new[] { 38, 45, 50, 57, 62 }, // D2 A2 D3 A3 D4
                new[] { 38, 46, 53, 58, 62 }, // D2 Bb2 F3 Bb3 D4
                new[] { 38, 43, 50, 55, 60 }, // D2 G2 D3 G3 C4
                new[] { 38, 45, 52, 57, 64 }  // D2 A2 E3 A3 E4
            };

            for (int bar = 0; bar < 4; bar++)
            {
                float barT = bar * 4.0f;
                int[] ch = chords[bar];
                for (int n = 0; n < ch.Length; n++)
                {
                    float gain = n == 0 ? 0.24f : (n < 3 ? 0.15f : 0.11f);
                    AddWarmPadNote(buf, barT, 4.6f, MidiToFreq(ch[n]), gain);
                }

                // Trống đại hồng chung trầm mỗi đầu ô nhịp & nhịp phụ
                AddTaikoDrum(buf, barT + 0.0f, 1.15f, 82f, 34f, 0.34f, false, 100 + bar);
                AddTaikoDrum(buf, barT + 2.5f, 0.90f, 72f, 32f, 0.20f, false, 200 + bar);
            }

            // Chuông đồng & Đàn tranh điểm xuyết huyền bí
            int[] bellNotes = { 74, 69, 72, 69, 76, 74, 69, 67 };
            float[] bellTimes = { 0.0f, 2.0f, 4.0f, 6.5f, 8.0f, 10.0f, 12.0f, 14.0f };
            for (int i = 0; i < bellNotes.Length; i++)
            {
                AddBronzeBell(buf, bellTimes[i], 2.8f, MidiToFreq(bellNotes[i]), 0.16f);
                AddGuzhengPluck(buf, bellTimes[i] + 0.5f, 1.8f, MidiToFreq(bellNotes[i] - 12), 0.15f);
            }

            // Tiêu trúc ngân dài huyền ảo ở nửa sau
            AddBambooFluteNote(buf, 1.0f, 2.8f, MidiToFreq(62), 0.18f, 11);
            AddBambooFluteNote(buf, 5.0f, 2.8f, MidiToFreq(65), 0.19f, 22);
            AddBambooFluteNote(buf, 9.0f, 2.8f, MidiToFreq(67), 0.20f, 33);
            AddBambooFluteNote(buf, 12.5f, 3.2f, MidiToFreq(69), 0.20f, 44);

            return FinalizeSeamlessLoopClip("Bgm_MainMenu_Mystic", buf, loopSamples, tailSamples);
        }

        /// <summary>
        /// 2. Map1_Sakura BGM (16.0s): Thanh thoát, cổ phong hào hùng (Ngũ cung Em / G: Đàn tranh rải + Tiêu trúc phiêu lãng + Trống gỗ nhẹ).
        /// </summary>
        private static AudioClip BuildSakuraAncientBgmClip()
        {
            const float loopSec = 16.0f;
            const float tailSec = 2.2f;
            int loopSamples = Mathf.RoundToInt(loopSec * BgmSampleRate);
            int tailSamples = Mathf.RoundToInt(tailSec * BgmSampleRate);
            float[] buf = new float[loopSamples + tailSamples];

            // 4 ô nhịp × 4.0s (Em9 -> Cmaj7 -> G6 -> Dadd9/B)
            int[][] padChords =
            {
                new[] { 40, 47, 55, 59 }, // E2 B2 G3 B3
                new[] { 36, 43, 52, 59 }, // C2 G2 E3 B3
                new[] { 43, 50, 55, 62 }, // G2 D3 G3 D4
                new[] { 38, 45, 54, 62 }  // D2 A2 F#3 D4
            };

            int[][] guzhengArps =
            {
                new[] { 64, 67, 71, 74, 76, 74, 71, 67 }, // E4 G4 B4 D5 E5...
                new[] { 60, 64, 67, 71, 76, 71, 67, 64 }, // C4 E4 G4 B4 E5...
                new[] { 62, 67, 71, 74, 79, 74, 71, 67 }, // D4 G4 B4 D5 G5...
                new[] { 62, 66, 69, 74, 76, 74, 69, 66 }  // D4 F#4 A4 D5 E5...
            };

            for (int bar = 0; bar < 4; bar++)
            {
                float barT = bar * 4.0f;
                int[] ch = padChords[bar];
                for (int n = 0; n < ch.Length; n++)
                    AddWarmPadNote(buf, barT, 4.4f, MidiToFreq(ch[n]), n == 0 ? 0.20f : 0.12f);

                // Rải đàn tranh cổ phong 8 nốt mỗi ô nhịp (0.5s/nốt)
                int[] arp = guzhengArps[bar];
                for (int s = 0; s < 8; s++)
                {
                    float nt = barT + s * 0.5f;
                    float accent = (s == 0 || s == 4) ? 0.24f : 0.17f;
                    AddGuzhengPluck(buf, nt, 1.45f, MidiToFreq(arp[s]), accent);
                }

                // Nhịp trống cổ phong hào sảng nhưng thanh thoát
                AddTaikoDrum(buf, barT + 0.0f, 0.65f, 96f, 44f, 0.22f, false, 310 + bar);
                AddTaikoDrum(buf, barT + 1.5f, 0.22f, 0f, 0f, 0.11f, true, 320 + bar);
                AddTaikoDrum(buf, barT + 2.0f, 0.55f, 88f, 42f, 0.16f, false, 330 + bar);
                AddTaikoDrum(buf, barT + 3.5f, 0.22f, 0f, 0f, 0.12f, true, 340 + bar);
            }

            // Giai điệu Tiêu trúc ngũ cung bay bổng
            (float t, float dur, int midi)[] fluteMelody =
            {
                (0.5f, 1.4f, 71), (2.0f, 1.8f, 76),
                (4.5f, 1.4f, 74), (6.0f, 1.8f, 71),
                (8.5f, 1.4f, 74), (10.0f, 1.8f, 79),
                (12.2f, 1.6f, 76), (14.0f, 1.8f, 74)
            };
            for (int i = 0; i < fluteMelody.Length; i++)
            {
                var m = fluteMelody[i];
                AddBambooFluteNote(buf, m.t, m.dur, MidiToFreq(m.midi), 0.22f, 500 + i);
            }

            return FinalizeSeamlessLoopClip("Bgm_Map1_Sakura", buf, loopSamples, tailSamples);
        }

        /// <summary>
        /// 3. Map2_Volcanic BGM (12.8s): Dồn dập, trầm nặng hơi thở núi lửa (E Phrygian Dominant: Brass/Cello trầm + Trống rèn + Đe sắt).
        /// </summary>
        private static AudioClip BuildVolcanicAbyssBgmClip()
        {
            const float loopSec = 12.8f; // 4 ô nhịp × 3.2s (75/150 BPM)
            const float tailSec = 2.0f;
            int loopSamples = Mathf.RoundToInt(loopSec * BgmSampleRate);
            int tailSamples = Mathf.RoundToInt(tailSec * BgmSampleRate);
            float[] buf = new float[loopSamples + tailSamples];

            int[] bassRoots = { 28, 29, 31, 29 }; // E1 -> F1 -> G1 -> F1 (Phrygian áp lực)
            int[][] ostinato =
            {
                new[] { 40, 40, 47, 40, 41, 40, 44, 40 }, // E2 E2 B2 E2 F2 E2 G#2 E2
                new[] { 41, 41, 48, 41, 44, 41, 47, 41 },
                new[] { 43, 43, 50, 43, 46, 43, 47, 41 },
                new[] { 41, 40, 44, 41, 40, 38, 40, 40 }
            };

            for (int bar = 0; bar < 4; bar++)
            {
                float barT = bar * 3.2f;
                AddWarmPadNote(buf, barT, 3.5f, MidiToFreq(bassRoots[bar]), 0.28f);
                AddWarmPadNote(buf, barT, 3.5f, MidiToFreq(bassRoots[bar] + 12), 0.20f);

                int[] ost = ostinato[bar];
                for (int s = 0; s < 8; s++)
                {
                    float st = barT + s * 0.4f;
                    AddBrassOstinatoNote(buf, st, 0.38f, MidiToFreq(ost[s]), (s % 2 == 0) ? 0.24f : 0.17f);
                }

                // Trống địa chấn núi lửa + tiếng búa rèn kim loại hắc diện
                AddTaikoDrum(buf, barT + 0.0f, 0.75f, 84f, 30f, 0.36f, false, 610 + bar);
                AddTaikoDrum(buf, barT + 1.2f, 0.60f, 78f, 32f, 0.26f, false, 620 + bar);
                AddTaikoDrum(buf, barT + 1.6f, 0.70f, 84f, 30f, 0.32f, false, 630 + bar);
                AddTaikoDrum(buf, barT + 2.8f, 0.55f, 76f, 34f, 0.24f, false, 640 + bar);

                // Tiếng chuông đe sắt (Anvil Resonance) ở phách 2 và 4
                AddBronzeBell(buf, barT + 0.8f, 0.9f, MidiToFreq(64 + (bar % 2)), 0.11f);
                AddBronzeBell(buf, barT + 2.4f, 1.1f, MidiToFreq(59), 0.12f);
            }

            return FinalizeSeamlessLoopClip("Bgm_Map2_Volcanic", buf, loopSamples, tailSamples);
        }

        /// <summary>
        /// 4. BossBattle BGM (9.6s): Nhịp trống chiến trận kịch tính 150 BPM (D Harmonic Minor: Taiko dồn dập + Ostinato chiến trận + Kèn xung trận).
        /// </summary>
        private static AudioClip BuildBossWarDrumBgmClip()
        {
            const float loopSec = 9.6f; // 4 ô nhịp × 2.4s (100/200 subdivision căng thẳng)
            const float tailSec = 1.6f;
            int loopSamples = Mathf.RoundToInt(loopSec * BgmSampleRate);
            int tailSamples = Mathf.RoundToInt(tailSec * BgmSampleRate);
            float[] buf = new float[loopSamples + tailSamples];

            int[] roots = { 38, 46, 43, 45 }; // D2 -> Bb2 -> G2 -> A2
            int[][] fastRiff =
            {
                new[] { 50, 50, 57, 50, 58, 57, 55, 53 }, // D3 D3 A3 D3 Bb3 A3 G3 F3
                new[] { 46, 46, 53, 46, 55, 53, 52, 50 }, // Bb2...
                new[] { 43, 43, 50, 43, 55, 53, 50, 49 }, // G2... C#3
                new[] { 45, 45, 52, 55, 57, 55, 52, 49 }  // A2... C#3 (Harmonic Minor tension!)
            };

            for (int bar = 0; bar < 4; bar++)
            {
                float barT = bar * 2.4f;
                AddBrassOstinatoNote(buf, barT, 2.4f, MidiToFreq(roots[bar] - 12), 0.24f);

                int[] riff = fastRiff[bar];
                for (int s = 0; s < 8; s++)
                {
                    float st = barT + s * 0.30f;
                    AddBrassOstinatoNote(buf, st, 0.27f, MidiToFreq(riff[s]), (s == 0 || s == 4) ? 0.26f : 0.19f);
                    if (s % 2 == 0)
                        AddGuzhengPluck(buf, st, 0.45f, MidiToFreq(riff[s] + 12), 0.15f);
                }

                // Dàn Trống Chiến Trận Taiko dồn dập (Boom - tak - Boom-Boom - tak - Boom - tak-tak)
                AddTaikoDrum(buf, barT + 0.00f, 0.50f, 108f, 36f, 0.42f, false, 800 + bar);
                AddTaikoDrum(buf, barT + 0.30f, 0.18f, 0f, 0f, 0.18f, true, 810 + bar);
                AddTaikoDrum(buf, barT + 0.60f, 0.42f, 98f, 38f, 0.32f, false, 820 + bar);
                AddTaikoDrum(buf, barT + 0.90f, 0.45f, 104f, 36f, 0.36f, false, 830 + bar);
                AddTaikoDrum(buf, barT + 1.20f, 0.50f, 110f, 36f, 0.40f, false, 840 + bar);
                AddTaikoDrum(buf, barT + 1.50f, 0.18f, 0f, 0f, 0.20f, true, 850 + bar);
                AddTaikoDrum(buf, barT + 1.80f, 0.45f, 100f, 38f, 0.35f, false, 860 + bar);
                AddTaikoDrum(buf, barT + 2.10f, 0.18f, 0f, 0f, 0.22f, true, 870 + bar);
                AddTaikoDrum(buf, barT + 2.25f, 0.18f, 0f, 0f, 0.20f, true, 880 + bar);
            }

            // Kèn/Sáo chủ đề anh hùng xuyên phá trên nền trống trận
            (float t, float dur, int midi)[] lead =
            {
                (0.0f, 0.9f, 74), (0.9f, 0.6f, 77), (1.5f, 0.9f, 81),
                (2.4f, 1.2f, 79), (3.6f, 1.2f, 77),
                (4.8f, 0.9f, 79), (5.7f, 0.9f, 77), (6.6f, 0.6f, 74),
                (7.2f, 1.2f, 76), (8.4f, 1.2f, 73)
            };
            for (int i = 0; i < lead.Length; i++)
            {
                var n = lead[i];
                AddBrassOstinatoNote(buf, n.t, n.dur, MidiToFreq(n.midi), 0.18f);
                AddBambooFluteNote(buf, n.t, n.dur, MidiToFreq(n.midi), 0.14f, 920 + i);
            }

            return FinalizeSeamlessLoopClip("Bgm_BossBattle_WarDrums", buf, loopSamples, tailSamples);
        }

        // =====================================================================
        // HỆ THỐNG SFX CHIẾN ĐẤU + MENU / CƯỜNG HÓA / TỬ VONG / CỔNG DỊCH CHUYỂN
        // =====================================================================

        private void BuildAllSfxClips()
        {
            // Ưu tiên nạp bộ file WAV 44.1kHz giàu sub-bass & lực va chạm trong Assets/Resources/Audio/
            // (hỗ trợ cả Resources.Load lẫn đọc trực tiếp PCM WAV trên đĩa nếu Editor chưa kịp Refresh, kèm DSP dự phòng)
            var fierceSlash = LoadWavResourceOrFallback("Audio/sword_slash_fierce", () => GenerateWhooshClip(0.24f, 1180f, 190f, 0.78f, false));
            _swordSlashClip = fierceSlash;
            _redSwordSlashClip = GenerateWhooshClip(0.28f, 920f, 115f, 0.88f, true);
            _punchClip = LoadWavResourceOrFallback("Audio/heavy_hit_slam", () => GenerateImpactClip(0.28f, 195f, 36f, 0.88f));
            _critClip = GenerateCritClip(0.20f);
            _coinClip = GenerateCoinClip(0.20f);
            _redDropClip = GenerateRedDropClip(0.55f);

            _dragonColossalRoarClip = LoadWavResourceOrFallback("Audio/dragon_roar_colossal", () => GenerateDragonRoarClip(2.25f));
            _dragonRoarClip = LoadWavResourceOrFallback("Audio/dragon_roar_battle", () => GenerateDragonRoarClip(1.35f));
            _dragonLandQuakeClip = LoadWavResourceOrFallback("Audio/dragon_land_quake", () => GenerateGroundQuakeClip(1.35f));
            _dragonSkyDescentClip = LoadWavResourceOrFallback("Audio/dragon_sky_descent", () => GenerateWhooshClip(1.05f, 980f, 85f, 0.85f, true));
            _dragonWingFlapClip = LoadWavResourceOrFallback("Audio/dragon_wing_heavy", () => GenerateWhooshClip(0.58f, 380f, 52f, 0.80f, false));
            _skillExplosionClip = LoadWavResourceOrFallback("Audio/skill_explosion_boom", () => GenerateGroundQuakeClip(0.92f));

            _passiveProcClip = GenerateImpactClip(0.36f, 280f, 44f, 0.88f);

            // Nạp 4 file WAV Di Chuyển (Bước chạy, Bật nhảy, Khinh Công Không Bộ, Lướt Tốc Biến)
            _footstepClip = LoadWavResourceOrFallback("Audio/move_footstep", () => GenerateImpactClip(0.11f, 140f, 48f, 0.55f));
            _jumpClip = LoadWavResourceOrFallback("Audio/move_jump", () => GenerateWhooshClip(0.18f, 220f, 560f, 0.68f, false));
            _airStepBoomClip = LoadWavResourceOrFallback("Audio/move_airstep_boom", () => GenerateImpactClip(0.24f, 210f, 44f, 0.85f));
            _dashBurstClip = LoadWavResourceOrFallback("Audio/move_dash_burst", () => GenerateWhooshClip(0.28f, 1450f, 180f, 0.88f, false));

            // Nạp 9 file WAV Chiêu Thức Đặc Trưng Của Cả 3 Hệ (Tu La / Kiếm Thánh / Long Tộc)
            _asuraFistClip = LoadWavResourceOrFallback("Audio/asura_fist_combo", () => _punchClip);
            _asuraMeteorSlamClip = LoadWavResourceOrFallback("Audio/asura_meteor_slam", () => _skillExplosionClip);
            _asuraSusanooAwakenClip = LoadWavResourceOrFallback("Audio/asura_susanoo_awaken", () => _dragonSkyDescentClip);

            _bladeJudgementCutClip = LoadWavResourceOrFallback("Audio/blade_judgement_cut", () => _swordSlashClip);
            _bladeDomainOpenClip = LoadWavResourceOrFallback("Audio/blade_domain_open", () => _redSwordSlashClip);
            _bladeRiftSeverClip = LoadWavResourceOrFallback("Audio/blade_rift_sever", () => _skillExplosionClip);

            _dragonkinFireClawClip = LoadWavResourceOrFallback("Audio/dragonkin_fire_claw", () => _redSwordSlashClip);
            _dragonkinBreathSurgeClip = LoadWavResourceOrFallback("Audio/dragonkin_breath_surge", () => _skillExplosionClip);
            _dragonkinCannonBarrageClip = LoadWavResourceOrFallback("Audio/dragonkin_cannon_barrage", () => _skillExplosionClip);

            // Nạp 6 file WAV Quái & Boss Theo Loài (Map 1 & Map 2)
            _mobSkeletonClangClip = LoadWavResourceOrFallback("Audio/mob_skeleton_clang", () => _swordSlashClip);
            _mobThunderZapClip = LoadWavResourceOrFallback("Audio/mob_thunder_zap", () => _critClip);
            _mobFlameSprayClip = LoadWavResourceOrFallback("Audio/mob_flame_spray", () => _redSwordSlashClip);
            _mobWraithScytheClip = LoadWavResourceOrFallback("Audio/mob_wraith_scythe", () => _redSwordSlashClip);
            _mobGolemCrushClip = LoadWavResourceOrFallback("Audio/mob_golem_crush", () => _punchClip);
            _mobDeathBurstClip = LoadWavResourceOrFallback("Audio/mob_death_burst", () => _punchClip);

            // 6 SFX cho Menu / Cường hóa / Tử vong / Cổng dịch chuyển
            _uiClickClip = GenerateUiClickClip();
            _enhanceSuccessClip = GenerateEnhanceSuccessClip();
            _enhanceFailClip = GenerateEnhanceFailClip();
            _playerDeathClip = GeneratePlayerDeathClip();
            _playerReviveClip = GeneratePlayerReviveClip();
            _portalWarpClip = GeneratePortalWarpClip();
        }

        private static AudioClip LoadWavResourceOrFallback(string resourcePath, System.Func<AudioClip> fallbackBuilder)
        {
            AudioClip loaded = Resources.Load<AudioClip>(resourcePath);
            if (loaded != null) return loaded;

#if UNITY_EDITOR || UNITY_STANDALONE
            try
            {
                string fullPath = System.IO.Path.Combine(Application.dataPath, "Resources", resourcePath + ".wav");
                if (System.IO.File.Exists(fullPath))
                {
                    AudioClip diskClip = ParsePcm16WavBytes(System.IO.File.ReadAllBytes(fullPath), resourcePath);
                    if (diskClip != null) return diskClip;
                }
            }
            catch
            {
                // Chuyển sang bộ tổng hợp DSP dự phòng nếu không đọc được file trực tiếp
            }
#endif
            return fallbackBuilder != null ? fallbackBuilder() : null;
        }

        private static AudioClip ParsePcm16WavBytes(byte[] wav, string clipName)
        {
            if (wav == null || wav.Length < 44) return null;
            // Kiểm tra header RIFF....WAVE
            if (wav[0] != 'R' || wav[1] != 'I' || wav[2] != 'F' || wav[3] != 'F') return null;
            if (wav[8] != 'W' || wav[9] != 'A' || wav[10] != 'V' || wav[11] != 'E') return null;

            int channels = 1;
            int sampleRate = 44100;
            int bitsPerSample = 16;
            int dataOffset = -1;
            int dataBytes = 0;

            int pos = 12;
            while (pos + 8 <= wav.Length)
            {
                int chunkSize = System.BitConverter.ToInt32(wav, pos + 4);
                if (chunkSize < 0 || pos + 8 + chunkSize > wav.Length) break;

                bool isFmt = wav[pos] == 'f' && wav[pos + 1] == 'm' && wav[pos + 2] == 't' && wav[pos + 3] == ' ';
                bool isData = wav[pos] == 'd' && wav[pos + 1] == 'a' && wav[pos + 2] == 't' && wav[pos + 3] == 'a';

                if (isFmt && chunkSize >= 16)
                {
                    int audioFmt = System.BitConverter.ToInt16(wav, pos + 8);
                    if (audioFmt != 1) return null; // Chỉ nhận PCM chuẩn
                    channels = Mathf.Max(1, (int)System.BitConverter.ToInt16(wav, pos + 10));
                    sampleRate = Mathf.Clamp(System.BitConverter.ToInt32(wav, pos + 12), 8000, 96000);
                    bitsPerSample = System.BitConverter.ToInt16(wav, pos + 22);
                }
                else if (isData)
                {
                    dataOffset = pos + 8;
                    dataBytes = chunkSize;
                    break;
                }

                pos += 8 + chunkSize + (chunkSize & 1);
            }

            if (dataOffset < 0 || dataBytes <= 0 || bitsPerSample != 16) return null;
            int totalSamples = dataBytes / 2;
            int lengthSamples = totalSamples / channels;
            if (lengthSamples <= 0) return null;

            float[] samples = new float[totalSamples];
            const float inv32768 = 1f / 32768f;
            int byteIdx = dataOffset;
            for (int i = 0; i < totalSamples; i++)
            {
                short s = (short)(wav[byteIdx] | (wav[byteIdx + 1] << 8));
                samples[i] = s * inv32768;
                byteIdx += 2;
            }

            var clip = AudioClip.Create(clipName, lengthSamples, channels, sampleRate, false);
            clip.hideFlags = HideFlags.DontSave;
            clip.SetData(samples, 0);
            return clip;
        }

        private static float SoftSat(float x)
        {
            if (x > 3.5f) return 1f;
            if (x < -3.5f) return -1f;
            float x2 = x * x;
            return x * (27f + x2) / (27f + 9f * x2);
        }

        private static AudioClip GenerateWhooshClip(float dur, float fStart, float fEnd, float amp, bool fiery)
        {
            int sr = SfxSampleRate;
            int len = Mathf.Max(1, Mathf.RoundToInt(sr * dur));
            float[] data = new float[len];
            var rng = new System.Random(fiery ? 913 : 421);
            float phase = 0f, subPhase = 0f;
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float sec = i / (float)sr;
                float env = Mathf.Sin(Mathf.Min(1f, t / 0.16f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 0.72f);
                float freq = Mathf.Lerp(fStart, fEnd, Mathf.Pow(t, 0.7f));
                phase += (2f * Mathf.PI * freq) / sr;
                subPhase += (2f * Mathf.PI * Mathf.Lerp(175f, 48f, t)) / sr;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, noise, fiery ? 0.22f : 0.34f);
                float bladeRing = (Mathf.Sin(2f * Mathf.PI * 2240f * sec) * 0.20f + Mathf.Sin(2f * Mathf.PI * 3360f * sec) * 0.12f) * Mathf.Exp(-sec * 15f);
                float tone = Mathf.Sin(phase) * (fiery ? 0.50f : 0.30f) + Mathf.Sin(subPhase) * 0.42f * Mathf.Exp(-sec * 9f);
                data[i] = Mathf.Clamp(SoftSat((lp * 0.85f + tone + bladeRing) * env * amp * 1.45f), -0.98f, 0.98f);
            }
            var clip = AudioClip.Create(fiery ? "Sfx_RedSlash" : "Sfx_Slash", len, 1, sr, false);
            clip.hideFlags = HideFlags.DontSave;
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip GenerateImpactClip(float dur, float fStart, float fEnd, float amp)
        {
            int sr = SfxSampleRate;
            int len = Mathf.Max(1, Mathf.RoundToInt(sr * dur));
            float[] data = new float[len];
            var rng = new System.Random(777);
            float phase = 0f;
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float sec = i / (float)sr;
                float env = Mathf.Pow(1f - t, 1.55f);
                float freq = Mathf.Lerp(fStart, fEnd, Mathf.Pow(t, 0.45f));
                phase += (2f * Mathf.PI * freq) / sr;
                float sub = Mathf.Sin(phase) * 0.95f + Mathf.Sin(phase * 2.02f) * 0.48f;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.28f);
                float crack = (t < 0.22f) ? (n * 0.65f + lp * 0.55f) * (1f - t / 0.22f) : lp * 0.18f;
                float armorRing = Mathf.Sin(2f * Mathf.PI * 620f * sec) * Mathf.Exp(-sec * 18f) * 0.22f;
                data[i] = Mathf.Clamp(SoftSat((sub + crack + armorRing) * env * amp * 1.55f), -0.98f, 0.98f);
            }
            var clip = AudioClip.Create("Sfx_Impact", len, 1, sr, false);
            clip.hideFlags = HideFlags.DontSave;
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip GenerateCritClip(float dur)
        {
            int sr = SfxSampleRate;
            int len = Mathf.Max(1, Mathf.RoundToInt(sr * dur));
            float[] data = new float[len];
            var rng = new System.Random(1919);
            float pSub = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float sec = i / (float)sr;
                float env = Mathf.Pow(1f - t, 1.65f);
                pSub += (2f * Mathf.PI * Mathf.Lerp(210f, 48f, Mathf.Pow(t, 0.5f))) / sr;
                float heavyThump = Mathf.Sin(pSub) * 0.78f;
                float pierce = (Mathf.Sin(2f * Mathf.PI * 1380f * sec) * 0.52f
                              + Mathf.Sin(2f * Mathf.PI * 2070f * sec) * 0.36f
                              + Mathf.Sin(2f * Mathf.PI * 3120f * sec) * 0.22f) * Mathf.Exp(-sec * 14f);
                float snap = (sec < 0.025f) ? (float)(rng.NextDouble() * 2.0 - 1.0) * (1f - sec / 0.025f) * 0.65f : 0f;
                data[i] = Mathf.Clamp(SoftSat((heavyThump + pierce + snap) * env * 1.25f), -0.96f, 0.96f);
            }
            var clip = AudioClip.Create("Sfx_Crit", len, 1, sr, false);
            clip.hideFlags = HideFlags.DontSave;
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip GenerateCoinClip(float dur)
        {
            int sr = SfxSampleRate;
            int len = Mathf.Max(1, Mathf.RoundToInt(sr * dur));
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float sec = i / (float)sr;
                float freq = t < 0.35f ? 1480f : 2220f;
                float env = Mathf.Pow(1f - t, 1.45f);
                float wave = Mathf.Sin(2f * Mathf.PI * freq * sec) * 0.65f + Mathf.Sin(2f * Mathf.PI * freq * 2f * sec) * 0.25f;
                data[i] = Mathf.Clamp(wave * env * 0.42f, -1f, 1f);
            }
            var clip = AudioClip.Create("Sfx_Coin", len, 1, sr, false);
            clip.hideFlags = HideFlags.DontSave;
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip GenerateRedDropClip(float dur)
        {
            int sr = SfxSampleRate;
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
            clip.hideFlags = HideFlags.DontSave;
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip GenerateDragonRoarClip(float dur)
        {
            int sr = SfxSampleRate;
            int len = Mathf.Max(1, Mathf.RoundToInt(sr * dur));
            float[] data = new float[len];
            var rng = new System.Random(2026);
            float phase = 0f, subPhase = 0f;
            float lp = 0f, bp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float sec = i / (float)sr;
                float env = Mathf.Sin(Mathf.Min(1f, t / 0.08f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 0.85f);
                float f = Mathf.Lerp(108f, 40f, Mathf.Pow(t, 0.8f)) + Mathf.Sin(sec * 23f * Mathf.PI * 2f) * 8.5f;
                phase = Mathf.Repeat(phase + f / sr, 1f);
                subPhase += (2f * Mathf.PI * (f * 0.5f)) / sr;

                float saw = 2f * phase - 1f;
                float glottal = SoftSat((saw * 0.85f + Mathf.Sin(phase * Mathf.PI * 2f) * 0.65f) * 2.4f);
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.18f);
                bp = Mathf.Lerp(bp, n - lp, 0.32f);
                float chest = Mathf.Sin(subPhase) * 0.72f;
                data[i] = Mathf.Clamp(SoftSat((glottal * 0.78f + chest + bp * 0.85f + lp * 0.45f) * env * 1.45f), -0.98f, 0.98f);
            }
            var clip = AudioClip.Create("Sfx_DragonRoar", len, 1, sr, false);
            clip.hideFlags = HideFlags.DontSave;
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip GenerateGroundQuakeClip(float dur)
        {
            int sr = SfxSampleRate;
            int len = Mathf.Max(1, Mathf.RoundToInt(sr * dur));
            float[] data = new float[len];
            var rng = new System.Random(4040);
            float pSub = 0f;
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float sec = i / (float)sr;
                float fDrop = 30f + 125f * Mathf.Exp(-sec * 18f);
                pSub += (2f * Mathf.PI * fDrop) / sr;
                float subSlam = (Mathf.Sin(pSub) * 0.95f + Mathf.Sin(pSub * 2f) * 0.48f) * Mathf.Exp(-sec * 4.2f);
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.20f);
                float crack = (sec < 0.04f) ? n * (1f - sec / 0.04f) * 0.95f : 0f;
                float rumble = lp * Mathf.Exp(-sec * 2.5f) * 0.75f;
                data[i] = Mathf.Clamp(SoftSat((subSlam * 1.15f + crack + rumble) * 1.55f), -0.98f, 0.98f);
            }
            var clip = AudioClip.Create("Sfx_GroundQuake", len, 1, sr, false);
            clip.hideFlags = HideFlags.DontSave;
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Tiếng click UI kim khí pha ngọc bích gọn sắc (0.065s), không chói nhựa.
        /// </summary>
        private static AudioClip GenerateUiClickClip()
        {
            int sr = SfxSampleRate;
            int len = Mathf.RoundToInt(sr * 0.068f);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float sec = i / (float)sr;
                float thockEnv = Mathf.Exp(-t * 16f);
                float chimeEnv = Mathf.Exp(-t * 9.5f);
                float thock = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(320f, 140f, t) * sec) * 0.55f * thockEnv;
                float jade = (Mathf.Sin(2f * Mathf.PI * 1174.6f * sec) * 0.38f + Mathf.Sin(2f * Mathf.PI * 1760f * sec) * 0.22f) * chimeEnv;
                data[i] = Mathf.Clamp((thock + jade) * 0.62f, -1f, 1f);
            }
            var clip = AudioClip.Create("Sfx_UiClick", len, 1, sr, false);
            clip.hideFlags = HideFlags.DontSave;
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Tiếng Cường Hóa Thành Công: Búa thần đập đe sắt vang + hợp âm ngũ cung thăng hoa rực rỡ (0.68s).
        /// </summary>
        private static AudioClip GenerateEnhanceSuccessClip()
        {
            int sr = SfxSampleRate;
            int len = Mathf.RoundToInt(sr * 0.68f);
            float[] data = new float[len];
            float[] arpFreqs = { 587.33f, 739.99f, 880.0f, 1174.66f }; // D5 - F#5 - A5 - D6
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float sec = i / (float)sr;

                // Tiếng búa rèn đanh gọn mở đầu
                float anvilEnv = Mathf.Exp(-t * 18f);
                float anvil = (Mathf.Sin(2f * Mathf.PI * 165f * sec) * 0.6f
                             + Mathf.Sin(2f * Mathf.PI * 1396.9f * sec) * 0.35f
                             + Mathf.Sin(2f * Mathf.PI * 2217.4f * sec) * 0.22f) * anvilEnv;

                // Chuỗi chuông thăng hoa kế tiếp
                float chimeSum = 0f;
                for (int n = 0; n < arpFreqs.Length; n++)
                {
                    float noteStart = 0.05f + n * 0.09f;
                    if (sec >= noteStart)
                    {
                        float nt = sec - noteStart;
                        float ne = Mathf.Exp(-nt * 5.2f);
                        chimeSum += (Mathf.Sin(2f * Mathf.PI * arpFreqs[n] * nt) * 0.45f
                                   + Mathf.Sin(2f * Mathf.PI * arpFreqs[n] * 2f * nt) * 0.18f) * ne;
                    }
                }
                data[i] = Mathf.Clamp((anvil * 0.65f + chimeSum * 0.55f), -0.95f, 0.95f);
            }
            var clip = AudioClip.Create("Sfx_EnhanceSuccess", len, 1, sr, false);
            clip.hideFlags = HideFlags.DontSave;
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Tiếng Cường Hóa Thất Bại: Nhiệt luyện xì khói trầm + quãng thứ đi xuống (0.48s).
        /// </summary>
        private static AudioClip GenerateEnhanceFailClip()
        {
            int sr = SfxSampleRate;
            int len = Mathf.RoundToInt(sr * 0.48f);
            float[] data = new float[len];
            var rng = new System.Random(515);
            float lp = 0f;
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float sec = i / (float)sr;
                float env = Mathf.Pow(1f - t, 1.35f);
                float freq = t < 0.42f ? 311.13f : 233.08f; // Eb4 -> Bb3 trầm buồn
                phase += (2f * Mathf.PI * freq) / sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.12f);
                float dullMetal = Mathf.Sin(phase) * 0.52f + Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(130f, 52f, t) * sec) * 0.42f;
                float steam = lp * Mathf.Exp(-t * 6.5f) * 0.38f;
                data[i] = Mathf.Clamp((dullMetal + steam) * env * 0.65f, -0.92f, 0.92f);
            }
            var clip = AudioClip.Create("Sfx_EnhanceFail", len, 1, sr, false);
            clip.hideFlags = HideFlags.DontSave;
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Tiếng Trọng Thương / Tử Vong: Tiếng trống trầm rơi sâu + sừng chiến rền tắt dần (0.95s).
        /// </summary>
        private static AudioClip GeneratePlayerDeathClip()
        {
            int sr = SfxSampleRate;
            int len = Mathf.RoundToInt(sr * 0.95f);
            float[] data = new float[len];
            var rng = new System.Random(909);
            float pSub = 0f, pHorn = 0f, lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float atk = Mathf.Clamp01(t / 0.04f);
                float env = atk * Mathf.Pow(1f - t, 1.15f);

                float fSub = Mathf.Lerp(118f, 34f, Mathf.Pow(t, 0.5f));
                float fHorn = Mathf.Lerp(220f, 146.8f, t);
                pSub += (2f * Mathf.PI * fSub) / sr;
                pHorn += (2f * Mathf.PI * fHorn) / sr;

                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.08f);

                float sub = Mathf.Sin(pSub) * 0.65f;
                float horn = (Mathf.Sin(pHorn) * 0.35f + Mathf.Sin(pHorn * 1.5f) * 0.18f) * Mathf.Exp(-t * 2.2f);
                data[i] = Mathf.Clamp((sub + horn + lp * 0.25f) * env * 0.78f, -0.95f, 0.95f);
            }
            var clip = AudioClip.Create("Sfx_PlayerDeath", len, 1, sr, false);
            clip.hideFlags = HideFlags.DontSave;
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Tiếng Hồi Sinh: Luồng linh khí cuốn ngược lên + hợp âm kim quang ấm áp (0.82s).
        /// </summary>
        private static AudioClip GeneratePlayerReviveClip()
        {
            int sr = SfxSampleRate;
            int len = Mathf.RoundToInt(sr * 0.82f);
            float[] data = new float[len];
            float sweepPhase = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float sec = i / (float)sr;
                float env = Mathf.Sin(Mathf.Min(1f, t / 0.22f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 0.95f);

                float sweepFreq = Mathf.Lerp(220f, 880f, Mathf.SmoothStep(0f, 1f, t));
                sweepPhase += (2f * Mathf.PI * sweepFreq) / sr;

                // Hợp âm D Major 9 ấm sáng (D4 - A4 - E5 - F#5)
                float chord = Mathf.Sin(2f * Mathf.PI * 293.66f * sec) * 0.34f
                            + Mathf.Sin(2f * Mathf.PI * 440.00f * sec) * 0.28f
                            + Mathf.Sin(2f * Mathf.PI * 659.25f * sec) * 0.22f
                            + Mathf.Sin(2f * Mathf.PI * 739.99f * sec) * 0.18f;
                float shimmer = Mathf.Sin(sweepPhase) * 0.26f;
                data[i] = Mathf.Clamp((chord + shimmer) * env * 0.72f, -0.95f, 0.95f);
            }
            var clip = AudioClip.Create("Sfx_PlayerRevive", len, 1, sr, false);
            clip.hideFlags = HideFlags.DontSave;
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Tiếng Cổng Dịch Chuyển Không Gian: Xoáy cộng hưởng hư không + tinh thể ngân vang (0.92s).
        /// </summary>
        private static AudioClip GeneratePortalWarpClip()
        {
            int sr = SfxSampleRate;
            int len = Mathf.RoundToInt(sr * 0.92f);
            float[] data = new float[len];
            var rng = new System.Random(1337);
            float p1 = 0f, p2 = 0f, lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float env = Mathf.Sin(t * Mathf.PI) * Mathf.Pow(1f - t * 0.35f, 0.7f);
                float f1 = Mathf.Lerp(165f, 660f, t * t) + Mathf.Sin(t * 34f) * 22f;
                float f2 = Mathf.Lerp(990f, 495f, t);
                p1 += (2f * Mathf.PI * f1) / sr;
                p2 += (2f * Mathf.PI * f2) / sr;

                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.14f);

                float rift = Mathf.Sin(p1) * 0.50f + Mathf.Sin(p2) * 0.28f + lp * 0.26f;
                data[i] = Mathf.Clamp(rift * env * 0.72f, -0.95f, 0.95f);
            }
            var clip = AudioClip.Create("Sfx_PortalWarp", len, 1, sr, false);
            clip.hideFlags = HideFlags.DontSave;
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

        private void PlayBossHeavyClip(AudioClip clip, float volMul, float pitchMin = 0.96f, float pitchMax = 1.02f)
        {
            AudioSource target = _bossSource != null ? _bossSource : _source;
            if (target == null || clip == null) return;
            float vol = GameSettingsManager.EffectiveSfxVolume * volMul;
            if (vol <= 0.001f) return;
            target.pitch = Random.Range(pitchMin, pitchMax);
            target.PlayOneShot(clip, Mathf.Clamp(vol, 0f, 1.35f));
        }

        private void PlayUiOrEventClip(AudioClip clip, float volMul, float pitch = 1f)
        {
            AudioSource target = _uiSource != null ? _uiSource : _source;
            if (target == null || clip == null) return;
            float vol = GameSettingsManager.EffectiveSfxVolume * volMul;
            if (vol <= 0.001f) return;
            target.pitch = pitch;
            target.PlayOneShot(clip, vol);
        }

        // === CÁC HÀM SFX CHIẾN ĐẤU & BOSS RỒNG TRẦM LỰC ===

        public static void PlaySwordSlash(bool isRedBlade)
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayClip(isRedBlade ? s._redSwordSlashClip : s._swordSlashClip, isRedBlade ? 0.96f : 0.86f, 0.92f, 1.10f);
        }

        public static void PlayPunchImpact(bool heavy)
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayClip(s._punchClip, heavy ? 1.02f : 0.82f, heavy ? 0.82f : 0.95f, heavy ? 0.96f : 1.10f);
        }

        public static void PlayCritHit()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayClip(s._critClip, 0.80f, 0.95f, 1.10f);
        }

        public static void PlayCoinPickup()
        {
            var s = Ensure();
            if (s == null) return;
            if (Time.unscaledTime - s._lastCoinTime < 0.75f)
                s._coinStreak = Mathf.Min(12, s._coinStreak + 1);
            else
                s._coinStreak = 0;
            s._lastCoinTime = Time.unscaledTime;
            float p = 0.96f + s._coinStreak * 0.045f;
            s.PlayClip(s._coinClip, 0.70f, p, p + 0.02f);
        }

        public static void PlayRedLootDrop()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayClip(s._redDropClip, 0.98f, 0.98f, 1.03f);
        }

        /// <summary>
        /// Tiếng Rồng gầm chiến đấu hung hãn (khi phun cầu lửa, cảnh báo 60s, tung tuyệt kỹ).
        /// </summary>
        public static void PlayDragonRoar()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayBossHeavyClip(s._dragonRoarClip, 1.05f, 0.94f, 1.03f);
        }

        /// <summary>
        /// Tiếng Đại Long Vương Gầm Rú Uy Chấn Toàn Đảo (dài 2.45s, 5 tầng âm học trầm hùng xé gió).
        /// </summary>
        public static void PlayDragonColossalRoar(float volMul = 1.15f)
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayBossHeavyClip(s._dragonColossalRoarClip != null ? s._dragonColossalRoarClip : s._dragonRoarClip, volMul, 0.97f, 1.01f);
        }

        /// <summary>
        /// Tiếng Sấm Rền & Áp Suất Xé Gió khi Boss Rồng từ tầng mây 24m lao vút xuống Đấu Trường.
        /// </summary>
        public static void PlayDragonSkyDescent(float volMul = 1.02f)
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayBossHeavyClip(s._dragonSkyDescentClip, volMul, 0.97f, 1.03f);
        }

        /// <summary>
        /// Tiếng Chân & Thân Rồng Khổng Lồ Đáp Dậm Xuống Mặt Sân Đá (cú nổ địa chấn sub-bass + đá tảng nứt vỡ).
        /// </summary>
        public static void PlayDragonGroundImpact(float volMul = 1.12f)
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayBossHeavyClip(s._dragonLandQuakeClip, volMul, 0.94f, 1.02f);
        }

        /// <summary>
        /// Tiếng Màng Cánh Da Rồng Khổng Lồ Quật Mạnh Xé Gió Trầm Nặng.
        /// </summary>
        public static void PlayDragonWingFlap(float volMul = 0.88f)
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayBossHeavyClip(s._dragonWingFlapClip, volMul, 0.92f, 1.06f);
        }

        /// <summary>
        /// Tiếng Nổ Chiêu Thức / Long Viêm / Địa Cầu Sụp Đổ Uy Lực.
        /// </summary>
        public static void PlaySkillExplosion(float volMul = 0.96f)
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayBossHeavyClip(s._skillExplosionClip, volMul, 0.93f, 1.05f);
        }

        public static void PlayPassiveProc()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayClip(s._passiveProcClip, 0.94f, 0.95f, 1.08f);
        }

        // === CÁC HÀM SFX MỚI (MENU / CƯỜNG HÓA / TỬ VONG / HỒI SINH / CỔNG DỊCH CHUYỂN) ===

        public static void PlayUiClick()
        {
            var s = Ensure();
            if (s == null) return;
            if (Time.unscaledTime - s._lastUiClickTime < 0.035f) return;
            s._lastUiClickTime = Time.unscaledTime;
            s.PlayUiOrEventClip(s._uiClickClip, 0.72f, 1.0f);
        }

        public static void PlayEnhanceSuccess()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayUiOrEventClip(s._enhanceSuccessClip, 0.90f, 1.0f);
        }

        public static void PlayEnhanceFail()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayUiOrEventClip(s._enhanceFailClip, 0.82f, 1.0f);
        }

        public static void PlayPlayerDeath()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayUiOrEventClip(s._playerDeathClip, 0.92f, 1.0f);
        }

        public static void PlayPlayerRevive()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayUiOrEventClip(s._playerReviveClip, 0.88f, 1.0f);
        }

        public static void PlayPortalWarp()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayUiOrEventClip(s._portalWarpClip, 0.88f, 1.0f);
        }

        // === CÁC HÀM SFX DI CHUYỂN, TRỌN BỘ CHIÊU 3 HỆ & QUÁI VẬT ===

        public static void PlayFootstep(float speedMul = 1f)
        {
            var s = Ensure();
            if (s == null) return;
            float minGap = Mathf.Clamp(0.28f / Mathf.Max(0.75f, speedMul), 0.14f, 0.34f);
            if (Time.unscaledTime - s._lastFootstepTime < minGap) return;
            s._lastFootstepTime = Time.unscaledTime;
            s.PlayClip(s._footstepClip, 0.46f, 0.90f, 1.12f);
        }

        public static void PlayJump(int jumpStep)
        {
            var s = Ensure();
            if (s == null) return;
            if (jumpStep <= 1)
            {
                s.PlayClip(s._jumpClip, 0.78f, 0.96f, 1.06f);
            }
            else
            {
                float p = Mathf.Clamp(0.92f + (jumpStep - 2) * 0.075f, 0.92f, 1.24f);
                s.PlayClip(s._airStepBoomClip, 0.92f, p, p + 0.03f);
            }
        }

        public static void PlayDashBurst()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayClip(s._dashBurstClip, 0.94f, 0.94f, 1.08f);
        }

        // --- HỆ 1: TU LA (ASURA) ---
        public static void PlayAsuraFist(bool finisher)
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayClip(s._asuraFistClip, finisher ? 1.06f : 0.88f, finisher ? 0.84f : 0.95f, finisher ? 0.94f : 1.08f);
        }

        public static void PlayAsuraMeteorSlam()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayBossHeavyClip(s._asuraMeteorSlamClip, 1.08f, 0.94f, 1.04f);
        }

        public static void PlayAsuraSusanooAwaken()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayBossHeavyClip(s._asuraSusanooAwakenClip, 1.12f, 0.97f, 1.02f);
        }

        // --- HỆ 2: KIẾM THÁNH (BLADE SAINT) ---
        public static void PlayBladeJudgementCut()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayBossHeavyClip(s._bladeJudgementCutClip, 1.02f, 0.95f, 1.06f);
        }

        public static void PlayBladeDomainOpen()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayBossHeavyClip(s._bladeDomainOpenClip, 1.06f, 0.97f, 1.03f);
        }

        public static void PlayBladeRiftSever()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayBossHeavyClip(s._bladeRiftSeverClip, 1.16f, 0.96f, 1.02f);
        }

        // --- HỆ 3: LONG TỘC (DRAGONKIN) ---
        public static void PlayDragonkinFireClaw()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayClip(s._dragonkinFireClawClip, 0.92f, 0.93f, 1.08f);
        }

        public static void PlayDragonkinBreathSurge()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayBossHeavyClip(s._dragonkinBreathSurgeClip, 1.05f, 0.95f, 1.04f);
        }

        public static void PlayDragonkinCannonBarrage()
        {
            var s = Ensure();
            if (s == null) return;
            s.PlayBossHeavyClip(s._dragonkinCannonBarrageClip, 1.10f, 0.96f, 1.03f);
        }

        // --- ÂM THANH QUÁI VẬT & BOSS THEO LOÀI ---
        private bool CanPlayMobSfx(Vector3 worldPos, out float distAtten)
        {
            distAtten = 1f;
            Transform p = ResolvePlayerTransform();
            if (p != null)
            {
                float d = Vector3.Distance(p.position, worldPos);
                if (d > 42f) return false;
                distAtten = Mathf.Clamp01(1f - (d - 8f) / 36f);
            }
            if (Time.unscaledTime - _lastMobSfxTime < 0.055f) return false;
            _lastMobSfxTime = Time.unscaledTime;
            return distAtten > 0.04f;
        }

        public static void PlayMobSkeletonClang(Vector3 pos)
        {
            var s = Ensure();
            if (s == null || !s.CanPlayMobSfx(pos, out float att)) return;
            s.PlayClip(s._mobSkeletonClangClip, 0.80f * att, 0.92f, 1.10f);
        }

        public static void PlayMobThunderZap(Vector3 pos)
        {
            var s = Ensure();
            if (s == null || !s.CanPlayMobSfx(pos, out float att)) return;
            s.PlayClip(s._mobThunderZapClip, 0.86f * att, 0.94f, 1.08f);
        }

        public static void PlayMobFlameSpray(Vector3 pos)
        {
            var s = Ensure();
            if (s == null || !s.CanPlayMobSfx(pos, out float att)) return;
            s.PlayClip(s._mobFlameSprayClip, 0.84f * att, 0.92f, 1.08f);
        }

        public static void PlayMobWraithScythe(Vector3 pos)
        {
            var s = Ensure();
            if (s == null || !s.CanPlayMobSfx(pos, out float att)) return;
            s.PlayClip(s._mobWraithScytheClip, 0.88f * att, 0.93f, 1.07f);
        }

        public static void PlayMobGolemCrush(Vector3 pos)
        {
            var s = Ensure();
            if (s == null || !s.CanPlayMobSfx(pos, out float att)) return;
            s.PlayBossHeavyClip(s._mobGolemCrushClip, 0.96f * att, 0.90f, 1.04f);
        }

        public static void PlayMobDeathBurst(Vector3 pos, bool isBoss)
        {
            var s = Ensure();
            if (s == null) return;
            if (isBoss)
            {
                s.PlayBossHeavyClip(s._mobDeathBurstClip, 1.10f, 0.82f, 0.92f);
                return;
            }
            if (!s.CanPlayMobSfx(pos, out float att)) return;
            s.PlayClip(s._mobDeathBurstClip, 0.85f * att, 0.92f, 1.08f);
        }
    }
}
