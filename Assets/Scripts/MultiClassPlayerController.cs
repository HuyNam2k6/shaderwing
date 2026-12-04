using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Shaderwing.Procedural;

namespace Shaderwing
{
    public enum HeroClass
    {
        TuLa,       // Hệ Tu La (Asura - Đánh tay + Thiên Thạch + Susanoo)
        KiemThanh,  // Hệ Kiếm Thánh (Blade Master - Kiếm phát sáng + Thập Tự Trảm + Thiên Kiếm Trận)
        LongToc     // Hệ Long Tộc (Dragonkin - Sừng & Cánh Rồng + Cầu Lửa + 3 Rồng Hộ Vệ)
    }

    /// <summary>
    /// Nhân vật Player 3 Hệ (Tu La / Kiếm Thánh / Long Tộc) dùng New Input System & Raycast Ground Check.
    /// Nhấn R để đổi hệ và đổi toàn bộ ngoại hình nhân vật ngay lập tức.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(PlayerStats))]
    [RequireComponent(typeof(SusanooController))]
    public class MultiClassPlayerController : MonoBehaviour
    {
        [Header("Hệ hiện tại (Nhấn R để đổi)")]
        public HeroClass currentClass = HeroClass.TuLa;

        [Header("Di chuyển & Vật lý Raycast")]
        public float moveSpeed = 9f;
        public float jumpForce = 10f;
        public float jumpPowerMultiplier = 1.28f;
        public int maxJumps = 5;
        public float gravity = -24f;
        public float cameraDistance = 17.5f;
        public float cameraHeight = 3.2f;
        public float mobileFieldOfView = 76f;

        private const string BodyContainerName = "__PlayerVisualBody";
        private static readonly string[] JumpBtnLabels = { "NHẢY", "NHẢY\n2/5", "NHẢY\n3/5", "KHÔNG\nBỘ 4/5", "KHÔNG\nBỘ 5/5" };
        private static readonly string[] JumpBtnLabelsEn = { "JUMP", "JUMP\n2/5", "JUMP\n3/5", "AIR\nSTEP 4/5", "AIR\nSTEP 5/5" };
        private bool _isSettingsOpen;
        private bool _isLanguagePickerOpen;
        private float _fpsSmoothed = 60f;
        private static string L(string vi, string en) => GameSettingsManager.L(vi, en);

        private PlayerStats _stats;
        private SusanooController _susanoo;
        private BladeMasterController _bladeMaster;
        private AirStepAndClassVfx _classVfx;
        private Transform _bodyRoot;
        private Transform _upperBodyPivot, _headPivot;
        private Transform _leftArmPivot, _rightArmPivot, _leftLegPivot, _rightLegPivot;
        private GameObject _handSwordRoot;
        private Transform _camTransform;

        private float _verticalVelocity;
        private bool _isGrounded;
        private bool _isBusyInSkill;
        private int _jumpCount;
        private float _skyWalkKickTimer;
        private int _skyWalkKickSide;
        private float _walkTime;
        private int _comboStep;
        private float _lastAttackTime;
        private int _susanooSlashStep;
        private float _lastSusanooSlashTime = -10f;
        private float _lastSusanooFlameTime = -10f;
        private int _susanooFlameTriggeredFrame = -1;
        private float _lastBladeSlashTime = -10f;
        private float _lastJudgementCutTime = -10f;
        private int _bladeComboTriggeredFrame = -1;
        private float _lastAsuraPunchTime = -10f;
        private float _lastAsuraBurstTime = -10f;
        private int _asuraComboTriggeredFrame = -1;
        private float _lastDragonAttackTime = -10f;
        private float _lastDragonBreathTime = -10f;
        private int _dragonComboTriggeredFrame = -1;
        private int _guardianFireIndex;
        private float _camYaw;
        private float _camPitch = 24f;
        private float _switchBannerTimer;
        private string _statusBannerText;
        private float _statusBannerTimer;

        private bool _isChannelingMeteor;
        private bool _isChannelingVanKiem;
        private bool _isRidingDragon;
        private float _meteorChargeTime;
        private float _meteorCurrentDamage;
        private Coroutine _meteorCoroutine;
        private GameObject _meteorChargeOrb;
        private GameObject _meteorRedZone;
        private float _vanKiemChargeTime;
        private Coroutine _vanKiemAimCoroutine;
        private GameObject _vanKiemTargetZone;
        private bool _isAimingDragonBarrage;
        private bool _isDragonBarrageLaunching;
        private float _dragonBarrageCooldown;
        private float _skill1Cooldown;
        private float _skill1MaxCooldown = 3.5f;
        private float _skill2Cooldown;
        private float _skill2MaxCooldown = 6.0f;
        private float _thirdSkillCooldown;
        private float _thirdSkillMaxCooldown = 4.0f;
        private ThirdSkillVfxSystem _thirdSkillVfx;
        private bool _isAimingThirdSkillKey;
        private Vector3 _thirdSkillAimWorldPos;
        private bool _hasThirdSkillAimPos;

        // Cơ chế Kiếm Thánh bật Chiêu L: tích 3 đòn đánh trúng mới mở nút Thứ Nguyên Trảm tại nút K + Cơ thể phát sáng rực rỡ
        private int _kiemThanhDomainHitStacks;
        private int _kiemThanhAttackSeqCounter;
        private int _lastCountedKiemThanhAttackSeq = -1;
        private float _kiemThanhHiddenReadyTime = -10f;
        private const float KiemThanhHiddenWindowSec = 8.0f;
        private bool _bodyGlowActive;
        private Renderer[] _cachedBodyRenderers;
        private Vector3 _dragonBarrageAimPos;
        private GameObject _dragonBarrageReticle;
        private float _currentRideCamBonus;
        private readonly CharacterWardrobe _wardrobe = new CharacterWardrobe();
        private bool _isWardrobeOpen;
        private bool _isSkillPanelOpen;
        private int _skillPanelTabIndex; // 0 = Chiêu Thức, 1 = Bị Động, 2 = Thiên Phú
        private int _lastSkillPanelToggleFrame = -10;
        private float _wardrobeYawOffset;
        private float _wardrobeZoomTilt;
        private Quaternion _wardrobeSavedRot;
        private GameObject _wardrobePreviewLight;
        private bool _isDraggingWardrobeRotate;
        private Vector2 _wardrobeLastDragPos;
        private Vector2 _wardrobeJoyInput;
        private bool _isDraggingWardrobeJoyMouse;
        private int _wardrobeJoyTouchId = -1;
        private int _lastWardrobeToggleFrame = -1;
        private int _wardrobeTabIndex;
        private string _wardrobeSearchText = "";
        private int _wardrobeSelectedSlot = -1;
        private Vector2 _wardrobeScrollPos;
        private bool _wardrobeAutoRotate;
        private bool _wardrobeSortPreferRed;
        private Texture2D _roundedBoxTex;

        private float _shakeTimer;
        private float _shakeMagnitude;

        private class GuardianDragonAgent
        {
            public PooledDragon Pooled;
            public GameObject Root;
            public Transform[] Segments;
            public float AttackCooldown;
            public float SpawnAge;
            public float TargetScale = 0.98f;
            public float WavePhaseOffset;
        }

        private class PooledDragon
        {
            public GameObject Root;
            public Transform Head;
            public Transform[] Segments;
            public Light AuraLight;
            public ParticleSystem TrailPs;
            public bool LightActive;
            public bool TrailActive;
        }

        private class BudgetToken : MonoBehaviour
        {
            public bool CountLight;
            public bool CountTrail;

            private void OnDestroy()
            {
                if (CountLight) _activeAuraLights = Mathf.Max(0, _activeAuraLights - 1);
                if (CountTrail) _activeTrailSystems = Mathf.Max(0, _activeTrailSystems - 1);
            }
        }

        public static readonly List<MultiClassPlayerController> ActivePlayers = new List<MultiClassPlayerController>();
        private static readonly Dictionary<string, Material> _sharedMatCache = new Dictionary<string, Material>();
        private static readonly Stack<PooledDragon> _dragonPool = new Stack<PooledDragon>();
        private const int DragonSegCount = 14;
        private const float DragonSegSpacing = 0.62f;
        private const float DragonHeadBaseZ = 1.92f;

        private static Mesh _dragonHeadMesh;
        private static Material[] _dragonHeadMats;
        private static Mesh[] _dragonSegMeshes;
        private static Material[][] _dragonSegMats;
        private static Material _sharedEmberParticleMat;

        // Cached Procedural VFX Meshes cho Long Ấn Triệu Hồi sắc nét đa sắc
        private static Mesh _vfxHollowRingMesh;
        private static Mesh _vfxRuneRingMesh;
        private static Mesh _vfxOctagramMesh;
        private static Mesh _vfxHelixRibbonMesh;
        private static Mesh _vfxDiamondShardMesh;
        private static Mesh _vfxPortalDiscMesh;

        private static int _activeAuraLights;
        private static int _activeTrailSystems;
        private static int _activePhantomDragons;
        private static int _activeExplosions;

        private const int MaxActiveAuraLights = 6;
        private const int MaxActiveTrailSystems = 12;
        private const int MaxActivePhantomDragons = 18;
        private const int MaxActiveExplosions = 8;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticDragonAndVfxPools()
        {
            ActivePlayers.Clear();
            _sharedMatCache.Clear();
            _dragonPool.Clear();
            _dragonHeadMesh = null;
            _dragonHeadMats = null;
            _dragonSegMeshes = null;
            _dragonSegMats = null;
            _sharedEmberParticleMat = null;
            _vfxHollowRingMesh = null;
            _vfxRuneRingMesh = null;
            _vfxOctagramMesh = null;
            _vfxHelixRibbonMesh = null;
            _vfxDiamondShardMesh = null;
            _vfxPortalDiscMesh = null;
            _activeAuraLights = 0;
            _activeTrailSystems = 0;
            _activePhantomDragons = 0;
            _activeExplosions = 0;
        }

        [Header("Mobile Joystick & HUD")]
        public bool showMobileControls = true;

        private Vector2 _joystickInput;
        private bool _isDraggingJoystickMouse;
        private int _joystickTouchId = -1;
        private int _cameraTouchId = -1;
        private int _atkTouchId = -1;
        private int _skillTouchId = -1;
        private int _ultTouchId = -1;
        private int _comboTouchId = -1;
        private bool _isDraggingAtkMouse;
        private bool _isDraggingSkillMouse;
        private bool _isDraggingUltMouse;
        private bool _isDraggingComboMouse;
        private bool _atkDragMoved;
        private Vector2 _atkAimInput;
        private Vector2 _skillAimInput;
        private Vector2 _ultAimInput;
        private Vector2 _comboAimInput;
        private bool _isSkillBtnHeld;
        private bool _skillBtnPressedThisFrame;
        private bool _isAttackBtnHeld;
        private bool _sprintToggle;
        private bool _pointerUsedByUI;
        private Texture2D _circleTex;
        private Texture2D _ringTex;
        private readonly Dictionary<string, Texture2D> _skillIconCache = new Dictionary<string, Texture2D>();

        private Texture2D GetClassSkillIcon(string slotKey)
        {
            string prefix = currentClass == HeroClass.KiemThanh ? "kiem"
                          : currentClass == HeroClass.LongToc ? "long"
                          : "tula";
            string key = $"{prefix}_{slotKey}";
            if (!_skillIconCache.TryGetValue(key, out Texture2D tex))
            {
                tex = Resources.Load<Texture2D>($"SkillIcons/{key}");
                _skillIconCache[key] = tex;
            }
            return tex;
        }

        private readonly List<GuardianDragonAgent> _guardianDragons = new List<GuardianDragonAgent>();
        private PooledDragon _activeMountDragon;
        private float _dragonUltTimer;

        private void ResetMobileDragInputs()
        {
            _joystickTouchId = -1;
            _cameraTouchId = -1;
            _atkTouchId = -1;
            _skillTouchId = -1;
            _ultTouchId = -1;
            _comboTouchId = -1;
            _isDraggingJoystickMouse = false;
            _isDraggingAtkMouse = false;
            _isDraggingSkillMouse = false;
            _isDraggingUltMouse = false;
            _isDraggingComboMouse = false;
            _atkDragMoved = false;
            _atkAimInput = Vector2.zero;
            _skillAimInput = Vector2.zero;
            _ultAimInput = Vector2.zero;
            _comboAimInput = Vector2.zero;
            _isAttackBtnHeld = false;
            _isSkillBtnHeld = false;
            _isAimingThirdSkillKey = false;
            _hasThirdSkillAimPos = false;
            if (_thirdSkillVfx != null)
                _thirdSkillVfx.UpdateTargetReticle(false, Vector3.zero, Color.white);
            if (_classVfx != null)
                _classVfx.UpdateAimIndicator(false, transform.position, transform.forward, Color.white);
        }

        private void OnEnable()
        {
            if (Application.isPlaying && !ActivePlayers.Contains(this))
                ActivePlayers.Add(this);
            BuildCharacterForClass(currentClass);
            if (Application.isPlaying && _bladeMaster != null)
                _bladeMaster.SetEquippedVisible(currentClass == HeroClass.KiemThanh && _bladeMaster.IsDomainActive);
        }

        private void OnDisable()
        {
            ActivePlayers.Remove(this);
            ResetMobileDragInputs();
            if (_bladeMaster != null) _bladeMaster.SetEquippedVisible(false);
            if (_isChannelingVanKiem) CancelVanKiemAiming();
            if (_stats != null)
            {
                _stats.SetSusanooBuff(false);
                _stats.SetBladeDomainBuff(false);
                _stats.SetDragonSpiritBuff(false);
                _stats.hideHud = false;
            }
            ClearOrbitDragons();
            if (_activeMountDragon != null)
            {
                ReleaseEasternDragon(_activeMountDragon);
                _activeMountDragon = null;
            }
            if (_wardrobePreviewLight != null)
            {
                Destroy(_wardrobePreviewLight);
                _wardrobePreviewLight = null;
            }
            _isWardrobeOpen = false;
            GameFlowAndMenuUI.OnImmediateRespawnRequested -= HandleImmediateRespawnFromUI;
        }

        private void HandleImmediateRespawnFromUI()
        {
            if (_isPlayerDowned)
                RespawnAtMapStart();
        }

        private AirStepAndClassVfx EnsureClassVfx()
        {
            if (_classVfx == null)
                _classVfx = GetComponent<AirStepAndClassVfx>() ?? gameObject.AddComponent<AirStepAndClassVfx>();
            return _classVfx;
        }

        private void Start()
        {
            if (!Application.isPlaying) return;
            _stats = GetComponent<PlayerStats>();
            _susanoo = GetComponent<SusanooController>();
            _bladeMaster = GetComponent<BladeMasterController>() ?? gameObject.AddComponent<BladeMasterController>();
            _classVfx = GetComponent<AirStepAndClassVfx>() ?? gameObject.AddComponent<AirStepAndClassVfx>();
            if (Camera.main != null)
            {
                _camTransform = Camera.main.transform;
                Camera.main.fieldOfView = mobileFieldOfView;
            }
            _wardrobe.Load();
            if (PlayerPrefs.HasKey(ScenePortalTransition.PrefActiveHeroClass))
            {
                int savedClass = PlayerPrefs.GetInt(ScenePortalTransition.PrefActiveHeroClass, (int)currentClass);
                if (savedClass >= 0 && savedClass <= 2)
                    currentClass = (HeroClass)savedClass;
            }
            BuildCharacterForClass(currentClass);
            _bladeMaster.SetEquippedVisible(false);
            InitMobileHUDTextures();
            var activeMap = ProceduralSkyIslandMap.ActiveInstance ?? FindAnyObjectByType<ProceduralSkyIslandMap>();
            _mapSpawnPoint = activeMap != null ? activeMap.GetMapSpawnPoint() : transform.position;
            SnapToGround();
            WorldNpcHubManager.EnsureInitialized(this, _stats);
            BossHudOverlay.EnsureInstance();
            MinimapCompassUI.SetPlayer(transform, _camTransform);
            QuestProgressSystem.EnsureInstance();
            QuestProgressSystem.NotifyClassSwitched(currentClass);
            GameFlowAndMenuUI.EnsureInstance();
            GameFlowAndMenuUI.OnImmediateRespawnRequested -= HandleImmediateRespawnFromUI;
            GameFlowAndMenuUI.OnImmediateRespawnRequested += HandleImmediateRespawnFromUI;
            MultiLayerCombatVfx.PrewarmAll(4, 3, 8);
        }

        private Vector3 _mapSpawnPoint;
        private float _lavaBurnTimer;
        private float _lavaDamageTickTimer;
        private float _lavaFlameVfxTimer;
        private bool _isStandingInLava;
        private float _respawnBannerTimer;
        private string _respawnBannerText = "";

        private bool _isPlayerDowned;
        private float _downedRespawnTimer;

        private void UpdateLavaBurnAndRespawn()
        {
            if (_stats == null || ScenePortalTransition.IsTransitioning) return;

            if (_respawnBannerTimer > 0f)
                _respawnBannerTimer = Mathf.Max(0f, _respawnBannerTimer - Time.unscaledDeltaTime);

            // Trạng thái GỤC NGÃ kiểu Free Fire: nằm trên đất 2 giây (vẫn xoay camera quan sát xung quanh), sau đó tự động hồi sinh về điểm xuất phát!
            if (_isPlayerDowned)
            {
                _stats.isLavaBurning = false;
                _stats.lavaBurnIntensity = 0f;
                _downedRespawnTimer -= Time.unscaledDeltaTime;
                if (_downedRespawnTimer <= 0f)
                    RespawnAtMapStart();
                return;
            }

            var map = ProceduralSkyIslandMap.ActiveInstance;
            bool inLava = map != null && map.IsWorldPosInLava(transform.position);
            _isStandingInLava = inLava;

            if (inLava)
            {
                _lavaBurnTimer = 2.2f;
                // Đỡ nhẹ tốc độ chìm trong dung nham để nhân vật dễ nhảy / Khinh Công thoát lên bờ
                if (_verticalVelocity < -4.5f)
                    _verticalVelocity = -4.5f;
            }

            if (_lavaBurnTimer > 0f)
            {
                _lavaBurnTimer = Mathf.Max(0f, _lavaBurnTimer - Time.deltaTime);
                _stats.isLavaBurning = true;
                _stats.lavaBurnIntensity = inLava ? 1f : Mathf.Clamp01(_lavaBurnTimer / 2.2f);

                _lavaDamageTickTimer -= Time.deltaTime;
                if (_lavaDamageTickTimer <= 0f)
                {
                    _lavaDamageTickTimer = 0.45f;
                    float pct = inLava ? 0.075f : 0.03f; // 7.5% HP/nhịp khi ở trong dung nham, 3% khi cháy âm ỉ trên bờ
                    float burnDmg = Mathf.Max(15f, _stats.maxHp * pct);
                    _stats.TakeTrueDamage(burnDmg);
                    if (inLava) TriggerCameraShake(0.10f, 0.09f);
                }

                _lavaFlameVfxTimer -= Time.deltaTime;
                if (_lavaFlameVfxTimer <= 0f)
                {
                    _lavaFlameVfxTimer = inLava ? 0.14f : 0.24f;
                    SpawnLavaBurnFlameBurst(inLava ? 4 : 2);
                }
            }
            else
            {
                _stats.isLavaBurning = false;
                _stats.lavaBurnIntensity = 0f;
                _lavaDamageTickTimer = 0f;
            }

            // Rơi vực sâu ngoài bản đồ -> Hồi sinh ngay lập tức
            if (transform.position.y < -24f)
            {
                RespawnAtMapStart();
                return;
            }

            // Chết (HP về 0) -> Ngã gục nằm xuống đất 2s (vẫn quan sát camera tự do như Free Fire) rồi tự hồi sinh về điểm xuất phát!
            if (_stats.currentHp <= 0f)
            {
                EnterPlayerDownedState();
            }
        }

        private void EnterPlayerDownedState()
        {
            _isPlayerDowned = true;
            _downedRespawnTimer = 2.0f;
            _lavaBurnTimer = 0f;
            _lavaDamageTickTimer = 0f;
            _isStandingInLava = false;
            _verticalVelocity = 0f;
            _isBusyInSkill = false;
            ResetMobileDragInputs();
            ClearOrbitDragons();

            // Tạo tư thế ngã nằm ngang trên mặt đất
            if (_bodyRoot != null)
            {
                _bodyRoot.localPosition = new Vector3(0f, 0.32f, 0f);
                _bodyRoot.localRotation = Quaternion.Euler(-86f, 0f, 10f);
            }
            TriggerCameraShake(0.22f, 0.28f);
            GameFlowAndMenuUI.NotifyPlayerDowned(_downedRespawnTimer);
        }

        private void RespawnAtMapStart()
        {
            var map = ProceduralSkyIslandMap.ActiveInstance ?? FindAnyObjectByType<ProceduralSkyIslandMap>();
            Vector3 targetSpawn = map != null ? map.GetMapSpawnPoint() : _mapSpawnPoint;

            _isPlayerDowned = false;
            _downedRespawnTimer = 0f;
            _lavaBurnTimer = 0f;
            _lavaDamageTickTimer = 0f;
            _isStandingInLava = false;
            _verticalVelocity = 0f;
            _classPassiveStacks = 0;
            _classPassiveTimer = 0f;
            _dragonDoubleCastArmed = false;
            SyncTuLaPassiveHpBonus();
            ResetMobileDragInputs();

            // Dựng đứng lại nhân vật bình thường
            if (_bodyRoot != null)
            {
                _bodyRoot.localPosition = Vector3.zero;
                _bodyRoot.localRotation = Quaternion.identity;
            }

            if (_stats != null)
                _stats.FullRestoreOnRespawn();
            GameFlowAndMenuUI.NotifyPlayerRevived();

            transform.position = targetSpawn;
            transform.rotation = Quaternion.identity;
            SnapToGround();

            bool isMap2 = ProceduralSkyIslandMap.IsVolcanicMap2;
            _respawnBannerText = isMap2
                ? L("🔥 Đã tự động hồi sinh tại điểm xuất phát Map 2 (Xích Viêm Cổ Thành).",
                    "🔥 Respawned at Map 2 starting point (Volcanic Citadel).")
                : L("🌸 Đã tự động hồi sinh tại điểm xuất phát Map 1 (Đảo Anh Đào).",
                    "🌸 Respawned at Map 1 starting point (Sakura Island).");
            _respawnBannerTimer = 3.2f;
        }

        private void SpawnLavaBurnFlameBurst(int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 offset = new Vector3(
                    UnityEngine.Random.Range(-0.55f, 0.55f),
                    UnityEngine.Random.Range(0.15f, 1.35f),
                    UnityEngine.Random.Range(-0.55f, 0.55f));
                Color flameCol = (i % 2 == 0) ? new Color(1.0f, 0.34f, 0.05f) : new Color(1.0f, 0.78f, 0.14f);
                var go = CreateEmissivePrimitive(
                    PrimitiveType.Cube,
                    "LavaBurnFlame",
                    transform.position + offset,
                    Vector3.one * UnityEngine.Random.Range(0.16f, 0.30f),
                    flameCol,
                    flameCol * 2.6f);
                StartCoroutine(AnimateLavaFlameParticle(go));
            }
        }

        private IEnumerator AnimateLavaFlameParticle(GameObject go)
        {
            if (go == null) yield break;
            float dur = UnityEngine.Random.Range(0.32f, 0.55f);
            float t = 0f;
            Vector3 vel = new Vector3(
                UnityEngine.Random.Range(-0.9f, 0.9f),
                UnityEngine.Random.Range(2.2f, 4.2f),
                UnityEngine.Random.Range(-0.9f, 0.9f));
            Vector3 startScale = go.transform.localScale;
            while (t < dur && go != null)
            {
                t += Time.deltaTime;
                go.transform.position += vel * Time.deltaTime;
                go.transform.Rotate(160f * Time.deltaTime, 220f * Time.deltaTime, 0f);
                go.transform.localScale = startScale * Mathf.Clamp01(1f - t / dur);
                yield return null;
            }
            if (go != null) Destroy(go);
        }

        private void Update()
        {
            if (!Application.isPlaying) return;

            if (Time.unscaledDeltaTime > 0.0001f)
            {
                float curFps = 1f / Time.unscaledDeltaTime;
                _fpsSmoothed = Mathf.Lerp(_fpsSmoothed, curFps, Mathf.Clamp01(Time.unscaledDeltaTime * 6f));
            }

            if (ScenePortalTransition.IsTransitioning || GameFlowAndMenuUI.IsMainMenuOpen)
            {
                _joystickInput = Vector2.zero;
                _pointerUsedByUI = true;
                return;
            }

            UpdateLavaBurnAndRespawn();

            // KHI WORLD BOSS RỒNG XUẤT HIỆN TRÊN MAP 1: Tự đóng bảng phụ, đứng yên an toàn & chiếu Camera toàn Map 1 vào con Rồng!
            if (ProceduralEnemy.IsMap1DragonIntroActive)
            {
                if (_isWardrobeOpen) ToggleWardrobe();
                if (_isSkillPanelOpen) ToggleSkillPanel();
                if (_isSettingsOpen) ToggleSettingsPanel();
                if (WorldNpcHubManager.IsAnyNpcPanelOpen) WorldNpcHubManager.CloseAllNpcPanels();
                if (_stats != null && _stats.IsAnyPopupOpen) _stats.activePopup = PlayerStats.HudPopupKind.None;

                ResetMobileDragInputs();
                _joystickInput = Vector2.zero;
                _pointerUsedByUI = true;

                UpdateRedGearAmbientVfx();
                UpdateClassPassiveState();
                UpdateDomainBodyGlowAndSusanooStats();
                UpdateOrbitDragons();
                HandleCamera();
                return;
            }

            if (_isSettingsOpen || _isSkillPanelOpen || WorldNpcHubManager.IsAnyNpcPanelOpen || (_stats != null && _stats.IsAnyPopupOpen))
            {
                _joystickInput = Vector2.zero;
                _pointerUsedByUI = true;
                var kbModal = Keyboard.current;
                if (kbModal != null && kbModal.escapeKey.wasPressedThisFrame)
                {
                    if (_isSettingsOpen) ToggleSettingsPanel();
                    else if (_isSkillPanelOpen) ToggleSkillPanel();
                    else if (WorldNpcHubManager.IsAnyNpcPanelOpen) WorldNpcHubManager.CloseAllNpcPanels();
                    else if (_stats != null) _stats.activePopup = PlayerStats.HudPopupKind.None;
                }
                return;
            }

            if (_isWardrobeOpen)
            {
                UpdateWardrobePreviewMode();
                UpdateRedGearAmbientVfx();
            UpdateClassPassiveState();
                return;
            }

            UpdateRedGearAmbientVfx();
            UpdateClassPassiveState();

            if (_switchBannerTimer > 0f)
                _switchBannerTimer -= Time.deltaTime;

            if (currentClass == HeroClass.KiemThanh && _handSwordRoot != null)
            {
                bool showHandSword = _bladeMaster == null || !_bladeMaster.IsDomainActive;
                if (_handSwordRoot.activeSelf != showHandSword)
                    _handSwordRoot.SetActive(showHandSword);
            }
            if (_statusBannerTimer > 0f)
                _statusBannerTimer -= Time.deltaTime;

            UpdateDomainBodyGlowAndSusanooStats();

            if (IsSusanooActive() && _stats != null)
                _stats.GainEnergy(3.5f * Time.deltaTime);

            _skillBtnPressedThisFrame = false;
            _pointerUsedByUI = false;

            // Chặn tuyệt đối xuyên click chuột vào bất kỳ nút HUD nào (Vàng, Kim Cương, Cài Đặt, 4 nút góc phải, Đấu Boss, Túi Đồ, Kỹ Năng)!
            var curMouseCheck = Mouse.current;
            if (curMouseCheck != null)
            {
                Vector2 mPos = curMouseCheck.position.ReadValue();
                Vector2 guiM = new Vector2(mPos.x, Screen.height - mPos.y);
                float hudScale = Mathf.Clamp(Mathf.Min(Screen.width / 1280f, Screen.height / 720f), 0.72f, 1.30f);
                if (IsPointOverAnyHudButton(guiM, hudScale))
                    _pointerUsedByUI = true;
            }

            if (_isPlayerDowned)
            {
                // Đang gục ngã nằm trên đất 2s: khóa di chuyển & đánh, vẫn xoay camera tự do quan sát xung quanh!
                HandleCamera();
                return;
            }

            UpdateOrbitDragons();
            if (showMobileControls) UpdateMobileControlsInput();
            UpdateLiveSkillAimVisuals();
            HandleInput();
            HandleMovementAndRaycastPhysics();
            HandleCamera();
        }

        private bool TryGetWorldDirFromStick(Vector2 stick, out Vector3 worldDir)
        {
            if (stick.sqrMagnitude < 0.04f)
            {
                worldDir = Vector3.zero;
                return false;
            }
            Vector3 camFwd = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
            Vector3 camRight = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;
            worldDir = camFwd * stick.y + camRight * stick.x;
            worldDir.y = 0f;
            if (worldDir.sqrMagnitude < 0.001f)
                return false;
            worldDir.Normalize();
            return true;
        }

        private bool TryFindNearestEnemyDirection(float maxRange, out Vector3 enemyDir)
        {
            enemyDir = Vector3.zero;
            var enemies = ProceduralEnemy.ActiveEnemies;
            if (enemies == null || enemies.Count == 0) return false;

            Vector3 myPos = transform.position;
            Vector3 charFwd = transform.forward;
            charFwd.y = 0f;
            if (charFwd.sqrMagnitude > 0.001f) charFwd.Normalize();
            else charFwd = Vector3.forward;

            Vector3 camFwd = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
            camFwd.y = 0f;
            if (camFwd.sqrMagnitude > 0.001f) camFwd.Normalize();
            else camFwd = charFwd;

            ProceduralEnemy bestFront = null;
            float bestFrontScore = float.MaxValue;
            ProceduralEnemy bestRearClose = null;
            float bestRearScore = float.MaxValue;

            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;

                Vector3 diff = e.transform.position - myPos;
                diff.y = 0f;
                float rawDist = diff.magnitude;
                if (rawDist < 0.02f)
                {
                    // Đứng trùng sát tâm Boss/quái -> giữ nguyên hướng đang nhìn thẳng vào nó, tuyệt đối không lật ngược 180 độ!
                    enemyDir = charFwd;
                    return true;
                }

                Vector3 dirToE = diff / rawDist;
                float dotCam = Vector3.Dot(camFwd, dirToE);
                float dotChar = Vector3.Dot(charFwd, dirToE);
                float bestDot = Mathf.Max(dotCam, dotChar);

                // Cộng tầm nhận diện rộng cho Boss để đứng xa 18..36m nhìn về Boss bấm đánh không bị hụt tầm rồi quay lưng về sau!
                float bossBonus = e.IsBoss ? (12f + e.HitRadius) : 0f;
                float effRange = maxRange + bossBonus;
                if (rawDist > effRange) continue;

                float surfDist = Mathf.Max(0.2f, rawDist - e.HitRadius);

                if (bestDot >= -0.08f)
                {
                    // Mục tiêu đang ở phía trước mặt hoặc góc nhìn Camera -> ưu tiên tuyệt đối (Boss trước mặt được ưu tiên thêm!)
                    float alignFactor = Mathf.Lerp(1.55f, 0.42f, Mathf.Clamp01((bestDot + 0.1f) / 1.1f));
                    float bossWeight = e.IsBoss ? 0.68f : 1.0f;
                    float score = surfDist * alignFactor * bossWeight;
                    if (score < bestFrontScore)
                    {
                        bestFrontScore = score;
                        bestFront = e;
                    }
                }
                else if (surfDist <= 6.0f)
                {
                    // Chỉ khi hoàn toàn KHÔNG có bất kỳ Boss/quái nào ở phía trước mới xét quái áp sát ngay sau lưng (<= 6m)
                    if (surfDist < bestRearScore)
                    {
                        bestRearScore = surfDist;
                        bestRearClose = e;
                    }
                }
            }

            ProceduralEnemy chosen = bestFront != null ? bestFront : bestRearClose;
            if (chosen == null) return false;

            Vector3 toBest = chosen.transform.position - myPos;
            toBest.y = 0f;
            if (toBest.sqrMagnitude < 0.0004f)
            {
                enemyDir = charFwd;
                return true;
            }
            enemyDir = toBest.normalized;
            return true;
        }

        private Vector3 ResolveSkillAimDirection(Vector2 primaryStick)
        {
            if (TryGetWorldDirFromStick(primaryStick, out Vector3 primaryDir))
                return primaryDir;

            // Tầm khóa mục tiêu tự động rộng chuẩn cho cả 3 Hệ (đặc biệt Long Tộc đánh xa 30m & Boss Rồng bay giữ cự ly 15..25m)
            float autoRange = currentClass == HeroClass.LongToc ? 30f
                            : (currentClass == HeroClass.KiemThanh
                                ? ((_bladeMaster != null && _bladeMaster.IsDomainActive) ? 28f : 20f)
                                : (IsSusanooActive() ? 24f : 18f));

            if (TryFindNearestEnemyDirection(autoRange, out Vector3 autoEnemyDir))
                return autoEnemyDir;
            if (TryGetWorldDirFromStick(_joystickInput, out Vector3 moveDir))
                return moveDir;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            return fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
        }

        private Vector3 GetKeyboardMoveOrForwardDir()
        {
            var kb = Keyboard.current;
            float h = _joystickInput.x;
            float v = _joystickInput.y;
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
            }
            if (TryGetWorldDirFromStick(new Vector2(h, v), out Vector3 moveDir))
                return moveDir;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            return fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
        }

        private void FaceDirectionImmediate(Vector3 flatDir)
        {
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(flatDir.normalized);
        }

        private void UpdateLiveSkillAimVisuals()
        {
            Color col = currentClass == HeroClass.TuLa ? new Color(1.0f, 0.24f, 0.12f)
                      : currentClass == HeroClass.KiemThanh ? ((_ultTouchId != -1 || _isDraggingUltMouse || (_bladeMaster != null && _bladeMaster.IsDomainActive))
                            ? new Color(0.78f, 0.92f, 1.0f)
                            : new Color(0.38f, 0.78f, 1.0f))
                      : new Color(1.0f, 0.62f, 0.12f);

            if (_ultTouchId != -1 || _isDraggingUltMouse)
            {
                Vector3 dir = TryGetWorldDirFromStick(_ultAimInput, out Vector3 ultDir) ? ultDir : ResolveSkillAimDirection(Vector2.zero);
                if (dir.sqrMagnitude > 0.001f && !_isBusyInSkill)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 22f * Time.deltaTime);
                EnsureClassVfx().UpdateAimIndicator(true, transform.position, dir, col, 8.5f);
                return;
            }

            if ((_skillTouchId != -1 || _isDraggingSkillMouse) &&
                TryGetWorldDirFromStick(_skillAimInput, out Vector3 skillDir) &&
                !_isChannelingMeteor && !_isChannelingVanKiem && !_isRidingDragon)
            {
                if (!_isBusyInSkill)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(skillDir), 22f * Time.deltaTime);
                EnsureClassVfx().UpdateAimIndicator(true, transform.position, skillDir, col, 7.0f);
                return;
            }

            if ((_atkTouchId != -1 || _isDraggingAtkMouse) && TryGetWorldDirFromStick(_atkAimInput, out Vector3 atkDir))
            {
                if (!_isBusyInSkill)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(atkDir), 22f * Time.deltaTime);
                EnsureClassVfx().UpdateAimIndicator(true, transform.position, atkDir, col, 5.5f);
                return;
            }

            if (_classVfx != null)
                _classVfx.UpdateAimIndicator(false, transform.position, transform.forward, col);
        }

        private void HandleInput()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (kb != null)
            {
                if (kb.rKey.wasPressedThisFrame)
                    CycleHeroClass();

                if (kb.bKey.wasPressedThisFrame)
                    TeleportToDragonBossArena();

                if (kb.tKey.wasPressedThisFrame)
                    CycleSkyTimeOfDay();

                if (kb.cKey.wasPressedThisFrame)
                    ToggleWardrobe();

                if (kb.uKey.wasPressedThisFrame)
                    ToggleSkillPanel();

                if (kb.escapeKey.wasPressedThisFrame && !GameFlowAndMenuUI.WasEscapeConsumedThisFrame)
                {
                    if (_isSkillPanelOpen) ToggleSkillPanel();
                    else if (_isWardrobeOpen) ToggleWardrobe();
                    else ToggleSettingsPanel();
                }

                if (_isSettingsOpen) return;

                if (kb.spaceKey.wasPressedThisFrame)
                    TriggerJump();

                if (kb.jKey.wasPressedThisFrame)
                    TriggerBasicAttack();

                if (kb.kKey.wasPressedThisFrame)
                    TriggerSkill();

                // Phím ';' trên PC: nhấn giữ ';' + di chuột để chọn vị trí Vòng Tâm Ngắm trên mặt đất, thả ';' (hoặc click chuột trái) là giáng chiêu!
                if (kb.semicolonKey.wasPressedThisFrame)
                {
                    if (!_isBusyInSkill && _thirdSkillCooldown <= 0f)
                        _isAimingThirdSkillKey = true;
                    else
                        TriggerComboSkill();
                }
                else if (_isAimingThirdSkillKey)
                {
                    var m = Mouse.current;
                    bool cancelAim = kb.escapeKey.wasPressedThisFrame || (m != null && m.rightButton.wasPressedThisFrame);
                    if (cancelAim)
                    {
                        _isAimingThirdSkillKey = false;
                        _hasThirdSkillAimPos = false;
                        if (_thirdSkillVfx != null) _thirdSkillVfx.UpdateTargetReticle(false, Vector3.zero, Color.white);
                    }
                    else if (kb.semicolonKey.wasReleasedThisFrame || (m != null && m.leftButton.wasPressedThisFrame))
                    {
                        _isAimingThirdSkillKey = false;
                        Vector3 targetPos = _hasThirdSkillAimPos ? _thirdSkillAimWorldPos : transform.position + transform.forward * 11f;
                        _hasThirdSkillAimPos = false;
                        if (_thirdSkillVfx != null) _thirdSkillVfx.UpdateTargetReticle(false, Vector3.zero, Color.white);
                        TriggerComboSkillAtPosition(targetPos);
                    }
                }

                if (kb.lKey.wasPressedThisFrame)
                {
                    if (currentClass == HeroClass.LongToc && _guardianDragons.Count > 0)
                    {
                        if (_isAimingDragonBarrage)
                            FireDragonBarrageAtCurrentReticle();
                        else if (_dragonBarrageCooldown <= 0f)
                            BeginKeyboardDragonBarrageAim();
                        else
                        {
                            _statusBannerText = L($"TAM LONG PHÁO HỒI CHIÊU ({_dragonBarrageCooldown:0.0}s)", $"TRI-DRAGON CANNON COOLDOWN ({_dragonBarrageCooldown:0.0}s)");
                            _statusBannerTimer = 0.8f;
                        }
                    }
                    else
                    {
                        // Bấm phím L trên bàn phím -> tự động hướng về quái gần nhất (không bị quay ngược khi đang đi lùi!)
                        Vector3 ultDir = TryFindNearestEnemyDirection(24f, out Vector3 enemyDirL)
                            ? enemyDirL
                            : GetKeyboardMoveOrForwardDir();
                        TriggerUltimate(ultDir);
                    }
                }

                if (kb.qKey.isPressed) _camYaw -= 100f * Time.deltaTime;
                if (kb.eKey.isPressed) _camYaw += 100f * Time.deltaTime;
            }

            if (mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame && !_pointerUsedByUI)
                    TriggerBasicAttack();

                if (mouse.rightButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _camYaw += delta.x * 0.28f;
                    _camPitch = Mathf.Clamp(_camPitch - delta.y * 0.24f, -45f, 82f);
                }

                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                    cameraDistance = Mathf.Clamp(cameraDistance - scrollY * 0.02f, 6f, 48f);
            }
        }

        private float _bossTrapTimer;
        private Vector3 _bossTrapCenter;
        private float _bossKnockbackTimer;
        private Vector3 _bossKnockbackVel;

        /// <summary>
        /// Nhốt chặt người chơi bên trong chiêu địa cầu (edplanet_implosion) của Boss Rồng trước khi phát nổ.
        /// </summary>
        public void ApplyBossTrap(Vector3 trapCenter, float duration)
        {
            if (_isPlayerDowned || duration <= 0f) return;
            _bossTrapCenter = trapCenter;
            _bossTrapTimer = Mathf.Max(_bossTrapTimer, duration);
            _bossKnockbackTimer = 0f;
            _verticalVelocity = 0f;
            _statusBannerText = L("⚠ BỊ NHỐT TRONG ĐỊA CẦU RỒNG — SẮP PHÁT NỔ!", "⚠ TRAPPED IN DRAGON SPHERE — EXPLODING!");
            _statusBannerTimer = Mathf.Max(1.2f, duration);
            TriggerCameraShake(0.18f, 0.14f);
        }

        /// <summary>
        /// Thả khỏi lồng và hất văng người chơi bay vòng cung ra xa sau vụ nổ của Boss.
        /// </summary>
        public void ApplyBossKnockback(Vector3 horizontalVelocity, float upwardVelocity, float duration)
        {
            if (_isPlayerDowned || duration <= 0f) return;
            _bossTrapTimer = 0f;
            _bossKnockbackVel = new Vector3(horizontalVelocity.x, 0f, horizontalVelocity.z);
            _bossKnockbackTimer = Mathf.Max(_bossKnockbackTimer, duration);
            _verticalVelocity = Mathf.Max(upwardVelocity, 6f);
            _isGrounded = false;
            _jumpCount = maxJumps;
            TriggerCameraShake(0.45f, 0.42f);
        }

        private void TriggerJump()
        {
            if (_isBusyInSkill || _bossTrapTimer > 0f || _bossKnockbackTimer > 0f) return;

            int jumpCap = Mathf.Max(1, maxJumps);
            float baseJump = jumpForce * Mathf.Max(0.8f, jumpPowerMultiplier);

            if (_isGrounded)
            {
                _jumpCount = 1;
                _verticalVelocity = baseJump;
                _isGrounded = false;
                ProceduralSfxManager.PlayJump(1);
                EnsureClassVfx().SpawnJumpVfx(transform.position, transform.forward, 1);
            }
            else if (_jumpCount < jumpCap)
            {
                _jumpCount = (_jumpCount <= 0) ? 2 : (_jumpCount + 1);
                if (_jumpCount > jumpCap) return;

                float airMul = (_jumpCount == 2) ? 0.96f
                             : (_jumpCount == 3) ? 0.98f
                             : (_jumpCount == 4) ? 1.02f
                             : 1.08f;
                _verticalVelocity = baseJump * airMul;
                _skyWalkKickTimer = 0.24f;
                _skyWalkKickSide = 1 - _skyWalkKickSide;

                ProceduralSfxManager.PlayJump(_jumpCount);
                EnsureClassVfx().SpawnJumpVfx(transform.position, transform.forward, _jumpCount);
                if (_jumpCount == 4) TriggerCameraShake(0.06f, 0.07f);
                else if (_jumpCount >= 5) TriggerCameraShake(0.09f, 0.12f);
            }
        }

        public void CycleHeroClass()
        {
            if (_isChannelingVanKiem) CancelVanKiemAiming();
            if (_isChannelingMeteor) CancelMeteorChanneling();
            ResetMobileDragInputs();

            int next = ((int)currentClass + 1) % 3;
            currentClass = (HeroClass)next;
            _comboStep = 0;
            _susanooSlashStep = 0;
            _lastSusanooSlashTime = -10f;
            _lastBladeSlashTime = -10f;
            _lastAsuraPunchTime = -10f;
            _lastDragonAttackTime = -10f;
            _switchBannerTimer = 2.5f;
            BuildCharacterForClass(currentClass);
            if (_bladeMaster != null)
                _bladeMaster.SetEquippedVisible(false);
            ProceduralSfxManager.PlayDashBurst();
            SpawnSwitchFlashVFX();
            QuestProgressSystem.NotifyClassSwitched(currentClass);
        }

        private void HandleMovementAndRaycastPhysics()
        {
            // 1. Đang bị Boss nhốt trong Địa Cầu (edplanet_implosion): giữ chặt tại tâm quả cầu cho đến lúc nổ!
            if (_bossTrapTimer > 0f)
            {
                _bossTrapTimer = Mathf.Max(0f, _bossTrapTimer - Time.deltaTime);
                Vector3 trapPos = transform.position;
                trapPos.x = Mathf.Lerp(trapPos.x, _bossTrapCenter.x, 14f * Time.deltaTime);
                trapPos.z = Mathf.Lerp(trapPos.z, _bossTrapCenter.z, 14f * Time.deltaTime);
                if (TryRaycastGround(trapPos.x, trapPos.y + 4f, trapPos.z, 12f, out RaycastHit trapHit))
                    trapPos.y = trapHit.point.y;
                transform.position = trapPos;
                _verticalVelocity = 0f;
                _isGrounded = true;
                return;
            }

            // 2. Đang bị vụ nổ hất văng ra xa: bay vòng cung theo vận tốc nổ + kiểm tra tường & mặt đất an toàn!
            if (_bossKnockbackTimer > 0f)
            {
                _bossKnockbackTimer = Mathf.Max(0f, _bossKnockbackTimer - Time.deltaTime);
                Vector3 kbPos = transform.position;
                Vector3 kbMove = _bossKnockbackVel * Time.deltaTime;
                int kbSteps = Mathf.Max(1, Mathf.CeilToInt(kbMove.magnitude / 0.45f));
                Vector3 kbStep = kbMove / kbSteps;
                for (int s = 0; s < kbSteps; s++)
                {
                    if (Mathf.Abs(kbStep.x) > 0.0001f && CanMoveHorizontal(kbPos, new Vector3(Mathf.Sign(kbStep.x), 0f, 0f), Mathf.Abs(kbStep.x)))
                        kbPos.x += kbStep.x;
                    if (Mathf.Abs(kbStep.z) > 0.0001f && CanMoveHorizontal(kbPos, new Vector3(0f, 0f, Mathf.Sign(kbStep.z)), Mathf.Abs(kbStep.z)))
                        kbPos.z += kbStep.z;
                }
                _bossKnockbackVel = Vector3.Lerp(_bossKnockbackVel, Vector3.zero, 1.25f * Time.deltaTime);

                float prevKbY = kbPos.y;
                _verticalVelocity += gravity * Time.deltaTime;
                kbPos.y += _verticalVelocity * Time.deltaTime;
                float kbOriginY = Mathf.Max(prevKbY, kbPos.y) + 1.25f;
                float kbRayDist = Mathf.Abs(prevKbY - kbPos.y) + 1.75f;
                if (TryRaycastGround(kbPos.x, kbOriginY, kbPos.z, kbRayDist, out RaycastHit kbHit) &&
                    _verticalVelocity <= 0f && kbPos.y <= kbHit.point.y + 0.15f && kbHit.point.y <= Mathf.Max(prevKbY, kbPos.y) + 1.20f)
                {
                    kbPos.y = kbHit.point.y;
                    _verticalVelocity = 0f;
                    _isGrounded = true;
                    _jumpCount = 0;
                    _bossKnockbackTimer = 0f;
                }
                transform.position = kbPos;
                return;
            }

            if (_isBusyInSkill) return;

            if (_skyWalkKickTimer > 0f)
                _skyWalkKickTimer = Mathf.Max(0f, _skyWalkKickTimer - Time.deltaTime);

            var kb = Keyboard.current;
            float h = _joystickInput.x;
            float v = _joystickInput.y;
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
            }

            Vector3 forward = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
            Vector3 right = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;
            Vector3 moveDir = forward * v + right * h;
            bool isMoving = moveDir.sqrMagnitude > 0.001f;
            if (isMoving) moveDir.Normalize();

            Vector3 pos = transform.position;
            if (isMoving)
            {
                // Sub-step + tách trục X/Z bằng Raycast đa tia (chống xuyên cây Anh Đào, cột nhà, vách đá & trượt mượt dọc tường)
                bool sprinting = _sprintToggle || (kb != null && kb.leftShiftKey.isPressed);
                float curSpeed = sprinting ? moveSpeed * 1.65f : moveSpeed;
                if (currentClass == HeroClass.KiemThanh && _bladeMaster != null && _bladeMaster.IsDomainActive)
                    curSpeed *= 2.55f; // Bật Chiêu L Kiếm Vực -> Tăng mạnh tốc chạy (+155%) lướt siêu mượt!
                else if (IsSusanooActive())
                    curSpeed *= 1.15f;
                else if (currentClass == HeroClass.LongToc && _guardianDragons.Count > 0)
                    curSpeed *= 1.15f;
                // Nội tại Tu La (bị đánh trúng tích 5 chấm -> tối đa +20% Tốc Chạy!)
                if (currentClass == HeroClass.TuLa && _classPassiveStacks > 0)
                    curSpeed *= (1f + _classPassiveStacks * 0.04f);
                Vector3 totalMove = moveDir * (curSpeed * Time.deltaTime);

                int subSteps = Mathf.Max(1, Mathf.CeilToInt(totalMove.magnitude / 0.40f));
                Vector3 stepMove = totalMove / subSteps;

                for (int s = 0; s < subSteps; s++)
                {
                    if (Mathf.Abs(stepMove.x) > 0.0001f)
                    {
                        Vector3 dirX = new Vector3(Mathf.Sign(stepMove.x), 0f, 0f);
                        float distX = Mathf.Abs(stepMove.x);
                        if (CanMoveHorizontal(pos, dirX, distX))
                            pos.x += stepMove.x;
                    }
                    if (Mathf.Abs(stepMove.z) > 0.0001f)
                    {
                        Vector3 dirZ = new Vector3(0f, 0f, Mathf.Sign(stepMove.z));
                        float distZ = Mathf.Abs(stepMove.z);
                        if (CanMoveHorizontal(pos, dirZ, distZ))
                            pos.z += stepMove.z;
                    }
                }

                Quaternion targetRot = Quaternion.LookRotation(moveDir);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 14f * Time.deltaTime);

                // Animation chạy + Tiếng bước chân nện chắc mặt đất
                _walkTime += Time.deltaTime * 11f;
                if (_isGrounded)
                    ProceduralSfxManager.PlayFootstep(curSpeed / Mathf.Max(1f, moveSpeed));
                float swing = Mathf.Sin(_walkTime) * 38f;
                if (_leftLegPivot != null) _leftLegPivot.localRotation = Quaternion.Euler(swing, 0f, 0f);
                if (_rightLegPivot != null) _rightLegPivot.localRotation = Quaternion.Euler(-swing, 0f, 0f);
                if (Time.time - _lastAttackTime > 0.35f)
                {
                    if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-swing * 0.7f, 0f, -6f);
                    if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(swing * 0.7f, 0f, 6f);
                }
            }
            else
            {
                float breath = Mathf.Sin(Time.time * 2.5f) * 4f;
                if (_leftLegPivot != null) _leftLegPivot.localRotation = Quaternion.Slerp(_leftLegPivot.localRotation, Quaternion.identity, 10f * Time.deltaTime);
                if (_rightLegPivot != null) _rightLegPivot.localRotation = Quaternion.Slerp(_rightLegPivot.localRotation, Quaternion.identity, 10f * Time.deltaTime);
                if (Time.time - _lastAttackTime > 0.35f)
                {
                    if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(breath, 0f, -6f);
                    if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-breath, 0f, 6f);
                }
            }

            // Đá chân đạp không trung kiểu Không Bộ (Sanji Sky Walk) khi nhảy tầng 2..5
            if (_skyWalkKickTimer > 0f && !_isGrounded)
            {
                float kickProg = 1f - (_skyWalkKickTimer / 0.24f);
                float kickEase = (kickProg < 0.25f)
                    ? Mathf.Lerp(0.38f, 1.0f, kickProg / 0.25f)
                    : Mathf.Clamp01(1f - (kickProg - 0.25f) / 0.75f);
                float leftAng = (_skyWalkKickSide == 0 ? 58f : -48f) * kickEase;
                float rightAng = (_skyWalkKickSide == 0 ? -48f : 58f) * kickEase;
                if (_leftLegPivot != null) _leftLegPivot.localRotation = Quaternion.Slerp(_leftLegPivot.localRotation, Quaternion.Euler(leftAng, 0f, 0f), 26f * Time.deltaTime);
                if (_rightLegPivot != null) _rightLegPivot.localRotation = Quaternion.Slerp(_rightLegPivot.localRotation, Quaternion.Euler(rightAng, 0f, 0f), 26f * Time.deltaTime);
            }

            // Kiểm tra trần nhà bằng Raycast khi nhảy lên (không đâm xuyên mái chòi / hang / cầu)
            if (_verticalVelocity > 0f && Physics.Raycast(pos + Vector3.up * 1.75f, Vector3.up, 0.55f))
                _verticalVelocity = 0f;

            // Trọng lực & Ground Check đa tia chống lọt khe + Cứu hộ voxel khi đứng trên vùng vỡ (theo GDD Mục 5)
            float prevY = pos.y;
            _verticalVelocity += gravity * Time.deltaTime;
            pos.y += _verticalVelocity * Time.deltaTime;

            float castOriginY = Mathf.Max(prevY, pos.y) + 1.25f;
            float groundRayDist = Mathf.Abs(prevY - pos.y) + 1.75f;
            if (TryRaycastGround(pos.x, castOriginY, pos.z, groundRayDist, out RaycastHit hit) &&
                _verticalVelocity <= 0f && pos.y <= hit.point.y + 0.15f && hit.point.y <= Mathf.Max(prevY, pos.y) + 1.20f)
            {
                if (!_isGrounded && _verticalVelocity < -12.5f)
                    ProceduralSfxManager.PlayPunchImpact(false);
                pos.y = hit.point.y;
                _verticalVelocity = 0f;
                _isGrounded = true;
                _jumpCount = 0;
                _skyWalkKickTimer = 0f;
            }
            else
            {
                _isGrounded = false;
            }

            if (ProceduralSkyIslandMap.ActiveInstance != null &&
                ProceduralSkyIslandMap.ActiveInstance.TryGetSafeFloorY(pos.x, pos.y, pos.z, out float safeY))
            {
                pos.y = safeY;
                _verticalVelocity = 0f;
                _isGrounded = true;
                _jumpCount = 0;
                _skyWalkKickTimer = 0f;
            }
            else if (!_isGrounded && pos.y < -34f) // Rơi khỏi mép ngoài đảo bay -> hồi sinh về quảng trường trung tâm
            {
                pos = new Vector3(0f, 3f, -18f);
                _verticalVelocity = 0f;
                _jumpCount = 0;
                _skyWalkKickTimer = 0f;
            }

            transform.position = pos;
        }

        private static readonly Vector2[] GroundRayOffsets =
        {
            new Vector2( 0.22f,  0f),
            new Vector2(-0.22f,  0f),
            new Vector2( 0f,  0.22f),
            new Vector2( 0f, -0.22f)
        };
        private static readonly float[] MoveCheckHeights = { 1.18f, 1.88f };
        private static readonly float[] MoveCheckSides = { 0f, -0.35f, 0.35f };
        private Camera _cachedCameraComp;

        private bool TryRaycastGround(float x, float originY, float z, float dist, out RaycastHit bestHit)
        {
            bestHit = default;
            if (Physics.Raycast(new Vector3(x, originY, z), Vector3.down, out bestHit, dist) && bestHit.point.y <= originY - 0.1f)
                return true;

            bool found = false;
            float highestY = float.MinValue;
            for (int i = 0; i < GroundRayOffsets.Length; i++)
            {
                Vector3 origin = new Vector3(x + GroundRayOffsets[i].x, originY, z + GroundRayOffsets[i].y);
                if (Physics.Raycast(origin, Vector3.down, out RaycastHit h, dist) && h.point.y <= originY - 0.1f && h.point.y > highestY)
                {
                    highestY = h.point.y;
                    bestHit = h;
                    found = true;
                }
            }
            return found;
        }

        private bool CanMoveHorizontal(Vector3 currentPos, Vector3 dir, float dist)
        {
            float castDist = dist + 0.48f;
            Vector3 sideDir = Vector3.Cross(Vector3.up, dir);

            // Lưới Raycast Zero-GC 2 độ cao × 3 bề ngang (ưu tiên tia giữa trước để phát hiện sớm!)
            for (int si = 0; si < MoveCheckSides.Length; si++)
            {
                Vector3 sideOff = sideDir * MoveCheckSides[si];
                for (int hi = 0; hi < MoveCheckHeights.Length; hi++)
                {
                    Vector3 origin = currentPos + Vector3.up * MoveCheckHeights[hi] + sideOff;
                    if (Physics.Raycast(origin, dir, castDist))
                        return false;
                }
            }

            // Kiểm tra độ cao bậc thềm tại vị trí tiếp theo (chỉ cho phép bước bậc <= 1.12m)
            Vector3 nextPos = currentPos + dir * dist;
            if (Physics.Raycast(new Vector3(nextPos.x, currentPos.y + 1.35f, nextPos.z), Vector3.down, out RaycastHit stepHit, 1.35f))
            {
                if (stepHit.point.y > currentPos.y + 1.12f)
                    return false;
            }

            // Kiểm tra tia ngang tầm đầu gối/eo (0.55m): nếu đụng vật cản mà đỉnh không phải bậc <= 1.12m thì chặn
            if (Physics.Raycast(currentPos + Vector3.up * 0.55f, dir, castDist))
            {
                if (!Physics.Raycast(new Vector3(nextPos.x, currentPos.y + 1.25f, nextPos.z), Vector3.down, out RaycastHit lowHit, 1.30f) ||
                    lowHit.point.y > currentPos.y + 1.12f)
                {
                    return false;
                }
            }

            return true;
        }

        private void SnapToGround()
        {
            Vector3 pos = transform.position;
            if (TryRaycastGround(pos.x, pos.y + 10f, pos.z, 30f, out RaycastHit hit))
            {
                pos.y = hit.point.y;
                transform.position = pos;
            }
            if (ProceduralSkyIslandMap.ActiveInstance != null &&
                ProceduralSkyIslandMap.ActiveInstance.TryGetSafeFloorY(pos.x, pos.y, pos.z, out float safeY))
            {
                pos.y = safeY;
                transform.position = pos;
            }
            _verticalVelocity = 0f;
            _isGrounded = true;
            _jumpCount = 0;
            _skyWalkKickTimer = 0f;
        }

        public static void TriggerGlobalCameraShake(float duration, float magnitude)
        {
            for (int i = 0; i < ActivePlayers.Count; i++)
            {
                if (ActivePlayers[i] != null)
                    ActivePlayers[i].TriggerCameraShake(duration, magnitude);
            }
        }

        private void TriggerCameraShake(float duration, float magnitude)
        {
            _shakeTimer = Mathf.Max(_shakeTimer, duration);
            _shakeMagnitude = Mathf.Max(_shakeMagnitude, magnitude);
        }

        private bool _wasWatchingDragonIntro;
        private Vector3 _dragonIntroHoldCamPos;
        private bool _hasDragonIntroHoldPos;
        private float _currentDragonBossCamBonus;
        private float _currentDragonBossHeightBonus;

        private bool IsNearAncientDragonBoss(float maxDist)
        {
            var enemies = ProceduralEnemy.ActiveEnemies;
            float maxSq = maxDist * maxDist;
            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e != null && !e.IsDead && e.enemyType == EnemyType.AncientDragonBoss)
                {
                    if ((e.transform.position - transform.position).sqrMagnitude <= maxSq)
                        return true;
                }
            }
            return false;
        }

        private void HandleCamera()
        {
            if (_camTransform == null) return;
            if (_cachedCameraComp == null)
                _cachedCameraComp = _camTransform.GetComponent<Camera>() ?? Camera.main;
            Camera mainCam = _cachedCameraComp;

            if (ProceduralEnemy.IsMap1DragonIntroActive && ProceduralEnemy.ActiveDragonIntroBoss != null)
            {
                var dragon = ProceduralEnemy.ActiveDragonIntroBoss;
                float elapsed = ProceduralEnemy.ActiveDragonIntroElapsed;
                Vector3 introLookAt = dragon.GetDragonIntroLookPoint();

                if (mainCam != null)
                    mainCam.fieldOfView = Mathf.Lerp(mainCam.fieldOfView, 80f, 5f * Time.deltaTime);

                if (ProceduralEnemy.IsDragonIntroFlyingAway)
                {
                    // Pha Rồng cất cánh bay đi: giữ Camera góc rộng tại rìa Đấu Trường và ngước nhìn theo con Rồng bay vút đi xa!
                    if (!_hasDragonIntroHoldPos)
                    {
                        _dragonIntroHoldCamPos = _camTransform.position;
                        _hasDragonIntroHoldPos = true;
                    }
                    _camTransform.position = Vector3.Lerp(_camTransform.position, _dragonIntroHoldCamPos + Vector3.up * 2.2f, 2.2f * Time.deltaTime);
                    _camTransform.LookAt(introLookAt);
                    return;
                }

                _hasDragonIntroHoldPos = false;
                float groundPhaseDur = Mathf.Max(1.0f, ProceduralEnemy.ActiveDragonIntroDuration - 1.95f);
                float u = Mathf.Clamp01(elapsed / groundPhaseDur);

                // Góc quay rộng toàn cảnh (34m..28.5m) để thấy trọn vẹn toàn thân & sải cánh con Rồng khổng lồ!
                float orbitDeg = Mathf.Lerp(-26f, 24f, Mathf.SmoothStep(0f, 1f, u));
                Vector3 frontDir = Quaternion.Euler(0f, orbitDeg, 0f) * dragon.transform.forward;
                float camDist = Mathf.Lerp(34.5f, 28.5f, Mathf.Sin(u * Mathf.PI * 0.82f));
                float camElev = Mathf.Lerp(11.8f, 7.6f, Mathf.Clamp01(elapsed / 1.15f));

                Vector3 introCamPos = dragon.transform.position + frontDir * camDist + Vector3.up * camElev;

                // Rung chấn điện ảnh đúng nhịp chân Rồng dậm xuống sân và lúc ngửa cổ gầm vang
                if (elapsed >= 1.15f && elapsed <= 2.95f)
                {
                    float rumble = (elapsed < 1.50f) ? 0.30f : 0.15f;
                    introCamPos += Random.insideUnitSphere * rumble;
                }

                if (!_wasWatchingDragonIntro)
                {
                    _wasWatchingDragonIntro = true;
                    _camTransform.position = introCamPos;
                }
                else
                {
                    _camTransform.position = Vector3.Lerp(_camTransform.position, introCamPos, 10f * Time.deltaTime);
                }

                // Áp dụng trực tiếp chấn động địa chấn sau Lerp để cú dậm đất & gầm rú của Rồng có lực giật thật sự!
                if (_shakeTimer > 0f)
                {
                    _shakeTimer -= Time.deltaTime;
                    _camTransform.position += Random.insideUnitSphere * (_shakeMagnitude * Mathf.Clamp01(_shakeTimer * 2.2f));
                }
                _camTransform.LookAt(introLookAt);
                return;
            }

            // Tự động mở rộng góc nhìn (lùi camera ra xa + mở FOV 82°) khi giao chiến trong vòng 65m với Boss Rồng khổng lồ!
            bool nearDragonBoss = IsNearAncientDragonBoss(65f);
            float targetBossDist = nearDragonBoss ? 12.5f : 0f;
            float targetBossHeight = nearDragonBoss ? 1.8f : 0f;
            _currentDragonBossCamBonus = Mathf.Lerp(_currentDragonBossCamBonus, targetBossDist, 3.2f * Time.deltaTime);
            _currentDragonBossHeightBonus = Mathf.Lerp(_currentDragonBossHeightBonus, targetBossHeight, 3.2f * Time.deltaTime);

            if (mainCam != null)
            {
                float targetFov = nearDragonBoss ? Mathf.Max(mobileFieldOfView + 6f, 82f) : mobileFieldOfView;
                mainCam.fieldOfView = Mathf.Lerp(mainCam.fieldOfView, targetFov, 4.0f * Time.deltaTime);
            }

            if (_wasWatchingDragonIntro)
            {
                _wasWatchingDragonIntro = false;
                _hasDragonIntroHoldPos = false;
                // Trả camera tức thì ngay sau lưng nhân vật để không bị kéo xuyên núi/tường từ Đấu Trường về chỗ đứng!
                Vector3 snapPivot = transform.position + Vector3.up * (cameraHeight + _currentDragonBossHeightBonus + (_activeMountDragon != null ? 0.6f : 0f));
                Quaternion snapRot = Quaternion.Euler(_camPitch, _camYaw, 0f);
                _camTransform.position = snapPivot + snapRot * new Vector3(0f, 0f, -(cameraDistance + _currentRideCamBonus + _currentDragonBossCamBonus));
                _camTransform.LookAt(snapPivot);
                return;
            }

            float targetRideBonus = _activeMountDragon != null ? 8.0f : 0f;
            _currentRideCamBonus = Mathf.Lerp(_currentRideCamBonus, targetRideBonus, 5.5f * Time.deltaTime);

            Vector3 pivot = transform.position + Vector3.up * (cameraHeight + _currentDragonBossHeightBonus + (_activeMountDragon != null ? 0.6f : 0f));
            Quaternion rot = Quaternion.Euler(_camPitch, _camYaw, 0f);
            Vector3 targetPos = pivot + rot * new Vector3(0f, 0f, -(cameraDistance + _currentRideCamBonus + _currentDragonBossCamBonus));
            Vector3 finalPos = Vector3.Lerp(_camTransform.position, targetPos, 12f * Time.deltaTime);

            if (_shakeTimer > 0f)
            {
                _shakeTimer -= Time.deltaTime;
                finalPos += Random.insideUnitSphere * _shakeMagnitude * Mathf.Clamp01(_shakeTimer * 2.5f);
            }

            _camTransform.position = finalPos;
            _camTransform.LookAt(pivot);
        }

        #region Combat & Skills (3 Hệ)

        private bool IsSusanooActive() => currentClass == HeroClass.TuLa && _susanoo != null && _susanoo.IsActive;

        private bool IsSkill1PressedOrHeld()
        {
            var kb = Keyboard.current;
            return (kb != null && kb.kKey.isPressed) || _isSkillBtnHeld;
        }

        private bool IsAttackPressedOrHeld()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            return (kb != null && kb.jKey.isPressed)
                || (mouse != null && mouse.leftButton.isPressed && !_pointerUsedByUI)
                || _isAttackBtnHeld;
        }

        private void CancelMeteorChanneling()
        {
            if (_meteorCoroutine != null)
            {
                StopCoroutine(_meteorCoroutine);
                _meteorCoroutine = null;
            }
            if (_meteorChargeOrb != null)
            {
                Destroy(_meteorChargeOrb);
                _meteorChargeOrb = null;
            }
            if (_meteorRedZone != null)
            {
                Destroy(_meteorRedZone);
                _meteorRedZone = null;
            }
            _isChannelingMeteor = false;
            _meteorChargeTime = 0f;
            _meteorCurrentDamage = 0f;
            _isBusyInSkill = false;
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
        }

        private void CancelVanKiemAiming()
        {
            if (_vanKiemAimCoroutine != null)
            {
                StopCoroutine(_vanKiemAimCoroutine);
                _vanKiemAimCoroutine = null;
            }
            if (_vanKiemTargetZone != null)
            {
                Destroy(_vanKiemTargetZone);
                _vanKiemTargetZone = null;
            }
            _isChannelingVanKiem = false;
            _vanKiemChargeTime = 0f;
            _isBusyInSkill = false;
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            if (_headPivot != null) _headPivot.localRotation = Quaternion.identity;
        }

        private void StepForwardSmooth(float totalDist)
        {
            Vector3 pos = transform.position;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) return;
            fwd.Normalize();

            int subSteps = Mathf.Max(1, Mathf.CeilToInt(totalDist / 0.40f));
            Vector3 stepMove = fwd * (totalDist / subSteps);
            for (int s = 0; s < subSteps; s++)
            {
                if (Mathf.Abs(stepMove.x) > 0.0001f && CanMoveHorizontal(pos, new Vector3(Mathf.Sign(stepMove.x), 0f, 0f), Mathf.Abs(stepMove.x)))
                    pos.x += stepMove.x;
                if (Mathf.Abs(stepMove.z) > 0.0001f && CanMoveHorizontal(pos, new Vector3(0f, 0f, Mathf.Sign(stepMove.z)), Mathf.Abs(stepMove.z)))
                    pos.z += stepMove.z;
            }
            if (_isGrounded && TryRaycastGround(pos.x, pos.y + 1.5f, pos.z, 3.0f, out RaycastHit hit))
                pos.y = hit.point.y;
            transform.position = pos;
        }

        private void TriggerSusanooLongFlameSlash()
        {
            if (_isBusyInSkill || _skill1Cooldown > 0f) return;
            if (_stats != null && !_stats.TrySpendEnergy(25f))
            {
                _statusBannerText = L("KHÔNG ĐỦ NỘI NĂNG (Cần 25)", "NOT ENOUGH ENERGY (Need 25)");
                _statusBannerTimer = 1.1f;
                return;
            }

            _skill1MaxCooldown = 2.0f;
            _skill1Cooldown = _skill1MaxCooldown;
            _lastSusanooFlameTime = Time.time;
            _lastAttackTime = Time.time;
            _susanooFlameTriggeredFrame = Time.frameCount;
            _susanooSlashStep = 0;
            _lastSusanooSlashTime = -10f;

            _susanoo.SwingLongFlameSlash(transform.position + transform.forward * 1.4f, transform.forward);
            TriggerCameraShake(0.32f, 0.42f);
            _statusBannerText = L("PHÁP TƯỚNG: HỎA LONG TRẢM!", "SOVEREIGN: FLAME DRAGON CLEAVE!");
            _statusBannerTimer = 1.4f;
        }

        private void TriggerJudgementCut()
        {
            // Chiêu 4 Hệ Kiếm Thánh: KHÔNG CẦN HỒI THỜI GIAN (0s cooldown) — chỉ cần kích hoạt đủ 3 đòn là ra chiêu ngay!
            if (_isBusyInSkill) return;
            if (_stats != null && !_stats.TrySpendEnergy(25f))
            {
                _statusBannerText = L("KHÔNG ĐỦ NỘI NĂNG (Cần 25)", "NOT ENOUGH ENERGY (Need 25)");
                _statusBannerTimer = 1.1f;
                return;
            }

            _lastJudgementCutTime = Time.time;
            _lastAttackTime = Time.time;
            _bladeComboTriggeredFrame = Time.frameCount;
            _lastBladeSlashTime = -10f;
            _nextJudgementCutBonusMul = _kiemThanhDomainHitStacks >= 6 ? 1.30f : 1.0f;
            _kiemThanhDomainHitStacks = 0;
            _kiemThanhHiddenReadyTime = -10f;
            StartCoroutine(JudgementCutDashRoutine());
        }

        private void TriggerAsuraBurstDash()
        {
            if (_isBusyInSkill || _skill1Cooldown > 0f) return;
            if (_stats != null && !_stats.TrySpendEnergy(22f))
            {
                _statusBannerText = L("KHÔNG ĐỦ NỘI NĂNG (Cần 22)", "NOT ENOUGH ENERGY (Need 22)");
                _statusBannerTimer = 1.1f;
                return;
            }

            _skill1MaxCooldown = 2.0f;
            _skill1Cooldown = _skill1MaxCooldown;
            _lastAsuraBurstTime = Time.time;
            _lastAttackTime = Time.time;
            _asuraComboTriggeredFrame = Time.frameCount;
            _lastAsuraPunchTime = -10f;
            StartCoroutine(AsuraBurstDashRoutine());
        }

        private void TriggerDragonBreath()
        {
            if (_isBusyInSkill || _skill1Cooldown > 0f) return;
            if (_stats != null && !_stats.TrySpendEnergy(25f))
            {
                _statusBannerText = L("KHÔNG ĐỦ NỘI NĂNG (Cần 25)", "NOT ENOUGH ENERGY (Need 25)");
                _statusBannerTimer = 1.1f;
                return;
            }

            _skill1MaxCooldown = 2.0f;
            _skill1Cooldown = _skill1MaxCooldown;

            _lastDragonBreathTime = Time.time;
            _lastAttackTime = Time.time;
            _dragonComboTriggeredFrame = Time.frameCount;
            _lastDragonAttackTime = -10f;
            StartCoroutine(DragonBreathRoutine());
        }

        private void TriggerBasicAttack(Vector3? explicitAimDir = null)
        {
            if (_susanooFlameTriggeredFrame == Time.frameCount ||
                _bladeComboTriggeredFrame == Time.frameCount ||
                _asuraComboTriggeredFrame == Time.frameCount ||
                _dragonComboTriggeredFrame == Time.frameCount) return;

            Vector2 manualAtkStick = _atkDragMoved ? _atkAimInput : Vector2.zero;
            Vector3 resolvedAim = (explicitAimDir.HasValue && explicitAimDir.Value.sqrMagnitude > 0.001f)
                ? explicitAimDir.Value.normalized
                : ResolveSkillAimDirection(manualAtkStick);

            if (IsSusanooActive() && ((_isChannelingMeteor && _meteorChargeTime <= 0.55f) || IsSkill1PressedOrHeld()))
            {
                if (_isChannelingMeteor)
                    CancelMeteorChanneling();
                FaceDirectionImmediate(resolvedAim);
                TriggerSusanooLongFlameSlash();
                return;
            }

            if (currentClass == HeroClass.TuLa && !IsSusanooActive() && ((_isChannelingMeteor && _meteorChargeTime <= 0.55f) || IsSkill1PressedOrHeld()))
            {
                if (_isChannelingMeteor)
                    CancelMeteorChanneling();
                FaceDirectionImmediate(resolvedAim);
                TriggerAsuraBurstDash();
                return;
            }

            if (currentClass == HeroClass.KiemThanh && IsKiemThanhHiddenReady() && ((_isChannelingVanKiem && _vanKiemChargeTime <= 0.55f) || IsSkill1PressedOrHeld()))
            {
                if (_isChannelingVanKiem)
                    CancelVanKiemAiming();
                FaceDirectionImmediate(resolvedAim);
                TriggerJudgementCut();
                return;
            }

            if (currentClass == HeroClass.LongToc && !_isRidingDragon && IsSkill1PressedOrHeld())
            {
                FaceDirectionImmediate(resolvedAim);
                TriggerDragonBreath();
                return;
            }

            float atkInterval = IsSusanooActive() ? 0.22f : 0.26f;
            // Nội tại Kiếm Thánh (+5% tốc đánh/tầng, tối đa +30%) & Tu La (bị đánh trúng +3% tốc đánh/tầng, tối đa +15%)
            if (currentClass == HeroClass.KiemThanh && _classPassiveStacks > 0)
                atkInterval /= (1f + _classPassiveStacks * 0.05f);
            else if (currentClass == HeroClass.TuLa && _classPassiveStacks > 0)
                atkInterval /= (1f + _classPassiveStacks * 0.03f);
            if (_isBusyInSkill || Time.time - _lastAttackTime < atkInterval) return;
            _lastAttackTime = Time.time;

            FaceDirectionImmediate(resolvedAim);

            if ((currentClass == HeroClass.KiemThanh && Time.time - _lastBladeSlashTime > 1.4f) ||
                (currentClass == HeroClass.TuLa && !IsSusanooActive() && Time.time - _lastAsuraPunchTime > 1.4f) ||
                (currentClass == HeroClass.LongToc && Time.time - _lastDragonAttackTime > 1.4f))
            {
                _comboStep = 0;
            }

            _comboStep = (_comboStep % 3) + 1;

            switch (currentClass)
            {
                case HeroClass.TuLa:
                    if (_susanoo != null && _susanoo.IsActive)
                    {
                        // Tam Liên Chiến Thần Trảm (3 nhịp): Chém Trái -> Chém Phải -> Bổ Dọc Xé Đất (Hắc Hỏa)!
                        if (Time.time - _lastSusanooSlashTime > 1.8f)
                            _susanooSlashStep = 0;

                        int susHits = 0;
                        if (_susanooSlashStep == 0)
                        {
                            _susanoo.SwingLeftSword();
                            _susanooSlashStep = 1;
                            _lastSusanooSlashTime = Time.time;
                            TriggerCameraShake(0.10f, 0.14f);
                            susHits = DamageEnemiesInRadius(transform.position + transform.forward * 4.2f - transform.right * 0.6f, 5.2f, 82f, 3.5f, 16f);
                        }
                        else if (_susanooSlashStep == 1)
                        {
                            _susanoo.SwingRightSword();
                            _susanooSlashStep = 2;
                            _lastSusanooSlashTime = Time.time;
                            TriggerCameraShake(0.12f, 0.16f);
                            susHits = DamageEnemiesInRadius(transform.position + transform.forward * 4.2f + transform.right * 0.6f, 5.2f, 92f, 3.8f, 18f);
                        }
                        else
                        {
                            ProceduralSfxManager.PlayAsuraMeteorSlam();
                            _susanoo.PlayTectonicCleave(transform.forward, TriggerCameraShake, heal => { if (_stats != null) _stats.Heal(heal); });
                            _susanooSlashStep = 0;
                            _lastSusanooSlashTime = Time.time;
                            _statusBannerText = L("HẮC HỎA LIỆT ĐỊA!", "OBSIDIAN FLAME CLEAVE!");
                            _statusBannerTimer = 1.1f;
                        }
                        if (susHits > 0 && _stats != null)
                            _stats.Heal(3f);
                    }
                    else
                    {
                        _lastAsuraPunchTime = Time.time;
                        StartCoroutine(PunchRoutine(_comboStep));
                        if (_comboStep == 1)
                        {
                            ProceduralSfxManager.PlayAsuraFist(false);
                            if (DamageEnemiesInRadius(transform.position + transform.forward * 2.0f, 2.8f, 40f) > 0)
                                RegisterRedWeaponPassiveHit(transform.position + transform.forward * 2.0f);
                            EnsureClassVfx().SpawnAsuraPunchVfx(transform.position + transform.forward * 1.4f + Vector3.up * 1.2f, transform.rotation, 1);
                            TriggerCameraShake(0.05f, 0.07f);
                        }
                        else if (_comboStep == 2)
                        {
                            ProceduralSfxManager.PlayAsuraFist(false);
                            StepForwardSmooth(1.3f);
                            if (DamageEnemiesInRadius(transform.position + transform.forward * 2.1f, 3.0f, 48f) > 0)
                                RegisterRedWeaponPassiveHit(transform.position + transform.forward * 2.1f);
                            EnsureClassVfx().SpawnAsuraPunchVfx(transform.position + transform.forward * 1.5f + Vector3.up * 1.25f, transform.rotation, 2);
                            TriggerCameraShake(0.07f, 0.10f);
                        }
                        else
                        {
                            ProceduralSfxManager.PlayAsuraFist(true);
                            if (DamageEnemiesInRadius(transform.position + transform.forward * 1.8f, 4.2f, 68f, 3.0f, 12f) > 0)
                                RegisterRedWeaponPassiveHit(transform.position + transform.forward * 1.8f);
                            EnsureClassVfx().SpawnAsuraPunchVfx(transform.position + transform.forward * 1.8f, transform.rotation, 3);
                            TriggerCameraShake(0.14f, 0.18f);
                        }
                    }
                    break;

                case HeroClass.KiemThanh:
                    _lastBladeSlashTime = Time.time;
                    ProceduralSfxManager.PlaySwordSlash(RedLootInventory.HasEquippedRedWeapon(HeroClass.KiemThanh));
                    StartCoroutine(SwordSlashRoutine(_comboStep));
                    if (_bladeMaster == null)
                        _bladeMaster = GetComponent<BladeMasterController>() ?? gameObject.AddComponent<BladeMasterController>();
                    _bladeMaster.OnDomainAttackHitConfirmed = RegisterKiemThanhDomainAttackHit;

                    int curAtkSeq = ++_kiemThanhAttackSeqCounter;
                    int bladeHits;
                    if (_comboStep == 1)
                    {
                        TriggerCameraShake(0.06f, 0.08f);
                        bladeHits = DamageEnemiesInRadius(transform.position + transform.forward * 2.4f, 3.4f, 34f, 0f, 0f, 1);
                    }
                    else if (_comboStep == 2)
                    {
                        StepForwardSmooth(1.6f);
                        TriggerCameraShake(0.08f, 0.10f);
                        bladeHits = DamageEnemiesInRadius(transform.position + transform.forward * 2.5f, 3.6f, 40f, 0f, 0f, 1);
                    }
                    else
                    {
                        TriggerCameraShake(0.14f, 0.18f);
                        bladeHits = DamageEnemiesInRadius(transform.position + transform.forward * 1.4f, 4.6f, 52f, 0f, 0f, 1);
                    }
                    if (bladeHits > 0)
                        RegisterRedWeaponPassiveHit(transform.position + transform.forward * 2.4f);
                    if (_bladeMaster.IsDomainActive)
                    {
                        if (bladeHits > 0)
                            RegisterKiemThanhDomainAttackHit(curAtkSeq);
                        _bladeMaster.LaunchAttackSpiritSword(_comboStep, transform.position, transform.forward);
                        _bladeMaster.FireSpiritSwordsOnAttack(transform.position + Vector3.up * 1.3f, transform.forward, curAtkSeq);
                    }
                    break;

                case HeroClass.LongToc:
                    _lastDragonAttackTime = Time.time;
                    if (_dragonDoubleCastArmed && !_isExecutingDragonEchoAttack)
                    {
                        ConsumeDragonDoubleCastForBasicAttack(_comboStep);
                    }
                    else
                    {
                        StartCoroutine(DragonFireballAttackRoutine(_comboStep));
                        if (!_isExecutingDragonEchoAttack)
                            RegisterClassPassiveStack(transform.position + transform.forward * 2.0f);
                    }
                    if (_guardianDragons.Count > 0)
                    {
                        _guardianIdleTimer = 0f;
                        FireGuardianDragonSupportOrb();
                    }
                    break;
            }
        }

        private void TriggerSkill()
        {
            if (_susanooFlameTriggeredFrame == Time.frameCount ||
                _bladeComboTriggeredFrame == Time.frameCount ||
                _asuraComboTriggeredFrame == Time.frameCount ||
                _dragonComboTriggeredFrame == Time.frameCount) return;

            if (IsSusanooActive() && (IsAttackPressedOrHeld() || Time.time - _lastSusanooSlashTime <= HiddenSkillWindowSec))
            {
                if (_isChannelingMeteor)
                    CancelMeteorChanneling();
                FaceDirectionImmediate(ResolveSkillAimDirection(_skillAimInput));
                TriggerSusanooLongFlameSlash();
                return;
            }

            if (currentClass == HeroClass.TuLa && !IsSusanooActive() && (IsAttackPressedOrHeld() || Time.time - _lastAsuraPunchTime <= HiddenSkillWindowSec))
            {
                if (_isChannelingMeteor)
                    CancelMeteorChanneling();
                FaceDirectionImmediate(ResolveSkillAimDirection(_skillAimInput));
                TriggerAsuraBurstDash();
                return;
            }

            if (currentClass == HeroClass.KiemThanh && IsKiemThanhHiddenReady())
            {
                if (_isChannelingVanKiem)
                    CancelVanKiemAiming();
                FaceDirectionImmediate(ResolveSkillAimDirection(_skillAimInput));
                TriggerJudgementCut();
                return;
            }

            if (currentClass == HeroClass.LongToc && !_isRidingDragon && (IsAttackPressedOrHeld() || Time.time - _lastDragonAttackTime <= HiddenSkillWindowSec))
            {
                FaceDirectionImmediate(ResolveSkillAimDirection(_skillAimInput));
                TriggerDragonBreath();
                return;
            }

            if (_isBusyInSkill) return;
            if (_skill1Cooldown > 0f)
            {
                _statusBannerText = L($"CHIÊU 1 HỒI CHIÊU ({_skill1Cooldown:0.0}s)", $"SKILL 1 COOLDOWN ({_skill1Cooldown:0.0}s)");
                _statusBannerTimer = 0.8f;
                return;
            }
            FaceDirectionImmediate(ResolveSkillAimDirection(_skillAimInput));

            if (currentClass == HeroClass.TuLa)
            {
                // Chỉ trong trạng thái Pháp Tướng mới được dùng Song Thiên Thạch (Giữ K) & Huyết Châu (Nhấn nhanh K)!
                if (!IsSusanooActive())
                {
                    TriggerAsuraBurstDash();
                    return;
                }

                if (_stats != null && _stats.currentEnergy < 22f)
                {
                    _statusBannerText = L("KHÔNG ĐỦ NỘI NĂNG (Cần 22)", "NOT ENOUGH ENERGY (Need 22)");
                    _statusBannerTimer = 1.1f;
                    return;
                }
                _meteorCoroutine = StartCoroutine(AsuraMeteorDropRoutine());
                return;
            }

            if (currentClass == HeroClass.KiemThanh)
            {
                if (_stats != null && _stats.currentEnergy < 30f)
                {
                    _statusBannerText = L("KHÔNG ĐỦ NỘI NĂNG (Cần 30)", "NOT ENOUGH ENERGY (Need 30)");
                    _statusBannerTimer = 1.1f;
                    return;
                }
                _vanKiemAimCoroutine = StartCoroutine(VanKiemAimAndCastRoutine());
                return;
            }

            if (_stats != null && !_stats.TrySpendEnergy(30f))
            {
                _statusBannerText = L("KHÔNG ĐỦ NỘI NĂNG (Cần 30)", "NOT ENOUGH ENERGY (Need 30)");
                _statusBannerTimer = 1.1f;
                return;
            }

            _skill1MaxCooldown = 3.5f;
            _skill1Cooldown = _skill1MaxCooldown;
            if (currentClass == HeroClass.LongToc)
            {
                if (TryConsumeDragonDoubleCastForSkill(ref _skill1Cooldown, 30f))
                {
                    _statusBannerText = L("🔥 SONG LONG CỘNG HƯỞNG! DÙNG TIẾP CHIÊU 1 (0s CD)!", "🔥 TWIN DRAGON ECHO! CAST SKILL 1 AGAIN (0s CD)!");
                    _statusBannerTimer = 1.9f;
                }
                else
                {
                    RegisterClassPassiveStack(transform.position);
                }
                StartCoroutine(DragonDiveRoutine());
            }
        }

        private void TriggerUltimate(Vector3? explicitAimDir = null)
        {
            if (_isBusyInSkill) return;

            // Nếu Long Tộc đang có 3 Rồng hoạt động -> thả nút [L] sẽ KHAI HỎA Tam Long Pháo!
            if (currentClass == HeroClass.LongToc && _guardianDragons.Count > 0)
            {
                if (_dragonBarrageCooldown > 0f)
                {
                    HideDragonBarrageReticle();
                    _statusBannerText = L($"TAM LONG PHÁO HỒI CHIÊU ({_dragonBarrageCooldown:0.0}s)", $"TRI-DRAGON CANNON COOLDOWN ({_dragonBarrageCooldown:0.0}s)");
                    _statusBannerTimer = 0.9f;
                    return;
                }

                if (_stats != null && !_stats.TrySpendEnergy(25f))
                {
                    HideDragonBarrageReticle();
                    _statusBannerText = L("KHÔNG ĐỦ NỘI NĂNG (Cần 25)", "NOT ENOUGH ENERGY (Need 25)");
                    _statusBannerTimer = 1.0f;
                    return;
                }

                if (TryConsumeDragonDoubleCastForSkill(ref _dragonBarrageCooldown, 25f))
                {
                    _statusBannerText = L("🔥 SONG LONG CỘNG HƯỞNG! BẮN TIẾP TAM LONG PHÁO (0s CD)!", "🔥 TWIN DRAGON ECHO! FIRE CANNON AGAIN (0s CD)!");
                    _statusBannerTimer = 1.9f;
                }
                else
                {
                    RegisterClassPassiveStack(transform.position);
                }
                if (_isAimingDragonBarrage || _dragonBarrageReticle != null)
                {
                    FireDragonBarrageAtCurrentReticle();
                }
                else
                {
                    Vector3 aimDirQuick = (explicitAimDir.HasValue && explicitAimDir.Value.sqrMagnitude > 0.001f)
                        ? explicitAimDir.Value.normalized
                        : ResolveSkillAimDirection(_ultAimInput);
                    Vector3 targetPt = ComputeDragonBarrageDefaultTarget(aimDirQuick);
                    StartCoroutine(CataclysmicDragonBarrageRoutine(targetPt));
                }
                return;
            }

            if (_skill2Cooldown > 0f)
            {
                _statusBannerText = L($"CHIÊU 2 HỒI CHIÊU ({_skill2Cooldown:0.0}s)", $"SKILL 2 COOLDOWN ({_skill2Cooldown:0.0}s)");
                _statusBannerTimer = 0.8f;
                return;
            }

            if (_stats != null && !_stats.TrySpendEnergy(45f))
            {
                _statusBannerText = L("KHÔNG ĐỦ NỘI NĂNG (Cần 45)", "NOT ENOUGH ENERGY (Need 45)");
                _statusBannerTimer = 1.1f;
                return;
            }

            _skill2MaxCooldown = 6.0f;
            _skill2Cooldown = _skill2MaxCooldown;
            if (currentClass == HeroClass.LongToc)
            {
                if (TryConsumeDragonDoubleCastForSkill(ref _skill2Cooldown, 45f))
                {
                    _statusBannerText = L("🔥 SONG LONG CỘNG HƯỞNG! CHIÊU 2 SẴN SÀNG LẦN 2 (0s CD)!", "🔥 TWIN DRAGON ECHO! SKILL 2 READY AGAIN (0s CD)!");
                    _statusBannerTimer = 1.9f;
                }
                else
                {
                    RegisterClassPassiveStack(transform.position);
                }
            }

            Vector3 aimDir;
            if (explicitAimDir.HasValue && explicitAimDir.Value.sqrMagnitude > 0.001f)
            {
                aimDir = explicitAimDir.Value.normalized;
            }
            else if (TryGetWorldDirFromStick(_ultAimInput, out Vector3 stickUltDir))
            {
                aimDir = stickUltDir;
            }
            else if (TryFindNearestEnemyDirection(24f, out Vector3 nearestEnemyDir))
            {
                // Khi bấm nhanh nút L (không kéo stick ngắm) -> luôn tự động xoay hướng về quái/Boss gần nhất!
                aimDir = nearestEnemyDir;
            }
            else
            {
                aimDir = ResolveSkillAimDirection(_ultAimInput);
            }
            aimDir.y = 0f;
            if (aimDir.sqrMagnitude < 0.001f) aimDir = Vector3.forward;
            aimDir.Normalize();
            FaceDirectionImmediate(aimDir);

            switch (currentClass)
            {
                case HeroClass.TuLa:
                    _susanooSlashStep = 0;
                    _lastSusanooSlashTime = -10f;
                    ProceduralSfxManager.PlayAsuraSusanooAwaken();
                    if (_susanoo != null) _susanoo.Activate(15f);
                    EnsureClassVfx().SpawnSusanooAwakeningWave(transform.position + Vector3.up * 0.2f, aimDir, TriggerCameraShake);
                    _statusBannerText = L("TU LA PHÁP TƯỚNG THỨC TỈNH! (+HP • +GIÁP • +CHỊU ĐỰNG • +CÔNG)", "ASURA SOVEREIGN AWAKENED! (+HP • +DEF • +TENACITY • +ATK)");
                    _statusBannerTimer = 1.8f;
                    break;
                case HeroClass.KiemThanh:
                    if (_bladeMaster == null)
                        _bladeMaster = GetComponent<BladeMasterController>() ?? gameObject.AddComponent<BladeMasterController>();
                    _bladeMaster.OnDomainAttackHitConfirmed = RegisterKiemThanhDomainAttackHit;
                    _kiemThanhDomainHitStacks = 0;
                    _kiemThanhHiddenReadyTime = -10f;
                    ProceduralSfxManager.PlayBladeDomainOpen();
                    _bladeMaster.ActivateSwordDomain(15f + (_stats != null ? _stats.skill2Level * 1.2f : 0f), aimDir);
                    TriggerCameraShake(0.22f, 0.30f);
                    _statusBannerText = L("KIẾM VỰC KHAI MỞ! (+155% TỐC CHẠY • TRÚNG 3 ĐÒN MỞ THỨ NGUYÊN TRẢM)", "BLADE DOMAIN ACTIVE! (+155% SPEED • 3 HITS UNLOCK RIFT SEVER)");
                    _statusBannerTimer = 1.9f;
                    break;
                case HeroClass.LongToc:
                    ProceduralSfxManager.PlayDragonkinCannonBarrage();
                    SpawnThreeGuardianDragons(18f, aimDir);
                    break;
            }
        }

        private IEnumerator PunchRoutine(int step)
        {
            Quaternion leftTarget = Quaternion.identity;
            Quaternion rightTarget = Quaternion.identity;
            Quaternion bodyTarget = Quaternion.identity;

            if (step == 1)
            {
                leftTarget = Quaternion.Euler(-110f, 18f, 10f);
                rightTarget = Quaternion.Euler(-18f, -10f, 8f);
                bodyTarget = Quaternion.Euler(8f, 24f, 0f);
            }
            else if (step == 2)
            {
                leftTarget = Quaternion.Euler(-18f, 10f, -8f);
                rightTarget = Quaternion.Euler(-120f, -22f, -12f);
                bodyTarget = Quaternion.Euler(10f, -26f, 0f);
            }
            else
            {
                leftTarget = Quaternion.Euler(-135f, -14f, -18f);
                rightTarget = Quaternion.Euler(-135f, 14f, 18f);
                bodyTarget = Quaternion.Euler(-10f, 0f, 0f);
            }

            const float dur = 0.16f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                float ease = 1f - (1f - r) * (1f - r);

                if (step == 3 && r > 0.55f)
                {
                    float slamR = (r - 0.55f) / 0.45f;
                    if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(leftTarget, Quaternion.Euler(-38f, 12f, -10f), slamR);
                    if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(rightTarget, Quaternion.Euler(-38f, -12f, 10f), slamR);
                    if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(bodyTarget, Quaternion.Euler(18f, 0f, 0f), slamR);
                }
                else
                {
                    if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(Quaternion.identity, leftTarget, ease);
                    if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(Quaternion.identity, rightTarget, ease);
                    if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(Quaternion.identity, bodyTarget, ease);
                }
                yield return null;
            }

            float ret = 0f;
            Quaternion curL = _leftArmPivot != null ? _leftArmPivot.localRotation : Quaternion.identity;
            Quaternion curR = _rightArmPivot != null ? _rightArmPivot.localRotation : Quaternion.identity;
            Quaternion curB = _upperBodyPivot != null ? _upperBodyPivot.localRotation : Quaternion.identity;
            while (ret < 0.12f)
            {
                ret += Time.deltaTime;
                float rt = Mathf.Clamp01(ret / 0.12f);
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(curL, Quaternion.identity, rt);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(curR, Quaternion.identity, rt);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(curB, Quaternion.identity, rt);
                yield return null;
            }
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
        }

        private IEnumerator AsuraBurstDashRoutine()
        {
            _isBusyInSkill = true;
            Vector3 dashStart = transform.position;
            Vector3 dashDir = transform.forward;
            dashDir.y = 0f;
            if (dashDir.sqrMagnitude < 0.001f) dashDir = Vector3.forward;
            dashDir.Normalize();

            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-120f, 18f, -15f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-120f, -18f, 15f);
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Euler(18f, 0f, 0f);

            const float dashDur = 0.14f;
            const float maxDashDist = 8.5f;
            float t = 0f;
            float moved = 0f;

            while (t < dashDur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dashDur);
                float targetMoved = Mathf.Lerp(0f, maxDashDist, 1f - (1f - r) * (1f - r));
                float delta = Mathf.Max(0f, targetMoved - moved);
                moved = targetMoved;

                Vector3 pos = transform.position;
                int subSteps = Mathf.Max(1, Mathf.CeilToInt(delta / 0.45f));
                Vector3 step = dashDir * (delta / subSteps);
                for (int s = 0; s < subSteps; s++)
                {
                    if (Mathf.Abs(step.x) > 0.0001f && CanMoveHorizontal(pos, new Vector3(Mathf.Sign(step.x), 0f, 0f), Mathf.Abs(step.x)))
                        pos.x += step.x;
                    if (Mathf.Abs(step.z) > 0.0001f && CanMoveHorizontal(pos, new Vector3(0f, 0f, Mathf.Sign(step.z)), Mathf.Abs(step.z)))
                        pos.z += step.z;
                }

                if (_isGrounded && TryRaycastGround(pos.x, pos.y + 1.8f, pos.z, 4.5f, out RaycastHit gHit))
                    pos.y = gHit.point.y;
                if (ProceduralSkyIslandMap.ActiveInstance != null &&
                    ProceduralSkyIslandMap.ActiveInstance.TryGetSafeFloorY(pos.x, pos.y, pos.z, out float safeY))
                {
                    pos.y = safeY;
                }
                transform.position = pos;
                yield return null;
            }

            Vector3 dashEnd = transform.position;
            Vector3 slamCenter = dashEnd + dashDir * 1.1f;
            float s1Mult = _stats != null ? _stats.Skill1DamageMultiplier : 1f;
            ProceduralSfxManager.PlayAsuraMeteorSlam();
            DamageEnemiesInRadius(slamCenter, 5.2f, 280f, 3.8f, 18f, 0, 0.70f, s1Mult);
            EnsureClassVfx().SpawnAsuraBurstDashVfx(dashStart, dashEnd, slamCenter, 5.2f, TriggerCameraShake);

            _statusBannerText = L("TU LA BỘC PHÁ! (280 DAME)", "ASURA BURST! (280 DMG)");
            _statusBannerTimer = 1.4f;

            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            _isBusyInSkill = false;
        }

        private IEnumerator DragonBreathRoutine()
        {
            _isBusyInSkill = true;
            ProceduralSfxManager.PlayDragonkinBreathSurge();
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-92f, 22f, 12f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-92f, -22f, -12f);
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Euler(14f, 0f, 0f);

            Vector3 fallbackOrigin = transform.position + transform.forward * 1.3f + Vector3.up * 1.35f;
            EnsureClassVfx().LaunchDragonBreathBeam(transform, fallbackOrigin, transform.forward, TriggerCameraShake);

            _statusBannerText = L("LONG TỨC QUÉT NGANG! (120 DAME)", "DRAGON BREATH SWEEP! (120 DMG)");
            _statusBannerTimer = 1.5f;

            yield return new WaitForSeconds(0.28f);

            float ret = 0f;
            while (ret < 0.14f)
            {
                ret += Time.deltaTime;
                float rt = Mathf.Clamp01(ret / 0.14f);
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(_leftArmPivot.localRotation, Quaternion.identity, rt);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(_rightArmPivot.localRotation, Quaternion.identity, rt);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(_upperBodyPivot.localRotation, Quaternion.identity, rt);
                yield return null;
            }
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            _isBusyInSkill = false;
        }

        private IEnumerator SwordSlashRoutine(int step)
        {
            // Tư thế Ngự Kiếm Sư kết kiếm quyết điều khiển Phi Kiếm bay chém:
            // Step 1: Vẩy tay phải điều phi kiếm chém chéo (/)
            // Step 2: Vẩy tay trái điều phi kiếm chém ngược (\) + bước lướt áp sát
            // Step 3: Mở rộng 2 tay bung 2 phi kiếm xoay 360° + phóng lưỡi kiếm bán nguyệt bay 15m
            Quaternion leftStart, leftEnd, rightStart, rightEnd, bodyStart, bodyEnd, headStart, headEnd;
            float vfxAngleZ;
            Color slashCol;

            if (step == 1)
            {
                leftStart = Quaternion.Euler(-20f, 12f, -8f);
                leftEnd = Quaternion.Euler(-14f, 8f, -6f);
                rightStart = Quaternion.Euler(-95f, 32f, 24f);
                rightEnd = Quaternion.Euler(-28f, -46f, -24f);
                bodyStart = Quaternion.Euler(-4f, 20f, 4f);
                bodyEnd = Quaternion.Euler(8f, -24f, -5f);
                headStart = Quaternion.Euler(0f, 10f, 0f);
                headEnd = Quaternion.Euler(2f, -12f, 0f);
                vfxAngleZ = -38f;
                slashCol = new Color(0.28f, 0.72f, 1.0f);
            }
            else if (step == 2)
            {
                leftStart = Quaternion.Euler(-95f, -32f, -24f);
                leftEnd = Quaternion.Euler(-28f, 46f, 24f);
                rightStart = Quaternion.Euler(-20f, -12f, 8f);
                rightEnd = Quaternion.Euler(-14f, -8f, 6f);
                bodyStart = Quaternion.Euler(-4f, -22f, -4f);
                bodyEnd = Quaternion.Euler(8f, 22f, 5f);
                headStart = Quaternion.Euler(0f, -10f, 0f);
                headEnd = Quaternion.Euler(2f, 12f, 0f);
                vfxAngleZ = 38f;
                slashCol = new Color(0.45f, 0.55f, 1.0f);
            }
            else
            {
                leftStart = Quaternion.Euler(-72f, -55f, -55f);
                leftEnd = Quaternion.Euler(-45f, -85f, -72f);
                rightStart = Quaternion.Euler(-72f, 55f, 55f);
                rightEnd = Quaternion.Euler(-45f, 85f, 72f);
                bodyStart = Quaternion.Euler(-8f, 22f, 0f);
                bodyEnd = Quaternion.Euler(10f, -26f, 0f);
                headStart = Quaternion.Euler(0f, 10f, 0f);
                headEnd = Quaternion.Euler(0f, -10f, 0f);
                vfxAngleZ = 0f;
                slashCol = new Color(0.76f, 0.25f, 1.0f);
            }

            float dur = 0.22f;
            float t = 0f;
            bool spawnedVfx = false;
            while (t < dur)
            {
                t += Time.deltaTime;
                float ratio = Mathf.Clamp01(t / dur);
                float ease = 1f - Mathf.Pow(Mathf.Max(0f, 1f - ratio), 3f);

                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(leftStart, leftEnd, ease);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(rightStart, rightEnd, ease);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(bodyStart, bodyEnd, ease);
                if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(headStart, headEnd, ease);

                if (!spawnedVfx && ratio >= 0.28f)
                {
                    spawnedVfx = true;
                    if (_bladeMaster != null)
                    {
                        _bladeMaster.SpawnSwordCrescentSlash(step, transform.position, transform.rotation);
                    }
                    else
                    {
                        SpawnSlashArcVFX(
                            transform.position + transform.forward * 1.75f + Vector3.up * 1.25f,
                            transform.rotation * Quaternion.Euler(0f, 0f, vfxAngleZ),
                            slashCol,
                            step == 3 ? 3.2f : 2.4f);
                    }
                }
                yield return null;
            }

            // Thu 2 tay, thân và cổ/đầu về tư thế thủ mượt mà
            float ret = 0f;
            while (ret < 0.16f)
            {
                ret += Time.deltaTime;
                float rt = ret / 0.16f;
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(leftEnd, Quaternion.identity, rt);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(rightEnd, Quaternion.identity, rt);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(bodyEnd, Quaternion.identity, rt);
                if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(headEnd, Quaternion.identity, rt);
                yield return null;
            }
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            if (_headPivot != null) _headPivot.localRotation = Quaternion.identity;
        }

        private Vector3 GetForwardAimDirection(Vector3 origin, float maxRange, out ProceduralEnemy bestTarget)
        {
            Vector3 flatFwd = transform.forward;
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            else flatFwd.Normalize();

            bestTarget = null;
            float bestScore = float.MaxValue;
            Vector3 playerPos = transform.position;
            var enemies = ProceduralEnemy.ActiveEnemies;

            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;

                // Tính góc & khoảng cách từ tâm nhân vật (KHÔNG tính từ spawnPos nhô ra trước 1.4m để tránh bị vượt qua tâm Boss làm đạn bắn ngược về sau!)
                Vector3 flatFromPlayer = e.transform.position - playerPos;
                flatFromPlayer.y = 0f;
                float dist = flatFromPlayer.magnitude;
                float effMax = maxRange + (e.IsBoss ? (10f + e.HitRadius) : 0f);
                if (dist > effMax) continue;

                float dot = dist > 0.05f ? Vector3.Dot(flatFwd, flatFromPlayer / dist) : 1f;
                if (dot < 0.35f) continue;

                float surfDist = Mathf.Max(0.2f, dist - e.HitRadius);
                float score = surfDist * (1.45f - dot) * (e.IsBoss ? 0.72f : 1.0f);
                if (score < bestScore)
                {
                    bestScore = score;
                    bestTarget = e;
                }
            }

            if (bestTarget != null)
            {
                float targetCenterY = bestTarget.enemyType == EnemyType.AncientDragonBoss ? 3.2f : (bestTarget.IsBoss ? 2.1f : 1.15f);
                Vector3 targetAimPt = bestTarget.transform.position + Vector3.up * targetCenterY;
                Vector3 shotVec = targetAimPt - origin;
                Vector3 shotFlat = new Vector3(shotVec.x, 0f, shotVec.z);
                // Nếu đứng sát người Boss khiến spawnPos nằm bên trong thân Boss -> luôn phóng thẳng về phía trước mặt nhân vật!
                if (shotFlat.sqrMagnitude < 0.04f || Vector3.Dot(flatFwd, shotFlat.normalized) < 0.25f)
                    return flatFwd;
                return shotVec.normalized;
            }
            return flatFwd;
        }

        private IEnumerator DragonFireballAttackRoutine(int step)
        {
            ProceduralSfxManager.PlayDragonkinFireClaw();
            if (step == 1)
            {
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-98f, 15f, 12f);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Euler(6f, -14f, 0f);
            }
            else if (step == 2)
            {
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-102f, -15f, -12f);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Euler(6f, 14f, 0f);
            }
            else
            {
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-110f, 18f, -12f);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-110f, -18f, 12f);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Euler(10f, 0f, 0f);
            }

            yield return null;

            Vector3 spawnPos = transform.position + transform.forward * 1.4f + Vector3.up * 1.35f;
            Vector3 aimDir = GetForwardAimDirection(spawnPos, 21f, out ProceduralEnemy bestTarget);
            var vfx = EnsureClassVfx();

            if (step == 1)
            {
                vfx.LaunchDragonFireball(spawnPos, aimDir, 24f, 20f, 2.8f, 30f, 3.0f, 10f, 0.72f, bestTarget, null, 0f, TriggerCameraShake);
            }
            else if (step == 2)
            {
                vfx.LaunchDragonFireball(spawnPos, aimDir, 25f, 21f, 3.2f, 36f, 3.5f, 11f, 0.85f, bestTarget, null, 0f, TriggerCameraShake);
            }
            else
            {
                var volleyHits = new HashSet<ProceduralEnemy>();
                float[] angles = { -16f, 0f, 16f };
                for (int i = 0; i < angles.Length; i++)
                {
                    float ang = angles[i];
                    Vector3 fanDir = Quaternion.AngleAxis(ang, Vector3.up) * aimDir;
                    bool isCenter = Mathf.Approximately(ang, 0f);
                    vfx.LaunchDragonFireball(
                        spawnPos,
                        fanDir,
                        24f,
                        20f,
                        isCenter ? 3.5f : 2.6f,
                        isCenter ? 44f : 30f,
                        4.0f,
                        13f,
                        isCenter ? 1.05f : 0.72f,
                        isCenter ? bestTarget : null,
                        volleyHits,
                        14f,
                        TriggerCameraShake);
                }
                TriggerCameraShake(0.11f, 0.14f);
            }

            yield return new WaitForSeconds(0.08f);
            float ret = 0f;
            while (ret < 0.12f)
            {
                ret += Time.deltaTime;
                float rt = Mathf.Clamp01(ret / 0.12f);
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(_leftArmPivot.localRotation, Quaternion.identity, rt);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(_rightArmPivot.localRotation, Quaternion.identity, rt);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(_upperBodyPivot.localRotation, Quaternion.identity, rt);
                yield return null;
            }
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
        }

        private void FireGuardianDragonSupportOrb()
        {
            if (_guardianDragons.Count == 0) return;

            GuardianDragonAgent chosen = null;
            for (int tries = 0; tries < _guardianDragons.Count; tries++)
            {
                int idx = (_guardianFireIndex + tries) % _guardianDragons.Count;
                var candidate = _guardianDragons[idx];
                if (candidate != null && candidate.Root != null)
                {
                    chosen = candidate;
                    _guardianFireIndex = (idx + 1) % _guardianDragons.Count;
                    break;
                }
            }
            if (chosen == null) return;

            ProceduralEnemy nearest = null;
            float bestDistSq = 20f * 20f;
            var enemies = ProceduralEnemy.ActiveEnemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                float dSq = (e.transform.position - transform.position).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    nearest = e;
                }
            }

            Vector3 spawnPos = chosen.Root.transform.position + chosen.Root.transform.forward * 1.2f;
            Vector3 fireDir = (nearest != null)
                ? ((nearest.transform.position + Vector3.up * 1.15f) - spawnPos).normalized
                : transform.forward;
            if (fireDir.sqrMagnitude < 0.001f) fireDir = transform.forward;

            EnsureClassVfx().LaunchDragonFireball(spawnPos, fireDir, 26f, 22f, 2.6f, 26f, 3.0f, 10f, 0.65f, nearest, null, 0f, TriggerCameraShake);
        }

        private IEnumerator AsuraMeteorDropRoutine()
        {
            // Chiêu K Hệ Tu La: GIỮ [K] tụ lực Thiên Thạch + hiện vùng ĐỎ chọn hướng ném -> giữ càng lâu dame & phạm vi càng to!
            _isBusyInSkill = true;
            _isChannelingMeteor = true;
            _meteorChargeTime = 0f;

            float maxCharge = 3.0f;
            Vector3 aimPos = transform.position + transform.forward * 10f;
            if (Physics.Raycast(aimPos + Vector3.up * 20f, Vector3.down, out RaycastHit initHit, 50f))
                aimPos = initHit.point;

            GameObject chargeOrb = CreateEmissivePrimitive(PrimitiveType.Sphere, "MeteorChargeOrb",
                transform.position + Vector3.up * 2.8f, Vector3.one * 0.4f,
                new Color(1f, 0.35f, 0.08f), new Color(3.6f, 1.1f, 0.2f));
            _meteorChargeOrb = chargeOrb;

            GameObject redZone = BuildRedTargetZone(aimPos, 4.5f);
            _meteorRedZone = redZone;

            // Chờ 1 frame đầu để bắt đúng trạng thái đang giữ phím K
            yield return null;

            while (true)
            {
                var kb = Keyboard.current;
                bool holdingK = (kb != null && kb.kKey.isPressed) || _isSkillBtnHeld;
                if (!holdingK && _meteorChargeTime >= 0.15f) break;
                if (_meteorChargeTime >= 3.5f) break;

                _meteorChargeTime += Time.deltaTime;
                float chargeRatio = Mathf.Clamp01(_meteorChargeTime / maxCharge);
                float currentRadius = Mathf.Lerp(4.5f, 11.5f, chargeRatio);
                _meteorCurrentDamage = Mathf.Lerp(55f, 220f, chargeRatio);

                // Player giơ 2 tay tụ lực thiên thạch
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(_leftArmPivot.localRotation, Quaternion.Euler(-165f, 0f, -15f), 12f * Time.deltaTime);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(_rightArmPivot.localRotation, Quaternion.Euler(-165f, 0f, 15f), 12f * Time.deltaTime);

                // Dùng Joystick trái / Joystick Chiêu K hoặc WASD / Mũi tên để di chuyển VÙNG ĐỎ chọn vị trí ném
                float h = _joystickInput.x + _skillAimInput.x;
                float v = _joystickInput.y + _skillAimInput.y;
                if (kb != null)
                {
                    if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                    if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                    if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                    if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
                }
                Vector2 aimStick = new Vector2(h, v);
                if (aimStick.sqrMagnitude > 1f) aimStick.Normalize();

                Vector3 camFwd = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
                Vector3 camRight = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;
                Vector3 aimMove = camFwd * aimStick.y + camRight * aimStick.x;
                if (aimMove.sqrMagnitude > 0.001f)
                {
                    aimMove.Normalize();
                    aimPos += aimMove * 22f * Time.deltaTime;
                }
                else
                {
                    // Tự động hướng nhẹ theo góc camera nếu người chơi chỉ xoay camera
                    Vector3 flatOffset = aimPos - transform.position;
                    flatOffset.y = 0f;
                    float dist = Mathf.Clamp(flatOffset.magnitude, 6f, 26f);
                    aimPos = Vector3.Lerp(aimPos, transform.position + camFwd * dist, 3.5f * Time.deltaTime);
                }

                // Giới hạn khoảng cách ném tối đa 28 block và bám sát mặt đất
                Vector3 toAim = aimPos - transform.position;
                toAim.y = 0f;
                if (toAim.magnitude > 28f)
                    aimPos = transform.position + toAim.normalized * 28f;

                if (Physics.Raycast(aimPos + Vector3.up * 20f, Vector3.down, out RaycastHit aimHit, 50f))
                    aimPos = aimHit.point;

                // Quay nhân vật hướng về vùng đỏ
                if (toAim.sqrMagnitude > 0.05f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toAim.normalized), 12f * Time.deltaTime);

                if (redZone != null)
                {
                    redZone.transform.position = aimPos + Vector3.up * 0.14f;
                    redZone.transform.localScale = new Vector3(currentRadius, 1f, currentRadius);
                    redZone.transform.Rotate(0f, 55f * Time.deltaTime, 0f);
                }

                if (chargeOrb != null)
                {
                    float orbS = Mathf.Lerp(0.4f, 1.9f, chargeRatio);
                    chargeOrb.transform.localScale = Vector3.one * orbS;
                    chargeOrb.transform.position = transform.position + Vector3.up * (2.6f + orbS * 0.5f);
                }

                yield return null;
            }

            // Nhấn nhanh [K] (< 0.30s) trong Susanoo -> Bát Xích Quỳnh Câu Ngọc (3 viên Câu Ngọc lửa bám mục tiêu)!
            if (_meteorChargeTime < 0.30f && IsSusanooActive())
            {
                if (chargeOrb != null) Destroy(chargeOrb);
                if (redZone != null) Destroy(redZone);
                _meteorChargeOrb = null;
                _meteorRedZone = null;
                _isChannelingMeteor = false;
                if (_stats != null) _stats.TrySpendEnergy(22f);
                _skill1MaxCooldown = 2.0f;
                _skill1Cooldown = _skill1MaxCooldown;
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
                _isBusyInSkill = false;
                _meteorCoroutine = null;

                ProceduralSfxManager.PlayAsuraFist(true);
                _susanoo.PlayYasakaMagatama(transform.forward, TriggerCameraShake, heal => { if (_stats != null) _stats.Heal(heal); });
                _statusBannerText = L("HUYẾT CHÂU TU LA!", "CRIMSON ASURA ORBS!");
                _statusBannerTimer = 1.5f;
                yield break;
            }

            // Giữ [K] (>= 0.30s) trong Susanoo -> SONG THIÊN THẠCH (Tengai Shinsei — 2 quả rơi nối đuôi nhau đều gây CHOÁNG)!
            if (_stats != null) _stats.TrySpendEnergy(30f);
            _skill1MaxCooldown = 3.5f;
            _skill1Cooldown = _skill1MaxCooldown;
            if (chargeOrb != null) Destroy(chargeOrb);
            _meteorChargeOrb = null;
            _isChannelingMeteor = false;

            float finalRatio = Mathf.Clamp01(_meteorChargeTime / maxCharge);
            float finalRadius = Mathf.Lerp(5.5f, 11.5f, finalRatio);
            float finalDamage = Mathf.Lerp(155f, 290f, finalRatio);
            float meteorSize = Mathf.Lerp(3.6f, 7.2f, finalRatio);
            float s4Mult = _stats != null ? _stats.Skill4DamageMultiplier : 1f;

            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-45f, 0f, 0f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-45f, 0f, 0f);

            // QUẢ THIÊN THẠCH 1 -> Nổ + CHOÁNG 1.1s
            Vector3 spawnSky1 = aimPos + Vector3.up * 28f - transform.forward * 6f;
            GameObject meteor1 = BuildVolcanicMeteor(spawnSky1, meteorSize);
            float dropDur1 = 0.52f;
            float t = 0f;
            while (t < dropDur1)
            {
                t += Time.deltaTime;
                float ease = (t / dropDur1) * (t / dropDur1);
                if (meteor1 != null)
                {
                    meteor1.transform.position = Vector3.Lerp(spawnSky1, aimPos + Vector3.up * (meteorSize * 0.35f), ease);
                    meteor1.transform.Rotate(210f * Time.deltaTime, 150f * Time.deltaTime, 90f * Time.deltaTime);
                }
                yield return null;
            }
            if (meteor1 != null) Destroy(meteor1);

            ProceduralSfxManager.PlayAsuraMeteorSlam();
            TriggerCameraShake(0.42f, Mathf.Lerp(0.45f, 0.95f, finalRatio));
            SpawnExplosionVFX(aimPos + Vector3.up * 0.6f, new Color(1f, 0.32f, 0.05f), finalRadius * 1.25f);
            DamageEnemiesInRadius(aimPos, finalRadius, finalDamage, 3.5f, 14f, 0, 1.1f, s4Mult);
            _statusBannerText = L("THIÊN THẠCH 1 — CHOÁNG! QUẢ 2 ĐANG GIÁNG XUỐNG!", "METEOR 1 — STUNNED! METEOR 2 INCOMING!");
            _statusBannerTimer = 1.4f;

            // Cho phép nhân vật tự do di chuyển trong lúc Quả 2 đang rơi xuống bồi!
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            _isBusyInSkill = false;
            _meteorCoroutine = null;

            // QUẢ THIÊN THẠCH 2 (To hơn 1.25x, rơi nối đuôi sau 0.55s) -> Nổ bồi + CHOÁNG 1.3s!
            StartCoroutine(DropSecondSusanooMeteorRoutine(aimPos, redZone, finalRadius * 1.18f, finalDamage * 1.15f, meteorSize * 1.25f, finalRatio, s4Mult));
        }

        private IEnumerator DropSecondSusanooMeteorRoutine(Vector3 aimPos, GameObject redZone, float radius2, float dmg2, float size2, float ratio, float s4Mult)
        {
            yield return new WaitForSeconds(0.18f);
            Vector3 spawnSky2 = aimPos + Vector3.up * 34f - transform.forward * 3f;
            GameObject meteor2 = BuildVolcanicMeteor(spawnSky2, size2);
            float dropDur2 = 0.55f;
            float t = 0f;
            while (t < dropDur2)
            {
                t += Time.deltaTime;
                float ease = (t / dropDur2) * (t / dropDur2);
                if (meteor2 != null)
                {
                    meteor2.transform.position = Vector3.Lerp(spawnSky2, aimPos + Vector3.up * (size2 * 0.35f), ease);
                    meteor2.transform.Rotate(-190f * Time.deltaTime, 175f * Time.deltaTime, 120f * Time.deltaTime);
                }
                yield return null;
            }
            if (meteor2 != null) Destroy(meteor2);
            if (redZone != null) Destroy(redZone);
            if (_meteorRedZone == redZone) _meteorRedZone = null;

            TriggerCameraShake(0.55f, Mathf.Lerp(0.60f, 1.30f, ratio));
            SpawnExplosionVFX(aimPos + Vector3.up * 0.7f, new Color(0.85f, 0.14f, 0.55f), radius2 * 1.32f);
            DamageEnemiesInRadius(aimPos, radius2, dmg2, 4.5f, 18f, 0, 1.3f, s4Mult);
            _statusBannerText = L("SONG THIÊN THẠCH — HỦY DIỆT & CHOÁNG!", "TWIN METEORS — ANNIHILATION & STUN!");
            _statusBannerTimer = 1.6f;
        }

        private IEnumerator BladeCrossSlashRoutine()
        {
            // Chiêu L: Thập Tự Trảm — chém 2 nhát chéo mượt (/, \) tạo dấu X rồi phóng luồng kiếm khí hình dấu X bay đi!
            _isBusyInSkill = true;

            // Nhát 1: Chém chéo phải -> trái (/)
            yield return StartCoroutine(SwordSlashRoutine(1));
            // Nhát 2: Chém chéo trái -> phải (\)
            yield return StartCoroutine(SwordSlashRoutine(2));

            // Phóng luồng kiếm khí dấu X bay về phía trước
            Vector3 origin = transform.position + transform.forward * 1.8f + Vector3.up * 1.35f;
            var crossRoot = new GameObject("BladeCrossWave");
            crossRoot.transform.position = origin;
            crossRoot.transform.rotation = transform.rotation;

            GameObject s1 = CreateEmissivePrimitive(PrimitiveType.Cube, "Cross1", origin, new Vector3(4.2f, 0.24f, 0.9f), new Color(0.72f, 0.22f, 1f), new Color(2.2f, 0.5f, 3.4f));
            GameObject s2 = CreateEmissivePrimitive(PrimitiveType.Cube, "Cross2", origin, new Vector3(0.24f, 4.2f, 0.9f), new Color(0.35f, 0.78f, 1f), new Color(0.7f, 1.8f, 3.2f));
            s1.transform.SetParent(crossRoot.transform, true);
            s2.transform.SetParent(crossRoot.transform, true);
            s1.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            s2.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            AddAuraLight(crossRoot.transform, new Color(0.68f, 0.35f, 1.0f), 14f, 18f);
            AddTrailEmbers(crossRoot.transform, new Color(0.75f, 0.35f, 1.0f), new Color(0.35f, 0.85f, 1.0f), 1.4f);

            _isBusyInSkill = false; // Cho phép người chơi di chuyển ngay sau khi chém xong dấu X

            float crossMult = _stats != null ? _stats.Skill1DamageMultiplier : 1f;
            Vector3 dir = transform.forward;
            float t = 0f;
            float dmgTick = 0f;
            while (t < 0.75f && crossRoot != null)
            {
                t += Time.deltaTime;
                dmgTick += Time.deltaTime;
                crossRoot.transform.position += dir * 26f * Time.deltaTime;
                if (dmgTick >= 0.12f)
                {
                    dmgTick = 0f;
                    DamageEnemiesInRadius(crossRoot.transform.position, 3.8f, 38f, 0f, 0f, 0, 0f, crossMult);
                }
                yield return null;
            }
            if (crossRoot != null) Destroy(crossRoot);
        }

        private IEnumerator DragonDiveRoutine()
        {
            // Skill K Hệ Long Tộc: LONG THẦN XUNG KÍCH — Triệu hồi RỒNG PHƯƠNG ĐÔNG uốn lượn bay lên trời!
            // 1. Cưỡi Rồng Phương Đông vút lên trời
            // 2. Dùng WASD điều khiển hướng bay tự do (thân Rồng 10 đốt uốn lượn mềm mại như rồng thần Á Đông)
            // 3. Thả nút di chuyển HOẶC nhấn [K] lần nữa -> Lao thẳng xuống đất nổ tung rung màn hình & gây sát thương!
            _isBusyInSkill = true;
            _isRidingDragon = true;

            Vector3 start = transform.position;
            Vector3 flyDir = transform.forward;
            Vector3 skyStart = start + Vector3.up * 14.5f + flyDir * 3.5f;

            const float mountTargetScale = 1.90f;
            const float riderHeightOffset = 1.45f;

            // Hiệu ứng xuất hiện Long Ấn Pháp Trận + Cột Hỏa Long Xoắn Ốc bùng nổ ngay dưới chân khi triệu hồi Rồng Cưỡi!
            ProceduralSfxManager.PlayDragonkinBreathSurge();
            SpawnDragonEmergenceVFX(start + Vector3.up * 0.12f, transform.rotation, 2.25f, true);
            TriggerCameraShake(0.28f, 0.42f);

            _activeMountDragon = AcquireEasternDragon("MountEasternDragon", start, transform.rotation, mountTargetScale * 0.35f, true);
            GameObject mountDragon = _activeMountDragon != null ? _activeMountDragon.Root : null;
            Transform dragonHead = _activeMountDragon != null ? _activeMountDragon.Head : null;
            Transform[] dragonSegments = _activeMountDragon != null ? _activeMountDragon.Segments : null;
            GameObject dropZone = BuildRedTargetZone(start, 7.5f);

            // Giai đoạn 1: Rồng Phương Đông khổng lồ bung thân từ Long Ấn, uốn lượn dữ dội bay vút lên trời (0.62s)
            float climbDur = 0.62f;
            float t = 0f;
            while (t < climbDur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / climbDur);
                float ease = 1f - Mathf.Pow(1f - r, 2f);
                Vector3 dPos = Vector3.Lerp(start, skyStart, ease);

                if (mountDragon != null)
                {
                    // Hiệu ứng phóng to mượt kiểu easeOutBack trong 0.28s đầu khi trồi ra từ cột lửa
                    float popR = Mathf.Clamp01(t / 0.28f);
                    float c1 = 1.70158f;
                    float c3 = c1 + 1f;
                    float popEase = 1f + c3 * Mathf.Pow(popR - 1f, 3f) + c1 * Mathf.Pow(popR - 1f, 2f);
                    float curScale = Mathf.LerpUnclamped(mountTargetScale * 0.35f, mountTargetScale, popEase);
                    mountDragon.transform.localScale = Vector3.one * curScale;

                    mountDragon.transform.position = dPos;
                    mountDragon.transform.rotation = Quaternion.LookRotation(flyDir) * Quaternion.Euler(-34f * (1f - r * 0.6f), 0f, 0f);
                    AnimateEasternDragon(dragonSegments, 10.5f, 0.88f, dragonHead);
                }

                transform.position = dPos + Vector3.up * riderHeightOffset;
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-35f, 0f, -25f);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-35f, 0f, 25f);

                if (dropZone != null && Physics.Raycast(dPos, Vector3.down, out RaycastHit gHit, 48f))
                    dropZone.transform.position = gHit.point + Vector3.up * 0.14f;

                yield return null;
            }
            if (mountDragon != null) mountDragon.transform.localScale = Vector3.one * mountTargetScale;

            // Giai đoạn 2: Điều khiển hướng bay tự do trên trời (WASD) — thả nút di chuyển hoặc bấm [K] lại để LAO XUỐNG!
            Vector3 dragonPos = skyStart;
            float flyTime = 0f;
            float maxFlyTime = 6.0f;
            float idleNoMoveTimer = 0f;
            bool hasSteered = false;

            while (flyTime < maxFlyTime)
            {
                flyTime += Time.deltaTime;
                var kb = Keyboard.current;

                if ((kb != null && kb.kKey.wasPressedThisFrame) || _skillBtnPressedThisFrame)
                    break;

                float h = _joystickInput.x + _skillAimInput.x;
                float v = _joystickInput.y + _skillAimInput.y;
                if (kb != null)
                {
                    if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                    if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                    if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                    if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
                }
                Vector2 flyStick = new Vector2(h, v);
                if (flyStick.sqrMagnitude > 1f) flyStick.Normalize();

                Vector3 camFwd = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
                Vector3 camRight = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;
                Vector3 moveInput = camFwd * flyStick.y + camRight * flyStick.x;

                if (moveInput.sqrMagnitude > 0.001f)
                {
                    hasSteered = true;
                    idleNoMoveTimer = 0f;
                    moveInput.Normalize();
                    flyDir = Vector3.Slerp(flyDir, moveInput, 10f * Time.deltaTime).normalized;
                    dragonPos += flyDir * 20f * Time.deltaTime;
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flyDir), 10f * Time.deltaTime);
                }
                else
                {
                    idleNoMoveTimer += Time.deltaTime;
                    if ((hasSteered && idleNoMoveTimer >= 0.25f) || (!hasSteered && idleNoMoveTimer >= 1.1f))
                        break;
                }

                float hoverBob = Mathf.Sin(Time.time * 4.5f) * 0.42f;
                if (mountDragon != null)
                {
                    mountDragon.transform.position = dragonPos + Vector3.up * hoverBob;
                    mountDragon.transform.rotation = Quaternion.LookRotation(flyDir);
                    AnimateEasternDragon(dragonSegments, 9.5f, 1.02f, dragonHead);
                }

                transform.position = dragonPos + Vector3.up * (riderHeightOffset + hoverBob * 0.6f);

                if (dropZone != null && Physics.Raycast(dragonPos + flyDir * 3f + Vector3.up * 5f, Vector3.down, out RaycastHit aimG, 60f))
                {
                    dropZone.transform.position = aimG.point + Vector3.up * 0.14f;
                    dropZone.transform.Rotate(0f, 70f * Time.deltaTime, 0f);
                }

                yield return null;
            }

            _isRidingDragon = false;

            // Giai đoạn 3: Rồng Phương Đông chúc đầu lao thẳng xuống mặt đất!
            Vector3 diveStart = dragonPos;
            Vector3 land = diveStart + flyDir * 4.5f;
            if (Physics.Raycast(land + Vector3.up * 10f, Vector3.down, out RaycastHit landHit, 65f))
                land = landHit.point;
            else
                land.y = 0f;

            float diveDur = 0.36f;
            t = 0f;
            while (t < diveDur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / diveDur);
                float ease = r * r;
                Vector3 curPos = Vector3.Lerp(diveStart, land + Vector3.up * 0.7f, ease);

                if (mountDragon != null)
                {
                    mountDragon.transform.position = curPos;
                    Vector3 diveVec = (land - diveStart).normalized;
                    if (diveVec.sqrMagnitude > 0.001f)
                        mountDragon.transform.rotation = Quaternion.LookRotation(diveVec);
                    AnimateEasternDragon(dragonSegments, 15.5f, 0.62f, dragonHead);
                }

                transform.position = curPos + Vector3.up * riderHeightOffset;
                yield return null;
            }

            if (_activeMountDragon != null)
            {
                ReleaseEasternDragon(_activeMountDragon);
                _activeMountDragon = null;
            }
            if (dropZone != null) Destroy(dropZone);

            transform.position = land;
            SnapToGround();
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;

            // Vụ nổ cực lớn + Rung màn hình mạnh + Gây sát thương diện rộng + Thiêu đốt + 6 ảo ảnh Rồng Phương Đông!
            float diveMult = _stats != null ? _stats.Skill1DamageMultiplier : 1f;
            ProceduralSfxManager.PlaySkillExplosion(1.10f);
            TriggerCameraShake(0.50f, 0.95f);
            SpawnExplosionVFX(land + Vector3.up * 0.7f, new Color(1f, 0.45f, 0.08f), 11.0f);
            DamageEnemiesInRadius(land, 10.5f, 230f, 4.0f, 18f, 0, 0.70f, diveMult);

            _statusBannerText = L("LONG THẦN XUNG KÍCH! (230 DAME)", "DRAGON CHARGE! (230 DMG)");
            _statusBannerTimer = 1.6f;

            for (int i = 0; i < 6; i++)
            {
                float ang = i * 60f * Mathf.Deg2Rad;
                Vector3 offset = new Vector3(Mathf.Cos(ang) * 4.8f, 0f, Mathf.Sin(ang) * 4.8f);
                StartCoroutine(DropPhantomDragonRoutine(land + offset, diveMult));
            }

            _isBusyInSkill = false;
        }

        private IEnumerator DropPhantomDragonRoutine(Vector3 impactPos, float skillMult)
        {
            if (_activePhantomDragons >= MaxActivePhantomDragons)
            {
                DamageEnemiesInRadius(impactPos, 3.4f, 24f, 3.0f, 10f, 0, 0f, skillMult);
                SpawnFlashVFX(impactPos + Vector3.up * 0.4f, new Color(1f, 0.55f, 0.1f), 2.8f);
                if (ProceduralSkyIslandMap.ActiveInstance != null)
                    ProceduralSkyIslandMap.ActiveInstance.CreateTemporaryCrater(impactPos, 2.2f, 3.0f, true);
                yield break;
            }

            _activePhantomDragons++;
            Vector3 startPos = impactPos + Vector3.up * 16.5f + new Vector3(Random.Range(-1.8f, 1.8f), 0f, Random.Range(-1.8f, 1.8f));
            Quaternion startRot = Quaternion.LookRotation((impactPos - startPos).normalized);
            SpawnDragonEmergenceVFX(startPos, startRot, 0.85f, false);

            PooledDragon phantom = AcquireEasternDragon("PhantomEasternDragon", startPos, startRot, 0.95f, false);
            Transform rootTr = phantom != null && phantom.Root != null ? phantom.Root.transform : null;
            Transform headTr = phantom != null ? phantom.Head : null;
            Transform[] segs = phantom != null ? phantom.Segments : null;
            float phaseOff = Random.Range(0f, 6.28f);

            float dur = 0.40f;
            float t = 0f;
            while (t < dur && rootTr != null)
            {
                t += Time.deltaTime;
                rootTr.position = Vector3.Lerp(startPos, impactPos + Vector3.up * 0.4f, t / dur);
                AnimateEasternDragon(segs, 15.5f, 0.72f, headTr, phaseOff);
                yield return null;
            }

            if (phantom != null)
                ReleaseEasternDragon(phantom);
            _activePhantomDragons = Mathf.Max(0, _activePhantomDragons - 1);

            DamageEnemiesInRadius(impactPos, 3.4f, 24f, 3.0f, 10f, 0, 0f, skillMult);
            SpawnFlashVFX(impactPos + Vector3.up * 0.4f, new Color(1f, 0.55f, 0.1f), 3.0f);
            if (ProceduralSkyIslandMap.ActiveInstance != null)
                ProceduralSkyIslandMap.ActiveInstance.CreateTemporaryCrater(impactPos, 2.2f, 3.0f, true);
        }

        private static void AddDragonPartCube(List<CombineInstance>[] buckets, int matIdx, Mesh cubeMesh, Vector3 localPos, Vector3 scale, Quaternion rot)
        {
            buckets[matIdx].Add(new CombineInstance
            {
                mesh = cubeMesh,
                transform = Matrix4x4.TRS(localPos, rot, scale)
            });
        }

        private static Mesh BuildCombinedMultiSubmesh(List<CombineInstance>[] buckets, Material[] allMats, string meshName, out Material[] matsOut)
        {
            var subCombines = new List<CombineInstance>();
            var matsList = new List<Material>();
            var tempMeshes = new List<Mesh>();

            for (int m = 0; m < buckets.Length; m++)
            {
                if (buckets[m].Count == 0) continue;
                var subMesh = new Mesh();
                subMesh.CombineMeshes(buckets[m].ToArray(), true, true);
                tempMeshes.Add(subMesh);
                subCombines.Add(new CombineInstance { mesh = subMesh, transform = Matrix4x4.identity });
                matsList.Add(allMats[m]);
            }

            var finalMesh = new Mesh { name = meshName };
            finalMesh.CombineMeshes(subCombines.ToArray(), false, false);
            for (int i = 0; i < tempMeshes.Count; i++)
                DestroyImmediate(tempMeshes[i]);

            matsOut = matsList.ToArray();
            return finalMesh;
        }

        private void EnsureDragonMeshesAndMats()
        {
            if (_dragonHeadMesh != null && _dragonSegMeshes != null) return;

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            // Vảy Rồng cổ đại có Albedo + Normal Map nổi khối, hạ emission bệt để vảy bắt nắng & đổ bóng 3D thực tế!
            Material scaleCrimson = MakeMat(urpLit, new Color(0.68f, 0.11f, 0.08f), new Color(0.14f, 0.02f, 0.01f), 0.42f, 0.46f, PbrSurfaceKind.DragonScale);
            Material bellyGold = MakeMat(urpLit, new Color(0.88f, 0.68f, 0.20f), new Color(0.22f, 0.14f, 0.03f), 0.76f, 0.56f, PbrSurfaceKind.ForgedMetal);
            Material maneFlame = MakeMat(urpLit, new Color(1.0f, 0.40f, 0.08f), new Color(2.2f, 0.75f, 0.10f), 0.1f, 0.35f);
            Material eyeBright = MakeMat(urpLit, new Color(1.0f, 0.96f, 0.35f), new Color(3.2f, 2.4f, 0.30f), 0f, 0.5f);
            Material[] allMats = { scaleCrimson, bellyGold, maneFlame, eyeBright };

            var tempCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Mesh unitCube = tempCube.GetComponent<MeshFilter>().sharedMesh;
            DestroyImmediate(tempCube);

            // 1. Gộp toàn bộ 19 khối Đầu Rồng (mõm, hàm, mắt, sừng hươu 2 nhánh, râu rồng, bờm lửa 6 hướng) thành 1 Mesh duy nhất!
            var headBuckets = new List<CombineInstance>[4]
            {
                new List<CombineInstance>(), new List<CombineInstance>(), new List<CombineInstance>(), new List<CombineInstance>()
            };
            AddDragonPartCube(headBuckets, 0, unitCube, new Vector3(0f, 0.1f, 0f), new Vector3(0.92f, 0.78f, 1.10f), Quaternion.identity);
            AddDragonPartCube(headBuckets, 0, unitCube, new Vector3(0f, 0.04f, 0.88f), new Vector3(0.68f, 0.42f, 0.88f), Quaternion.identity);
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(0f, -0.26f, 0.75f), new Vector3(0.56f, 0.20f, 0.78f), Quaternion.identity);
            AddDragonPartCube(headBuckets, 3, unitCube, new Vector3(-0.42f, 0.24f, 0.45f), new Vector3(0.16f, 0.16f, 0.18f), Quaternion.identity);
            AddDragonPartCube(headBuckets, 3, unitCube, new Vector3(0.42f, 0.24f, 0.45f), new Vector3(0.16f, 0.16f, 0.18f), Quaternion.identity);
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(-0.40f, 0.42f, 0.35f), new Vector3(0.24f, 0.10f, 0.45f), Quaternion.identity);
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(0.40f, 0.42f, 0.35f), new Vector3(0.24f, 0.10f, 0.45f), Quaternion.identity);
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(-0.32f, 0.72f, -0.28f), new Vector3(0.14f, 0.78f, 0.14f), Quaternion.Euler(-38f, 0f, 18f));
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(-0.54f, 0.96f, -0.58f), new Vector3(0.10f, 0.50f, 0.10f), Quaternion.Euler(-20f, 0f, 40f));
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(0.32f, 0.72f, -0.28f), new Vector3(0.14f, 0.78f, 0.14f), Quaternion.Euler(-38f, 0f, -18f));
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(0.54f, 0.96f, -0.58f), new Vector3(0.10f, 0.50f, 0.10f), Quaternion.Euler(-20f, 0f, -40f));
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(-0.62f, -0.08f, 0.95f), new Vector3(0.85f, 0.08f, 0.08f), Quaternion.Euler(0f, 35f, -14f));
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(0.62f, -0.08f, 0.95f), new Vector3(0.85f, 0.08f, 0.08f), Quaternion.Euler(0f, -35f, 14f));
            for (int m = 0; m < 6; m++)
            {
                float a = m * 60f * Mathf.Deg2Rad;
                AddDragonPartCube(headBuckets, 2, unitCube,
                    new Vector3(Mathf.Cos(a) * 0.56f, Mathf.Sin(a) * 0.52f, -0.58f),
                    new Vector3(0.26f, 0.26f, 0.65f),
                    Quaternion.Euler(Mathf.Sin(a) * 20f, -Mathf.Cos(a) * 20f, 0f));
            }
            _dragonHeadMesh = BuildCombinedMultiSubmesh(headBuckets, allMats, "CombinedDragonHeadMesh", out _dragonHeadMats);

            // 2. Gộp từng đốt thân (0..13) thành 14 đốt chồng khớp dày (42% overlap) giúp uốn lượn cực mạnh mà tuyệt đối không tách đốt!
            const int segCount = DragonSegCount;
            _dragonSegMeshes = new Mesh[segCount];
            _dragonSegMats = new Material[segCount][];
            for (int i = 0; i < segCount; i++)
            {
                float t = i / (float)(segCount - 1);
                float segSize = Mathf.Lerp(0.92f, 0.28f, t);
                float segLen = Mathf.Lerp(1.08f, 0.96f, t);
                var segBuckets = new List<CombineInstance>[4]
                {
                    new List<CombineInstance>(), new List<CombineInstance>(), new List<CombineInstance>(), new List<CombineInstance>()
                };

                AddDragonPartCube(segBuckets, 0, unitCube, Vector3.zero, new Vector3(segSize, segSize * 0.94f, segLen), Quaternion.identity);
                AddDragonPartCube(segBuckets, 1, unitCube, new Vector3(0f, -segSize * 0.42f, 0f), new Vector3(segSize * 0.74f, segSize * 0.24f, segLen * 0.96f), Quaternion.identity);
                AddDragonPartCube(segBuckets, 2, unitCube, new Vector3(0f, segSize * 0.62f, 0f), new Vector3(0.13f, segSize * 0.56f, 0.58f), Quaternion.identity);

                if (i == 2 || i == 8)
                {
                    AddDragonPartCube(segBuckets, 0, unitCube, new Vector3(-segSize * 0.68f, -segSize * 0.45f, 0f), new Vector3(0.24f, 0.65f, 0.24f), Quaternion.identity);
                    AddDragonPartCube(segBuckets, 1, unitCube, new Vector3(-segSize * 0.68f, -segSize * 0.80f, 0.14f), new Vector3(0.32f, 0.16f, 0.36f), Quaternion.identity);
                    AddDragonPartCube(segBuckets, 0, unitCube, new Vector3(segSize * 0.68f, -segSize * 0.45f, 0f), new Vector3(0.24f, 0.65f, 0.24f), Quaternion.identity);
                    AddDragonPartCube(segBuckets, 1, unitCube, new Vector3(segSize * 0.68f, -segSize * 0.80f, 0.14f), new Vector3(0.32f, 0.16f, 0.36f), Quaternion.identity);
                }

                if (i == segCount - 1)
                    AddDragonPartCube(segBuckets, 2, unitCube, new Vector3(0f, 0.08f, -0.78f), new Vector3(0.58f, 0.58f, 1.35f), Quaternion.identity);

                _dragonSegMeshes[i] = BuildCombinedMultiSubmesh(segBuckets, allMats, $"CombinedDragonSegMesh_{i}", out _dragonSegMats[i]);
            }
        }

        private PooledDragon AcquireEasternDragon(string name, Vector3 pos, Quaternion rot, float scale, bool withRichVfx)
        {
            EnsureDragonMeshesAndMats();

            PooledDragon pd = null;
            while (_dragonPool.Count > 0 && (pd == null || pd.Root == null || pd.Segments == null || pd.Segments.Length != DragonSegCount))
            {
                if (pd != null && pd.Root != null) Destroy(pd.Root);
                pd = _dragonPool.Pop();
            }
            if (pd != null && (pd.Root == null || pd.Segments == null || pd.Segments.Length != DragonSegCount))
            {
                if (pd.Root != null) Destroy(pd.Root);
                pd = null;
            }

            if (pd == null || pd.Root == null)
            {
                var root = new GameObject(name);
                var headGo = new GameObject("EasternDragonHead");
                headGo.transform.SetParent(root.transform, false);
                headGo.transform.localPosition = new Vector3(0f, 0.30f, DragonHeadBaseZ);
                headGo.AddComponent<MeshFilter>().sharedMesh = _dragonHeadMesh;
                var hmr = headGo.AddComponent<MeshRenderer>();
                hmr.sharedMaterials = _dragonHeadMats;
                hmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                const int segCount = DragonSegCount;
                var segs = new Transform[segCount];
                for (int i = 0; i < segCount; i++)
                {
                    float t = i / (float)(segCount - 1);
                    var segGo = new GameObject($"DragonSeg_{i}");
                    segGo.transform.SetParent(root.transform, false);
                    segGo.transform.localPosition = new Vector3(0f, 0.18f - t * 0.18f, DragonHeadBaseZ - (i + 1) * DragonSegSpacing);
                    segGo.AddComponent<MeshFilter>().sharedMesh = _dragonSegMeshes[i];
                    var smr = segGo.AddComponent<MeshRenderer>();
                    smr.sharedMaterials = _dragonSegMats[i];
                    smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    segs[i] = segGo.transform;
                }

                pd = new PooledDragon { Root = root, Head = headGo.transform, Segments = segs };
            }

            pd.Root.name = name;
            pd.Root.transform.position = pos;
            pd.Root.transform.rotation = rot;
            pd.Root.transform.localScale = Vector3.one * scale;
            pd.Root.SetActive(true);

            // Reset lại vị trí đầu và từng đốt thân trước khi uốn sóng
            if (pd.Head != null)
            {
                pd.Head.localPosition = new Vector3(0f, 0.30f, DragonHeadBaseZ);
                pd.Head.localRotation = Quaternion.identity;
            }
            for (int i = 0; i < pd.Segments.Length; i++)
            {
                float t = i / (float)(pd.Segments.Length - 1);
                pd.Segments[i].localPosition = new Vector3(0f, 0.18f - t * 0.18f, DragonHeadBaseZ - (i + 1) * DragonSegSpacing);
                pd.Segments[i].localRotation = Quaternion.identity;
            }

            if (withRichVfx)
            {
                if (_activeAuraLights < MaxActiveAuraLights)
                {
                    if (pd.AuraLight == null)
                    {
                        var lGo = new GameObject("DragonAuraLight");
                        lGo.transform.SetParent(pd.Root.transform, false);
                        var l = lGo.AddComponent<Light>();
                        l.type = LightType.Point;
                        l.color = new Color(1.0f, 0.58f, 0.18f);
                        l.range = 18f;
                        l.intensity = 24f;
                        l.shadows = LightShadows.None;
                        pd.AuraLight = l;
                    }
                    pd.AuraLight.enabled = true;
                    pd.LightActive = true;
                    _activeAuraLights++;
                }
                else if (pd.AuraLight != null)
                {
                    pd.AuraLight.enabled = false;
                }

                if (_activeTrailSystems < MaxActiveTrailSystems)
                {
                    if (pd.TrailPs == null)
                        pd.TrailPs = CreatePooledTrailEmbers(pd.Root.transform, new Color(1.0f, 0.45f, 0.10f), new Color(1.0f, 0.85f, 0.28f), 2.2f);
                    if (pd.TrailPs != null)
                    {
                        pd.TrailPs.gameObject.SetActive(true);
                        pd.TrailPs.Clear();
                        pd.TrailPs.Play();
                        pd.TrailActive = true;
                        _activeTrailSystems++;
                    }
                }
                else if (pd.TrailPs != null)
                {
                    pd.TrailPs.gameObject.SetActive(false);
                }
            }
            else
            {
                if (pd.AuraLight != null) pd.AuraLight.enabled = false;
                if (pd.TrailPs != null) pd.TrailPs.gameObject.SetActive(false);
            }

            return pd;
        }

        private void ReleaseEasternDragon(PooledDragon pd)
        {
            if (pd == null) return;

            if (pd.LightActive)
            {
                pd.LightActive = false;
                _activeAuraLights = Mathf.Max(0, _activeAuraLights - 1);
            }
            if (pd.AuraLight != null) pd.AuraLight.enabled = false;

            if (pd.TrailActive)
            {
                pd.TrailActive = false;
                _activeTrailSystems = Mathf.Max(0, _activeTrailSystems - 1);
            }
            if (pd.TrailPs != null)
            {
                pd.TrailPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                pd.TrailPs.gameObject.SetActive(false);
            }

            if (pd.Root == null) return;

            if (_dragonPool.Count < 32)
            {
                pd.Root.SetActive(false);
                _dragonPool.Push(pd);
            }
            else
            {
                Destroy(pd.Root);
            }
        }

        private void AnimateEasternDragon(Transform[] segments, float waveSpeed, float waveAmp, Transform head = null, float phaseOffset = 0f)
        {
            if (segments == null || segments.Length == 0) return;

            float headPhase = Time.time * waveSpeed + phaseOffset;
            float hx = Mathf.Sin(headPhase + 0.35f) * (waveAmp * 0.24f);
            float hy = 0.30f + Mathf.Sin(headPhase * 0.78f + 1.1f) * (waveAmp * 0.16f);
            Vector3 headPos = new Vector3(hx, hy, DragonHeadBaseZ);

            // Ràng buộc chiều dài khớp nối cứng (Constant Arc-Length Kinematic Spine):
            // Khoảng cách giữa 2 đốt liên tiếp LUÔN bằng đúng DragonSegSpacing (0.62m < chiều dài đốt 1.08m)
            // và mỗi đốt xoay mặt trước cắm thẳng vào tâm đốt phía trước -> Uốn lượn cực mạnh mà TUYỆT ĐỐI KHÔNG BAO GIỜ tách đốt!
            int lastIdx = Mathf.Max(1, segments.Length - 1);
            Vector3 prevPos = headPos;
            Vector3 firstSegPos = headPos - Vector3.forward * DragonSegSpacing;

            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i] == null) continue;
                float tNorm = i / (float)lastIdx;
                float phase = headPhase - (i + 1) * 0.62f;

                // Sóng chữ S ngang + sóng cuộn mây dọc mạnh dần từ cổ về đuôi
                float amp = waveAmp * (0.30f + Mathf.Pow(tNorm, 0.85f) * 1.48f);
                float desiredX = Mathf.Sin(phase) * amp;
                float desiredY = (0.18f - tNorm * 0.18f) + Mathf.Sin(phase * 0.78f + 0.85f) * (amp * 0.56f);

                // Tính vector độ lệch từ đốt trước sang điểm sóng và khóa khoảng cách cứng đúng bằng DragonSegSpacing
                Vector2 lateral = new Vector2(desiredX - prevPos.x, desiredY - prevPos.y);
                float maxLat = DragonSegSpacing * 0.72f; // Góc bẻ tối đa ~46 độ/khớp để cong dẻo như lụa nhưng vảy không bao giờ bung hở
                if (lateral.magnitude > maxLat)
                    lateral = lateral.normalized * maxLat;

                float dz = -Mathf.Sqrt(Mathf.Max(0.05f, DragonSegSpacing * DragonSegSpacing - lateral.sqrMagnitude));
                Vector3 curPos = prevPos + new Vector3(lateral.x, lateral.y, dz);

                segments[i].localPosition = curPos;

                Vector3 toPrev = prevPos - curPos;
                if (toPrev.sqrMagnitude > 0.0001f)
                {
                    Vector3 fwd = toPrev.normalized;
                    float roll = -Mathf.Sin(phase) * Mathf.Clamp(amp * 18f, 7f, 26f);
                    Vector3 upRoll = Quaternion.AngleAxis(roll, fwd) * Vector3.up;
                    segments[i].localRotation = Quaternion.LookRotation(fwd, upRoll);
                }

                if (i == 0) firstSegPos = curPos;
                prevPos = curPos;
            }

            if (head != null)
            {
                head.localPosition = headPos;
                Vector3 neckDir = (headPos - firstSegPos);
                if (neckDir.sqrMagnitude > 0.0001f)
                {
                    // Đầu rồng nối thẳng mượt theo hướng cổ + hơi ngẩng nhẹ uy quyền
                    Vector3 blendedFwd = Vector3.Slerp(Vector3.forward, neckDir.normalized, 0.65f);
                    float headRoll = -Mathf.Sin(headPhase + 0.35f) * Mathf.Clamp(waveAmp * 12f, 5f, 16f);
                    Vector3 upRoll = Quaternion.AngleAxis(headRoll, blendedFwd) * Vector3.up;
                    head.localRotation = Quaternion.LookRotation(blendedFwd, upRoll);
                }
            }
        }

        private static void AddVfxQuad(List<Vector3> verts, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
            tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
        }

        private static Mesh BuildHollowRingMesh(string name, float innerR, float outerR, int segs)
        {
            var verts = new List<Vector3>(segs * 4);
            var tris = new List<int>(segs * 6);
            for (int i = 0; i < segs; i++)
            {
                float a0 = (i / (float)segs) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                Vector3 p0i = new Vector3(Mathf.Cos(a0) * innerR, 0f, Mathf.Sin(a0) * innerR);
                Vector3 p0o = new Vector3(Mathf.Cos(a0) * outerR, 0f, Mathf.Sin(a0) * outerR);
                Vector3 p1o = new Vector3(Mathf.Cos(a1) * outerR, 0f, Mathf.Sin(a1) * outerR);
                Vector3 p1i = new Vector3(Mathf.Cos(a1) * innerR, 0f, Mathf.Sin(a1) * innerR);
                AddVfxQuad(verts, tris, p0i, p0o, p1o, p1i);
            }
            var m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildDragonRuneRingMesh()
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            const int segs = 48;

            // 2 vòng viền mảnh đồng tâm + 16 răng cổ ngữ + 8 điểm kim cương sắc nét quanh vành
            float[] rIn = { 0.93f, 0.72f };
            float[] rOut = { 1.00f, 0.77f };
            for (int r = 0; r < 2; r++)
            {
                for (int i = 0; i < segs; i++)
                {
                    float a0 = (i / (float)segs) * Mathf.PI * 2f;
                    float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                    AddVfxQuad(verts, tris,
                        new Vector3(Mathf.Cos(a0) * rIn[r], 0f, Mathf.Sin(a0) * rIn[r]),
                        new Vector3(Mathf.Cos(a0) * rOut[r], 0f, Mathf.Sin(a0) * rOut[r]),
                        new Vector3(Mathf.Cos(a1) * rOut[r], 0f, Mathf.Sin(a1) * rOut[r]),
                        new Vector3(Mathf.Cos(a1) * rIn[r], 0f, Mathf.Sin(a1) * rIn[r]));
                }
            }

            // 16 vạch cổ ngữ nối giữa 2 vòng tròn
            for (int i = 0; i < 16; i++)
            {
                float a = (i / 16f) * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 side = new Vector3(-dir.z, 0f, dir.x) * (i % 2 == 0 ? 0.038f : 0.020f);
                float r0 = i % 2 == 0 ? 0.74f : 0.78f;
                float r1 = i % 2 == 0 ? 1.12f : 0.95f;
                AddVfxQuad(verts, tris, dir * r0 - side, dir * r1 - side, dir * r1 + side, dir * r0 + side);
            }

            var m = new Mesh { name = "VfxDragonRuneRing" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildDragonOctagramMesh()
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            // 2 hình vuông rỗng mảnh xoay lệch 45 độ tạo ngôi sao 8 cánh Bát Quái Long Ấn sắc nét
            for (int sq = 0; sq < 2; sq++)
            {
                float baseAng = sq * 45f * Mathf.Deg2Rad;
                Vector3[] corners = new Vector3[4];
                for (int c = 0; c < 4; c++)
                {
                    float a = baseAng + c * 90f * Mathf.Deg2Rad;
                    corners[c] = new Vector3(Mathf.Cos(a) * 0.96f, 0f, Mathf.Sin(a) * 0.96f);
                }
                for (int e = 0; e < 4; e++)
                {
                    Vector3 p0 = corners[e];
                    Vector3 p1 = corners[(e + 1) % 4];
                    Vector3 edge = (p1 - p0).normalized;
                    Vector3 perp = new Vector3(-edge.z, 0f, edge.x) * 0.036f;
                    AddVfxQuad(verts, tris, p0 - perp, p1 - perp, p1 + perp, p0 + perp);
                }
            }
            var m = new Mesh { name = "VfxDragonOctagram" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildDragonHelixRibbonMesh()
        {
            // Dải ruy-băng xoắn ốc 3D thực thụ (2.25 vòng xoắn vút lên cao, thu nhọn 2 đầu mượt mà)
            var verts = new List<Vector3>();
            var tris = new List<int>();
            const int steps = 42;
            const float turns = 2.25f;

            for (int i = 0; i < steps; i++)
            {
                float t0 = i / (float)steps;
                float t1 = (i + 1) / (float)steps;

                float a0 = t0 * turns * Mathf.PI * 2f;
                float a1 = t1 * turns * Mathf.PI * 2f;

                float r0 = Mathf.Lerp(1.05f, 0.55f, t0);
                float r1 = Mathf.Lerp(1.05f, 0.55f, t1);

                float w0 = Mathf.Sin(t0 * Mathf.PI) * 0.42f + 0.04f;
                float w1 = Mathf.Sin(t1 * Mathf.PI) * 0.42f + 0.04f;

                float y0 = t0 * 5.2f;
                float y1 = t1 * 5.2f;

                Vector3 c0 = new Vector3(Mathf.Cos(a0) * r0, y0, Mathf.Sin(a0) * r0);
                Vector3 c1 = new Vector3(Mathf.Cos(a1) * r1, y1, Mathf.Sin(a1) * r1);
                AddVfxQuad(verts, tris,
                    c0 - Vector3.up * w0,
                    c0 + Vector3.up * w0,
                    c1 + Vector3.up * w1,
                    c1 - Vector3.up * w1);
            }

            var m = new Mesh { name = "VfxDragonHelixRibbon" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildDiamondShardMesh()
        {
            // Khối tinh thể thoi 8 mặt sắc nhọn 3D
            Vector3 top = new Vector3(0f, 0.65f, 0f);
            Vector3 bot = new Vector3(0f, -0.45f, 0f);
            Vector3 r = new Vector3(0.22f, 0f, 0f);
            Vector3 l = new Vector3(-0.22f, 0f, 0f);
            Vector3 f = new Vector3(0f, 0f, 0.22f);
            Vector3 b = new Vector3(0f, 0f, -0.22f);

            var verts = new Vector3[] { top, bot, r, f, l, b };
            var tris = new int[]
            {
                0, 3, 2,  0, 4, 3,  0, 5, 4,  0, 2, 5,
                1, 2, 3,  1, 3, 4,  1, 4, 5,  1, 5, 2
            };
            var m = new Mesh { name = "VfxDiamondShard" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildPortalDiscMesh()
        {
            const int segs = 32;
            var verts = new Vector3[segs + 1];
            var tris = new int[segs * 3];
            verts[0] = Vector3.zero;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                verts[i + 1] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                int next = (i + 1) % segs;
                tris[i * 3] = 0;
                tris[i * 3 + 1] = next + 1;
                tris[i * 3 + 2] = i + 1;
            }
            var m = new Mesh { name = "VfxPortalDisc" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private void EnsureDragonVfxMeshes()
        {
            if (_vfxHollowRingMesh == null) _vfxHollowRingMesh = BuildHollowRingMesh("VfxHollowRing", 0.85f, 1.0f, 44);
            if (_vfxRuneRingMesh == null) _vfxRuneRingMesh = BuildDragonRuneRingMesh();
            if (_vfxOctagramMesh == null) _vfxOctagramMesh = BuildDragonOctagramMesh();
            if (_vfxHelixRibbonMesh == null) _vfxHelixRibbonMesh = BuildDragonHelixRibbonMesh();
            if (_vfxDiamondShardMesh == null) _vfxDiamondShardMesh = BuildDiamondShardMesh();
            if (_vfxPortalDiscMesh == null) _vfxPortalDiscMesh = BuildPortalDiscMesh();
        }

        private GameObject CreateVfxMeshObj(string name, Transform parent, Mesh mesh, Material mat, Vector3 localPos, Vector3 localScale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        private Material MakeSharpVfxMat(Color color, bool additive, int queueOffset = 0)
        {
            string key = string.Concat("SHARPVFX|", additive ? "A|" : "T|", queueOffset, "|",
                Mathf.RoundToInt(color.r * 100f), ",", Mathf.RoundToInt(color.g * 100f), ",",
                Mathf.RoundToInt(color.b * 100f), ",", Mathf.RoundToInt(color.a * 100f));
            if (_sharedMatCache.TryGetValue(key, out Material cached) && cached != null)
                return cached;

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var mat = MakeTransparentMat(unlit, color);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f); // Render 2 mặt để nhìn sắc nét từ mọi góc
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + queueOffset;
            if (additive)
            {
                mat.SetFloat("_Blend", 2f);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            }
            _sharedMatCache[key] = mat;
            return mat;
        }

        /// <summary>
        /// Hiệu ứng xuất hiện Long Ấn Pháp Trận ĐA SẮC SẮC NÉT:
        /// Nền Hắc Diện Đỏ Đen + Vòng Cổ Ngữ Vàng Hoàng Kim + Sao 8 Cánh Xanh Ngọc Lôi Long + Lõi Đỏ Chu Sa
        /// + 3 Dải Khí Xoắn Ốc 3D (Đỏ / Xanh Ngọc / Vàng Kim) + Sóng Xung Kích 2 Tầng Màu + Tinh Thể Thoi Đa Sắc!
        /// </summary>
        private void SpawnDragonEmergenceVFX(Vector3 pos, Quaternion rot, float scale, bool withPillar)
        {
            StartCoroutine(DragonEmergenceVfxRoutine(pos, rot, scale, withPillar));
        }

        private IEnumerator DragonEmergenceVfxRoutine(Vector3 pos, Quaternion rot, float scale, bool withPillar)
        {
            EnsureDragonVfxMeshes();

            var root = new GameObject("__DragonEmergenceVFX");
            root.transform.position = pos;
            // Nếu là Đại Ấn mặt đất (withPillar) -> đặt nằm ngang trên đất; nếu là cổng trên không -> nghiêng hướng mặt ra phía rồng bay tới!
            root.transform.rotation = withPillar
                ? Quaternion.Euler(0f, rot.eulerAngles.y, 0f)
                : rot * Quaternion.Euler(78f, 0f, 0f);

            // Bảng màu đa sắc tách bạch rõ từng lớp theo renderQueue (nền tối vẽ trước -> nét Vàng/Xanh/Đỏ/Tím vẽ sắc nét đè lên trên!)
            Material matDarkBase = MakeSharpVfxMat(new Color(0.11f, 0.02f, 0.06f, 0.80f), false, 0);        // Nền Hắc Diện Đỏ Đen tương phản sâu
            Material matGoldSharp = MakeSharpVfxMat(new Color(1.00f, 0.82f, 0.14f, 0.96f), false, 2);       // Vàng Hoàng Kim sắc nét
            Material matCyanLightning = MakeSharpVfxMat(new Color(0.06f, 0.92f, 1.00f, 0.95f), false, 4);   // Xanh Ngọc Lôi Điện sắc lẹm
            Material matCrimsonFlame = MakeSharpVfxMat(new Color(1.00f, 0.14f, 0.08f, 0.95f), false, 6);    // Đỏ Chu Sa Hỏa Long rực rỡ
            Material matVioletRift = MakeSharpVfxMat(new Color(0.68f, 0.16f, 1.00f, 0.94f), false, 8);      // Tím Điện Không Gian
            Material matWhiteSpark = MakeSharpVfxMat(new Color(1.25f, 1.45f, 1.65f, 0.92f), true, 10);      // Trắng Lam chói lõi (Additive)
            Material matShockCyan = MakeSharpVfxMat(new Color(0.10f, 1.10f, 1.35f, 0.88f), true, 10);       // Sóng Xung Kích Xanh Ngọc
            Material matShockCrimson = MakeSharpVfxMat(new Color(1.30f, 0.25f, 0.08f, 0.88f), true, 11);    // Sóng Xung Kích Đỏ Cam

            // 1. Nền tròn Hắc Diện Đỏ Đen giúp mọi hoa văn phát sáng bên trên nổi bật sắc như dao
            GameObject darkDisc = CreateVfxMeshObj("PortalDarkBase", root.transform, _vfxPortalDiscMesh, matDarkBase,
                Vector3.up * 0.04f, Vector3.one * (0.4f * scale));

            // 2. Vòng Cổ Ngữ Long Tộc Ngoài (Vàng Hoàng Kim — 16 tia cổ ngữ sắc nét)
            GameObject runeOuter = CreateVfxMeshObj("DragonRuneOuter", root.transform, _vfxRuneRingMesh, matGoldSharp,
                Vector3.up * 0.10f, Vector3.one * (0.4f * scale));

            // 3. Ngôi Sao 8 Cánh Bát Quái Rỗng Giữa (Xanh Ngọc Lôi Long — xoay ngược chiều!)
            GameObject octagram = CreateVfxMeshObj("DragonOctagramCyan", root.transform, _vfxOctagramMesh, matCyanLightning,
                Vector3.up * 0.15f, Vector3.one * (0.3f * scale));

            // 4. Vòng Lõi Rỗng Đỏ Chu Sa + Vòng Tím Điện Phá Không
            GameObject innerCrimson = CreateVfxMeshObj("DragonInnerCrimson", root.transform, _vfxHollowRingMesh, matCrimsonFlame,
                Vector3.up * 0.19f, Vector3.one * (0.25f * scale));
            GameObject innerViolet = CreateVfxMeshObj("DragonInnerViolet", root.transform, _vfxHollowRingMesh, matVioletRift,
                Vector3.up * 0.23f, Vector3.one * (0.20f * scale));

            // 5. 4 Lưỡi Rạch Không Gian Sắc Nhọn màu Trắng Lam ở tâm lúc Rồng phá cổng chui ra
            var riftRoot = new GameObject("SpatialRiftBlades");
            riftRoot.transform.SetParent(root.transform, false);
            riftRoot.transform.localPosition = Vector3.up * 0.28f;
            for (int i = 0; i < 4; i++)
            {
                var blade = CreateVfxMeshObj($"RiftBlade_{i}", riftRoot.transform, _vfxDiamondShardMesh,
                    i % 2 == 0 ? matWhiteSpark : matCyanLightning, Vector3.zero,
                    new Vector3(0.42f * scale, 2.6f * scale, 0.12f * scale));
                blade.transform.localRotation = Quaternion.Euler(90f, i * 45f, 0f);
            }

            // 6. 2 Vòng Sóng Xung Kích Rỗng Khác Màu (Vòng 1: Xanh Ngọc Lam, Vòng 2: Đỏ Cam Hỏa Long)
            GameObject shockCyan = CreateVfxMeshObj("ShockRingCyan", root.transform, _vfxHollowRingMesh, matShockCyan,
                Vector3.up * 0.25f, Vector3.one * (0.5f * scale));
            GameObject shockCrimson = CreateVfxMeshObj("ShockRingCrimson", root.transform, _vfxHollowRingMesh, matShockCrimson,
                Vector3.up * 0.32f, Vector3.one * (0.3f * scale));

            // 7. Bộ 3 Dải Khí Xoắn Ốc 3D ĐA SẮC (Đỏ Hỏa Long + Xanh Ngọc Lôi Điện + Vàng Hoàng Kim)
            GameObject helixRed = null;
            GameObject helixCyan = null;
            GameObject helixGold = null;
            if (withPillar)
            {
                helixRed = CreateVfxMeshObj("DragonHelixRed", root.transform, _vfxHelixRibbonMesh, matCrimsonFlame,
                    Vector3.up * 0.2f, Vector3.one * scale);
                helixCyan = CreateVfxMeshObj("DragonHelixCyan", root.transform, _vfxHelixRibbonMesh, matCyanLightning,
                    Vector3.up * 0.2f, Vector3.one * (scale * 0.88f));
                helixCyan.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                helixGold = CreateVfxMeshObj("DragonHelixGold", root.transform, _vfxHelixRibbonMesh, matGoldSharp,
                    Vector3.up * 0.2f, Vector3.one * (scale * 0.62f));
                helixGold.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            }

            // 8. Tinh Thể Thoi 3D Đa Sắc (Vàng Kim / Xanh Ngọc / Đỏ Rực / Tím) bắn xoắn ốc lên cao
            int shardCount = withPillar ? 12 : 8;
            Transform[] shards = new Transform[shardCount];
            float[] shardAngles = new float[shardCount];
            float[] shardSpeeds = new float[shardCount];
            Material[] shardPalette = { matGoldSharp, matCyanLightning, matCrimsonFlame, matVioletRift };
            for (int i = 0; i < shardCount; i++)
            {
                var sh = CreateVfxMeshObj($"DragonCrystalShard_{i}", root.transform, _vfxDiamondShardMesh,
                    shardPalette[i % shardPalette.Length], Vector3.zero, Vector3.one * (0.65f * scale));
                shards[i] = sh.transform;
                shardAngles[i] = (i / (float)shardCount) * Mathf.PI * 2f;
                shardSpeeds[i] = Random.Range(0.85f, 1.30f);
            }

            AddAuraLight(root.transform, new Color(0.55f, 0.82f, 1.0f), 14f * scale, 28f);

            float dur = withPillar ? 1.05f : 0.72f;
            float elapsed = 0f;
            while (elapsed < dur && root != null)
            {
                elapsed += Time.deltaTime;
                float r = Mathf.Clamp01(elapsed / dur);
                float inv = 1f - r;
                float easeOut = 1f - inv * inv;
                float popIn = Mathf.Clamp01(r / 0.18f);
                float fadeOut = r < 0.70f ? 1f : Mathf.Clamp01((1f - r) / 0.30f);
                float sealEnvelope = popIn * fadeOut;

                // Nền tối giữ vững tương phản rồi thu gọn cùng pháp trận
                if (darkDisc != null)
                {
                    float ds = Mathf.Lerp(0.8f, 3.05f, easeOut) * scale * sealEnvelope;
                    darkDisc.transform.localScale = new Vector3(ds, 1f, ds);
                }

                // Vòng cổ ngữ Vàng Hoàng Kim xoay thuận chiều
                if (runeOuter != null)
                {
                    float s = Mathf.Lerp(1.0f, 3.35f, easeOut) * scale * sealEnvelope;
                    runeOuter.transform.localScale = new Vector3(s, 1f, s);
                    runeOuter.transform.Rotate(0f, 145f * Time.deltaTime, 0f, Space.Self);
                }

                // Ngôi sao 8 cánh Xanh Ngọc xoay ngược chiều cực sắc nét
                if (octagram != null)
                {
                    float s = Mathf.Lerp(0.75f, 2.55f, easeOut) * scale * sealEnvelope;
                    octagram.transform.localScale = new Vector3(s, 1f, s);
                    octagram.transform.Rotate(0f, -210f * Time.deltaTime, 0f, Space.Self);
                }

                // 2 vòng lõi Đỏ Chu Sa & Tím Điện xoay nhanh quanh tâm
                if (innerCrimson != null)
                {
                    float s = Mathf.Lerp(0.6f, 1.85f, easeOut) * scale * sealEnvelope;
                    innerCrimson.transform.localScale = new Vector3(s, 1f, s);
                    innerCrimson.transform.Rotate(0f, 260f * Time.deltaTime, 0f, Space.Self);
                }
                if (innerViolet != null)
                {
                    float s = Mathf.Lerp(0.45f, 1.25f, easeOut) * scale * sealEnvelope;
                    innerViolet.transform.localScale = new Vector3(s, 1f, s);
                    innerViolet.transform.Rotate(0f, -310f * Time.deltaTime, 0f, Space.Self);
                }

                // 4 lưỡi rạch không gian bung chói lúc đầu (0 -> 0.40s) rồi thu sắc
                if (riftRoot != null)
                {
                    float riftEnv = Mathf.Sin(Mathf.Clamp01(r / 0.45f) * Mathf.PI);
                    riftRoot.transform.localScale = Vector3.one * (Mathf.Lerp(0.4f, 1.55f, easeOut) * riftEnv);
                    riftRoot.transform.Rotate(0f, 180f * Time.deltaTime, 0f, Space.Self);
                }

                // 2 vòng sóng xung kích rỗng Xanh Ngọc & Đỏ Hỏa Long quét ngang lệch nhịp
                if (shockCyan != null)
                {
                    float sw = Mathf.Lerp(0.8f, 5.8f, 1f - inv * inv * inv) * scale;
                    shockCyan.transform.localScale = new Vector3(sw, 1f, sw) * Mathf.Clamp01(inv * 1.4f);
                }
                if (shockCrimson != null)
                {
                    float delayedR = Mathf.Clamp01((r - 0.08f) / 0.92f);
                    float dInv = 1f - delayedR;
                    float sw = Mathf.Lerp(0.6f, 4.9f, 1f - dInv * dInv) * scale;
                    shockCrimson.transform.localScale = new Vector3(sw, 1f, sw) * Mathf.Clamp01(dInv * 1.4f);
                }

                // 3 dải khí xoắn ốc 3D Đỏ - Xanh Ngọc - Vàng Kim xoay cuộn vút lên trời theo Rồng!
                if (helixRed != null)
                {
                    float hr = Mathf.Lerp(1.55f, 1.05f, r) * scale * fadeOut;
                    float hy = Mathf.Lerp(0.85f, 2.35f, easeOut) * scale;
                    helixRed.transform.localScale = new Vector3(hr, hy, hr);
                    helixRed.transform.Rotate(0f, 340f * Time.deltaTime, 0f, Space.Self);
                }
                if (helixCyan != null)
                {
                    float hr = Mathf.Lerp(1.35f, 0.92f, r) * scale * fadeOut;
                    float hy = Mathf.Lerp(0.95f, 2.65f, easeOut) * scale;
                    helixCyan.transform.localScale = new Vector3(hr, hy, hr);
                    helixCyan.transform.Rotate(0f, -380f * Time.deltaTime, 0f, Space.Self);
                }
                if (helixGold != null)
                {
                    float hr = Mathf.Lerp(0.95f, 0.55f, r) * scale * fadeOut;
                    float hy = Mathf.Lerp(1.1f, 3.0f, easeOut) * scale;
                    helixGold.transform.localScale = new Vector3(hr, hy, hr);
                    helixGold.transform.Rotate(0f, 460f * Time.deltaTime, 0f, Space.Self);
                }

                // Các mảnh tinh thể thoi đa sắc xoáy vòng bay vút lên
                for (int i = 0; i < shards.Length; i++)
                {
                    if (shards[i] == null) continue;
                    float a = shardAngles[i] + elapsed * 4.4f * shardSpeeds[i];
                    float rad = Mathf.Lerp(0.85f, withPillar ? 3.8f : 2.8f, easeOut) * scale;
                    float h = Mathf.Lerp(0.25f, (withPillar ? 10.5f : 3.2f) * shardSpeeds[i], easeOut) * scale;
                    shards[i].localPosition = new Vector3(Mathf.Cos(a) * rad, h, Mathf.Sin(a) * rad);
                    shards[i].localRotation = Quaternion.Euler(elapsed * 260f, a * Mathf.Rad2Deg, elapsed * 180f);
                    shards[i].localScale = Vector3.one * (0.68f * scale * inv);
                }

                yield return null;
            }

            if (root != null) Destroy(root);
        }

        private GameObject BuildVolcanicMeteor(Vector3 pos, float size)
        {
            var root = new GameObject("VolcanicMeteor");
            root.transform.position = pos;

            // Lõi dung nham nóng rực bên trong
            var core = CreateEmissivePrimitive(PrimitiveType.Sphere, "MagmaCore", pos, Vector3.one * size,
                new Color(1.0f, 0.30f, 0.05f), new Color(4.2f, 1.2f, 0.15f));
            core.transform.SetParent(root.transform, true);

            // Các tảng đá núi lửa đen vỡ xung quanh lõi để trông chân thật thay vì quả cầu trơn
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material rockMat = MakeMat(urpLit, new Color(0.18f, 0.14f, 0.14f), new Color(0.25f, 0.05f, 0.02f), 0.15f, 0.25f);
            Vector3[] dirs = {
                new Vector3(1,0,0), new Vector3(-1,0,0), new Vector3(0,1,0),
                new Vector3(0,-1,0), new Vector3(0,0,1), new Vector3(0,0,-1),
                new Vector3(0.7f,0.7f,0), new Vector3(-0.7f,-0.7f,0.4f)
            };
            for (int i = 0; i < dirs.Length; i++)
            {
                var chunk = MakePart($"RockCrust_{i}", root.transform, dirs[i].normalized * (size * 0.36f), Vector3.one * (size * 0.46f), rockMat);
                chunk.transform.localRotation = Quaternion.Euler(i * 37f, i * 53f, i * 29f);
            }

            AddAuraLight(root.transform, new Color(1.0f, 0.40f, 0.10f), size * 4.5f, 45f);
            AddTrailEmbers(root.transform, new Color(1.0f, 0.32f, 0.05f), new Color(1.0f, 0.78f, 0.18f), size * 0.55f);
            return root;
        }

        private void AddAuraLight(Transform parent, Color color, float range, float intensity)
        {
            if (_activeAuraLights >= MaxActiveAuraLights) return;
            _activeAuraLights++;

            var go = new GameObject("SkillAuraLight");
            go.transform.SetParent(parent, false);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            go.AddComponent<BudgetToken>().CountLight = true;
        }

        private ParticleSystem CreatePooledTrailEmbers(Transform parent, Color colA, Color colB, float radius)
        {
            var go = new GameObject("SkillTrailVFX");
            go.transform.SetParent(parent, false);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.90f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.40f);
            main.maxParticles = 45;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(colA, colB);

            var emission = ps.emission;
            emission.rateOverTime = 24f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            psr.receiveShadows = false;
            if (_sharedEmberParticleMat == null)
            {
                Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                _sharedEmberParticleMat = MakeTransparentMat(pShader, Color.white);
            }
            psr.sharedMaterial = _sharedEmberParticleMat;
            return ps;
        }

        private void AddTrailEmbers(Transform parent, Color colA, Color colB, float radius)
        {
            if (_activeTrailSystems >= MaxActiveTrailSystems) return;
            _activeTrailSystems++;

            var ps = CreatePooledTrailEmbers(parent, colA, colB, radius);
            if (ps != null)
                ps.gameObject.AddComponent<BudgetToken>().CountTrail = true;
        }

        private IEnumerator JudgementCutDashRoutine()
        {
            _isBusyInSkill = true;
            ProceduralSfxManager.PlayDashBurst();
            Vector3 dashStart = transform.position;
            Vector3 dashDir = transform.forward;
            dashDir.y = 0f;
            if (dashDir.sqrMagnitude < 0.001f) dashDir = Vector3.forward;
            dashDir.Normalize();

            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-35f, 45f, 15f);
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Euler(16f, -20f, 0f);
            if (_headPivot != null) _headPivot.localRotation = Quaternion.Euler(-6f, 12f, 0f);

            const float dashDur = 0.13f;
            const float maxDashDist = 13f;
            float t = 0f;
            float moved = 0f;

            while (t < dashDur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dashDur);
                float targetMoved = Mathf.Lerp(0f, maxDashDist, 1f - (1f - r) * (1f - r));
                float delta = Mathf.Max(0f, targetMoved - moved);
                moved = targetMoved;

                Vector3 pos = transform.position;
                int subSteps = Mathf.Max(1, Mathf.CeilToInt(delta / 0.45f));
                Vector3 step = dashDir * (delta / subSteps);
                for (int s = 0; s < subSteps; s++)
                {
                    if (Mathf.Abs(step.x) > 0.0001f && CanMoveHorizontal(pos, new Vector3(Mathf.Sign(step.x), 0f, 0f), Mathf.Abs(step.x)))
                        pos.x += step.x;
                    if (Mathf.Abs(step.z) > 0.0001f && CanMoveHorizontal(pos, new Vector3(0f, 0f, Mathf.Sign(step.z)), Mathf.Abs(step.z)))
                        pos.z += step.z;
                }

                if (_isGrounded && TryRaycastGround(pos.x, pos.y + 1.8f, pos.z, 4.5f, out RaycastHit gHit))
                    pos.y = gHit.point.y;
                if (ProceduralSkyIslandMap.ActiveInstance != null &&
                    ProceduralSkyIslandMap.ActiveInstance.TryGetSafeFloorY(pos.x, pos.y, pos.z, out float safeY))
                {
                    pos.y = safeY;
                }
                transform.position = pos;
                yield return null;
            }

            Vector3 dashEnd = transform.position;
            if (_bladeMaster == null)
                _bladeMaster = GetComponent<BladeMasterController>() ?? gameObject.AddComponent<BladeMasterController>();
            ProceduralSfxManager.PlayBladeRiftSever();
            _bladeMaster.ExecuteJudgementCut(dashStart, dashEnd, dashDir, TriggerCameraShake, _nextJudgementCutBonusMul);
            _nextJudgementCutBonusMul = 1.0f;

            _statusBannerText = L("THỨ NGUYÊN TRẢM!", "RIFT SEVER!");
            _statusBannerTimer = 1.4f;

            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            if (_headPivot != null) _headPivot.localRotation = Quaternion.identity;
            _isBusyInSkill = false;
        }

        private IEnumerator VanKiemAimAndCastRoutine()
        {
            _isBusyInSkill = true;
            _isChannelingVanKiem = true;
            _vanKiemChargeTime = 0f;

            if (_bladeMaster == null)
                _bladeMaster = GetComponent<BladeMasterController>() ?? gameObject.AddComponent<BladeMasterController>();

            Vector3 aimPos = transform.position + transform.forward * 8f;
            if (Physics.Raycast(aimPos + Vector3.up * 20f, Vector3.down, out RaycastHit initHit, 50f))
                aimPos = initHit.point;

            _vanKiemTargetZone = _bladeMaster.BuildSwordTargetZone(aimPos, 6.2f);
            yield return null;

            while (true)
            {
                var kb = Keyboard.current;
                bool holdingK = (kb != null && kb.kKey.isPressed) || _isSkillBtnHeld;
                if (!holdingK && _vanKiemChargeTime >= 0.16f) break;
                if (_vanKiemChargeTime >= 2.5f) break;

                _vanKiemChargeTime += Time.deltaTime;

                if (_rightArmPivot != null)
                    _rightArmPivot.localRotation = Quaternion.Slerp(_rightArmPivot.localRotation, Quaternion.Euler(-140f, 0f, 15f), 12f * Time.deltaTime);

                float h = _joystickInput.x + _skillAimInput.x;
                float v = _joystickInput.y + _skillAimInput.y;
                if (kb != null)
                {
                    if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                    if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                    if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                    if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
                }
                Vector2 aimStick = new Vector2(h, v);
                if (aimStick.sqrMagnitude > 1f) aimStick.Normalize();

                Vector3 camFwd = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
                Vector3 camRight = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;
                Vector3 aimMove = camFwd * aimStick.y + camRight * aimStick.x;
                if (aimMove.sqrMagnitude > 0.001f)
                {
                    aimMove.Normalize();
                    aimPos += aimMove * 24f * Time.deltaTime;
                }

                Vector3 toAim = aimPos - transform.position;
                toAim.y = 0f;
                if (toAim.magnitude > 26f)
                    aimPos = transform.position + toAim.normalized * 26f;

                if (Physics.Raycast(aimPos + Vector3.up * 20f, Vector3.down, out RaycastHit aimHit, 50f))
                    aimPos = aimHit.point;

                if (toAim.sqrMagnitude > 0.05f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toAim.normalized), 12f * Time.deltaTime);

                if (_vanKiemTargetZone != null)
                {
                    _vanKiemTargetZone.transform.position = aimPos + Vector3.up * 0.14f;
                    _vanKiemTargetZone.transform.Rotate(0f, 65f * Time.deltaTime, 0f);
                }

                yield return null;
            }

            if (_stats != null) _stats.TrySpendEnergy(30f);
            _skill1MaxCooldown = 3.5f;
            _skill1Cooldown = _skill1MaxCooldown;
            if (_vanKiemTargetZone != null)
            {
                Destroy(_vanKiemTargetZone);
                _vanKiemTargetZone = null;
            }
            _isChannelingVanKiem = false;

            // Chỉ kiếm quyết phóng 1 thanh Phi Kiếm từ sau lưng lên trời mở ấn (0.22s)
            _bladeMaster.LaunchSkyTossSword(aimPos + Vector3.up * 9.0f);
            float tossT = 0f;
            while (tossT < 0.22f)
            {
                tossT += Time.deltaTime;
                float r = Mathf.Clamp01(tossT / 0.22f);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(Quaternion.Euler(-45f, 0f, 0f), Quaternion.Euler(-168f, 0f, 15f), r);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(-14f, -10f, 0f), r);
                if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(-24f, 0f, 0f), r);
                yield return null;
            }

            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            if (_headPivot != null) _headPivot.localRotation = Quaternion.identity;
            _isBusyInSkill = false;
            _vanKiemAimCoroutine = null;

            _bladeMaster.LaunchVanKiemQuyTong2(aimPos, TriggerCameraShake);
            _statusBannerText = L("VẠN KIẾM QUY TÔNG — CỰ KIẾM GIÁNG THẾ!", "MYRIAD SWORDS — TITAN BLADE DESCENT!");
            _statusBannerTimer = 2.0f;
        }

        private int DamageEnemiesInRadius(Vector3 center, float radius, float damage, float burnDuration = 0f, float burnDps = 0f, int swordMarkStacks = 0, float stunDuration = 0f, float explicitDmgMult = -1f)
        {
            float dmgMult = explicitDmgMult > 0f
                ? explicitDmgMult
                : (_stats != null ? (_isBusyInSkill ? _stats.Skill1DamageMultiplier : _stats.BasicAttackMultiplier) : 1f);
            // Cộng hưởng sát thương từ Nội Tại Kiếm Thánh (+5%/tầng, tối đa +30%)
            if (currentClass == HeroClass.KiemThanh && _classPassiveStacks > 0)
                dmgMult *= (1f + _classPassiveStacks * 0.05f);

            float scaledDamage = damage * dmgMult;
            float scaledBurn = burnDps * dmgMult;
            float scaledBleed = 9f * dmgMult;

            var enemies = ProceduralEnemy.ActiveEnemies;
            int hitCount = 0;
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                Vector3 diff = e.transform.position - center;
                diff.y = 0f;
                float effR = radius + (e.IsBoss ? e.HitRadius : 0f);
                if (diff.sqrMagnitude <= effR * effR)
                {
                    e.TakeDamage(scaledDamage);
                    hitCount++;
                    if (burnDuration > 0f && scaledBurn > 0f && !e.IsDead)
                        e.ApplyBurn(burnDuration, scaledBurn);
                    if (swordMarkStacks > 0 && !e.IsDead)
                        e.ApplySwordMark(4.0f, scaledBleed, swordMarkStacks);
                    if (stunDuration > 0f && !e.IsDead)
                        e.ApplyStun(stunDuration);
                }
            }
            if (hitCount > 0)
            {
                if (!_isBusyInSkill && _stats != null)
                    _stats.GainEnergy(3f);

                // Hút máu tích tầng của Tu La (kích hoạt khi bị đánh trúng: +3%/tầng, tối đa +15% Hút Máu)
                if (currentClass == HeroClass.TuLa && _classPassiveStacks > 0 && _stats != null)
                    _stats.Heal(Mathf.Min(_stats.maxHp * 0.06f, scaledDamage * hitCount * (_classPassiveStacks * 0.03f)));

                // Tích tầng Nội Tại khi chủ động đánh trúng (chỉ Kiếm Thánh; Tu La tích khi bị đánh trúng)
                if (currentClass == HeroClass.KiemThanh)
                    RegisterClassPassiveStack(center);
            }
            return hitCount;
        }

        private int _lastTimeToggleFrame = -1;

        private void CycleSkyTimeOfDay()
        {
            if (Time.frameCount == _lastTimeToggleFrame) return;
            _lastTimeToggleFrame = Time.frameCount;
            if (ProceduralSkyIslandMap.ActiveInstance == null) return;
            string label = ProceduralSkyIslandMap.ActiveInstance.CycleTimeOfDayPreset();
            _statusBannerText = L($"THỜI KHẮC: {label}", $"TIME: {label}");
            _statusBannerTimer = 2.0f;
        }

        private int _bossTeleportIndex;

        public void TeleportToDragonBossArena()
        {
            var positions = EnemyCampSpawner.AllBossArenaPositions;
            var names = EnemyCampSpawner.AllBossDisplayNames;
            int idx = _bossTeleportIndex % positions.Length;
            _bossTeleportIndex = (idx + 1) % positions.Length;

            Vector3 arenaCenter = positions[idx];
            float offsetZ = (idx == 0) ? -18f : -13f;
            Vector3 dest = arenaCenter + new Vector3(0f, 4f, offsetZ);
            if (Physics.Raycast(new Vector3(dest.x, dest.y + 24f, dest.z), Vector3.down, out RaycastHit hit, 60f))
                dest.y = hit.point.y + 0.08f;

            transform.position = dest;
            _verticalVelocity = 0f;
            _isGrounded = true;
            _jumpCount = 0;
            _skyWalkKickTimer = 0f;

            Vector3 lookBoss = arenaCenter - dest;
            lookBoss.y = 0f;
            if (lookBoss.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(lookBoss.normalized);
                _camYaw = transform.eulerAngles.y;
                _camPitch = 20f;
            }

            if (_stats != null)
            {
                _stats.Heal(_stats.maxHp);
                _stats.GainEnergy(100f);
            }

            _statusBannerText = $"BOSS {idx + 1}/{positions.Length}: {names[idx]}!";
            _statusBannerTimer = 2.4f;
        }

        private static readonly Vector3[] GuardianFormationOffsets =
        {
            new Vector3(-5.2f, 4.2f, -2.4f),
            new Vector3( 0.0f, 6.4f, -3.6f),
            new Vector3( 5.2f, 4.2f, -2.4f)
        };

        private void SpawnThreeGuardianDragons(float duration, Vector3? aimDir = null)
        {
            ClearOrbitDragons();
            _dragonUltTimer = duration;
            _guardianIdleTimer = 0f;
            _guardianFireIndex = 0;

            const float guardianTargetScale = 0.98f;

            // Đại Long Ấn Pháp Trận + Cột Hỏa Long dưới chân người chơi khi khai mở Tam Long Hộ Vệ
            SpawnDragonEmergenceVFX(transform.position + Vector3.up * 0.12f, transform.rotation, 1.75f, true);

            for (int i = 0; i < 3; i++)
            {
                Vector3 spawnPos = transform.TransformPoint(GuardianFormationOffsets[i]);
                // Cổng Long Ấn trên không riêng cho từng con Rồng chui ra!
                SpawnDragonEmergenceVFX(spawnPos, transform.rotation, 1.25f, false);

                var pd = AcquireEasternDragon($"GuardianEasternDragon_{i}",
                    spawnPos, transform.rotation, guardianTargetScale * 0.16f, false);
                _guardianDragons.Add(new GuardianDragonAgent
                {
                    Pooled = pd,
                    Root = pd != null ? pd.Root : null,
                    Segments = pd != null ? pd.Segments : null,
                    AttackCooldown = i * 0.35f, // Xoay vòng tấn công lệch nhịp cho đẹp mắt
                    SpawnAge = 0f,
                    TargetScale = guardianTargetScale,
                    WavePhaseOffset = i * 2.15f
                });
            }

            Vector3 rawDir = (aimDir.HasValue && aimDir.Value.sqrMagnitude > 0.001f) ? aimDir.Value : transform.forward;
            Vector3 castDir = new Vector3(rawDir.x, 0f, rawDir.z);
            if (castDir.sqrMagnitude < 0.001f) castDir = new Vector3(transform.forward.x, 0f, transform.forward.z);
            castDir = castDir.sqrMagnitude > 0.001f ? castDir.normalized : Vector3.forward;

            var ultVolleyHits = new HashSet<ProceduralEnemy>();
            float[] angles = { -12f, 0f, 12f };
            Vector3 launchOrigin = transform.position + castDir * 1.4f + Vector3.up * 1.55f;
            var vfx = EnsureClassVfx();
            for (int i = 0; i < angles.Length; i++)
            {
                Vector3 fanDir = Quaternion.AngleAxis(angles[i], Vector3.up) * castDir;
                vfx.LaunchDragonFireball(launchOrigin, fanDir, 25f, 22f, 3.2f, 38f, 3.5f, 12f, 0.92f, null, ultVolleyHits, 14f, TriggerCameraShake);
            }

            TriggerCameraShake(0.24f, 0.34f);
            _dragonBarrageCooldown = 0f;
            _statusBannerText = L("PHÁO ĐÀI 3 RỒNG! KÉO NÚT [L] CHỌN TÂM BẮN!", "TRI-DRAGON FORTRESS! DRAG [L] TO AIM CANNON!");
            _statusBannerTimer = 2.4f;
        }

        private void UpdateOrbitDragons()
        {
            if (_dragonBarrageCooldown > 0f)
                _dragonBarrageCooldown = Mathf.Max(0f, _dragonBarrageCooldown - Time.deltaTime);
            if (_skill1Cooldown > 0f)
                _skill1Cooldown = Mathf.Max(0f, _skill1Cooldown - Time.deltaTime);
            if (_skill2Cooldown > 0f)
                _skill2Cooldown = Mathf.Max(0f, _skill2Cooldown - Time.deltaTime);
            if (_thirdSkillCooldown > 0f)
                _thirdSkillCooldown = Mathf.Max(0f, _thirdSkillCooldown - Time.deltaTime);

            UpdateThirdSkillAimReticle();

            if (_guardianDragons.Count == 0)
            {
                HideDragonBarrageReticle();
                return;
            }
            if (_isDragonBarrageLaunching)
                return;

            _dragonUltTimer -= Time.deltaTime;
            if (_dragonUltTimer <= 0f)
            {
                ClearOrbitDragons();
                return;
            }

            // Cập nhật Vòng Chọn Tâm Bắn Súng khi kéo nút [L] (Mobile/Chuột) hoặc đang bật ngắm phím [L] trên PC
            bool draggingUlt = currentClass == HeroClass.LongToc && (_ultTouchId != -1 || _isDraggingUltMouse);
            if (draggingUlt || _isAimingDragonBarrage)
            {
                _guardianIdleTimer = 0f;
            }
            else
            {
                _guardianIdleTimer += Time.deltaTime;
                if (_guardianIdleTimer >= GuardianIdleDismissSec)
                {
                    DismissGuardianDragonsCleanly();
                    return;
                }
            }

            if (draggingUlt && _dragonBarrageCooldown <= 0f)
            {
                UpdateDragonBarrageReticleFromStick(_ultAimInput);
            }
            else if (_isAimingDragonBarrage && currentClass == HeroClass.LongToc)
            {
                UpdateDragonBarrageReticleKeyboard();
            }
            else if (!draggingUlt && !_isAimingDragonBarrage && _dragonBarrageReticle != null)
            {
                HideDragonBarrageReticle();
            }

            bool aimingNow = _dragonBarrageReticle != null && _dragonBarrageReticle.activeSelf;

            // Quét mục tiêu tầm xa 28m cho Pháo Đài 3 Rồng tự động bắn yểm trợ
            var allEnemies = ProceduralEnemy.ActiveEnemies;
            ProceduralEnemy autoTarget = null;
            float bestDistSq = 28f * 28f;
            for (int ei = 0; ei < allEnemies.Count; ei++)
            {
                var e = allEnemies[ei];
                if (e == null || e.IsDead) continue;
                float dSq = (e.transform.position - transform.position).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    autoTarget = e;
                }
            }

            var vfx = EnsureClassVfx();
            for (int i = 0; i < _guardianDragons.Count; i++)
            {
                var gd = _guardianDragons[i];
                if (gd.Root == null) continue;

                if (gd.AttackCooldown > 0f) gd.AttackCooldown -= Time.deltaTime;

                // Hiệu ứng bung kích thước mượt từ Cổng Long Ấn khi vừa triệu hồi (0.40s)
                if (gd.SpawnAge < 0.40f)
                {
                    gd.SpawnAge += Time.deltaTime;
                    float pr = Mathf.Clamp01(gd.SpawnAge / 0.40f);
                    float c1 = 1.70158f;
                    float c3 = c1 + 1f;
                    float popEase = 1f + c3 * Mathf.Pow(pr - 1f, 3f) + c1 * Mathf.Pow(pr - 1f, 2f);
                    float sc = Mathf.LerpUnclamped(gd.TargetScale * 0.16f, gd.TargetScale, popEase);
                    gd.Root.transform.localScale = Vector3.one * sc;
                }
                else
                {
                    gd.Root.transform.localScale = Vector3.one * gd.TargetScale;
                }

                Vector3 localOff = GuardianFormationOffsets[i % GuardianFormationOffsets.Length];
                localOff.y += Mathf.Sin(Time.time * 3.8f + i * 2.15f) * 0.65f;
                localOff.x += Mathf.Cos(Time.time * 2.6f + i * 1.7f) * 0.55f;
                Vector3 desiredPos = transform.TransformPoint(localOff);

                gd.Root.transform.position = Vector3.Lerp(gd.Root.transform.position, desiredPos, 10f * Time.deltaTime);

                // Xoay đầu Rồng hướng thẳng về Tâm Ngắm (nếu đang ngắm bắn) hoặc Mục Tiêu tầm xa / Hướng nhìn
                Vector3 lookTarget = aimingNow
                    ? (_dragonBarrageAimPos + Vector3.up * 1.0f)
                    : (autoTarget != null ? autoTarget.transform.position + Vector3.up * (autoTarget.IsBoss ? 2.6f : 1.2f) : (transform.position + transform.forward * 18f + Vector3.up * 2.5f));

                Vector3 lookDir = lookTarget - gd.Root.transform.position;
                if (lookDir.sqrMagnitude > 0.001f)
                    gd.Root.transform.rotation = Quaternion.Slerp(gd.Root.transform.rotation, Quaternion.LookRotation(lookDir.normalized), 14f * Time.deltaTime);

                Transform headTr = gd.Pooled != null ? gd.Pooled.Head : null;
                AnimateEasternDragon(gd.Segments, aimingNow ? 15f : 10f, aimingNow ? 0.92f : 0.76f, headTr, gd.WavePhaseOffset);

                // Tự động khai hỏa Long Hỏa Cầu dẫn đường tầm xa 28m luân phiên giữa 3 con Rồng!
                if (!aimingNow && autoTarget != null && gd.AttackCooldown <= 0f)
                {
                    gd.AttackCooldown = 1.15f + i * 0.12f;
                    Vector3 muzzle = gd.Root.transform.position + gd.Root.transform.forward * 2.5f;
                    Vector3 fireDir = (autoTarget.transform.position + Vector3.up * (autoTarget.IsBoss ? 2.4f : 1.1f) - muzzle).normalized;
                    vfx.LaunchDragonFireball(muzzle, fireDir, 30f, 30f, 3.0f, 34f, 3.0f, 11f, 0.85f, autoTarget, null, 0f, TriggerCameraShake);
                }
            }
        }

        private void ClearOrbitDragons()
        {
            _isDragonBarrageLaunching = false;
            HideDragonBarrageReticle();
            for (int i = 0; i < _guardianDragons.Count; i++)
            {
                var gd = _guardianDragons[i];
                if (gd == null) continue;
                if (gd.Pooled != null)
                    ReleaseEasternDragon(gd.Pooled);
                else if (gd.Root != null)
                    Destroy(gd.Root);
            }
            _guardianDragons.Clear();
        }

        private Vector3 ComputeDragonBarrageDefaultTarget(Vector3 aimDir)
        {
            Vector3 flat = new Vector3(aimDir.x, 0f, aimDir.z);
            if (flat.sqrMagnitude < 0.001f) flat = transform.forward;
            flat.Normalize();
            Vector3 pt = transform.position + flat * 24f;
            if (Physics.Raycast(pt + Vector3.up * 28f, Vector3.down, out RaycastHit hit, 70f))
                pt = hit.point;
            return pt;
        }

        private void EnsureDragonBarrageReticle()
        {
            if (_dragonBarrageReticle != null) return;

            var root = new GameObject("__DragonBarrageReticle");
            // Vòng ngoài màu Cam: Phạm vi ảnh hưởng sóng xung kích (bán kính 13m)
            var outer = CreateEmissivePrimitive(PrimitiveType.Cylinder, "OuterShockRing", Vector3.zero,
                new Vector3(26f, 0.06f, 26f), new Color(1.0f, 0.48f, 0.08f, 0.45f), new Color(1.8f, 0.65f, 0.08f));
            outer.transform.SetParent(root.transform, false);

            // Vòng trong màu Đỏ Rực: Tâm nổ trực diện sát thương siêu to (bán kính 5m)
            var inner = CreateEmissivePrimitive(PrimitiveType.Cylinder, "InnerDirectCore", new Vector3(0f, 0.05f, 0f),
                new Vector3(10f, 0.09f, 10f), new Color(1.0f, 0.10f, 0.06f, 0.78f), new Color(3.4f, 0.25f, 0.10f));
            inner.transform.SetParent(root.transform, false);

            // Dấu chữ thập tâm ngắm bắn súng (+ màu Vàng Rực)
            var crossA = CreateEmissivePrimitive(PrimitiveType.Cube, "CrosshairA", new Vector3(0f, 0.14f, 0f),
                new Vector3(0.45f, 0.12f, 12.0f), new Color(1.0f, 0.94f, 0.22f), new Color(3.8f, 3.0f, 0.35f));
            crossA.transform.SetParent(root.transform, false);
            var crossB = CreateEmissivePrimitive(PrimitiveType.Cube, "CrosshairB", new Vector3(0f, 0.14f, 0f),
                new Vector3(12.0f, 0.12f, 0.45f), new Color(1.0f, 0.94f, 0.22f), new Color(3.8f, 3.0f, 0.35f));
            crossB.transform.SetParent(root.transform, false);

            // Cột tia laser định vị từ trên trời chiếu xuống tâm ngắm
            var beam = CreateEmissivePrimitive(PrimitiveType.Cylinder, "TargetBeacon", new Vector3(0f, 9f, 0f),
                new Vector3(0.35f, 18f, 0.35f), new Color(1.0f, 0.35f, 0.12f), new Color(3.6f, 0.9f, 0.15f));
            beam.transform.SetParent(root.transform, false);

            _dragonBarrageReticle = root;
        }

        private void HideDragonBarrageReticle()
        {
            _isAimingDragonBarrage = false;
            if (_dragonBarrageReticle != null)
            {
                Destroy(_dragonBarrageReticle);
                _dragonBarrageReticle = null;
            }
        }

        private void BeginKeyboardDragonBarrageAim()
        {
            _isAimingDragonBarrage = true;
            _dragonBarrageAimPos = ComputeDragonBarrageDefaultTarget(transform.forward);
            EnsureDragonBarrageReticle();
            _dragonBarrageReticle.transform.position = _dragonBarrageAimPos + Vector3.up * 0.12f;
            _statusBannerText = L("CHỌN TÂM PHÁO 3 RỒNG (WASD/Cam chọn tâm, bấm [L] để BẮN!)", "AIM TRI-DRAGON CANNON (WASD/Cam to aim, press [L] to FIRE!)");
            _statusBannerTimer = 2.0f;
        }

        private void UpdateDragonBarrageReticleFromStick(Vector2 stick)
        {
            EnsureDragonBarrageReticle();
            Vector3 camFwd = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
            Vector3 camRight = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;

            Vector3 target;
            if (stick.sqrMagnitude >= 0.02f)
            {
                float mag = Mathf.Clamp01(stick.magnitude);
                Vector3 dir = (camFwd * stick.y + camRight * stick.x).normalized;
                float dist = Mathf.Lerp(8f, 55f, mag);
                target = transform.position + dir * dist;
                FaceDirectionImmediate(dir);
            }
            else
            {
                target = transform.position + transform.forward * 22f;
            }

            if (Physics.Raycast(target + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 75f))
                target = hit.point;

            _dragonBarrageAimPos = target;
            _dragonBarrageReticle.transform.position = target + Vector3.up * 0.14f;
            _dragonBarrageReticle.transform.Rotate(0f, 85f * Time.deltaTime, 0f, Space.Self);
        }

        private void UpdateDragonBarrageReticleKeyboard()
        {
            EnsureDragonBarrageReticle();
            Vector3 camFwd = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
            Vector3 camRight = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;

            var kb = Keyboard.current;
            float h = 0f, v = 0f;
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
            }
            Vector3 move = camFwd * v + camRight * h;
            if (move.sqrMagnitude > 0.001f)
                _dragonBarrageAimPos += move.normalized * 36f * Time.deltaTime;
            else
                _dragonBarrageAimPos = Vector3.Lerp(_dragonBarrageAimPos, transform.position + camFwd * 24f, 4f * Time.deltaTime);

            Vector3 toAim = _dragonBarrageAimPos - transform.position;
            toAim.y = 0f;
            if (toAim.magnitude > 55f) _dragonBarrageAimPos = transform.position + toAim.normalized * 55f;
            if (Physics.Raycast(_dragonBarrageAimPos + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 75f))
                _dragonBarrageAimPos = hit.point;

            if (toAim.sqrMagnitude > 0.05f)
                FaceDirectionImmediate(toAim.normalized);

            _dragonBarrageReticle.transform.position = _dragonBarrageAimPos + Vector3.up * 0.14f;
            _dragonBarrageReticle.transform.Rotate(0f, 85f * Time.deltaTime, 0f, Space.Self);
        }

        private void FireDragonBarrageAtCurrentReticle()
        {
            Vector3 firePos = _dragonBarrageAimPos;
            HideDragonBarrageReticle();
            StartCoroutine(CataclysmicDragonBarrageRoutine(firePos));
        }

        /// <summary>
        /// TAM LONG KHÔNG KÍCH -> VỤ NỔ KINH HỒN:
        /// 3 con Rồng bay vút lên bầu trời, nhả 3 Đại Long Hỏa Cầu hội tụ đúng tâm ngắm (tầm xa 55m) rồi biến mất luôn!
        /// - Ăn TRỰC DIỆN (r <= 5m): 260 DAME (100% Chí Mạng) + Choáng 1.0s + Cháy mạnh!
        /// - Ảnh hưởng từ vụ nổ (5m < r <= 13m): 85..145 DAME lan theo khoảng cách + Thiêu đốt!
        /// </summary>
        private IEnumerator CataclysmicDragonBarrageRoutine(Vector3 targetPos)
        {
            if (_isDragonBarrageLaunching) yield break;
            _isDragonBarrageLaunching = true;
            if (_skipNextDragonBarrageCooldown)
            {
                _skipNextDragonBarrageCooldown = false;
                _dragonBarrageCooldown = 0f;
            }
            else
            {
                _dragonBarrageCooldown = 2.0f;
            }

            Vector3 toTarget = targetPos - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.05f)
                FaceDirectionImmediate(toTarget.normalized);

            _statusBannerText = L("TAM LONG THĂNG THIÊN — VỤ NỔ HỦY DIỆT!", "TRI-DRAGON ASCENSION — CATACLYSM BLAST!");
            _statusBannerTimer = 2.2f;
            ProceduralSfxManager.PlayDragonkinCannonBarrage();

            // === PHA 1: Cả 3 con Rồng bay vút lên tầm cao vừa đủ trọn khung hình camera (+9.5m) xếp hình tam giác rộng hướng đầu xuống tâm ngắm ===
            int count = _guardianDragons.Count;
            Vector3[] ascendStarts = new Vector3[count];
            Vector3[] skySpots = new Vector3[count];
            Vector3 skyCenter = Vector3.Lerp(transform.position, targetPos, 0.24f) + Vector3.up * 9.5f;
            for (int i = 0; i < count; i++)
            {
                if (_guardianDragons[i].Root != null)
                    _guardianDragons[i].Root.transform.localScale = Vector3.one * _guardianDragons[i].TargetScale;
                ascendStarts[i] = (_guardianDragons[i].Root != null)
                    ? _guardianDragons[i].Root.transform.position
                    : (transform.position + Vector3.up * 4.5f);
                float ang = i * 120f * Mathf.Deg2Rad;
                skySpots[i] = skyCenter + new Vector3(Mathf.Cos(ang) * 6.6f, (i == 1 ? 1.8f : 0f), Mathf.Sin(ang) * 6.6f);
            }

            float ascendDur = 0.42f;
            float at = 0f;
            while (at < ascendDur)
            {
                at += Time.deltaTime;
                float r = Mathf.Clamp01(at / ascendDur);
                float ease = 1f - (1f - r) * (1f - r);
                for (int i = 0; i < count; i++)
                {
                    if (i >= _guardianDragons.Count || _guardianDragons[i].Root == null) continue;
                    var gd = _guardianDragons[i];
                    Vector3 cur = Vector3.Lerp(ascendStarts[i], skySpots[i], ease);
                    gd.Root.transform.position = cur;

                    // Giai đoạn đầu vút lên, nửa sau chĩa thẳng đầu về tâm ngắm để thấy rõ tư thế nhả chiêu!
                    Vector3 lookPt = r < 0.45f ? (skySpots[i] + Vector3.up * 3.5f) : (targetPos + Vector3.up * 0.8f);
                    Vector3 dir = lookPt - cur;
                    if (dir.sqrMagnitude > 0.001f)
                        gd.Root.transform.rotation = Quaternion.Slerp(gd.Root.transform.rotation, Quaternion.LookRotation(dir.normalized), 18f * Time.deltaTime);
                    AnimateEasternDragon(gd.Segments, 16f, 0.95f, gd.Pooled != null ? gd.Pooled.Head : null, gd.WavePhaseOffset);
                }
                yield return null;
            }

            // Dừng nhẹ 0.20s trên tầm cao cho người chơi thấy rõ cả 3 con Rồng tụ Hạt Nhân Hỏa Ngục trước miệng rồi nhả chiêu!
            EnsureDragonVfxMeshes();
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material orbRingRed = MakeSharpVfxMat(new Color(1.00f, 0.12f, 0.06f, 0.96f), false, 6);
            Material orbRingEmber = MakeSharpVfxMat(new Color(1.00f, 0.56f, 0.08f, 0.96f), false, 7);
            Material orbShellChar = MakeSharpVfxMat(new Color(0.18f, 0.04f, 0.04f, 0.92f), false, 5);

            int orbCount = Mathf.Max(1, count);
            GameObject[] orbs = new GameObject[orbCount];
            Transform[] orbRingA = new Transform[orbCount];
            Transform[] orbRingB = new Transform[orbCount];
            Vector3[] starts = new Vector3[orbCount];
            for (int i = 0; i < orbCount; i++)
            {
                Vector3 sPos = (i < _guardianDragons.Count && _guardianDragons[i].Root != null)
                    ? _guardianDragons[i].Root.transform.position + _guardianDragons[i].Root.transform.forward * 2.5f
                    : (skyCenter + Vector3.up * 1.2f);
                starts[i] = sPos;

                var orbRoot = new GameObject($"CataclysmOrb_{i}");
                orbRoot.transform.position = sPos;
                orbRoot.transform.localScale = Vector3.one * 0.95f;

                // Hạt nhân Hỏa Ngục độc bản (KHÔNG trùng màu triệu hồi): Lõi Vàng Trắng Nóng Chảy + Vỏ Đen Nham Thạch + 2 Vòng Đỏ Huyết & Cam Lửa
                var core = CreateEmissivePrimitive(PrimitiveType.Sphere, "OrbMoltenCore", Vector3.zero,
                    Vector3.one * 0.68f, new Color(1.0f, 0.96f, 0.72f), new Color(4.0f, 2.8f, 0.65f));
                core.transform.SetParent(orbRoot.transform, false);

                CreateVfxMeshObj("OrbObsidianShell", orbRoot.transform, _vfxDiamondShardMesh, orbShellChar,
                    Vector3.zero, new Vector3(1.55f, 1.35f, 1.55f));
                var rA = CreateVfxMeshObj("OrbRingRed", orbRoot.transform, _vfxHollowRingMesh, orbRingRed,
                    Vector3.zero, Vector3.one * 1.30f);
                rA.transform.localRotation = Quaternion.Euler(35f, 0f, 25f);
                var rB = CreateVfxMeshObj("OrbRingEmber", orbRoot.transform, _vfxHollowRingMesh, orbRingEmber,
                    Vector3.zero, Vector3.one * 1.55f);
                rB.transform.localRotation = Quaternion.Euler(-45f, 30f, -30f);

                orbs[i] = orbRoot;
                orbRingA[i] = rA.transform;
                orbRingB[i] = rB.transform;
            }

            float chargeT = 0f;
            while (chargeT < 0.20f)
            {
                chargeT += Time.deltaTime;
                float cr = chargeT / 0.20f;
                for (int i = 0; i < orbCount; i++)
                {
                    if (i < _guardianDragons.Count && _guardianDragons[i].Root != null)
                    {
                        var gd = _guardianDragons[i];
                        Vector3 aimDir = (targetPos + Vector3.up * 0.8f - gd.Root.transform.position).normalized;
                        gd.Root.transform.rotation = Quaternion.Slerp(gd.Root.transform.rotation, Quaternion.LookRotation(aimDir), 22f * Time.deltaTime);
                        AnimateEasternDragon(gd.Segments, 20f, 1.08f, gd.Pooled != null ? gd.Pooled.Head : null, gd.WavePhaseOffset);
                        starts[i] = gd.Root.transform.position + gd.Root.transform.forward * 2.5f;
                        if (orbs[i] != null)
                        {
                            orbs[i].transform.position = starts[i];
                            orbs[i].transform.localScale = Vector3.one * Mathf.Lerp(0.90f, 2.05f, cr);
                            if (orbRingA[i] != null) orbRingA[i].Rotate(0f, 540f * Time.deltaTime, 220f * Time.deltaTime, Space.Self);
                            if (orbRingB[i] != null) orbRingB[i].Rotate(0f, -620f * Time.deltaTime, -180f * Time.deltaTime, Space.Self);
                        }
                    }
                }
                yield return null;
            }

            for (int i = 0; i < orbCount; i++)
                SpawnFlashVFX(starts[i], new Color(1.0f, 0.22f, 0.06f), 4.6f);

            float travelDur = Mathf.Clamp(Vector3.Distance(skyCenter, targetPos) / 54f, 0.30f, 0.62f);
            float t = 0f;
            while (t < travelDur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / travelDur);
                float ease = r * r;
                for (int i = 0; i < orbs.Length; i++)
                {
                    if (orbs[i] == null) continue;
                    orbs[i].transform.position = Vector3.Lerp(starts[i], targetPos + Vector3.up * 0.8f, ease);
                    orbs[i].transform.localScale = Vector3.one * Mathf.Lerp(1.85f, 2.85f, r);
                    if (orbRingA[i] != null) orbRingA[i].Rotate(0f, 680f * Time.deltaTime, 280f * Time.deltaTime, Space.Self);
                    if (orbRingB[i] != null) orbRingB[i].Rotate(0f, -720f * Time.deltaTime, -240f * Time.deltaTime, Space.Self);
                }
                for (int i = 0; i < _guardianDragons.Count; i++)
                {
                    var gd = _guardianDragons[i];
                    if (gd != null && gd.Segments != null)
                        AnimateEasternDragon(gd.Segments, 13f, 0.85f, gd.Pooled != null ? gd.Pooled.Head : null, gd.WavePhaseOffset);
                }
                yield return null;
            }
            for (int i = 0; i < orbs.Length; i++) if (orbs[i] != null) Destroy(orbs[i]);

            // === VỤ NỔ KINH HỒN HỎA NGỤC SIÊU KHỔNG LỒ (KHÁC HOÀN TOÀN MÀU TRIỆU HỒI!) ===
            TriggerCameraShake(0.72f, 1.45f);
            if (ProceduralSkyIslandMap.ActiveInstance != null)
                ProceduralSkyIslandMap.ActiveInstance.CreateTemporaryCrater(targetPos, 7.2f, 3.8f);

            // Tính sát thương 2 vùng: TRỰC DIỆN (r <= 5m) vs ẢNH HƯỞNG TỪ VỤ NỔ (5m < r <= 13m)
            var enemies = ProceduralEnemy.ActiveEnemies;
            for (int ei = enemies.Count - 1; ei >= 0; ei--)
            {
                var e = enemies[ei];
                if (e == null || e.IsDead) continue;
                Vector3 diff = e.transform.position - targetPos;
                diff.y = 0f;
                float dist = diff.magnitude;
                float bossPad = e.IsBoss ? e.HitRadius : 0f;

                float barrageMult = _stats != null ? _stats.Skill4DamageMultiplier : 1f;
                if (dist <= 5.0f + bossPad)
                {
                    // ĂN TRỰC DIỆN: Dame siêu to + 100% Chí Mạng + Choáng 1.0s + Thiêu đốt cực mạnh!
                    e.TakeDamage(275f * barrageMult, false, true);
                    if (!e.IsDead)
                    {
                        e.ApplyBurn(5.0f, 22f * barrageMult);
                        e.ApplyStun(1.0f);
                    }
                }
                else if (dist <= 13.0f + bossPad)
                {
                    // ẢNH HƯỞNG TỪ VỤ NỔ: Sát thương lan giảm dần theo khoảng cách (145 -> 85 dmg) + Thiêu đốt!
                    float falloff = 1f - Mathf.Clamp01((dist - (5.0f + bossPad)) / 8.0f);
                    float splashDmg = Mathf.Lerp(85f, 145f, falloff) * barrageMult;
                    e.TakeDamage(splashDmg);
                    if (!e.IsDead)
                        e.ApplyBurn(4.0f, 14f * barrageMult);
                }
            }

            // Vụ Nổ Bom Nấm Hỏa Ngục Siêu Khổng Lồ (cao 23m, tán nấm 22m, sóng xung kích 31m):
            // Tương phản cực mạnh giữa KHÓI THAN ĐEN 3D + LÕI LỬA TRẮNG VÀNG + ĐỐNG RUY-BĂNG ĐỎ RỰC + VÒNG KHÍ NÉN TRẮNG KHÓI!
            var blastRoot = new GameObject("__CataclysmicDragonBlast");
            blastRoot.transform.position = targetPos;

            Material matScorchDark = MakeSharpVfxMat(new Color(0.06f, 0.02f, 0.02f, 0.88f), false, 0);
            Material matSmokeCharcoal = MakeMat(urpLit, new Color(0.14f, 0.11f, 0.12f), new Color(0.18f, 0.03f, 0.01f), 0.05f, 0.10f, PbrSurfaceKind.RoughStone);
            Material matMagmaCrust = MakeMat(urpLit, new Color(0.28f, 0.06f, 0.04f), new Color(0.85f, 0.14f, 0.03f), 0.08f, 0.18f, PbrSurfaceKind.RoughStone);
            Material matRibbonCrimson = MakeSharpVfxMat(new Color(1.00f, 0.08f, 0.05f, 0.96f), false, 6);     // Đỏ Huyết sắc nét cho đống ruy-băng
            Material matRibbonScarlet = MakeSharpVfxMat(new Color(0.92f, 0.04f, 0.06f, 0.94f), false, 5);     // Đỏ Thẫm cho dải xoắn thứ 2
            Material matRibbonRuby = MakeSharpVfxMat(new Color(1.00f, 0.20f, 0.06f, 0.95f), false, 7);        // Đỏ Chu Sa cho dải xoắn thứ 3
            Material matShockCrimson = MakeSharpVfxMat(new Color(1.45f, 0.14f, 0.06f, 0.92f), true, 10);
            Material matShockMagma = MakeSharpVfxMat(new Color(1.40f, 0.62f, 0.08f, 0.90f), true, 11);
            Material matMachCloud = MakeSharpVfxMat(new Color(0.92f, 0.86f, 0.82f, 0.72f), false, 9);         // Vòng khí nén trắng khói siêu thanh
            Material matMoltenWhite = MakeSharpVfxMat(new Color(1.55f, 1.38f, 0.88f, 0.96f), true, 12);

            // Tầng 1: Hố cháy than đen khổng lồ (bán kính 14m) + vòng nứt dung nham đỏ rực
            var scorchBase = CreateVfxMeshObj("BlastScorchBase", blastRoot.transform, _vfxPortalDiscMesh, matScorchDark,
                Vector3.up * 0.08f, Vector3.one * 3.5f);
            var lavaCrackRing = CreateVfxMeshObj("BlastLavaRing", blastRoot.transform, _vfxRuneRingMesh, matRibbonCrimson,
                Vector3.up * 0.15f, Vector3.one * 3.0f);

            // Tầng 2: Quả Cầu Lửa Nóng Chảy Khổng Lồ (phồng tới đường kính 15m!) + 8 tia chớp nhiệt sắc nhọn
            var coreSphere = CreateEmissivePrimitive(PrimitiveType.Sphere, "BlastMoltenCore", Vector3.up * 2.4f,
                Vector3.one * 4.2f, new Color(1.0f, 0.96f, 0.74f), new Color(4.6f, 3.0f, 0.65f));
            coreSphere.transform.SetParent(blastRoot.transform, false);

            var starRoot = new GameObject("BlastHeatSpikes");
            starRoot.transform.SetParent(blastRoot.transform, false);
            starRoot.transform.localPosition = Vector3.up * 2.2f;
            for (int b = 0; b < 8; b++)
            {
                var blade = CreateVfxMeshObj($"HeatSpike_{b}", starRoot.transform, _vfxDiamondShardMesh,
                    (b % 2 == 0) ? matMoltenWhite : matRibbonCrimson, Vector3.zero, new Vector3(1.5f, 12.5f, 0.75f));
                blade.transform.localRotation = Quaternion.Euler(b % 2 == 0 ? 52f : 74f, b * 45f, 0f);
            }

            // Tầng 3: Cột Nấm Nham Thạch 2 Lớp ĐỒ SỘ (Thân lõi lửa đỏ + Khối mây nấm khói than đen 3D khổng lồ rộng 22m, cao 23m!)
            var magmaStem = CreateEmissivePrimitive(PrimitiveType.Cylinder, "MushroomMagmaStem", Vector3.up * 8.5f,
                new Vector3(5.2f, 9.5f, 5.2f), new Color(0.95f, 0.16f, 0.04f), new Color(3.2f, 0.45f, 0.06f));
            magmaStem.transform.SetParent(blastRoot.transform, false);

            var smokeCapRoot = new GameObject("MushroomCloudCapRoot");
            smokeCapRoot.transform.SetParent(blastRoot.transform, false);
            smokeCapRoot.transform.localPosition = Vector3.up * 13.5f;

            // Lõi mây nấm nóng rực đỏ ở bụng nấm
            var magmaCapCore = CreateEmissivePrimitive(PrimitiveType.Sphere, "MushroomMagmaBelly", Vector3.down * 1.2f,
                new Vector3(11.5f, 5.8f, 11.5f), new Color(1.0f, 0.24f, 0.05f), new Color(3.4f, 0.65f, 0.08f));
            magmaCapCore.transform.SetParent(smokeCapRoot.transform, false);

            // Khối mây khói than đen 3D nổi khối trùm trên đỉnh + 7 cụm mây nham thạch phồng quanh vành nấm (rộng tới 22m!)
            var topSmokeDome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            topSmokeDome.name = "MushroomSmokeTop";
            Destroy(topSmokeDome.GetComponent<Collider>());
            topSmokeDome.transform.SetParent(smokeCapRoot.transform, false);
            topSmokeDome.transform.localPosition = Vector3.up * 1.6f;
            topSmokeDome.transform.localScale = new Vector3(13.5f, 7.2f, 13.5f);
            var topMr = topSmokeDome.GetComponent<MeshRenderer>();
            topMr.sharedMaterial = matSmokeCharcoal;
            topMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            const int cloudLobes = 7;
            for (int c = 0; c < cloudLobes; c++)
            {
                float ang = (c / (float)cloudLobes) * Mathf.PI * 2f;
                var lobe = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                lobe.name = $"MushroomLobe_{c}";
                Destroy(lobe.GetComponent<Collider>());
                lobe.transform.SetParent(smokeCapRoot.transform, false);
                lobe.transform.localPosition = new Vector3(Mathf.Cos(ang) * 5.8f, (c % 2 == 0 ? 0.2f : -0.6f), Mathf.Sin(ang) * 5.8f);
                lobe.transform.localScale = new Vector3(7.4f, 5.4f, 7.4f);
                var lmr = lobe.GetComponent<MeshRenderer>();
                lmr.sharedMaterial = (c % 2 == 0) ? matSmokeCharcoal : matMagmaCrust;
                lmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // Tầng 4: Bộ 3 Dải Ruy-Băng Xoắn Ốc 3D TOÀN BỘ MÀU ĐỎ RỰC to bản cuộn quanh cột nấm khói đen vút cao 23m!
            var helixRedA = CreateVfxMeshObj("BlastHelixRedA", blastRoot.transform, _vfxHelixRibbonMesh, matRibbonCrimson,
                Vector3.up * 0.4f, new Vector3(5.6f, 4.0f, 5.6f));
            var helixRedB = CreateVfxMeshObj("BlastHelixRedB", blastRoot.transform, _vfxHelixRibbonMesh, matRibbonScarlet,
                Vector3.up * 0.4f, new Vector3(4.6f, 4.4f, 4.6f));
            helixRedB.transform.localRotation = Quaternion.Euler(0f, 120f, 0f);
            var helixRedC = CreateVfxMeshObj("BlastHelixRedC", blastRoot.transform, _vfxHelixRibbonMesh, matRibbonRuby,
                Vector3.up * 0.4f, new Vector3(3.5f, 4.8f, 3.5f));
            helixRedC.transform.localRotation = Quaternion.Euler(0f, 240f, 0f);

            // Tầng 5: 3 Vòng Sóng Xung Kích Khổng Lồ (Đỏ Huyết 31m + Cam Nham Thạch 26m + Vòng Khí Nén Trắng Khói ở cổ nấm 22m!)
            var shockRed = CreateVfxMeshObj("ShockRingCrimson", blastRoot.transform, _vfxHollowRingMesh, matShockCrimson,
                Vector3.up * 0.50f, Vector3.one * 3.0f);
            var shockMagma = CreateVfxMeshObj("ShockRingMagma", blastRoot.transform, _vfxHollowRingMesh, matShockMagma,
                Vector3.up * 1.15f, Vector3.one * 2.2f);
            var machCloudRing = CreateVfxMeshObj("MachCondensationRing", blastRoot.transform, _vfxHollowRingMesh, matMachCloud,
                Vector3.up * 8.5f, Vector3.one * 4.0f);

            // Tầng 6: 24 Tảng Đá Nham Thạch Đen & Mảnh Lửa Đỏ Văng Parabol cao 24m
            const int debrisCount = 24;
            Transform[] blastShards = new Transform[debrisCount];
            Vector3[] shardVel = new Vector3[debrisCount];
            Material[] blastPalette = { matRibbonCrimson, matSmokeCharcoal, matRibbonRuby, matMoltenWhite };
            for (int i = 0; i < debrisCount; i++)
            {
                float ang = (i / (float)debrisCount) * Mathf.PI * 2f + Random.Range(-0.16f, 0.16f);
                float spdXZ = Random.Range(10f, 24f);
                float spdY = Random.Range(13f, 27f);
                shardVel[i] = new Vector3(Mathf.Cos(ang) * spdXZ, spdY, Mathf.Sin(ang) * spdXZ);

                var sh = CreateVfxMeshObj($"BlastDebris_{i}", blastRoot.transform, _vfxDiamondShardMesh,
                    blastPalette[i % blastPalette.Length], Vector3.up * 1.5f, Vector3.one * Random.Range(1.25f, 2.35f));
                blastShards[i] = sh.transform;
            }

            AddAuraLight(blastRoot.transform, new Color(1.0f, 0.30f, 0.06f), 32f, 55f);

            float bt = 0f;
            float bDur = 1.25f;
            while (bt < bDur && blastRoot != null)
            {
                float dt = Time.deltaTime;
                bt += dt;
                float r = Mathf.Clamp01(bt / bDur);
                float inv = 1f - r;
                float easeOut = 1f - inv * inv;
                float fadeOut = r < 0.72f ? 1f : Mathf.Clamp01((1f - r) / 0.28f);

                if (scorchBase != null)
                {
                    float s = Mathf.Lerp(3.5f, 14.5f, easeOut) * fadeOut;
                    scorchBase.transform.localScale = new Vector3(s, 1f, s);
                }
                if (lavaCrackRing != null)
                {
                    float s = Mathf.Lerp(3.0f, 14.0f, easeOut) * fadeOut;
                    lavaCrackRing.transform.localScale = new Vector3(s, 1f, s);
                    lavaCrackRing.transform.Rotate(0f, 75f * dt, 0f, Space.Self);
                }
                if (coreSphere != null)
                {
                    float cs = Mathf.Lerp(4.2f, 15.0f, Mathf.Sin(r * Mathf.PI * 0.55f)) * Mathf.Clamp01(inv * 1.55f);
                    coreSphere.transform.localScale = Vector3.one * cs;
                }
                if (starRoot != null)
                {
                    float starEnv = Mathf.Sin(Mathf.Clamp01(r / 0.48f) * Mathf.PI);
                    starRoot.transform.localScale = Vector3.one * (Mathf.Lerp(0.5f, 1.65f, easeOut) * starEnv);
                    starRoot.transform.Rotate(0f, 170f * dt, 0f, Space.Self);
                }

                // Thân cột lửa & Tán nấm khói than đen khổng lồ phồng cuộn bốc cao 23m!
                if (magmaStem != null)
                {
                    float sw = Mathf.Lerp(5.4f, 1.8f, r) * fadeOut;
                    float sh = Mathf.Lerp(6.5f, 12.0f, easeOut);
                    magmaStem.transform.localPosition = Vector3.up * (sh * 0.85f);
                    magmaStem.transform.localScale = new Vector3(sw, sh, sw);
                }
                if (smokeCapRoot != null)
                {
                    smokeCapRoot.transform.localPosition = Vector3.up * Mathf.Lerp(10.5f, 21.5f, easeOut);
                    float capGrow = Mathf.Lerp(0.65f, 1.38f, easeOut) * fadeOut;
                    smokeCapRoot.transform.localScale = Vector3.one * capGrow;
                    smokeCapRoot.transform.Rotate(0f, 42f * dt, 0f, Space.Self);
                }

                // 3 Dải ruy-băng xoắn ốc 3D ĐỎ RỰC to bản cuộn quanh cột nấm khói đen
                if (helixRedA != null)
                {
                    float w = Mathf.Lerp(6.2f, 3.2f, r) * fadeOut;
                    helixRedA.transform.localScale = new Vector3(w, Mathf.Lerp(2.2f, 4.6f, easeOut), w);
                    helixRedA.transform.Rotate(0f, 290f * dt, 0f, Space.Self);
                }
                if (helixRedB != null)
                {
                    float w = Mathf.Lerp(5.0f, 2.4f, r) * fadeOut;
                    helixRedB.transform.localScale = new Vector3(w, Mathf.Lerp(2.5f, 5.0f, easeOut), w);
                    helixRedB.transform.Rotate(0f, -340f * dt, 0f, Space.Self);
                }
                if (helixRedC != null)
                {
                    float w = Mathf.Lerp(3.8f, 1.6f, r) * fadeOut;
                    helixRedC.transform.localScale = new Vector3(w, Mathf.Lerp(2.8f, 5.3f, easeOut), w);
                    helixRedC.transform.Rotate(0f, 400f * dt, 0f, Space.Self);
                }

                // 3 Vòng sóng xung kích khổng lồ (Đỏ Huyết 31m + Cam Nham Thạch 26m + Mây Khí Nén Trắng Khói 22m)
                if (shockRed != null)
                {
                    float s1 = Mathf.Lerp(3.0f, 15.8f, 1f - inv * inv * inv);
                    shockRed.transform.localScale = new Vector3(s1, 1f, s1) * Mathf.Clamp01(inv * 1.45f);
                }
                if (shockMagma != null)
                {
                    float r2 = Mathf.Clamp01((r - 0.06f) / 0.94f);
                    float inv2 = 1f - r2;
                    float s2 = Mathf.Lerp(2.2f, 13.5f, 1f - inv2 * inv2);
                    shockMagma.transform.localScale = new Vector3(s2, 1f, s2) * Mathf.Clamp01(inv2 * 1.45f);
                }
                if (machCloudRing != null)
                {
                    machCloudRing.transform.localPosition = Vector3.up * Mathf.Lerp(6.5f, 13.5f, easeOut);
                    float sm = Mathf.Lerp(4.2f, 11.2f, easeOut) * fadeOut;
                    machCloudRing.transform.localScale = new Vector3(sm, 1f, sm);
                    machCloudRing.transform.Rotate(0f, -90f * dt, 0f, Space.Self);
                }

                // 24 Mảnh đá nham thạch & mảnh lửa đỏ văng parabol xoay tít
                for (int i = 0; i < debrisCount; i++)
                {
                    if (blastShards[i] == null) continue;
                    shardVel[i].y -= 30f * dt;
                    Vector3 p = blastShards[i].localPosition + shardVel[i] * dt;
                    if (p.y < 0.28f) { p.y = 0.28f; shardVel[i].y *= -0.32f; shardVel[i].x *= 0.72f; shardVel[i].z *= 0.72f; }
                    blastShards[i].localPosition = p;
                    blastShards[i].Rotate(360f * dt, 270f * dt, 210f * dt, Space.Self);
                    blastShards[i].localScale = Vector3.one * (1.80f * inv);
                }

                for (int i = 0; i < _guardianDragons.Count; i++)
                {
                    var gd = _guardianDragons[i];
                    if (gd != null && gd.Segments != null)
                        AnimateEasternDragon(gd.Segments, 11.5f, 0.80f, gd.Pooled != null ? gd.Pooled.Head : null, gd.WavePhaseOffset);
                }
                yield return null;
            }
            if (blastRoot != null) Destroy(blastRoot);

            // Vụ nổ kết thúc -> 3 con Rồng lóe sáng vàng-đỏ rồi biến mất!
            for (int i = 0; i < _guardianDragons.Count; i++)
            {
                if (_guardianDragons[i] != null && _guardianDragons[i].Root != null)
                    SpawnFlashVFX(_guardianDragons[i].Root.transform.position, new Color(1.0f, 0.65f, 0.16f), 5.2f);
            }
            ClearOrbitDragons();
        }

        #endregion

        #region Procedural 3-Class Character Builder

        private void BuildCharacterForClass(HeroClass heroClass)
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i);
                if (c.name == BodyContainerName)
                {
#if UNITY_EDITOR
                    if (UnityEditor.Selection.activeTransform != null && UnityEditor.Selection.activeTransform.IsChildOf(c))
                        UnityEditor.Selection.activeTransform = transform;
#endif
                    if (Application.isPlaying) Destroy(c.gameObject);
                    else DestroyImmediate(c.gameObject);
                }
            }

            _bodyRoot = new GameObject(BodyContainerName).transform;
            _bodyRoot.gameObject.hideFlags = HideFlags.DontSave;
            _bodyRoot.SetParent(transform, false);
            _cachedBodyRenderers = null;
            _bodyGlowActive = false;

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Color skinCol = new Color(0.94f, 0.78f, 0.66f);
            Material skinMat = MakeMat(urpLit, skinCol, skinCol * 0.10f, 0f, 0.22f);

            Color armorColor, pantsColor, accentColor, hairColor, glowColor;
            switch (heroClass)
            {
                case HeroClass.KiemThanh:
                    armorColor = new Color(0.92f, 0.95f, 1.00f);   // Áo trường bào trắng bạch kim
                    pantsColor = new Color(0.16f, 0.24f, 0.48f);   // Quần xanh lam đậm tách biệt rõ với áo
                    accentColor = new Color(0.24f, 0.56f, 0.96f);  // Giáp vai & đai xanh thiên thanh
                    hairColor = new Color(0.88f, 0.92f, 0.98f);
                    glowColor = new Color(0.45f, 0.85f, 1.00f);
                    break;
                case HeroClass.LongToc:
                    armorColor = new Color(0.86f, 0.22f, 0.12f);   // Áo giáp đỏ rực Long Tộc
                    pantsColor = new Color(0.18f, 0.14f, 0.16f);   // Quần đen vảy rồng tương phản
                    accentColor = new Color(0.98f, 0.76f, 0.20f);  // Viền vàng kim rực rỡ
                    hairColor = new Color(0.26f, 0.12f, 0.08f);
                    glowColor = new Color(1.00f, 0.55f, 0.10f);
                    break;
                default: // TuLa
                    armorColor = new Color(0.20f, 0.18f, 0.26f);   // Giáp hắc thiết ánh tím than
                    pantsColor = new Color(0.38f, 0.12f, 0.16f);   // Quần đỏ huyết thẫm tách biệt rõ với áo
                    accentColor = new Color(0.86f, 0.16f, 0.18f);  // Giáp vai & khăn choàng đỏ rực
                    hairColor = new Color(0.12f, 0.10f, 0.16f);
                    glowColor = new Color(1.00f, 0.20f, 0.16f);
                    break;
            }

            // Áp dụng màu Trang Phục & Màu Tóc tùy chỉnh từ Tủ Đồ (nếu người chơi đã chọn)
            _wardrobe.ApplyColorOverrides(ref armorColor, ref accentColor, ref hairColor);
            if (_wardrobe.OutfitColorIndex > 0)
                pantsColor = Color.Lerp(armorColor * 0.45f, new Color(0.12f, 0.12f, 0.16f), 0.35f);

            // Nếu đang mặc Long Giáp / Long Khố / Long Ngoa Xích Diễm (Đồ Đỏ) -> đổi màu nền đồng bộ & ẩn part cũ để bộ mesh 3D vảy rồng tỏa sáng!
            bool wearingRedArmor = RedLootInventory.HasEquippedRedArmor();
            bool wearingRedPants = RedLootInventory.HasEquippedRedPants();
            bool wearingRedBoots = RedLootInventory.HasEquippedRedBoots();
            if (wearingRedArmor)
            {
                armorColor = new Color(0.36f, 0.04f, 0.06f);
                accentColor = new Color(0.98f, 0.78f, 0.22f);
            }
            if (wearingRedPants)
            {
                pantsColor = new Color(0.74f, 0.08f, 0.10f);
            }

            // Dùng metallic vừa phải + tự phát sáng nền rất nhẹ (0.12f) để ngoài map & trong Tủ Đồ luôn giữ ĐÚNG 1 MÀU SẮC NÉT, không bị xỉn đen ngược nắng!
            Material armorMat = MakeMat(urpLit, armorColor, armorColor * 0.12f, 0.18f, 0.38f);
            Material pantsMat = MakeMat(urpLit, pantsColor, wearingRedPants ? new Color(0.92f, 0.14f, 0.10f) * 0.65f : pantsColor * 0.10f, wearingRedPants ? 0.52f : 0.10f, wearingRedPants ? 0.80f : 0.28f);
            Material bootMat = MakeMat(urpLit, new Color(0.16f, 0.16f, 0.20f), new Color(0.03f, 0.03f, 0.04f), 0.35f, 0.45f);
            Material accentMat = MakeMat(urpLit, accentColor, accentColor * 0.16f, 0.32f, 0.52f);
            Material hairMat = MakeMat(urpLit, hairColor, hairColor * 0.10f, 0.04f, 0.28f);
            Material glowMat = MakeMat(urpLit, glowColor, glowColor * 2.4f, 0.18f, 0.68f);

            // Chân trái & phải (tách bạch rõ ràng: Đùi Quần + Ống Ủng để khi mặc/tháo Quần Đỏ hoặc Giày Đỏ thấy khác biệt ngay!)
            _leftLegPivot = new GameObject("LegPivot_L").transform;
            _leftLegPivot.SetParent(_bodyRoot, false);
            _leftLegPivot.localPosition = new Vector3(-0.18f, 0.80f, 0f);
            MakePart("Leg_L", _leftLegPivot, new Vector3(0f, -0.27f, 0f), new Vector3(0.25f, 0.54f, 0.27f), pantsMat);
            if (!wearingRedBoots)
                MakePart("Boot_L", _leftLegPivot, new Vector3(0f, -0.67f, 0.02f), new Vector3(0.27f, 0.26f, 0.32f), bootMat);

            _rightLegPivot = new GameObject("LegPivot_R").transform;
            _rightLegPivot.SetParent(_bodyRoot, false);
            _rightLegPivot.localPosition = new Vector3(0.18f, 0.80f, 0f);
            MakePart("Leg_R", _rightLegPivot, new Vector3(0f, -0.27f, 0f), new Vector3(0.25f, 0.54f, 0.27f), pantsMat);
            if (!wearingRedBoots)
                MakePart("Boot_R", _rightLegPivot, new Vector3(0f, -0.67f, 0.02f), new Vector3(0.27f, 0.26f, 0.32f), bootMat);

            // Pivot thân trên gọn gàng, sạch sẽ để từng món trang bị (Áo, Quần, Giày, Vũ Khí, Cánh) nổi bật tách bạch rõ ràng
            _upperBodyPivot = new GameObject("UpperBodyPivot").transform;
            _upperBodyPivot.SetParent(_bodyRoot, false);
            _upperBodyPivot.localPosition = new Vector3(0f, 0.85f, 0f);

            MakePart("Torso", _upperBodyPivot, new Vector3(0f, 0.33f, 0f), new Vector3(0.62f, 0.74f, 0.34f), armorMat);
            if (!wearingRedArmor)
            {
                MakePart("ChestEmblem", _upperBodyPivot, new Vector3(0f, 0.43f, 0.178f), new Vector3(0.20f, 0.16f, 0.03f), accentMat);
                MakePart("Belt", _upperBodyPivot, new Vector3(0f, 0.03f, 0f), new Vector3(0.65f, 0.11f, 0.37f), accentMat);
            }

            // Pivot cổ/đầu riêng gắn vào thân trên (tất cả chi tiết khuôn mặt gắn vào headRoot có tỷ lệ 1:1 để KHÔNG bị lún vào trong đầu)
            _headPivot = new GameObject("HeadNeckPivot").transform;
            _headPivot.SetParent(_upperBodyPivot, false);
            _headPivot.localPosition = new Vector3(0f, 0.73f, 0f);

            MakePart("Neck", _headPivot, new Vector3(0f, 0.02f, 0f), new Vector3(0.20f, 0.16f, 0.20f), skinMat);

            Transform headRoot = new GameObject("HeadRoot").transform;
            headRoot.SetParent(_headPivot, false);
            headRoot.localPosition = new Vector3(0f, 0.24f, 0f);
            headRoot.localScale = Vector3.one;

            Material whiteMat = MakeMat(urpLit, new Color(0.98f, 0.98f, 0.99f), null, 0f, 0.35f);
            Material darkPupilMat = MakeMat(urpLit, new Color(0.08f, 0.06f, 0.10f), null, 0f, 0.6f);
            Material irisMat = MakeMat(urpLit, glowColor, glowColor * 0.85f, 0.1f, 0.65f);
            Material browMat = (heroClass == HeroClass.KiemThanh)
                ? MakeMat(urpLit, new Color(0.24f, 0.26f, 0.34f), null, 0f, 0.3f)
                : hairMat;
            Material noseMat = MakeMat(urpLit, new Color(0.84f, 0.64f, 0.52f), null, 0f, 0.2f);
            Material mouthMat = MakeMat(urpLit, new Color(0.42f, 0.14f, 0.16f), null, 0f, 0.25f);
            Material lipMat = MakeMat(urpLit, new Color(0.76f, 0.44f, 0.42f), null, 0f, 0.25f);

            MakePart("Head", headRoot, Vector3.zero, new Vector3(0.48f, 0.48f, 0.48f), skinMat);

            // Tóc nhiều lớp chừa thoáng vùng trán & khuôn mặt
            MakePart("HairTop", headRoot, new Vector3(0f, 0.245f, -0.015f), new Vector3(0.52f, 0.13f, 0.52f), hairMat);
            MakePart("HairBack", headRoot, new Vector3(0f, 0.04f, -0.225f), new Vector3(0.51f, 0.42f, 0.10f), hairMat);
            MakePart("HairSide_L", headRoot, new Vector3(-0.242f, 0.10f, -0.06f), new Vector3(0.06f, 0.26f, 0.34f), hairMat);
            MakePart("HairSide_R", headRoot, new Vector3(0.242f, 0.10f, -0.06f), new Vector3(0.06f, 0.26f, 0.34f), hairMat);
            MakePart("HairBang_L", headRoot, new Vector3(-0.14f, 0.208f, 0.246f), new Vector3(0.14f, 0.075f, 0.036f), hairMat);
            MakePart("HairBang_C", headRoot, new Vector3(0f, 0.218f, 0.248f), new Vector3(0.16f, 0.065f, 0.038f), hairMat);
            MakePart("HairBang_R", headRoot, new Vector3(0.14f, 0.208f, 0.246f), new Vector3(0.14f, 0.075f, 0.036f), hairMat);

            // Tai trái & Tai phải có độ sâu rõ nét 2 bên đầu
            MakePart("Ear_L", headRoot, new Vector3(-0.255f, 0.00f, -0.01f), new Vector3(0.075f, 0.145f, 0.095f), skinMat);
            MakePart("Ear_R", headRoot, new Vector3(0.255f, 0.00f, -0.01f), new Vector3(0.075f, 0.145f, 0.095f), skinMat);
            MakePart("EarInner_L", headRoot, new Vector3(-0.280f, 0.00f, 0.005f), new Vector3(0.030f, 0.085f, 0.055f), noseMat);
            MakePart("EarInner_R", headRoot, new Vector3(0.280f, 0.00f, 0.005f), new Vector3(0.030f, 0.085f, 0.055f), noseMat);

            // Lông mày sắc sảo
            var browL = MakePart("Brow_L", headRoot, new Vector3(-0.115f, 0.112f, 0.248f), new Vector3(0.125f, 0.030f, 0.024f), browMat);
            browL.transform.localRotation = Quaternion.Euler(0f, 0f, -9f);
            var browR = MakePart("Brow_R", headRoot, new Vector3(0.115f, 0.112f, 0.248f), new Vector3(0.125f, 0.030f, 0.024f), browMat);
            browR.transform.localRotation = Quaternion.Euler(0f, 0f, 9f);

            // Mắt 5 lớp rõ nét từ mọi góc camera (mi trên + lòng trắng + mống mắt màu hệ + đồng tử + đốm sáng)
            MakePart("Eyelid_L", headRoot, new Vector3(-0.115f, 0.078f, 0.250f), new Vector3(0.128f, 0.022f, 0.024f), darkPupilMat);
            MakePart("Eyelid_R", headRoot, new Vector3(0.115f, 0.078f, 0.250f), new Vector3(0.128f, 0.022f, 0.024f), darkPupilMat);
            MakePart("EyeWhite_L", headRoot, new Vector3(-0.115f, 0.038f, 0.246f), new Vector3(0.120f, 0.082f, 0.020f), whiteMat);
            MakePart("EyeWhite_R", headRoot, new Vector3(0.115f, 0.038f, 0.246f), new Vector3(0.120f, 0.082f, 0.020f), whiteMat);
            MakePart("EyeIris_L", headRoot, new Vector3(-0.115f, 0.036f, 0.254f), new Vector3(0.072f, 0.074f, 0.020f), irisMat);
            MakePart("EyeIris_R", headRoot, new Vector3(0.115f, 0.036f, 0.254f), new Vector3(0.072f, 0.074f, 0.020f), irisMat);
            MakePart("EyePupil_L", headRoot, new Vector3(-0.115f, 0.035f, 0.260f), new Vector3(0.036f, 0.044f, 0.020f), darkPupilMat);
            MakePart("EyePupil_R", headRoot, new Vector3(0.115f, 0.035f, 0.260f), new Vector3(0.036f, 0.044f, 0.020f), darkPupilMat);
            MakePart("EyeSparkle_L", headRoot, new Vector3(-0.095f, 0.056f, 0.265f), new Vector3(0.020f, 0.020f, 0.016f), whiteMat);
            MakePart("EyeSparkle_R", headRoot, new Vector3(0.095f, 0.056f, 0.265f), new Vector3(0.020f, 0.020f, 0.016f), whiteMat);

            // Mũi & Miệng (Môi trên + Môi dưới)
            MakePart("Nose", headRoot, new Vector3(0f, -0.032f, 0.260f), new Vector3(0.058f, 0.072f, 0.048f), noseMat);
            MakePart("Mouth", headRoot, new Vector3(0f, -0.132f, 0.250f), new Vector3(0.155f, 0.036f, 0.024f), mouthMat);
            MakePart("LowerLip", headRoot, new Vector3(0f, -0.156f, 0.247f), new Vector3(0.105f, 0.018f, 0.018f), lipMat);

            // Tay trái & phải (gắn kèm Giáp Vai vào Pivot để vai nhún/xoay mượt theo cánh tay!)
            _leftArmPivot = new GameObject("ArmPivot_L").transform;
            _leftArmPivot.SetParent(_upperBodyPivot, false);
            _leftArmPivot.localPosition = new Vector3(-0.46f, 0.59f, 0f);
            if (!wearingRedArmor)
                MakePart("Shoulder_L", _leftArmPivot, new Vector3(0f, 0.04f, 0f), new Vector3(0.28f, 0.22f, 0.32f), accentMat);
            MakePart("Arm_L", _leftArmPivot, new Vector3(0f, -0.26f, 0f), new Vector3(0.22f, 0.52f, 0.22f), skinMat);

            _rightArmPivot = new GameObject("ArmPivot_R").transform;
            _rightArmPivot.SetParent(_upperBodyPivot, false);
            _rightArmPivot.localPosition = new Vector3(0.46f, 0.59f, 0f);
            if (!wearingRedArmor)
                MakePart("Shoulder_R", _rightArmPivot, new Vector3(0f, 0.04f, 0f), new Vector3(0.28f, 0.22f, 0.32f), accentMat);
            MakePart("Arm_R", _rightArmPivot, new Vector3(0f, -0.26f, 0f), new Vector3(0.22f, 0.52f, 0.22f), skinMat);

            bool hasRedWeapon = RedLootInventory.HasEquippedRedWeapon(heroClass);
            bool hasRedWings = RedLootInventory.HasEquippedRedWings();

            // Trang bị & Ngoại hình đặc trưng từng Hệ (tự tháo bỏ vũ khí/cánh thường cũ khi mặc Đồ Đỏ!)
            if (heroClass == HeroClass.TuLa)
            {
                // Đã gỡ bỏ 2 khối lập phương nắm đấm sáng chói thô (Fist_L/Fist_R) để tay nhân vật gọn đẹp khi mặc trang phục!
                if (!hasRedWings)
                    MakePart("Scarf", _upperBodyPivot, new Vector3(0f, 0.67f, -0.24f), new Vector3(0.42f, 0.14f, 0.28f), accentMat);
            }
            else if (heroClass == HeroClass.KiemThanh)
            {
                // Hệ Kiếm Thánh: Bình thường cầm Thiên Lam Kiếm; nếu đeo Huyết Long Kiếm (Đỏ) sẽ THÁO bỏ kiếm cũ và cầm Huyết Long Kiếm bốc lửa đỏ!
                MakePart("WristAura_L", _leftArmPivot, new Vector3(0f, -0.50f, 0f), new Vector3(0.27f, 0.08f, 0.27f), glowMat);
                MakePart("WristAura_R", _rightArmPivot, new Vector3(0f, -0.50f, 0f), new Vector3(0.27f, 0.08f, 0.27f), glowMat);
                if (!hasRedWings)
                    MakePart("Cape", _upperBodyPivot, new Vector3(0f, 0.20f, -0.24f), new Vector3(0.56f, 0.95f, 0.06f), accentMat);

                _handSwordRoot = new GameObject("HandSword_KiemThanh");
                _handSwordRoot.transform.SetParent(_rightArmPivot, false);
                _handSwordRoot.transform.localPosition = new Vector3(0f, -0.58f, 0.08f);
                _handSwordRoot.transform.localRotation = Quaternion.Euler(82f, 0f, 0f);

                if (!hasRedWeapon)
                {
                    Material hiltMat = MakeMat(urpLit, new Color(0.14f, 0.16f, 0.22f), null, 0.5f, 0.45f);
                    Material guardMat = MakeMat(urpLit, new Color(0.85f, 0.92f, 1.0f), new Color(0.35f, 0.65f, 1.0f), 0.85f, 0.80f);
                    MakePart("SwordPommel", _handSwordRoot.transform, new Vector3(0f, -0.20f, 0f), new Vector3(0.11f, 0.10f, 0.11f), guardMat);
                    MakePart("SwordHilt", _handSwordRoot.transform, new Vector3(0f, -0.05f, 0f), new Vector3(0.08f, 0.28f, 0.08f), hiltMat);
                    MakePart("SwordGuard", _handSwordRoot.transform, new Vector3(0f, 0.10f, 0f), new Vector3(0.34f, 0.07f, 0.10f), guardMat);
                    MakePart("SwordBladeCore", _handSwordRoot.transform, new Vector3(0f, 0.82f, 0f), new Vector3(0.09f, 1.38f, 0.045f), glowMat);
                    MakePart("SwordBladeEdge", _handSwordRoot.transform, new Vector3(0f, 0.84f, 0f), new Vector3(0.14f, 1.32f, 0.025f), accentMat);
                    MakePart("SwordTip", _handSwordRoot.transform, new Vector3(0f, 1.56f, 0f), new Vector3(0.06f, 0.18f, 0.03f), glowMat);
                }

                bool showHandSword = _bladeMaster == null || !_bladeMaster.IsDomainActive;
                _handSwordRoot.SetActive(showHandSword);
            }
            else if (heroClass == HeroClass.LongToc)
            {
                var hornL = MakePart("DragonHorn_L", headRoot, new Vector3(-0.17f, 0.34f, -0.02f), new Vector3(0.085f, 0.30f, 0.085f), accentMat);
                hornL.transform.localRotation = Quaternion.Euler(12f, 0f, 18f);
                var hornR = MakePart("DragonHorn_R", headRoot, new Vector3(0.17f, 0.34f, -0.02f), new Vector3(0.085f, 0.30f, 0.085f), accentMat);
                hornR.transform.localRotation = Quaternion.Euler(12f, 0f, -18f);
                if (!hasRedWings)
                {
                    var wL = MakePart("Wing_L", _upperBodyPivot, new Vector3(-0.55f, 0.50f, -0.28f), new Vector3(0.95f, 0.55f, 0.08f), glowMat);
                    wL.transform.localRotation = Quaternion.Euler(0, 28, 18);
                    var wR = MakePart("Wing_R", _upperBodyPivot, new Vector3(0.55f, 0.50f, -0.28f), new Vector3(0.95f, 0.55f, 0.08f), glowMat);
                    wR.transform.localRotation = Quaternion.Euler(0, -28, -18);
                }
                if (!hasRedWeapon)
                {
                    // Long Trượng khởi đầu trên tay phải hệ Long Tộc
                    var baseStaff = new GameObject("BaseDragonStaff3D").transform;
                    baseStaff.SetParent(_rightArmPivot, false);
                    baseStaff.localPosition = new Vector3(0f, -0.58f, 0.10f);
                    baseStaff.localRotation = Quaternion.Euler(74f, 0f, -6f);
                    MakePart("StaffShaft", baseStaff, new Vector3(0f, 0.12f, 0f), new Vector3(0.065f, 1.55f, 0.065f), MakeMat(urpLit, new Color(0.14f, 0.14f, 0.18f)));
                    MakePart("StaffCapBot", baseStaff, new Vector3(0f, -0.66f, 0f), new Vector3(0.10f, 0.18f, 0.10f), accentMat);
                    MakePart("StaffCapTop", baseStaff, new Vector3(0f, 0.90f, 0f), new Vector3(0.14f, 0.22f, 0.14f), accentMat);
                    MakePart("StaffCore", baseStaff, new Vector3(0f, 1.05f, 0f), new Vector3(0.11f, 0.11f, 0.11f), accentMat);
                }
            }

            // Gắn toàn bộ phụ kiện Tủ Đồ 3D (Mũ, Băng Đô, Kính/Khăn Ninja, Áo Choàng/Cánh/Vòng Hào Quang)
            _wardrobe.BuildAccessories(headRoot, _upperBodyPivot, urpLit, MakePart, MakeMat);

            // Gắn ngoại hình 3D + Hiệu ứng Lửa Đỏ rực rỡ cho Bộ Đồ Đỏ đang mặc!
            BuildEquippedRedGearVisuals(urpLit, heroClass);
            if (_stats != null) _stats.SetActiveHeroClass(heroClass);
        }

        private float _demonHeadFlashTimer;
        private Transform _redOrbRingH;
        private Transform _redOrbRingV;
        private Transform _redWingLeftPivot;
        private Transform _redWingRightPivot;
        private float _redWingFlapPhase;
        private float _redWingAirBlend;
        private float _redWingMoveBlend;
        private Vector3 _redWingLastWorldPos;
        private bool _redWingPosInit;
        private bool _redWingWasGrounded = true;
        private const float GuardianIdleDismissSec = 3.0f;
        private float _guardianIdleTimer;
        private float _nextJudgementCutBonusMul = 1.0f;
        private float _lastTuLaHitStackTime = -10f;
        private GameObject _dragonEchoAuraRoot;
        private Transform _dragonEchoRingTr;
        private Transform _dragonEchoInnerRingTr;
        private Transform _dragonEchoOrbA;
        private Transform _dragonEchoOrbB;
        private TrailRenderer _dragonEchoTrailA;
        private TrailRenderer _dragonEchoTrailB;

        private void DismissGuardianDragonsCleanly()
        {
            if (_guardianDragons.Count == 0) return;
            _guardianIdleTimer = 0f;
            _statusBannerText = L("⏳ Hết 3s không tung chiêu — Tam Long đã tự biến mất!", "⏳ 3s expired — Tri-Dragons vanished!");
            _statusBannerTimer = 1.4f;
            ClearOrbitDragons();
        }

        private static Material CreateAdditiveVfxMaterial(Color tint)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                     ?? Shader.Find("Particles/Standard Unlit")
                     ?? Shader.Find("Sprites/Default");
            var mat = new Material(sh);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f);     // Additive
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            mat.color = tint;
            mat.renderQueue = 3100;
            return mat;
        }

        private static LineRenderer BuildHollowFlameRing(Transform parent, string name, float radius, float width, int segs, Color cStart, Color cEnd, Material mat)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = segs;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.numCornerVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = mat;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(cStart, 0f), new GradientColorKey(cEnd, 0.5f), new GradientColorKey(cStart, 1f) },
                new[] { new GradientAlphaKey(0.90f, 0f), new GradientAlphaKey(0.65f, 0.5f), new GradientAlphaKey(0.90f, 1f) });
            lr.colorGradient = grad;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }
            return lr;
        }

        private static TrailRenderer BuildFlameSpiritWisp(Transform parent, string name, Material trailMat, Material sparkMat)
        {
            var wispGo = new GameObject(name);
            wispGo.hideFlags = HideFlags.DontSave;
            wispGo.transform.SetParent(parent, false);

            var tr = wispGo.AddComponent<TrailRenderer>();
            tr.time = 0.46f;
            tr.minVertexDistance = 0.06f;
            tr.startWidth = 0.24f;
            tr.endWidth = 0.0f;
            tr.numCapVertices = 3;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.sharedMaterial = trailMat;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.0f, 0.96f, 0.72f), 0.0f),
                    new GradientColorKey(new Color(1.0f, 0.56f, 0.12f), 0.35f),
                    new GradientColorKey(new Color(0.95f, 0.16f, 0.04f), 0.80f),
                    new GradientColorKey(new Color(0.50f, 0.05f, 0.02f), 1.0f)
                },
                new[]
                {
                    new GradientAlphaKey(0.95f, 0.0f),
                    new GradientAlphaKey(0.78f, 0.40f),
                    new GradientAlphaKey(0.28f, 0.80f),
                    new GradientAlphaKey(0.0f, 1.0f)
                });
            tr.colorGradient = grad;

            // Hạt lửa mềm rải dọc theo vệt rồng
            var ps = wispGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.26f, 0.48f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.65f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 40;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.88f, 0.35f, 0.95f), new Color(1.0f, 0.32f, 0.06f, 0.85f));
            var em = ps.emission;
            em.rateOverTime = 26f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.09f;
            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            var psGrad = new Gradient();
            psGrad.SetKeys(
                new[] { new GradientColorKey(new Color(1.0f, 0.90f, 0.40f), 0f), new GradientColorKey(new Color(1.0f, 0.24f, 0.04f), 1f) },
                new[] { new GradientAlphaKey(0.90f, 0f), new GradientAlphaKey(0.0f, 1f) });
            colLife.color = psGrad;
            var psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = sparkMat;
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            psr.receiveShadows = false;

            return tr;
        }

        private void EnsureDragonEchoAuraVfx()
        {
            if (_dragonEchoAuraRoot != null) return;

            _dragonEchoAuraRoot = new GameObject("DragonEchoPersistentAura");
            _dragonEchoAuraRoot.hideFlags = HideFlags.DontSave;
            _dragonEchoAuraRoot.transform.SetParent(transform, false);
            _dragonEchoAuraRoot.transform.localPosition = Vector3.zero;

            Material ringMat = CreateAdditiveVfxMaterial(new Color(1.0f, 0.62f, 0.14f, 0.88f));
            Material trailMat = CreateAdditiveVfxMaterial(new Color(1.0f, 0.72f, 0.22f, 0.92f));
            Material sparkMat = CreateAdditiveVfxMaterial(new Color(1.0f, 0.76f, 0.28f, 0.95f));

            // 1. Vòng Long Ấn rỗng ruột 2 lớp mảnh xoay ngược chiều dưới chân (hết hoàn toàn cảm giác đĩa nhựa!)
            var outerLr = BuildHollowFlameRing(_dragonEchoAuraRoot.transform, "DragonEchoOuterRing", 1.28f, 0.075f, 40,
                new Color(1.0f, 0.78f, 0.22f), new Color(1.0f, 0.28f, 0.06f), ringMat);
            outerLr.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            _dragonEchoRingTr = outerLr.transform;

            var innerLr = BuildHollowFlameRing(_dragonEchoAuraRoot.transform, "DragonEchoInnerRing", 0.96f, 0.045f, 12,
                new Color(1.0f, 0.92f, 0.48f), new Color(1.0f, 0.45f, 0.10f), ringMat);
            innerLr.transform.localPosition = new Vector3(0f, 0.18f, 0f);
            _dragonEchoInnerRingTr = innerLr.transform;

            // 2. Tàn lửa & khí lửa mềm bốc lên từ vòng tròn dưới chân
            var emberGo = new GameObject("DragonEchoFootEmbers");
            emberGo.hideFlags = HideFlags.DontSave;
            emberGo.transform.SetParent(_dragonEchoAuraRoot.transform, false);
            emberGo.transform.localPosition = new Vector3(0f, 0.16f, 0f);
            emberGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            var eps = emberGo.AddComponent<ParticleSystem>();
            var emain = eps.main;
            emain.loop = true;
            emain.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.05f);
            emain.startSpeed = new ParticleSystem.MinMaxCurve(1.1f, 2.3f);
            emain.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.15f);
            emain.simulationSpace = ParticleSystemSimulationSpace.World;
            emain.maxParticles = 60;
            emain.startColor = new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.86f, 0.32f, 0.90f), new Color(1.0f, 0.28f, 0.05f, 0.80f));
            var eem = eps.emission;
            eem.rateOverTime = 28f;
            var esh = eps.shape;
            esh.shapeType = ParticleSystemShapeType.Circle;
            esh.radius = 1.18f;
            esh.radiusThickness = 0.18f;
            var ecol = eps.colorOverLifetime;
            ecol.enabled = true;
            var egrad = new Gradient();
            egrad.SetKeys(
                new[] { new GradientColorKey(new Color(1.0f, 0.90f, 0.42f), 0f), new GradientColorKey(new Color(1.0f, 0.22f, 0.04f), 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0.0f, 1f) });
            ecol.color = egrad;
            var epsr = eps.GetComponent<ParticleSystemRenderer>();
            epsr.sharedMaterial = sparkMat;
            epsr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            epsr.receiveShadows = false;

            // 3. 2 dải Linh Hồn Hỏa Long kéo vệt lửa trong suốt uốn lượn xoắn ốc quanh người
            _dragonEchoTrailA = BuildFlameSpiritWisp(_dragonEchoAuraRoot.transform, "DragonEchoWispA", trailMat, sparkMat);
            _dragonEchoTrailB = BuildFlameSpiritWisp(_dragonEchoAuraRoot.transform, "DragonEchoWispB", trailMat, sparkMat);
            _dragonEchoOrbA = _dragonEchoTrailA.transform;
            _dragonEchoOrbB = _dragonEchoTrailB.transform;

            _dragonEchoAuraRoot.SetActive(false);
        }

        private void UpdateDragonEchoPersistentAura()
        {
            bool shouldShow = Application.isPlaying
                && currentClass == HeroClass.LongToc
                && _dragonDoubleCastArmed
                && !_isPlayerDowned
                && !_isWardrobeOpen;

            if (shouldShow && _dragonEchoAuraRoot == null)
                EnsureDragonEchoAuraVfx();

            if (_dragonEchoAuraRoot == null) return;
            if (_dragonEchoAuraRoot.activeSelf != shouldShow)
            {
                _dragonEchoAuraRoot.SetActive(shouldShow);
                if (shouldShow)
                {
                    if (_dragonEchoTrailA != null) _dragonEchoTrailA.Clear();
                    if (_dragonEchoTrailB != null) _dragonEchoTrailB.Clear();
                }
            }
            if (!shouldShow) return;

            float t = Time.time;
            float pulse = 1f + 0.07f * Mathf.Sin(t * 6.5f);
            if (_dragonEchoRingTr != null)
            {
                _dragonEchoRingTr.Rotate(0f, 75f * Time.deltaTime, 0f, Space.Self);
                _dragonEchoRingTr.localScale = new Vector3(pulse, 1f, pulse);
            }
            if (_dragonEchoInnerRingTr != null)
            {
                _dragonEchoInnerRingTr.Rotate(0f, -110f * Time.deltaTime, 0f, Space.Self);
            }

            float ang = t * 4.4f;
            float orbitR = 1.15f + 0.14f * Mathf.Sin(t * 3.1f);
            float yA = 1.15f + 0.52f * Mathf.Sin(t * 3.2f);
            float yB = 1.15f - 0.52f * Mathf.Sin(t * 3.2f);
            if (_dragonEchoOrbA != null)
                _dragonEchoOrbA.localPosition = new Vector3(Mathf.Cos(ang) * orbitR, yA, Mathf.Sin(ang) * orbitR);
            if (_dragonEchoOrbB != null)
                _dragonEchoOrbB.localPosition = new Vector3(-Mathf.Cos(ang) * orbitR, yB, -Mathf.Sin(ang) * orbitR);
        }

        private IEnumerator SpawnDragonResonanceVfxRoutine()
        {
            Material mat = CreateAdditiveVfxMaterial(new Color(1.0f, 0.72f, 0.18f, 0.92f));
            var lr = BuildHollowFlameRing(null, "DragonResonanceRingVfx", 1.0f, 0.16f, 36,
                new Color(1.0f, 0.90f, 0.35f), new Color(1.0f, 0.30f, 0.06f), mat);
            var go = lr.gameObject;

            float t = 0f;
            const float dur = 0.50f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                go.transform.position = transform.position + Vector3.up * (0.20f + u * 2.1f);
                float r = Mathf.Lerp(0.95f, 3.4f, 1f - Mathf.Pow(1f - u, 2.2f));
                go.transform.localScale = new Vector3(r, 1f, r);
                lr.startWidth = Mathf.Lerp(0.18f, 0.02f, u);
                lr.endWidth = lr.startWidth;
                Color fade = new Color(1.0f, Mathf.Lerp(0.84f, 0.24f, u), 0.10f, (1f - u) * 0.92f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", fade);
                mat.color = fade;
                yield return null;
            }

            Destroy(go);
            Destroy(mat);
        }

        private int _redWeaponHitCounter;
        private int _classPassiveStacks;
        private float _classPassiveTimer;
        private float _dragonEchoCooldown;
        private bool _dragonDoubleCastArmed;
        private bool _isExecutingDragonEchoAttack;
        private bool _skipNextDragonBarrageCooldown;
        private HeroClass _lastPassiveHeroClass;

        private void TriggerDemonHeadFlash(float duration = 1.35f)
        {
            _demonHeadFlashTimer = Mathf.Max(_demonHeadFlashTimer, duration);
        }

        private void UpdateRedGearAmbientVfx()
        {
            // 1. Đôi Cánh Xích Diễm Long: Ở dưới đất đóng/khép gọn sát sau lưng -> Khi nhảy / trên không bung dạng rộng hết cỡ và đập cánh bay!
            if (_redWingLeftPivot != null && _redWingRightPivot != null)
            {
                float dt = Mathf.Max(0.0001f, Time.deltaTime);
                if (!_redWingPosInit)
                {
                    _redWingLastWorldPos = transform.position;
                    _redWingPosInit = true;
                }

                Vector3 delta = transform.position - _redWingLastWorldPos;
                _redWingLastWorldPos = transform.position;
                float horizSpeed = new Vector2(delta.x, delta.z).magnitude / dt;

                bool isAirborne = !_isGrounded || _isRidingDragon || _skyWalkKickTimer > 0f;
                bool isMoving = horizSpeed > 0.45f || _joystickInput.sqrMagnitude > 0.08f;

                // Vừa nhấn Nhảy rời đất -> tạo 1 cú bung cánh cất cánh dứt khoát ngay lập tức!
                if (_redWingWasGrounded && isAirborne && _verticalVelocity > 3.5f)
                    _redWingFlapPhase = Mathf.PI * 0.12f;
                _redWingWasGrounded = !isAirborne;

                // Dưới đất (kể cả khi đứng xem trong Tủ Đồ) = 0 (đóng xếp gọn sát sau lưng); Nhảy / Trên không = 1 (bung dạng rộng hết cỡ & đập cánh bay!)
                float targetSpread = isAirborne ? 1f : 0f;
                float targetMove = (!isAirborne && isMoving && !_isWardrobeOpen) ? Mathf.Clamp01(horizSpeed / 9.5f) : 0f;
                _redWingAirBlend = Mathf.MoveTowards(_redWingAirBlend, targetSpread, (isAirborne ? 13.0f : 8.5f) * dt);
                _redWingMoveBlend = Mathf.MoveTowards(_redWingMoveBlend, targetMove, 8.0f * dt);

                // Tần số đập cánh: ở dưới đất chỉ thở/nhún cực nhẹ, khi nhảy trên không đập cánh mạnh mẽ
                float airFreq = _verticalVelocity > 0.8f ? 14.5f : 11.2f;
                float groundFreq = Mathf.Lerp(2.0f, 5.5f, _redWingMoveBlend);
                float freq = Mathf.Lerp(groundFreq, airFreq, _redWingAirBlend);
                _redWingFlapPhase += dt * freq;

                // Sóng đập cánh khí động học
                float powerStroke = Mathf.Sin(_redWingFlapPhase) + 0.30f * Mathf.Sin(2f * _redWingFlapPhase);
                float pitchWave = Mathf.Cos(_redWingFlapPhase);

                // Trạng thái DƯỚI ĐẤT: Mở thoáng đẹp tự nhiên sau lưng (chỏm xương cánh dựng oai vệ 2 bên vai, màng cánh rủ rộng đẹp)
                float closedYaw = 28f + powerStroke * Mathf.Lerp(1.6f, 3.5f, _redWingMoveBlend);
                float closedRoll = 2f + powerStroke * Mathf.Lerp(1.5f, 3.0f, _redWingMoveBlend);
                float closedPitch = 6f + pitchWave * Mathf.Lerp(1.0f, 2.0f, _redWingMoveBlend);

                // Trạng thái NHẢY / TRÊN KHÔNG: Dạng bung rộng to hoành tráng hết cỡ sang hai bên & đập cánh bay toàn lực!
                float openYaw = -4f + powerStroke * 28f;
                float openRoll = 18f + powerStroke * 32f;
                float openPitch = 8f + pitchWave * 16f;

                float spreadEase = Mathf.SmoothStep(0f, 1f, _redWingAirBlend);
                float yawDeg = Mathf.Lerp(closedYaw, openYaw, spreadEase);
                float rollDeg = Mathf.Lerp(closedRoll, openRoll, spreadEase);
                float pitchDeg = Mathf.Lerp(closedPitch, openPitch, spreadEase);

                // Dưới đất mở thoáng đẹp (1.02, 1.04, 0.98) <-> Khi nhảy bung sải to hoành tráng (1.40, 1.22, 1.06)!
                Vector3 closedScale = new Vector3(1.02f, 1.04f, 0.98f);
                Vector3 openScale = new Vector3(1.40f, 1.22f, 1.06f);
                Vector3 wingScale = Vector3.Lerp(closedScale, openScale, spreadEase);

                // Cánh Trái (side = -1): -yaw gập về sau, -roll nâng cánh lên trên; Cánh Phải (side = +1): +yaw gập về sau, +roll nâng cánh lên trên!
                _redWingLeftPivot.localRotation = Quaternion.Euler(pitchDeg, -yawDeg, -rollDeg);
                _redWingRightPivot.localRotation = Quaternion.Euler(pitchDeg, yawDeg, rollDeg);
                _redWingLeftPivot.localScale = wingScale;
                _redWingRightPivot.localScale = wingScale;
            }

            // 2. Xích Long Pháp Châu: 2 vòng cổ ngữ xoay tròn trang trí (đã gỡ hoàn toàn cơ chế đứng yên tự bắn quái)
            if (_redOrbRingH != null)
                _redOrbRingH.Rotate(0f, 95f * Time.deltaTime, 0f, Space.Self);
            if (_redOrbRingV != null)
                _redOrbRingV.Rotate(75f * Time.deltaTime, -60f * Time.deltaTime, 0f, Space.Self);
        }

        private int GetClassPassiveMaxStacks()
        {
            if (currentClass == HeroClass.KiemThanh) return 6;
            if (currentClass == HeroClass.LongToc) return 5;
            return 5;
        }

        private float GetClassPassiveDuration()
        {
            if (currentClass == HeroClass.KiemThanh) return 5.5f;
            if (currentClass == HeroClass.LongToc) return 8.0f;
            return 7.0f;
        }

        private void SyncTuLaPassiveHpBonus()
        {
            if (_stats == null) return;
            float targetBonus = (currentClass == HeroClass.TuLa && _classPassiveStacks > 0)
                ? (_classPassiveStacks * 0.03f)
                : 0f;
            if (!Mathf.Approximately(_stats.passiveMaxHpBonusPercent, targetBonus))
            {
                float oldMax = _stats.maxHp;
                _stats.passiveMaxHpBonusPercent = targetBonus;
                _stats.RecalculateDerivedStats(false);
                float deltaMax = _stats.maxHp - oldMax;
                if (deltaMax > 0f && _stats.currentHp > 0f)
                    _stats.currentHp = Mathf.Min(_stats.maxHp, _stats.currentHp + deltaMax);
            }
        }

        private void OnPlayerHitForTuLaPassive()
        {
            if (!Application.isPlaying || currentClass != HeroClass.TuLa || _isPlayerDowned) return;
            if (Time.time - _lastTuLaHitStackTime < 0.35f) return;
            _lastTuLaHitStackTime = Time.time;

            int maxS = GetClassPassiveMaxStacks();
            bool hitMaxNow = _classPassiveStacks < maxS && (_classPassiveStacks + 1) >= maxS;
            _classPassiveStacks = Mathf.Min(maxS, _classPassiveStacks + 1);
            _classPassiveTimer = GetClassPassiveDuration();
            SyncTuLaPassiveHpBonus();

            if (hitMaxNow)
            {
                ProceduralSfxManager.PlayPassiveProc();
                _statusBannerText = L("💀 HUYẾT CHIẾN TỐI ĐA (5/5): +20% TỐC CHẠY • +15% HP/TỐC ĐÁNH/HÚT MÁU!",
                                      "💀 BLOODRUSH MAX (5/5): +20% SPD • +15% HP/ATK SPD/LIFESTEAL!");
                _statusBannerTimer = 1.8f;
            }
        }

        private void UpdateClassPassiveState()
        {
            if (_stats != null && _stats.OnPlayerDamaged == null)
                _stats.OnPlayerDamaged = OnPlayerHitForTuLaPassive;

            if (_lastPassiveHeroClass != currentClass)
            {
                _lastPassiveHeroClass = currentClass;
                _classPassiveStacks = 0;
                _classPassiveTimer = 0f;
                _dragonEchoCooldown = 0f;
                _dragonDoubleCastArmed = false;
                _skipNextDragonBarrageCooldown = false;
                SyncTuLaPassiveHpBonus();
            }

            if (_dragonEchoCooldown > 0f)
                _dragonEchoCooldown = Mathf.Max(0f, _dragonEchoCooldown - Time.deltaTime);

            if (_classPassiveTimer > 0f)
            {
                _classPassiveTimer -= Time.deltaTime;
                if (_classPassiveTimer <= 0f)
                {
                    _classPassiveStacks = 0;
                    _dragonDoubleCastArmed = false;
                    SyncTuLaPassiveHpBonus();
                }
            }

            UpdateDragonEchoPersistentAura();
        }

        private void RegisterClassPassiveStack(Vector3 impactCenter)
        {
            if (!Application.isPlaying) return;

            if (currentClass == HeroClass.LongToc)
            {
                if (_dragonEchoCooldown > 0f || _dragonDoubleCastArmed) return;
                _classPassiveStacks = Mathf.Min(GetClassPassiveMaxStacks(), _classPassiveStacks + 1);
                _classPassiveTimer = GetClassPassiveDuration();
                if (_classPassiveStacks >= GetClassPassiveMaxStacks())
                {
                    _dragonDoubleCastArmed = true;
                    ProceduralSfxManager.PlayPassiveProc();
                    StartCoroutine(SpawnDragonResonanceVfxRoutine());
                    _statusBannerText = L("🔥 CỘNG HƯỞNG SONG LONG (5/5) — HÀNH ĐỘNG KẾ TIẾP x2!", "🔥 TWIN DRAGON RESONANCE (5/5) — NEXT ACTION x2!");
                    _statusBannerTimer = 1.8f;
                }
                return;
            }

            if (currentClass == HeroClass.KiemThanh)
            {
                _classPassiveStacks = Mathf.Min(GetClassPassiveMaxStacks(), _classPassiveStacks + 1);
                _classPassiveTimer = GetClassPassiveDuration();
                return;
            }
        }

        private bool TryConsumeDragonDoubleCastForSkill(ref float cooldownVar, float refundEnergy)
        {
            if (currentClass != HeroClass.LongToc || !_dragonDoubleCastArmed) return false;
            _dragonDoubleCastArmed = false;
            _classPassiveStacks = 0;
            _classPassiveTimer = 0f;
            _dragonEchoCooldown = 3.5f;
            cooldownVar = 0f;
            if (Mathf.Approximately(refundEnergy, 25f))
                _skipNextDragonBarrageCooldown = true;
            if (_stats != null && refundEnergy > 0f)
                _stats.GainEnergy(refundEnergy);
            ProceduralSfxManager.PlayPassiveProc();
            StartCoroutine(SpawnDragonResonanceVfxRoutine());
            TriggerCameraShake(0.14f, 0.16f);
            return true;
        }

        private void ConsumeDragonDoubleCastForBasicAttack(int step)
        {
            _dragonDoubleCastArmed = false;
            _classPassiveStacks = 0;
            _classPassiveTimer = 0f;
            _dragonEchoCooldown = 3.5f;
            StartCoroutine(SpawnDragonResonanceVfxRoutine());
            TriggerCameraShake(0.12f, 0.14f);
            StartCoroutine(DragonDoubleBasicAttackRoutine(step));
        }

        private IEnumerator DragonDoubleBasicAttackRoutine(int step)
        {
            _isExecutingDragonEchoAttack = true;
            ProceduralSfxManager.PlayPassiveProc();
            _statusBannerText = L("🔥 SONG LONG CỘNG HƯỞNG — HỎA LONG SONG KÍCH x2!", "🔥 TWIN DRAGON ECHO — DOUBLE FIRE STRIKE x2!");
            _statusBannerTimer = 1.4f;

            StartCoroutine(DragonFireballAttackRoutine(step));
            yield return new WaitForSeconds(0.16f);
            if (currentClass == HeroClass.LongToc)
            {
                StartCoroutine(DragonFireballAttackRoutine(step));
                if (_stats != null) _stats.Heal(_stats.maxHp * 0.04f);
            }
            _isExecutingDragonEchoAttack = false;
        }

        private void DrawClassPassiveHud()
        {
            if (_isWardrobeOpen || _isSkillPanelOpen || WorldNpcHubManager.IsAnyNpcPanelOpen) return;
            if (_stats != null && _stats.activePopup != PlayerStats.HudPopupKind.None) return;
            if (ScenePortalTransition.IsTransitioning) return;

            int maxStacks = GetClassPassiveMaxStacks();
            bool armed = currentClass == HeroClass.LongToc && _dragonDoubleCastArmed;
            bool isMax = armed || _classPassiveStacks >= maxStacks;
            float sw = Screen.width;
            float sh = Screen.height;
            float uiScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.78f, 1.15f);

            float pillW = 280f * uiScale;
            float pillH = 34f * uiScale;
            float px = sw * 0.5f - pillW * 0.5f;
            float py = sh - pillH - 18f * uiScale;

            Color accentCol = currentClass == HeroClass.KiemThanh
                ? new Color(0.32f, 0.84f, 1.0f)
                : (currentClass == HeroClass.LongToc ? new Color(1.0f, 0.48f, 0.14f) : new Color(0.84f, 0.34f, 1.0f));
            float pulse = isMax ? (0.78f + 0.22f * Mathf.Sin(Time.unscaledTime * 9f)) : 1f;
            float idleAlpha = (_classPassiveStacks > 0 || armed) ? 0.94f : 0.62f;

            GUI.color = new Color(accentCol.r, accentCol.g, accentCol.b, (isMax ? 0.96f : 0.72f) * idleAlpha * pulse);
            GUI.DrawTexture(new Rect(px - 2f, py - 2f, pillW + 4f, pillH + 4f), Texture2D.whiteTexture);
            GUI.color = new Color(0.06f, 0.07f, 0.11f, 0.88f * idleAlpha);
            GUI.DrawTexture(new Rect(px, py, pillW, pillH), Texture2D.whiteTexture);

            if (_classPassiveStacks > 0 || armed)
            {
                float ratio = armed ? 1f : Mathf.Clamp01((float)_classPassiveStacks / maxStacks);
                GUI.color = new Color(accentCol.r, accentCol.g, accentCol.b, (isMax ? 0.42f : 0.26f) * pulse);
                GUI.DrawTexture(new Rect(px + 2f, py + 2f, (pillW - 4f) * ratio, pillH - 4f), Texture2D.whiteTexture);
            }

            string passiveLabel;
            if (currentClass == HeroClass.LongToc)
            {
                passiveLabel = armed
                    ? L("🔥 SONG LONG: HÀNH ĐỘNG x2 SẴN SÀNG!", "🔥 TWIN DRAGON: NEXT ACTION x2 READY!")
                    : (_dragonEchoCooldown > 0f
                        ? L($"🔥 Song Long Cộng Hưởng (Hồi {_dragonEchoCooldown:0.0}s)", $"🔥 Twin Dragon Echo (CD {_dragonEchoCooldown:0.0}s)")
                        : L($"🔥 Song Long Cộng Hưởng: {_classPassiveStacks}/{maxStacks}", $"🔥 Twin Dragon Echo: {_classPassiveStacks}/{maxStacks}"));
            }
            else if (currentClass == HeroClass.KiemThanh)
            {
                int pct = _classPassiveStacks * 5;
                passiveLabel = L($"⚔ Kiếm Ý Liên Hoàn: {_classPassiveStacks}/{maxStacks} (+{pct}% ST & TĐ)",
                                 $"⚔ Blade Intent: {_classPassiveStacks}/{maxStacks} (+{pct}% DMG & SPD)");
            }
            else
            {
                int spdPct = _classPassiveStacks * 4;
                int otherPct = _classPassiveStacks * 3;
                passiveLabel = L($"💀 Huyết Chiến: {_classPassiveStacks}/{maxStacks} (+{spdPct}% TChạy • +{otherPct}% HP/TĐ/HM)",
                                 $"💀 Bloodrush: {_classPassiveStacks}/{maxStacks} (+{spdPct}% SPD • +{otherPct}% HP/AS/LS)");
            }

            GUI.color = isMax ? new Color(1.0f, 0.94f, 0.56f, 1f) : new Color(0.92f, 0.95f, 1.0f, idleAlpha);
            _guiBoxStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(12.5f * uiScale));
            GUI.Label(new Rect(px + 6f, py, pillW - 12f, pillH), passiveLabel, _guiBoxStyle);
            GUI.color = Color.white;
        }

        private ProceduralEnemy FindNearestActiveEnemy(Vector3 origin, float maxRange)
        {
            ProceduralEnemy best = null;
            float bestSq = maxRange * maxRange;
            var list = ProceduralEnemy.ActiveEnemies;
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                if (e == null || e.IsDead) continue;
                float sq = (e.transform.position - origin).sqrMagnitude;
                if (sq < bestSq)
                {
                    bestSq = sq;
                    best = e;
                }
            }
            return best;
        }

        private void RegisterRedWeaponPassiveHit(Vector3 impactCenter)
        {
            if (!RedLootInventory.HasEquippedRedWeapon(currentClass)) return;
            _redWeaponHitCounter++;
            if (_redWeaponHitCounter < 5) return;
            _redWeaponHitCounter = 0;

            if (currentClass == HeroClass.KiemThanh)
            {
                // Nội tại Huyết Long Kiếm: Mỗi 5 đòn gọi 1 thanh Huyết Kiếm giáng từ trời xuống + Hút 8% Máu!
                ProceduralEnemy target = FindNearestActiveEnemy(impactCenter, 12f);
                Vector3 strikePos = target != null ? target.transform.position : impactCenter;
                StartCoroutine(SpawnCrimsonSkySwordProcRoutine(strikePos));
                if (_stats != null) _stats.Heal(_stats.maxHp * 0.08f);
            }
            else if (currentClass == HeroClass.TuLa)
            {
                // Nội tại Huyết Long Quyền Giáp: Đấm đủ 5 đòn nổ Sóng Lửa Địa Ngục 360° + Choáng 1.2s + Hồi 8% Máu!
                StartCoroutine(SpawnCrimsonGauntletNovaProcRoutine(transform.position));
                if (_stats != null) _stats.Heal(_stats.maxHp * 0.08f);
            }
        }

        private IEnumerator SpawnCrimsonSkySwordProcRoutine(Vector3 strikePos)
        {
            ProceduralSfxManager.PlayPassiveProc();
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var root = new GameObject("CrimsonSkySwordProc");
            root.hideFlags = HideFlags.DontSave;
            Vector3 skyStart = strikePos + Vector3.up * 14f;
            root.transform.position = skyStart;

            var mBlade = new Material(unlit);
            mBlade.color = new Color(1.0f, 0.14f, 0.08f, 0.96f);
            var mGold = new Material(unlit);
            mGold.color = new Color(1.0f, 0.84f, 0.22f, 0.98f);

            var blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(blade.GetComponent<Collider>());
            blade.transform.SetParent(root.transform, false);
            blade.transform.localScale = new Vector3(0.42f, 5.2f, 0.18f);
            blade.GetComponent<Renderer>().sharedMaterial = mBlade;

            var guard = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(guard.GetComponent<Collider>());
            guard.transform.SetParent(root.transform, false);
            guard.transform.localPosition = new Vector3(0f, 2.2f, 0f);
            guard.transform.localScale = new Vector3(1.65f, 0.28f, 0.30f);
            guard.GetComponent<Renderer>().sharedMaterial = mGold;

            float t = 0f;
            const float dropDur = 0.18f;
            while (t < dropDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dropDur);
                root.transform.position = Vector3.Lerp(skyStart, strikePos + Vector3.up * 2.2f, u * u);
                yield return null;
            }

            // Chạm đất nổ dame Chí Mạng Đỏ!
            float atkMult = _stats != null ? _stats.BasicAttackMultiplier : 1f;
            var enemies = ProceduralEnemy.ActiveEnemies;
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                if ((e.transform.position - strikePos).sqrMagnitude <= 5.5f * 5.5f)
                    e.TakeDamage(240f * atkMult, false, true);
            }
            TriggerCameraShake(0.18f, 0.22f);

            yield return new WaitForSeconds(0.32f);
            Destroy(root);
            Destroy(mBlade);
            Destroy(mGold);
        }

        private IEnumerator SpawnCrimsonGauntletNovaProcRoutine(Vector3 center)
        {
            ProceduralSfxManager.PlayPassiveProc();
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(ring.GetComponent<Collider>());
            ring.name = "CrimsonGauntletNova";
            ring.hideFlags = HideFlags.DontSave;
            ring.transform.position = center + Vector3.up * 0.35f;

            var m = new Material(unlit);
            m.color = new Color(1.0f, 0.20f, 0.06f, 0.92f);
            ring.GetComponent<Renderer>().sharedMaterial = m;

            float atkMult = _stats != null ? _stats.BasicAttackMultiplier : 1f;
            var enemies = ProceduralEnemy.ActiveEnemies;
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                if ((e.transform.position - center).sqrMagnitude <= 6.5f * 6.5f)
                {
                    e.TakeDamage(240f * atkMult, false, true);
                    e.ApplyStun(1.2f);
                }
            }
            TriggerCameraShake(0.20f, 0.24f);

            float t = 0f;
            const float dur = 0.36f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float r = Mathf.Lerp(1.2f, 13.0f, 1f - Mathf.Pow(1f - u, 2.5f));
                ring.transform.localScale = new Vector3(r, Mathf.Lerp(0.45f, 0.05f, u), r);
                yield return null;
            }
            Destroy(ring);
            Destroy(m);
        }

        private IEnumerator SpawnCrimsonOrbAutoBoltRoutine(ProceduralEnemy target)
        {
            ProceduralSfxManager.PlayPassiveProc();
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var bolt = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(bolt.GetComponent<Collider>());
            bolt.name = "CrimsonOrbAutoBolt";
            bolt.hideFlags = HideFlags.DontSave;
            Vector3 start = transform.position + Vector3.up * 1.85f + transform.right * 0.55f;
            bolt.transform.position = start;
            bolt.transform.localScale = Vector3.one * 0.42f;
            var m = new Material(unlit);
            m.color = new Color(1.0f, 0.32f, 0.08f, 1f);
            bolt.GetComponent<Renderer>().sharedMaterial = m;

            float t = 0f;
            const float dur = 0.35f;
            while (t < dur && target != null && !target.IsDead)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                Vector3 end = target.transform.position + Vector3.up * 1.25f;
                Vector3 pos = Vector3.Lerp(start, end, u);
                pos.y += Mathf.Sin(u * Mathf.PI) * 1.4f;
                bolt.transform.position = pos;
                yield return null;
            }

            if (target != null && !target.IsDead)
            {
                float atkMult = _stats != null ? _stats.BasicAttackMultiplier : 1f;
                target.TakeDamage(115f * atkMult, false, false);
                target.ApplyBurn(3.5f, 22f * atkMult);
                if (_stats != null) _stats.Heal(_stats.maxHp * 0.03f);
            }
            Destroy(bolt);
            Destroy(m);
        }

        private void AttachCrimsonFlameVfx(Transform parent, Vector3 localPos, float radius, float rateOverTime, float startSize, Color? primaryCol = null, Color? secondaryCol = null)
        {
            Color colA = primaryCol ?? new Color(1.0f, 0.22f, 0.04f, 0.96f);
            Color colB = secondaryCol ?? new Color(1.0f, 0.88f, 0.18f, 0.96f);
            var vfxGo = new GameObject("CrimsonFlameVfx");
            vfxGo.hideFlags = HideFlags.DontSave;
            vfxGo.transform.SetParent(parent, false);
            vfxGo.transform.localPosition = localPos;

            var ps = vfxGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.58f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 1.25f);
            main.startSize = new ParticleSystem.MinMaxCurve(startSize * 0.55f, startSize * 1.25f);
            main.startColor = new ParticleSystem.MinMaxGradient(colA, colB);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.45f; // Ngọn lửa / khí năng lượng bốc nhẹ lên trên
            main.maxParticles = 64;

            var emission = ps.emission;
            emission.rateOverTime = rateOverTime;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            AnimationCurve curve = new AnimationCurve();
            curve.AddKey(0f, 0.65f);
            curve.AddKey(0.25f, 1.15f);
            curve.AddKey(1f, 0.02f);
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, curve);

            var psr = vfxGo.GetComponent<ParticleSystemRenderer>();
            Shader unlit = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            var pMat = new Material(unlit);
            pMat.SetFloat("_Surface", 1f);
            pMat.SetFloat("_Blend", 2f); // Additive glow rực rỡ
            pMat.SetColor("_BaseColor", Color.Lerp(colA, colB, 0.45f));
            pMat.color = new Color(1.0f, 0.48f, 0.12f, 1.0f);
            psr.sharedMaterial = pMat;
        }

        private static Mesh _cachedCrimsonWingBoneL;
        private static Mesh _cachedCrimsonWingBoneR;
        private static Mesh _cachedCrimsonWingMembraneL;
        private static Mesh _cachedCrimsonWingMembraneR;
        private static Mesh _cachedCrimsonWingVeinsL;
        private static Mesh _cachedCrimsonWingVeinsR;
        private static Mesh _cachedCrimsonWingRimL;
        private static Mesh _cachedCrimsonWingRimR;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearCrimsonWingMeshCaches()
        {
            _cachedCrimsonWingBoneL = null;
            _cachedCrimsonWingBoneR = null;
            _cachedCrimsonWingMembraneL = null;
            _cachedCrimsonWingMembraneR = null;
            _cachedCrimsonWingVeinsL = null;
            _cachedCrimsonWingVeinsR = null;
            _cachedCrimsonWingRimL = null;
            _cachedCrimsonWingRimR = null;
        }

        private static void EnsureCrimsonWingMeshes()
        {
            if (_cachedCrimsonWingBoneR != null && _cachedCrimsonWingMembraneR != null
                && _cachedCrimsonWingVeinsR != null && _cachedCrimsonWingRimR != null
                && _cachedCrimsonWingBoneL != null && _cachedCrimsonWingMembraneL != null
                && _cachedCrimsonWingVeinsL != null && _cachedCrimsonWingRimL != null)
                return;

            BuildCrimsonWingSideMeshes(1f, out _cachedCrimsonWingBoneR, out _cachedCrimsonWingMembraneR, out _cachedCrimsonWingVeinsR, out _cachedCrimsonWingRimR);
            BuildCrimsonWingSideMeshes(-1f, out _cachedCrimsonWingBoneL, out _cachedCrimsonWingMembraneL, out _cachedCrimsonWingVeinsL, out _cachedCrimsonWingRimL);
        }

        private static void BuildCrimsonWingSideMeshes(float side, out Mesh boneMesh, out Mesh membraneMesh, out Mesh veinsMesh, out Mesh rimMesh)
        {
            Vector3 P(float x, float y, float z) => new Vector3(x * side, y, z);

            // === 1. KHUNG XƯƠNG HẮC DIỆU THẠCH CHUẨN GIẢI PHẪU CÁNH RỒNG ẢNH MẪU ===
            Vector3 pRoot = P(0.02f, -0.02f, 0.00f);
            Vector3 pElbow = P(0.27f, 0.16f, -0.06f);
            Vector3 pMidArm = P(0.28f, 0.52f, -0.08f);
            Vector3 pShoulder = P(0.19f, 0.86f, -0.09f);

            // Nan 1 (Cạnh trên ngoài cùng -> vuốt cong rủ nhọn)
            Vector3[] bone1 =
            {
                pShoulder,
                P(0.54f, 0.72f, -0.13f),
                P(0.86f, 0.50f, -0.17f),
                P(1.16f, 0.24f, -0.22f),
                P(1.29f, -0.04f, -0.25f)
            };

            // Nan 2 (Nan ngoài thứ hai -> vuốt cong hướng xuống-vào)
            Vector3[] bone2 =
            {
                pShoulder,
                P(0.54f, 0.50f, -0.12f),
                P(0.80f, 0.18f, -0.15f),
                P(1.02f, -0.28f, -0.19f),
                P(1.03f, -0.60f, -0.20f)
            };

            // Nan 3 (Nan dài nhất — vuốt lưỡi liềm cong dài vào trong phía dưới y hệt ảnh!)
            Vector3[] bone3 =
            {
                pShoulder,
                P(0.42f, 0.44f, -0.10f),
                P(0.55f, 0.02f, -0.12f),
                P(0.50f, -0.58f, -0.13f),
                P(0.16f, -1.06f, -0.10f)
            };

            // Nan 4 (Mép trong nối từ khớp khuỷu xuống mũi nhọn cạnh lưng)
            Vector3[] bone4 =
            {
                pElbow,
                P(0.18f, -0.04f, -0.06f),
                P(0.06f, -0.32f, -0.05f)
            };

            var bVerts = new List<Vector3>(1024);
            var bTris = new List<int>(2048);

            // Xương cánh tay trong (từ gốc lưng -> khuỷu -> khớp vai đỉnh cao)
            AppendWingTubeChain(bVerts, bTris, new[] { pRoot, pElbow, pMidArm, pShoulder }, new[] { 0.048f, 0.058f, 0.052f, 0.072f }, 6, true);
            // Gai xương kép ở gốc lưng hướng vào trong giống ảnh
            AppendWingTubeChain(bVerts, bTris, new[] { pRoot, P(-0.04f, 0.09f, 0.01f), P(-0.08f, 0.16f, 0.02f) }, new[] { 0.040f, 0.024f, 0.004f }, 5, false);
            AppendWingTubeChain(bVerts, bTris, new[] { pRoot, P(0.03f, -0.12f, -0.01f), P(0.01f, -0.21f, -0.02f) }, new[] { 0.036f, 0.022f, 0.004f }, 5, false);

            // Móng vuốt lớn trên đỉnh khớp vai cong sắc vào trong!
            AppendWingTubeChain(bVerts, bTris,
                new[] { pShoulder, P(0.12f, 0.96f, -0.08f), P(0.02f, 1.02f, -0.06f), P(-0.12f, 1.00f, -0.04f) },
                new[] { 0.054f, 0.044f, 0.028f, 0.004f }, 6, false);
            // 2 gai sống lưng sắc trên đỉnh vai hướng ra sau
            AppendWingTubeChain(bVerts, bTris, new[] { P(0.28f, 0.84f, -0.10f), P(0.39f, 0.91f, -0.11f), P(0.46f, 0.93f, -0.12f) }, new[] { 0.032f, 0.018f, 0.003f }, 5, false);
            AppendWingTubeChain(bVerts, bTris, new[] { P(0.40f, 0.78f, -0.11f), P(0.51f, 0.83f, -0.13f), P(0.57f, 0.84f, -0.14f) }, new[] { 0.026f, 0.015f, 0.003f }, 5, false);

            // 4 nan xương dài có khớp phình và mũi vuốt nhọn ở đầu
            AppendWingTubeChain(bVerts, bTris, bone1, new[] { 0.056f, 0.046f, 0.042f, 0.034f, 0.004f }, 6, true);
            AppendWingTubeChain(bVerts, bTris, bone2, new[] { 0.048f, 0.040f, 0.036f, 0.030f, 0.004f }, 6, true);
            AppendWingTubeChain(bVerts, bTris, bone3, new[] { 0.052f, 0.044f, 0.040f, 0.034f, 0.004f }, 6, true);
            AppendWingTubeChain(bVerts, bTris, bone4, new[] { 0.038f, 0.028f, 0.004f }, 5, false);

            // Đốt khớp nổi tại các điểm gập nan (tạo cảm giác xương rồng sắc cạnh)
            AppendWingKnuckle(bVerts, bTris, pShoulder, 0.078f);
            AppendWingKnuckle(bVerts, bTris, pElbow, 0.064f);
            AppendWingKnuckle(bVerts, bTris, bone1[2], 0.052f);
            AppendWingKnuckle(bVerts, bTris, bone2[2], 0.046f);
            AppendWingKnuckle(bVerts, bTris, bone3[2], 0.050f);
            AppendWingKnuckle(bVerts, bTris, bone3[3], 0.044f);

            boneMesh = FinalizeWingMesh(side > 0 ? "CrimsonWingBones_R" : "CrimsonWingBones_L", bVerts, bTris);

            // === 2. MÀNG CÁNH ĐỎ RUBY CẮT KHUYẾT VÒM RỒNG + GÂN DUNG NHAM + VIỀN LỬA ===
            var mVerts = new List<Vector3>(1024);
            var mTris = new List<int>(2048);
            var vVerts = new List<Vector3>(512);
            var vTris = new List<int>(1024);
            var rVerts = new List<Vector3>(512);
            var rTris = new List<int>(1024);

            // Khoang 1 (Giữa Nan 1 & Nan 2 — cắt khuyết sâu hình vòm có răng cưa nhẹ)
            Vector3[] bay1EdgeA = { pShoulder, bone1[1], bone1[2], bone1[3], P(1.23f, 0.08f, -0.23f) };
            Vector3[] bay1EdgeB = { pShoulder, bone2[1], bone2[2], bone2[3], P(1.01f, -0.45f, -0.19f) };
            AppendScallopedWingBay(mVerts, mTris, vVerts, vTris, rVerts, rTris, bay1EdgeA, bay1EdgeB, 0.24f, 0.05f, -0.04f, side);

            // Khoang 2 (Giữa Nan 2 & Nan 3 — khoang rộng nhất, vòm lửa cong rực rỡ)
            Vector3[] bay2EdgeA = { pShoulder, bone2[1], bone2[2], bone2[3], P(1.00f, -0.45f, -0.19f) };
            Vector3[] bay2EdgeB = { pShoulder, bone3[1], bone3[2], bone3[3], P(0.32f, -0.86f, -0.11f) };
            AppendScallopedWingBay(mVerts, mTris, vVerts, vTris, rVerts, rTris, bay2EdgeA, bay2EdgeB, 0.30f, 0.06f, -0.05f, side);

            // Khoang 3 (Giữa Nan 3 & Xương Cánh Tay Trong + Nan 4 — vòm cong sâu sát lưng!)
            Vector3[] bay3EdgeA = { pShoulder, bone3[1], bone3[2], P(0.51f, -0.42f, -0.12f), P(0.36f, -0.74f, -0.11f) };
            Vector3[] bay3EdgeB = { pShoulder, pMidArm, pElbow, bone4[1], bone4[2] };
            AppendScallopedWingBay(mVerts, mTris, vVerts, vTris, rVerts, rTris, bay3EdgeA, bay3EdgeB, 0.28f, 0.04f, -0.03f, side);

            // Viền lửa cam-vàng chạy mảnh sát mép trên cánh (cạnh Nan 1 & Đỉnh vai) giống hào quang lửa bao quanh ảnh mẫu!
            AppendWingTubeChain(rVerts, rTris,
                new[] { P(-0.08f, 1.03f, -0.04f), P(0.16f, 0.94f, -0.09f), P(0.56f, 0.77f, -0.13f), P(0.90f, 0.54f, -0.17f), P(1.20f, 0.26f, -0.22f) },
                new[] { 0.012f, 0.018f, 0.020f, 0.018f, 0.010f }, 4, false);

            membraneMesh = FinalizeWingMesh(side > 0 ? "CrimsonWingMembrane_R" : "CrimsonWingMembrane_L", mVerts, mTris);
            veinsMesh = FinalizeWingMesh(side > 0 ? "CrimsonWingVeins_R" : "CrimsonWingVeins_L", vVerts, vTris);
            rimMesh = FinalizeWingMesh(side > 0 ? "CrimsonWingRim_R" : "CrimsonWingRim_L", rVerts, rTris);
        }

        private static Vector3 EvalPolyline(Vector3[] pts, float t)
        {
            t = Mathf.Clamp01(t);
            float scaled = t * (pts.Length - 1);
            int idx = Mathf.Min(pts.Length - 2, Mathf.FloorToInt(scaled));
            float frac = scaled - idx;
            return Vector3.Lerp(pts[idx], pts[idx + 1], frac);
        }

        private static void AppendScallopedWingBay(
            List<Vector3> mVerts, List<int> mTris,
            List<Vector3> vVerts, List<int> vTris,
            List<Vector3> rVerts, List<int> rTris,
            Vector3[] edgeA, Vector3[] edgeB,
            float archLift, float toothAmp, float zBulge, float side)
        {
            const int uSteps = 8; // Chạy từ nan A sang nan B
            const int vSteps = 7; // Chạy từ gốc khớp vai xuống mép cắt khuyết dưới

            Vector3[,] grid = new Vector3[uSteps + 1, vSteps + 1];
            Vector3[] bottomEdge = new Vector3[uSteps + 1];

            Vector3 rootPt = edgeA[0];
            Vector3 tipA = edgeA[edgeA.Length - 1];
            Vector3 tipB = edgeB[edgeB.Length - 1];

            for (int iu = 0; iu <= uSteps; iu++)
            {
                float u = iu / (float)uSteps;
                // Đường cắt khuyết vòm cánh rồng ở mép dưới (v = 1): lõm cao ở giữa + khía răng cưa nhỏ
                float arch = Mathf.Sin(u * Mathf.PI);
                float notch = Mathf.Abs(u - 0.55f) < 0.14f ? toothAmp * (1f - Mathf.Abs(u - 0.55f) / 0.14f) : 0f;
                Vector3 rawBottom = Vector3.Lerp(tipA, tipB, u);
                Vector3 pullDir = (rootPt - rawBottom).normalized;
                bottomEdge[iu] = rawBottom + pullDir * (arch * archLift - notch);

                for (int iv = 0; iv <= vSteps; iv++)
                {
                    float v = iv / (float)vSteps;
                    Vector3 pA = EvalPolyline(edgeA, v);
                    Vector3 pB = EvalPolyline(edgeB, v);
                    Vector3 pLerp = Vector3.Lerp(pA, pB, u);

                    // Kéo lưới cong dần về đường mép cắt khuyết ở đáy
                    float scallopPull = v * v * (arch * archLift - notch);
                    Vector3 pos = pLerp + pullDir * scallopPull;
                    // Phồng nhẹ 3D theo trục Z để màng cánh có độ cong khí động học
                    pos.z += Mathf.Sin(u * Mathf.PI) * Mathf.Sin(v * Mathf.PI) * zBulge;
                    grid[iu, iv] = pos;
                }
            }

            // Tạo 2 mặt màng cánh dày nhẹ (mặt trước & mặt sau tách ±0.012m để bắt sáng cả 2 phía tuyệt đẹp, không bao giờ mất mặt!)
            const float halfThick = 0.012f;
            int frontBase = mVerts.Count;
            for (int iu = 0; iu <= uSteps; iu++)
                for (int iv = 0; iv <= vSteps; iv++)
                    mVerts.Add(grid[iu, iv] + new Vector3(0f, 0f, halfThick));

            int backBase = mVerts.Count;
            for (int iu = 0; iu <= uSteps; iu++)
                for (int iv = 0; iv <= vSteps; iv++)
                    mVerts.Add(grid[iu, iv] + new Vector3(0f, 0f, -halfThick));

            int stride = vSteps + 1;
            for (int iu = 0; iu < uSteps; iu++)
            {
                for (int iv = 0; iv < vSteps; iv++)
                {
                    int f00 = frontBase + iu * stride + iv;
                    int f10 = frontBase + (iu + 1) * stride + iv;
                    int f01 = frontBase + iu * stride + (iv + 1);
                    int f11 = frontBase + (iu + 1) * stride + (iv + 1);

                    int b00 = backBase + iu * stride + iv;
                    int b10 = backBase + (iu + 1) * stride + iv;
                    int b01 = backBase + iu * stride + (iv + 1);
                    int b11 = backBase + (iu + 1) * stride + (iv + 1);

                    if (side > 0f)
                    {
                        mTris.Add(f00); mTris.Add(f11); mTris.Add(f01);
                        mTris.Add(f00); mTris.Add(f10); mTris.Add(f11);

                        mTris.Add(b00); mTris.Add(b01); mTris.Add(b11);
                        mTris.Add(b00); mTris.Add(b11); mTris.Add(b10);
                    }
                    else
                    {
                        mTris.Add(f00); mTris.Add(f01); mTris.Add(f11);
                        mTris.Add(f00); mTris.Add(f11); mTris.Add(f10);

                        mTris.Add(b00); mTris.Add(b11); mTris.Add(b01);
                        mTris.Add(b00); mTris.Add(b10); mTris.Add(b11);
                    }
                }
            }

            // Viền lửa vàng-cam rực sáng ôm khít mép cắt khuyết hình vòm ở đáy khoang cánh!
            float[] rimRad = new float[uSteps + 1];
            for (int iu = 0; iu <= uSteps; iu++)
            {
                float u = iu / (float)uSteps;
                rimRad[iu] = Mathf.Lerp(0.014f, 0.024f, Mathf.Sin(u * Mathf.PI));
            }
            AppendWingTubeChain(rVerts, rTris, bottomEdge, rimRad, 5, false);

            // 2 mạch gân dung nham vàng-cam rực sáng phân nhánh dọc bên trong màng cánh (hiện rõ cả mặt trước & mặt sau!)
            Vector3[] mainVein = new Vector3[vSteps];
            float[] mainVeinRad = new float[vSteps];
            for (int iv = 0; iv < vSteps; iv++)
            {
                float frac = (iv + 1) / (float)vSteps;
                int iu = Mathf.Clamp(Mathf.RoundToInt((0.46f + Mathf.Sin(frac * 4.2f) * 0.14f) * uSteps), 1, uSteps - 1);
                mainVein[iv] = grid[iu, iv + 1];
                mainVeinRad[iv] = Mathf.Lerp(0.022f, 0.008f, frac);
            }
            AppendWingTubeChain(vVerts, vTris, mainVein, mainVeinRad, 4, false);

            Vector3[] branchVein =
            {
                grid[uSteps / 2, 2],
                grid[Mathf.Max(1, uSteps / 4), 4],
                grid[Mathf.Max(1, uSteps / 5), 6]
            };
            AppendWingTubeChain(vVerts, vTris, branchVein, new[] { 0.017f, 0.012f, 0.006f }, 4, false);

            Vector3[] branchVein2 =
            {
                grid[uSteps / 2, 3],
                grid[Mathf.Min(uSteps - 1, (uSteps * 3) / 4), 5],
                grid[Mathf.Min(uSteps - 1, (uSteps * 4) / 5), 6]
            };
            AppendWingTubeChain(vVerts, vTris, branchVein2, new[] { 0.016f, 0.011f, 0.006f }, 4, false);
        }

        private static void AppendWingTubeChain(List<Vector3> verts, List<int> tris, Vector3[] pts, float[] radii, int sides, bool capStart)
        {
            if (pts == null || pts.Length < 2) return;
            int ringStart = verts.Count;

            for (int i = 0; i < pts.Length; i++)
            {
                Vector3 fwd;
                if (i == 0) fwd = (pts[1] - pts[0]).normalized;
                else if (i == pts.Length - 1) fwd = (pts[i] - pts[i - 1]).normalized;
                else fwd = (pts[i + 1] - pts[i - 1]).normalized;
                if (fwd.sqrMagnitude < 1e-5f) fwd = Vector3.up;

                Vector3 refUp = Mathf.Abs(Vector3.Dot(fwd, Vector3.forward)) > 0.9f ? Vector3.up : Vector3.forward;
                Vector3 right = Vector3.Cross(fwd, refUp).normalized;
                Vector3 up = Vector3.Cross(right, fwd).normalized;
                float r = radii[Mathf.Min(i, radii.Length - 1)];

                for (int s = 0; s < sides; s++)
                {
                    float ang = (s / (float)sides) * Mathf.PI * 2f;
                    verts.Add(pts[i] + (right * Mathf.Cos(ang) + up * Mathf.Sin(ang)) * r);
                }
            }

            for (int i = 0; i < pts.Length - 1; i++)
            {
                int r0 = ringStart + i * sides;
                int r1 = ringStart + (i + 1) * sides;
                for (int s = 0; s < sides; s++)
                {
                    int sn = (s + 1) % sides;
                    tris.Add(r0 + s); tris.Add(r1 + s); tris.Add(r1 + sn);
                    tris.Add(r0 + s); tris.Add(r1 + sn); tris.Add(r0 + sn);
                }
            }

            if (capStart)
            {
                int centerIdx = verts.Count;
                verts.Add(pts[0]);
                for (int s = 0; s < sides; s++)
                {
                    int sn = (s + 1) % sides;
                    tris.Add(centerIdx); tris.Add(ringStart + s); tris.Add(ringStart + sn);
                }
            }
            int tipCenter = verts.Count;
            int lastRing = ringStart + (pts.Length - 1) * sides;
            verts.Add(pts[pts.Length - 1]);
            for (int s = 0; s < sides; s++)
            {
                int sn = (s + 1) % sides;
                tris.Add(tipCenter); tris.Add(lastRing + sn); tris.Add(lastRing + s);
            }
        }

        private static void AppendWingKnuckle(List<Vector3> verts, List<int> tris, Vector3 center, float radius)
        {
            // Khối bát diện khớp xương sắc cạnh
            int b = verts.Count;
            verts.Add(center + Vector3.up * radius);
            verts.Add(center + Vector3.down * radius);
            verts.Add(center + Vector3.right * radius);
            verts.Add(center + Vector3.left * radius);
            verts.Add(center + Vector3.forward * radius * 0.85f);
            verts.Add(center + Vector3.back * radius * 0.85f);

            int[] idx =
            {
                0, 4, 2,  0, 2, 5,  0, 5, 3,  0, 3, 4,
                1, 2, 4,  1, 5, 2,  1, 3, 5,  1, 4, 3
            };
            for (int i = 0; i < idx.Length; i++) tris.Add(b + idx[i]);
        }

        private static Mesh FinalizeWingMesh(string name, List<Vector3> verts, List<int> tris)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static GameObject CreateWingMeshChild(string name, Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        private void BuildDetailedCrimsonDragonWings(Transform upperBody, Material obsidianMat, Material membraneMat, Material lavaVeinMat, Material fireEdgeMat)
        {
            EnsureCrimsonWingMeshes();

            var wingsRoot = new GameObject("RedDragonWings3D").transform;
            wingsRoot.gameObject.hideFlags = HideFlags.DontSave;
            wingsRoot.SetParent(upperBody, false);
            wingsRoot.localPosition = new Vector3(0f, 0.44f, -0.22f);
            wingsRoot.localScale = Vector3.one * 1.18f;

            for (int side = -1; side <= 1; side += 2)
            {
                bool isRight = side > 0;
                var wPivot = new GameObject(isRight ? "RightRedWing" : "LeftRedWing").transform;
                wPivot.gameObject.hideFlags = HideFlags.DontSave;
                wPivot.SetParent(wingsRoot, false);
                wPivot.localPosition = new Vector3(side * 0.14f, 0f, 0f);
                wPivot.localRotation = Quaternion.Euler(6f, side * 28f, side * 2f);
                wPivot.localScale = new Vector3(1.02f, 1.04f, 0.98f);

                CreateWingMeshChild("ObsidianBoneFrame", wPivot, isRight ? _cachedCrimsonWingBoneR : _cachedCrimsonWingBoneL, obsidianMat);
                CreateWingMeshChild("CrimsonMembrane", wPivot, isRight ? _cachedCrimsonWingMembraneR : _cachedCrimsonWingMembraneL, membraneMat);
                CreateWingMeshChild("MoltenLavaVeins", wPivot, isRight ? _cachedCrimsonWingVeinsR : _cachedCrimsonWingVeinsL, lavaVeinMat);
                CreateWingMeshChild("FieryScallopRim", wPivot, isRight ? _cachedCrimsonWingRimR : _cachedCrimsonWingRimL, fireEdgeMat);

                // Tàn lửa bay quanh viền cánh ngoài & mũi lưỡi liềm dưới giống hào quang ảnh mẫu
                AttachCrimsonFlameVfx(wPivot, new Vector3(side * 0.88f, 0.34f, -0.16f), 0.16f, 6f, 0.08f);
                AttachCrimsonFlameVfx(wPivot, new Vector3(side * 0.56f, -0.58f, -0.13f), 0.14f, 5f, 0.07f);

                if (side < 0) _redWingLeftPivot = wPivot;
                else _redWingRightPivot = wPivot;
            }
        }

        private struct GearRarityMaterialSet
        {
            public Material BaseMat;
            public Material PrimaryMat;
            public Material TrimMat;
            public Material CoreMat;
            public Material AccentMat;
            public Material GemMat;
            public Color VfxColA;
            public Color VfxColB;
            public Color LightCol;
        }

        private GearRarityMaterialSet BuildRarityMaterialSet(Shader urpLit, GearRarity rarity, int styleVariant = 0, bool brightLower = false)
        {
            float emMul = brightLower ? 1.25f : 1.0f;
            bool v2 = styleVariant == 1;
            switch (rarity)
            {
                case GearRarity.Green:
                    if (v2)
                    {
                        // 🟢 Bản 2 — Lâm Phong Ẩn Sĩ: Rêu đậm huyền bí - giáp đen rừng - viền vàng cổ điển
                        return new GearRarityMaterialSet
                        {
                            BaseMat = MakeMat(urpLit, new Color(0.11f, 0.16f, 0.12f), new Color(0.03f, 0.08f, 0.04f), 0.50f, 0.68f, PbrSurfaceKind.ForgedMetal),
                            PrimaryMat = MakeMat(urpLit, new Color(0.10f, 0.42f, 0.18f), new Color(0.08f, 0.46f, 0.18f) * (0.55f * emMul), 0.42f, 0.72f, PbrSurfaceKind.ForgedMetal),
                            TrimMat = MakeMat(urpLit, new Color(0.92f, 0.76f, 0.28f), new Color(0.76f, 0.58f, 0.14f) * (0.50f * emMul), 0.90f, 0.88f, PbrSurfaceKind.ForgedMetal),
                            CoreMat = MakeMat(urpLit, new Color(0.34f, 1.0f, 0.48f), new Color(0.24f, 1.0f, 0.44f) * 2.3f, 0.15f, 0.94f, PbrSurfaceKind.ForgedMetal),
                            AccentMat = MakeMat(urpLit, new Color(0.14f, 0.48f, 0.22f), new Color(0.06f, 0.22f, 0.10f), 0.25f, 0.65f, PbrSurfaceKind.ForgedMetal),
                            GemMat = MakeMat(urpLit, new Color(0.28f, 0.96f, 0.46f), new Color(0.24f, 1.0f, 0.48f) * 2.2f, 0.30f, 0.95f, PbrSurfaceKind.ForgedMetal),
                            VfxColA = new Color(0.14f, 0.86f, 0.36f, 0.92f),
                            VfxColB = new Color(0.78f, 1.0f, 0.52f, 0.92f),
                            LightCol = new Color(0.24f, 0.92f, 0.42f)
                        };
                    }
                    // 🟢 Bản 1 — Thanh Trúc Bạch Bào: Đạo bào trắng tinh khôi - viền xanh lá trúc - vàng đồng
                    return new GearRarityMaterialSet
                    {
                        BaseMat = MakeMat(urpLit, new Color(0.94f, 0.97f, 0.93f), new Color(0.10f, 0.18f, 0.12f), 0.18f, 0.64f, PbrSurfaceKind.ForgedMetal),
                        PrimaryMat = MakeMat(urpLit, new Color(0.18f, 0.72f, 0.34f), new Color(0.16f, 0.74f, 0.36f) * (0.52f * emMul), 0.48f, 0.80f, PbrSurfaceKind.ForgedMetal),
                        TrimMat = MakeMat(urpLit, new Color(0.92f, 0.80f, 0.38f), new Color(0.76f, 0.62f, 0.20f) * (0.45f * emMul), 0.86f, 0.86f, PbrSurfaceKind.ForgedMetal),
                        CoreMat = MakeMat(urpLit, new Color(0.36f, 1.0f, 0.58f), new Color(0.28f, 1.0f, 0.52f) * 2.2f, 0.15f, 0.94f, PbrSurfaceKind.ForgedMetal),
                        AccentMat = MakeMat(urpLit, new Color(0.96f, 0.99f, 0.96f), new Color(0.20f, 0.34f, 0.24f), 0.18f, 0.76f, PbrSurfaceKind.ForgedMetal),
                        GemMat = MakeMat(urpLit, new Color(0.22f, 0.96f, 0.48f), new Color(0.24f, 1.0f, 0.52f) * 2.1f, 0.30f, 0.95f, PbrSurfaceKind.ForgedMetal),
                        VfxColA = new Color(0.20f, 0.94f, 0.46f, 0.92f),
                        VfxColB = new Color(0.84f, 1.0f, 0.88f, 0.92f),
                        LightCol = new Color(0.30f, 0.96f, 0.50f)
                    };

                case GearRarity.Blue:
                    if (v2)
                    {
                        // 🔵 Bản 2 — Hàn Băng Lĩnh Chủ: Áo choàng xanh navy đậm - cổ lông tuyết trắng dày - băng tinh thể
                        return new GearRarityMaterialSet
                        {
                            BaseMat = MakeMat(urpLit, new Color(0.08f, 0.16f, 0.36f), new Color(0.05f, 0.14f, 0.34f), 0.68f, 0.78f, PbrSurfaceKind.ForgedMetal),
                            PrimaryMat = MakeMat(urpLit, new Color(0.12f, 0.38f, 0.84f), new Color(0.16f, 0.50f, 0.98f) * (0.72f * emMul), 0.64f, 0.86f, PbrSurfaceKind.ForgedMetal),
                            TrimMat = MakeMat(urpLit, new Color(0.92f, 0.97f, 1.0f), new Color(0.62f, 0.88f, 1.0f) * (0.68f * emMul), 0.82f, 0.90f, PbrSurfaceKind.ForgedMetal),
                            CoreMat = MakeMat(urpLit, new Color(0.42f, 0.92f, 1.0f), new Color(0.30f, 0.88f, 1.0f) * 2.9f, 0.15f, 0.96f, PbrSurfaceKind.ForgedMetal),
                            AccentMat = MakeMat(urpLit, new Color(0.96f, 0.99f, 1.0f), new Color(0.55f, 0.78f, 0.98f) * 0.42f, 0.12f, 0.55f, PbrSurfaceKind.ForgedMetal),
                            GemMat = MakeMat(urpLit, new Color(0.28f, 0.84f, 1.0f), new Color(0.30f, 0.88f, 1.0f) * 2.6f, 0.35f, 0.96f, PbrSurfaceKind.ForgedMetal),
                            VfxColA = new Color(0.16f, 0.64f, 1.0f, 0.94f),
                            VfxColB = new Color(0.84f, 0.98f, 1.0f, 0.94f),
                            LightCol = new Color(0.28f, 0.76f, 1.0f)
                        };
                    }
                    // 🔵 Bản 1 — Tuyết Nguyệt Tiên Y: Áo trắng tuyết thanh thoát - viền băng lam tươi - bạc sáng
                    return new GearRarityMaterialSet
                    {
                        BaseMat = MakeMat(urpLit, new Color(0.93f, 0.97f, 1.0f), new Color(0.12f, 0.24f, 0.38f), 0.20f, 0.72f, PbrSurfaceKind.ForgedMetal),
                        PrimaryMat = MakeMat(urpLit, new Color(0.20f, 0.60f, 0.98f), new Color(0.20f, 0.66f, 1.0f) * (0.68f * emMul), 0.62f, 0.88f, PbrSurfaceKind.ForgedMetal),
                        TrimMat = MakeMat(urpLit, new Color(0.84f, 0.95f, 1.0f), new Color(0.55f, 0.86f, 1.0f) * (0.65f * emMul), 0.92f, 0.92f, PbrSurfaceKind.ForgedMetal),
                        CoreMat = MakeMat(urpLit, new Color(0.46f, 0.94f, 1.0f), new Color(0.34f, 0.90f, 1.0f) * 2.7f, 0.15f, 0.96f, PbrSurfaceKind.ForgedMetal),
                        AccentMat = MakeMat(urpLit, new Color(0.95f, 0.99f, 1.0f), new Color(0.36f, 0.72f, 1.0f) * 0.50f, 0.24f, 0.90f, PbrSurfaceKind.ForgedMetal),
                        GemMat = MakeMat(urpLit, new Color(0.30f, 0.84f, 1.0f), new Color(0.32f, 0.88f, 1.0f) * 2.5f, 0.35f, 0.96f, PbrSurfaceKind.ForgedMetal),
                        VfxColA = new Color(0.22f, 0.72f, 1.0f, 0.94f),
                        VfxColB = new Color(0.86f, 0.98f, 1.0f, 0.94f),
                        LightCol = new Color(0.34f, 0.82f, 1.0f)
                    };

                case GearRarity.Purple:
                    if (v2)
                    {
                        // 🟣 Bản 2 — Tử Nguyệt Tiên Bào: Áo trắng ngọc phối tím lavender thanh thoát
                        return new GearRarityMaterialSet
                        {
                            BaseMat = MakeMat(urpLit, new Color(0.94f, 0.91f, 0.99f), new Color(0.22f, 0.14f, 0.34f), 0.22f, 0.72f, PbrSurfaceKind.ForgedMetal),
                            PrimaryMat = MakeMat(urpLit, new Color(0.64f, 0.34f, 0.96f), new Color(0.70f, 0.36f, 1.0f) * (0.76f * emMul), 0.58f, 0.88f, PbrSurfaceKind.ForgedMetal),
                            TrimMat = MakeMat(urpLit, new Color(0.92f, 0.86f, 1.0f), new Color(0.74f, 0.52f, 1.0f) * (0.68f * emMul), 0.88f, 0.90f, PbrSurfaceKind.ForgedMetal),
                            CoreMat = MakeMat(urpLit, new Color(0.90f, 0.54f, 1.0f), new Color(0.86f, 0.42f, 1.0f) * 3.0f, 0.15f, 0.96f, PbrSurfaceKind.ForgedMetal),
                            AccentMat = MakeMat(urpLit, new Color(0.98f, 0.95f, 1.0f), new Color(0.60f, 0.32f, 0.92f) * 0.48f, 0.22f, 0.86f, PbrSurfaceKind.ForgedMetal),
                            GemMat = MakeMat(urpLit, new Color(0.92f, 0.38f, 1.0f), new Color(0.90f, 0.34f, 1.0f) * 2.7f, 0.35f, 0.96f, PbrSurfaceKind.ForgedMetal),
                            VfxColA = new Color(0.74f, 0.32f, 1.0f, 0.95f),
                            VfxColB = new Color(0.98f, 0.86f, 1.0f, 0.95f),
                            LightCol = new Color(0.80f, 0.44f, 1.0f)
                        };
                    }
                    // 🟣 Bản 1 — Tử Kim Hoàng Bào: Tím hoàng gia đậm - nền đen tím - viền vàng kim quyền quý
                    return new GearRarityMaterialSet
                    {
                        BaseMat = MakeMat(urpLit, new Color(0.14f, 0.09f, 0.22f), new Color(0.16f, 0.06f, 0.28f), 0.84f, 0.84f, PbrSurfaceKind.ForgedMetal),
                        PrimaryMat = MakeMat(urpLit, new Color(0.46f, 0.14f, 0.82f), new Color(0.58f, 0.18f, 0.98f) * (0.78f * emMul), 0.66f, 0.88f, PbrSurfaceKind.ForgedMetal),
                        TrimMat = MakeMat(urpLit, new Color(0.96f, 0.80f, 0.28f), new Color(0.86f, 0.64f, 0.18f) * (0.68f * emMul), 0.94f, 0.90f, PbrSurfaceKind.ForgedMetal),
                        CoreMat = MakeMat(urpLit, new Color(0.86f, 0.44f, 1.0f), new Color(0.82f, 0.34f, 1.0f) * 3.0f, 0.15f, 0.96f, PbrSurfaceKind.ForgedMetal),
                        AccentMat = MakeMat(urpLit, new Color(0.94f, 0.88f, 1.0f), new Color(0.54f, 0.24f, 0.88f) * 0.45f, 0.22f, 0.86f, PbrSurfaceKind.ForgedMetal),
                        GemMat = MakeMat(urpLit, new Color(0.90f, 0.28f, 1.0f), new Color(0.88f, 0.26f, 1.0f) * 2.7f, 0.35f, 0.96f, PbrSurfaceKind.ForgedMetal),
                        VfxColA = new Color(0.66f, 0.18f, 1.0f, 0.95f),
                        VfxColB = new Color(0.96f, 0.72f, 1.0f, 0.95f),
                        LightCol = new Color(0.74f, 0.32f, 1.0f)
                    };

                case GearRarity.Orange:
                    if (v2)
                    {
                        // 🟠 Bản 2 — Bạch Kim Thánh Y: Áo trắng thánh khiết phối giáp vai vàng rực sáng + cánh vàng trắng
                        return new GearRarityMaterialSet
                        {
                            BaseMat = MakeMat(urpLit, new Color(0.98f, 0.96f, 0.90f), new Color(0.32f, 0.24f, 0.08f), 0.26f, 0.78f, PbrSurfaceKind.ForgedMetal),
                            PrimaryMat = MakeMat(urpLit, new Color(1.0f, 0.74f, 0.18f), new Color(1.0f, 0.72f, 0.14f) * (0.90f * emMul), 0.86f, 0.92f, PbrSurfaceKind.ForgedMetal),
                            TrimMat = MakeMat(urpLit, new Color(1.0f, 0.90f, 0.34f), new Color(1.0f, 0.82f, 0.20f) * (0.88f * emMul), 0.96f, 0.94f, PbrSurfaceKind.ForgedMetal),
                            CoreMat = MakeMat(urpLit, new Color(1.0f, 0.86f, 0.26f), new Color(1.0f, 0.78f, 0.18f) * 3.2f, 0.15f, 0.96f, PbrSurfaceKind.ForgedMetal),
                            AccentMat = MakeMat(urpLit, new Color(1.0f, 0.98f, 0.90f), new Color(1.0f, 0.82f, 0.34f) * 0.70f, 0.28f, 0.92f, PbrSurfaceKind.ForgedMetal),
                            GemMat = MakeMat(urpLit, new Color(1.0f, 0.68f, 0.12f), new Color(1.0f, 0.72f, 0.14f) * 2.8f, 0.35f, 0.96f, PbrSurfaceKind.ForgedMetal),
                            VfxColA = new Color(1.0f, 0.68f, 0.12f, 0.96f),
                            VfxColB = new Color(1.0f, 0.98f, 0.68f, 0.96f),
                            LightCol = new Color(1.0f, 0.78f, 0.24f)
                        };
                    }
                    // 🟠 Bản 1 — Xích Kim Chiến Bào: Đỏ son rực phối giáp vàng kim chói lọi + nền đen than
                    return new GearRarityMaterialSet
                    {
                        BaseMat = MakeMat(urpLit, new Color(0.16f, 0.11f, 0.09f), new Color(0.24f, 0.10f, 0.03f), 0.86f, 0.84f, PbrSurfaceKind.ForgedMetal),
                        PrimaryMat = MakeMat(urpLit, new Color(0.90f, 0.28f, 0.08f), new Color(1.0f, 0.44f, 0.08f) * (0.88f * emMul), 0.74f, 0.90f, PbrSurfaceKind.ForgedMetal),
                        TrimMat = MakeMat(urpLit, new Color(1.0f, 0.86f, 0.24f), new Color(1.0f, 0.78f, 0.16f) * (0.88f * emMul), 0.96f, 0.94f, PbrSurfaceKind.ForgedMetal),
                        CoreMat = MakeMat(urpLit, new Color(1.0f, 0.80f, 0.18f), new Color(1.0f, 0.72f, 0.12f) * 3.2f, 0.15f, 0.96f, PbrSurfaceKind.ForgedMetal),
                        AccentMat = MakeMat(urpLit, new Color(1.0f, 0.94f, 0.78f), new Color(1.0f, 0.76f, 0.24f) * 0.62f, 0.26f, 0.90f, PbrSurfaceKind.ForgedMetal),
                        GemMat = MakeMat(urpLit, new Color(1.0f, 0.62f, 0.08f), new Color(1.0f, 0.66f, 0.10f) * 2.8f, 0.35f, 0.96f, PbrSurfaceKind.ForgedMetal),
                        VfxColA = new Color(1.0f, 0.48f, 0.06f, 0.96f),
                        VfxColB = new Color(1.0f, 0.92f, 0.36f, 0.96f),
                        LightCol = new Color(1.0f, 0.64f, 0.14f)
                    };

                default:
                    if (v2)
                    {
                        // 🔴 Bản 2 — Bạch Huyết Long Bào: Áo choàng trắng tinh phối giáp đỏ thẫm & đen tuyền sang trọng
                        return new GearRarityMaterialSet
                        {
                            BaseMat = MakeMat(urpLit, new Color(0.96f, 0.93f, 0.94f), new Color(0.24f, 0.06f, 0.08f), 0.24f, 0.76f, PbrSurfaceKind.ForgedMetal),
                            PrimaryMat = MakeMat(urpLit, new Color(0.84f, 0.08f, 0.14f), new Color(0.96f, 0.14f, 0.14f) * (0.86f * emMul), 0.66f, 0.88f, PbrSurfaceKind.ForgedMetal),
                            TrimMat = MakeMat(urpLit, new Color(0.14f, 0.12f, 0.16f), new Color(0.45f, 0.08f, 0.10f) * (0.72f * emMul), 0.90f, 0.90f, PbrSurfaceKind.ForgedMetal),
                            CoreMat = MakeMat(urpLit, new Color(1.0f, 0.24f, 0.18f), new Color(1.0f, 0.26f, 0.14f) * 3.1f, 0.15f, 0.95f, PbrSurfaceKind.ForgedMetal),
                            AccentMat = MakeMat(urpLit, new Color(0.98f, 0.95f, 0.95f), new Color(0.48f, 0.12f, 0.14f), 0.20f, 0.82f, PbrSurfaceKind.ForgedMetal),
                            GemMat = MakeMat(urpLit, new Color(1.0f, 0.10f, 0.22f), new Color(1.0f, 0.14f, 0.26f) * 2.7f, 0.35f, 0.96f, PbrSurfaceKind.ForgedMetal),
                            VfxColA = new Color(1.0f, 0.16f, 0.18f, 0.96f),
                            VfxColB = new Color(1.0f, 0.86f, 0.84f, 0.96f),
                            LightCol = new Color(1.0f, 0.24f, 0.20f)
                        };
                    }
                    // 🔴 Bản 1 — Hắc Diệm Ma Giáp: Giáp đen tuyền gân lửa đỏ rực + sừng lửa đỏ
                    return new GearRarityMaterialSet
                    {
                        BaseMat = MakeMat(urpLit, new Color(0.11f, 0.10f, 0.14f), new Color(0.12f, 0.03f, 0.04f), 0.90f, 0.84f, PbrSurfaceKind.ForgedMetal),
                        PrimaryMat = MakeMat(urpLit, brightLower ? new Color(0.88f, 0.09f, 0.11f) : new Color(0.76f, 0.06f, 0.10f), new Color(0.95f, 0.14f, 0.09f) * (0.80f * emMul), 0.64f, 0.86f, PbrSurfaceKind.ForgedMetal),
                        TrimMat = MakeMat(urpLit, new Color(0.98f, 0.78f, 0.22f), new Color(0.95f, 0.65f, 0.12f) * (0.68f * emMul), 0.94f, 0.90f, PbrSurfaceKind.ForgedMetal),
                        CoreMat = MakeMat(urpLit, new Color(1.0f, 0.44f, 0.08f), new Color(1.0f, 0.48f, 0.06f) * 3.1f, 0.15f, 0.95f, PbrSurfaceKind.ForgedMetal),
                        AccentMat = MakeMat(urpLit, new Color(0.96f, 0.92f, 0.80f), new Color(0.32f, 0.28f, 0.20f), 0.16f, 0.74f, PbrSurfaceKind.ForgedMetal),
                        GemMat = MakeMat(urpLit, new Color(1.0f, 0.08f, 0.24f), new Color(1.0f, 0.12f, 0.30f) * 2.6f, 0.35f, 0.96f, PbrSurfaceKind.ForgedMetal),
                        VfxColA = new Color(1.0f, 0.22f, 0.04f, 0.96f),
                        VfxColB = new Color(1.0f, 0.88f, 0.18f, 0.96f),
                        LightCol = new Color(1.0f, 0.32f, 0.08f)
                    };
            }
        }

        private void GetVoxelOutfitPalette(Shader urpLit, GearRarity rarity, out VoxelOutfitTheme theme,
            out Material mainMat, out Material secMat, out Material trimMat, out Material beltMat, out Material glowMat,
            out Material pantsMat, out Material bootMat, out Material soleMat)
        {
            // Bảng chất liệu PBR rõ nét cả ngày lẫn đêm:
            // - Vải/da lì tự nhiên (smoothness 0.18..0.28) nhưng có ambient self-fill nhẹ (albedo * 0.30f) để ban đêm KHÔNG bị chìm thành cục đen!
            // - Độ tương phản rõ rệt giữa thân áo, viền lót, đai lưng, quần và giáp kim loại rèn.
            soleMat = MakeMat(urpLit, new Color(0.18f, 0.17f, 0.20f), new Color(0.05f, 0.05f, 0.06f), 0.10f, 0.26f, PbrSurfaceKind.Auto);
            switch (rarity)
            {
                case GearRarity.Green:
                    // 🟢 Thanh Ngọc Phong Vệ: Vải lanh ngà sáng + Vạt xanh rêu rõ nét + Đai thừng nâu ấm + Quần xanh rừng
                    theme = VoxelOutfitTheme.JadeWind;
                    mainMat = MakeMat(urpLit, new Color(0.90f, 0.85f, 0.74f), new Color(0.28f, 0.26f, 0.22f), 0.0f, 0.18f, PbrSurfaceKind.Auto);
                    secMat = MakeMat(urpLit, new Color(0.34f, 0.54f, 0.30f), new Color(0.11f, 0.20f, 0.10f), 0.0f, 0.20f, PbrSurfaceKind.Auto);
                    trimMat = MakeMat(urpLit, new Color(0.62f, 0.46f, 0.24f), new Color(0.18f, 0.13f, 0.06f), 0.18f, 0.36f, PbrSurfaceKind.Auto);
                    beltMat = MakeMat(urpLit, new Color(0.64f, 0.46f, 0.26f), new Color(0.18f, 0.12f, 0.06f), 0.0f, 0.18f, PbrSurfaceKind.Auto);
                    glowMat = MakeMat(urpLit, new Color(0.42f, 0.88f, 0.54f), new Color(0.24f, 0.60f, 0.34f), 0.15f, 0.78f, PbrSurfaceKind.Auto);
                    pantsMat = MakeMat(urpLit, new Color(0.24f, 0.40f, 0.26f), new Color(0.08f, 0.14f, 0.09f), 0.0f, 0.20f, PbrSurfaceKind.Auto);
                    bootMat = MakeMat(urpLit, new Color(0.48f, 0.35f, 0.22f), new Color(0.14f, 0.10f, 0.06f), 0.06f, 0.28f, PbrSurfaceKind.Auto);
                    break;

                case GearRarity.Blue:
                    // 🔵 Băng Tinh Kiếm Sĩ: Áo dạ xanh-xám sáng rõ + Cầu vai thép bạc rèn sáng nổi + Ngọc băng cyan
                    theme = VoxelOutfitTheme.GlacierAstral;
                    mainMat = MakeMat(urpLit, new Color(0.36f, 0.46f, 0.60f), new Color(0.12f, 0.16f, 0.22f), 0.06f, 0.24f, PbrSurfaceKind.Auto);
                    secMat = MakeMat(urpLit, new Color(0.24f, 0.32f, 0.46f), new Color(0.08f, 0.11f, 0.17f), 0.06f, 0.26f, PbrSurfaceKind.Auto);
                    trimMat = MakeMat(urpLit, new Color(0.76f, 0.84f, 0.92f), new Color(0.26f, 0.32f, 0.38f), 0.74f, 0.62f, PbrSurfaceKind.ForgedMetal);
                    beltMat = MakeMat(urpLit, new Color(0.32f, 0.30f, 0.34f), new Color(0.10f, 0.09f, 0.11f), 0.10f, 0.28f, PbrSurfaceKind.Auto);
                    glowMat = MakeMat(urpLit, new Color(0.46f, 0.92f, 1.0f), new Color(0.32f, 0.82f, 0.94f) * 1.8f, 0.20f, 0.90f, PbrSurfaceKind.ForgedMetal);
                    pantsMat = MakeMat(urpLit, new Color(0.24f, 0.32f, 0.46f), new Color(0.08f, 0.11f, 0.16f), 0.0f, 0.22f, PbrSurfaceKind.Auto);
                    bootMat = MakeMat(urpLit, new Color(0.34f, 0.34f, 0.38f), new Color(0.11f, 0.11f, 0.13f), 0.12f, 0.32f, PbrSurfaceKind.Auto);
                    break;

                case GearRarity.Purple:
                    // 🟣 Tinh Vân U Ảnh: Áo choàng chàm-xanh tím sáng rõ + Viền lót tím mận nổi bật + Đồng cổ sáng + Giáp chân thép
                    theme = VoxelOutfitTheme.StarlightPhantom;
                    mainMat = MakeMat(urpLit, new Color(0.34f, 0.31f, 0.46f), new Color(0.13f, 0.11f, 0.19f), 0.06f, 0.22f, PbrSurfaceKind.Auto);
                    secMat = MakeMat(urpLit, new Color(0.64f, 0.38f, 0.60f), new Color(0.24f, 0.13f, 0.24f), 0.06f, 0.24f, PbrSurfaceKind.Auto);
                    trimMat = MakeMat(urpLit, new Color(0.84f, 0.70f, 0.36f), new Color(0.30f, 0.24f, 0.10f), 0.74f, 0.60f, PbrSurfaceKind.ForgedMetal);
                    beltMat = MakeMat(urpLit, new Color(0.26f, 0.22f, 0.34f), new Color(0.09f, 0.07f, 0.13f), 0.08f, 0.26f, PbrSurfaceKind.Auto);
                    glowMat = MakeMat(urpLit, new Color(0.90f, 0.72f, 0.98f), new Color(0.72f, 0.48f, 0.88f) * 1.6f, 0.15f, 0.86f, PbrSurfaceKind.Auto);
                    pantsMat = MakeMat(urpLit, new Color(0.26f, 0.22f, 0.38f), new Color(0.10f, 0.08f, 0.15f), 0.0f, 0.22f, PbrSurfaceKind.Auto);
                    bootMat = MakeMat(urpLit, new Color(0.44f, 0.48f, 0.56f), new Color(0.15f, 0.17f, 0.21f), 0.66f, 0.56f, PbrSurfaceKind.ForgedMetal);
                    break;

                case GearRarity.Orange:
                    // 🟠 Thái Dương Phượng Hoàng: Vàng đất-đồng ấm sáng rõ + Áo trong đỏ gạch nổi + Cầu vai lông đồng + Quần kem lanh
                    theme = VoxelOutfitTheme.SolarPhoenix;
                    mainMat = MakeMat(urpLit, new Color(0.82f, 0.58f, 0.22f), new Color(0.28f, 0.19f, 0.06f), 0.20f, 0.36f, PbrSurfaceKind.Auto);
                    secMat = MakeMat(urpLit, new Color(0.70f, 0.28f, 0.16f), new Color(0.24f, 0.09f, 0.04f), 0.0f, 0.22f, PbrSurfaceKind.Auto);
                    trimMat = MakeMat(urpLit, new Color(0.84f, 0.68f, 0.34f), new Color(0.30f, 0.23f, 0.09f), 0.74f, 0.58f, PbrSurfaceKind.ForgedMetal);
                    beltMat = MakeMat(urpLit, new Color(0.88f, 0.82f, 0.68f), new Color(0.28f, 0.25f, 0.20f), 0.0f, 0.20f, PbrSurfaceKind.Auto);
                    glowMat = MakeMat(urpLit, new Color(1.0f, 0.80f, 0.32f), new Color(0.85f, 0.58f, 0.14f) * 1.4f, 0.30f, 0.86f, PbrSurfaceKind.ForgedMetal);
                    pantsMat = MakeMat(urpLit, new Color(0.88f, 0.82f, 0.68f), new Color(0.28f, 0.25f, 0.20f), 0.0f, 0.20f, PbrSurfaceKind.Auto);
                    bootMat = MakeMat(urpLit, new Color(0.50f, 0.36f, 0.22f), new Color(0.16f, 0.11f, 0.06f), 0.08f, 0.30f, PbrSurfaceKind.Auto);
                    break;

                default:
                    // 🔴 Anh Đào Tu La Tướng: Sắt đen ánh thép rõ khối + Sơn mài đỏ đô nổi + Trăng lưỡi liềm đồng sáng + Chỉ đỏ rực
                    theme = VoxelOutfitTheme.SakuraShogun;
                    mainMat = MakeMat(urpLit, new Color(0.34f, 0.34f, 0.38f), new Color(0.12f, 0.12f, 0.15f), 0.72f, 0.56f, PbrSurfaceKind.ForgedMetal);
                    secMat = MakeMat(urpLit, new Color(0.68f, 0.18f, 0.22f), new Color(0.26f, 0.06f, 0.08f), 0.26f, 0.42f, PbrSurfaceKind.Auto);
                    trimMat = MakeMat(urpLit, new Color(0.90f, 0.76f, 0.36f), new Color(0.34f, 0.27f, 0.10f), 0.80f, 0.62f, PbrSurfaceKind.ForgedMetal);
                    beltMat = MakeMat(urpLit, new Color(0.70f, 0.18f, 0.22f), new Color(0.26f, 0.06f, 0.08f), 0.04f, 0.24f, PbrSurfaceKind.Auto);
                    glowMat = MakeMat(urpLit, new Color(1.0f, 0.22f, 0.26f), new Color(1.0f, 0.18f, 0.22f) * 2.4f, 0.20f, 0.90f, PbrSurfaceKind.ForgedMetal);
                    pantsMat = MakeMat(urpLit, new Color(0.44f, 0.16f, 0.18f), new Color(0.16f, 0.05f, 0.06f), 0.0f, 0.22f, PbrSurfaceKind.Auto);
                    bootMat = MakeMat(urpLit, new Color(0.36f, 0.36f, 0.40f), new Color(0.13f, 0.13f, 0.16f), 0.70f, 0.56f, PbrSurfaceKind.ForgedMetal);
                    break;
            }
        }

        private void BuildEquippedRedGearVisuals(Shader urpLit, HeroClass heroClass)
        {
            _redOrbRingH = null;
            _redOrbRingV = null;
            _redWingLeftPivot = null;
            _redWingRightPivot = null;

            // 0. Áo / Giáp 3D: styleVariant == 1 -> 5 Bộ Trang Phục Voxel Mới (chuẩn Preview); styleVariant == 0 -> Bộ Giáp Rồng Đỏ gốc!
            var eqArmor = RedLootInventory.GetEquippedArmor();
            if (eqArmor != null && _upperBodyPivot != null)
            {
                if (eqArmor.styleVariant == 1)
                {
                    GetVoxelOutfitPalette(urpLit, eqArmor.rarity, out var theme, out var mainM, out var secM, out var trimM, out var beltM, out var glowM, out _, out _, out _);
                    VoxelHeroOutfitMeshBuilder.BuildVoxelOutfitArmor(
                        _upperBodyPivot, _leftArmPivot, _rightArmPivot, _headPivot,
                        theme, mainM, secM, trimM, beltM, glowM);
                }
                else
                {
                    var am = BuildRarityMaterialSet(urpLit, eqArmor.rarity, 0);
                    CrimsonDragonGearMeshBuilder.BuildCrimsonDragonArmor(
                        _upperBodyPivot, _leftArmPivot, _rightArmPivot,
                        am.PrimaryMat, am.TrimMat, am.BaseMat, am.CoreMat, am.AccentMat);
                    AttachCrimsonFlameVfx(_upperBodyPivot, new Vector3(0f, 0.46f, 0.24f), 0.10f, 6f, 0.07f, am.VfxColA, am.VfxColB);
                }
            }

            // 0a. Quần 3D
            var eqPants = RedLootInventory.GetEquippedPants();
            if (eqPants != null)
            {
                if (eqPants.styleVariant == 1)
                {
                    GetVoxelOutfitPalette(urpLit, eqPants.rarity, out _, out _, out var secM, out var trimM, out _, out _, out var pantsM, out _, out _);
                    Material kneeM = eqPants.rarity == GearRarity.Red ? secM : trimM;
                    VoxelHeroOutfitMeshBuilder.BuildVoxelOutfitPants(_leftLegPivot, _rightLegPivot, pantsM, kneeM, kneeM);
                }
                else
                {
                    var pm = BuildRarityMaterialSet(urpLit, eqPants.rarity, 0, true);
                    CrimsonDragonGearMeshBuilder.BuildCrimsonDragonPants(
                        _leftLegPivot, _rightLegPivot,
                        pm.PrimaryMat, pm.TrimMat, pm.BaseMat, pm.CoreMat);
                }
            }

            // 0b. Giày 3D (đế chạm khít mặt đất y = 0.00f!)
            var eqBoots = RedLootInventory.GetEquippedBoots();
            if (eqBoots != null)
            {
                if (eqBoots.styleVariant == 1)
                {
                    GetVoxelOutfitPalette(urpLit, eqBoots.rarity, out _, out _, out var secM, out var trimM, out _, out _, out _, out var bootM, out var soleM);
                    Material bootTrim = eqBoots.rarity == GearRarity.Red ? secM : trimM;
                    VoxelHeroOutfitMeshBuilder.BuildVoxelOutfitBoots(_leftLegPivot, _rightLegPivot, bootM, bootTrim, soleM);
                }
                else
                {
                    var bm = BuildRarityMaterialSet(urpLit, eqBoots.rarity, 0, true);
                    CrimsonDragonGearMeshBuilder.BuildCrimsonDragonBoots(
                        _leftLegPivot, _rightLegPivot,
                        bm.PrimaryMat, bm.TrimMat, bm.BaseMat, bm.CoreMat);
                }
            }

            // 1. Cánh (đổi màu màng cánh, gân năng lượng & viền theo bậc phẩm chất đang mặc)
            var eqWings = RedLootInventory.GetEquippedWings();
            if (eqWings != null && _upperBodyPivot != null)
            {
                var wm = BuildRarityMaterialSet(urpLit, eqWings.rarity, eqWings.styleVariant, true);
                BuildDetailedCrimsonDragonWings(_upperBodyPivot, wm.BaseMat, wm.PrimaryMat, wm.CoreMat, wm.GemMat);
            }

            // 2. Vũ khí 3 hệ (đổi toàn bộ chất liệu, VFX và ánh sáng theo bậc phẩm chất & biến thể!)
            var eqWeapon = RedLootInventory.GetEquippedWeaponForClass(heroClass);
            if (eqWeapon == null) return;
            var wepMat = BuildRarityMaterialSet(urpLit, eqWeapon.rarity, eqWeapon.styleVariant);

            // 2A. Quyền Giáp (Hệ Tu La)
            if (heroClass == HeroClass.TuLa && eqWeapon.kind == RedItemKind.CrimsonDragonGauntlets)
            {
                CrimsonDragonGearMeshBuilder.BuildCrimsonDragonGauntlets(
                    _leftArmPivot, _rightArmPivot,
                    wepMat.BaseMat, wepMat.PrimaryMat, wepMat.TrimMat, wepMat.CoreMat, wepMat.GemMat);

                if (_leftArmPivot != null)
                {
                    AttachCrimsonFlameVfx(_leftArmPivot, new Vector3(-0.10f, -0.34f, 0.02f), 0.11f, 8f, 0.08f, wepMat.VfxColA, wepMat.VfxColB);
                    AttachCrimsonFlameVfx(_leftArmPivot, new Vector3(-0.04f, -0.78f, 0.06f), 0.10f, 9f, 0.08f, wepMat.VfxColA, wepMat.VfxColB);
                }
                if (_rightArmPivot != null)
                {
                    AttachCrimsonFlameVfx(_rightArmPivot, new Vector3(0.10f, -0.34f, 0.02f), 0.11f, 8f, 0.08f, wepMat.VfxColA, wepMat.VfxColB);
                    AttachCrimsonFlameVfx(_rightArmPivot, new Vector3(0.04f, -0.78f, 0.06f), 0.10f, 9f, 0.08f, wepMat.VfxColA, wepMat.VfxColB);

                    var fistLightObj = new GameObject("CrimsonGauntletLight");
                    fistLightObj.hideFlags = HideFlags.DontSave;
                    fistLightObj.transform.SetParent(_rightArmPivot, false);
                    fistLightObj.transform.localPosition = new Vector3(0f, -0.56f, 0.12f);
                    var fl = fistLightObj.AddComponent<Light>();
                    fl.type = LightType.Point;
                    fl.color = wepMat.LightCol;
                    fl.range = 4.2f;
                    fl.intensity = 2.2f;
                    fl.shadows = LightShadows.None;
                }
            }

            // 2B. Pháp Trượng 3D (Hệ Long Tộc)
            if (heroClass == HeroClass.LongToc && eqWeapon.kind == RedItemKind.CrimsonDragonOrb && _rightArmPivot != null)
            {
                var staffRoot = new GameObject("CrimsonDragonStaff3D").transform;
                staffRoot.SetParent(_rightArmPivot, false);
                staffRoot.localPosition = new Vector3(0f, -0.58f, 0.12f);
                staffRoot.localRotation = Quaternion.Euler(74f, 0f, -6f);

                MakePart("StaffShaft", staffRoot, new Vector3(0f, 0.14f, 0f), new Vector3(0.072f, 1.72f, 0.072f), wepMat.BaseMat);
                MakePart("StaffPommelGold", staffRoot, new Vector3(0f, -0.76f, 0f), new Vector3(0.115f, 0.22f, 0.115f), wepMat.TrimMat);
                MakePart("StaffPommelGem", staffRoot, new Vector3(0f, -0.88f, 0f), new Vector3(0.08f, 0.12f, 0.08f), wepMat.PrimaryMat);
                MakePart("StaffCollarGold", staffRoot, new Vector3(0f, 0.98f, 0f), new Vector3(0.145f, 0.24f, 0.145f), wepMat.TrimMat);
                MakePart("StaffCollarGem", staffRoot, new Vector3(0f, 1.00f, 0.075f), new Vector3(0.06f, 0.09f, 0.04f), wepMat.PrimaryMat);

                var headPivot = new GameObject("DragonStaffHead").transform;
                headPivot.SetParent(staffRoot, false);
                headPivot.localPosition = new Vector3(0f, 1.24f, 0.02f);

                MakePart("DragonSkull", headPivot, new Vector3(0f, 0.08f, -0.04f), new Vector3(0.28f, 0.26f, 0.30f), wepMat.BaseMat);
                var upperJaw = MakePart("UpperJaw", headPivot, new Vector3(0f, 0.14f, 0.16f), new Vector3(0.22f, 0.11f, 0.28f), wepMat.BaseMat);
                upperJaw.transform.localRotation = Quaternion.Euler(-16f, 0f, 0f);
                var lowerJaw = MakePart("LowerJaw", headPivot, new Vector3(0f, -0.10f, 0.14f), new Vector3(0.20f, 0.09f, 0.25f), wepMat.BaseMat);
                lowerJaw.transform.localRotation = Quaternion.Euler(22f, 0f, 0f);

                var shL = MakePart("StaffHornL", headPivot, new Vector3(-0.14f, 0.22f, -0.16f), new Vector3(0.065f, 0.28f, 0.065f), wepMat.TrimMat);
                shL.transform.localRotation = Quaternion.Euler(-48f, 0f, 22f);
                var shR = MakePart("StaffHornR", headPivot, new Vector3(0.14f, 0.22f, -0.16f), new Vector3(0.065f, 0.28f, 0.065f), wepMat.TrimMat);
                shR.transform.localRotation = Quaternion.Euler(-48f, 0f, -22f);
                var shL2 = MakePart("StaffHornSubL", headPivot, new Vector3(-0.16f, 0.06f, -0.15f), new Vector3(0.05f, 0.18f, 0.05f), wepMat.TrimMat);
                shL2.transform.localRotation = Quaternion.Euler(-65f, 0f, 36f);
                var shR2 = MakePart("StaffHornSubR", headPivot, new Vector3(0.16f, 0.06f, -0.15f), new Vector3(0.05f, 0.18f, 0.05f), wepMat.TrimMat);
                shR2.transform.localRotation = Quaternion.Euler(-65f, 0f, -36f);

                MakePart("StaffEyeL", headPivot, new Vector3(-0.12f, 0.14f, 0.08f), new Vector3(0.05f, 0.04f, 0.06f), wepMat.CoreMat);
                MakePart("StaffEyeR", headPivot, new Vector3(0.12f, 0.14f, 0.08f), new Vector3(0.05f, 0.04f, 0.06f), wepMat.CoreMat);

                var orbGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(orbGo.GetComponent<Collider>());
                orbGo.name = "DragonStaffFlameCore";
                orbGo.transform.SetParent(headPivot, false);
                orbGo.transform.localPosition = new Vector3(0f, 0.02f, 0.17f);
                orbGo.transform.localScale = Vector3.one * 0.20f;
                orbGo.GetComponent<Renderer>().sharedMaterial = wepMat.CoreMat;

                _redOrbRingH = MakePart("StaffCoreRing", headPivot, new Vector3(0f, 0.02f, 0.17f), new Vector3(0.28f, 0.028f, 0.28f), wepMat.TrimMat).transform;
                _redOrbRingV = null;
                AttachCrimsonFlameVfx(headPivot, new Vector3(0f, 0.04f, 0.17f), 0.10f, 8f, 0.08f, wepMat.VfxColA, wepMat.VfxColB);

                var staffLightObj = new GameObject("DragonStaffLight");
                staffLightObj.hideFlags = HideFlags.DontSave;
                staffLightObj.transform.SetParent(headPivot, false);
                staffLightObj.transform.localPosition = new Vector3(0f, 0.05f, 0.20f);
                var sl = staffLightObj.AddComponent<Light>();
                sl.type = LightType.Point;
                sl.color = wepMat.LightCol;
                sl.range = 4.0f;
                sl.intensity = 2.0f;
                sl.shadows = LightShadows.None;
            }

            // 2C. Thần Kiếm 3D (Hệ Kiếm Thánh)
            if (heroClass == HeroClass.KiemThanh && eqWeapon.kind == RedItemKind.CrimsonDragonBlade && _handSwordRoot != null)
            {
                MakePart("RedSwordPommel", _handSwordRoot.transform, new Vector3(0f, -0.22f, 0f), new Vector3(0.14f, 0.12f, 0.14f), wepMat.TrimMat);
                MakePart("RedSwordHilt", _handSwordRoot.transform, new Vector3(0f, -0.05f, 0f), new Vector3(0.09f, 0.30f, 0.09f), wepMat.BaseMat);
                MakePart("RedSwordGuard", _handSwordRoot.transform, new Vector3(0f, 0.12f, 0f), new Vector3(0.42f, 0.10f, 0.14f), wepMat.TrimMat);
                MakePart("RedSwordBladeCore", _handSwordRoot.transform, new Vector3(0f, 0.90f, 0f), new Vector3(0.14f, 1.54f, 0.055f), wepMat.BaseMat);
                MakePart("RedSwordMoltenEdge", _handSwordRoot.transform, new Vector3(0f, 0.92f, 0f), new Vector3(0.19f, 1.48f, 0.030f), wepMat.CoreMat);
                MakePart("RedSwordTip", _handSwordRoot.transform, new Vector3(0f, 1.72f, 0f), new Vector3(0.09f, 0.24f, 0.04f), wepMat.PrimaryMat);

                AttachCrimsonFlameVfx(_handSwordRoot.transform, new Vector3(0f, 0.72f, 0f), 0.08f, 9f, 0.09f, wepMat.VfxColA, wepMat.VfxColB);
                AttachCrimsonFlameVfx(_handSwordRoot.transform, new Vector3(0f, 1.38f, 0f), 0.07f, 9f, 0.08f, wepMat.VfxColA, wepMat.VfxColB);

                var bladeLightObj = new GameObject("CrimsonBladeLight");
                bladeLightObj.hideFlags = HideFlags.DontSave;
                bladeLightObj.transform.SetParent(_handSwordRoot.transform, false);
                bladeLightObj.transform.localPosition = new Vector3(0f, 1.0f, 0f);
                var bl = bladeLightObj.AddComponent<Light>();
                bl.type = LightType.Point;
                bl.color = wepMat.LightCol;
                bl.range = 4.2f;
                bl.intensity = 2.0f;
                bl.shadows = LightShadows.None;
            }
        }

        private GameObject MakePart(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            var col = go.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        private Material MakeMat(Shader shader, Color baseColor, Color? emission = null, float metallic = 0f, float smoothness = 0.22f, PbrSurfaceKind surfaceKind = PbrSurfaceKind.Auto)
        {
            Color em = emission ?? Color.black;
            string key = string.Concat(
                shader != null ? shader.name : "null", "|",
                (int)surfaceKind, "|",
                Mathf.RoundToInt(baseColor.r * 255f), ",", Mathf.RoundToInt(baseColor.g * 255f), ",",
                Mathf.RoundToInt(baseColor.b * 255f), ",", Mathf.RoundToInt(baseColor.a * 255f), "|",
                emission.HasValue ? "1" : "0", "|",
                Mathf.RoundToInt(em.r * 100f), ",", Mathf.RoundToInt(em.g * 100f), ",", Mathf.RoundToInt(em.b * 100f), "|",
                Mathf.RoundToInt(metallic * 100f), "|", Mathf.RoundToInt(smoothness * 100f));

            if (_sharedMatCache.TryGetValue(key, out Material cached) && cached != null)
                return cached;

            var mat = new Material(shader);
            mat.color = baseColor;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            bool strongEmission = emission.HasValue && (em.r + em.g + em.b) > 1.35f;
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission ?? Color.black);
            ProceduralPbrTextures.ApplySmartPbr(mat, surfaceKind, metallic, smoothness, strongEmission);
            _sharedMatCache[key] = mat;
            return mat;
        }

        private GameObject CreateEmissivePrimitive(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Color color, Color emission)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.position = pos;
            go.transform.localScale = scale;
            Destroy(go.GetComponent<Collider>());
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = MakeMat(s, color, emission);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        private void SpawnSwitchFlashVFX()
        {
            Color c = currentClass == HeroClass.TuLa ? new Color(1f, 0.2f, 0.15f)
                    : currentClass == HeroClass.KiemThanh ? new Color(0.7f, 0.3f, 1f)
                    : new Color(1f, 0.65f, 0.15f);
            SpawnFlashVFX(transform.position + Vector3.up * 1.1f, c, 2.8f);
        }

        private GameObject BuildRedTargetZone(Vector3 pos, float initialRadius)
        {
            var root = new GameObject("SkillRedTargetZone");
            root.transform.position = pos + Vector3.up * 0.14f;
            root.transform.localScale = new Vector3(initialRadius, 1f, initialRadius);

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Material fillMat = MakeTransparentMat(unlit, new Color(1.0f, 0.10f, 0.08f, 0.30f));
            Material ringMat = MakeTransparentMat(unlit, new Color(1.0f, 0.18f, 0.10f, 0.88f));

            // Đĩa đỏ bán trong suốt bên trong (Cylinder dẹt)
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "RedFillDisc";
            disc.transform.SetParent(root.transform, false);
            disc.transform.localScale = new Vector3(2f, 0.03f, 2f);
            Destroy(disc.GetComponent<Collider>());
            var dmr = disc.GetComponent<MeshRenderer>();
            dmr.sharedMaterial = fillMat;
            dmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Vòng viền đỏ rực 16 cạnh quanh chu vi
            int segs = 16;
            for (int i = 0; i < segs; i++)
            {
                float ang = i * (360f / segs) * Mathf.Deg2Rad;
                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = $"RedRing_{i}";
                seg.transform.SetParent(root.transform, false);
                seg.transform.localPosition = new Vector3(Mathf.Cos(ang), 0.06f, Mathf.Sin(ang));
                seg.transform.localScale = new Vector3(0.45f, 0.06f, 0.08f);
                seg.transform.localRotation = Quaternion.Euler(0f, -(i * (360f / segs)) + 90f, 0f);
                Destroy(seg.GetComponent<Collider>());
                var smr = seg.GetComponent<MeshRenderer>();
                smr.sharedMaterial = ringMat;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            return root;
        }

        private Material MakeTransparentMat(Shader shader, Color color)
        {
            var mat = new Material(shader);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            mat.SetColor("_BaseColor", color);
            mat.color = color;
            return mat;
        }

        private void SpawnExplosionVFX(Vector3 pos, Color col, float maxRadius)
        {
            StartCoroutine(ExplosionShockwaveRoutine(pos, col, maxRadius));
            if (ProceduralSkyIslandMap.ActiveInstance != null)
            {
                float craterRadius = Mathf.Clamp(maxRadius * 0.56f, 2.8f, 7.2f);
                ProceduralSkyIslandMap.ActiveInstance.CreateTemporaryCrater(pos, craterRadius, 3.0f);
            }
        }

        private IEnumerator ExplosionShockwaveRoutine(Vector3 pos, Color col, float maxRadius)
        {
            if (_activeExplosions >= MaxActiveExplosions) yield break;
            _activeExplosions++;

            // Quả cầu lửa trung tâm + Vòng sóng xung kích lan rộng + tia lửa văng theo ngân sách VFX toàn cục
            StartCoroutine(FlashSphereRoutine(pos, col, maxRadius * 0.72f));

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var ringMat = MakeTransparentMat(unlit, new Color(col.r, col.g, col.b, 0.85f));
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "ExplosionShockwave";
            ring.transform.position = pos;
            ring.transform.localScale = new Vector3(1f, 0.14f, 1f);
            Destroy(ring.GetComponent<Collider>());
            var ringMr = ring.GetComponent<MeshRenderer>();
            ringMr.sharedMaterial = ringMat;
            ringMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ringMr.receiveShadows = false;

            int sparkCount = _activeExplosions <= 2 ? 10 : (_activeExplosions <= 5 ? 5 : 2);
            var sparks = new List<(Transform tr, Vector3 vel)>(sparkCount);
            for (int i = 0; i < sparkCount; i++)
            {
                var sp = CreateEmissivePrimitive(PrimitiveType.Cube, $"ExpSpark_{i}", pos, Vector3.one * 0.55f, col, col * 3.2f);
                Vector3 dir = new Vector3(Random.Range(-1f, 1f), Random.Range(0.4f, 1.5f), Random.Range(-1f, 1f)).normalized;
                sparks.Add((sp.transform, dir * Random.Range(10f, 18f)));
            }

            float dur = 0.48f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                float curR = Mathf.Lerp(1.5f, maxRadius * 2f, 1f - Mathf.Pow(1f - r, 2f));
                if (ring != null) ring.transform.localScale = new Vector3(curR, 0.16f * (1f - r), curR);

                Color c = new Color(col.r, col.g, col.b, (1f - r) * 0.85f);
                ringMat.SetColor("_BaseColor", c);
                ringMat.color = c;

                for (int i = 0; i < sparks.Count; i++)
                {
                    if (sparks[i].tr == null) continue;
                    sparks[i].tr.position += sparks[i].vel * Time.deltaTime;
                    sparks[i].tr.localScale = Vector3.one * Mathf.Lerp(0.55f, 0.05f, r);
                    sparks[i].tr.Rotate(320f * Time.deltaTime, 240f * Time.deltaTime, 0f);
                }
                yield return null;
            }

            if (ring != null) Destroy(ring);
            if (ringMat != null) Destroy(ringMat);
            for (int i = 0; i < sparks.Count; i++)
                if (sparks[i].tr != null) Destroy(sparks[i].tr.gameObject);

            _activeExplosions = Mathf.Max(0, _activeExplosions - 1);
        }

        private void SpawnFlashVFX(Vector3 pos, Color col, float maxScale)
        {
            StartCoroutine(FlashSphereRoutine(pos, col, maxScale));
        }

        private IEnumerator FlashSphereRoutine(Vector3 pos, Color col, float maxScale)
        {
            var go = CreateEmissivePrimitive(PrimitiveType.Sphere, "FlashVFX", pos, Vector3.one * 0.3f, col, col * 3f);
            float t = 0f;
            while (t < 0.25f)
            {
                t += Time.deltaTime;
                float s = Mathf.Lerp(0.3f, maxScale, t / 0.25f);
                go.transform.localScale = Vector3.one * s;
                yield return null;
            }
            Destroy(go);
        }

        private void SpawnSlashArcVFX(Vector3 pos, Quaternion rot, Color col, float scale)
        {
            StartCoroutine(SlashArcRoutine(pos, rot, col, scale));
        }

        private IEnumerator SlashArcRoutine(Vector3 pos, Quaternion rot, Color col, float scale)
        {
            var go = CreateEmissivePrimitive(PrimitiveType.Cube, "SlashVFX", pos, new Vector3(scale, 0.14f, 0.65f), col, col * 3.5f);
            go.transform.rotation = rot;
            yield return new WaitForSeconds(0.14f);
            Destroy(go);
        }

        #endregion

        #region Mobile Virtual Joystick 360° & Action Buttons HUD (Multi-Touch + Mouse)

        private void InitMobileHUDTextures()
        {
            if (_circleTex == null) _circleTex = CreateCircleTexture(128, false);
            if (_ringTex == null) _ringTex = CreateCircleTexture(128, true);
        }

        private Texture2D CreateCircleTexture(int size, bool hollowRing)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = size * 0.5f;
            float outerR = half - 2f;
            float innerR = hollowRing ? outerR * 0.84f : 0f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half + 0.5f;
                    float dy = y - half + 0.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = 0f;
                    if (!hollowRing)
                        a = Mathf.Clamp01(outerR - d);
                    else
                        a = Mathf.Clamp01(outerR - d) * Mathf.Clamp01(d - innerR);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }

        private ThirdSkillVfxSystem EnsureThirdSkillVfx()
        {
            if (_thirdSkillVfx == null)
            {
                _thirdSkillVfx = GetComponent<ThirdSkillVfxSystem>();
                if (_thirdSkillVfx == null)
                    _thirdSkillVfx = gameObject.AddComponent<ThirdSkillVfxSystem>();
            }
            return _thirdSkillVfx;
        }

        private void UpdateThirdSkillAimReticle()
        {
            bool draggingJoy3 = _comboTouchId != -1 || _isDraggingComboMouse;
            bool aiming = (_isAimingThirdSkillKey || draggingJoy3) && !_isWardrobeOpen && !_isSkillPanelOpen && _thirdSkillCooldown <= 0f;

            if (!aiming)
            {
                _hasThirdSkillAimPos = false;
                if (_thirdSkillVfx != null)
                    _thirdSkillVfx.UpdateTargetReticle(false, Vector3.zero, Color.white);
                return;
            }

            var vfx = EnsureThirdSkillVfx();
            Vector3 desired = transform.position + transform.forward * 11f;

            if (draggingJoy3)
            {
                float mag = Mathf.Clamp01(_comboAimInput.magnitude);
                if (mag > 0.12f && TryGetWorldDirFromStick(_comboAimInput, out Vector3 stickDir))
                {
                    float dist = Mathf.Lerp(4.0f, 22.0f, mag);
                    desired = transform.position + stickDir * dist;
                    if (Physics.Raycast(desired + Vector3.up * 18f, Vector3.down, out RaycastHit h, 50f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        desired = h.point;
                    else
                        desired.y = transform.position.y;
                }
                else
                {
                    desired = vfx.ResolveTargetCenter(transform.position, transform.forward, 11f, 6.5f);
                }
            }
            else if (_isAimingThirdSkillKey)
            {
                Camera cam = Camera.main;
                var m = Mouse.current;
                if (cam != null && m != null)
                {
                    Ray ray = cam.ScreenPointToRay(m.position.ReadValue());
                    Vector3 rawPoint;
                    if (Physics.Raycast(ray, out RaycastHit hit, 120f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    {
                        rawPoint = hit.point;
                    }
                    else
                    {
                        Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, transform.position.y, 0f));
                        rawPoint = groundPlane.Raycast(ray, out float enter) ? ray.GetPoint(enter) : (transform.position + transform.forward * 11f);
                    }

                    // Kẹp phạm vi tối đa 24m quanh nhân vật
                    Vector3 flat = Vector3.ProjectOnPlane(rawPoint - transform.position, Vector3.up);
                    if (flat.magnitude > 24f)
                    {
                        rawPoint = transform.position + flat.normalized * 24f;
                        if (Physics.Raycast(rawPoint + Vector3.up * 18f, Vector3.down, out RaycastHit gh, 50f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                            rawPoint = gh.point;
                    }
                    desired = rawPoint;
                }
            }

            _thirdSkillAimWorldPos = desired;
            _hasThirdSkillAimPos = true;

            Color retCol = currentClass == HeroClass.KiemThanh ? new Color(0.28f, 0.86f, 1.0f)
                         : currentClass == HeroClass.LongToc ? new Color(1.0f, 0.40f, 0.10f)
                         : new Color(0.92f, 0.18f, 0.36f);
            float retRadius = currentClass == HeroClass.KiemThanh ? 8.5f
                            : currentClass == HeroClass.LongToc ? 9.5f
                            : 8.8f;

            vfx.UpdateTargetReticle(true, desired, retCol, retRadius);
        }

        private void TriggerComboSkill(Vector3? aimDir = null)
        {
            var vfx = EnsureThirdSkillVfx();
            Vector3 dir = aimDir.HasValue && aimDir.Value.sqrMagnitude > 0.0001f
                ? Vector3.ProjectOnPlane(aimDir.Value, Vector3.up).normalized
                : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;

            Vector3 targetPos = _hasThirdSkillAimPos
                ? _thirdSkillAimWorldPos
                : vfx.ResolveTargetCenter(transform.position, dir, 11.5f, 6.5f);
            _hasThirdSkillAimPos = false;
            vfx.UpdateTargetReticle(false, Vector3.zero, Color.white);
            TriggerComboSkillAtPosition(targetPos);
        }

        private void TriggerComboSkillAtPosition(Vector3 exactTargetPos)
        {
            // Nút Skill Joystick thứ 3 (kéo chọn vị trí) hoặc giữ phím ';' + rê chuột -> 1B Tứ Ảnh Trảm Trận / 2B Hỏa Long Thiên Vẫn / 3A Tu La Địa Ngục Trảo
            if (_isBusyInSkill) return;
            if (_thirdSkillCooldown > 0f)
            {
                _statusBannerText = L($"CHIÊU 3 HỒI CHIÊU ({_thirdSkillCooldown:0.0}s)", $"SKILL 3 COOLDOWN ({_thirdSkillCooldown:0.0}s)");
                _statusBannerTimer = 0.8f;
                return;
            }
            if (_stats != null && !_stats.TrySpendEnergy(35f))
            {
                _statusBannerText = L("KHÔNG ĐỦ NỘI NĂNG (Cần 35)", "NOT ENOUGH ENERGY (Need 35)");
                _statusBannerTimer = 1.0f;
                return;
            }

            Vector3 toTarget = Vector3.ProjectOnPlane(exactTargetPos - transform.position, Vector3.up);
            Vector3 dir = toTarget.sqrMagnitude > 0.01f ? toTarget.normalized : transform.forward;
            FaceDirectionImmediate(dir);

            _thirdSkillMaxCooldown = 4.0f;
            _thirdSkillCooldown = _thirdSkillMaxCooldown;
            if (currentClass == HeroClass.LongToc)
            {
                if (TryConsumeDragonDoubleCastForSkill(ref _thirdSkillCooldown, 35f))
                {
                    _statusBannerText = L("🔥 SONG LONG CỘNG HƯỞNG! DÙNG TIẾP LONG TRẢO (0s CD)!", "🔥 TWIN DRAGON ECHO! CAST DRAGON CLAW AGAIN (0s CD)!");
                    _statusBannerTimer = 1.9f;
                }
                else
                {
                    RegisterClassPassiveStack(exactTargetPos);
                }
            }
            float dmgMult = _stats != null ? _stats.Skill3DamageMultiplier : 1f;
            EnsureThirdSkillVfx().UpdateTargetReticle(false, Vector3.zero, Color.white);

            StartCoroutine(ThirdSkillCastPoseRoutine(exactTargetPos, dir, dmgMult));
        }

        private IEnumerator ThirdSkillCastPoseRoutine(Vector3 targetPos, Vector3 dir, float dmgMult)
        {
            _isBusyInSkill = true;
            var vfx = EnsureThirdSkillVfx();

            if (currentClass == HeroClass.KiemThanh)
            {
                // 1B nâng cấp: Tách 5 ảo ảnh từ chỗ đứng -> chạy chém quanh 5 đỉnh -> MIỄN CHỌN LÀM MỤC TIÊU -> trở về đúng chỗ bắt đầu!
                ProceduralSfxManager.PlayBladeJudgementCut();
                _statusBannerText = L("NGŨ ẢNH TRẢM TRẬN! (MIỄN CHỌN)", "FIVE-SHADOW PENTAGRAM SLASH! (UNTARGETABLE)");
                _statusBannerTimer = 1.8f;
                GameObject visRoot = _bodyRoot != null ? _bodyRoot.gameObject : null;
                bool done = false;
                vfx.CastFiveShadowUntargetableSlash(transform, visRoot, _stats, targetPos, dmgMult, () => done = true);
                while (!done)
                    yield return null;
                _isBusyInSkill = false;
                yield break;
            }
            else if (currentClass == HeroClass.LongToc)
            {
                // 2C: LONG TRẢO XÉ ĐẤT (Vuốt Rồng khổng lồ cào 3 vết nứt dung nham 16m + phun trào 15 cột lửa)
                ProceduralSfxManager.PlayDragonkinBreathSurge();
                _statusBannerText = L("LONG TRẢO XÉ ĐẤT!", "DRAGON CLAW RIFT!");
                _statusBannerTimer = 1.6f;
                vfx.CastDragonClawGroundRend(targetPos, dir, dmgMult);
            }
            else
            {
                // 3A: TU LA ĐỊA NGỤC TRẢO
                ProceduralSfxManager.PlayAsuraMeteorSlam();
                _statusBannerText = L("TU LA ĐỊA NGỤC TRẢO!", "ASURA ABYSSAL GRASP!");
                _statusBannerTimer = 1.6f;
                vfx.CastAsuraInfernalClaws(targetPos, dir, dmgMult);
            }

            // Tư thế giơ tay triệu hồi ngắn (0.24s) rồi trả tự do di chuyển ngay trong lúc đại chiêu đang giáng xuống!
            float poseDur = 0.24f;
            for (float t = 0f; t < poseDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / poseDur);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(Mathf.Lerp(-125f, -150f, u), 0f, 14f);
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(Mathf.Lerp(-75f, -110f, u), 0f, -16f);
                yield return null;
            }

            _isBusyInSkill = false;
        }

        private const float HiddenSkillWindowSec = 1.45f;

        private bool IsKiemThanhHiddenReady()
        {
            return currentClass == HeroClass.KiemThanh
                && _bladeMaster != null
                && _bladeMaster.IsDomainActive
                && _kiemThanhDomainHitStacks >= 3
                && (Time.time - _kiemThanhHiddenReadyTime <= KiemThanhHiddenWindowSec);
        }

        private void RegisterKiemThanhDomainAttackHit(int attackSeqId)
        {
            if (currentClass != HeroClass.KiemThanh || _bladeMaster == null || !_bladeMaster.IsDomainActive)
                return;

            // Mỗi nhát đánh thường (kể cả khi chém gần + nhiều phi kiếm cùng trúng nhiều quái) chỉ tính tối đa 1 lần trúng!
            if (attackSeqId >= 0)
            {
                if (attackSeqId == _lastCountedKiemThanhAttackSeq)
                    return;
                _lastCountedKiemThanhAttackSeq = attackSeqId;
            }

            if (_kiemThanhDomainHitStacks >= 6 && (Time.time - _kiemThanhHiddenReadyTime <= KiemThanhHiddenWindowSec))
            {
                _kiemThanhHiddenReadyTime = Time.time;
                return;
            }

            if (_kiemThanhDomainHitStacks >= 3 && (Time.time - _kiemThanhHiddenReadyTime > KiemThanhHiddenWindowSec))
                _kiemThanhDomainHitStacks = 0;

            _kiemThanhDomainHitStacks = Mathf.Min(6, _kiemThanhDomainHitStacks + 1);
            if (_kiemThanhDomainHitStacks < 3)
            {
                _statusBannerText = L($"KIẾM VỰC TÍCH Ý: {_kiemThanhDomainHitStacks}/6 (3 CHẤM MỞ THỨ NGUYÊN)", $"BLADE DOMAIN CHARGE: {_kiemThanhDomainHitStacks}/6 (3 TO UNLOCK)");
                _statusBannerTimer = 1.0f;
            }
            else if (_kiemThanhDomainHitStacks == 3)
            {
                _kiemThanhHiddenReadyTime = Time.time;
                _statusBannerText = L("ĐỦ 3/6 CHẤM — MỞ KHÓA THỨ NGUYÊN TRẢM [K]! (6/6 +30% ST)", "3/6 DOTS — RIFT SEVER [K] READY! (6/6 +30% DMG)");
                _statusBannerTimer = 1.8f;
                TriggerCameraShake(0.10f, 0.14f);
            }
            else if (_kiemThanhDomainHitStacks < 6)
            {
                _kiemThanhHiddenReadyTime = Time.time;
                _statusBannerText = L($"THỨ NGUYÊN TRẢM TỤ LỰC: {_kiemThanhDomainHitStacks}/6 CHẤM!", $"RIFT SEVER CHARGE: {_kiemThanhDomainHitStacks}/6 DOTS!");
                _statusBannerTimer = 1.1f;
            }
            else
            {
                _kiemThanhHiddenReadyTime = Time.time;
                ProceduralSfxManager.PlayPassiveProc();
                _statusBannerText = L("⚡ THỨ NGUYÊN TRẢM CỰC ĐẠI (6/6) — +30% SÁT THƯƠNG!", "⚡ ATOMIC SLASH MAX (6/6) — +30% DAMAGE!");
                _statusBannerTimer = 1.9f;
                TriggerCameraShake(0.14f, 0.18f);
            }
        }

        private void UpdateDomainBodyGlowAndSusanooStats()
        {
            // Đồng bộ an toàn trạng thái buff Susanoo trên PlayerStats nếu đổi hệ / hết thời gian
            if (!IsSusanooActive() && _stats != null && _stats.isSusanooBuffActive)
                _stats.SetSusanooBuff(false);

            bool domainOn = currentClass == HeroClass.KiemThanh && _bladeMaster != null && _bladeMaster.IsDomainActive;
            if (_stats != null && _stats.isBladeDomainBuffActive != domainOn)
                _stats.SetBladeDomainBuff(domainOn);

            bool dragonOn = currentClass == HeroClass.LongToc && _guardianDragons.Count > 0;
            if (_stats != null && _stats.isDragonSpiritBuffActive != dragonOn)
                _stats.SetDragonSpiritBuff(dragonOn);

            if (!domainOn)
            {
                _kiemThanhDomainHitStacks = 0;
                _kiemThanhHiddenReadyTime = -10f;

                if (_bodyGlowActive)
                {
                    if (_cachedBodyRenderers != null)
                    {
                        for (int i = 0; i < _cachedBodyRenderers.Length; i++)
                        {
                            if (_cachedBodyRenderers[i] != null)
                                _cachedBodyRenderers[i].SetPropertyBlock(null);
                        }
                    }
                    _bodyGlowActive = false;
                }
                return;
            }

            // Nếu đã mở Thứ Nguyên Trảm mà quá thời gian cửa sổ chưa bấm -> reset lại tích 3 đòn mới
            if (_kiemThanhDomainHitStacks >= 3 && (Time.time - _kiemThanhHiddenReadyTime > KiemThanhHiddenWindowSec))
            {
                _kiemThanhDomainHitStacks = 0;
                _kiemThanhHiddenReadyTime = -10f;
            }

            // Không phủ phát sáng chói đè lên toàn bộ cơ thể nhân vật (chỉ giữ hào quang dịu tỏa quanh người ở BladeMasterController)
            if (_bodyGlowActive)
            {
                if (_cachedBodyRenderers != null)
                {
                    for (int i = 0; i < _cachedBodyRenderers.Length; i++)
                    {
                        if (_cachedBodyRenderers[i] != null)
                            _cachedBodyRenderers[i].SetPropertyBlock(null);
                    }
                }
                _bodyGlowActive = false;
            }
        }

        private bool IsHiddenSkillWindowReady()
        {
            if (_isBusyInSkill) return false;
            if (currentClass == HeroClass.TuLa)
                return IsSusanooActive()
                    ? (Time.time - _lastSusanooSlashTime <= HiddenSkillWindowSec)
                    : (Time.time - _lastAsuraPunchTime <= HiddenSkillWindowSec);
            if (currentClass == HeroClass.KiemThanh)
                return IsKiemThanhHiddenReady();
            return !_isRidingDragon && (Time.time - _lastDragonAttackTime <= HiddenSkillWindowSec);
        }

        private float GetHiddenSkillWindowRemainRatio()
        {
            if (currentClass == HeroClass.KiemThanh)
                return Mathf.Clamp01(1f - (Time.time - _kiemThanhHiddenReadyTime) / KiemThanhHiddenWindowSec);

            float lastTime = currentClass == HeroClass.TuLa
                ? (IsSusanooActive() ? _lastSusanooSlashTime : _lastAsuraPunchTime)
                : _lastDragonAttackTime;
            return Mathf.Clamp01(1f - (Time.time - lastTime) / HiddenSkillWindowSec);
        }

        private void TriggerHiddenComboSkill(Vector3? aimDir = null)
        {
            if (!IsHiddenSkillWindowReady()) return;
            if (aimDir.HasValue && aimDir.Value.sqrMagnitude > 0.0001f)
            {
                Vector3 flat = Vector3.ProjectOnPlane(aimDir.Value, Vector3.up);
                if (flat.sqrMagnitude > 0.001f)
                    FaceDirectionImmediate(flat.normalized);
            }

            // Đảm bảo chắc chắn vào nhánh Chiêu Ẩn [J+K] của đúng hệ đang chơi
            _lastSusanooSlashTime = Time.time;
            _lastAsuraPunchTime = Time.time;
            _lastBladeSlashTime = Time.time;
            _lastDragonAttackTime = Time.time;
            TriggerSkill();

            // Ẩn ngay nút thứ 4 sau khi đã kích hoạt chiêu ẩn
            _lastSusanooSlashTime = -10f;
            _lastAsuraPunchTime = -10f;
            _lastBladeSlashTime = -10f;
            _lastDragonAttackTime = -10f;
        }

        private void GetMobileLayout(
            out float uiScale,
            out Vector2 joyCenter, out float joyRadius,
            out Vector2 atkCenter, out float atkR,
            out Vector2 jumpCenter, out float jumpR,
            out Vector2 skillCenter, out float skillR,
            out Vector2 ultCenter, out float ultR,
            out Vector2 comboCenter, out float comboR,
            out Vector2 sprintCenter, out float sprintR,
            out Rect switchClassRect)
        {
            float sw = Screen.width;
            float sh = Screen.height;
            uiScale = Mathf.Clamp(sh / 720f, 0.72f, 1.45f);

            // Góc dưới TRÁI: Joystick di chuyển 360° + nút Chạy nhanh + nút Nhảy (chuyển sang bên trái!)
            joyRadius = 78f * uiScale;
            joyCenter = new Vector2(125f * uiScale, sh - 125f * uiScale);

            sprintR = 27f * uiScale;
            sprintCenter = new Vector2(78f * uiScale, sh - 246f * uiScale);

            jumpR = 36f * uiScale;
            jumpCenter = new Vector2(174f * uiScale, sh - 242f * uiScale);

            // Góc dưới PHẢI: 1 nút Đánh Thường + 3 nút Skill Joystick (nút K tự biến đổi thành Chiêu Ẩn kèm vòng xanh đếm ngược khi vừa đánh thường!)
            atkR = 54f * uiScale;
            atkCenter = new Vector2(sw - 102f * uiScale, sh - 104f * uiScale);

            skillR = 43f * uiScale;
            skillCenter = new Vector2(sw - 230f * uiScale, sh - 98f * uiScale);

            ultR = 43f * uiScale;
            ultCenter = new Vector2(sw - 208f * uiScale, sh - 216f * uiScale);

            comboR = 43f * uiScale;
            comboCenter = new Vector2(sw - 86f * uiScale, sh - 234f * uiScale);

            // Vùng nút Đổi Hệ bên trong thẻ Đấu Boss phía trên-phải (nằm bên trái Minimap, đồng bộ hudScale)
            float hudScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.72f, 1.30f);
            float bossCardW = 148f * hudScale;
            float bossCardX = sw - 320f * hudScale;
            float miniBtnW = (bossCardW - 20f * hudScale) * 0.5f;
            switchClassRect = new Rect(bossCardX + 8f * hudScale, 222f * hudScale, miniBtnW, 25f * hudScale);
        }

        private bool IsPointOverAnyHudButton(Vector2 guiPos, float uiScale)
        {
            if (WorldNpcHubManager.IsPointOverNpcUi(guiPos))
                return true;

            if (VolcanicAbyssWorldController.IsPointOverReturnPortalUi(guiPos))
                return true;

            if (_stats != null && _stats.IsPointOverTopHud(guiPos))
                return true;

            if (GameFlowAndMenuUI.IsPointOverQuickAudioHud(guiPos))
                return true;

            if (QuestProgressSystem.IsPointOverQuestUi(guiPos))
                return true;

            if (MinimapCompassUI.IsPointOverMinimap(guiPos))
                return true;

            float hudScale = Mathf.Clamp(Mathf.Min(Screen.width / 1280f, Screen.height / 720f), 0.72f, 1.30f);

            // 2 nút tròn xếp dọc góc trên-trái dưới Avatar: Túi Đồ & Kỹ Năng (tách riêng cột với thanh Quick Audio & Quest Tracker)
            if (Vector2.Distance(guiPos, new Vector2(52f * hudScale, 136f * hudScale)) <= 33f * hudScale * 1.2f ||
                Vector2.Distance(guiPos, new Vector2(52f * hudScale, 212f * hudScale)) <= 33f * hudScale * 1.2f)
                return true;

            // Thẻ Đấu Boss + Đổi Hệ + Đổi Trời (đặt bên trái Minimap: x = sw-320*u..sw-172*u, y = 112*u..254*u)
            if (new Rect(Screen.width - 324f * hudScale, 110f * hudScale, 156f * hudScale, 148f * hudScale).Contains(guiPos))
                return true;

            return false;
        }

        private void UpdateMobileControlsInput()
        {
            GetMobileLayout(
                out float uiScale,
                out Vector2 joyCenter, out float joyR,
                out Vector2 atkCenter, out float atkR,
                out Vector2 jumpCenter, out float jumpR,
                out Vector2 skillCenter, out float skillR,
                out Vector2 ultCenter, out float ultR,
                out Vector2 comboCenter, out float comboR,
                out Vector2 sprintCenter, out float sprintR,
                out Rect switchRect);

            bool anySkillHeld = false;
            bool anyAtkHeld = false;
            bool triggerAtk = false;
            bool triggerAtkFromRelease = false;
            bool hasAtkReleaseAim = false;
            Vector3 atkReleaseAimDir = Vector3.zero;
            bool triggerSkill = false;
            bool triggerUltFromRelease = false;
            bool hasUltReleaseAim = false;
            Vector3 ultReleaseAimDir = Vector3.zero;
            bool triggerComboFromRelease = false;
            bool hasComboReleaseAim = false;
            Vector3 comboReleaseAimDir = Vector3.zero;
            bool touchHandledJoy = false;

            float atkJoyR = atkR * 1.35f;
            float skillJoyR = skillR * 1.45f;
            float ultJoyR = ultR * 1.55f;
            float comboJoyR = comboR * 1.48f;

            // 1. Xử lý Multi-Touch thật trên điện thoại (tay trái giữ Joystick + Nhảy, tay phải kéo định hướng 3 Skill Joystick!)
            var touchScreen = Touchscreen.current;
            if (touchScreen != null)
            {
                int prevUltTouchId = _ultTouchId;
                int prevAtkTouchId = _atkTouchId;
                int prevComboTouchId = _comboTouchId;
                bool foundJoyTouch = false;
                bool foundCamTouch = false;
                bool foundUltTouch = false;
                bool foundSkillTouch = false;
                bool foundAtkTouch = false;
                bool foundComboTouch = false;

                foreach (var touch in touchScreen.touches)
                {
                    if (!touch.press.isPressed) continue;
                    int id = touch.touchId.ReadValue();
                    Vector2 rawPos = touch.position.ReadValue();
                    Vector2 guiPos = new Vector2(rawPos.x, Screen.height - rawPos.y);
                    bool justBegan = touch.press.wasPressedThisFrame;

                    // Ưu tiên touch đã giữ Joystick / Skill / Camera từ trước để kéo trượt ngoài viền không bị rớt
                    if (_joystickTouchId == id)
                    {
                        foundJoyTouch = true;
                        touchHandledJoy = true;
                        _pointerUsedByUI = true;
                        Vector2 diff = guiPos - joyCenter;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, joyR) / joyR;
                        _joystickInput = new Vector2(clamped.x, -clamped.y);
                        continue;
                    }
                    if (_ultTouchId == id)
                    {
                        foundUltTouch = true;
                        _pointerUsedByUI = true;
                        Vector2 diff = guiPos - ultCenter;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, ultJoyR) / ultJoyR;
                        _ultAimInput = new Vector2(clamped.x, -clamped.y);
                        continue;
                    }
                    if (_comboTouchId == id)
                    {
                        foundComboTouch = true;
                        _pointerUsedByUI = true;
                        Vector2 diff = guiPos - comboCenter;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, comboJoyR) / comboJoyR;
                        _comboAimInput = new Vector2(clamped.x, -clamped.y);
                        continue;
                    }
                    if (_skillTouchId == id)
                    {
                        foundSkillTouch = true;
                        anySkillHeld = true;
                        _pointerUsedByUI = true;
                        Vector2 diff = guiPos - skillCenter;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, skillJoyR) / skillJoyR;
                        _skillAimInput = new Vector2(clamped.x, -clamped.y);
                        continue;
                    }
                    if (_atkTouchId == id)
                    {
                        foundAtkTouch = true;
                        anyAtkHeld = true;
                        _pointerUsedByUI = true;
                        Vector2 diff = guiPos - atkCenter;
                        if (diff.magnitude > atkR * 0.52f)
                        {
                            _atkDragMoved = true;
                            Vector2 clamped = Vector2.ClampMagnitude(diff, atkJoyR) / atkJoyR;
                            _atkAimInput = new Vector2(clamped.x, -clamped.y);
                        }
                        else if (!_atkDragMoved)
                        {
                            _atkAimInput = Vector2.zero;
                        }
                        continue;
                    }
                    if (_cameraTouchId == id)
                    {
                        foundCamTouch = true;
                        Vector2 delta = touch.delta.ReadValue();
                        _camYaw += delta.x * 0.28f;
                        _camPitch = Mathf.Clamp(_camPitch - delta.y * 0.24f, -45f, 82f);
                        continue;
                    }

                    // Kiểm tra chạm mới vào các nút bên phải / nút Đổi Hệ / nút Chạy nhanh
                    if (Vector2.Distance(guiPos, atkCenter) <= atkR * 1.15f)
                    {
                        _pointerUsedByUI = true;
                        anyAtkHeld = true;
                        if (justBegan && _atkTouchId == -1)
                        {
                            _atkTouchId = id;
                            foundAtkTouch = true;
                            _atkDragMoved = false;
                            // Chỉ bấm nút Đánh Thường (chưa kéo ngắm) -> giữ Vector2.zero để tự khóa thẳng vào Boss/quái trước mặt, không bị lệch hướng theo vị trí ngón tay bấm!
                            _atkAimInput = Vector2.zero;
                            triggerAtk = true;
                        }
                        continue;
                    }
                    if (Vector2.Distance(guiPos, jumpCenter) <= jumpR * 1.15f)
                    {
                        _pointerUsedByUI = true;
                        if (justBegan) TriggerJump();
                        continue;
                    }
                    if (Vector2.Distance(guiPos, skillCenter) <= skillR * 1.15f)
                    {
                        _pointerUsedByUI = true;
                        anySkillHeld = true;
                        if (justBegan && _skillTouchId == -1)
                        {
                            _skillTouchId = id;
                            foundSkillTouch = true;
                            _skillBtnPressedThisFrame = true;
                            _skillAimInput = Vector2.zero;
                            triggerSkill = true;
                        }
                        continue;
                    }
                    if (Vector2.Distance(guiPos, ultCenter) <= ultR * 1.15f)
                    {
                        _pointerUsedByUI = true;
                        if (justBegan && _ultTouchId == -1 && !_isBusyInSkill)
                        {
                            bool dragonBarrageMode = currentClass == HeroClass.LongToc && _guardianDragons.Count > 0;
                            if (!dragonBarrageMode && _stats != null && _stats.currentEnergy < 50f)
                            {
                                _statusBannerText = L("KHÔNG ĐỦ NỘI NĂNG (Cần 50)", "NOT ENOUGH ENERGY (Need 50)");
                                _statusBannerTimer = 1.1f;
                            }
                            else if (dragonBarrageMode && _dragonBarrageCooldown > 0f)
                            {
                                _statusBannerText = L($"TAM LONG PHÁO HỒI CHIÊU ({_dragonBarrageCooldown:0.0}s)", $"TRI-DRAGON CANNON COOLDOWN ({_dragonBarrageCooldown:0.0}s)");
                                _statusBannerTimer = 0.8f;
                            }
                            else
                            {
                                _ultTouchId = id;
                                foundUltTouch = true;
                                Vector2 diff = guiPos - ultCenter;
                                Vector2 clamped = Vector2.ClampMagnitude(diff, ultJoyR) / ultJoyR;
                                _ultAimInput = new Vector2(clamped.x, -clamped.y);
                            }
                        }
                        continue;
                    }
                    if (Vector2.Distance(guiPos, sprintCenter) <= sprintR * 1.25f)
                    {
                        _pointerUsedByUI = true;
                        if (justBegan) _sprintToggle = !_sprintToggle;
                        continue;
                    }
                    if (Vector2.Distance(guiPos, comboCenter) <= comboR * 1.18f)
                    {
                        _pointerUsedByUI = true;
                        if (justBegan && _comboTouchId == -1)
                        {
                            _comboTouchId = id;
                            foundComboTouch = true;
                            Vector2 diff = guiPos - comboCenter;
                            Vector2 clamped = Vector2.ClampMagnitude(diff, comboJoyR) / comboJoyR;
                            _comboAimInput = new Vector2(clamped.x, -clamped.y);
                        }
                        continue;
                    }
                    if (switchRect.Contains(guiPos))
                    {
                        _pointerUsedByUI = true;
                        if (justBegan) CycleHeroClass();
                        continue;
                    }
                    Rect bossTpRect = new Rect(switchRect.x, switchRect.yMax + 8f * uiScale, switchRect.width, switchRect.height);
                    if (bossTpRect.Contains(guiPos))
                    {
                        _pointerUsedByUI = true;
                        if (justBegan) TeleportToDragonBossArena();
                        continue;
                    }
                    Rect timeBtnRect = new Rect(switchRect.x, bossTpRect.yMax + 8f * uiScale, switchRect.width, switchRect.height);
                    if (timeBtnRect.Contains(guiPos))
                    {
                        _pointerUsedByUI = true;
                        if (justBegan) CycleSkyTimeOfDay();
                        continue;
                    }
                    // Chặn chạm xuyên xuống game cho toàn bộ các nút HUD (Tiền tệ, Cài đặt, 4 nút góc phải, Đấu Boss, Túi Đồ, Kỹ Năng)
                    if (IsPointOverAnyHudButton(guiPos, uiScale))
                    {
                        _pointerUsedByUI = true;
                        continue;
                    }

                    // Joystick góc dưới trái
                    if (_joystickTouchId == -1 && justBegan && Vector2.Distance(guiPos, joyCenter) <= joyR * 1.45f)
                    {
                        _joystickTouchId = id;
                        foundJoyTouch = true;
                        touchHandledJoy = true;
                        _pointerUsedByUI = true;
                        Vector2 diff = guiPos - joyCenter;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, joyR) / joyR;
                        _joystickInput = new Vector2(clamped.x, -clamped.y);
                        continue;
                    }

                    // Vuốt vùng trống nửa phải màn hình -> Xoay camera tự do
                    if (_cameraTouchId == -1 && rawPos.x > Screen.width * 0.42f)
                    {
                        _cameraTouchId = id;
                        foundCamTouch = true;
                        Vector2 delta = touch.delta.ReadValue();
                        _camYaw += delta.x * 0.28f;
                        _camPitch = Mathf.Clamp(_camPitch - delta.y * 0.24f, -45f, 82f);
                    }
                }

                if (!foundJoyTouch) _joystickTouchId = -1;
                if (!foundCamTouch) _cameraTouchId = -1;
                if (!foundSkillTouch)
                {
                    _skillTouchId = -1;
                    if (!_isDraggingSkillMouse) _skillAimInput = Vector2.zero;
                }
                if (!foundAtkTouch)
                {
                    if (prevAtkTouchId != -1)
                    {
                        if (_atkDragMoved && TryGetWorldDirFromStick(_atkAimInput, out Vector3 relAtkDir))
                        {
                            FaceDirectionImmediate(relAtkDir);
                            atkReleaseAimDir = relAtkDir;
                            hasAtkReleaseAim = true;
                            triggerAtkFromRelease = true;
                        }
                        _atkDragMoved = false;
                    }
                    _atkTouchId = -1;
                    if (!_isDraggingAtkMouse) _atkAimInput = Vector2.zero;
                }
                if (!foundUltTouch)
                {
                    if (prevUltTouchId != -1)
                    {
                        hasUltReleaseAim = TryGetWorldDirFromStick(_ultAimInput, out ultReleaseAimDir);
                        triggerUltFromRelease = true;
                    }
                    _ultTouchId = -1;
                    if (!_isDraggingUltMouse) _ultAimInput = Vector2.zero;
                }
                if (!foundComboTouch)
                {
                    if (prevComboTouchId != -1)
                    {
                        hasComboReleaseAim = TryGetWorldDirFromStick(_comboAimInput, out comboReleaseAimDir);
                        triggerComboFromRelease = true;
                    }
                    _comboTouchId = -1;
                    if (!_isDraggingComboMouse) _comboAimInput = Vector2.zero;
                }
            }

            // 2. Hỗ trợ chuột trong Unity Game View / Device Simulator được xử lý trực tiếp qua Event.current trong DrawMobileControlsHUD()
            //    để khớp 100% tọa độ OnGUI (không bị lệch DPI / Simulator scale).
            //    Ở đây chỉ giữ failsafe tự nhả nếu chuột được thả ra ngoài cửa sổ Game View.
            var mouse = Mouse.current;
            bool mouseHeldNow = mouse != null && mouse.leftButton.isPressed;
            if (!mouseHeldNow)
            {
                if (_isDraggingJoystickMouse)
                {
                    _isDraggingJoystickMouse = false;
                    if (!touchHandledJoy) _joystickInput = Vector2.zero;
                }
                if (_isDraggingAtkMouse)
                {
                    _isDraggingAtkMouse = false;
                    if (_atkDragMoved && TryGetWorldDirFromStick(_atkAimInput, out Vector3 relAtkDir))
                    {
                        FaceDirectionImmediate(relAtkDir);
                        atkReleaseAimDir = relAtkDir;
                        hasAtkReleaseAim = true;
                        triggerAtkFromRelease = true;
                    }
                    _atkDragMoved = false;
                    if (_atkTouchId == -1) _atkAimInput = Vector2.zero;
                }
                if (_isDraggingSkillMouse)
                {
                    _isDraggingSkillMouse = false;
                    if (_skillTouchId == -1) _skillAimInput = Vector2.zero;
                }
                if (_isDraggingUltMouse)
                {
                    _isDraggingUltMouse = false;
                    hasUltReleaseAim = TryGetWorldDirFromStick(_ultAimInput, out ultReleaseAimDir);
                    if (_ultTouchId == -1) _ultAimInput = Vector2.zero;
                    triggerUltFromRelease = true;
                }
                if (_isDraggingComboMouse)
                {
                    _isDraggingComboMouse = false;
                    hasComboReleaseAim = TryGetWorldDirFromStick(_comboAimInput, out comboReleaseAimDir);
                    if (_comboTouchId == -1) _comboAimInput = Vector2.zero;
                    triggerComboFromRelease = true;
                }
            }
            else
            {
                if (_isDraggingJoystickMouse || _isDraggingAtkMouse || _isDraggingSkillMouse || _isDraggingUltMouse || _isDraggingComboMouse)
                    _pointerUsedByUI = true;
                if (_isDraggingAtkMouse) anyAtkHeld = true;
                if (_isDraggingSkillMouse) anySkillHeld = true;
            }

            if (!touchHandledJoy && !_isDraggingJoystickMouse)
            {
                _joystickInput = Vector2.zero;
            }

            _isAttackBtnHeld = anyAtkHeld;
            _isSkillBtnHeld = anySkillHeld;
            if (triggerAtk) TriggerBasicAttack();
            else if (triggerAtkFromRelease) TriggerBasicAttack(hasAtkReleaseAim ? atkReleaseAimDir : (Vector3?)null);
            if (triggerSkill) TriggerSkill();
            if (triggerUltFromRelease) TriggerUltimate(hasUltReleaseAim ? ultReleaseAimDir : (Vector3?)null);
            if (triggerComboFromRelease) TriggerComboSkill(hasComboReleaseAim ? comboReleaseAimDir : (Vector3?)null);
        }

        private void HandleMobileHudImGuiEvent(
            float uiScale,
            Vector2 joyCenter, float joyR,
            Vector2 atkCenter, float atkR,
            Vector2 jumpCenter, float jumpR,
            Vector2 skillCenter, float skillR,
            Vector2 ultCenter, float ultR,
            Vector2 comboCenter, float comboR,
            Vector2 sprintCenter, float sprintR,
            Rect switchRect)
        {
            Event ev = Event.current;
            if (ev == null || ev.button != 0) return;

            bool anyTouchClaimed = _joystickTouchId != -1 || _ultTouchId != -1 || _skillTouchId != -1 || _atkTouchId != -1 || _comboTouchId != -1;
            if (anyTouchClaimed) return;

            float atkJoyR = atkR * 1.35f;
            float skillJoyR = skillR * 1.45f;
            float ultJoyR = ultR * 1.55f;
            float comboJoyR = comboR * 1.48f;
            Vector2 guiMouse = ev.mousePosition;

            if (ev.type == EventType.MouseDown)
            {
                if (Vector2.Distance(guiMouse, joyCenter) <= joyR * 1.40f)
                {
                    _isDraggingJoystickMouse = true;
                    _pointerUsedByUI = true;
                    Vector2 diff = guiMouse - joyCenter;
                    Vector2 clamped = Vector2.ClampMagnitude(diff, joyR) / joyR;
                    _joystickInput = new Vector2(clamped.x, -clamped.y);
                    ev.Use();
                }
                else if (Vector2.Distance(guiMouse, atkCenter) <= atkR * 1.18f)
                {
                    _pointerUsedByUI = true;
                    _isDraggingAtkMouse = true;
                    _atkDragMoved = false;
                    _atkAimInput = Vector2.zero;
                    _isAttackBtnHeld = true;
                    TriggerBasicAttack();
                    ev.Use();
                }
                else if (Vector2.Distance(guiMouse, jumpCenter) <= jumpR * 1.18f)
                {
                    _pointerUsedByUI = true;
                    TriggerJump();
                    ev.Use();
                }
                else if (Vector2.Distance(guiMouse, skillCenter) <= skillR * 1.18f)
                {
                    _pointerUsedByUI = true;
                    _isDraggingSkillMouse = true;
                    _skillBtnPressedThisFrame = true;
                    _skillAimInput = Vector2.zero;
                    _isSkillBtnHeld = true;
                    TriggerSkill();
                    ev.Use();
                }
                else if (Vector2.Distance(guiMouse, ultCenter) <= ultR * 1.22f)
                {
                    _pointerUsedByUI = true;
                    if (!_isBusyInSkill)
                    {
                        bool dragonBarrageMode = currentClass == HeroClass.LongToc && _guardianDragons.Count > 0;
                        if (!dragonBarrageMode && _stats != null && _stats.currentEnergy < 50f)
                        {
                            _statusBannerText = L("KHÔNG ĐỦ NỘI NĂNG (Cần 50)", "NOT ENOUGH ENERGY (Need 50)");
                            _statusBannerTimer = 1.1f;
                        }
                        else if (dragonBarrageMode && _dragonBarrageCooldown > 0f)
                        {
                            _statusBannerText = L($"TAM LONG PHÁO HỒI CHIÊU ({_dragonBarrageCooldown:0.0}s)", $"TRI-DRAGON CANNON COOLDOWN ({_dragonBarrageCooldown:0.0}s)");
                            _statusBannerTimer = 0.8f;
                        }
                        else
                        {
                            _isDraggingUltMouse = true;
                            Vector2 diff = guiMouse - ultCenter;
                            Vector2 clamped = Vector2.ClampMagnitude(diff, ultJoyR) / ultJoyR;
                            _ultAimInput = new Vector2(clamped.x, -clamped.y);
                        }
                    }
                    ev.Use();
                }
                else if (Vector2.Distance(guiMouse, sprintCenter) <= sprintR * 1.25f)
                {
                    _pointerUsedByUI = true;
                    _sprintToggle = !_sprintToggle;
                    ev.Use();
                }
                else if (Vector2.Distance(guiMouse, comboCenter) <= comboR * 1.22f)
                {
                    _pointerUsedByUI = true;
                    _isDraggingComboMouse = true;
                    Vector2 diff = guiMouse - comboCenter;
                    Vector2 clamped = Vector2.ClampMagnitude(diff, comboJoyR) / comboJoyR;
                    _comboAimInput = new Vector2(clamped.x, -clamped.y);
                    ev.Use();
                }
                else if (IsPointOverAnyHudButton(guiMouse, uiScale))
                {
                    _pointerUsedByUI = true;
                }
            }
            else if (ev.type == EventType.MouseDrag)
            {
                if (_isDraggingJoystickMouse)
                {
                    _pointerUsedByUI = true;
                    Vector2 diff = guiMouse - joyCenter;
                    Vector2 clamped = Vector2.ClampMagnitude(diff, joyR) / joyR;
                    _joystickInput = new Vector2(clamped.x, -clamped.y);
                    ev.Use();
                }
                else if (_isDraggingUltMouse)
                {
                    _pointerUsedByUI = true;
                    Vector2 diff = guiMouse - ultCenter;
                    Vector2 clamped = Vector2.ClampMagnitude(diff, ultJoyR) / ultJoyR;
                    _ultAimInput = new Vector2(clamped.x, -clamped.y);
                    ev.Use();
                }
                else if (_isDraggingComboMouse)
                {
                    _pointerUsedByUI = true;
                    Vector2 diff = guiMouse - comboCenter;
                    Vector2 clamped = Vector2.ClampMagnitude(diff, comboJoyR) / comboJoyR;
                    _comboAimInput = new Vector2(clamped.x, -clamped.y);
                    ev.Use();
                }
                else if (_isDraggingSkillMouse)
                {
                    _pointerUsedByUI = true;
                    _isSkillBtnHeld = true;
                    Vector2 diff = guiMouse - skillCenter;
                    if (diff.magnitude > skillR * 0.52f)
                    {
                        Vector2 clamped = Vector2.ClampMagnitude(diff, skillJoyR) / skillJoyR;
                        _skillAimInput = new Vector2(clamped.x, -clamped.y);
                    }
                    ev.Use();
                }
                else if (_isDraggingAtkMouse)
                {
                    _pointerUsedByUI = true;
                    _isAttackBtnHeld = true;
                    Vector2 diff = guiMouse - atkCenter;
                    if (diff.magnitude > atkR * 0.52f)
                    {
                        _atkDragMoved = true;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, atkJoyR) / atkJoyR;
                        _atkAimInput = new Vector2(clamped.x, -clamped.y);
                    }
                    else if (!_atkDragMoved)
                    {
                        _atkAimInput = Vector2.zero;
                    }
                    ev.Use();
                }
            }
            else if (ev.type == EventType.MouseUp)
            {
                bool consumed = false;
                if (_isDraggingJoystickMouse)
                {
                    _isDraggingJoystickMouse = false;
                    _joystickInput = Vector2.zero;
                    consumed = true;
                }
                if (_isDraggingAtkMouse)
                {
                    _isDraggingAtkMouse = false;
                    _isAttackBtnHeld = false;
                    if (_atkDragMoved && TryGetWorldDirFromStick(_atkAimInput, out Vector3 relAtkDir))
                    {
                        FaceDirectionImmediate(relAtkDir);
                        TriggerBasicAttack(relAtkDir);
                    }
                    _atkDragMoved = false;
                    _atkAimInput = Vector2.zero;
                    consumed = true;
                }
                if (_isDraggingSkillMouse)
                {
                    _isDraggingSkillMouse = false;
                    _isSkillBtnHeld = false;
                    _skillAimInput = Vector2.zero;
                    consumed = true;
                }
                if (_isDraggingUltMouse)
                {
                    _isDraggingUltMouse = false;
                    bool hasUltAim = TryGetWorldDirFromStick(_ultAimInput, out Vector3 ultDir);
                    _ultAimInput = Vector2.zero;
                    TriggerUltimate(hasUltAim ? ultDir : (Vector3?)null);
                    consumed = true;
                }
                if (_isDraggingComboMouse)
                {
                    _isDraggingComboMouse = false;
                    bool hasComboAim = TryGetWorldDirFromStick(_comboAimInput, out Vector3 comboDir);
                    _comboAimInput = Vector2.zero;
                    TriggerComboSkill(hasComboAim ? comboDir : (Vector3?)null);
                    consumed = true;
                }
                if (consumed) ev.Use();
            }
        }

        private void DrawMobileControlsHUD()
        {
            if (!showMobileControls) return;
            InitMobileHUDTextures();

            GetMobileLayout(
                out float uiScale,
                out Vector2 joyCenter, out float joyR,
                out Vector2 atkCenter, out float atkR,
                out Vector2 jumpCenter, out float jumpR,
                out Vector2 skillCenter, out float skillR,
                out Vector2 ultCenter, out float ultR,
                out Vector2 comboCenter, out float comboR,
                out Vector2 sprintCenter, out float sprintR,
                out Rect switchRect);

            // Bắt sự kiện chuột/single-touch bằng Event.current để khớp 100% tọa độ vẽ OnGUI trên mọi DPI & Simulator
            HandleMobileHudImGuiEvent(
                uiScale,
                joyCenter, joyR,
                atkCenter, atkR,
                jumpCenter, jumpR,
                skillCenter, skillR,
                ultCenter, ultR,
                comboCenter, comboR,
                sprintCenter, sprintR,
                switchRect);

            if (_stats != null) _stats.OnSettingsButtonClicked = ToggleSettingsPanel;

            // Chỉ vẽ Joystick & 6 cụm nút kỹ năng (hơn 110 lệnh DrawTexture/Label) ở pha Repaint!
            if (Event.current.type == EventType.Repaint)
            {
            // 1. Vẽ Joystick tròn 360° góc dưới trái
            DrawCircle(joyCenter, joyR, new Color(0.08f, 0.10f, 0.14f, 0.42f));
            DrawRing(joyCenter, joyR, new Color(1f, 0.92f, 0.72f, 0.65f));
            Vector2 knobPos = joyCenter + new Vector2(_joystickInput.x, -_joystickInput.y) * (joyR * 0.62f);
            DrawCircle(knobPos, 32f * uiScale, new Color(1f, 0.95f, 0.85f, 0.85f));
            DrawRing(knobPos, 32f * uiScale, new Color(1f, 0.82f, 0.42f, 0.95f));
            // 4 mũi tên hướng nhỏ quanh vòng Joystick giống ảnh mẫu
            GUI.color = new Color(0.95f, 0.92f, 0.88f, 0.65f);
            _guiHintStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(11 * uiScale));
            GUI.Label(new Rect(joyCenter.x - 10f, joyCenter.y - joyR + 3f, 20f, 16f), "▲", _guiHintStyle);
            GUI.Label(new Rect(joyCenter.x - 10f, joyCenter.y + joyR - 19f, 20f, 16f), "▼", _guiHintStyle);
            GUI.Label(new Rect(joyCenter.x - joyR + 4f, joyCenter.y - 8f, 16f, 16f), "◀", _guiHintStyle);
            GUI.Label(new Rect(joyCenter.x + joyR - 20f, joyCenter.y - 8f, 16f, 16f), "▶", _guiHintStyle);
            GUI.color = Color.white;

            // 2. Nút Chạy nhanh phía trên Joystick
            Color sprintFill = _sprintToggle ? new Color(1f, 0.68f, 0.12f, 0.82f) : new Color(0.12f, 0.14f, 0.20f, 0.58f);
            DrawActionCircleButton(sprintCenter, sprintR, sprintFill, new Color(1f, 0.85f, 0.4f, 0.9f),
                _sprintToggle ? L("NHANH\nON", "SPRINT\nON") : L("CHẠY\nNHANH", "SPRINT"),
                Mathf.RoundToInt(10 * uiScale));

            // 3. Các nút chiến đấu & Skill Joystick góc dưới phải
            bool susanooActive = IsSusanooActive();
            bool domainActive = currentClass == HeroClass.KiemThanh && _bladeMaster != null && _bladeMaster.IsDomainActive;
            bool dragonUltActive = currentClass == HeroClass.LongToc && _guardianDragons.Count > 0;
            bool flameComboReady = susanooActive && (Time.time - _lastSusanooSlashTime <= HiddenSkillWindowSec || IsAttackPressedOrHeld());
            bool asuraComboReady = currentClass == HeroClass.TuLa && !susanooActive && (Time.time - _lastAsuraPunchTime <= HiddenSkillWindowSec || IsAttackPressedOrHeld());
            bool judgementComboReady = IsKiemThanhHiddenReady();
            bool dragonComboReady = currentClass == HeroClass.LongToc && !_isRidingDragon && (Time.time - _lastDragonAttackTime <= HiddenSkillWindowSec || IsAttackPressedOrHeld());

            string atkLabel;
            if (susanooActive)
                atkLabel = (Time.time - _lastSusanooSlashTime > 1.8f || _susanooSlashStep == 0) ? L("CHÉM\nTRÁI", "LEFT\nSLASH")
                         : (_susanooSlashStep == 1 ? L("CHÉM\nPHẢI", "RIGHT\nSLASH") : L("XÉ ĐẤT\nHẮC HỎA", "OBSIDIAN\nCLEAVE"));
            else if (domainActive)
                atkLabel = L("PHI\nKIẾM", "SPIRIT\nBLADE");
            else if (dragonUltActive)
                atkLabel = L("LONG\nHỎA", "DRAGON\nFIRE");
            else
                atkLabel = currentClass == HeroClass.TuLa ? L("ĐẤM", "PUNCH") : (currentClass == HeroClass.KiemThanh ? L("CHÉM", "SLASH") : L("CẦU\nLỬA", "FIRE\nORB"));

            string skillLabel = currentClass == HeroClass.TuLa
                ? (susanooActive ? (flameComboReady ? L("THẬP TỰ\nCHOÁNG!", "CROSS\nSTUN!") : L("HUYẾT CHÂU\nTHIÊN THẠCH", "CRIMSON\nMETEOR")) : L("BỘC\nPHÁ", "BURST"))
                : currentClass == HeroClass.KiemThanh
                ? (judgementComboReady ? L("THỨ\nNGUYÊN!", "RIFT\nSEVER!") : L("VẠN\nKIẾM", "MYRIAD\nSWORDS"))
                : (dragonComboReady ? L("LONG\nTỨC!", "DRAGON\nBREATH!") : L("CƯỠI\nRỒNG", "DRAGON\nRIDE"));
            float dragonWindowLeft = Mathf.Clamp(GuardianIdleDismissSec - _guardianIdleTimer, 0f, GuardianIdleDismissSec);
            string ultLabel = currentClass == HeroClass.TuLa ? L("PHÁP\nTƯỚNG", "ASURA\nTITAN")
                            : currentClass == HeroClass.KiemThanh ? L("KIẾM\nVỰC", "BLADE\nDOMAIN")
                            : (dragonUltActive
                                ? (_dragonBarrageCooldown > 0f
                                    ? $"{L("PHÁO", "CANNON")}\n{_dragonBarrageCooldown:0.0}s"
                                    : $"{L("BẮN PHÁO", "CANNON")}\n{dragonWindowLeft:0.0}s")
                                : L("3 RỒNG", "3 DRAGONS"));

            bool anyComboReady = flameComboReady || asuraComboReady || judgementComboReady || dragonComboReady;
            Color skillFillCol = (flameComboReady || asuraComboReady || dragonComboReady) ? new Color(1.0f, 0.28f, 0.08f, 0.88f)
                               : judgementComboReady ? new Color(0.24f, 0.56f, 1.0f, 0.90f)
                               : new Color(0.95f, 0.52f, 0.12f, 0.78f);
            Color skillRimCol = anyComboReady
                              ? (judgementComboReady ? new Color(0.65f, 0.96f, 1.0f, 1.0f) : new Color(1f, 0.94f, 0.30f, 1.0f))
                              : new Color(1f, 0.88f, 0.35f, 0.95f);

            int nextJumpIdx = _isGrounded ? 0 : (_jumpCount <= 0 ? 1 : Mathf.Min(_jumpCount, JumpBtnLabels.Length - 1));
            bool airExhausted = !_isGrounded && _jumpCount >= Mathf.Max(1, maxJumps);
            string jumpLabel = GameSettingsManager.IsEnglish ? JumpBtnLabelsEn[nextJumpIdx] : JumpBtnLabels[nextJumpIdx];
            Color jumpFillCol = airExhausted ? new Color(0.14f, 0.24f, 0.34f, 0.45f)
                              : (nextJumpIdx >= 3) ? new Color(0.26f, 0.78f, 0.96f, 0.88f)
                              : new Color(0.18f, 0.62f, 0.78f, 0.74f);
            Color jumpRimCol = airExhausted ? new Color(0.55f, 0.68f, 0.78f, 0.55f)
                             : (nextJumpIdx >= 3) ? new Color(0.96f, 0.99f, 1.0f, 1.0f)
                             : new Color(0.70f, 0.95f, 1f, 0.95f);

            Color ultFillCol = currentClass == HeroClass.TuLa ? new Color(0.62f, 0.14f, 0.16f, 0.84f)
                             : currentClass == HeroClass.KiemThanh ? new Color(0.26f, 0.44f, 0.72f, 0.86f)
                             : new Color(0.58f, 0.18f, 0.88f, 0.82f);
            Color ultRimCol = currentClass == HeroClass.TuLa ? new Color(1.0f, 0.48f, 0.22f, 0.98f)
                            : currentClass == HeroClass.KiemThanh ? new Color(0.86f, 0.95f, 1.0f, 0.98f)
                            : new Color(1.0f, 0.78f, 0.28f, 0.98f);

            bool atkDragging = _atkTouchId != -1 || _isDraggingAtkMouse;
            bool skillDragging = _skillTouchId != -1 || _isDraggingSkillMouse;
            bool ultDragging = _ultTouchId != -1 || _isDraggingUltMouse;
            bool comboDragging = _comboTouchId != -1 || _isDraggingComboMouse;

            string comboLabel = _thirdSkillCooldown > 0f
                ? $"{_thirdSkillCooldown:0.0}s"
                : (currentClass == HeroClass.TuLa ? L("ĐỊA NGỤC\nTRẢO", "ABYSSAL\nGRASP")
                : currentClass == HeroClass.KiemThanh ? L("NGŨ ẢNH\nTRẢM", "5-SHADOW\nSLASH")
                : L("LONG\nTRẢO", "DRAGON\nCLAW"));
            Color comboFillCol = currentClass == HeroClass.TuLa ? new Color(0.68f, 0.20f, 0.92f, 0.88f)
                               : currentClass == HeroClass.KiemThanh ? new Color(0.16f, 0.62f, 0.96f, 0.90f)
                               : new Color(0.95f, 0.36f, 0.12f, 0.90f);
            Color comboRimCol = currentClass == HeroClass.KiemThanh ? new Color(0.65f, 0.96f, 1.0f, 1.0f)
                              : currentClass == HeroClass.TuLa ? new Color(0.92f, 0.60f, 1.0f, 1.0f)
                              : new Color(1.0f, 0.90f, 0.30f, 1.0f);

            DrawSkillJoystickButton(atkCenter, atkR, _atkAimInput, atkDragging, false, 1.35f,
                new Color(0.88f, 0.24f, 0.18f, 0.78f), new Color(1f, 0.72f, 0.45f, 0.95f),
                atkLabel, Mathf.RoundToInt((susanooActive || domainActive || dragonUltActive ? 11 : 13) * uiScale), uiScale, GetClassSkillIcon("atk"));

            // Nút Nhảy nằm ở bên TRÁI (phía trên-phải Joystick di chuyển)
            DrawActionCircleButton(jumpCenter, jumpR, jumpFillCol, jumpRimCol, jumpLabel, Mathf.RoundToInt((nextJumpIdx >= 3 ? 11 : 12) * uiScale));

            // Đủ 3 nút Skill Joystick xếp vòng cung quanh nút Đánh Thường bên PHẢI (kèm ảnh icon skill riêng theo từng hệ!)
            // Khi vừa nhấn Đánh Thường chuẩn bị ra Chiêu Ẩn -> Nút K tự biến đổi thành ảnh CHIÊU ẨN + vòng tròn màu xanh chạy ngược đếm thời gian!
            bool hiddenReady = IsHiddenSkillWindowReady();
            Texture2D skillKIcon = hiddenReady ? GetClassSkillIcon("hidden") : GetClassSkillIcon("s1");
            DrawSkillJoystickButton(skillCenter, skillR, _skillAimInput, skillDragging, true, 1.45f,
                skillFillCol, hiddenReady ? new Color(0.20f, 0.96f, 0.72f, 1.0f) : skillRimCol,
                skillLabel, Mathf.RoundToInt(10 * uiScale), uiScale, skillKIcon);

            // Vẽ lớp phủ đếm ngược hồi chiêu nút [K] (trừ Thứ Nguyên Trảm Kiếm Thánh vì 0s hồi chiêu!)
            if (_skill1Cooldown > 0f && !(currentClass == HeroClass.KiemThanh && hiddenReady))
                DrawSkillCooldownOverlay(skillCenter, skillR, _skill1Cooldown, _skill1MaxCooldown, uiScale);

            if (hiddenReady)
            {
                float remainRatio = GetHiddenSkillWindowRemainRatio();
                Color ringCol = (currentClass == HeroClass.KiemThanh && _kiemThanhDomainHitStacks >= 6)
                    ? new Color(1.0f, 0.84f, 0.22f, 1.0f)
                    : new Color(0.16f, 0.96f, 0.68f, 0.98f);
                DrawRadialCountdownRing(skillCenter, skillR + 5.5f * uiScale, remainRatio,
                    ringCol, 4.2f * uiScale);
            }

            // Hiển thị chấm tích tầng trực tiếp ngay phía trên nút Chiêu 1 theo từng hệ:
            // - Kiếm Thánh (Kiếm Vực): 6 chấm (3 chấm mở Thứ Nguyên Trảm, 6 chấm +30% sát thương!)
            // - Long Tộc (Cưỡi Rồng): 5 chấm Cộng Hưởng (đủ 5 chấm kích hoạt Song Long x2!)
            // - Tu La (Bộc Phá): 5 chấm Huyết Chiến khi bị đánh trúng (+20% Tốc Chạy, +15% HP/Tốc Đánh/Hút Máu!)
            if (currentClass == HeroClass.KiemThanh && domainActive)
            {
                int totalDots = 6;
                float pipGap = 11.2f * uiScale;
                float pipY = skillCenter.y - skillR - 11f * uiScale;
                bool maxSix = _kiemThanhDomainHitStacks >= 6;
                for (int p = 0; p < totalDots; p++)
                {
                    Vector2 pipPos = new Vector2(skillCenter.x + (p - (totalDots - 1) * 0.5f) * pipGap, pipY);
                    bool lit = p < _kiemThanhDomainHitStacks;
                    Color fill = !lit
                        ? new Color(0.08f, 0.14f, 0.24f, 0.78f)
                        : (maxSix ? new Color(1.0f, 0.84f, 0.20f, 1.0f) : (p >= 3 ? new Color(0.68f, 0.42f, 1.0f, 0.98f) : new Color(0.20f, 0.96f, 0.88f, 0.98f)));
                    DrawCircle(pipPos, 4.4f * uiScale, fill);
                    DrawRing(pipPos, 4.4f * uiScale, lit ? Color.white : new Color(0.50f, 0.78f, 1.0f, 0.65f));
                }
            }
            else if (currentClass == HeroClass.LongToc)
            {
                int totalDots = 5;
                float pipGap = 14.5f * uiScale;
                float pipY = skillCenter.y - skillR - 12.5f * uiScale;
                int litCount = _dragonDoubleCastArmed ? 5 : _classPassiveStacks;
                float pulse5 = _dragonDoubleCastArmed ? (0.82f + 0.18f * Mathf.Sin(Time.unscaledTime * 10f)) : 1f;
                for (int p = 0; p < totalDots; p++)
                {
                    Vector2 pipPos = new Vector2(skillCenter.x + (p - (totalDots - 1) * 0.5f) * pipGap, pipY);
                    bool lit = p < litCount;
                    float dotR = (_dragonDoubleCastArmed ? 6.6f : (lit ? 6.0f : 5.2f)) * uiScale;
                    if (lit)
                        DrawCircle(pipPos, dotR + 2.8f * uiScale, new Color(1.0f, 0.62f, 0.12f, 0.42f * pulse5));
                    Color fill = !lit
                        ? new Color(0.18f, 0.08f, 0.06f, 0.82f)
                        : (_dragonDoubleCastArmed ? new Color(1.0f, 0.92f, 0.30f, 1.0f) : new Color(1.0f, 0.46f, 0.12f, 0.98f));
                    DrawCircle(pipPos, dotR, fill);
                    DrawRing(pipPos, dotR, lit ? Color.white : new Color(1.0f, 0.65f, 0.35f, 0.72f));
                }
            }
            else if (currentClass == HeroClass.TuLa)
            {
                int totalDots = 5;
                float pipGap = 12.2f * uiScale;
                float pipY = skillCenter.y - skillR - 11f * uiScale;
                bool maxFive = _classPassiveStacks >= 5;
                for (int p = 0; p < totalDots; p++)
                {
                    Vector2 pipPos = new Vector2(skillCenter.x + (p - (totalDots - 1) * 0.5f) * pipGap, pipY);
                    bool lit = p < _classPassiveStacks;
                    Color fill = !lit
                        ? new Color(0.14f, 0.08f, 0.20f, 0.78f)
                        : (maxFive ? new Color(1.0f, 0.28f, 0.55f, 1.0f) : new Color(0.76f, 0.30f, 1.0f, 0.98f));
                    DrawCircle(pipPos, 4.8f * uiScale, fill);
                    DrawRing(pipPos, 4.8f * uiScale, lit ? Color.white : new Color(0.84f, 0.54f, 1.0f, 0.65f));
                }
            }

            DrawSkillJoystickButton(ultCenter, ultR, _ultAimInput, ultDragging, true, 1.55f,
                ultFillCol, ultRimCol, ultLabel, Mathf.RoundToInt(10 * uiScale), uiScale, GetClassSkillIcon("s2"));
            float ultCd = dragonUltActive ? _dragonBarrageCooldown : _skill2Cooldown;
            float ultMaxCd = dragonUltActive ? 2.0f : _skill2MaxCooldown;
            if (ultCd > 0f)
                DrawSkillCooldownOverlay(ultCenter, ultR, ultCd, ultMaxCd, uiScale);
            else if (dragonUltActive && !_isDragonBarrageLaunching)
            {
                // Vòng đếm ngược 3.0s ngay trên nút Chiêu 2: không kéo tung Tam Long Pháo trong 3s -> 3 Rồng tự biến mất!
                float dragonRatio = Mathf.Clamp01(dragonWindowLeft / GuardianIdleDismissSec);
                Color timerCol = dragonWindowLeft <= 1.0f
                    ? new Color(1.0f, 0.24f, 0.14f, 0.98f)
                    : new Color(1.0f, 0.78f, 0.18f, 0.98f);
                DrawRadialCountdownRing(ultCenter, ultR + 5.5f * uiScale, dragonRatio, timerCol, 4.4f * uiScale);
            }

            DrawSkillJoystickButton(comboCenter, comboR, _comboAimInput, comboDragging, true, 1.48f,
                comboFillCol, comboRimCol, comboLabel, Mathf.RoundToInt(10 * uiScale), uiScale, GetClassSkillIcon("s3"));
            if (_thirdSkillCooldown > 0f)
                DrawSkillCooldownOverlay(comboCenter, comboR, _thirdSkillCooldown, _thirdSkillMaxCooldown, uiScale);

            // Khi Long Tộc đủ 5/5 Song Long Cộng Hưởng -> bật viền lửa vàng nhấp nháy + huy hiệu "x2" nổi bật trên cả 4 nút chiêu!
            if (currentClass == HeroClass.LongToc && _dragonDoubleCastArmed)
            {
                float echoPulse = 0.78f + 0.22f * Mathf.Sin(Time.unscaledTime * 9.5f);
                DrawDragonEchoX2BadgeOnButton(atkCenter, atkR, uiScale, echoPulse);
                DrawDragonEchoX2BadgeOnButton(skillCenter, skillR, uiScale, echoPulse);
                DrawDragonEchoX2BadgeOnButton(ultCenter, ultR, uiScale, echoPulse);
                DrawDragonEchoX2BadgeOnButton(comboCenter, comboR, uiScale, echoPulse);
            }
            } // End EventType.Repaint block for Joystick & Skill buttons

            // === 4. THẺ "ĐẤU BOSS" PHONG CÁCH FANTASY TÍM-VÀNG BÊN TRÁI MINIMAP (KHÔNG ĐÈ RADAR TRÊN PC & MOBILE) ===
            float hudScale = Mathf.Clamp(Mathf.Min(Screen.width / 1280f, Screen.height / 720f), 0.72f, 1.30f);
            float bossCardW = 148f * hudScale;
            float bossCardH = 142f * hudScale;
            float bossCardX = Screen.width - 320f * hudScale;
            float bossCardY = 112f * hudScale;

            DrawRoundedBox(new Rect(bossCardX - 2f, bossCardY - 2f, bossCardW + 4f, bossCardH + 4f), new Color(0.96f, 0.76f, 0.26f, 0.88f));
            DrawRoundedBox(new Rect(bossCardX, bossCardY, bossCardW, bossCardH), new Color(0.08f, 0.05f, 0.16f, 0.94f));
            // Dải tím rực đầu thẻ Đấu Boss
            DrawRoundedBox(new Rect(bossCardX + 4f, bossCardY + 4f, bossCardW - 8f, 34f * hudScale), new Color(0.32f, 0.10f, 0.44f, 0.85f));

            GUI.color = new Color(1.0f, 0.88f, 0.36f);
            _guiSwitchStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13.5f * hudScale));
            GUI.Label(new Rect(bossCardX, bossCardY + 7f * hudScale, bossCardW, 26f * hudScale), $"🐉 {L("Đấu Boss", "Boss Fight")}", _guiSwitchStyle);

            string skyState = ProceduralSkyIslandMap.ActiveInstance != null
                ? ProceduralSkyIslandMap.ActiveInstance.GetTimeOfDayShortLabel()
                : L("TRỜI", "SKY");
            bool isNightNow = skyState == "BAN ĐÊM" || skyState == "NIGHT";
            bool isMap2Now = ProceduralSkyIslandMap.IsVolcanicMap2;

            GUI.color = new Color(0.86f, 0.88f, 0.96f);
            _guiHintStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(9.8f * hudScale));
            string bossStatusLine = isMap2Now
                ? L("Viêm Ma Đã Mở!", "Overlord Live!")
                : (isNightNow ? L("Boss Rồng Đã Mở!", "Dragon Boss Live!") : L("Thời khắc hiện tại:", "Current Time:"));
            GUI.Label(new Rect(bossCardX + 4f, bossCardY + 40f * hudScale, bossCardW - 8f, 16f * hudScale), bossStatusLine, _guiHintStyle);
            GUI.color = (isMap2Now || isNightNow) ? new Color(1.0f, 0.56f, 0.38f) : new Color(0.98f, 0.86f, 0.42f);
            GUI.Label(new Rect(bossCardX + 4f, bossCardY + 55f * hudScale, bossCardW - 8f, 16f * hudScale), $"⏱ {skyState}", _guiHintStyle);

            // Nút vàng kim "Tham Gia »" (Dịch chuyển thẳng tới Đấu Trường Boss!)
            Rect bossJoinRect = new Rect(bossCardX + 8f * hudScale, bossCardY + 76f * hudScale, bossCardW - 16f * hudScale, 28f * hudScale);
            DrawRoundedBox(new Rect(bossJoinRect.x - 1f, bossJoinRect.y - 1f, bossJoinRect.width + 2f, bossJoinRect.height + 2f), new Color(1.0f, 0.92f, 0.48f, 0.98f));
            DrawRoundedBox(bossJoinRect, new Color(0.94f, 0.68f, 0.14f, 0.98f));
            GUI.color = new Color(0.12f, 0.06f, 0.02f);
            _guiSwitchStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(11.5f * hudScale));
            GUI.Label(bossJoinRect, L("Tham Gia »", "Join »"), _guiSwitchStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(bossJoinRect, ""))
            {
                _pointerUsedByUI = true;
                TeleportToDragonBossArena();
            }

            // 2 nút phụ mini gọn xinh ngay đáy thẻ Đấu Boss: Đổi Hệ (R) & Đổi Trời (T)
            float miniBtnY = bossCardY + 110f * hudScale;
            float miniBtnH = 25f * hudScale;
            float miniBtnW = (bossCardW - 20f * hudScale) * 0.5f;
            Rect miniClassRect = new Rect(bossCardX + 8f * hudScale, miniBtnY, miniBtnW, miniBtnH);
            Rect miniSkyRect = new Rect(miniClassRect.xMax + 4f * hudScale, miniBtnY, miniBtnW, miniBtnH);

            DrawRoundedBox(miniClassRect, new Color(0.18f, 0.14f, 0.34f, 0.94f));
            GUI.color = new Color(1.0f, 0.88f, 0.40f);
            _guiSwitchStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(9.8f * hudScale));
            GUI.Label(miniClassRect, L("Đổi Hệ", "Class"), _guiSwitchStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(miniClassRect, ""))
            {
                _pointerUsedByUI = true;
                CycleHeroClass();
            }

            DrawRoundedBox(miniSkyRect, isNightNow ? new Color(0.10f, 0.18f, 0.42f, 0.94f) : new Color(0.16f, 0.28f, 0.46f, 0.94f));
            GUI.color = isNightNow ? new Color(0.72f, 0.90f, 1.0f) : new Color(1.0f, 0.90f, 0.50f);
            GUI.Label(miniSkyRect, L("Trời (T)", "Sky (T)"), _guiSwitchStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(miniSkyRect, ""))
            {
                _pointerUsedByUI = true;
                CycleSkyTimeOfDay();
            }
            GUI.color = Color.white;

            // === 5. HAI NÚT TRÒN VIỀN VÀNG KIM XẾP DỌC DƯỚI AVATAR: "Túi Đồ" & "Kỹ Năng" (TÁCH BIỆT VỚI CỘT QUEST TRACKER) ===
            Vector2 wardrobeBtnCenter = new Vector2(52f * hudScale, 136f * hudScale);
            float wardrobeBtnR = 30f * hudScale;
            DrawCircle(wardrobeBtnCenter, wardrobeBtnR + 3f, new Color(1.0f, 0.82f, 0.26f, 0.96f));
            DrawCircle(wardrobeBtnCenter, wardrobeBtnR, new Color(0.22f, 0.10f, 0.34f, 0.94f));
            GUI.color = new Color(0.98f, 0.94f, 1.0f);
            _guiSwitchStyle.fontSize = Mathf.Max(15, Mathf.RoundToInt(19 * hudScale));
            GUI.Label(new Rect(wardrobeBtnCenter.x - wardrobeBtnR, wardrobeBtnCenter.y - wardrobeBtnR - 4f * hudScale, wardrobeBtnR * 2f, wardrobeBtnR * 1.45f), "🎒", _guiSwitchStyle);
            GUI.color = new Color(1.0f, 0.95f, 0.82f);
            _guiSwitchStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.5f * hudScale));
            GUI.Label(new Rect(wardrobeBtnCenter.x - wardrobeBtnR, wardrobeBtnCenter.y + 6f * hudScale, wardrobeBtnR * 2f, 17f * hudScale), L("Túi Đồ", "Bag"), _guiSwitchStyle);

            if (_stats != null && _stats.HasUnreadWardrobeItems)
            {
                Vector2 wBadgeCenter = wardrobeBtnCenter + new Vector2(wardrobeBtnR * 0.72f, -wardrobeBtnR * 0.72f);
                DrawRedNotificationDot(wBadgeCenter, 8.5f * hudScale, _stats.unreadWardrobeItems, hudScale);
            }

            Rect wardrobeHitRect = new Rect(wardrobeBtnCenter.x - wardrobeBtnR, wardrobeBtnCenter.y - wardrobeBtnR, wardrobeBtnR * 2f, wardrobeBtnR * 2f);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(wardrobeHitRect, ""))
            {
                _pointerUsedByUI = true;
                ToggleWardrobe();
            }

            Vector2 skillPanelBtnCenter = new Vector2(52f * hudScale, 212f * hudScale);
            float skillPanelBtnR = 30f * hudScale;
            DrawCircle(skillPanelBtnCenter, skillPanelBtnR + 3f, new Color(1.0f, 0.82f, 0.26f, 0.96f));
            DrawCircle(skillPanelBtnCenter, skillPanelBtnR, new Color(0.20f, 0.12f, 0.36f, 0.94f));
            GUI.color = new Color(1.0f, 0.95f, 0.86f);
            _guiSwitchStyle.fontSize = Mathf.Max(15, Mathf.RoundToInt(19 * hudScale));
            GUI.Label(new Rect(skillPanelBtnCenter.x - skillPanelBtnR, skillPanelBtnCenter.y - skillPanelBtnR - 4f * hudScale, skillPanelBtnR * 2f, skillPanelBtnR * 1.45f), "⚔", _guiSwitchStyle);
            GUI.color = new Color(1.0f, 0.95f, 0.82f);
            _guiSwitchStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.5f * hudScale));
            GUI.Label(new Rect(skillPanelBtnCenter.x - skillPanelBtnR, skillPanelBtnCenter.y + 6f * hudScale, skillPanelBtnR * 2f, 17f * hudScale), L("Kỹ Năng", "Skills"), _guiSwitchStyle);

            if (_stats != null && _stats.CanAffordAnyUpgrade())
            {
                Vector2 badgeCenter = skillPanelBtnCenter + new Vector2(skillPanelBtnR * 0.72f, -skillPanelBtnR * 0.72f);
                DrawRedNotificationDot(badgeCenter, 8.5f * hudScale, 0, hudScale);
            }

            Rect skillPanelHitRect = new Rect(skillPanelBtnCenter.x - skillPanelBtnR, skillPanelBtnCenter.y - skillPanelBtnR, skillPanelBtnR * 2f, skillPanelBtnR * 2f);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(skillPanelHitRect, ""))
            {
                _pointerUsedByUI = true;
                ToggleSkillPanel();
            }
            GUI.color = Color.white;
        }

        private void DrawDragonEchoX2BadgeOnButton(Vector2 center, float radius, float uiScale, float pulse)
        {
            // Viền hào quang vàng-cam nhấp nháy bao quanh nút chiêu
            DrawRing(center, radius + 4.5f * uiScale, new Color(1.0f, 0.78f, 0.16f, 0.96f * pulse));
            DrawRing(center, radius + 7.5f * uiScale, new Color(1.0f, 0.36f, 0.08f, 0.65f * pulse));

            // Huy hiệu tròn "x2" góc trên-phải nút
            Vector2 badgePos = center + new Vector2(radius * 0.74f, -radius * 0.74f);
            float badgeR = (12.5f + 1.4f * pulse) * uiScale;
            DrawCircle(badgePos, badgeR + 2f * uiScale, new Color(1.0f, 0.95f, 0.55f, 0.95f * pulse));
            DrawCircle(badgePos, badgeR, new Color(0.95f, 0.26f, 0.06f, 0.98f));
            GUI.color = new Color(1.0f, 0.98f, 0.78f, 1f);
            _guiSwitchStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.5f * uiScale));
            GUI.Label(new Rect(badgePos.x - badgeR, badgePos.y - badgeR, badgeR * 2f, badgeR * 2f), "x2", _guiSwitchStyle);
            GUI.color = Color.white;
        }

        private void DrawSkillCooldownOverlay(Vector2 center, float radius, float cd, float maxCd, float uiScale)
        {
            if (cd <= 0.01f) return;
            float ratio = maxCd > 0.01f ? Mathf.Clamp01(cd / maxCd) : 0f;
            DrawCircle(center, radius * 0.94f, new Color(0.02f, 0.04f, 0.09f, 0.68f));
            DrawRadialCountdownRing(center, radius * 0.96f, ratio, new Color(1.0f, 0.84f, 0.28f, 0.96f), 3.6f * uiScale);

            string cdTxt = cd >= 1f ? $"{cd:0.0}s" : $"{cd:0.0}s";
            _guiActionBtnStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(16f * uiScale));
            Rect r = new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f);
            GUI.color = new Color(0f, 0f, 0f, 0.92f);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), cdTxt, _guiActionBtnStyle);
            GUI.color = new Color(1.0f, 0.95f, 0.78f, 1f);
            GUI.Label(r, cdTxt, _guiActionBtnStyle);
            GUI.color = Color.white;
        }

        private void DrawSkillJoystickButton(
            Vector2 center,
            float radius,
            Vector2 aimInput,
            bool isDragging,
            bool alwaysShowJoystickRim,
            float dragTrackScale,
            Color fillCol,
            Color rimCol,
            string label,
            int fontSize,
            float uiScale,
            Texture2D iconTex = null)
        {
            if (isDragging || alwaysShowJoystickRim)
            {
                float trackR = isDragging ? radius * dragTrackScale : radius * 1.32f;
                float bgAlpha = isDragging ? 0.34f : 0.16f;
                float ringAlpha = isDragging ? 0.88f : 0.45f;
                DrawCircle(center, trackR, new Color(0.06f, 0.08f, 0.14f, bgAlpha));
                DrawRing(center, trackR, new Color(rimCol.r, rimCol.g, rimCol.b, ringAlpha));

                // 4 vạch định hướng 360° quanh Joystick chiêu
                float tickR = (isDragging ? 3.8f : 2.8f) * uiScale;
                Color tickCol = new Color(rimCol.r, rimCol.g, rimCol.b, isDragging ? 0.90f : 0.50f);
                DrawCircle(center + new Vector2(0f, -trackR * 0.86f), tickR, tickCol);
                DrawCircle(center + new Vector2(0f, trackR * 0.86f), tickR, tickCol);
                DrawCircle(center + new Vector2(-trackR * 0.86f, 0f), tickR, tickCol);
                DrawCircle(center + new Vector2(trackR * 0.86f, 0f), tickR, tickCol);
            }

            Vector2 knobCenter = center;
            if (isDragging)
            {
                float maxKnobOffset = radius * dragTrackScale * 0.62f;
                knobCenter = center + new Vector2(aimInput.x, -aimInput.y) * maxKnobOffset;
                if (aimInput.sqrMagnitude >= 0.04f)
                {
                    for (int s = 1; s <= 3; s++)
                    {
                        Vector2 dotPos = Vector2.Lerp(center, knobCenter, s / 4f);
                        DrawCircle(dotPos, 3.6f * uiScale, new Color(rimCol.r, rimCol.g, rimCol.b, 0.72f));
                    }
                }
            }

            float knobRadius = isDragging ? radius * 0.86f : radius;
            DrawActionCircleButton(knobCenter, knobRadius, fillCol, rimCol, label, fontSize, iconTex);
        }

        private GUIStyle _guiBoxStyle;
        private GUIStyle _guiHintStyle;
        private GUIStyle _guiZoneStyle;
        private GUIStyle _guiChargeStyle;
        private GUIStyle _guiStatusStyle;
        private GUIStyle _guiBannerStyle;
        private GUIStyle _guiSwitchStyle;
        private GUIStyle _guiActionBtnStyle;

        private void EnsureGuiStyles()
        {
            if (_guiBoxStyle == null)
            {
                Font uniFont = GameSettingsManager.GetUnicodeUiFont();
                _guiBoxStyle = new GUIStyle(GUI.skin.box) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, font = uniFont };
                _guiHintStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleCenter, font = uniFont };
                _guiZoneStyle = new GUIStyle(GUI.skin.box) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, font = uniFont };
                _guiChargeStyle = new GUIStyle(GUI.skin.label) { fontSize = 19, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, font = uniFont };
                _guiStatusStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, font = uniFont };
                _guiBannerStyle = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, font = uniFont };
                _guiSwitchStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, font = uniFont };
                _guiActionBtnStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, font = uniFont };
            }
        }

        private void DrawCircle(Vector2 center, float radius, Color col)
        {
            if (_circleTex == null) return;
            GUI.color = col;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), _circleTex);
            GUI.color = Color.white;
        }

        private void DrawRing(Vector2 center, float radius, Color col)
        {
            if (_ringTex == null) return;
            GUI.color = col;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), _ringTex);
            GUI.color = Color.white;
        }

        private void DrawRedNotificationDot(Vector2 center, float radius, int count, float uiScale)
        {
            float pulse = 1f + Mathf.Sin(Time.unscaledTime * 6.5f) * 0.12f;
            float outerR = radius * (1.28f * pulse);
            DrawCircle(center, outerR, new Color(1.0f, 0.16f, 0.16f, 0.34f));
            DrawCircle(center, radius, new Color(0.96f, 0.12f, 0.14f, 0.98f));
            DrawRing(center, radius, new Color(1.0f, 0.95f, 0.95f, 0.96f));
            if (count > 1)
            {
                string txt = count > 9 ? "9+" : count.ToString();
                GUI.color = Color.white;
                _guiHintStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10f * uiScale));
                GUI.Label(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), txt, _guiHintStyle);
            }
            GUI.color = Color.white;
        }

        private void DrawRadialCountdownRing(Vector2 center, float radius, float remainRatio, Color ringCol, float dotRadius)
        {
            if (_circleTex == null) return;
            remainRatio = Mathf.Clamp01(remainRatio);
            const int totalSteps = 56;

            // Vòng nền mờ phía sau để nhìn rõ quỹ đạo chạy ngược
            DrawRing(center, radius, new Color(0.06f, 0.18f, 0.16f, 0.55f));

            int activeSteps = Mathf.CeilToInt(totalSteps * remainRatio);
            for (int i = 0; i < activeSteps; i++)
            {
                // Bắt đầu từ đỉnh 12h (-PI/2) và thu ngược dần về đỉnh 12h theo chiều ngược kim đồng hồ!
                float t = i / (float)totalSteps;
                float ang = -Mathf.PI * 0.5f - t * Mathf.PI * 2f;
                Vector2 p = center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radius;
                DrawCircle(p, dotRadius, ringCol);
            }
            // Điểm sáng dẫn đầu ở mũi vòng xanh đang chạy ngược
            if (activeSteps > 0)
            {
                float headAng = -Mathf.PI * 0.5f - remainRatio * Mathf.PI * 2f;
                Vector2 headP = center + new Vector2(Mathf.Cos(headAng), Mathf.Sin(headAng)) * radius;
                DrawCircle(headP, dotRadius * 1.45f, Color.white);
            }
        }

        private void DrawActionCircleButton(Vector2 center, float radius, Color fillCol, Color rimCol, string label, int fontSize, Texture2D iconTex = null)
        {
            if (iconTex != null)
            {
                DrawCircle(center, radius, new Color(0.05f, 0.07f, 0.12f, 0.92f));
                float iconR = radius * 0.96f;
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(center.x - iconR, center.y - iconR, iconR * 2f, iconR * 2f), iconTex, ScaleMode.ScaleToFit, true);
                DrawRing(center, radius, rimCol);

                // Nhãn gọn dưới mép nút có bóng đen để ảnh button nổi bật rõ ràng mà vẫn đọc được tên chiêu/cooldown
                if (!string.IsNullOrEmpty(label))
                {
                    string cleanLabel = label.Replace("\n", " ");
                    _guiActionBtnStyle.fontSize = Mathf.Max(9, fontSize);
                    Rect lblRect = new Rect(center.x - radius * 1.15f, center.y + radius * 0.42f, radius * 2.3f, radius * 0.68f);
                    GUI.color = new Color(0f, 0f, 0f, 0.88f);
                    GUI.Label(new Rect(lblRect.x + 1f, lblRect.y + 1f, lblRect.width, lblRect.height), cleanLabel, _guiActionBtnStyle);
                    GUI.color = Color.white;
                    GUI.Label(lblRect, cleanLabel, _guiActionBtnStyle);
                }
                return;
            }

            DrawCircle(center, radius, fillCol);
            DrawRing(center, radius, rimCol);
            _guiActionBtnStyle.fontSize = Mathf.Max(10, fontSize);
            GUI.color = Color.white;
            GUI.Label(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), label, _guiActionBtnStyle);
        }

        #endregion

        private string GetCurrentZoneLabel(Vector3 pos)
        {
            float dist = Mathf.Sqrt(pos.x * pos.x + pos.z * pos.z);
            if (dist <= 44f) return L("KHU TRUNG TÂM — Quảng trường Anh Đào (80×80m)", "CENTER — Sakura Plaza (80×80m)");
            if (pos.x < -55f && pos.z < 55f) return L("RỪNG QUÁI — Bãi Bông Hoa Phun Lửa (120×120m)", "WEST FOREST — Flame Flora Camp (120×120m)");
            if (pos.z < -40f && pos.x > -50f && pos.x < 30f && pos.z > -125f) return L("KHU HỒ & SÔNG (80×100m)", "LAKE & RIVERS (80×100m)");
            if (pos.z < -40f && pos.x >= 20f) return L("BÃI QUÁI CẤP THẤP — Đất Đỏ & Skeleton (100×120m)", "RED MESA — Skeleton Camp (100×120m)");
            if (pos.z >= 55f && pos.x < 25f) return L("KHU NÚI & HANG TUYẾT — Hang Rồng (100×100m)", "SNOW PEAKS — Dragon Cavern (100×100m)");
            if (Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(92f, 116f)) <= 32f)
                return L("ĐẤU TRƯỜNG TINH THỂ TÍM — KHU BOSS", "AMETHYST ARENA — BOSS ZONE");
            if (pos.z >= 45f && pos.x >= 25f) return L("CAO NGUYÊN ĐÔNG BẮC — Vòm Đá & Lôi Đế (100×100m)", "NORTHEAST HIGHLAND — Thunder Emperor (100×100m)");
            return L("ĐẠI LỤC SHADERWING (512×512m)", "SHADERWING CONTINENT (512×512m)");
        }

        private void ToggleWardrobe()
        {
            if (Time.frameCount == _lastWardrobeToggleFrame) return;
            if (_isRidingDragon || _isChannelingMeteor || _isChannelingVanKiem) return;
            _lastWardrobeToggleFrame = Time.frameCount;

            _isWardrobeOpen = !_isWardrobeOpen;
            if (_stats != null) _stats.hideHud = _isWardrobeOpen;
            ResetMobileDragInputs();
            _isDraggingWardrobeRotate = false;
            _isDraggingWardrobeJoyMouse = false;
            _wardrobeJoyTouchId = -1;
            _wardrobeJoyInput = Vector2.zero;
            _wardrobeZoomTilt = 0f;

            if (_isWardrobeOpen)
            {
                if (_stats != null) _stats.MarkWardrobeSeen();
                _wardrobeSavedRot = transform.rotation;
                _wardrobeYawOffset = 0f;
                // Đặt tư thế đứng thẳng đẹp mắt để ngắm đồ
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
                if (_headPivot != null) _headPivot.localRotation = Quaternion.identity;
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(0f, 0f, -6f);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(0f, 0f, 6f);
                if (_leftLegPivot != null) _leftLegPivot.localRotation = Quaternion.identity;
                if (_rightLegPivot != null) _rightLegPivot.localRotation = Quaternion.identity;

                if (_wardrobePreviewLight == null)
                {
                    _wardrobePreviewLight = new GameObject("__WardrobeStudioLight");
                    _wardrobePreviewLight.hideFlags = HideFlags.DontSave;
                    var l = _wardrobePreviewLight.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.color = new Color(1.0f, 0.98f, 0.95f);
                    l.range = 10f;
                    l.intensity = 4.6f; // Soi sáng rõ chi tiết quần áo 3D cả khi đang là ban đêm!
                    l.shadows = LightShadows.None;
                }
                _wardrobePreviewLight.SetActive(true);
            }
            else
            {
                transform.rotation = _wardrobeSavedRot;
                if (_wardrobePreviewLight != null) _wardrobePreviewLight.SetActive(false);
                _wardrobe.Save();
            }
        }

        private void GetWardrobeJoystickLayout(out Vector2 joyCenter, out float joyRadius, out float uiScale)
        {
            float sw = Screen.width;
            float sh = Screen.height;
            uiScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.72f, 1.30f);
            float previewX = 18f * uiScale;
            float previewY = 18f * uiScale;
            float previewH = sh - 36f * uiScale;
            joyRadius = 52f * uiScale;
            joyCenter = new Vector2(previewX + joyRadius + 24f * uiScale, previewY + previewH - joyRadius - 26f * uiScale);
        }

        private void UpdateWardrobePreviewMode()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    GUIUtility.keyboardControl = 0;
                    ToggleWardrobe();
                    return;
                }
                if (kb.cKey.wasPressedThisFrame && GUIUtility.keyboardControl == 0)
                {
                    ToggleWardrobe();
                    return;
                }
            }

            GetWardrobeJoystickLayout(out Vector2 joyCenter, out float joyR, out float _);
            if (!_isDraggingWardrobeJoyMouse)
                _wardrobeJoyInput = Vector2.zero;

            // 1. Xử lý Joystick Tủ Đồ & kéo xoay trực tiếp bằng cảm ứng đa điểm trên Mobile
            var ts = Touchscreen.current;
            if (ts != null)
            {
                for (int i = 0; i < ts.touches.Count; i++)
                {
                    var touch = ts.touches[i];
                    int tid = touch.touchId.ReadValue();
                    var phase = touch.phase.ReadValue();
                    Vector2 sp = touch.position.ReadValue();
                    Vector2 guiPos = new Vector2(sp.x, Screen.height - sp.y);

                    if (phase == UnityEngine.InputSystem.TouchPhase.Began)
                    {
                        if (_wardrobeJoyTouchId == -1 && Vector2.Distance(guiPos, joyCenter) <= joyR * 1.45f)
                            _wardrobeJoyTouchId = tid;
                    }

                    if (tid == _wardrobeJoyTouchId)
                    {
                        if (phase == UnityEngine.InputSystem.TouchPhase.Ended || phase == UnityEngine.InputSystem.TouchPhase.Canceled)
                        {
                            _wardrobeJoyTouchId = -1;
                        }
                        else
                        {
                            Vector2 delta = guiPos - joyCenter;
                            Vector2 norm = delta / Mathf.Max(1f, joyR);
                            if (norm.sqrMagnitude > 1f) norm.Normalize();
                            _wardrobeJoyInput = new Vector2(norm.x, -norm.y);
                        }
                    }
                    else if (touch.press.isPressed && sp.x < Screen.width * 0.44f)
                    {
                        Vector2 delta = touch.delta.ReadValue();
                        _wardrobeYawOffset -= delta.x * 0.55f;
                    }
                }
            }

            // Áp dụng Joystick Tủ Đồ: Trái/Phải = xoay nhân vật 360°, Lên/Xuống = Zoom cận cảnh Mũ/Băng Đô <-> Toàn Thân!
            if (_wardrobeJoyInput.sqrMagnitude > 0.01f)
            {
                _wardrobeYawOffset -= _wardrobeJoyInput.x * 165f * Time.deltaTime;
                _wardrobeZoomTilt = Mathf.Clamp(_wardrobeZoomTilt + _wardrobeJoyInput.y * 1.35f * Time.deltaTime, -0.6f, 1.0f);
            }

            // Xoay nhân vật theo góc ngắm 360°
            transform.rotation = _wardrobeSavedRot * Quaternion.Euler(0f, _wardrobeYawOffset, 0f);

            // Đưa Camera Chính mượt mà ra phía TRƯỚC MẶT nhân vật — căn khung toàn thân từ đầu tới chân + đôi cánh thật rõ giữa khoảng trống bên trái Túi Đồ!
            if (_camTransform != null)
            {
                // Căn camera CHÍNH GIỮA màn hình (kiểu mở Balo trong trận PUBG: Trái = Balo, Giữa = Nhân vật 3D, Phải = Đang Mặc)
                float dist = _wardrobeZoomTilt >= 0f
                    ? Mathf.Lerp(4.55f, 2.25f, _wardrobeZoomTilt)
                    : Mathf.Lerp(4.55f, 5.65f, -_wardrobeZoomTilt / 0.6f);
                float camY = Mathf.Lerp(1.44f, 1.88f, (_wardrobeZoomTilt + 0.6f) / 1.6f);
                float lookY = Mathf.Lerp(1.16f, 1.62f, (_wardrobeZoomTilt + 0.6f) / 1.6f);

                Vector3 baseFwd = _wardrobeSavedRot * Vector3.forward;
                Vector3 camTarget = transform.position + baseFwd * dist + Vector3.up * camY;
                Vector3 lookTarget = transform.position + Vector3.up * lookY;

                _camTransform.position = Vector3.Lerp(_camTransform.position, camTarget, 10f * Time.deltaTime);
                _camTransform.rotation = Quaternion.Slerp(_camTransform.rotation, Quaternion.LookRotation((lookTarget - _camTransform.position).normalized), 12f * Time.deltaTime);

                if (_wardrobePreviewLight != null)
                    _wardrobePreviewLight.transform.position = transform.position + baseFwd * 2.2f + Vector3.up * 2.1f;
            }
        }

        private void ApplyWardrobeChange()
        {
            _wardrobe.Save();
            BuildCharacterForClass(currentClass);
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(0f, 0f, -6f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(0f, 0f, 6f);
        }

        private void EnsureRoundedBoxTex()
        {
            if (_roundedBoxTex != null) return;
            const int sz = 48;
            const float rad = 10f;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[sz * sz];
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(rad - x, x - (sz - 1 - rad)));
                    float dy = Mathf.Max(0f, Mathf.Max(rad - y, y - (sz - 1 - rad)));
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(rad - d + 0.5f);
                    px[y * sz + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _roundedBoxTex = tex;
        }

        private void DrawRoundedBox(Rect rect, Color col)
        {
            EnsureRoundedBoxTex();
            GUI.color = col;
            GUI.DrawTexture(rect, _roundedBoxTex, ScaleMode.StretchToFill);
            GUI.color = Color.white;
        }

        private void DrawShirtIcon(Rect r, Color mainCol, Color trimCol)
        {
            float cx = r.x + r.width * 0.5f;
            float cy = r.y + r.height * 0.46f;
            float w = r.width * 0.44f;
            float h = r.height * 0.46f;
            // Thân áo + 2 tay áo + cổ áo
            DrawRoundedBox(new Rect(cx - w * 0.5f, cy - h * 0.45f, w, h), mainCol);
            DrawRoundedBox(new Rect(cx - w * 0.88f, cy - h * 0.45f, w * 0.42f, h * 0.46f), trimCol);
            DrawRoundedBox(new Rect(cx + w * 0.46f, cy - h * 0.45f, w * 0.42f, h * 0.46f), trimCol);
            DrawRoundedBox(new Rect(cx - w * 0.22f, cy - h * 0.48f, w * 0.44f, h * 0.14f), new Color(0.10f, 0.12f, 0.20f, 0.9f));
            DrawRoundedBox(new Rect(cx - w * 0.50f, cy + h * 0.28f, w, h * 0.14f), trimCol);
        }

        private void DrawPantsIcon(Rect r, Color mainCol, Color beltCol)
        {
            float cx = r.x + r.width * 0.5f;
            float cy = r.y + r.height * 0.47f;
            float w = r.width * 0.44f;
            float h = r.height * 0.48f;
            // Đai quần + 2 ống quần
            DrawRoundedBox(new Rect(cx - w * 0.5f, cy - h * 0.48f, w, h * 0.20f), beltCol);
            DrawRoundedBox(new Rect(cx - w * 0.48f, cy - h * 0.30f, w * 0.42f, h * 0.78f), mainCol);
            DrawRoundedBox(new Rect(cx + w * 0.06f, cy - h * 0.30f, w * 0.42f, h * 0.78f), mainCol);
        }

        private void DrawSwordIcon(Rect r, Color bladeCol, Color guardCol)
        {
            float cx = r.x + r.width * 0.5f;
            float cy = r.y + r.height * 0.48f;
            float s = Mathf.Min(r.width, r.height);
            // Mũi kiếm & lưỡi kiếm phát sáng
            DrawRoundedBox(new Rect(cx - s * 0.055f, cy - s * 0.32f, s * 0.11f, s * 0.42f), bladeCol);
            DrawRoundedBox(new Rect(cx - s * 0.022f, cy - s * 0.30f, s * 0.044f, s * 0.38f), new Color(0.95f, 0.99f, 1.0f, 0.92f));
            // Chắn tay kiếm (Guard)
            DrawRoundedBox(new Rect(cx - s * 0.18f, cy + s * 0.07f, s * 0.36f, s * 0.075f), guardCol);
            // Chuôi kiếm + đầu chuôi ngọc
            DrawRoundedBox(new Rect(cx - s * 0.042f, cy + s * 0.14f, s * 0.084f, s * 0.14f), new Color(0.18f, 0.22f, 0.34f, 0.96f));
            DrawCircle(new Vector2(cx, cy + s * 0.28f), s * 0.055f, guardCol);
        }

        private void DrawDragonIcon(Rect r, Color scaleCol, Color flameCol)
        {
            float cx = r.x + r.width * 0.5f;
            float cy = r.y + r.height * 0.48f;
            float s = Mathf.Min(r.width, r.height);
            // Vầng hào quang rồng phía sau
            DrawCircle(new Vector2(cx, cy), s * 0.26f, new Color(flameCol.r, flameCol.g, flameCol.b, 0.22f));
            // 2 sừng rồng vàng vươn lên
            DrawRoundedBox(new Rect(cx - s * 0.16f, cy - s * 0.28f, s * 0.075f, s * 0.18f), flameCol);
            DrawRoundedBox(new Rect(cx + s * 0.085f, cy - s * 0.28f, s * 0.075f, s * 0.18f), flameCol);
            // Bờm rồng & đầu rồng chính
            DrawRoundedBox(new Rect(cx - s * 0.22f, cy - s * 0.14f, s * 0.44f, s * 0.24f), scaleCol);
            // Mõm rồng phía dưới
            DrawRoundedBox(new Rect(cx - s * 0.14f, cy + s * 0.04f, s * 0.28f, s * 0.16f), scaleCol * 1.15f);
            // Đôi mắt rồng phát sáng rực
            DrawRoundedBox(new Rect(cx - s * 0.14f, cy - s * 0.06f, s * 0.09f, s * 0.055f), flameCol);
            DrawRoundedBox(new Rect(cx + s * 0.05f, cy - s * 0.06f, s * 0.09f, s * 0.055f), flameCol);
            // Râu rồng 2 bên
            DrawRoundedBox(new Rect(cx - s * 0.26f, cy + s * 0.08f, s * 0.11f, s * 0.045f), flameCol);
            DrawRoundedBox(new Rect(cx + s * 0.15f, cy + s * 0.08f, s * 0.11f, s * 0.045f), flameCol);
        }

        private static readonly string[] InventoryTabNames = { "⊞ Tất Cả", "⛨ Áo", "⧗ Quần", "🥾 Giày", "⚔ Vũ Khí", "✦ Khác" };
        private static readonly string[] InventoryTabNamesEn = { "⊞ All", "⛨ Armor", "⧗ Pants", "🥾 Boots", "⚔ Weapons", "✦ Other" };

        private enum InventoryIconKind { Shirt, Pants, Sword, Dragon }

        private struct InventorySlotItem
        {
            public string Name;
            public string StatusLabel;
            public string StatShort;
            public string StatDetail;
            public int CategoryTab; // 1=Áo, 2=Quần, 3=Giày, 4=Vũ Khí, 5=Khác (Kim cương đỏ, Cánh, vật phẩm nâng cấp...)
            public InventoryIconKind IconKind;
            public Color PrimaryCol;
            public Color AccentCol;
            public Texture2D CustomIcon;
            public bool IsRedMythic;
            public bool IsRedDiamondStack;
            public string RedItemUid;
            public RedItemKind RedKind;
            public int RedStars;
        }

        private void DrawWardrobeUI()
        {
            float sw = Screen.width;
            float sh = Screen.height;
            float uiScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.72f, 1.30f);

            if (_wardrobeAutoRotate && !_isDraggingWardrobeRotate)
                _wardrobeYawOffset += 38f * Time.deltaTime;

            // 1. NỬA TRÁI: Kéo trực tiếp lên vùng nhân vật 3D để xoay 360° tự do
            Event ev = Event.current;
            // === BỐ CỤC 3 CỘT CHUẨN MỞ BALO TRONG TRẬN PUBG ===
            // - Cột TRÁI (33%): Balo / Túi Đồ (nền kính tối bán trong suốt)
            // - Khu GIỮA (44%): Nhân vật 3D đứng chính giữa màn hình + dải Chỉ Số mảnh trên đầu + 3 nút Xoay/Zoom/Thời Trang dưới chân
            // - Cột PHẢI (23%): 5 thẻ Trang Bị Đang Mặc to rõ (Vũ Khí, Áo, Quần, Giày, Cánh) + nút [X] tháo nhanh & đóng
            float outerPad = 14f * uiScale;
            float topBarY = 12f * uiScale;
            float panelW = Mathf.Clamp(sw * 0.33f, 290f * uiScale, 430f * uiScale);
            float panelX = outerPad;
            float panelY = 52f * uiScale;
            float panelH = sh - panelY - outerPad;
            float pad = 12f * uiScale;

            float equipColW = Mathf.Clamp(sw * 0.23f, 215f * uiScale, 280f * uiScale);
            float equipColX = sw - equipColW - outerPad;
            float equipColY = panelY;
            float equipColH = panelH;

            float midLeftX = panelX + panelW + 10f * uiScale;
            float midRightX = equipColX - 10f * uiScale;
            float midCenterX = (midLeftX + midRightX) * 0.5f;
            float midW = Mathf.Max(160f * uiScale, midRightX - midLeftX);

            if (ev != null && ev.button == 0)
            {
                Vector2 mp = ev.mousePosition;
                bool inCenterPreviewZone = mp.x >= midLeftX && mp.x <= midRightX && mp.y > 56f * uiScale && mp.y < sh - 96f * uiScale;
                if (ev.type == EventType.MouseDown && inCenterPreviewZone)
                {
                    _isDraggingWardrobeRotate = true;
                    _wardrobeAutoRotate = false;
                    _wardrobeLastDragPos = mp;
                    ev.Use();
                }
                else if (ev.type == EventType.MouseDrag && _isDraggingWardrobeRotate)
                {
                    float dx = mp.x - _wardrobeLastDragPos.x;
                    _wardrobeLastDragPos = mp;
                    _wardrobeYawOffset -= dx * 0.65f;
                    ev.Use();
                }
                else if (ev.type == EventType.MouseUp && _isDraggingWardrobeRotate)
                {
                    _isDraggingWardrobeRotate = false;
                    ev.Use();
                }
            }

            // 1a. 3 NÚT TRÒN CĂN CHÍNH GIỮA DƯỚI CHÂN NHÂN VẬT: Xoay 360° | Zoom | Thời Trang
            float cBtnR = 23f * uiScale;
            float cBtnY = sh - 48f * uiScale;
            float cBtnGap = 72f * uiScale;
            float cBtnStartX = midCenterX - cBtnGap;

            string[] cLabels = { L("Xoay 360°", "Rotate 360°"), "Zoom", L("Thời Trang", "Fashion") };
            string[] cIcons = { "◎", "🔍", "✦" };
            bool[] cActives = { _wardrobeAutoRotate, _wardrobeZoomTilt > 0.35f, _wardrobeTabIndex == 5 };
            for (int b = 0; b < 3; b++)
            {
                Vector2 center = new Vector2(cBtnStartX + b * cBtnGap, cBtnY);
                DrawCircle(center, cBtnR + 2f, cActives[b] ? new Color(1.0f, 0.84f, 0.28f, 0.98f) : new Color(0.76f, 0.64f, 0.32f, 0.72f));
                DrawCircle(center, cBtnR, cActives[b] ? new Color(0.28f, 0.16f, 0.08f, 0.92f) : new Color(0.06f, 0.07f, 0.14f, 0.84f));

                GUI.color = cActives[b] ? new Color(1.0f, 0.90f, 0.36f) : new Color(0.98f, 0.88f, 0.64f);
                _guiSwitchStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(15.5f * uiScale));
                GUI.Label(new Rect(center.x - cBtnR, center.y - cBtnR, cBtnR * 2f, cBtnR * 2f), cIcons[b], _guiSwitchStyle);

                GUI.color = new Color(0.95f, 0.92f, 0.85f);
                _guiHintStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.5f * uiScale));
                GUI.Label(new Rect(center.x - 40f * uiScale, center.y + cBtnR + 2f, 80f * uiScale, 16f * uiScale), cLabels[b], _guiHintStyle);

                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(new Rect(center.x - cBtnR, center.y - cBtnR, cBtnR * 2f, cBtnR * 2f), ""))
                {
                    if (b == 0)
                        _wardrobeAutoRotate = !_wardrobeAutoRotate;
                    else if (b == 1)
                        _wardrobeZoomTilt = _wardrobeZoomTilt > 0.35f ? 0f : 0.75f;
                    else
                    {
                        _wardrobeTabIndex = _wardrobeTabIndex == 5 ? 0 : 5;
                        _wardrobeSelectedSlot = -1;
                        _wardrobeScrollPos = Vector2.zero;
                    }
                }
            }
            GUI.color = Color.white;

            // 1b. DẢI CHỈ SỐ NHÂN VẬT THU GỌN PHÍA TRÊN ĐẦU NHÂN VẬT (kiểu thanh trạng thái gọn trên cùng trong PUBG, không che mặt/cánh!)
            if (_stats != null)
            {
                float statBarW = Mathf.Min(midW + 30f * uiScale, 460f * uiScale);
                float statBarH = 34f * uiScale;
                float statBarX = midCenterX - statBarW * 0.5f;
                float statBarY = topBarY;

                DrawRoundedBox(new Rect(statBarX - 1.5f, statBarY - 1.5f, statBarW + 3f, statBarH + 3f), new Color(0.88f, 0.72f, 0.30f, 0.78f));
                DrawRoundedBox(new Rect(statBarX, statBarY, statBarW, statBarH), new Color(0.05f, 0.06f, 0.12f, 0.86f));

                _guiHintStyle.alignment = TextAnchor.MiddleCenter;
                _guiHintStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.5f * uiScale));
                GUI.color = new Color(1.0f, 0.90f, 0.56f);
                string compactStats = $"⚔ {Mathf.RoundToInt(_stats.currentAttack):N0}   •   ❤ {Mathf.RoundToInt(_stats.maxHp):N0}   •   🛡 {Mathf.RoundToInt(_stats.currentArmor):N0}   •   ✦ {Mathf.RoundToInt(_stats.CurrentCritChance * 100f)}%";
                GUI.Label(new Rect(statBarX + 8f, statBarY, statBarW - 16f, statBarH), compactStats, _guiHintStyle);
                GUI.color = Color.white;
            }

            // 1c. THANH TIỀN TỆ (VÀNG / KIM CƯƠNG XANH / PHÁP CHÂU) GỌN GÀNG TRÊN CỘT PHẢI + NÚT ĐÓNG [✕]
            if (_stats != null)
            {
                Texture2D gIco = RedLootInventory.GetGoldCoinIcon();
                Texture2D bIco = RedLootInventory.GetBlueDiamondIcon();
                Texture2D rIco = RedLootInventory.GetIcon(RedItemKind.RedDiamond);
                string gTxt = $"{_stats.goldCoins:N0}";
                string bTxt = $"{_stats.diamonds:N0}";
                string rTxt = $"x{RedLootInventory.RedDiamondCount}";

                _guiSwitchStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.5f * uiScale));
                bool prevWrap = _guiSwitchStyle.wordWrap;
                TextAnchor prevAlign = _guiSwitchStyle.alignment;
                _guiSwitchStyle.wordWrap = false;
                _guiSwitchStyle.alignment = TextAnchor.MiddleRight;

                float pH = 30f * uiScale;
                float pY = topBarY + 2f;
                float pGap = 6f * uiScale;
                float icoS = 20f * uiScale;
                float extraW = icoS + 18f * uiScale;

                float topCloseS = 30f * uiScale;
                float topCloseX = sw - outerPad - topCloseS;
                DrawRoundedBox(new Rect(topCloseX - 1f, pY - 1f, topCloseS + 2f, topCloseS + 2f), new Color(1.0f, 0.56f, 0.42f, 0.88f));
                DrawRoundedBox(new Rect(topCloseX, pY, topCloseS, topCloseS), new Color(0.84f, 0.18f, 0.20f, 0.96f));
                GUI.color = Color.white;
                _guiSwitchStyle.alignment = TextAnchor.MiddleCenter;
                GUI.Label(new Rect(topCloseX, pY, topCloseS, topCloseS), "✕", _guiSwitchStyle);
                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(new Rect(topCloseX, pY, topCloseS, topCloseS), ""))
                    ToggleWardrobe();
                _guiSwitchStyle.alignment = TextAnchor.MiddleRight;

                float rW = Mathf.Max(66f * uiScale, _guiSwitchStyle.CalcSize(new GUIContent(rTxt)).x + extraW);
                float bW = Mathf.Max(84f * uiScale, _guiSwitchStyle.CalcSize(new GUIContent(bTxt)).x + extraW);
                float gW = Mathf.Max(74f * uiScale, _guiSwitchStyle.CalcSize(new GUIContent(gTxt)).x + extraW);
                float rX = topCloseX - pGap - rW;
                float bX = rX - pGap - bW;
                float gX = bX - pGap - gW;

                DrawRoundedBox(new Rect(gX - 1f, pY - 1f, gW + 2f, pH + 2f), new Color(0.95f, 0.76f, 0.24f, 0.78f));
                DrawRoundedBox(new Rect(gX, pY, gW, pH), new Color(0.06f, 0.07f, 0.14f, 0.88f));
                GUI.color = Color.white;
                if (gIco != null) GUI.DrawTexture(new Rect(gX + 5f * uiScale, pY + (pH - icoS) * 0.5f, icoS, icoS), gIco, ScaleMode.ScaleToFit, true);
                GUI.color = new Color(1.0f, 0.88f, 0.30f);
                GUI.Label(new Rect(gX + icoS + 6f * uiScale, pY, gW - icoS - 12f * uiScale, pH), gTxt, _guiSwitchStyle);

                DrawRoundedBox(new Rect(bX - 1f, pY - 1f, bW + 2f, pH + 2f), new Color(0.32f, 0.86f, 1.0f, 0.78f));
                DrawRoundedBox(new Rect(bX, pY, bW, pH), new Color(0.06f, 0.07f, 0.14f, 0.88f));
                GUI.color = Color.white;
                if (bIco != null) GUI.DrawTexture(new Rect(bX + 5f * uiScale, pY + (pH - icoS) * 0.5f, icoS, icoS), bIco, ScaleMode.ScaleToFit, true);
                GUI.color = new Color(0.45f, 0.95f, 1.0f);
                GUI.Label(new Rect(bX + icoS + 6f * uiScale, pY, bW - icoS - 12f * uiScale, pH), bTxt, _guiSwitchStyle);

                DrawRoundedBox(new Rect(rX - 1f, pY - 1f, rW + 2f, pH + 2f), new Color(1.0f, 0.32f, 0.32f, 0.82f));
                DrawRoundedBox(new Rect(rX, pY, rW, pH), new Color(0.12f, 0.06f, 0.12f, 0.88f));
                GUI.color = Color.white;
                if (rIco != null) GUI.DrawTexture(new Rect(rX + 5f * uiScale, pY + (pH - icoS) * 0.5f, icoS, icoS), rIco, ScaleMode.ScaleToFit, true);
                GUI.color = new Color(1.0f, 0.42f, 0.44f);
                GUI.Label(new Rect(rX + icoS + 6f * uiScale, pY, rW - icoS - 12f * uiScale, pH), rTxt, _guiSwitchStyle);

                _guiSwitchStyle.wordWrap = prevWrap;
                _guiSwitchStyle.alignment = prevAlign;
                GUI.color = Color.white;
            }

            // 1d. CỘT PHẢI — 5 THẺ TRANG BỊ ĐANG MẶC KIỂU PUBG IN-MATCH (TO RÕ, CÓ VIỀN PHẨM CHẤT + THÔNG SỐ + NÚT [✕] THÁO NHANH!)
            {
                DrawRoundedBox(new Rect(equipColX - 2f, equipColY - 2f, equipColW + 4f, equipColH + 4f), new Color(0.86f, 0.70f, 0.28f, 0.75f));
                DrawRoundedBox(new Rect(equipColX, equipColY, equipColW, equipColH), new Color(0.05f, 0.06f, 0.12f, 0.84f));

                float eqHeaderH = 30f * uiScale;
                GUI.color = new Color(1.0f, 0.88f, 0.42f);
                _guiBannerStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(15.5f * uiScale));
                _guiBannerStyle.alignment = TextAnchor.MiddleLeft;
                GUI.Label(new Rect(equipColX + 12f * uiScale, equipColY + 6f * uiScale, equipColW - 24f * uiScale, eqHeaderH),
                    $"◆ {L("Đang Mặc", "Equipped")}", _guiBannerStyle);
                _guiBannerStyle.alignment = TextAnchor.MiddleCenter;

                GUI.color = new Color(0.92f, 0.72f, 0.26f, 0.35f);
                GUI.DrawTexture(new Rect(equipColX + 10f * uiScale, equipColY + eqHeaderH + 8f * uiScale, equipColW - 20f * uiScale, 1.2f), Texture2D.whiteTexture);

                RedEquipSlot[] pubgSlots =
                {
                    RedEquipSlot.Weapon,
                    RedEquipSlot.Armor,
                    RedEquipSlot.Pants,
                    RedEquipSlot.Boots,
                    RedEquipSlot.Wings
                };
                string[] pubgSlotNames =
                {
                    L("Vũ Khí", "Weapon"),
                    L("Áo Giáp", "Armor"),
                    L("Quần", "Pants"),
                    L("Giày", "Boots"),
                    L("Cánh", "Wings")
                };

                float eqStartY = equipColY + eqHeaderH + 16f * uiScale;
                float eqGap = 8f * uiScale;
                float eqAvailH = equipColH - (eqHeaderH + 26f * uiScale);
                float eqCardH = (eqAvailH - eqGap * 4f) / 5f;
                float eqCardW = equipColW - 20f * uiScale;
                float eqCardX = equipColX + 10f * uiScale;

                for (int s = 0; s < pubgSlots.Length; s++)
                {
                    RedEquipSlot slotType = pubgSlots[s];
                    RedItemInstance eqItem = slotType switch
                    {
                        RedEquipSlot.Weapon => RedLootInventory.GetEquippedWeaponForClass(currentClass),
                        RedEquipSlot.Armor => RedLootInventory.GetEquippedArmor(),
                        RedEquipSlot.Pants => RedLootInventory.GetEquippedPants(),
                        RedEquipSlot.Boots => RedLootInventory.GetEquippedBoots(),
                        RedEquipSlot.Wings => RedLootInventory.GetEquippedWings(),
                        _ => null
                    };

                    Rect er = new Rect(eqCardX, eqStartY + s * (eqCardH + eqGap), eqCardW, eqCardH);
                    bool hasEq = eqItem != null;
                    Color rCol = hasEq ? RedLootInventory.GetRarityColor(eqItem.rarity) : new Color(0.42f, 0.50f, 0.72f, 0.48f);

                    DrawRoundedBox(new Rect(er.x - 1.5f, er.y - 1.5f, er.width + 3f, er.height + 3f), rCol);
                    DrawRoundedBox(er, hasEq
                        ? new Color(rCol.r * 0.20f, rCol.g * 0.14f, rCol.b * 0.20f, 0.92f)
                        : new Color(0.06f, 0.08f, 0.15f, 0.82f));

                    float icoBox = Mathf.Min(er.height - 12f * uiScale, 54f * uiScale);
                    Rect icoR = new Rect(er.x + 8f * uiScale, er.y + (er.height - icoBox) * 0.5f, icoBox, icoBox);
                    DrawRoundedBox(icoR, new Color(0.04f, 0.05f, 0.10f, 0.85f));

                    if (hasEq)
                    {
                        Texture2D eqTex = RedLootInventory.GetIcon(eqItem.kind, eqItem.rarity, eqItem.styleVariant);
                        if (eqTex != null)
                        {
                            GUI.color = Color.white;
                            GUI.DrawTexture(new Rect(icoR.x + 3f, icoR.y + 3f, icoR.width - 6f, icoR.height - 6f), eqTex, ScaleMode.ScaleToFit, true);
                        }

                        float infoX = icoR.xMax + 8f * uiScale;
                        float xBtnS = 22f * uiScale;
                        float infoW = (er.xMax - xBtnS - 12f * uiScale) - infoX;

                        GUI.color = rCol;
                        _guiSwitchStyle.alignment = TextAnchor.MiddleLeft;
                        _guiSwitchStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.5f * uiScale));
                        GUI.Label(new Rect(infoX, er.y + 6f * uiScale, infoW, 18f * uiScale),
                            $"{pubgSlotNames[s]}  ★{eqItem.stars}", _guiSwitchStyle);

                        GUI.color = new Color(0.95f, 0.95f, 1.0f);
                        _guiHintStyle.alignment = TextAnchor.MiddleLeft;
                        _guiHintStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.5f * uiScale));
                        GUI.Label(new Rect(infoX, er.y + 26f * uiScale, infoW, 18f * uiScale),
                            RedLootInventory.GetItemShortTag(eqItem), _guiHintStyle);
                        _guiSwitchStyle.alignment = TextAnchor.MiddleCenter;
                        _guiHintStyle.alignment = TextAnchor.MiddleCenter;

                        Rect xDot = new Rect(er.xMax - xBtnS - 6f * uiScale, er.y + (er.height - xBtnS) * 0.5f, xBtnS, xBtnS);
                        DrawRoundedBox(xDot, new Color(0.84f, 0.18f, 0.22f, 0.94f));
                        GUI.color = Color.white;
                        _guiSwitchStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.5f * uiScale));
                        GUI.Label(xDot, "✕", _guiSwitchStyle);

                        GUI.color = new Color(1f, 1f, 1f, 0f);
                        if (GUI.Button(er, ""))
                        {
                            RedLootInventory.UnequipSlot(slotType, currentClass);
                            if (_stats != null) _stats.RecalculateDerivedStats(false);
                            BuildCharacterForClass(currentClass);
                        }
                    }
                    else
                    {
                        GUI.color = new Color(0.45f, 0.52f, 0.68f, 0.60f);
                        _guiHintStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(16f * uiScale));
                        GUI.Label(icoR, "◇", _guiHintStyle);

                        GUI.color = new Color(0.62f, 0.68f, 0.82f);
                        _guiSwitchStyle.alignment = TextAnchor.MiddleLeft;
                        _guiSwitchStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12f * uiScale));
                        GUI.Label(new Rect(icoR.xMax + 10f * uiScale, er.y, er.xMax - icoR.xMax - 16f * uiScale, er.height),
                            pubgSlotNames[s], _guiSwitchStyle);
                        _guiSwitchStyle.alignment = TextAnchor.MiddleCenter;
                    }
                }
                GUI.color = Color.white;
            }

            // 2. CỘT TRÁI: BALO / TÚI ĐỒ KIỂU PUBG (NỀN KÍNH TỐI BÁN TRONG SUỐT)
            DrawRoundedBox(new Rect(panelX - 2f, panelY - 2f, panelW + 4f, panelH + 4f), new Color(0.88f, 0.72f, 0.28f, 0.80f));
            DrawRoundedBox(new Rect(panelX, panelY, panelW, panelH), new Color(0.05f, 0.06f, 0.12f, 0.86f));

            // === HEADER BALO: "Túi Đồ" + Ô Tìm kiếm gọn ===
            float headerY = panelY + 8f * uiScale;
            float headerH = 32f * uiScale;

            GUI.color = new Color(1.0f, 0.88f, 0.42f);
            _guiBannerStyle.fontSize = Mathf.Max(15, Mathf.RoundToInt(18.5f * uiScale));
            _guiBannerStyle.alignment = TextAnchor.MiddleLeft;
            GUI.Label(new Rect(panelX + pad, headerY, 130f * uiScale, headerH), $"◆ {L("Túi Đồ", "Backpack")}", _guiBannerStyle);
            _guiBannerStyle.alignment = TextAnchor.MiddleCenter;

            float searchW = Mathf.Max(110f * uiScale, panelW - pad * 2f - 134f * uiScale);
            float searchX = panelX + panelW - pad - searchW;
            DrawRoundedBox(new Rect(searchX - 1f, headerY + 2f, searchW + 2f, headerH - 4f), new Color(0.42f, 0.48f, 0.72f, 0.55f));
            DrawRoundedBox(new Rect(searchX, headerY + 3f, searchW, headerH - 6f), new Color(0.03f, 0.05f, 0.11f, 0.92f));
            GUI.color = Color.white;
            _wardrobeSearchText = GUI.TextField(new Rect(searchX + 8f, headerY + 5f, searchW - 16f, headerH - 10f), _wardrobeSearchText ?? "", 24);
            if (string.IsNullOrEmpty(_wardrobeSearchText))
            {
                GUI.color = new Color(0.60f, 0.68f, 0.82f, 0.85f);
                _guiHintStyle.alignment = TextAnchor.MiddleLeft;
                GUI.Label(new Rect(searchX + 10f, headerY + 3f, searchW - 16f, headerH - 6f), $"🔍 {L("Tìm...", "Search...")}", _guiHintStyle);
                _guiHintStyle.alignment = TextAnchor.MiddleCenter;
            }
            GUI.color = Color.white;

            GUI.color = new Color(0.92f, 0.72f, 0.26f, 0.38f);
            GUI.DrawTexture(new Rect(panelX + pad, headerY + headerH + 4f * uiScale, panelW - pad * 2f, 1.2f), Texture2D.whiteTexture);

            // === THANH 6 TAB LỌC GỌN ===
            float tabY = headerY + headerH + 8f * uiScale;
            float tabH = 28f * uiScale;
            float tabGap = 4f * uiScale;
            float tabTotalW = panelW - pad * 2f;
            float tabW = (tabTotalW - tabGap * (InventoryTabNames.Length - 1)) / InventoryTabNames.Length;

            for (int i = 0; i < InventoryTabNames.Length; i++)
            {
                Rect tRect = new Rect(panelX + pad + i * (tabW + tabGap), tabY, tabW, tabH);
                bool active = (_wardrobeTabIndex == i);
                if (active)
                {
                    DrawRoundedBox(new Rect(tRect.x - 1f, tRect.y - 1f, tRect.width + 2f, tRect.height + 2f), new Color(1.0f, 0.92f, 0.48f, 0.98f));
                    DrawRoundedBox(tRect, new Color(0.96f, 0.72f, 0.16f, 0.98f));
                }
                else
                {
                    DrawRoundedBox(new Rect(tRect.x - 1f, tRect.y - 1f, tRect.width + 2f, tRect.height + 2f), new Color(0.32f, 0.40f, 0.68f, 0.45f));
                    DrawRoundedBox(tRect, new Color(0.08f, 0.11f, 0.22f, 0.88f));
                }
                GUI.color = active ? new Color(0.12f, 0.06f, 0.02f) : new Color(0.88f, 0.92f, 0.99f);
                _guiSwitchStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.2f * uiScale));
                GUI.Label(tRect, GameSettingsManager.IsEnglish ? InventoryTabNamesEn[i] : InventoryTabNames[i], _guiSwitchStyle);

                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(tRect, ""))
                {
                    _wardrobeTabIndex = i;
                    _wardrobeSelectedSlot = -1;
                    _wardrobeScrollPos = Vector2.zero;
                }
            }
            GUI.color = Color.white;

            // === CHUẨN BỊ DANH SÁCH VẬT PHẨM TRONG KHO (ÁO=1, QUẦN=2, GIÀY=3, VŨ KHÍ=4, KHÁC=5) ===
            Color curArmor = currentClass == HeroClass.KiemThanh ? new Color(0.92f, 0.95f, 1.00f)
                           : currentClass == HeroClass.LongToc ? new Color(0.86f, 0.22f, 0.12f)
                           : new Color(0.20f, 0.18f, 0.26f);
            Color curPants = currentClass == HeroClass.KiemThanh ? new Color(0.16f, 0.24f, 0.48f)
                           : currentClass == HeroClass.LongToc ? new Color(0.18f, 0.14f, 0.16f)
                           : new Color(0.38f, 0.12f, 0.16f);
            Color curAccent = currentClass == HeroClass.KiemThanh ? new Color(0.24f, 0.56f, 0.96f)
                            : currentClass == HeroClass.LongToc ? new Color(0.98f, 0.76f, 0.20f)
                            : new Color(0.86f, 0.16f, 0.18f);
            Color dummyHair = Color.black;
            _wardrobe.ApplyColorOverrides(ref curArmor, ref curAccent, ref dummyHair);
            if (_wardrobe.OutfitColorIndex > 0)
                curPants = Color.Lerp(curArmor * 0.45f, new Color(0.12f, 0.12f, 0.16f), 0.35f);

            string heroTag = currentClass == HeroClass.KiemThanh ? L("Kiếm Thánh", "Blade Saint")
                           : currentClass == HeroClass.LongToc ? L("Long Tộc", "Dragonkin")
                           : L("Tu La", "Asura");

            bool wearingRedArmorNow = RedLootInventory.HasEquippedRedArmor();
            bool wearingRedWeaponNow = RedLootInventory.HasEquippedRedWeapon(currentClass);
            bool wearingRedPantsNow = RedLootInventory.HasEquippedRedPants();
            bool wearingRedBootsNow = RedLootInventory.HasEquippedRedBoots();

            var allOwned = new List<InventorySlotItem>(16)
            {
                new InventorySlotItem
                {
                    Name = L($"Áo {heroTag}", $"{heroTag} Armor"),
                    StatusLabel = wearingRedArmorNow ? L("Đã tháo", "Unequipped") : L("Đang mặc", "Equipped"),
                    StatShort = wearingRedArmorNow ? L("Trong kho", "In Bag") : L("+50 Giáp", "+50 DEF"),
                    StatDetail = L("🛡 +50 Giáp  (Cộng thẳng vào Giáp nhân vật)", "🛡 +50 DEF  (Added directly to character DEF)"),
                    CategoryTab = 1, // Áo
                    IconKind = InventoryIconKind.Shirt,
                    PrimaryCol = curArmor,
                    AccentCol = curAccent
                },
                new InventorySlotItem
                {
                    Name = L($"Quần {heroTag}", $"{heroTag} Greaves"),
                    StatusLabel = wearingRedPantsNow ? L("Đã tháo", "Unequipped") : L("Đang mặc", "Equipped"),
                    StatShort = wearingRedPantsNow ? L("Trong kho", "In Bag") : "+40 HP",
                    StatDetail = L("❤ +40 HP  (Cộng thẳng vào Máu tối đa)", "❤ +40 HP  (Added directly to Max HP)"),
                    CategoryTab = 2, // Quần
                    IconKind = InventoryIconKind.Pants,
                    PrimaryCol = curPants,
                    AccentCol = curAccent
                },
                new InventorySlotItem
                {
                    Name = L($"Giày {heroTag}", $"{heroTag} Boots"),
                    StatusLabel = wearingRedBootsNow ? L("Đã tháo", "Unequipped") : L("Đang mặc", "Equipped"),
                    StatShort = wearingRedBootsNow ? L("Trong kho", "In Bag") : L("+10 Giáp", "+10 DEF"),
                    StatDetail = L("🥾 +10 Giáp  •  ⚡ +5% Tốc chạy", "🥾 +10 DEF  •  ⚡ +5% Move Speed"),
                    CategoryTab = 3, // Giày
                    IconKind = InventoryIconKind.Pants,
                    PrimaryCol = new Color(0.16f, 0.14f, 0.18f),
                    AccentCol = curAccent
                }
            };

            // Vũ khí thường (CategoryTab = 4)
            if (currentClass == HeroClass.KiemThanh)
            {
                allOwned.Add(new InventorySlotItem
                {
                    Name = L("Thánh Kiếm", "Sacred Blade"),
                    StatusLabel = wearingRedWeaponNow ? L("Đã tháo", "Unequipped") : L("Đang cầm", "Equipped"),
                    StatShort = wearingRedWeaponNow ? L("Trong kho", "In Bag") : L("+10 Công", "+10 ATK"),
                    StatDetail = L("⚔ +10 Sức Đánh  •  ✦ +5% Tỉ Lệ Chí Mạng", "⚔ +10 ATK  •  ✦ +5% Crit Rate"),
                    CategoryTab = 4,
                    IconKind = InventoryIconKind.Sword,
                    PrimaryCol = new Color(0.55f, 0.85f, 1.0f),
                    AccentCol = new Color(1.0f, 0.84f, 0.28f)
                });
            }
            else if (currentClass == HeroClass.LongToc)
            {
                allOwned.Add(new InventorySlotItem
                {
                    Name = L("Hỏa Long", "Flame Dragon"),
                    StatusLabel = wearingRedWeaponNow ? L("Đã tháo", "Unequipped") : L("Đang dùng", "Active"),
                    StatShort = wearingRedWeaponNow ? L("Trong kho", "In Bag") : L("+10 Công", "+10 ATK"),
                    StatDetail = L("⚔ +10 Sức Đánh  •  ✦ +5% Tỉ Lệ Chí Mạng", "⚔ +10 ATK  •  ✦ +5% Crit Rate"),
                    CategoryTab = 4,
                    IconKind = InventoryIconKind.Dragon,
                    PrimaryCol = new Color(0.88f, 0.20f, 0.12f),
                    AccentCol = new Color(1.0f, 0.80f, 0.22f)
                });
            }
            else
            {
                allOwned.Add(new InventorySlotItem
                {
                    Name = L("Hộ Thủ Tu La", "Asura Gauntlets"),
                    StatusLabel = wearingRedWeaponNow ? L("Đã tháo", "Unequipped") : L("Đang đeo", "Equipped"),
                    StatShort = wearingRedWeaponNow ? L("Trong kho", "In Bag") : L("+10 Công", "+10 ATK"),
                    StatDetail = L("⚔ +10 Sức Đánh  •  ✦ +5% Tỉ Lệ Chí Mạng", "⚔ +10 ATK  •  ✦ +5% Crit Rate"),
                    CategoryTab = 4,
                    IconKind = InventoryIconKind.Sword,
                    PrimaryCol = new Color(0.92f, 0.22f, 0.20f),
                    AccentCol = new Color(0.72f, 0.24f, 0.24f)
                });
            }

            // Xích Long Pháp Châu (Nguyên liệu Chế Tạo & Nâng Cấp Đồ Đỏ) -> Tab 5 (Khác)
            if (RedLootInventory.RedDiamondCount > 0)
            {
                RedLootInventory.GetRealmBreakthroughCost(out int rDc, out int rGc);
                string realmDetail = rDc > 0
                    ? L($"Nguyên liệu Rèn & Nâng Cấp Đồ Đỏ • Cảnh Giới {RedLootInventory.GetRealmName(RedLootInventory.BreakthroughRealm)} (Đột phá cần {rDc} Pháp Châu + {rGc:N0} Vàng)",
                        $"Material to Craft & Upgrade Red Gear • Realm {RedLootInventory.GetRealmName(RedLootInventory.BreakthroughRealm)} (Next: {rDc} Orbs + {rGc:N0} Gold)")
                    : L($"Nguyên liệu Rèn & Nâng Cấp Đồ Đỏ • Cảnh Giới TỐI ĐA: {RedLootInventory.GetRealmName(RedLootInventory.BreakthroughRealm)}",
                        $"Material to Craft & Upgrade Red Gear • MAX Realm: {RedLootInventory.GetRealmName(RedLootInventory.BreakthroughRealm)}");
                allOwned.Add(new InventorySlotItem
                {
                    Name = RedLootInventory.GetItemName(RedItemKind.RedDiamond),
                    StatusLabel = L("Nguyên Liệu", "Material"),
                    StatShort = $"x{RedLootInventory.RedDiamondCount}",
                    StatDetail = realmDetail,
                    CategoryTab = 5, // Khác (Nguyên liệu Xích Long Pháp Châu)
                    CustomIcon = RedLootInventory.GetIcon(RedItemKind.RedDiamond),
                    IsRedMythic = true,
                    IsRedDiamondStack = true,
                    RedKind = RedItemKind.RedDiamond
                });
            }

            // Toàn bộ Trang Bị Đỏ đã nhặt -> phân loại chuẩn: 1=Áo, 2=Quần, 3=Giày, 4=Vũ Khí, 5=Khác (Cánh...)
            var redItems = RedLootInventory.Items;
            for (int r = 0; r < redItems.Count; r++)
            {
                var ri = redItems[r];
                bool eq = RedLootInventory.IsEquipped(ri.uid);
                bool canWear = RedLootInventory.CanClassEquip(ri.kind, currentClass);
                int catTab = ri.kind == RedItemKind.CrimsonDragonArmor ? 1
                           : ri.kind == RedItemKind.CrimsonDragonPants ? 2
                           : ri.kind == RedItemKind.CrimsonDragonBoots ? 3
                           : ri.kind == RedItemKind.CrimsonDragonWings ? 5
                           : 4;
                string starTag = ri.stars > 0 ? $" ★{ri.stars}" : "";
                string statusTxt = eq ? L("Đang mặc", "Equipped")
                                 : canWear ? L("Trong kho", "In Bag")
                                 : L("Khác hệ (Bán/Đổi)", "Other Class (Trade)");
                allOwned.Add(new InventorySlotItem
                {
                    Name = RedLootInventory.GetItemDisplayName(ri) + starTag,
                    StatusLabel = statusTxt,
                    StatShort = eq ? L("★ ĐANG MẶC", "★ EQUIPPED") : RedLootInventory.GetItemShortTag(ri),
                    StatDetail = RedLootInventory.GetItemStatSummary(ri),
                    CategoryTab = catTab,
                    CustomIcon = RedLootInventory.GetIcon(ri.kind, ri.rarity, ri.styleVariant),
                    IsRedMythic = true,
                    RedItemUid = ri.uid,
                    RedKind = ri.kind,
                    RedStars = ri.stars
                });
            }

            if (_wardrobeSortPreferRed)
            {
                allOwned.Sort((a, b) =>
                {
                    int pa = (a.IsRedMythic && !a.IsRedDiamondStack && RedLootInventory.IsEquipped(a.RedItemUid)) ? 0
                           : (a.IsRedMythic && !a.IsRedDiamondStack) ? 1
                           : a.IsRedDiamondStack ? 2 : 3;
                    int pb = (b.IsRedMythic && !b.IsRedDiamondStack && RedLootInventory.IsEquipped(b.RedItemUid)) ? 0
                           : (b.IsRedMythic && !b.IsRedDiamondStack) ? 1
                           : b.IsRedDiamondStack ? 2 : 3;
                    int cmp = pa.CompareTo(pb);
                    if (cmp != 0) return cmp;
                    return b.RedStars.CompareTo(a.RedStars);
                });
            }

            string filter = (_wardrobeSearchText ?? "").Trim().ToLowerInvariant();
            var visibleItems = new List<InventorySlotItem>(allOwned.Count);
            for (int i = 0; i < allOwned.Count; i++)
            {
                if (_wardrobeTabIndex != 0 && allOwned[i].CategoryTab != _wardrobeTabIndex)
                    continue;
                if (!string.IsNullOrEmpty(filter) && !allOwned[i].Name.ToLowerInvariant().Contains(filter))
                    continue;
                visibleItems.Add(allOwned[i]);
            }

            // === LƯỚI KHO ĐỒ BALO TRÁI (3 CỘT TO RÕ KIỂU PUBG, CUỘN MƯỢT) ===
            float gridY = tabY + tabH + 8f * uiScale;
            float gridW = panelW - pad * 2f;
            float forgeBarH = WardrobeForgePanelUI.GetRecommendedHeight(gridW, uiScale);
            float detailH = 56f * uiScale;
            float footerH = 38f * uiScale;
            float gridH = Mathf.Max(90f * uiScale, (panelY + panelH - footerH - forgeBarH - detailH - 22f * uiScale) - gridY);
            const int cols = 3;
            int totalCapacity = RedLootInventory.MaxInventoryCapacity;
            int totalSlots = Mathf.Max(30, ((visibleItems.Count + cols - 1) / cols) * cols);
            int rows = totalSlots / cols;
            float slotGap = 8f * uiScale;
            float scrollbarW = 16f * uiScale;
            float innerGridW = gridW - scrollbarW;
            float slotW = (innerGridW - slotGap * (cols - 1)) / cols;
            float slotH = Mathf.Clamp(slotW * 1.10f, 84f * uiScale, 118f * uiScale);
            float contentH = rows * slotH + (rows - 1) * slotGap + 4f;

            _wardrobeScrollPos = GUI.BeginScrollView(
                new Rect(panelX + pad, gridY, gridW, gridH),
                _wardrobeScrollPos,
                new Rect(0f, 0f, innerGridW, contentH));

            for (int row = 0; row < rows; row++)
            {
                for (int col = 0; col < cols; col++)
                {
                    int slotIdx = row * cols + col;
                    Rect sRect = new Rect(
                        col * (slotW + slotGap) + 1.5f,
                        row * (slotH + slotGap) + 1.5f,
                        slotW - 3f,
                        slotH - 3f);

                    bool hasItem = slotIdx < visibleItems.Count;
                    bool selected = (_wardrobeSelectedSlot == slotIdx && hasItem);

                    Color rarityCol = new Color(0.98f, 0.56f, 0.18f, 0.96f);
                    Color rarityBg = new Color(0.28f, 0.05f, 0.07f, 0.92f);
                    if (hasItem && visibleItems[slotIdx].IsRedMythic && !visibleItems[slotIdx].IsRedDiamondStack)
                    {
                        var rInst = RedLootInventory.FindByUid(visibleItems[slotIdx].RedItemUid);
                        if (rInst != null && rInst.rarity != GearRarity.Red)
                        {
                            rarityCol = RedLootInventory.GetRarityColor(rInst.rarity);
                            rarityBg = new Color(rarityCol.r * 0.16f, rarityCol.g * 0.22f, rarityCol.b * 0.24f, 0.92f);
                        }
                    }

                    Color slotBorderCol = selected ? new Color(1.0f, 0.90f, 0.34f, 1.0f)
                                        : (hasItem && visibleItems[slotIdx].IsRedMythic) ? rarityCol
                                        : hasItem ? new Color(0.32f, 0.58f, 0.94f, 0.78f)
                                        : new Color(0.24f, 0.28f, 0.48f, 0.48f);
                    DrawRoundedBox(new Rect(sRect.x - 1.5f, sRect.y - 1.5f, sRect.width + 3f, sRect.height + 3f), slotBorderCol);
                    DrawRoundedBox(sRect, (hasItem && visibleItems[slotIdx].IsRedMythic)
                        ? rarityBg
                        : (hasItem ? new Color(0.10f, 0.17f, 0.32f, 0.90f) : new Color(0.07f, 0.09f, 0.17f, 0.76f)));

                    if (hasItem)
                    {
                        var item = visibleItems[slotIdx];
                        if (item.CustomIcon != null)
                        {
                            float padIco = 12f * uiScale;
                            GUI.color = Color.white;
                            GUI.DrawTexture(new Rect(sRect.x + padIco, sRect.y + 17f * uiScale, sRect.width - padIco * 2f, sRect.height - 35f * uiScale), item.CustomIcon, ScaleMode.ScaleToFit, true);
                        }
                        else if (item.IconKind == InventoryIconKind.Shirt)
                            DrawShirtIcon(sRect, item.PrimaryCol, item.AccentCol);
                        else if (item.IconKind == InventoryIconKind.Pants)
                            DrawPantsIcon(sRect, item.PrimaryCol, item.AccentCol);
                        else if (item.IconKind == InventoryIconKind.Sword)
                            DrawSwordIcon(sRect, item.PrimaryCol, item.AccentCol);
                        else
                            DrawDragonIcon(sRect, item.PrimaryCol, item.AccentCol);

                        // Tên món đồ ở mép trên & chỉ số trang bị ở mép dưới
                        GUI.color = item.IsRedMythic ? new Color(1.0f, 0.84f, 0.42f) : new Color(0.94f, 0.97f, 1f);
                        _guiHintStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10f * uiScale));
                        GUI.Label(new Rect(sRect.x + 2f, sRect.y + 3f, sRect.width - 4f, 17f * uiScale), item.Name, _guiHintStyle);

                        GUI.color = item.IsRedMythic ? new Color(1.0f, 0.90f, 0.36f) : new Color(0.45f, 0.98f, 0.68f);
                        GUI.Label(new Rect(sRect.x + 2f, sRect.yMax - 19f * uiScale, sRect.width - 4f, 17f * uiScale), item.StatShort, _guiHintStyle);

                        GUI.color = new Color(1f, 1f, 1f, 0f);
                        if (GUI.Button(sRect, ""))
                            _wardrobeSelectedSlot = slotIdx;
                    }
                    else
                    {
                        // Hoa văn sao 4 cánh mờ giữa ô trống y hệt ảnh mẫu
                        GUI.color = new Color(0.32f, 0.38f, 0.58f, 0.30f);
                        _guiSwitchStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(22 * uiScale));
                        GUI.Label(sRect, "✦", _guiSwitchStyle);
                    }
                }
            }
            GUI.EndScrollView();
            GUI.color = Color.white;

            // === THANH CHI TIẾT CHỈ SỐ + 3 NÚT THAO TÁC (SỬ DỤNG / ĐỘT PHÁ ★ / BÁN ĐỔI) ===
            float detailY = gridY + gridH + 6f * uiScale;
            DrawRoundedBox(new Rect(panelX + pad - 1f, detailY - 1f, gridW + 2f, detailH + 2f), new Color(0.86f, 0.68f, 0.24f, 0.42f));
            DrawRoundedBox(new Rect(panelX + pad, detailY, gridW, detailH), new Color(0.08f, 0.10f, 0.22f, 0.95f));
            int showIdx = (_wardrobeSelectedSlot >= 0 && _wardrobeSelectedSlot < visibleItems.Count) ? _wardrobeSelectedSlot : (visibleItems.Count > 0 ? 0 : -1);
            if (showIdx >= 0)
            {
                var selItem = visibleItems[showIdx];
                if (selItem.IsRedDiamondStack)
                {
                    GUI.color = new Color(1.0f, 0.52f, 0.52f);
                    _guiHintStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(11f * uiScale));
                    _guiHintStyle.alignment = TextAnchor.MiddleLeft;
                    GUI.Label(new Rect(panelX + pad + 10f, detailY, gridW - 20f, detailH), $"{selItem.Name} ({selItem.StatShort}) — {selItem.StatDetail}", _guiHintStyle);
                    _guiHintStyle.alignment = TextAnchor.MiddleCenter;
                }
                else if (selItem.IsRedMythic && !string.IsNullOrEmpty(selItem.RedItemUid))
                {
                    float delBtnW = 74f * uiScale;
                    float btnW = 108f * uiScale;
                    float gapBtn = 6f * uiScale;
                    float infoW = gridW - btnW - delBtnW - gapBtn - 24f;

                    var riObj = RedLootInventory.FindByUid(selItem.RedItemUid);
                    bool canWear = RedLootInventory.CanClassEquip(selItem.RedKind, currentClass);
                    bool isEq = RedLootInventory.IsEquipped(selItem.RedItemUid);

                    GUI.color = new Color(1.0f, 0.86f, 0.42f);
                    _guiHintStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(11f * uiScale));
                    _guiHintStyle.alignment = TextAnchor.MiddleLeft;
                    GUI.Label(new Rect(panelX + pad + 10f, detailY + 4f, infoW, 24f * uiScale), $"{selItem.Name}: {selItem.StatDetail}", _guiHintStyle);

                    if (isEq)
                    {
                        GUI.color = new Color(0.45f, 0.98f, 0.68f);
                        GUI.Label(new Rect(panelX + pad + 10f, detailY + 28f * uiScale, infoW, 22f * uiScale),
                            L("★ Đang mặc trên người (bấm THÁO hoặc bấm thẳng ô bên trái nhân vật)", "★ Equipped (click UNEQUIP or tap the slot beside character)"), _guiHintStyle);
                    }
                    else if (riObj != null && canWear)
                    {
                        RedLootInventory.GetItemStatBonus(riObj, out float nAtk, out float nArm, out float nHp, out float nEn, out float nCc, out float nCd);
                        string cmpTxt = RedLootInventory.BuildStatCompareText(nAtk, nArm, nHp, nEn, nCc, nCd, RedLootInventory.GetSlot(riObj.kind), currentClass, out bool isUp);
                        GUI.color = isUp ? new Color(0.38f, 1.0f, 0.56f) : new Color(1.0f, 0.46f, 0.40f);
                        GUI.Label(new Rect(panelX + pad + 10f, detailY + 28f * uiScale, infoW, 22f * uiScale), cmpTxt, _guiHintStyle);
                    }
                    else
                    {
                        GUI.color = new Color(1.0f, 0.84f, 0.36f);
                        GUI.Label(new Rect(panelX + pad + 10f, detailY + 28f * uiScale, infoW, 22f * uiScale),
                            L("Đồ của hệ khác — có thể xóa bỏ hoặc mang đến Thương Nhân dưới gốc Cây Anh Đào để bán.", "Other class gear — delete or visit the Sakura Merchant to sell."), _guiHintStyle);
                    }
                    _guiHintStyle.alignment = TextAnchor.MiddleCenter;

                    // 2 nút gọn gàng: [🗑 Xóa] (xóa bỏ thủ công món đồ đang chọn) và [⇄ Sử Dụng / Tháo]
                    float actBtnH = detailH - 14f;
                    float actBtnY = detailY + 7f;
                    float delX = panelX + pad + gridW - delBtnW - 8f;
                    float eqX = delX - btnW - gapBtn;

                    Rect eqRect = new Rect(eqX, actBtnY, btnW, actBtnH);
                    DrawRoundedBox(eqRect, canWear ? (isEq ? new Color(0.20f, 0.54f, 0.38f, 0.98f) : new Color(0.18f, 0.56f, 0.96f, 0.98f)) : new Color(0.20f, 0.22f, 0.30f, 0.85f));
                    GUI.color = canWear ? Color.white : new Color(0.58f, 0.62f, 0.72f);
                    _guiSwitchStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(11f * uiScale));
                    GUI.Label(eqRect, canWear ? (isEq ? L("⇄ Tháo", "⇄ Unequip") : L("⇄ Sử Dụng", "⇄ Use")) : L("Khác Hệ", "Other"), _guiSwitchStyle);
                    if (canWear)
                    {
                        GUI.color = new Color(1f, 1f, 1f, 0f);
                        if (GUI.Button(eqRect, ""))
                        {
                            if (RedLootInventory.ToggleEquip(selItem.RedItemUid, currentClass))
                            {
                                if (_stats != null) _stats.RecalculateDerivedStats(false);
                                BuildCharacterForClass(currentClass);
                            }
                        }
                    }

                    Rect delRect = new Rect(delX, actBtnY, delBtnW, actBtnH);
                    DrawRoundedBox(delRect, new Color(0.76f, 0.16f, 0.20f, 0.96f));
                    GUI.color = Color.white;
                    _guiSwitchStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.8f * uiScale));
                    GUI.Label(delRect, L("🗑 Xóa", "🗑 Del"), _guiSwitchStyle);
                    GUI.color = new Color(1f, 1f, 1f, 0f);
                    if (GUI.Button(delRect, ""))
                    {
                        if (RedLootInventory.TryDeleteItem(selItem.RedItemUid))
                        {
                            _wardrobeSelectedSlot = -1;
                            if (_stats != null) _stats.RecalculateDerivedStats(false);
                            BuildCharacterForClass(currentClass);
                        }
                    }
                    GUI.color = Color.white;
                }
                else
                {
                    // Trang bị thường (1=Áo, 2=Quần, 3=Giày, 4=Vũ Khí)
                    bool isNormalArmor = selItem.CategoryTab == 1;
                    bool isNormalPants = selItem.CategoryTab == 2;
                    bool isNormalBoots = selItem.CategoryTab == 3;
                    bool isNormalWeapon = selItem.CategoryTab == 4;
                    bool isReplacedByRed = (isNormalArmor && wearingRedArmorNow)
                                        || (isNormalWeapon && wearingRedWeaponNow)
                                        || (isNormalPants && wearingRedPantsNow)
                                        || (isNormalBoots && wearingRedBootsNow);

                    float useBtnW = isReplacedByRed ? 112f * uiScale : 0f;
                    float infoW = gridW - useBtnW - 22f;

                    GUI.color = new Color(1.0f, 0.88f, 0.38f);
                    _guiHintStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(11f * uiScale));
                    _guiHintStyle.alignment = TextAnchor.MiddleLeft;
                    GUI.Label(new Rect(panelX + pad + 10f, detailY + 4f, infoW, 24f * uiScale),
                        $"[{selItem.StatusLabel}]  {selItem.Name}  —  {selItem.StatDetail}", _guiHintStyle);

                    if (isReplacedByRed)
                    {
                        string cmpNorm = isNormalWeapon
                            ? RedLootInventory.BuildStatCompareText(10f, 0f, 0f, 0f, 0.05f, 0f, RedEquipSlot.Weapon, currentClass, out bool _)
                            : isNormalArmor
                            ? RedLootInventory.BuildStatCompareText(0f, 50f, 0f, 0f, 0f, 0f, RedEquipSlot.Armor, currentClass, out bool _)
                            : isNormalPants
                            ? RedLootInventory.BuildStatCompareText(0f, 0f, 40f, 0f, 0f, 0f, RedEquipSlot.Pants, currentClass, out bool _)
                            : RedLootInventory.BuildStatCompareText(0f, 10f, 0f, 0f, 0f, 0f, RedEquipSlot.Boots, currentClass, out bool _);
                        GUI.color = new Color(1.0f, 0.46f, 0.40f);
                        GUI.Label(new Rect(panelX + pad + 10f, detailY + 28f * uiScale, infoW, 22f * uiScale), cmpNorm, _guiHintStyle);

                        Rect useRect = new Rect(panelX + pad + gridW - useBtnW - 6f, detailY + 7f, useBtnW, detailH - 14f);
                        DrawRoundedBox(useRect, new Color(0.18f, 0.56f, 0.96f, 0.98f));
                        GUI.color = Color.white;
                        _guiSwitchStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(11f * uiScale));
                        GUI.Label(useRect, L("⇄ Sử Dụng", "⇄ Use"), _guiSwitchStyle);
                        GUI.color = new Color(1f, 1f, 1f, 0f);
                        if (GUI.Button(useRect, ""))
                        {
                            RedEquipSlot slotToClear = isNormalWeapon ? RedEquipSlot.Weapon
                                                     : isNormalArmor ? RedEquipSlot.Armor
                                                     : isNormalPants ? RedEquipSlot.Pants
                                                     : RedEquipSlot.Boots;
                            RedLootInventory.UnequipSlot(slotToClear, currentClass);
                            if (_stats != null) _stats.RecalculateDerivedStats(false);
                            BuildCharacterForClass(currentClass);
                        }
                    }
                    else
                    {
                        GUI.color = new Color(0.45f, 0.98f, 0.68f);
                        GUI.Label(new Rect(panelX + pad + 10f, detailY + 28f * uiScale, infoW, 22f * uiScale),
                            L("★ Đang mặc trên người", "★ Currently Equipped"), _guiHintStyle);
                    }
                    _guiHintStyle.alignment = TextAnchor.MiddleCenter;
                }
            }
            GUI.color = Color.white;

            // === THANH BÁN NHANH & CƯỜNG HÓA TRANG BỊ (+1..+15) TRỰC TIẾP TRONG TỦ ĐỒ ===
            string selRedUidForForge = (showIdx >= 0 && visibleItems[showIdx].IsRedMythic && !visibleItems[showIdx].IsRedDiamondStack)
                ? visibleItems[showIdx].RedItemUid
                : "";
            Rect forgeBarRect = new Rect(panelX + pad, detailY + detailH + 5f * uiScale, gridW, forgeBarH);
            WardrobeForgePanelUI.DrawToolbarInWardrobe(forgeBarRect, uiScale, _stats, selRedUidForForge, () =>
            {
                if (_stats != null) _stats.RecalculateDerivedStats(false);
                BuildCharacterForClass(currentClass);
            });

            // === FOOTER: "Đã Sở Hữu: X / 40" + Nút Vàng "✦ Sắp Xếp" + Nút "Xóa" ===
            float footY = panelY + panelH - footerH - 6f * uiScale;
            DrawRoundedBox(new Rect(panelX + pad, footY + 4f, 198f * uiScale, footerH - 8f), new Color(0.09f, 0.11f, 0.22f, 0.92f));
            GUI.color = new Color(0.88f, 0.92f, 0.99f);
            _guiSwitchStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(12.8f * uiScale));
            GUI.Label(new Rect(panelX + pad, footY + 4f, 198f * uiScale, footerH - 8f), $"{L("Đã Sở Hữu", "Owned")}: {allOwned.Count} / {totalCapacity}", _guiSwitchStyle);

            float trashW = 68f * uiScale;
            float trashX = panelX + panelW - pad - trashW;
            DrawRoundedBox(new Rect(trashX - 1f, footY + 2f, trashW + 2f, footerH - 4f), new Color(0.36f, 0.42f, 0.68f, 0.55f));
            DrawRoundedBox(new Rect(trashX, footY + 3f, trashW, footerH - 6f), new Color(0.14f, 0.17f, 0.30f, 0.94f));
            GUI.color = new Color(0.86f, 0.90f, 0.98f);
            GUI.Label(new Rect(trashX, footY + 3f, trashW, footerH - 6f), L("Xóa", "Clear"), _guiSwitchStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(new Rect(trashX, footY + 3f, trashW, footerH - 6f), ""))
            {
                _wardrobeSelectedSlot = -1;
                _wardrobeSearchText = "";
            }

            float sortW = 148f * uiScale;
            float sortX = trashX - sortW - 10f * uiScale;
            DrawRoundedBox(new Rect(sortX - 1.5f, footY + 1.5f, sortW + 3f, footerH - 3f), new Color(1.0f, 0.92f, 0.48f, 0.96f));
            DrawRoundedBox(new Rect(sortX, footY + 3f, sortW, footerH - 6f), new Color(0.96f, 0.72f, 0.16f, 0.98f));
            GUI.color = new Color(0.12f, 0.06f, 0.02f);
            GUI.Label(new Rect(sortX, footY + 3f, sortW, footerH - 6f), $"✦ {L("Sắp Xếp", "Sort")}", _guiSwitchStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(new Rect(sortX, footY + 3f, sortW, footerH - 6f), ""))
            {
                _wardrobeSortPreferRed = !_wardrobeSortPreferRed;
                _wardrobeSearchText = "";
                _wardrobeScrollPos = Vector2.zero;
            }

            GUI.color = Color.white;
        }

        private bool DrawWardrobeRow(float x, float y, float w, float h, string category, string[] options, ref int index, float uiScale)
        {
            GUI.color = new Color(0.14f, 0.17f, 0.28f, 0.85f);
            GUI.Box(new Rect(x, y, w, h), "");

            float catW = w * 0.34f;
            float btnW = 42f * uiScale;
            float valW = w - catW - btnW * 2f - 18f * uiScale;

            GUI.color = new Color(1f, 0.86f, 0.36f);
            _guiSwitchStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13 * uiScale));
            GUI.Label(new Rect(x + 8f, y, catW - 8f, h), category, _guiSwitchStyle);

            GUI.color = Color.white;
            bool changed = false;
            if (GUI.Button(new Rect(x + catW, y + 4f, btnW, h - 8f), "◀"))
            {
                index = (index - 1 + options.Length) % options.Length;
                changed = true;
            }

            GUI.color = new Color(0.92f, 0.96f, 1f);
            GUI.Label(new Rect(x + catW + btnW + 6f, y, valW, h), options[index], _guiSwitchStyle);

            GUI.color = Color.white;
            if (GUI.Button(new Rect(x + w - btnW - 6f, y + 4f, btnW, h - 8f), "▶"))
            {
                index = (index + 1) % options.Length;
                changed = true;
            }
            return changed;
        }

        public bool IsWardrobeOpen => _isWardrobeOpen;
        public bool IsSkillPanelOpen => _isSkillPanelOpen;
        public bool IsSettingsOpen => _isSettingsOpen;

        /// <summary>
        /// Trả về true khi bất kỳ giao diện toàn màn hình / Modal nào đang mở (Main Menu, Chuyển Cảnh, Intro Boss, Tủ Đồ, Kỹ Năng, Cài Đặt, NPC, Popup HUD).
        /// Dùng chung để ẩn HUD phụ và khóa phím tắt nền tránh xung đột phím.
        /// </summary>
        public static bool IsAnyFullscreenOverlayOpen
        {
            get
            {
                if (GameFlowAndMenuUI.IsMainMenuOpen || ScenePortalTransition.IsTransitioning || ProceduralEnemy.IsMap1DragonIntroActive || WorldNpcHubManager.IsAnyNpcPanelOpen)
                    return true;

                if (ActivePlayers.Count > 0 && ActivePlayers[0] != null)
                {
                    var p = ActivePlayers[0];
                    if (p._isWardrobeOpen || p._isSkillPanelOpen || p._isSettingsOpen)
                        return true;
                    if (p._stats != null && (p._stats.hideHud || p._stats.IsAnyPopupOpen))
                        return true;
                }
                return false;
            }
        }

        private bool _skillPanelOpenedViaMaster;

        public void OpenSkillPanelFromNpc()
        {
            if (_isWardrobeOpen) ToggleWardrobe();
            if (_isSettingsOpen) ToggleSettingsPanel();
            _skillPanelOpenedViaMaster = true;
            _isSkillPanelOpen = true;
            ResetMobileDragInputs();
            _joystickInput = Vector2.zero;
        }

        public void CloseOtherPanelsForNpc()
        {
            if (_isWardrobeOpen) ToggleWardrobe();
            if (_isSkillPanelOpen) _isSkillPanelOpen = false;
            _skillPanelOpenedViaMaster = false;
            if (_isSettingsOpen) _isSettingsOpen = false;
            ResetMobileDragInputs();
            _joystickInput = Vector2.zero;
        }

        private void ToggleSkillPanel()
        {
            if (Time.frameCount == _lastSkillPanelToggleFrame) return;
            _lastSkillPanelToggleFrame = Time.frameCount;

            if (_isWardrobeOpen)
                ToggleWardrobe();

            _isSkillPanelOpen = !_isSkillPanelOpen;
            _skillPanelOpenedViaMaster = false;
            if (_isSkillPanelOpen)
            {
                ResetMobileDragInputs();
                _joystickInput = Vector2.zero;
            }
        }

        private static readonly string[] SkillPanelTabNames = { "Tổng Quan", "4 Chiêu Thức", "Thiên Phú" };
        private static readonly string[] SkillPanelTabNamesEn = { "Overview", "4 Skills", "Talents" };
        private Vector2 _skillPanelScrollPos = Vector2.zero;

        private Texture2D _skillFrameTex;
        private Texture2D _skillIconAtk;
        private Texture2D _skillIconHp;
        private Texture2D _skillIconDef;
        private Texture2D _skillIconMp;
        private Texture2D _skillIconLotus;
        private Texture2D _skillIconTabOverview;
        private Texture2D _skillIconTabSkills;
        private Texture2D _skillIconTabTalent;
        private bool _skillUiAssetsLoaded;

        private void EnsureSkillUiAssets()
        {
            if (_skillUiAssetsLoaded) return;
            _skillUiAssetsLoaded = true;
            _skillFrameTex = Resources.Load<Texture2D>("SkillUi/skill_panel_frame");
            _skillIconAtk = Resources.Load<Texture2D>("SkillUi/icon_atk");
            _skillIconHp = Resources.Load<Texture2D>("SkillUi/icon_hp");
            _skillIconDef = Resources.Load<Texture2D>("SkillUi/icon_def");
            _skillIconMp = Resources.Load<Texture2D>("SkillUi/icon_mp");
            _skillIconLotus = Resources.Load<Texture2D>("SkillUi/icon_lotus");
            _skillIconTabOverview = Resources.Load<Texture2D>("SkillUi/icon_tab_overview");
            _skillIconTabSkills = Resources.Load<Texture2D>("SkillUi/icon_tab_skills");
            _skillIconTabTalent = Resources.Load<Texture2D>("SkillUi/icon_tab_talent");
        }

        private void DrawSkillSlotIcon(Rect r, Color themeCol, int iconType)
        {
            EnsureSkillUiAssets();

            // 4 chỉ số gốc dùng bộ icon 2D phát sáng vẽ tay có sẵn khung rune
            Texture2D statTex = iconType == 5 ? _skillIconAtk
                              : iconType == 3 ? _skillIconHp
                              : iconType == 6 ? _skillIconDef
                              : iconType == 4 ? _skillIconMp : null;
            if (statTex != null)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, r.height + 4f), statTex, ScaleMode.ScaleToFit, true);
                return;
            }

            // Khung vuông bo góc phát sáng viền theo hệ cho 4 Chiêu Thức
            DrawRoundedBox(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, r.height + 4f), new Color(themeCol.r, themeCol.g, themeCol.b, 0.92f));
            DrawRoundedBox(r, new Color(themeCol.r * 0.20f, themeCol.g * 0.14f, themeCol.b * 0.28f, 0.96f));

            if ((iconType >= 0 && iconType <= 2) || iconType == 7)
            {
                string key = iconType == 0 ? "s1" : (iconType == 1 ? "s2" : (iconType == 2 ? "s3" : "hidden"));
                Texture2D skillTex = GetClassSkillIcon(key);
                if (skillTex != null)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f), skillTex, ScaleMode.ScaleToFit, true);
                    return;
                }
            }

            Vector2 c = r.center;
            float s = Mathf.Min(r.width, r.height);
            DrawCircle(c, s * 0.34f, new Color(themeCol.r, themeCol.g, themeCol.b, 0.32f));

            if (iconType == 0) // Chiêu 1: Vệt xung kích chéo
            {
                DrawRoundedBox(new Rect(c.x - s * 0.28f, c.y - s * 0.08f, s * 0.56f, s * 0.16f), themeCol);
                DrawCircle(c + new Vector2(s * 0.16f, -s * 0.14f), s * 0.11f, Color.white);
                DrawCircle(c + new Vector2(-s * 0.16f, s * 0.14f), s * 0.09f, new Color(1f, 0.92f, 0.65f, 0.92f));
            }
            else if (iconType == 1) // Chiêu 2: Vòng xoáy / kết giới
            {
                DrawRing(c, s * 0.30f, themeCol);
                DrawRing(c, s * 0.19f, new Color(0.95f, 0.95f, 1f, 0.92f));
                DrawCircle(c, s * 0.08f, Color.white);
            }
            else if (iconType == 2) // Chiêu 3: Tuyệt kỹ bùng nổ
            {
                DrawCircle(c, s * 0.22f, themeCol);
                DrawRoundedBox(new Rect(c.x - s * 0.06f, c.y - s * 0.34f, s * 0.12f, s * 0.68f), Color.white);
                DrawRoundedBox(new Rect(c.x - s * 0.34f, c.y - s * 0.06f, s * 0.68f, s * 0.12f), new Color(1f, 0.92f, 0.55f, 0.95f));
            }
            else if (iconType == 3) // HP GỐC (Máu): Chữ thập đỏ ngọc phát sáng
            {
                DrawRoundedBox(new Rect(c.x - s * 0.09f, c.y - s * 0.28f, s * 0.18f, s * 0.56f), new Color(1.0f, 0.34f, 0.38f, 0.98f));
                DrawRoundedBox(new Rect(c.x - s * 0.28f, c.y - s * 0.09f, s * 0.56f, s * 0.18f), new Color(1.0f, 0.34f, 0.38f, 0.98f));
                DrawCircle(c, s * 0.09f, new Color(1f, 0.88f, 0.88f, 0.96f));
            }
            else if (iconType == 4) // NỘI NĂNG GỐC: Tinh thể năng lượng lam ngọc phát sáng
            {
                DrawRing(c, s * 0.28f, new Color(0.28f, 0.82f, 1.0f, 0.96f));
                DrawCircle(c, s * 0.18f, new Color(0.20f, 0.72f, 1.0f, 0.96f));
                DrawCircle(c, s * 0.09f, new Color(0.92f, 0.99f, 1.0f, 0.98f));
            }
            else if (iconType == 5) // SỨC ĐÁNH GỐC: Lưỡi kiếm / Chiến ấn cam-vàng rực cháy
            {
                DrawRoundedBox(new Rect(c.x - s * 0.07f, c.y - s * 0.31f, s * 0.14f, s * 0.50f), new Color(1.0f, 0.86f, 0.32f, 0.98f));
                DrawRoundedBox(new Rect(c.x - s * 0.22f, c.y + s * 0.06f, s * 0.44f, s * 0.09f), new Color(1.0f, 0.52f, 0.16f, 0.98f));
                DrawRoundedBox(new Rect(c.x - s * 0.05f, c.y + s * 0.15f, s * 0.10f, s * 0.16f), new Color(0.92f, 0.72f, 0.36f, 0.96f));
                DrawCircle(c + new Vector2(0f, -s * 0.12f), s * 0.08f, Color.white);
            }
            else // iconType == 6 — GIÁP GỐC: Khiên Chiến Thần vàng kim - bạch ngân vững chãi
            {
                DrawRoundedBox(new Rect(c.x - s * 0.25f, c.y - s * 0.28f, s * 0.50f, s * 0.36f), new Color(0.96f, 0.78f, 0.26f, 0.98f));
                DrawCircle(c + new Vector2(0f, s * 0.08f), s * 0.23f, new Color(0.96f, 0.78f, 0.26f, 0.98f));
                DrawRoundedBox(new Rect(c.x - s * 0.16f, c.y - s * 0.20f, s * 0.32f, s * 0.28f), new Color(0.88f, 0.94f, 1.0f, 0.95f));
                DrawCircle(c, s * 0.08f, Color.white);
            }
        }

        private bool _isWatchingRewardAd;
        private float _rewardAdRemaining;
        private System.Action _pendingAdRewardAction;

        private void StartRewardedAdForTimeSkip(System.Action onCompleted)
        {
            _isWatchingRewardAd = true;
            _rewardAdRemaining = 3.0f;
            _pendingAdRewardAction = onCompleted;
        }

        private void DrawSkillUpgradeUI()
        {
            if (_stats == null) return;
            float sw = Screen.width;
            float sh = Screen.height;
            float uiScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.70f, 1.28f);

            float panelW = Mathf.Min(sw * 0.92f, 990f * uiScale);
            float panelH = Mathf.Min(sh * 0.92f, 640f * uiScale);
            float panelX = (sw - panelW) * 0.5f;
            float panelY = (sh - panelH) * 0.5f;
            float pad = 14f * uiScale;

            // Màu chủ đạo & tên riêng đủ 4 CHIÊU THỨC theo từng hệ
            string classTitle;
            Color classGlowCol;
            string s1Name, s1Desc, s2Name, s2Desc, s3Name, s3Desc, s4Name, s4Desc;
            string passiveTitle, passiveDesc, talentTitle, talentDesc;

            if (currentClass == HeroClass.KiemThanh)
            {
                classTitle = L("Kiếm Thánh", "Blade Saint");
                classGlowCol = new Color(0.32f, 0.78f, 1.0f);
                s1Name = L("CHIÊU 1 — VẠN KIẾM QUY TÔNG", "SKILL 1 — MYRIAD SWORDS");
                s1Desc = L("Giữ [K] tụ trận mưa phi kiếm và giáng Cự Kiếm Thánh 16m gây 285 dame chí mạng diện rộng.", "Hold [K] to rain spirit blades and drop a 16m Titan Sword dealing 285 AoE crit DMG.");
                s2Name = L("CHIÊU 2 — KIẾM VỰC (CÔNG +50%~+86% • TỐC +155%)", "SKILL 2 — BLADE DOMAIN (ATK +50%~+86% • SPD +155%)");
                s2Desc = L("Bật [L] triệu hồi 6 Phi Kiếm hộ thể: +155% tốc chạy, +50%~+86% Công Kiếm & giảm 30%~52% ST.", "Press [L] to summon 6 Spirit Blades: +155% move speed, +50%~+86% ATK & 30%~52% DMG reduction.");
                s3Name = L("CHIÊU 3 — NGŨ ẢNH TRẢM TRẬN", "SKILL 3 — FIVE-SHADOW PENTAGRAM");
                s3Desc = L("5 ảo ảnh chém ngôi sao 5 cánh, hợp thể Bóng Kiếm Thánh chém chéo 340 dame chí mạng nổ ấn!", "5 phantoms carve a star seal, merging into a Giant Blade Shadow for a 340 crit finisher!");
                s4Name = L("CHIÊU 4 — THỨ NGUYÊN TRẢM (TUYỆT KỸ ẨN)", "SKILL 4 — RIFT SEVER (HIDDEN ULTIMATE)");
                s4Desc = L("Tích 3/6 chấm trong Kiếm Vực mở Thứ Nguyên Trảm [K]; tích đủ 6/6 chấm gây thêm +30% sát thương chí mạng!", "Charge 3/6 dots in Blade Domain to unlock Atomic Slash [K]; at 6/6 dots deals +30% bonus crit DMG!");
                passiveTitle = L("BỊ ĐỘNG — KIẾM Ý LIÊN HOÀN (TÍCH 6 TẦNG)", "PASSIVE — BLADE INTENT (6 STACKS)");
                passiveDesc = L("Mỗi đòn chém trúng gắn Ấn Kiếm Ý (3 tầng nổ chí mạng) và tích +1 tầng Kiếm Ý (tối đa 6 tầng, +30% ST & +30% Tốc Đánh trong 5.5s).", "Hits apply Sword Mark (3 stacks detonate) and grant +1 Blade Intent stack (max 6: +30% DMG & +30% ATK SPD for 5.5s).");
                talentTitle = L("THIÊN PHÚ — NGỰ KIẾM VÔ SONG", "TALENT — SUPREME SWORDMASTER");
                talentDesc = L("Mỗi cấp nâng Chỉ Số Gốc & 4 Chiêu Thức (Cấp 1→7 MAX) khuếch đại cực mạnh uy lực Phi Kiếm, Vạn Kiếm, Ngũ Ảnh Trảm và Thứ Nguyên Trảm.", "Upgrading Base Stats & all 4 Skills (Lv 1→7 MAX) massively amplifies all Blade Saint abilities.");
            }
            else if (currentClass == HeroClass.LongToc)
            {
                classTitle = L("Long Tộc", "Dragonkin");
                classGlowCol = new Color(1.0f, 0.42f, 0.16f);
                s1Name = L("CHIÊU 1 — CƯỠI HỎA LONG", "SKILL 1 — FLAME DRAGON RIDE");
                s1Desc = L("Triệu hồi Hỏa Long ngự không càn quét, phun mưa cầu lửa và thiêu đốt diện rộng kẻ địch.", "Summon a Flame Dragon mount to soar, rain fireballs, and ignite enemies across a wide area.");
                s2Name = L("CHIÊU 2 — TRIỆU HỒI TAM LONG", "SKILL 2 — TRI-DRAGON SUMMON");
                s2Desc = L("Triệu hồi 3 Thần Long hộ thể & khai hỏa Tam Long Pháo trong 3s (nếu hết 3s đếm ngược mà không kéo tung chiêu, 3 Rồng tự biến mất).", "Summon 3 Guardian Dragons & fire Tri-Dragon Cannon within 3s (vanishes automatically if the 3s countdown expires).");
                s3Name = L("CHIÊU 3 — LONG TRẢO XÉ ĐẤT", "SKILL 3 — DRAGON CLAW RIFT");
                s3Desc = L("Song Long Trảo 3D khổng lồ cào nứt chữ X 18m làm phun trào nham thạch và cột lửa Long Viêm.", "Twin giant 3D Dragon Claws rend an 18m X-rift erupting magma pillars and dragonfire.");
                s4Name = L("CHIÊU 4 — LONG TỨC QUÉT NGANG (TUYỆT KỸ ẨN)", "SKILL 4 — DRAGON BREATH SWEEP (HIDDEN)");
                s4Desc = L("Nhấn [J+K] khai hỏa luồng tia Long Hỏa hủy diệt quét ngang xuyên thấu toàn bộ mục tiêu trước mặt!", "Press [J+K] to unleash a piercing Dragonfire beam sweeping across all enemies ahead!");
                passiveTitle = L("BỊ ĐỘNG — SONG LONG CỘNG HƯỞNG (TÍCH 5 TẦNG → x2)", "PASSIVE — TWIN DRAGON ECHO (5 STACKS → x2)");
                passiveDesc = L("Chủ động đánh/tung chiêu tích +1 tầng Long Hồn (tối đa 5 tầng). Đủ 5 tầng: hành động kế tiếp kích hoạt 2 LẦN LIÊN TIẾP (đánh thường bắn đôi, kỹ năng 0s hồi chiêu + hoàn Nội Năng)!", "Active attacks/skills grant +1 Dragon Soul (max 5). At 5 stacks, your next action triggers TWICE in a row (double basic attack or 0s CD + energy refund on skills)!");
                talentTitle = L("THIÊN PHÚ — VIÊM LONG CHI NỘ", "TALENT — DRAGONFLAME WRATH");
                talentDesc = L("Mỗi cấp nâng Chỉ Số Gốc & 4 Chiêu Thức (Cấp 1→7 MAX) gia tăng mạnh uy lực Cầu Lửa, Tam Long Pháo, Long Trảo và Long Tức.", "Upgrading Base Stats & all 4 Skills (Lv 1→7 MAX) boosts Fire Orbs, Tri-Dragon Cannon, Claws & Breath.");
            }
            else
            {
                classTitle = L("Tu La", "Asura");
                classGlowCol = new Color(0.68f, 0.30f, 1.0f);
                s1Name = L("CHIÊU 1 — TU LA BỘC PHÁ", "SKILL 1 — ASURA BURST");
                s1Desc = L("Lướt tốc độ cao tung quyền Bộc Phá nổ sóng xung kích diện rộng gây sát thương và làm Choáng.", "Dash at blinding speed and unleash an explosive shockwave punch dealing AoE DMG & Stun.");
                s2Name = L("CHIÊU 2 — TU LA PHÁP TƯỚNG", "SKILL 2 — ASURA SOVEREIGN");
                s2Desc = L("Bật [L] triệu hồi Pháp Tướng Song Đại Kiếm Hắc Hỏa: TĂNG MẠNH Chịu Đựng, Giáp, HP tối đa và Công!", "Press [L] to awaken the Twin-Odachi Asura Sovereign: massively boosts Tenacity, DEF, Max HP & ATK!");
                s3Name = L("CHIÊU 3 — TU LA ĐỊA NGỤC TRẢO", "SKILL 3 — ASURA ABYSSAL GRASP");
                s3Desc = L("Đại Quỷ Thần Địa Ngục khổng lồ (4 sừng, 3 mắt, 2 tay vuốt sắc) trồi lên bóp nghiến mục tiêu!", "A colossal 4-horned Abyssal Demon rises from below to crush targets in its claws!");
                s4Name = L("CHIÊU 4 — SONG THIÊN THẠCH & HỎA LONG TRẢM (ẨN)", "SKILL 4 — TWIN METEORS & FLAME CLEAVE (HIDDEN)");
                s4Desc = L("Trong Pháp Tướng: Giữ [K] ném Song Thiên Thạch 260 dame chí mạng + Choáng, hoặc [J+K] Hỏa Long Trảm!", "In Sovereign form: Hold [K] for Twin Meteors (260 crit + Stun) or [J+K] for Flame Dragon Cleave!");
                passiveTitle = L("BỊ ĐỘNG — HUYẾT CHIẾN TU LA (5 CHẤM KHI BỊ ĐÁNH TRÚNG)", "PASSIVE — ASURA BLOODRUSH (5 DOTS WHEN HIT)");
                passiveDesc = L("Mỗi lần bị quái/Boss đánh trúng tích +1 chấm (tối đa 5 chấm trong 7s): tăng tối đa +20% Tốc Chạy, +15% Máu Tối Đa, +15% Tốc Đánh & +15% Hút Máu!", "Taking hits grants +1 dot (max 5 for 7s): up to +20% Move Speed, +15% Max HP, +15% Attack Speed & +15% Lifesteal!");
                talentTitle = L("THIÊN PHÚ — HẮC HỎA BẤT DIỆT", "TALENT — ETERNAL OBSIDIAN FLAME");
                talentDesc = L("Nâng cấp Chỉ Số Gốc & 4 Chiêu Thức (Cấp 1→7 MAX) giúp Pháp Tướng cực trâu, Song Thiên Thạch và Đại Quỷ bóp cực khủng.", "Upgrading Base Stats & all 4 Skills (Lv 1→7 MAX) maximizes Sovereign tankiness, Meteors & Abyssal Grasp.");
            }

            EnsureSkillUiAssets();

            // Nền tối mờ toàn màn hình
            GUI.color = new Color(0.02f, 0.03f, 0.09f, 0.72f);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Khung kính huyền ảo vẽ tay (skill_panel_frame.png) + ánh hào quang nền
            if (_skillFrameTex != null)
            {
                Rect frameRect = new Rect(panelX - 18f * uiScale, panelY - 16f * uiScale, panelW + 36f * uiScale, panelH + 32f * uiScale);
                GUI.DrawTexture(frameRect, _skillFrameTex, ScaleMode.StretchToFill, true);
            }
            else
            {
                DrawRoundedBox(new Rect(panelX - 4f, panelY - 4f, panelW + 8f, panelH + 8f), new Color(0.24f, 0.62f, 1.0f, 0.45f));
                DrawRoundedBox(new Rect(panelX - 2f, panelY - 2f, panelW + 4f, panelH + 4f), new Color(0.42f, 0.72f, 1.0f, 0.92f));
                DrawRoundedBox(new Rect(panelX, panelY, panelW, panelH), new Color(0.06f, 0.09f, 0.21f, 0.96f));
            }

            // === HEADER (gọn, sắc nét, ưu tiên icon) ===
            float headerY = panelY + 12f * uiScale;
            float headerH = 38f * uiScale;

            Vector2 crestCenter = new Vector2(panelX + pad + 20f * uiScale, headerY + headerH * 0.5f);
            DrawCircle(crestCenter, 21f * uiScale, new Color(classGlowCol.r, classGlowCol.g, classGlowCol.b, 0.36f));
            DrawCircle(crestCenter, 16f * uiScale, classGlowCol);
            DrawRing(crestCenter, 16f * uiScale, new Color(0.95f, 0.95f, 1f, 0.95f));
            if (_skillIconTabTalent != null)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(crestCenter.x - 12f * uiScale, crestCenter.y - 12f * uiScale, 24f * uiScale, 24f * uiScale), _skillIconTabTalent, ScaleMode.ScaleToFit, true);
            }

            GUI.color = new Color(0.97f, 0.98f, 1.0f);
            _guiBannerStyle.fontSize = Mathf.Max(15, Mathf.RoundToInt(20 * uiScale));
            _guiBannerStyle.alignment = TextAnchor.MiddleLeft;
            GUI.Label(new Rect(panelX + pad + 46f * uiScale, headerY, 340f * uiScale, headerH),
                $"{classTitle}", _guiBannerStyle);
            _guiBannerStyle.alignment = TextAnchor.MiddleCenter;

            // Nút đóng đỏ X bo tròn bóng mượt góc trên phải
            float closeSize = 32f * uiScale;
            float closeX = panelX + panelW - pad - closeSize;
            DrawRoundedBox(new Rect(closeX - 1.5f, headerY + 1.5f, closeSize + 3f, closeSize + 3f), new Color(1.0f, 0.55f, 0.55f, 0.85f));
            DrawRoundedBox(new Rect(closeX, headerY + 3f, closeSize, closeSize), new Color(0.86f, 0.20f, 0.24f, 0.98f));
            GUI.color = Color.white;
            _guiSwitchStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(16 * uiScale));
            GUI.Label(new Rect(closeX, headerY + 3f, closeSize, closeSize), "✕", _guiSwitchStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(new Rect(closeX, headerY + 3f, closeSize, closeSize), ""))
                ToggleSkillPanel();

            // Pill KIM CƯƠNG XANH (icon + số)
            float dmW = 166f * uiScale;
            float dmX = closeX - dmW - 10f * uiScale;
            DrawRoundedBox(new Rect(dmX - 1.5f, headerY + 2.5f, dmW + 3f, headerH - 5f), new Color(0.36f, 0.88f, 1.0f, 0.80f));
            DrawRoundedBox(new Rect(dmX, headerY + 4f, dmW, headerH - 8f), new Color(0.06f, 0.14f, 0.28f, 0.95f));
            Texture2D blueGemTex = RedLootInventory.GetBlueDiamondIcon();
            float gemIconSize = headerH - 12f;
            if (blueGemTex != null)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(dmX + 10f * uiScale, headerY + 6f, gemIconSize, gemIconSize), blueGemTex, ScaleMode.ScaleToFit, true);
            }
            GUI.color = new Color(0.82f, 0.98f, 1.0f);
            _guiSwitchStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13 * uiScale));
            GUI.Label(new Rect(dmX + gemIconSize + 10f * uiScale, headerY + 4f, dmW - gemIconSize - 14f * uiScale, headerH - 8f), $"{_stats.diamonds:N0}", _guiSwitchStyle);

            // Pill LINH LỰC (icon tia sét vàng + số)
            float spW = 216f * uiScale;
            float spX = dmX - spW - 10f * uiScale;
            DrawRoundedBox(new Rect(spX - 1.5f, headerY + 2.5f, spW + 3f, headerH - 5f), new Color(0.98f, 0.80f, 0.30f, 0.82f));
            DrawRoundedBox(new Rect(spX, headerY + 4f, spW, headerH - 8f), new Color(0.09f, 0.12f, 0.25f, 0.95f));
            if (_skillIconTabOverview != null)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(spX + 9f * uiScale, headerY + 6f, gemIconSize, gemIconSize), _skillIconTabOverview, ScaleMode.ScaleToFit, true);
            }
            GUI.color = new Color(1.0f, 0.90f, 0.42f);
            _guiSwitchStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13 * uiScale));
            GUI.Label(new Rect(spX + gemIconSize + 8f * uiScale, headerY + 4f, spW - gemIconSize - 14f * uiScale, headerH - 8f),
                $"{_stats.skillPoints:N0}", _guiSwitchStyle);
            GUI.color = Color.white;

            // === CỘT TRÁI: 3 TAB ICON LỚN + ĐỘT PHÁ HOA SEN + HOÀN LINH LỰC ===
            float bodyY = headerY + headerH + 14f * uiScale;
            float footH = 36f * uiScale;
            float bodyH = (panelY + panelH - footH - 12f * uiScale) - bodyY;
            float leftColW = 114f * uiScale;
            float tabH = 68f * uiScale;
            float tabGap = 8f * uiScale;

            for (int i = 0; i < SkillPanelTabNames.Length; i++)
            {
                Rect tRect = new Rect(panelX + pad, bodyY + i * (tabH + tabGap), leftColW, tabH);
                bool active = (_skillPanelTabIndex == i);

                if (active)
                {
                    DrawRoundedBox(new Rect(tRect.x - 2.5f, tRect.y - 2.5f, tRect.width + 5f, tRect.height + 5f), new Color(1.0f, 0.92f, 0.48f, 0.96f));
                    DrawRoundedBox(tRect, new Color(0.98f, 0.72f, 0.22f, 0.98f));
                    DrawRoundedBox(new Rect(tRect.x + 2f, tRect.y + 2f, tRect.width - 4f, tRect.height * 0.42f), new Color(1.0f, 0.96f, 0.70f, 0.36f));
                }
                else
                {
                    DrawRoundedBox(new Rect(tRect.x - 1.5f, tRect.y - 1.5f, tRect.width + 3f, tRect.height + 3f), new Color(0.32f, 0.52f, 0.88f, 0.55f));
                    DrawRoundedBox(tRect, new Color(0.10f, 0.17f, 0.35f, 0.92f));
                }

                Texture2D tabTex = i == 0 ? _skillIconTabOverview : (i == 1 ? _skillIconTabSkills : _skillIconTabTalent);
                float iconSz = 38f * uiScale;
                if (tabTex != null)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(tRect.x + (tRect.width - iconSz) * 0.5f, tRect.y + (tRect.height - iconSz) * 0.5f, iconSz, iconSz),
                        tabTex, ScaleMode.ScaleToFit, true);
                }

                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(tRect, ""))
                    _skillPanelTabIndex = i;
            }
            GUI.color = Color.white;

            // Đã gỡ bỏ mục Kim Đan (Golden Core / Đột Phá Cảnh Giới) khỏi Bảng Kỹ Năng theo yêu cầu.

            // === KHU VỰC NỘI DUNG BÊN PHẢI (CHỈ NÂNG CẤP 4 CHỈ SỐ GỐC + XEM MÔ TẢ CHIÊU THỨC) ===
            float contentX = panelX + pad + leftColW + 14f * uiScale;
            float contentW = (panelX + panelW - pad) - contentX;

            if (_skillPanelTabIndex == 0)
            {
                float rowH = 78f * uiScale;
                float rowGap = 8f * uiScale;
                float sectionH = 26f * uiScale;
                float scrollBarPad = 16f * uiScale;
                float innerW = contentW - scrollBarPad;
                float totalContentH = sectionH + (rowH + rowGap) * 4f + 8f * uiScale + sectionH + (rowH + rowGap) * 4f + 6f * uiScale;

                _skillPanelScrollPos = GUI.BeginScrollView(
                    new Rect(contentX, bodyY, contentW, bodyH),
                    _skillPanelScrollPos,
                    new Rect(0f, 0f, innerW, totalContentH),
                    false,
                    true);

                float curY = 0f;

                DrawUpgradeSectionHeader(new Rect(0f, curY, innerW, sectionH),
                    L("✦  CHỈ SỐ GỐC", "✦  BASE STATS"),
                    new Color(1.0f, 0.84f, 0.36f), uiScale, _skillIconLotus);
                curY += sectionH + 4f * uiScale;

                long atkCost = _stats.GetStatCostNext(0);
                int atkBulkStep = _stats.GetBestAffordableBulkStep(0, out long atkBulkCost);
                DrawUpgradeCard(
                    new Rect(0f, curY, innerW, rowH),
                    L("SỨC ĐÁNH", "ATK"),
                    $"{Mathf.RoundToInt(_stats.baseAttack):N0} / 1,000,000   •   {Mathf.RoundToInt(_stats.currentAttack):N0} (x{_stats.BasicAttackMultiplier:0.0})",
                    "",
                    new Color(1.0f, 0.58f, 0.16f),
                    5,
                    Mathf.RoundToInt(_stats.baseAttack),
                    PlayerStats.MaxAttackUpgradeLevel,
                    atkCost,
                    atkBulkStep > 0 ? atkBulkCost : -1,
                    atkBulkStep,
                    uiScale,
                    () => _stats.TryUpgradeStatMulti(0, 1),
                    () => _stats.TryUpgradeStatMulti(0, atkBulkStep));
                curY += rowH + rowGap;

                long hpCost = _stats.GetStatCostNext(1);
                int hpBulkStep = _stats.GetBestAffordableBulkStep(1, out long hpBulkCost);
                DrawUpgradeCard(
                    new Rect(0f, curY, innerW, rowH),
                    "HP",
                    $"{Mathf.RoundToInt(_stats.baseMaxHp):N0} / 1,000,000   •   {Mathf.RoundToInt(_stats.maxHp):N0}",
                    "",
                    new Color(0.96f, 0.28f, 0.42f),
                    3,
                    Mathf.RoundToInt(_stats.baseMaxHp),
                    PlayerStats.MaxHpUpgradeLevel,
                    hpCost,
                    hpBulkStep > 0 ? hpBulkCost : -1,
                    hpBulkStep,
                    uiScale,
                    () => _stats.TryUpgradeStatMulti(1, 1),
                    () => _stats.TryUpgradeStatMulti(1, hpBulkStep));
                curY += rowH + rowGap;

                long armCost = _stats.GetStatCostNext(2);
                int armBulkStep = _stats.GetBestAffordableBulkStep(2, out long armBulkCost);
                DrawUpgradeCard(
                    new Rect(0f, curY, innerW, rowH),
                    L("GIÁP", "DEF"),
                    $"{Mathf.RoundToInt(_stats.baseArmor):N0} / 1,000,000   •   {Mathf.RoundToInt(_stats.currentArmor):N0} (-{_stats.ArmorDamageReductionPercent:0.0}%)",
                    "",
                    new Color(0.98f, 0.80f, 0.26f),
                    6,
                    Mathf.RoundToInt(_stats.baseArmor),
                    PlayerStats.MaxArmorUpgradeLevel,
                    armCost,
                    armBulkStep > 0 ? armBulkCost : -1,
                    armBulkStep,
                    uiScale,
                    () => _stats.TryUpgradeStatMulti(2, 1),
                    () => _stats.TryUpgradeStatMulti(2, armBulkStep));
                curY += rowH + rowGap;

                long engCost = _stats.GetStatCostNext(3);
                int engBulkStep = _stats.GetBestAffordableBulkStep(3, out long engBulkCost);
                DrawUpgradeCard(
                    new Rect(0f, curY, innerW, rowH),
                    L("NỘI NĂNG", "MP"),
                    $"{Mathf.RoundToInt(_stats.baseMaxEnergy):N0} / 1,000,000   •   +{_stats.energyRegenPerSec:N0}/s",
                    "",
                    new Color(0.24f, 0.78f, 1.0f),
                    4,
                    Mathf.RoundToInt(_stats.baseMaxEnergy),
                    PlayerStats.MaxEnergyUpgradeLevel,
                    engCost,
                    engBulkStep > 0 ? engBulkCost : -1,
                    engBulkStep,
                    uiScale,
                    () => _stats.TryUpgradeStatMulti(3, 1),
                    () => _stats.TryUpgradeStatMulti(3, engBulkStep));
                curY += rowH + rowGap + 8f * uiScale;

                DrawUpgradeSectionHeader(new Rect(0f, curY, innerW, sectionH),
                    L($"✦  4 CHIÊU THỨC — {classTitle.ToUpper()}", $"✦  4 SKILLS — {classTitle.ToUpper()}"),
                    new Color(0.86f, 0.56f, 1.0f), uiScale, _skillIconTabSkills);
                curY += sectionH + 4f * uiScale;

                DrawAllFourSkillCards(0f, curY, innerW, rowH, rowGap, s1Name, s1Desc, s2Name, s2Desc, s3Name, s3Desc, s4Name, s4Desc, classGlowCol, uiScale);

                GUI.EndScrollView();
            }
            else if (_skillPanelTabIndex == 1)
            {
                float cardGap = 9f * uiScale;
                float skillCardH = Mathf.Floor((bodyH - cardGap * 3f) * 0.25f);
                DrawAllFourSkillCards(contentX, bodyY, contentW, skillCardH, cardGap, s1Name, s1Desc, s2Name, s2Desc, s3Name, s3Desc, s4Name, s4Desc, classGlowCol, uiScale);
            }
            else
            {
                // Tab Thiên Phú: 4 ô chỉ số trực quan bằng Icon lớn + 2 thẻ ngắn Bị Động / Thiên Phú
                Rect infoRect = new Rect(contentX, bodyY, contentW, bodyH);
                DrawRoundedBox(new Rect(infoRect.x - 1.5f, infoRect.y - 1.5f, infoRect.width + 3f, infoRect.height + 3f),
                    new Color(classGlowCol.r, classGlowCol.g, classGlowCol.b, 0.55f));
                DrawRoundedBox(infoRect, new Color(0.08f, 0.13f, 0.28f, 0.92f));

                float statBoxGap = 10f * uiScale;
                float statBoxW = (infoRect.width - 36f * uiScale - statBoxGap * 3f) * 0.25f;
                float statBoxH = 128f * uiScale;
                float statStartX = infoRect.x + 18f * uiScale;
                float statStartY = infoRect.y + 22f * uiScale;

                string[] statVals = {
                    $"{Mathf.RoundToInt(_stats.currentAttack):N0}",
                    $"{Mathf.RoundToInt(_stats.maxHp):N0}",
                    $"{Mathf.RoundToInt(_stats.currentArmor):N0}",
                    $"{Mathf.RoundToInt(_stats.maxEnergy):N0}"
                };
                int[] statIcons = { 5, 3, 6, 4 };
                Color[] statCols = {
                    new Color(1.0f, 0.62f, 0.20f),
                    new Color(0.98f, 0.34f, 0.48f),
                    new Color(0.98f, 0.82f, 0.28f),
                    new Color(0.28f, 0.82f, 1.0f)
                };

                for (int k = 0; k < 4; k++)
                {
                    Rect sb = new Rect(statStartX + k * (statBoxW + statBoxGap), statStartY, statBoxW, statBoxH);
                    DrawRoundedBox(new Rect(sb.x - 1f, sb.y - 1f, sb.width + 2f, sb.height + 2f), new Color(statCols[k].r, statCols[k].g, statCols[k].b, 0.55f));
                    DrawRoundedBox(sb, new Color(0.09f, 0.15f, 0.32f, 0.95f));
                    float ic = 62f * uiScale;
                    DrawSkillSlotIcon(new Rect(sb.x + (sb.width - ic) * 0.5f, sb.y + 14f * uiScale, ic, ic), statCols[k], statIcons[k]);
                    GUI.color = statCols[k];
                    _guiSwitchStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(14 * uiScale));
                    GUI.Label(new Rect(sb.x + 4f, sb.y + ic + 22f * uiScale, sb.width - 8f, 26f * uiScale), statVals[k], _guiSwitchStyle);
                }

                float card2Y = statStartY + statBoxH + 18f * uiScale;
                float card2H = (infoRect.yMax - card2Y - 22f * uiScale) * 0.5f - 6f * uiScale;
                Rect pCard = new Rect(statStartX, card2Y, infoRect.width - 36f * uiScale, card2H);
                DrawRoundedBox(new Rect(pCard.x - 1f, pCard.y - 1f, pCard.width + 2f, pCard.height + 2f), new Color(1.0f, 0.82f, 0.32f, 0.50f));
                DrawRoundedBox(pCard, new Color(0.10f, 0.16f, 0.34f, 0.92f));
                if (_skillIconTabOverview != null)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(pCard.x + 14f * uiScale, pCard.y + (pCard.height - 44f * uiScale) * 0.5f, 44f * uiScale, 44f * uiScale), _skillIconTabOverview, ScaleMode.ScaleToFit, true);
                }
                GUI.color = new Color(1.0f, 0.88f, 0.36f);
                _guiBannerStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(16 * uiScale));
                GUI.Label(new Rect(pCard.x + 68f * uiScale, pCard.y, pCard.width - 80f * uiScale, pCard.height), passiveTitle, _guiBannerStyle);

                Rect tCard = new Rect(statStartX, card2Y + card2H + 12f * uiScale, infoRect.width - 36f * uiScale, card2H);
                DrawRoundedBox(new Rect(tCard.x - 1f, tCard.y - 1f, tCard.width + 2f, tCard.height + 2f), new Color(0.45f, 0.88f, 1.0f, 0.50f));
                DrawRoundedBox(tCard, new Color(0.10f, 0.16f, 0.34f, 0.92f));
                if (_skillIconTabTalent != null)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(tCard.x + 14f * uiScale, tCard.y + (tCard.height - 44f * uiScale) * 0.5f, 44f * uiScale, 44f * uiScale), _skillIconTabTalent, ScaleMode.ScaleToFit, true);
                }
                GUI.color = new Color(0.50f, 0.92f, 1.0f);
                GUI.Label(new Rect(tCard.x + 68f * uiScale, tCard.y, tCard.width - 80f * uiScale, tCard.height), talentTitle, _guiBannerStyle);
                GUI.color = Color.white;
            }

            // === FOOTER (gọn sạch — chỉ giữ nút Hoàn Linh Lực bo tròn bóng mượt, bỏ text chú thích dài) ===
            float footY = panelY + panelH - footH - 4f * uiScale;
            long totalSpent = _stats.TotalSpentSkillPoints;
            float resetW = leftColW;
            Rect resetRect = new Rect(panelX + pad, footY + 2f, resetW, footH - 4f);
            DrawRoundedBox(new Rect(resetRect.x - 1.5f, resetRect.y - 1.5f, resetRect.width + 3f, resetRect.height + 3f),
                totalSpent > 0 ? new Color(0.45f, 0.88f, 1.0f, 0.90f) : new Color(0.24f, 0.34f, 0.54f, 0.50f));
            DrawRoundedBox(resetRect,
                totalSpent > 0 ? new Color(0.14f, 0.44f, 0.78f, 0.96f) : new Color(0.10f, 0.14f, 0.26f, 0.80f));
            GUI.color = totalSpent > 0 ? Color.white : new Color(0.52f, 0.60f, 0.74f);
            _guiSwitchStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.5f * uiScale));
            GUI.Label(resetRect, $"↺  {L("Hoàn", "Reset")}", _guiSwitchStyle);
            if (totalSpent > 0)
            {
                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(resetRect, ""))
                {
                    _stats.ResetUpgrades();
                    _statusBannerText = L("ĐÃ HOÀN LẠI 100% LINH LỰC!", "REFUNDED 100% SPIRIT ESSENCE!");
                    _statusBannerTimer = 1.4f;
                }
            }
            GUI.color = Color.white;

            // Popup giả lập Xem Quảng Cáo 3 giây -> trừ ngay 30 phút (1,800 giây) thời gian nâng cấp!
            if (_isWatchingRewardAd)
            {
                if (Event.current.type == EventType.Repaint)
                {
                    _rewardAdRemaining -= Time.unscaledDeltaTime;
                    if (_rewardAdRemaining <= 0f)
                    {
                        _isWatchingRewardAd = false;
                        var cb = _pendingAdRewardAction;
                        _pendingAdRewardAction = null;
                        cb?.Invoke();
                    }
                }

                GUI.color = new Color(0f, 0f, 0f, 0.82f);
                GUI.DrawTexture(new Rect(0f, 0f, sw, sh), Texture2D.whiteTexture);

                float adW = Mathf.Min(sw * 0.78f, 440f * uiScale);
                float adH = 190f * uiScale;
                float adX = (sw - adW) * 0.5f;
                float adY = (sh - adH) * 0.5f;

                DrawRoundedBox(new Rect(adX - 2f, adY - 2f, adW + 4f, adH + 4f), new Color(0.36f, 0.98f, 0.52f, 0.95f));
                DrawRoundedBox(new Rect(adX, adY, adW, adH), new Color(0.06f, 0.12f, 0.16f, 0.98f));

                GUI.color = new Color(0.45f, 1.0f, 0.60f);
                _guiBannerStyle.fontSize = Mathf.Max(15, Mathf.RoundToInt(19 * uiScale));
                GUI.Label(new Rect(adX + 16f, adY + 24f * uiScale, adW - 32f, 34f * uiScale),
                    L("▶ ĐANG XEM QUẢNG CÁO THƯỞNG", "▶ WATCHING REWARDED AD"), _guiBannerStyle);

                GUI.color = Color.white;
                _guiSwitchStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(16 * uiScale));
                GUI.Label(new Rect(adX + 16f, adY + 72f * uiScale, adW - 32f, 36f * uiScale),
                    L($"Nhận thưởng (-30 phút) sau: {Mathf.CeilToInt(Mathf.Max(0f, _rewardAdRemaining))} giây...",
                      $"Reward (-30 min) in: {Mathf.CeilToInt(Mathf.Max(0f, _rewardAdRemaining))}s..."), _guiSwitchStyle);

                // Thanh tiến trình 3 giây
                float pW = adW - 60f * uiScale;
                float pRatio = Mathf.Clamp01(1f - (_rewardAdRemaining / 3.0f));
                GUI.color = new Color(0.10f, 0.18f, 0.22f, 0.95f);
                GUI.DrawTexture(new Rect(adX + 30f * uiScale, adY + 126f * uiScale, pW, 12f * uiScale), Texture2D.whiteTexture);
                GUI.color = new Color(0.32f, 0.96f, 0.52f, 1f);
                GUI.DrawTexture(new Rect(adX + 30f * uiScale, adY + 126f * uiScale, pW * pRatio, 12f * uiScale), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
        }

        private void DrawUpgradeSectionHeader(Rect r, string title, Color col, float uiScale, Texture2D iconTex = null)
        {
            DrawRoundedBox(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(col.r, col.g, col.b, 0.38f));
            DrawRoundedBox(r, new Color(col.r * 0.16f, col.g * 0.14f, col.b * 0.24f, 0.82f));
            float textOffset = 10f * uiScale;
            if (iconTex != null)
            {
                float ic = r.height - 4f * uiScale;
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(r.x + 8f * uiScale, r.y + 2f * uiScale, ic, ic), iconTex, ScaleMode.ScaleToFit, true);
                textOffset = 14f * uiScale + ic;
            }
            GUI.color = col;
            _guiSwitchStyle.alignment = TextAnchor.MiddleLeft;
            _guiSwitchStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12.5f * uiScale));
            GUI.Label(new Rect(r.x + textOffset, r.y, r.width - textOffset - 10f * uiScale, r.height), title, _guiSwitchStyle);
            _guiSwitchStyle.alignment = TextAnchor.MiddleCenter;
            GUI.color = Color.white;
        }

        private string FormatSkillDamageLine(int lv)
        {
            int curPct = PlayerStats.GetSkillDamageBonusPercent(lv);
            if (lv >= PlayerStats.MaxSkillLevel)
                return $"Lv {lv + 1}/{PlayerStats.MaxSkillLevel + 1} (MAX)   •   +{curPct}%";

            int nextPct = PlayerStats.GetSkillDamageBonusPercent(lv + 1);
            return $"Lv {lv + 1}/{PlayerStats.MaxSkillLevel + 1}   •   +{curPct}% → +{nextPct}%";
        }

        private void DrawAllFourSkillCards(
            float x,
            float startY,
            float w,
            float cardH,
            float gap,
            string s1Name, string s1Desc,
            string s2Name, string s2Desc,
            string s3Name, string s3Desc,
            string s4Name, string s4Desc,
            Color classGlowCol,
            float uiScale)
        {
            // Mở tại NPC Sư Phụ -> cho phép nâng cấp CẢ 4 Chỉ Số Gốc LẪN 4 Chiêu Thức!
            if (_skillPanelOpenedViaMaster)
            {
                int c1 = _stats.GetSkillUpgradeCost(_stats.skill1Level);
                DrawUpgradeCard(
                    new Rect(x, startY, w, cardH),
                    s1Name,
                    FormatSkillDamageLine(_stats.skill1Level),
                    "",
                    classGlowCol,
                    0,
                    _stats.skill1Level,
                    PlayerStats.MaxSkillLevel,
                    c1,
                    -1,
                    0,
                    uiScale,
                    () => _stats.TryUpgradeSkillSlot(1),
                    null,
                    _stats.GetSkillUpgradeDurationSec(_stats.skill1Level),
                    _stats.IsSkillUpgrading(1),
                    _stats.GetSkillUpgradeRemainingSec(1),
                    () => _stats.TryInstantFinishSkillWithDiamonds(1),
                    () => StartRewardedAdForTimeSkip(() => _stats.ApplyAdTimeReductionSkill(1, 1800)));

                int c2 = _stats.GetSkillUpgradeCost(_stats.skill2Level);
                DrawUpgradeCard(
                    new Rect(x, startY + (cardH + gap), w, cardH),
                    s2Name,
                    FormatSkillDamageLine(_stats.skill2Level),
                    "",
                    classGlowCol,
                    1,
                    _stats.skill2Level,
                    PlayerStats.MaxSkillLevel,
                    c2,
                    -1,
                    0,
                    uiScale,
                    () => _stats.TryUpgradeSkillSlot(2),
                    null,
                    _stats.GetSkillUpgradeDurationSec(_stats.skill2Level),
                    _stats.IsSkillUpgrading(2),
                    _stats.GetSkillUpgradeRemainingSec(2),
                    () => _stats.TryInstantFinishSkillWithDiamonds(2),
                    () => StartRewardedAdForTimeSkip(() => _stats.ApplyAdTimeReductionSkill(2, 1800)));

                int c3 = _stats.GetSkillUpgradeCost(_stats.skill3Level);
                DrawUpgradeCard(
                    new Rect(x, startY + (cardH + gap) * 2f, w, cardH),
                    s3Name,
                    FormatSkillDamageLine(_stats.skill3Level),
                    "",
                    classGlowCol,
                    2,
                    _stats.skill3Level,
                    PlayerStats.MaxSkillLevel,
                    c3,
                    -1,
                    0,
                    uiScale,
                    () => _stats.TryUpgradeSkillSlot(3),
                    null,
                    _stats.GetSkillUpgradeDurationSec(_stats.skill3Level),
                    _stats.IsSkillUpgrading(3),
                    _stats.GetSkillUpgradeRemainingSec(3),
                    () => _stats.TryInstantFinishSkillWithDiamonds(3),
                    () => StartRewardedAdForTimeSkip(() => _stats.ApplyAdTimeReductionSkill(3, 1800)));

                int c4 = _stats.GetSkillUpgradeCost(_stats.skill4Level);
                DrawUpgradeCard(
                    new Rect(x, startY + (cardH + gap) * 3f, w, cardH),
                    s4Name,
                    FormatSkillDamageLine(_stats.skill4Level),
                    "",
                    new Color(1.0f, 0.72f, 0.22f),
                    7,
                    _stats.skill4Level,
                    PlayerStats.MaxSkillLevel,
                    c4,
                    -1,
                    0,
                    uiScale,
                    () => _stats.TryUpgradeSkillSlot(4),
                    null,
                    _stats.GetSkillUpgradeDurationSec(_stats.skill4Level),
                    _stats.IsSkillUpgrading(4),
                    _stats.GetSkillUpgradeRemainingSec(4),
                    () => _stats.TryInstantFinishSkillWithDiamonds(4),
                    () => StartRewardedAdForTimeSkip(() => _stats.ApplyAdTimeReductionSkill(4, 1800)));
                return;
            }

            // Mở nhanh từ nút Kỹ Năng / [U] -> chỉ xem mô tả Chiêu Thức (muốn nâng cấp chiêu phải gặp Sư Phụ!)
            DrawReadOnlySkillInfoCard(new Rect(x, startY, w, cardH), s1Name, s1Desc, classGlowCol, 0, uiScale);
            DrawReadOnlySkillInfoCard(new Rect(x, startY + (cardH + gap), w, cardH), s2Name, s2Desc, classGlowCol, 1, uiScale);
            DrawReadOnlySkillInfoCard(new Rect(x, startY + (cardH + gap) * 2f, w, cardH), s3Name, s3Desc, classGlowCol, 2, uiScale);
            DrawReadOnlySkillInfoCard(new Rect(x, startY + (cardH + gap) * 3f, w, cardH), s4Name, s4Desc, new Color(1.0f, 0.72f, 0.22f), 7, uiScale);
        }

        private void DrawReadOnlySkillInfoCard(Rect rect, string title, string descLine, Color accentCol, int iconType, float uiScale)
        {
            DrawRoundedBox(new Rect(rect.x - 1.5f, rect.y - 1.5f, rect.width + 3f, rect.height + 3f),
                new Color(accentCol.r, accentCol.g, accentCol.b, 0.50f));
            DrawRoundedBox(rect, new Color(0.08f, 0.12f, 0.24f, 0.94f));

            float iconSz = Mathf.Min(rect.height - 16f * uiScale, 54f * uiScale);
            Rect icRect = new Rect(rect.x + 12f * uiScale, rect.y + (rect.height - iconSz) * 0.5f, iconSz, iconSz);
            DrawRoundedBox(new Rect(icRect.x - 1.5f, icRect.y - 1.5f, icRect.width + 3f, icRect.height + 3f),
                new Color(accentCol.r, accentCol.g, accentCol.b, 0.75f));
            DrawRoundedBox(icRect, new Color(0.05f, 0.08f, 0.16f, 0.96f));

            Texture2D skillTex = iconType == 0 ? GetClassSkillIcon("s1")
                               : iconType == 1 ? GetClassSkillIcon("s2")
                               : iconType == 2 ? GetClassSkillIcon("s3")
                               : GetClassSkillIcon("hidden");
            if (skillTex != null)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(icRect.x + 3f, icRect.y + 3f, icRect.width - 6f, icRect.height - 6f), skillTex, ScaleMode.ScaleToFit, true);
            }

            float textX = icRect.xMax + 14f * uiScale;
            float badgeW = 148f * uiScale;
            float textW = rect.xMax - textX - badgeW - 18f * uiScale;
            _guiBoxStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * uiScale));
            _guiBoxStyle.alignment = TextAnchor.MiddleLeft;
            GUI.color = new Color(1.0f, 0.94f, 0.76f);
            GUI.Label(new Rect(textX, rect.y + 8f * uiScale, textW, 22f * uiScale), title, _guiBoxStyle);

            // Nhãn nhỏ nhắc đến gặp NPC Sư Phụ để nâng cấp Chiêu Thức
            Rect hintRect = new Rect(rect.xMax - badgeW - 10f * uiScale, rect.y + (rect.height - 26f * uiScale) * 0.5f, badgeW, 26f * uiScale);
            DrawRoundedBox(hintRect, new Color(0.16f, 0.12f, 0.28f, 0.90f));
            _guiBoxStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.5f * uiScale));
            _guiBoxStyle.alignment = TextAnchor.MiddleCenter;
            GUI.color = new Color(0.95f, 0.80f, 0.42f, 0.95f);
            GUI.Label(hintRect, L("🔒 Gặp Sư Phụ để nâng", "🔒 Visit Master to upgrade"), _guiBoxStyle);

            _guiBoxStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.2f * uiScale));
            _guiBoxStyle.wordWrap = true;
            _guiBoxStyle.alignment = TextAnchor.UpperLeft;
            GUI.color = new Color(0.84f, 0.90f, 0.98f, 0.95f);
            GUI.Label(new Rect(textX, rect.y + 30f * uiScale, textW, rect.height - 34f * uiScale), descLine, _guiBoxStyle);
            _guiBoxStyle.alignment = TextAnchor.MiddleCenter;
            GUI.color = Color.white;
        }

        private void DrawUpgradeCard(
            Rect rect,
            string title,
            string statLine,
            string descLine,
            Color accentCol,
            int iconType,
            int currentLv,
            int maxLv,
            long singleCost,
            long multiCost,
            int multiSteps,
            float uiScale,
            System.Action onUpgradeSingle,
            System.Action onUpgradeMulti,
            int upgradeDurationSec = 0,
            bool isUpgrading = false,
            double remainingSec = 0.0,
            System.Action onInstantDiamond = null,
            System.Action onWatchAdReduce30m = null)
        {
            bool isMaxed = singleCost < 0 || currentLv >= maxLv;
            bool canAffordSingle = !isMaxed && !isUpgrading && _stats.skillPoints >= singleCost;
            bool showMultiBtn = !isMaxed && !isUpgrading && multiCost > 0 && multiSteps > 1 && onUpgradeMulti != null;
            bool canAffordMulti = showMultiBtn && _stats.skillPoints >= multiCost;

            // Viền thẻ kính xanh lam phát sáng (xanh ngọc nếu MAX / đang Timer)
            Color borderCol = isUpgrading ? new Color(0.28f, 0.94f, 1.0f, 0.92f)
                            : isMaxed ? new Color(0.30f, 0.95f, 0.66f, 0.72f)
                            : new Color(0.36f, 0.62f, 0.98f, 0.58f);
            DrawRoundedBox(new Rect(rect.x - 1.5f, rect.y - 1.5f, rect.width + 3f, rect.height + 3f), borderCol);
            DrawRoundedBox(rect, new Color(0.08f, 0.14f, 0.30f, 0.92f));
            // Lớp ánh kính mềm phía trên thẻ
            DrawRoundedBox(new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, rect.height * 0.35f), new Color(0.45f, 0.70f, 1.0f, 0.06f));

            // Ô Icon 2D phát sáng lớn bên trái
            float iconSize = Mathf.Min(rect.height - 10f * uiScale, 64f * uiScale);
            Rect iconRect = new Rect(rect.x + 10f * uiScale, rect.y + (rect.height - iconSize) * 0.5f, iconSize, iconSize);
            DrawSkillSlotIcon(iconRect, accentCol, iconType);

            float singleBtnW = isUpgrading ? 118f * uiScale : (showMultiBtn ? 128f * uiScale : 158f * uiScale);
            float multiBtnW = isUpgrading ? 96f * uiScale : (showMultiBtn ? 104f * uiScale : 0f);
            float btnGap = (isUpgrading || showMultiBtn) ? 8f * uiScale : 0f;
            float totalBtnsW = singleBtnW + multiBtnW + btnGap;
            float btnH = Mathf.Min(rect.height - 18f * uiScale, 44f * uiScale);

            float textX = iconRect.xMax + 12f * uiScale;
            float textW = (rect.xMax - totalBtnsW - 18f * uiScale) - textX;

            // Tối giản chữ: chỉ Tiêu đề ngắn + Dòng số vàng + Thanh tiến trình phát sáng (bỏ hẳn mô tả dài!)
            float titleY = rect.y + rect.height * 0.14f;
            GUI.color = Color.white;
            _guiSwitchStyle.alignment = TextAnchor.MiddleLeft;
            _guiSwitchStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(14.5f * uiScale));
            GUI.Label(new Rect(textX, titleY, textW, 22f * uiScale), title, _guiSwitchStyle);

            float statY = titleY + 23f * uiScale;
            if (isUpgrading)
            {
                GUI.color = new Color(0.36f, 0.96f, 1.0f);
                _guiHintStyle.alignment = TextAnchor.MiddleLeft;
                _guiHintStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(12.5f * uiScale));
                GUI.Label(new Rect(textX, statY, textW, 20f * uiScale),
                    $"⏱ {PlayerStats.FormatDurationShort(remainingSec)}", _guiHintStyle);
            }
            else
            {
                GUI.color = new Color(1.0f, 0.88f, 0.38f);
                _guiHintStyle.alignment = TextAnchor.MiddleLeft;
                _guiHintStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12f * uiScale));
                GUI.Label(new Rect(textX, statY, textW, 20f * uiScale), statLine, _guiHintStyle);
            }

            // Thanh Progress Bar phát sáng rõ nét bên dưới
            float barY = rect.yMax - 14f * uiScale;
            float barW = Mathf.Min(textW, 260f * uiScale);
            float barH = 6f * uiScale;
            float progress = maxLv > 0 ? Mathf.Clamp01((float)currentLv / maxLv) : 1f;
            DrawRoundedBox(new Rect(textX, barY, barW, barH), new Color(0.05f, 0.08f, 0.18f, 0.92f));
            if (progress > 0.001f)
            {
                Color barCol = isUpgrading ? new Color(0.28f, 0.94f, 1.0f, 0.98f)
                             : (isMaxed ? new Color(0.26f, 0.96f, 0.62f, 0.98f) : accentCol);
                DrawRoundedBox(new Rect(textX, barY, Mathf.Max(barH, barW * progress), barH), barCol);
            }

            _guiSwitchStyle.alignment = TextAnchor.MiddleCenter;
            _guiHintStyle.alignment = TextAnchor.MiddleCenter;

            float btnY = rect.y + (rect.height - btnH) * 0.5f;
            float rightEdge = rect.xMax - 12f * uiScale;

            if (isUpgrading)
            {
                Rect adRect = new Rect(rightEdge - multiBtnW, btnY, multiBtnW, btnH);
                DrawRoundedBox(new Rect(adRect.x - 1.5f, adRect.y - 1.5f, adRect.width + 3f, adRect.height + 3f), new Color(0.45f, 1.0f, 0.56f, 0.88f));
                DrawRoundedBox(adRect, new Color(0.14f, 0.58f, 0.28f, 0.96f));
                GUI.color = Color.white;
                _guiSwitchStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.5f * uiScale));
                GUI.Label(adRect, "▶ -30m", _guiSwitchStyle);
                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(adRect, ""))
                    onWatchAdReduce30m?.Invoke();

                rightEdge -= (multiBtnW + btnGap);

                int gemCost = PlayerStats.GetInstantFinishDiamondCost(remainingSec);
                bool canGem = _stats.diamonds >= gemCost;
                Rect dmRect = new Rect(rightEdge - singleBtnW, btnY, singleBtnW, btnH);
                DrawRoundedBox(new Rect(dmRect.x - 1.5f, dmRect.y - 1.5f, dmRect.width + 3f, dmRect.height + 3f),
                    canGem ? new Color(0.45f, 0.95f, 1.0f, 0.92f) : new Color(0.35f, 0.40f, 0.50f, 0.55f));
                DrawRoundedBox(dmRect, canGem ? new Color(0.12f, 0.52f, 0.86f, 0.98f) : new Color(0.16f, 0.20f, 0.30f, 0.88f));
                if (canGem)
                    DrawRoundedBox(new Rect(dmRect.x + 2f, dmRect.y + 2f, dmRect.width - 4f, dmRect.height * 0.42f), new Color(1f, 1f, 1f, 0.22f));

                _guiSwitchStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.5f * uiScale));
                string gemTxt = $"{gemCost:N0}";
                float dmIconSz = Mathf.Min(20f * uiScale, dmRect.height - 12f * uiScale);
                float txtW = _guiSwitchStyle.CalcSize(new GUIContent(gemTxt)).x;
                float gapIc = 5f * uiScale;
                float groupW = dmIconSz + gapIc + txtW;
                float startX = dmRect.x + (dmRect.width - groupW) * 0.5f;
                Texture2D gemTex = RedLootInventory.GetBlueDiamondIcon();
                if (gemTex != null)
                {
                    GUI.color = canGem ? Color.white : new Color(0.65f, 0.70f, 0.78f, 0.80f);
                    GUI.DrawTexture(new Rect(startX, dmRect.y + (dmRect.height - dmIconSz) * 0.5f, dmIconSz, dmIconSz), gemTex, ScaleMode.ScaleToFit, true);
                }
                GUI.color = canGem ? Color.white : new Color(0.62f, 0.68f, 0.78f);
                _guiSwitchStyle.alignment = TextAnchor.MiddleLeft;
                GUI.Label(new Rect(startX + dmIconSz + gapIc, dmRect.y, txtW + 6f, dmRect.height), gemTxt, _guiSwitchStyle);
                _guiSwitchStyle.alignment = TextAnchor.MiddleCenter;
                if (canGem)
                {
                    GUI.color = new Color(1f, 1f, 1f, 0f);
                    if (GUI.Button(dmRect, ""))
                        onInstantDiamond?.Invoke();
                }
                GUI.color = Color.white;
                return;
            }

            if (showMultiBtn)
            {
                Rect multiRect = new Rect(rightEdge - multiBtnW, btnY, multiBtnW, btnH);
                if (canAffordMulti)
                {
                    DrawRoundedBox(new Rect(multiRect.x - 1.5f, multiRect.y - 1.5f, multiRect.width + 3f, multiRect.height + 3f), new Color(0.46f, 0.92f, 1.0f, 0.92f));
                    DrawRoundedBox(multiRect, new Color(0.14f, 0.54f, 0.92f, 0.98f));
                    DrawRoundedBox(new Rect(multiRect.x + 2f, multiRect.y + 2f, multiRect.width - 4f, multiRect.height * 0.42f), new Color(1f, 1f, 1f, 0.22f));
                }
                else
                {
                    DrawRoundedBox(multiRect, new Color(0.14f, 0.18f, 0.30f, 0.85f));
                }

                GUI.color = canAffordMulti ? Color.white : new Color(0.50f, 0.58f, 0.70f);
                _guiSwitchStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.5f * uiScale));
                GUI.Label(multiRect, $"+{multiSteps:N0}\n({multiCost:N0})", _guiSwitchStyle);

                if (canAffordMulti)
                {
                    GUI.color = new Color(1f, 1f, 1f, 0f);
                    if (GUI.Button(multiRect, ""))
                        onUpgradeMulti?.Invoke();
                }

                rightEdge -= (multiBtnW + btnGap);
            }

            Rect btnRect = new Rect(rightEdge - singleBtnW, btnY, singleBtnW, btnH);
            if (isMaxed)
            {
                DrawRoundedBox(new Rect(btnRect.x - 1.5f, btnRect.y - 1.5f, btnRect.width + 3f, btnRect.height + 3f), new Color(0.32f, 0.98f, 0.62f, 0.90f));
                DrawRoundedBox(btnRect, new Color(0.11f, 0.52f, 0.32f, 0.98f));
                DrawRoundedBox(new Rect(btnRect.x + 2f, btnRect.y + 2f, btnRect.width - 4f, btnRect.height * 0.42f), new Color(0.70f, 1.0f, 0.82f, 0.22f));
                GUI.color = Color.white;
                _guiSwitchStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13 * uiScale));
                GUI.Label(btnRect, L("✓ ĐẠT MAX", "✓ MAX"), _guiSwitchStyle);
            }
            else if (canAffordSingle)
            {
                DrawRoundedBox(new Rect(btnRect.x - 1.5f, btnRect.y - 1.5f, btnRect.width + 3f, btnRect.height + 3f), new Color(1.0f, 0.94f, 0.52f, 0.96f));
                DrawRoundedBox(btnRect, new Color(0.98f, 0.78f, 0.22f, 0.98f));
                DrawRoundedBox(new Rect(btnRect.x + 2f, btnRect.y + 2f, btnRect.width - 4f, btnRect.height * 0.42f), new Color(1.0f, 0.98f, 0.80f, 0.34f));
                GUI.color = new Color(0.16f, 0.08f, 0.02f);
                _guiSwitchStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.5f * uiScale));
                string btnText = upgradeDurationSec > 0
                    ? $"⬆ {singleCost:N0}\n⏱ {PlayerStats.FormatDurationShort(upgradeDurationSec)}"
                    : $"⬆ +1 ({singleCost:N0})";
                GUI.Label(btnRect, btnText, _guiSwitchStyle);

                DrawRedNotificationDot(new Vector2(btnRect.xMax - 4f * uiScale, btnRect.y + 4f * uiScale), 5.5f * uiScale, 0, uiScale);

                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(btnRect, ""))
                    onUpgradeSingle?.Invoke();
            }
            else
            {
                DrawRoundedBox(btnRect, new Color(0.15f, 0.20f, 0.34f, 0.88f));
                GUI.color = new Color(0.64f, 0.72f, 0.86f);
                _guiSwitchStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * uiScale));
                string needText = upgradeDurationSec > 0
                    ? $"{singleCost:N0}\n⏱ {PlayerStats.FormatDurationShort(upgradeDurationSec)}"
                    : $"{singleCost:N0}";
                GUI.Label(btnRect, needText, _guiSwitchStyle);
            }
            GUI.color = Color.white;
        }

        private void ToggleSettingsPanel()
        {
            if (_isWardrobeOpen) ToggleWardrobe();
            if (_isSkillPanelOpen) ToggleSkillPanel();
            _isSettingsOpen = !_isSettingsOpen;
            _isLanguagePickerOpen = false;
            if (_isSettingsOpen)
            {
                ResetMobileDragInputs();
                _joystickInput = Vector2.zero;
            }
        }

        private void DrawLanguagePickerUI(float sw, float sh, float uiScale)
        {
            float panelW = Mathf.Min(sw * 0.88f, 660f * uiScale);
            float panelH = Mathf.Min(sh * 0.88f, 480f * uiScale);
            float panelX = (sw - panelW) * 0.5f;
            float panelY = (sh - panelH) * 0.5f;
            float pad = 18f * uiScale;

            GUI.color = new Color(0.02f, 0.04f, 0.10f, 0.72f);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), Texture2D.whiteTexture);
            GUI.color = Color.white;

            DrawRoundedBox(new Rect(panelX - 4f, panelY - 4f, panelW + 8f, panelH + 8f), new Color(0.28f, 0.68f, 1.0f, 0.45f));
            DrawRoundedBox(new Rect(panelX - 2f, panelY - 2f, panelW + 4f, panelH + 4f), new Color(0.45f, 0.86f, 1.0f, 0.96f));
            DrawRoundedBox(new Rect(panelX, panelY, panelW, panelH), new Color(0.06f, 0.09f, 0.20f, 0.98f));

            float headerY = panelY + 12f * uiScale;
            float headerH = 38f * uiScale;
            GUI.color = new Color(1.0f, 0.88f, 0.35f);
            _guiBannerStyle.fontSize = Mathf.Max(15, Mathf.RoundToInt(20 * uiScale));
            _guiBannerStyle.alignment = TextAnchor.MiddleLeft;
            GUI.Label(new Rect(panelX + pad, headerY, panelW - pad * 2f - 44f * uiScale, headerH),
                $"🌐  {L("CHỌN NGÔN NGỮ", "SELECT LANGUAGE")} (9 Languages)", _guiBannerStyle);
            _guiBannerStyle.alignment = TextAnchor.MiddleCenter;

            float closeSize = 32f * uiScale;
            float closeX = panelX + panelW - pad - closeSize;
            DrawRoundedBox(new Rect(closeX, headerY + 3f, closeSize, closeSize), new Color(0.88f, 0.22f, 0.22f, 0.96f));
            GUI.color = Color.white;
            _guiSwitchStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(15 * uiScale));
            GUI.Label(new Rect(closeX, headerY + 3f, closeSize, closeSize), "✕", _guiSwitchStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(new Rect(closeX, headerY + 3f, closeSize, closeSize), ""))
                _isLanguagePickerOpen = false;
            GUI.color = Color.white;

            GUI.color = new Color(0.32f, 0.62f, 1.0f, 0.35f);
            GUI.DrawTexture(new Rect(panelX + pad, headerY + headerH + 6f * uiScale, panelW - pad * 2f, 1.5f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Lưới 2 cột × 5 hàng hiển thị đủ 9 ngôn ngữ (Tên Tiếng Anh + Tên bản địa)
            float gridY = headerY + headerH + 16f * uiScale;
            float innerW = panelW - pad * 2f;
            float gap = 10f * uiScale;
            float colW = (innerW - gap) * 0.5f;
            float btnH = 48f * uiScale;

            var langs = GameSettingsManager.AllLanguages;
            for (int i = 0; i < langs.Length; i++)
            {
                GameLanguage lang = langs[i];
                int row = i / 2;
                int col = i % 2;
                float bx = panelX + pad + col * (colW + gap);
                float by = gridY + row * (btnH + gap);
                float w = (i == langs.Length - 1 && langs.Length % 2 == 1) ? innerW : colW;

                bool selected = GameSettingsManager.Language == lang;
                string label = (selected ? "✓  " : "") + GameSettingsManager.GetLanguagePickerLabel(lang);
                DrawSettingsOptionButton(new Rect(bx, by, w, btnH), label, selected, uiScale, () =>
                {
                    GameSettingsManager.SetLanguage(lang);
                    _isLanguagePickerOpen = false;
                });
            }

            // Nút Quay lại Cài Đặt ở chân bảng
            float footH = 38f * uiScale;
            float footY = panelY + panelH - footH - 12f * uiScale;
            DrawSettingsOptionButton(new Rect(panelX + pad, footY, 150f * uiScale, footH),
                $"←  {L("Quay Lại", "Back")}", false, uiScale, () => _isLanguagePickerOpen = false);
        }

        private void DrawSettingsUI()
        {
            GameSettingsManager.EnsureInitialized();
            float sw = Screen.width;
            float sh = Screen.height;
            float uiScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.72f, 1.28f);

            if (_isLanguagePickerOpen)
            {
                DrawLanguagePickerUI(sw, sh, uiScale);
                return;
            }

            float panelW = Mathf.Min(sw * 0.88f, 680f * uiScale);
            float panelH = Mathf.Min(sh * 0.90f, 540f * uiScale);
            float panelX = (sw - panelW) * 0.5f;
            float panelY = (sh - panelH) * 0.5f;
            float pad = 18f * uiScale;

            // Nền mờ toàn màn hình
            GUI.color = new Color(0.02f, 0.04f, 0.10f, 0.68f);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Viền phát sáng xanh lam neon 2 lớp + khung nền xanh đêm sâu
            DrawRoundedBox(new Rect(panelX - 4f, panelY - 4f, panelW + 8f, panelH + 8f), new Color(0.24f, 0.62f, 1.0f, 0.42f));
            DrawRoundedBox(new Rect(panelX - 2f, panelY - 2f, panelW + 4f, panelH + 4f), new Color(0.42f, 0.82f, 1.0f, 0.94f));
            DrawRoundedBox(new Rect(panelX, panelY, panelW, panelH), new Color(0.06f, 0.09f, 0.20f, 0.97f));

            // === HEADER ===
            float headerY = panelY + 12f * uiScale;
            float headerH = 38f * uiScale;

            GUI.color = new Color(0.96f, 0.98f, 1.0f);
            _guiBannerStyle.fontSize = Mathf.Max(16, Mathf.RoundToInt(22 * uiScale));
            _guiBannerStyle.alignment = TextAnchor.MiddleLeft;
            GUI.Label(new Rect(panelX + pad, headerY, panelW - pad * 2f - 44f * uiScale, headerH),
                L("⚙  CÀI ĐẶT HỆ THỐNG", "⚙  SYSTEM SETTINGS"), _guiBannerStyle);
            _guiBannerStyle.alignment = TextAnchor.MiddleCenter;

            float closeSize = 32f * uiScale;
            float closeX = panelX + panelW - pad - closeSize;
            DrawRoundedBox(new Rect(closeX, headerY + 3f, closeSize, closeSize), new Color(0.88f, 0.22f, 0.22f, 0.96f));
            GUI.color = Color.white;
            _guiSwitchStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(15 * uiScale));
            GUI.Label(new Rect(closeX, headerY + 3f, closeSize, closeSize), "✕", _guiSwitchStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(new Rect(closeX, headerY + 3f, closeSize, closeSize), ""))
                ToggleSettingsPanel();
            GUI.color = Color.white;

            GUI.color = new Color(0.32f, 0.62f, 1.0f, 0.35f);
            GUI.DrawTexture(new Rect(panelX + pad, headerY + headerH + 6f * uiScale, panelW - pad * 2f, 1.5f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float curY = headerY + headerH + 16f * uiScale;
            float innerX = panelX + pad;
            float innerW = panelW - pad * 2f;
            float labelW = 195f * uiScale;
            float ctrlX = innerX + labelW + 10f * uiScale;
            float ctrlW = innerW - labelW - 10f * uiScale;
            float rowH = 44f * uiScale;
            float rowGap = 12f * uiScale;
            float langBtnW = (ctrlW - 10f * uiScale) * 0.5f;

            // --- HÀNG 1: NGÔN NGỮ (NHẤP VÀO MỞ BẢNG CHỌN 9 NGÔN NGỮ!) ---
            DrawSettingsRowBackground(new Rect(innerX, curY, innerW, rowH));
            DrawSettingsRowLabel(new Rect(innerX + 12f * uiScale, curY, labelW, rowH), L("Ngôn Ngữ", "Language"), uiScale);
            DrawSettingsOptionButton(new Rect(ctrlX, curY + 5f * uiScale, ctrlW, rowH - 10f * uiScale),
                $"🌐  {GameSettingsManager.GetLanguagePickerLabel(GameSettingsManager.Language)}   ▼",
                true, uiScale,
                () => _isLanguagePickerOpen = true);
            curY += rowH + rowGap;

            // --- HÀNG 2: ĐỒ HỌA (GRAPHICS QUALITY) ---
            DrawSettingsRowBackground(new Rect(innerX, curY, innerW, rowH));
            DrawSettingsRowLabel(new Rect(innerX + 12f * uiScale, curY, labelW, rowH), L("Đồ Họa", "Graphics"), uiScale);
            float gfxBtnW = (ctrlW - 16f * uiScale) / 3f;
            DrawSettingsOptionButton(new Rect(ctrlX, curY + 5f * uiScale, gfxBtnW, rowH - 10f * uiScale),
                L("Thấp", "Low"), GameSettingsManager.GraphicsLevel == GraphicsPreset.Low, uiScale,
                () => GameSettingsManager.SetGraphicsPreset(GraphicsPreset.Low));
            DrawSettingsOptionButton(new Rect(ctrlX + (gfxBtnW + 8f * uiScale), curY + 5f * uiScale, gfxBtnW, rowH - 10f * uiScale),
                L("Trung Bình", "Medium"), GameSettingsManager.GraphicsLevel == GraphicsPreset.Medium, uiScale,
                () => GameSettingsManager.SetGraphicsPreset(GraphicsPreset.Medium));
            DrawSettingsOptionButton(new Rect(ctrlX + (gfxBtnW + 8f * uiScale) * 2f, curY + 5f * uiScale, gfxBtnW, rowH - 10f * uiScale),
                L("Cao", "High"), GameSettingsManager.GraphicsLevel == GraphicsPreset.High, uiScale,
                () => GameSettingsManager.SetGraphicsPreset(GraphicsPreset.High));
            curY += rowH + rowGap;

            // --- HÀNG 3: TỐC ĐỘ KHUNG HÌNH (FPS) ---
            DrawSettingsRowBackground(new Rect(innerX, curY, innerW, rowH));
            DrawSettingsRowLabel(new Rect(innerX + 12f * uiScale, curY, labelW, rowH), L("Giới Hạn FPS", "Target FPS"), uiScale);
            int[] fpsChoices = { 30, 60, 90, 120 };
            float fpsBtnW = (ctrlW - 24f * uiScale) / 4f;
            for (int f = 0; f < fpsChoices.Length; f++)
            {
                int val = fpsChoices[f];
                DrawSettingsOptionButton(new Rect(ctrlX + f * (fpsBtnW + 8f * uiScale), curY + 5f * uiScale, fpsBtnW, rowH - 10f * uiScale),
                    $"{val} FPS", GameSettingsManager.TargetFps == val, uiScale,
                    () => GameSettingsManager.SetTargetFps(val));
            }
            curY += rowH + rowGap;

            // --- HÀNG 4: HIỂN THỊ FPS ---
            DrawSettingsRowBackground(new Rect(innerX, curY, innerW, rowH));
            DrawSettingsRowLabel(new Rect(innerX + 12f * uiScale, curY, labelW, rowH), L("Hiển Thị FPS", "Show FPS"), uiScale);
            DrawSettingsOptionButton(new Rect(ctrlX, curY + 5f * uiScale, langBtnW, rowH - 10f * uiScale),
                L("Bật", "On"), GameSettingsManager.ShowFpsCounter, uiScale,
                () => GameSettingsManager.SetShowFpsCounter(true));
            DrawSettingsOptionButton(new Rect(ctrlX + langBtnW + 10f * uiScale, curY + 5f * uiScale, langBtnW, rowH - 10f * uiScale),
                L("Tắt", "Off"), !GameSettingsManager.ShowFpsCounter, uiScale,
                () => GameSettingsManager.SetShowFpsCounter(false));
            curY += rowH + rowGap;

            // --- HÀNG 5: ÂM LƯỢNG TỔNG (MASTER VOLUME) ---
            DrawSettingsSliderRow(new Rect(innerX, curY, innerW, rowH), labelW,
                L("Âm Lượng Tổng", "Master Volume"),
                GameSettingsManager.IsMuted ? 0f : GameSettingsManager.MasterVolume,
                uiScale,
                v => GameSettingsManager.SetMasterVolume(v));
            curY += rowH + rowGap;

            // --- HÀNG 6: NHẠC NỀN (BGM VOLUME) ---
            DrawSettingsSliderRow(new Rect(innerX, curY, innerW, rowH), labelW,
                L("Nhạc Nền (BGM)", "Music (BGM)"),
                GameSettingsManager.BgmVolume,
                uiScale,
                v => GameSettingsManager.SetBgmVolume(v));
            curY += rowH + rowGap;

            // --- HÀNG 7: HIỆU ỨNG ÂM THANH (SFX VOLUME) ---
            DrawSettingsSliderRow(new Rect(innerX, curY, innerW, rowH), labelW,
                L("Hiệu Ứng (SFX)", "Sound FX (SFX)"),
                GameSettingsManager.SfxVolume,
                uiScale,
                v => GameSettingsManager.SetSfxVolume(v));
            curY += rowH + rowGap;

            // === FOOTER: TẮT TIẾNG NHANH | MẶC ĐỊNH | ĐÓNG ===
            float footH = 38f * uiScale;
            float footY = panelY + panelH - footH - 12f * uiScale;
            float footBtnW = (innerW - 20f * uiScale) / 3f;

            DrawSettingsOptionButton(new Rect(innerX, footY, footBtnW, footH),
                GameSettingsManager.IsMuted ? L("🔇 Đang Tắt Tiếng", "🔇 Muted") : L("🔊 Tắt Tiếng Nhanh", "🔊 Quick Mute"),
                GameSettingsManager.IsMuted, uiScale,
                () => GameSettingsManager.SetMuted(!GameSettingsManager.IsMuted));

            DrawSettingsOptionButton(new Rect(innerX + footBtnW + 10f * uiScale, footY, footBtnW, footH),
                L("↺ Mặc Định", "↺ Reset Defaults"), false, uiScale,
                () => GameSettingsManager.ResetToDefaults());

            DrawRoundedBox(new Rect(innerX + (footBtnW + 10f * uiScale) * 2f - 1f, footY - 1f, footBtnW + 2f, footH + 2f), new Color(1.0f, 0.88f, 0.35f, 0.90f));
            DrawRoundedBox(new Rect(innerX + (footBtnW + 10f * uiScale) * 2f, footY, footBtnW, footH), new Color(0.96f, 0.68f, 0.16f, 0.96f));
            GUI.color = new Color(0.10f, 0.06f, 0.02f);
            _guiSwitchStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13 * uiScale));
            GUI.Label(new Rect(innerX + (footBtnW + 10f * uiScale) * 2f, footY, footBtnW, footH), L("✓ Lưu & Đóng", "✓ Save & Close"), _guiSwitchStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(new Rect(innerX + (footBtnW + 10f * uiScale) * 2f, footY, footBtnW, footH), ""))
                ToggleSettingsPanel();
            GUI.color = Color.white;
        }

        private void DrawSettingsRowBackground(Rect r)
        {
            DrawRoundedBox(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(0.28f, 0.50f, 0.86f, 0.38f));
            DrawRoundedBox(r, new Color(0.09f, 0.14f, 0.28f, 0.92f));
        }

        private void DrawSettingsRowLabel(Rect r, string text, float uiScale)
        {
            GUI.color = new Color(0.90f, 0.95f, 1.0f);
            _guiSwitchStyle.alignment = TextAnchor.MiddleLeft;
            _guiSwitchStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13.5f * uiScale));
            GUI.Label(r, text, _guiSwitchStyle);
            _guiSwitchStyle.alignment = TextAnchor.MiddleCenter;
            GUI.color = Color.white;
        }

        private void DrawSettingsOptionButton(Rect r, string label, bool selected, float uiScale, System.Action onClick)
        {
            if (selected)
            {
                DrawRoundedBox(new Rect(r.x - 1.5f, r.y - 1.5f, r.width + 3f, r.height + 3f), new Color(0.45f, 0.92f, 1.0f, 0.95f));
                DrawRoundedBox(r, new Color(0.16f, 0.54f, 0.92f, 0.96f));
                GUI.color = Color.white;
            }
            else
            {
                DrawRoundedBox(r, new Color(0.14f, 0.19f, 0.34f, 0.90f));
                GUI.color = new Color(0.76f, 0.84f, 0.96f);
            }

            _guiSwitchStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12.5f * uiScale));
            GUI.Label(r, label, _guiSwitchStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(r, ""))
                onClick?.Invoke();
            GUI.color = Color.white;
        }

        private void DrawSettingsSliderRow(Rect r, float labelW, string label, float value, float uiScale, System.Action<float> onChanged)
        {
            DrawSettingsRowBackground(r);
            DrawSettingsRowLabel(new Rect(r.x + 12f * uiScale, r.y, labelW, r.height), label, uiScale);

            float pctW = 54f * uiScale;
            float sliderX = r.x + labelW + 16f * uiScale;
            float sliderW = r.width - labelW - pctW - 32f * uiScale;
            float sliderY = r.y + (r.height - 16f * uiScale) * 0.5f;

            GUI.color = Color.white;
            float newVal = GUI.HorizontalSlider(new Rect(sliderX, sliderY, sliderW, 18f * uiScale), value, 0f, 1f);
            if (Mathf.Abs(newVal - value) > 0.002f)
                onChanged?.Invoke(newVal);

            GUI.color = new Color(1.0f, 0.86f, 0.34f);
            _guiSwitchStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12.5f * uiScale));
            GUI.Label(new Rect(r.xMax - pctW - 10f * uiScale, r.y, pctW, r.height), $"{Mathf.RoundToInt(value * 100f)}%", _guiSwitchStyle);
            GUI.color = Color.white;
        }

        private void DrawDragonIntroLetterbox()
        {
            float sw = Screen.width;
            float sh = Screen.height;
            float elapsed = ProceduralEnemy.ActiveDragonIntroElapsed;
            float remain = ProceduralEnemy.ActiveDragonIntroRemaining;
            float barIn = Mathf.Clamp01(elapsed / 0.35f) * Mathf.Clamp01(remain / 0.35f);
            float barH = sh * 0.11f * barIn;

            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0f, 0f, sw, barH), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0f, sh - barH, sw, barH), Texture2D.whiteTexture);

            // Tiêu đề hiện ra khi Rồng gầm (sau khi đáp đất)
            float titleA = Mathf.Clamp01((elapsed - 1.25f) / 0.4f) * Mathf.Clamp01(remain / 0.5f);
            if (titleA > 0.01f)
            {
                float uiScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.72f, 1.30f);
                Rect r1 = new Rect(0f, sh - barH - 92f * uiScale, sw, 46f * uiScale);
                Rect r2 = new Rect(0f, r1.yMax, sw, 26f * uiScale);
                _guiBannerStyle.fontSize = Mathf.RoundToInt(34f * uiScale);
                GUI.color = new Color(0f, 0f, 0f, 0.85f * titleA);
                GUI.Label(new Rect(r1.x + 2f, r1.y + 2f, r1.width, r1.height), L("XÍCH DIỄM LONG VƯƠNG", "CRIMSON DRAGON LORD"), _guiBannerStyle);
                GUI.color = new Color(1.0f, 0.82f, 0.26f, titleA);
                GUI.Label(r1, L("XÍCH DIỄM LONG VƯƠNG", "CRIMSON DRAGON LORD"), _guiBannerStyle);
                _guiBannerStyle.fontSize = Mathf.RoundToInt(15f * uiScale);
                GUI.color = new Color(1.0f, 0.55f, 0.45f, titleA);
                GUI.Label(r2, L("WORLD BOSS • 600,000 HP", "WORLD BOSS • 600,000 HP"), _guiBannerStyle);
            }
            GUI.color = Color.white;
        }

        private int _cachedFpsVal = -1;
        private int _cachedTargetFpsVal = -1;
        private string _cachedFpsLabel = "FPS: 60 / 60";

        private void OnGUI()
        {
            if (!Application.isPlaying) return;
            if (GameFlowAndMenuUI.IsMainMenuOpen || ScenePortalTransition.IsTransitioning) return;
            EnsureGuiStyles();

            if (ProceduralEnemy.IsMap1DragonIntroActive)
            {
                if (Event.current.type == EventType.Repaint)
                    DrawDragonIntroLetterbox();
                return;
            }

            if (_isSettingsOpen)
            {
                DrawSettingsUI();
                return;
            }
            if (_isWardrobeOpen)
            {
                DrawWardrobeUI();
                return;
            }
            if (_isSkillPanelOpen)
            {
                DrawSkillUpgradeUI();
                return;
            }
            if (WorldNpcHubManager.IsAnyNpcPanelOpen)
                return;

            bool isRepaint = Event.current.type == EventType.Repaint;
            if (!isRepaint && Event.current.type != EventType.MouseDown && Event.current.type != EventType.MouseDrag && Event.current.type != EventType.MouseUp)
                return;

            if (isRepaint)
            {
            // HIỆU ỨNG CẢNH BÁO THIÊU ĐỐT KHI CHẠM DUNG NHAM (Viền đỏ nóng nhấp nháy 4 cạnh màn hình + nhãn cảnh báo)
            if (_stats != null && _stats.isLavaBurning)
            {
                float sw = Screen.width;
                float sh = Screen.height;
                float pulse = 0.58f + 0.42f * Mathf.Sin(Time.unscaledTime * 10f);
                float edgeAlpha = Mathf.Clamp01(_stats.lavaBurnIntensity) * 0.42f * pulse;
                float edge = Mathf.Clamp(Mathf.Min(sw, sh) * 0.045f, 18f, 44f);
                GUI.color = new Color(1.0f, 0.22f, 0.04f, edgeAlpha);
                GUI.DrawTexture(new Rect(0f, 0f, sw, edge), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0f, sh - edge, sw, edge), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0f, edge, edge, sh - edge * 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(sw - edge, edge, edge, sh - edge * 2f), Texture2D.whiteTexture);

                float bw = Mathf.Min(sw - 40f, 420f);
                float bh = 32f;
                float bx = sw * 0.5f - bw * 0.5f;
                float by = 72f;
                GUI.color = new Color(0.24f, 0.04f, 0.02f, 0.88f * _stats.lavaBurnIntensity);
                GUI.DrawTexture(new Rect(bx, by, bw, bh), Texture2D.whiteTexture);
                GUI.color = new Color(1.0f, 0.72f, 0.22f, _stats.lavaBurnIntensity);
                _guiBoxStyle.fontSize = 14;
                string burnTxt = _isStandingInLava
                    ? L("🔥 ĐANG BỊ DUNG NHAM THIÊU ĐỐT — MAU NHẢY LÊN BỜ!", "🔥 BURNING IN LAVA — JUMP OUT NOW!")
                    : L("🔥 ĐANG BỊ THIÊU ĐỐT!", "🔥 BURNING!");
                GUI.Label(new Rect(bx + 6f, by, bw - 12f, bh), burnTxt, _guiBoxStyle);
                GUI.color = Color.white;
            }

            // HIỆU ỨNG GỤC NGÃ KIỂU FREE FIRE (2s nằm trên đất, vẫn xoay camera quan sát xung quanh)
            if (_isPlayerDowned && !GameFlowAndMenuUI.IsPlayerDownedOverlayActive)
            {
                float swD = Screen.width;
                float shD = Screen.height;
                float edgeD = 22f;
                float pulseD = 0.55f + 0.25f * Mathf.Sin(Time.unscaledTime * 6.0f);
                GUI.color = new Color(0.85f, 0.06f, 0.06f, 0.42f * pulseD);
                GUI.DrawTexture(new Rect(0f, 0f, swD, edgeD), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0f, shD - edgeD, swD, edgeD), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0f, edgeD, edgeD, shD - edgeD * 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(swD - edgeD, edgeD, edgeD, shD - edgeD * 2f), Texture2D.whiteTexture);

                float bw = Mathf.Min(swD - 32f, 560f);
                float bh = 50f;
                float bx = swD * 0.5f - bw * 0.5f;
                float by = shD * 0.22f;
                GUI.color = new Color(0.95f, 0.22f, 0.18f, 0.92f);
                GUI.DrawTexture(new Rect(bx - 2f, by - 2f, bw + 4f, bh + 4f), Texture2D.whiteTexture);
                GUI.color = new Color(0.10f, 0.03f, 0.04f, 0.90f);
                GUI.DrawTexture(new Rect(bx, by, bw, bh), Texture2D.whiteTexture);
                GUI.color = new Color(1.0f, 0.92f, 0.72f);
                _guiBoxStyle.fontSize = 15;
                float rem = Mathf.Max(0f, _downedRespawnTimer);
                string downedTxt = L(
                    $"💀 BẠN ĐÃ GỤC NGÃ — TỰ ĐỘNG HỒI SINH SAU {rem:0.0}s\n(Xoay camera để quan sát xung quanh)",
                    $"💀 KNOCKED DOWN — RESPAWNING IN {rem:0.0}s\n(Move camera to spectate around)");
                GUI.Label(new Rect(bx + 8f, by, bw - 16f, bh), downedTxt, _guiBoxStyle);
                GUI.color = Color.white;
            }

            // THÔNG BÁO HỒI SINH TẠI ĐIỂM XUẤT PHÁT MAP
            if (_respawnBannerTimer > 0f && !string.IsNullOrEmpty(_respawnBannerText))
            {
                float alpha = Mathf.Clamp01(_respawnBannerTimer);
                float bw = Mathf.Min(Screen.width - 32f, 640f);
                float bh = 40f;
                float bx = Screen.width * 0.5f - bw * 0.5f;
                float by = 112f;
                GUI.color = new Color(1.0f, 0.45f, 0.16f, 0.90f * alpha);
                GUI.DrawTexture(new Rect(bx - 2f, by - 2f, bw + 4f, bh + 4f), Texture2D.whiteTexture);
                GUI.color = new Color(0.12f, 0.04f, 0.04f, 0.92f * alpha);
                GUI.DrawTexture(new Rect(bx, by, bw, bh), Texture2D.whiteTexture);
                GUI.color = new Color(1.0f, 0.92f, 0.52f, alpha);
                _guiBoxStyle.fontSize = 14;
                GUI.Label(new Rect(bx + 8f, by, bw - 16f, bh), _respawnBannerText, _guiBoxStyle);
                GUI.color = Color.white;
            }

            // THÔNG BÁO WORLD BOSS RỒNG: Cảnh báo trước 1 phút (viền cam-vàng) & Chính thức xuất hiện (viền đỏ rực)
            if (ProceduralEnemy.NightDragonAnnouncementTimer > 0f && !string.IsNullOrEmpty(ProceduralEnemy.NightDragonSpawnAnnouncement))
            {
                float alpha = Mathf.Clamp01(ProceduralEnemy.NightDragonAnnouncementTimer);
                bool isWarn = ProceduralEnemy.IsNightDragonWarningBanner;
                float boxW = Mathf.Min(Screen.width - 32f, 720f);
                float boxH = 44f;
                float bx = Screen.width * 0.5f - boxW * 0.5f;
                float topBossScale = Mathf.Clamp(Screen.height / 1080f, 0.72f, 1.35f);
                float by = BossHudOverlay.IsBossBarVisible ? (102f * topBossScale) : 18f;
                float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * (isWarn ? 7.5f : 5.0f));
                Color borderCol = isWarn
                    ? new Color(1.0f, 0.64f, 0.14f, 0.94f * alpha * pulse)
                    : new Color(0.95f, 0.14f, 0.14f, 0.92f * alpha * pulse);
                Color bgCol = isWarn
                    ? new Color(0.16f, 0.08f, 0.02f, 0.93f * alpha)
                    : new Color(0.14f, 0.03f, 0.05f, 0.93f * alpha);
                GUI.color = borderCol;
                GUI.DrawTexture(new Rect(bx - 2f, by - 2f, boxW + 4f, boxH + 4f), Texture2D.whiteTexture);
                GUI.color = bgCol;
                GUI.DrawTexture(new Rect(bx, by, boxW, boxH), Texture2D.whiteTexture);
                GUI.color = new Color(1.0f, 0.90f, 0.38f, alpha);
                _guiBoxStyle.fontSize = 15;
                GUI.Label(new Rect(bx + 8f, by, boxW - 16f, boxH), ProceduralEnemy.NightDragonSpawnAnnouncement, _guiBoxStyle);
                GUI.color = Color.white;
            }

            // Hiển thị Huy Hiệu 1 Nội Tại Tích Tầng Cốt Lõi ở giữa-dưới màn hình
            DrawClassPassiveHud();

            // Hiển thị bộ đếm FPS nếu bật trong Cài Đặt (0-GC cached string!)
            if (GameSettingsManager.ShowFpsCounter)
            {
                float fpsScale = Mathf.Clamp(Mathf.Min(Screen.width / 1280f, Screen.height / 720f), 0.72f, 1.30f);
                Rect fpsRect = new Rect(Screen.width - 140f * fpsScale, 258f * fpsScale, 124f * fpsScale, 20f * fpsScale);
                int fpsInt = Mathf.RoundToInt(_fpsSmoothed);
                int tgtFps = GameSettingsManager.TargetFps;
                if (fpsInt != _cachedFpsVal || tgtFps != _cachedTargetFpsVal)
                {
                    _cachedFpsVal = fpsInt;
                    _cachedTargetFpsVal = tgtFps;
                    _cachedFpsLabel = $"FPS: {fpsInt} / {tgtFps}";
                }
                GUI.color = new Color(0f, 0f, 0f, 0.58f);
                GUI.Box(fpsRect, GUIContent.none);
                GUI.color = fpsInt >= 50 ? new Color(0.42f, 0.98f, 0.55f) : (fpsInt >= 30 ? new Color(1f, 0.85f, 0.30f) : new Color(1f, 0.35f, 0.30f));
                _guiHintStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.5f * fpsScale));
                GUI.Label(fpsRect, _cachedFpsLabel, _guiHintStyle);
                GUI.color = Color.white;
            }
            } // End isRepaint block

            // Vẽ Joystick tròn 360° & cụm nút chiến đấu Mobile
            DrawMobileControlsHUD();
        }
    }
}
