using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Shaderwing.Procedural;

namespace Shaderwing
{
    public enum EnemyType
    {
        ArmoredSkeleton,     // 1. [Map 1] Skeleton đội giáp (cận chiến kiếm & khiên)
        OneHornDemon,        // 2. [Map 1] Quỷ 1 sừng (bắn tia sét từ sừng)
        FlowerFlamethrower,  // 3. [Map 1] Bông hoa hình người cầm súng phun lửa
        AncientDragonBoss,   // 4. [Map 1] World Boss Đấu Trường: Xích Diễm Long Vương (600,000 HP)
        SkeletonLordBoss,    // 5. [Map 1] Boss Bãi Đất Đỏ: Cốt Vương Thiết Giáp (16,000 HP)
        ThunderDemonBoss,    // 6. [Map 1] Boss Cao Nguyên Đông Bắc: Lôi Đế Độc Giác (34,000 HP)
        InfernoFloraBoss,    // 7. [Map 1] Boss Rừng Xanh Phía Tây: Hỏa Hoa Nữ Hoàng (24,000 HP)

        // === HỆ SINH THÁI QUÁI & BOSS ĐỘC QUYỀN MAP 2 (XÍCH VIÊM CỔ THÀNH — MỚI 100%) ===
        MagmaGolem,          // 8. [Map 2] Nham Thạch Cự Nhân (Khổng lồ đá bazan 2 búa nện địa chấn)
        AbyssalScorpion,     // 9. [Map 2] Bò Cạp Hắc Diện (Dị thú 6 chân 2 càng kẹp & đuôi bắn pháo độc hỏa)
        AshenWraith,         // 10. [Map 2] U Linh Tàn Tro (Thực thể lơ lửng không chân cầm Đại Liềm Hắc Hỏa)
        ColossusTitanBoss,   // 11. [Map 2] Boss Tây Nam: Bạo Chúa Nham Thạch (190,000 HP)
        ScorpionEmperorBoss, // 12. [Map 2] Boss Nam: Đế Vương Bò Cạp Hắc Diện (235,000 HP)
        ReaperArchonBoss     // 13. [Map 2] Boss Bắc: Tử Thần Hắc Hỏa (275,000 HP)
    }

    /// <summary>
    /// Quái vật 3D dựng 100% bằng code (Raycast-based, không dùng Rigidbody để tối ưu Mobile):
    /// - ArmoredSkeleton: Bộ xương trắng mặc giáp sắt, mũ sắt, cầm kiếm & khiên
    /// - OneHornDemon: Quỷ đỏ-tím có 1 sừng lớn giữa trán, tụ điện & bắn tia sét zigzag từ đầu sừng
    /// - FlowerFlamethrower: Bông hoa hình người 8 cánh rực rỡ cầm súng phun lửa & bình xăng sau lưng, phun luồng lửa tấn công
    /// - Có thanh HP nổi Billboard trên đầu và hiệu ứng Thiêu Đốt khi trúng chiêu lửa.
    /// </summary>
    public class ProceduralEnemy : MonoBehaviour
    {
        public static readonly List<ProceduralEnemy> ActiveEnemies = new List<ProceduralEnemy>();

        private static Mesh _sharedBurnFlameMesh;
        private static Mesh _sharedUnitCubeMesh;
        private static Material _sharedBurnAlphaMat;
        private static Material _sharedBurnAddMat;
        private static Material _sharedHpUnlitMat;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticEnemyRegistry()
        {
            ActiveEnemies.Clear();
            _sharedMatCache.Clear();
            _sharedBurnFlameMesh = null;
            _sharedUnitCubeMesh = null;
            _sharedBurnAlphaMat = null;
            _sharedBurnAddMat = null;
            _sharedHpUnlitMat = null;
            _sharedPlayerTr = null;
            _sharedPlayerStats = null;
            NightDragonSpawnAnnouncement = "";
            NightDragonAnnouncementTimer = 0f;
            IsNightDragonWarningBanner = false;
            ActiveDragonIntroBoss = null;
            ActiveDragonIntroRemaining = 0f;
            ActiveDragonIntroElapsed = 0f;
            ActiveDragonIntroDuration = 5.85f;
            IsDragonIntroFlyingAway = false;
        }

        public EnemyType enemyType = EnemyType.ArmoredSkeleton;
        public float maxHp = 100f;
        public float currentHp = 100f;
        public float moveSpeed = 3.8f;
        public float aggroRange = 18f;
        public float attackRange = 2.6f;
        public float attackCooldown = 2.2f;
        public float damageMultiplier = 1f;
        public bool isVolcanicElite = false;
        public bool isOverlordBoss = false;

        private const float CritChance = 0.28f;
        private const float CritDamageMultiplier = 1.65f;

        private void DealDamageToPlayer(float baseRawDamage)
        {
            if (_playerStats != null)
                _playerStats.TakeDamage(baseRawDamage * Mathf.Max(0.1f, damageMultiplier));
        }

        private Vector3 _homePos;
        private Transform _player;
        private PlayerStats _playerStats;

        private Transform _bodyRoot;
        private Transform _leftArmPivot, _rightArmPivot, _leftLegPivot, _rightLegPivot;
        private Transform _hornTip;
        private Transform _flamethrowerNozzle;

        // Khớp chuyển động riêng cho các Boss (Rồng FBX, Cốt Vương, Lôi Đế, Hỏa Hoa Nữ Hoàng)
        private Transform _bossMouthTip;
        private Transform _bossAuraRing;
        private Transform _bossBackHalo;
        private Transform _flamethrowerNozzleLeft;
        private DragonFbxAnimPlayer _dragonFbxAnim;
        private int _bossAttackCycle;

        public bool IsBoss =>
            enemyType == EnemyType.AncientDragonBoss ||
            enemyType == EnemyType.SkeletonLordBoss ||
            enemyType == EnemyType.ThunderDemonBoss ||
            enemyType == EnemyType.InfernoFloraBoss ||
            enemyType == EnemyType.ColossusTitanBoss ||
            enemyType == EnemyType.ScorpionEmperorBoss ||
            enemyType == EnemyType.ReaperArchonBoss;

        public bool IsMap2NativeSpecies =>
            enemyType == EnemyType.MagmaGolem ||
            enemyType == EnemyType.AbyssalScorpion ||
            enemyType == EnemyType.AshenWraith ||
            enemyType == EnemyType.ColossusTitanBoss ||
            enemyType == EnemyType.ScorpionEmperorBoss ||
            enemyType == EnemyType.ReaperArchonBoss;

        public float HitRadius =>
            enemyType == EnemyType.AncientDragonBoss ? 5.4f :
            IsBoss ? 2.35f :
            (enemyType == EnemyType.MagmaGolem || enemyType == EnemyType.AbyssalScorpion ? 1.05f : 0.72f);

        private float _attackTimer;
        private float _walkTime;
        private bool _isAttacking;
        private bool _isDead;
        private Coroutine _hitShakeCo;
        private float _lastDamagedByPlayerTime = -999f;
        private bool _isDistanceCulled;
        private float _lodCheckTimer;
        private float _idleAnimTimer;
        private float _groundRayTimer;
        private float _cachedGroundOffset;
        private static Transform _sharedPlayerTr;
        private static PlayerStats _sharedPlayerStats;

        public float LastDamagedByPlayerTime => _lastDamagedByPlayerTime;

        /// <summary>
        /// Thanh HP của Quái hoặc Boss CHỈ hiển thị sau khi người chơi thực sự đánh trúng mục tiêu đó
        /// (giữ hiển thị 8s với quái thường, 15s với Boss kể từ đòn đánh gần nhất; ẩn ngay khi chết hoặc chưa bị đánh).
        /// </summary>
        public bool ShouldShowHealthBar =>
            Application.isPlaying
            && !_isDead
            && !_isHiddenForDaytime
            && currentHp > 0f
            && _lastDamagedByPlayerTime >= 0f
            && (Time.time - _lastDamagedByPlayerTime <= (IsBoss ? 15f : 8f));

        // Trạng thái Choáng (Stun)
        private float _stunTimer;
        private GameObject _stunVfxRoot;
        private Transform _stunRingPivot;

        // Trạng thái Thiêu Đốt (Burn)
        private float _burnTimer;
        private float _burnDps;
        private float _burnTickAccum;
        private GameObject _burnVfxRoot;
        private Transform[] _burnFlameTransforms;
        private MeshRenderer[] _burnFlameRenderers;
        private Transform[] _burnEmberTransforms;
        private MeshRenderer[] _burnEmberRenderers;
        private float[] _burnEmberPhases;
        private MaterialPropertyBlock _burnMpb;

        // Trạng thái Ấn Kiếm Ý (Kiếm Thánh)
        private float _swordMarkTimer;
        private float _swordMarkDps;
        private float _swordMarkTickAccum;
        private int _swordMarkStacks;
        private GameObject _swordMarkVfxRoot;
        private Transform _swordMarkRingPivot;
        private Transform[] _swordMarkBlades;
        private MeshRenderer[] _swordMarkBladeRenderers;
        private MaterialPropertyBlock _swordMarkMpb;

        // Thanh HP World-Space Billboard
        private const float HpBarWidth = 1.46f;
        private const float HpBarHeight = 0.15f;
        private Transform _hpBarRoot;
        private Transform _hpFillTr;
        private MeshRenderer _hpFillMr;
        private Transform _hpGhostTr;
        private MeshRenderer _hpGhostMr;
        private Transform _hpBurnIconTr;
        private MeshRenderer _hpBurnIconMr;
        private TextMesh _hpTextMesh;
        private MaterialPropertyBlock _hpMpb;
        private float _displayHpRatio = 1f;
        private int _lastDisplayedHp = -1;
        private bool _lastDisplayedBurn;
        private int _lastDisplayedSwordStacks;
        private bool _lastDisplayedEnglish;
        private Camera _cachedMainCam;
        private float _bossLastHitTime = -99f;

        // Trạng thái Boss Rồng chỉ xuất hiện vào Ban Đêm & thông báo khu vực xuất hiện / cảnh báo trước 1 phút
        public static string NightDragonSpawnAnnouncement = "";
        public static float NightDragonAnnouncementTimer = 0f;
        public static bool IsNightDragonWarningBanner = false;
        private bool _isHiddenForDaytime;
        private bool _killedThisNight;

        // Trạng thái Cutscene Xuất Hiện Boss Rồng Toàn Map 1 (chiếu camera của mọi người chơi ở Map 1 vào con Rồng)
        public static ProceduralEnemy ActiveDragonIntroBoss { get; private set; }
        public static float ActiveDragonIntroRemaining { get; private set; }
        public static float ActiveDragonIntroElapsed { get; private set; }
        public static float ActiveDragonIntroDuration { get; private set; } = 5.85f;
        public static bool IsDragonIntroFlyingAway { get; private set; }
        private bool _isPlayingSpawnIntro;
        private Coroutine _dragonSpawnIntroCo;

        public static bool IsMap1DragonIntroActive =>
            ActiveDragonIntroRemaining > 0f
            && ActiveDragonIntroBoss != null
            && !ActiveDragonIntroBoss._isDead
            && !ActiveDragonIntroBoss._isHiddenForDaytime
            && !ProceduralSkyIslandMap.IsVolcanicMap2;

        public Vector3 GetDragonIntroLookPoint()
        {
            float bodyY = _bodyRoot != null ? _bodyRoot.localPosition.y : 0f;
            return transform.position + Vector3.up * (bodyY + 3.2f) + transform.forward * 1.4f;
        }

        public static bool IsNightDragonAlive
        {
            get
            {
                for (int i = 0; i < ActiveEnemies.Count; i++)
                {
                    var e = ActiveEnemies[i];
                    if (e != null && e.enemyType == EnemyType.AncientDragonBoss && !e.IsDead)
                        return true;
                }
                return false;
            }
        }

        public static void TriggerNightBossWarning(float secondsRemaining)
        {
            int sec = Mathf.Clamp(Mathf.CeilToInt(secondsRemaining), 1, 60);
            IsNightDragonWarningBanner = true;
            NightDragonSpawnAnnouncement = GameSettingsManager.L(
                $"⚠ CẢNH BÁO: XÍCH DIỄM LONG VƯƠNG SẮP XUẤT HIỆN SAU {sec} GIÂY NỮA!",
                $"⚠ WARNING: CRIMSON DRAGON LORD ARRIVING IN {sec} SECONDS!");
            NightDragonAnnouncementTimer = 7.5f;
            ProceduralSfxManager.PlayDragonRoar();
        }

        public bool IsDead => _isDead || _isHiddenForDaytime;

        public void Initialize(EnemyType type, Vector3 spawnPos)
        {
            enemyType = type;
            _homePos = spawnPos;
            transform.position = spawnPos;

            switch (type)
            {
                case EnemyType.ArmoredSkeleton:
                    maxHp = 220f;
                    moveSpeed = 4.2f;
                    attackRange = 2.6f;
                    attackCooldown = 1.6f;
                    break;
                case EnemyType.OneHornDemon:
                    maxHp = 270f;
                    moveSpeed = 3.6f;
                    attackRange = 13.5f;
                    attackCooldown = 2.8f;
                    break;
                case EnemyType.FlowerFlamethrower:
                    maxHp = 190f;
                    moveSpeed = 3.2f;
                    attackRange = 9.5f;
                    attackCooldown = 2.6f;
                    break;
                case EnemyType.AncientDragonBoss:
                    maxHp = 600000f; // 600,000 HP — World Boss Rồng Toàn Map 1 (hạ kịch tính trong ~60–120s với đồ Cam/Đỏ + Pháp Tướng/Kiếm Vực)!
                    moveSpeed = 9.8f;
                    aggroRange = 130f;
                    attackRange = 28.0f;
                    attackCooldown = 2.8f;
                    break;
                case EnemyType.SkeletonLordBoss:
                    maxHp = 16000f;
                    moveSpeed = 4.6f;
                    aggroRange = 28f;
                    attackRange = 8.5f;
                    attackCooldown = 3.6f;
                    break;
                case EnemyType.ThunderDemonBoss:
                    maxHp = 34000f;
                    moveSpeed = 4.2f;
                    aggroRange = 32f;
                    attackRange = 16.0f;
                    attackCooldown = 3.8f;
                    break;
                case EnemyType.InfernoFloraBoss:
                    maxHp = 24000f;
                    moveSpeed = 3.6f;
                    aggroRange = 30f;
                    attackRange = 15.0f;
                    attackCooldown = 3.8f;
                    break;

                // === CHỈ SỐ CHUẨN HỆ QUÁI & BOSS MỚI ĐỘC QUYỀN MAP 2 ===
                case EnemyType.MagmaGolem:
                    isVolcanicElite = true;
                    maxHp = 13500f;
                    damageMultiplier = 46f;
                    moveSpeed = 3.85f;
                    aggroRange = 23f;
                    attackRange = 3.8f;
                    attackCooldown = 2.2f;
                    break;
                case EnemyType.AbyssalScorpion:
                    isVolcanicElite = true;
                    maxHp = 11800f;
                    damageMultiplier = 44f;
                    moveSpeed = 4.95f;
                    aggroRange = 24f;
                    attackRange = 13.5f;
                    attackCooldown = 2.4f;
                    break;
                case EnemyType.AshenWraith:
                    isVolcanicElite = true;
                    maxHp = 10800f;
                    damageMultiplier = 48f;
                    moveSpeed = 4.55f;
                    aggroRange = 25f;
                    attackRange = 12.0f;
                    attackCooldown = 2.3f;
                    break;
                case EnemyType.ColossusTitanBoss:
                    isVolcanicElite = true;
                    maxHp = 190000f;
                    damageMultiplier = 18f;
                    moveSpeed = 4.2f;
                    aggroRange = 34f;
                    attackRange = 11.5f;
                    attackCooldown = 3.5f;
                    break;
                case EnemyType.ScorpionEmperorBoss:
                    isVolcanicElite = true;
                    maxHp = 235000f;
                    damageMultiplier = 18f;
                    moveSpeed = 4.8f;
                    aggroRange = 35f;
                    attackRange = 16.5f;
                    attackCooldown = 3.4f;
                    break;
                case EnemyType.ReaperArchonBoss:
                    isVolcanicElite = true;
                    maxHp = 275000f;
                    damageMultiplier = 19f;
                    moveSpeed = 4.6f;
                    aggroRange = 36f;
                    attackRange = 17.5f;
                    attackCooldown = 3.5f;
                    break;
            }
            currentHp = maxHp;
            _lastDamagedByPlayerTime = -999f;
            _displayHpRatio = 1f;
            _lastDisplayedHp = -1;
            _lastDisplayedSwordStacks = 0;
            ClearBurnEffect();
            ClearSwordMarkEffect();
            ClearStunEffect();

            BuildEnemyVisual();
            SnapToGround();
            UpdateHpBar(true);
        }

        private void OnEnable()
        {
            if (Application.isPlaying && !ActiveEnemies.Contains(this))
                ActiveEnemies.Add(this);
        }

        private void OnDisable()
        {
            ActiveEnemies.Remove(this);
            if (ActiveDragonIntroBoss == this)
            {
                ActiveDragonIntroBoss = null;
                ActiveDragonIntroRemaining = 0f;
                IsDragonIntroFlyingAway = false;
            }
            _isPlayingSpawnIntro = false;
            ClearBurnEffect();
            ClearSwordMarkEffect();
            ClearStunEffect();
        }

        private void Start()
        {
            if (Application.isPlaying && !ActiveEnemies.Contains(this))
                ActiveEnemies.Add(this);

            if (_bodyRoot == null)
                Initialize(enemyType, transform.position);

            if (!Application.isPlaying) return;
            if (IsBoss)
                BossHudOverlay.EnsureInstance();

            if (_sharedPlayerTr == null)
            {
                var pObj = GameObject.FindWithTag("Player");
                if (pObj != null)
                {
                    _sharedPlayerTr = pObj.transform;
                    _sharedPlayerStats = pObj.GetComponent<PlayerStats>();
                }
            }
            _player = _sharedPlayerTr;
            _playerStats = _sharedPlayerStats;

            // World Boss Xích Diễm Long Vương chỉ xuất hiện vào Ban Đêm
            if (enemyType == EnemyType.AncientDragonBoss)
            {
                SyncNightDragonPresence(true);
            }
        }

        private void SyncNightDragonPresence(bool initialCheck)
        {
            // Luôn đảm bảo Xích Diễm Long Vương đúng chuẩn 600,000 HP (tránh giá trị cũ trong scene)
            if (maxHp < 599999f || maxHp > 600001f)
            {
                maxHp = 600000f;
                currentHp = maxHp;
            }

            bool isNight = ProceduralSkyIslandMap.IsCurrentlyNight;
            if (!isNight)
            {
                // Nếu người chơi đang giao tranh với Boss Rồng (< 30s từ đòn đánh gần nhất), KHÔNG ẩn biến mất giữa trận!
                bool inActiveCombat = !_isHiddenForDaytime && !_isDead && currentHp < maxHp && (Time.time - _bossLastHitTime) <= 30f;
                if (inActiveCombat)
                    return;

                _killedThisNight = false;
                if (!_isHiddenForDaytime || initialCheck)
                {
                    _isHiddenForDaytime = true;
                    _isPlayingSpawnIntro = false;
                    if (_dragonSpawnIntroCo != null)
                    {
                        StopCoroutine(_dragonSpawnIntroCo);
                        _dragonSpawnIntroCo = null;
                    }
                    if (ActiveDragonIntroBoss == this)
                    {
                        ActiveDragonIntroBoss = null;
                        ActiveDragonIntroRemaining = 0f;
                    }
                    ActiveEnemies.Remove(this);
                    if (_bodyRoot != null) _bodyRoot.gameObject.SetActive(false);
                    if (_hpBarRoot != null) _hpBarRoot.gameObject.SetActive(false);
                }
                return;
            }

            // Đang là Ban Đêm
            if (_killedThisNight) return;

            if (_isHiddenForDaytime || initialCheck)
            {
                _isHiddenForDaytime = false;
                _isDead = false;
                currentHp = maxHp;
                _displayHpRatio = 1f;
                _lastDisplayedHp = -1;
                transform.position = _homePos;
                SnapToGround();

                // Hướng đầu Rồng về phía trung tâm Đảo Anh Đào (hoặc người chơi) để góc quay xuất hiện chính diện đẹp nhất!
                Vector3 arenaLookDir = Vector3.zero - transform.position;
                arenaLookDir.y = 0f;
                if (arenaLookDir.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.LookRotation(arenaLookDir.normalized);

                _lastDamagedByPlayerTime = -999f;
                if (!ActiveEnemies.Contains(this)) ActiveEnemies.Add(this);
                if (_bodyRoot != null) _bodyRoot.gameObject.SetActive(true);
                if (_hpBarRoot != null) _hpBarRoot.gameObject.SetActive(false);
                UpdateHpBar(true);

                IsNightDragonWarningBanner = false;
                NightDragonSpawnAnnouncement = GameSettingsManager.L(
                    "XÍCH DIỄM LONG VƯƠNG (600,000 HP) ĐÃ XUẤT HIỆN TẠI ĐẤU TRƯỜNG LONG VƯƠNG!",
                    "CRIMSON DRAGON LORD (600,000 HP) HAS APPEARED AT THE DRAGON ARENA!");
                NightDragonAnnouncementTimer = 8.0f;

                if (!ProceduralSkyIslandMap.IsVolcanicMap2 && Application.isPlaying)
                {
                    if (_dragonSpawnIntroCo != null)
                        StopCoroutine(_dragonSpawnIntroCo);
                    _dragonSpawnIntroCo = StartCoroutine(DragonBossSpawnIntroRoutine());
                }
                else
                {
                    ProceduralSfxManager.PlayDragonColossalRoar(1.12f);
                }
            }
        }

        private void Update()
        {
            if (!Application.isPlaying) return;

            if (enemyType == EnemyType.AncientDragonBoss)
            {
                if (NightDragonAnnouncementTimer > 0f)
                    NightDragonAnnouncementTimer = Mathf.Max(0f, NightDragonAnnouncementTimer - Time.deltaTime);

                SyncNightDragonPresence(false);
                if (_isHiddenForDaytime) return;
            }

            if (_isDead) return;

            if (_player == null)
            {
                if (_sharedPlayerTr == null)
                {
                    var pObj = GameObject.FindWithTag("Player");
                    if (pObj != null)
                    {
                        _sharedPlayerTr = pObj.transform;
                        _sharedPlayerStats = pObj.GetComponent<PlayerStats>();
                    }
                }
                _player = _sharedPlayerTr;
                _playerStats = _sharedPlayerStats;
                if (_player == null) return;
            }

            // Tối ưu CPU + Draw Call cho ~60 quái trên đại lục 1,024m: ngủ đông & ẩn Mesh quái thường ở xa > 150m
            if (!IsBoss && !_isAttacking && _burnTimer <= 0f && _swordMarkTimer <= 0f && _stunTimer <= 0f)
            {
                if (_isDistanceCulled)
                {
                    _lodCheckTimer -= Time.deltaTime;
                    if (_lodCheckTimer > 0f) return;

                    Vector3 wakeDiff = _player.position - transform.position;
                    wakeDiff.y = 0f;
                    if (wakeDiff.sqrMagnitude > 19600f) // > 140m: tiếp tục ngủ đông
                    {
                        _lodCheckTimer = 0.45f;
                        return;
                    }

                    _isDistanceCulled = false;
                    if (_bodyRoot != null && !_bodyRoot.gameObject.activeSelf)
                        _bodyRoot.gameObject.SetActive(true);
                }
                else
                {
                    _lodCheckTimer -= Time.deltaTime;
                    if (_lodCheckTimer <= 0f)
                    {
                        _lodCheckTimer = 0.40f;
                        Vector3 cullDiff = _player.position - transform.position;
                        cullDiff.y = 0f;
                        if (cullDiff.sqrMagnitude > 22500f && !ShouldShowHealthBar) // > 150m: tắt Mesh & tạm dừng AI
                        {
                            _isDistanceCulled = true;
                            if (_bodyRoot != null && _bodyRoot.gameObject.activeSelf)
                                _bodyRoot.gameObject.SetActive(false);
                            if (_hpBarRoot != null && _hpBarRoot.gameObject.activeSelf)
                                _hpBarRoot.gameObject.SetActive(false);
                            return;
                        }
                    }
                }
            }
            else if (_isDistanceCulled)
            {
                _isDistanceCulled = false;
                if (_bodyRoot != null && !_bodyRoot.gameObject.activeSelf)
                    _bodyRoot.gameObject.SetActive(true);
            }

            if (_burnTimer > 0f) UpdateBurnEffect();
            if (_isDead) return;
            if (_swordMarkTimer > 0f) UpdateSwordMarkEffect();
            if (_isDead) return;
            if (_stunTimer > 0f)
            {
                UpdateStunEffect();
                if (_stunTimer > 0f)
                {
                    float baseY = enemyType == EnemyType.AncientDragonBoss ? _dragonFlightAltitude : 0f;
                    if (_bodyRoot != null)
                        _bodyRoot.localPosition = new Vector3(Mathf.Sin(Time.time * 48f) * 0.08f, baseY, 0f);
                    return;
                }
            }

            if (_attackTimer > 0f) _attackTimer -= Time.deltaTime;

            if (enemyType == EnemyType.AncientDragonBoss)
            {
                UpdateDragonFlyingRoamAndCombat();
                return;
            }

            Vector3 toPlayer = _player.position - transform.position;
            toPlayer.y = 0f;
            float sqrDistToPlayer = toPlayer.sqrMagnitude;

            if (IsBoss)
            {
                if (sqrDistToPlayer <= 25600f) // <= 160m mới quay hoạt ảnh liên tục cho Boss
                    AnimateArenaBossContinuous();
            }

            if (_isAttacking) return;

            Vector3 toHome = _homePos - transform.position;
            toHome.y = 0f;
            float sqrDistToHome = toHome.sqrMagnitude;

            float maxLeash = IsBoss ? 14f : 26f;
            if (sqrDistToPlayer <= aggroRange * aggroRange && sqrDistToHome < maxLeash * maxLeash)
            {
                float distToPlayer = Mathf.Sqrt(sqrDistToPlayer);
                if (sqrDistToPlayer > 0.01f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toPlayer / distToPlayer), (IsBoss ? 4.5f : 10f) * Time.deltaTime);

                if (distToPlayer <= attackRange)
                {
                    AnimateIdle();
                    if (_attackTimer <= 0f)
                    {
                        _attackTimer = attackCooldown;
                        StartCoroutine(PerformAttackRoutine());
                    }
                }
                else
                {
                    MoveTowards(_player.position);
                }
            }
            else if (sqrDistToHome > 4.0f)
            {
                MoveTowards(_homePos);
            }
            else
            {
                // Quái đứng yên ở xa (> 48m) giảm nhịp thở xuống 8 Hz để tránh làm bẩn ma trận Transform mỗi frame
                if (sqrDistToPlayer > 2304f)
                {
                    _idleAnimTimer -= Time.deltaTime;
                    if (_idleAnimTimer > 0f) return;
                    _idleAnimTimer = 0.12f;
                }
                AnimateIdle();
            }
        }

        private void MoveTowards(Vector3 target)
        {
            Vector3 dir = target - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) return;
            dir.Normalize();

            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 10f * Time.deltaTime);
            float speedMul = _swordMarkTimer > 0f ? 0.65f : 1f;
            Vector3 nextPos = transform.position + dir * (moveSpeed * speedMul * Time.deltaTime);

            _groundRayTimer -= Time.deltaTime;
            var map = ProceduralSkyIslandMap.ActiveInstance;
            if (_groundRayTimer > 0f && map != null && map.TryGetTerrainSurfaceY(nextPos, out float fastSurfY))
            {
                nextPos.y = fastSurfY + _cachedGroundOffset;
            }
            else
            {
                _groundRayTimer = 0.18f;
                float sampledY = SampleGroundOnlyY(nextPos, nextPos.y, 4.5f, 12f);
                nextPos.y = sampledY;
                if (map != null && map.TryGetTerrainSurfaceY(nextPos, out float refSurfY))
                    _cachedGroundOffset = Mathf.Clamp(sampledY - refSurfY, -4f, 4f);
                else
                    _cachedGroundOffset = 0f;
            }
            transform.position = nextPos;

            _walkTime += Time.deltaTime * 9f;
            float swing = Mathf.Sin(_walkTime) * 32f;
            if (_leftLegPivot != null) _leftLegPivot.localRotation = Quaternion.Euler(swing, 0f, 0f);
            if (_rightLegPivot != null) _rightLegPivot.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-swing * 0.6f, 0f, 0f);
            if (_rightArmPivot != null && enemyType != EnemyType.FlowerFlamethrower)
                _rightArmPivot.localRotation = Quaternion.Euler(swing * 0.6f, 0f, 0f);
        }

        private void AnimateIdle()
        {
            float breath = Mathf.Sin(Time.time * 2.5f) * 3f;
            if (_leftLegPivot != null) _leftLegPivot.localRotation = Quaternion.Slerp(_leftLegPivot.localRotation, Quaternion.identity, 8f * Time.deltaTime);
            if (_rightLegPivot != null) _rightLegPivot.localRotation = Quaternion.Slerp(_rightLegPivot.localRotation, Quaternion.identity, 8f * Time.deltaTime);
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(breath, 0f, 0f);
            if (_rightArmPivot != null && enemyType != EnemyType.FlowerFlamethrower)
                _rightArmPivot.localRotation = Quaternion.Euler(-breath, 0f, 0f);
        }

        private static readonly RaycastHit[] _groundHitBuf = new RaycastHit[16];

        private static bool IsTreeOrNonGroundCollider(Collider col)
        {
            if (col == null) return true;
            string n = col.name;
            return n.Contains("Leaf") || n.Contains("Wood") || n.Contains("Vine") || n.Contains("Roof") || n.Contains("Props_");
        }

        private float SampleGroundOnlyY(Vector3 pos, float fallbackY, float rayStartOffset, float rayDist)
        {
            float terrainRefY = fallbackY;
            bool hasTerrainRef = ProceduralSkyIslandMap.ActiveInstance != null
                && ProceduralSkyIslandMap.ActiveInstance.TryGetTerrainSurfaceY(pos, out terrainRefY);

            float startY = (hasTerrainRef ? Mathf.Max(pos.y, terrainRefY) : pos.y) + rayStartOffset;
            int hits = Physics.RaycastNonAlloc(new Vector3(pos.x, startY, pos.z), Vector3.down, _groundHitBuf, rayDist);

            float bestY = hasTerrainRef ? terrainRefY : fallbackY;
            float bestDiff = float.MaxValue;
            bool foundValid = false;

            for (int i = 0; i < hits; i++)
            {
                var h = _groundHitBuf[i];
                if (IsTreeOrNonGroundCollider(h.collider)) continue;
                if (hasTerrainRef && h.point.y > terrainRefY + 3.5f) continue; // Tuyệt đối không đậu lên ngọn cây / vật thể cao trên đầu

                float diff = Mathf.Abs(h.point.y - (hasTerrainRef ? terrainRefY : fallbackY));
                if (!foundValid || diff < bestDiff)
                {
                    bestDiff = diff;
                    bestY = h.point.y;
                    foundValid = true;
                }
            }

            return bestY;
        }

        private void SnapToGround()
        {
            Vector3 pos = transform.position;
            pos.y = SampleGroundOnlyY(pos, pos.y, 16f, 44f);
            transform.position = pos;
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying || _isDistanceCulled || _isDead) return;
            if (!ShouldShowHealthBar)
            {
                if (_hpBarRoot != null && _hpBarRoot.gameObject.activeSelf)
                    _hpBarRoot.gameObject.SetActive(false);
                return;
            }
            UpdateHpBar(false);
        }

        public void TakeDamage(float dmg, bool isBurnTick = false, bool forceCrit = false)
        {
            if (_isDead || _isHiddenForDaytime || dmg <= 0f) return;

            if (_isDistanceCulled)
            {
                _isDistanceCulled = false;
                if (_bodyRoot != null && !_bodyRoot.gameObject.activeSelf)
                    _bodyRoot.gameObject.SetActive(true);
            }

            bool isCrit = forceCrit;
            float finalDmg = dmg;
            float effCritChance = _playerStats != null ? _playerStats.CurrentCritChance : CritChance;
            float effCritMult = _playerStats != null ? _playerStats.CurrentCritDamageMultiplier : CritDamageMultiplier;

            if (!isBurnTick)
            {
                if (!isCrit && Random.value < effCritChance)
                    isCrit = true;
                if (isCrit)
                    finalDmg = dmg * effCritMult;
            }

            currentHp = Mathf.Max(0f, currentHp - finalDmg);
            _lastDamagedByPlayerTime = Time.time;
            if (IsBoss && currentHp > 0f)
            {
                _bossLastHitTime = Time.time;
                BossHudOverlay.SetTrackedBoss(this);
            }

            // Cơ chế Dragon Boy: mỗi đòn đánh trúng quái/Boss cộng Linh Lực vừa phải theo sát thương
            if (!isBurnTick && _playerStats != null)
            {
                int hitPotential = Mathf.Clamp(Mathf.RoundToInt(finalDmg * (IsBoss ? 0.025f : 0.04f)), 1, 12);
                _playerStats.AddPotentialHit(hitPotential);
            }

            float popupY = enemyType == EnemyType.AncientDragonBoss ? 6.80f
                         : (IsBoss ? 4.85f
                         : (enemyType == EnemyType.OneHornDemon ? 2.55f : 1.95f));
            FloatingDamagePopup.Show(transform.position + Vector3.up * popupY, finalDmg, isCrit, isBurnTick);

            bool isKillingBlow = currentHp <= 0f;
            if (!isBurnTick)
            {
                if (isKillingBlow)
                {
                    // Kích hoạt Slow-Motion NGAY TẠI ĐÒN KẾT LIỄU khi chiêu thức vừa chạm dứt điểm mục tiêu!
                    CombatFeelManager.RegisterFinishingBlow(IsBoss, isCrit);
                }
                else
                {
                    CombatFeelManager.RegisterHit(isCrit, finalDmg >= 5000f);
                    if (_hitShakeCo != null) StopCoroutine(_hitShakeCo);
                    _hitShakeCo = StartCoroutine(HitShakeRoutine());
                }
            }
            else if (isKillingBlow && IsBoss)
            {
                CombatFeelManager.TriggerBossKillSlowMo();
            }

            UpdateHpBar(true);

            if (isKillingBlow)
            {
                currentHp = 0f;
                StartCoroutine(DieAndRespawnRoutine());
            }
        }

        /// <summary>
        /// Gây hiệu ứng Choáng (Stun): khóa hành động, ngắt đòn đánh và hiện vòng sao choáng xoay trên đầu quái/Boss.
        /// </summary>
        public void ApplyStun(float duration = 1.15f)
        {
            if (_isDead || !Application.isPlaying || duration <= 0f) return;

            _stunTimer = Mathf.Max(_stunTimer, duration);

            if (_stunVfxRoot == null)
                BuildStunVfx();
            if (_stunVfxRoot != null && !_stunVfxRoot.activeSelf)
                _stunVfxRoot.SetActive(true);

            UpdateHpBar(true);
        }

        private void ClearStunEffect()
        {
            _stunTimer = 0f;
            if (_stunVfxRoot != null)
                _stunVfxRoot.SetActive(false);
            if (_bodyRoot != null)
                _bodyRoot.localPosition = Vector3.zero;
        }

        private void UpdateStunEffect()
        {
            if (_stunTimer <= 0f)
            {
                if (_stunVfxRoot != null && _stunVfxRoot.activeSelf)
                {
                    _stunVfxRoot.SetActive(false);
                    if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;
                    UpdateHpBar(true);
                }
                return;
            }

            _stunTimer = Mathf.Max(0f, _stunTimer - Time.deltaTime);
            if (_stunRingPivot != null)
                _stunRingPivot.Rotate(0f, 320f * Time.deltaTime, 0f, Space.Self);

            if (_stunTimer <= 0f)
            {
                if (_stunVfxRoot != null) _stunVfxRoot.SetActive(false);
                if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;
                UpdateHpBar(true);
            }
        }

        private void BuildStunVfx()
        {
            var root = new GameObject("__EnemyStunVFX");
            root.transform.SetParent(transform, false);
            float stunY = enemyType == EnemyType.AncientDragonBoss ? 8.2f : (IsBoss ? 5.2f : 2.35f);
            root.transform.localPosition = new Vector3(0f, stunY, 0f);
            _stunVfxRoot = root;

            _stunRingPivot = new GameObject("StunRingPivot").transform;
            _stunRingPivot.SetParent(root.transform, false);

            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material starGold = MakeMat(s, new Color(1.0f, 0.90f, 0.18f), new Color(3.6f, 2.8f, 0.25f), 0.1f, 0.6f);
            Material starPurple = MakeMat(s, new Color(0.85f, 0.32f, 1.0f), new Color(2.4f, 0.7f, 3.6f), 0.1f, 0.6f);

            float rad = enemyType == EnemyType.AncientDragonBoss ? 2.4f : (IsBoss ? 1.4f : 0.65f);
            float starSize = enemyType == EnemyType.AncientDragonBoss ? 0.42f : (IsBoss ? 0.28f : 0.16f);
            for (int i = 0; i < 4; i++)
            {
                float ang = i * 90f * Mathf.Deg2Rad;
                var star = MakePart($"StunStar_{i}", _stunRingPivot, new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad),
                    Vector3.one * starSize, (i % 2 == 0) ? starGold : starPurple);
                star.transform.localRotation = Quaternion.Euler(45f, i * 45f, 45f);
            }
        }

        /// <summary>
        /// Gây hiệu ứng Thiêu Đốt lên quái: bốc cháy trên thân và mất máu định kỳ mỗi 0.5s.
        /// </summary>
        public void ApplyBurn(float duration = 3.5f, float damagePerSecond = 12f)
        {
            if (_isDead || !Application.isPlaying) return;

            _burnTimer = Mathf.Max(_burnTimer, duration);
            _burnDps = Mathf.Max(_burnDps, damagePerSecond);

            if (_burnVfxRoot == null)
                BuildBurnVfx();

            if (_burnVfxRoot != null && !_burnVfxRoot.activeSelf)
                _burnVfxRoot.SetActive(true);

            UpdateHpBar(true);
        }

        /// <summary>
        /// Gắn Ấn Kiếm Ý (Hệ Kiếm Thánh): làm chậm 45%, chảy máu kiếm khí, đủ 3 tầng nổ bạo kích 145 sát thương chí mạng xuyên giáp!
        /// </summary>
        public void ApplySwordMark(float duration = 4.0f, float bleedDps = 18f, int addStacks = 1)
        {
            if (_isDead || !Application.isPlaying) return;

            _swordMarkTimer = Mathf.Max(_swordMarkTimer, duration);
            _swordMarkDps = Mathf.Max(_swordMarkDps, bleedDps);
            _swordMarkStacks += Mathf.Max(1, addStacks);

            if (_swordMarkStacks >= 3)
            {
                _swordMarkStacks = 0;
                _swordMarkTimer = 0f;
                _swordMarkTickAccum = 0f;
                if (_swordMarkVfxRoot != null)
                    _swordMarkVfxRoot.SetActive(false);

                StartCoroutine(SpawnSwordDetonateVfxRoutine(transform.position + Vector3.up * 1.25f));
                float markMult = _playerStats != null ? _playerStats.BasicAttackMultiplier : 1f;
                TakeDamage(58f * markMult, false, true);
                UpdateHpBar(true);
                return;
            }

            if (_swordMarkVfxRoot == null)
                BuildSwordMarkVfx();

            if (_swordMarkVfxRoot != null && !_swordMarkVfxRoot.activeSelf)
                _swordMarkVfxRoot.SetActive(true);

            if (_swordMarkBlades != null)
            {
                for (int i = 0; i < _swordMarkBlades.Length; i++)
                {
                    if (_swordMarkBlades[i] == null) continue;
                    bool show = _swordMarkStacks >= 2 || (i == 0 || i == 2);
                    _swordMarkBlades[i].gameObject.SetActive(show);
                }
            }

            UpdateHpBar(true);
        }

        private IEnumerator HitShakeRoutine()
        {
            float baseY = enemyType == EnemyType.AncientDragonBoss ? _dragonFlightAltitude : 0f;
            if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, baseY + 0.14f, -0.22f);
            yield return new WaitForSeconds(0.10f);
            float endY = enemyType == EnemyType.AncientDragonBoss ? _dragonFlightAltitude : 0f;
            if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, endY, 0f);
            _hitShakeCo = null;
        }

        private IEnumerator DieAndRespawnRoutine()
        {
            _isDead = true;
            ProceduralSfxManager.PlayMobDeathBurst(transform.position, IsBoss);
            QuestProgressSystem.NotifyEnemyKilled(enemyType, IsBoss);
            if (IsBoss)
                BossHudOverlay.HideSkillWarning();
            _isPlayingSpawnIntro = false;
            if (_dragonSpawnIntroCo != null)
            {
                StopCoroutine(_dragonSpawnIntroCo);
                _dragonSpawnIntroCo = null;
            }
            if (ActiveDragonIntroBoss == this)
            {
                ActiveDragonIntroBoss = null;
                ActiveDragonIntroRemaining = 0f;
                IsDragonIntroFlyingAway = false;
            }
            ClearBurnEffect();
            ClearSwordMarkEffect();
            ClearStunEffect();
            if (_hitShakeCo != null)
            {
                StopCoroutine(_hitShakeCo);
                _hitShakeCo = null;
            }
            if (enemyType == EnemyType.AncientDragonBoss && _dragonFbxAnim != null)
            {
                // Boss Rồng trúng đòn kết liễu trong Slow-Motion (0.82s đầu) rồi đổ sập hết hoạt ảnh dying trước khi rơi đồ ở tốc độ 1.0x!
                if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;
                float fallDur = Mathf.Clamp(_dragonFbxAnim.Play("dying", false, 0.10f, 1.15f), 1.0f, 2.2f);
                if (_hpBarRoot != null) _hpBarRoot.gameObject.SetActive(false);
                yield return new WaitForSecondsRealtime(0.84f);
                float remFall = Mathf.Max(0.15f, fallDur - 0.35f);
                yield return new WaitForSeconds(remFall);
            }
            else if (IsBoss)
            {
                // Giữ thân Boss hiển thị và giật ngã/rung chấn trọn vẹn trong suốt 0.82s Slow-Motion của Đòn Kết Liễu!
                if (_hpBarRoot != null) _hpBarRoot.gameObject.SetActive(false);
                StartCoroutine(SpawnBossShockwaveRoutine(transform.position + Vector3.up * 0.15f, 1.4f, 8.5f, 0.42f, new Color(1.0f, 0.38f, 0.12f), new Color(1.0f, 0.88f, 0.36f)));
                if (_bodyRoot != null)
                {
                    Vector3 knockBack = _player != null ? (transform.position - _player.position) : -transform.forward;
                    knockBack.y = 0f;
                    knockBack = knockBack.sqrMagnitude > 0.01f ? knockBack.normalized : -transform.forward;
                    Vector3 localKnock = Quaternion.Inverse(transform.rotation) * knockBack;

                    const float finisherRealDur = 0.82f;
                    float el = 0f;
                    while (el < finisherRealDur)
                    {
                        el += Time.unscaledDeltaTime;
                        float u = Mathf.Clamp01(el / finisherRealDur);
                        float ease = 1f - (1f - u) * (1f - u);
                        float shake = (1f - u) * 0.16f;
                        Vector3 jitter = new Vector3(
                            Mathf.Sin(el * 68f) * shake,
                            Mathf.Cos(el * 54f) * shake * 0.5f - ease * 0.35f,
                            Mathf.Cos(el * 62f) * shake);
                        if (_bodyRoot != null)
                        {
                            _bodyRoot.localPosition = localKnock * (ease * 0.65f) + jitter;
                            _bodyRoot.localRotation = Quaternion.Euler(-ease * 28f, 0f, Mathf.Sin(u * Mathf.PI) * 8f);
                        }
                        yield return null;
                    }
                }
            }
            else
            {
                // Quái thường: giữ hiển thị giật lùi ngắn 0.11s khớp đúng nhịp đòn kết liễu trước khi văng xu/đồ ở tốc độ thực!
                if (_hpBarRoot != null) _hpBarRoot.gameObject.SetActive(false);
                if (_bodyRoot != null)
                {
                    const float mobFinisherDur = 0.11f;
                    float el = 0f;
                    while (el < mobFinisherDur)
                    {
                        el += Time.unscaledDeltaTime;
                        float u = Mathf.Clamp01(el / mobFinisherDur);
                        if (_bodyRoot != null)
                        {
                            _bodyRoot.localPosition = new Vector3(0f, 0.12f * (1f - u), -0.28f * u);
                            _bodyRoot.localRotation = Quaternion.Euler(-16f * u, 0f, 0f);
                        }
                        yield return null;
                    }
                }
            }

            if (_bodyRoot != null)
            {
                _bodyRoot.localPosition = Vector3.zero;
                _bodyRoot.localRotation = Quaternion.identity;
                _bodyRoot.gameObject.SetActive(false);
            }
            if (_hpBarRoot != null)
                _hpBarRoot.gameObject.SetActive(false);

            if (_playerStats != null)
            {
                _playerStats.GainEnergy(IsBoss ? 100f : 18f);

                if (isOverlordBoss)
                {
                    // Viêm Ma Cổ Đế (Map 2) đã được nhận thưởng chuyên biệt trong VolcanicAbyssWorldController.HandleOverlordDefeated()
                    _playerStats.RecordEnemyKill(true, false);
                }
                else if (enemyType == EnemyType.AncientDragonBoss)
                {
                    _playerStats.AddSkillPoints(2800);
                    _playerStats.GainExp(4200L);
                    _playerStats.RecordEnemyKill(true, true);
                    _killedThisNight = true;
                    // KHÔNG gọi Slow-Motion ở lúc rơi đồ nữa — vật phẩm văng ra dứt khoát ở tốc độ 1.0x!
                    ProceduralSfxManager.PlayRedLootDrop();
                    SpawnNightDragonBossLoot("LocalPlayer");
                }
                else if (IsBoss)
                {
                    int bossSp;
                    long bossExp;
                    int coinCnt, minCoin, maxCoin;
                    if (isVolcanicElite)
                    {
                        // 3 Boss Khu Vực Map 2 (Tầng 4 — Xích Viêm Cổ Thành)
                        bossSp = 1500;
                        bossExp = 2200L;
                        coinCnt = 12;
                        minCoin = 230;
                        maxCoin = 350;
                    }
                    else if (enemyType == EnemyType.SkeletonLordBoss)
                    {
                        bossSp = 450;
                        bossExp = 650L;
                        coinCnt = 8;
                        minCoin = 95;
                        maxCoin = 140;
                    }
                    else if (enemyType == EnemyType.InfernoFloraBoss)
                    {
                        bossSp = 650;
                        bossExp = 900L;
                        coinCnt = 9;
                        minCoin = 120;
                        maxCoin = 175;
                    }
                    else
                    {
                        bossSp = 850;
                        bossExp = 1200L;
                        coinCnt = 10;
                        minCoin = 150;
                        maxCoin = 215;
                    }

                    _playerStats.AddSkillPoints(bossSp);
                    _playerStats.GainExp(bossExp);
                    _playerStats.RecordEnemyKill(true, false);

                    SpawnMonsterGoldDrops(coinCnt, minCoin, maxCoin, 1.8f, 4.5f);
                    string droppedItem = PickRandomWardrobeDrop();
                    _playerStats.NotifyNewWardrobeItem(droppedItem);

                    float redOrbChance = isVolcanicElite ? 0.60f
                                       : (enemyType == EnemyType.SkeletonLordBoss ? 0.25f
                                       : (enemyType == EnemyType.InfernoFloraBoss ? 0.35f : 0.50f));
                    if (Random.value < redOrbChance)
                    {
                        float dAng = Random.Range(0f, Mathf.PI * 2f);
                        WorldLootDrop.SpawnRedDiamond(transform.position, new Vector3(Mathf.Cos(dAng) * 2.6f, 0f, Mathf.Sin(dAng) * 2.6f));
                    }

                    RedItemKind[] bPool =
                    {
                        RedItemKind.CrimsonDragonBlade,
                        RedItemKind.CrimsonDragonGauntlets,
                        RedItemKind.CrimsonDragonOrb,
                        RedItemKind.CrimsonDragonArmor,
                        RedItemKind.CrimsonDragonPants,
                        RedItemKind.CrimsonDragonBoots,
                        RedItemKind.CrimsonDragonWings
                    };
                    float bRoll = Random.value;
                    float dropThreshold = isVolcanicElite ? 0.60f : 0.45f;
                    if (bRoll < dropThreshold)
                    {
                        GearRarity bossDropRarity = isVolcanicElite
                            ? (bRoll < 0.10f ? GearRarity.Red : (bRoll < 0.35f ? GearRarity.Orange : GearRarity.Purple))
                            : (bRoll < 0.08f ? GearRarity.Orange : (bRoll < 0.23f ? GearRarity.Purple : GearRarity.Blue));
                        float bAng = Random.Range(0f, Mathf.PI * 2f);
                        Vector3 bOff = new Vector3(Mathf.Cos(bAng) * 2.2f, 0f, Mathf.Sin(bAng) * 2.2f);
                        WorldLootDrop.SpawnRedEquipment(transform.position, bOff, bPool[Random.Range(0, bPool.Length)], "", bossDropRarity);
                    }
                }
                else
                {
                    int mobSp;
                    long mobExp;
                    if (isVolcanicElite)
                    {
                        mobSp = enemyType == EnemyType.OneHornDemon ? 190 : (enemyType == EnemyType.FlowerFlamethrower ? 165 : 155);
                        mobExp = enemyType == EnemyType.OneHornDemon ? 285L : (enemyType == EnemyType.FlowerFlamethrower ? 250L : 235L);
                    }
                    else
                    {
                        mobSp = enemyType == EnemyType.OneHornDemon ? 50 : (enemyType == EnemyType.ArmoredSkeleton ? 40 : 35);
                        mobExp = enemyType == EnemyType.OneHornDemon ? 80L : (enemyType == EnemyType.ArmoredSkeleton ? 65L : 55L);
                    }

                    _playerStats.AddSkillPoints(mobSp);
                    _playerStats.GainExp(mobExp);
                    _playerStats.RecordEnemyKill(false, false);

                    float roll = Random.value;
                    float goldChance = isVolcanicElite ? 0.55f : 0.52f;
                    float gearThreshold = isVolcanicElite ? (goldChance + 0.060f) : (goldChance + 0.065f);
                    if (roll < goldChance)
                    {
                        int coinCount = enemyType == EnemyType.OneHornDemon ? Random.Range(3, 5)
                                      : (enemyType == EnemyType.FlowerFlamethrower ? 3 : Random.Range(2, 4));
                        int minVal = isVolcanicElite
                            ? (enemyType == EnemyType.OneHornDemon ? 70 : 55)
                            : (enemyType == EnemyType.OneHornDemon ? 38 : (enemyType == EnemyType.ArmoredSkeleton ? 28 : 22));
                        int maxVal = isVolcanicElite
                            ? (enemyType == EnemyType.OneHornDemon ? 105 : 85)
                            : (enemyType == EnemyType.OneHornDemon ? 62 : (enemyType == EnemyType.ArmoredSkeleton ? 46 : 38));
                        SpawnMonsterGoldDrops(coinCount, minVal, maxVal, 1.0f, 2.8f);
                    }
                    else if (roll < gearThreshold)
                    {
                        float gRoll = (roll - goldChance) / Mathf.Max(0.001f, gearThreshold - goldChance);
                        GearRarity dropRarity = isVolcanicElite
                            ? (gRoll < 0.42f ? GearRarity.Blue : (gRoll < 0.78f ? GearRarity.Purple : (gRoll < 0.95f ? GearRarity.Orange : GearRarity.Red)))
                            : (gRoll < 0.65f ? GearRarity.Green : (gRoll < 0.90f ? GearRarity.Blue : (gRoll < 0.98f ? GearRarity.Purple : GearRarity.Orange)));
                        RedItemKind[] pool =
                        {
                            RedItemKind.CrimsonDragonBlade,
                            RedItemKind.CrimsonDragonGauntlets,
                            RedItemKind.CrimsonDragonOrb,
                            RedItemKind.CrimsonDragonArmor,
                            RedItemKind.CrimsonDragonPants,
                            RedItemKind.CrimsonDragonBoots,
                            RedItemKind.CrimsonDragonWings
                        };
                        RedItemKind chosen = pool[Random.Range(0, pool.Length)];
                        float ang = Random.Range(0f, Mathf.PI * 2f);
                        Vector3 off = new Vector3(Mathf.Cos(ang) * 1.8f, 0f, Mathf.Sin(ang) * 1.8f);
                        WorldLootDrop.SpawnRedEquipment(transform.position, off, chosen, "", dropRarity);
                    }
                }
            }

            if (enemyType == EnemyType.AncientDragonBoss)
            {
                // Boss Rồng Đêm đã bị hạ trong đêm nay -> ẩn chờ đến đêm kế tiếp mới xuất hiện lại!
                _isHiddenForDaytime = true;
                ActiveEnemies.Remove(this);
                yield break;
            }

            float respawnSec = isOverlordBoss ? 45.0f : (IsBoss ? (isVolcanicElite ? 24.0f : 22.0f) : (isVolcanicElite ? 8.0f : 7.0f));
            yield return new WaitForSeconds(respawnSec);

            // Hồi sinh tại bãi quái gốc
            currentHp = maxHp;
            _lastDamagedByPlayerTime = -999f;
            _displayHpRatio = 1f;
            _lastDisplayedHp = -1;
            _lastDisplayedSwordStacks = 0;
            transform.position = _homePos;
            SnapToGround();
            _isDistanceCulled = false;
            _lodCheckTimer = 0f;
            if (_bodyRoot != null) _bodyRoot.gameObject.SetActive(true);
            _isDead = false;
            UpdateHpBar(true);
        }

        private string PickRandomWardrobeDrop()
        {
            int cat = Random.Range(0, 4);
            switch (cat)
            {
                case 0: return CharacterWardrobe.GetHatName(Random.Range(1, CharacterWardrobe.HatNames.Length));
                case 1: return CharacterWardrobe.GetHeadbandName(Random.Range(1, CharacterWardrobe.HeadbandNames.Length));
                case 2: return CharacterWardrobe.GetFaceName(Random.Range(1, CharacterWardrobe.FaceNames.Length));
                default: return CharacterWardrobe.GetBackName(Random.Range(1, CharacterWardrobe.BackNames.Length));
            }
        }

        /// <summary>
        /// Rơi Xu Vàng 3D văng đều quanh xác quái thường / Boss khu vực để người chơi nhặt farm Vàng.
        /// </summary>
        private void SpawnMonsterGoldDrops(int coinCount, int minGold, int maxGold, float minDist, float maxDist)
        {
            Vector3 center = transform.position;
            for (int i = 0; i < coinCount; i++)
            {
                float ang = (i / (float)Mathf.Max(1, coinCount)) * Mathf.PI * 2f + Random.Range(-0.35f, 0.35f);
                float dist = Random.Range(minDist, maxDist);
                Vector3 offset = new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                WorldLootDrop.SpawnGoldCoin(center, offset, Random.Range(minGold, maxGold + 1));
            }
        }

        /// <summary>
        /// Rơi vật phẩm 3D thực trên đất khi hạ World Boss Xích Diễm Long Vương Ban Đêm:
        /// - Mưa 18 Đồng Xu Vàng Rồng (tự do ai nhanh tay nhặt được)
        /// - 1 viên Kim Cương Đỏ Đột Phá (tự do ai nhanh tay nhặt được, xếp chồng trong kho)
        /// - Tỉ lệ hiếm (35%) rơi 1 Trang Bị Đỏ Hiếm (khóa 60s cho người kết liễu, sau 60s tự do ai nhanh tay nhặt được!)
        /// </summary>
        private void SpawnNightDragonBossLoot(string killerOwnerId)
        {
            Vector3 center = transform.position;

            // 1. Mưa 18 Đồng Xu Vàng Rồng văng khắp đấu trường (~6,100 Vàng)
            int coinCount = 18;
            for (int i = 0; i < coinCount; i++)
            {
                float ang = (i / (float)coinCount) * Mathf.PI * 2f + Random.Range(-0.22f, 0.22f);
                float dist = Random.Range(2.4f, 8.2f);
                Vector3 offset = new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                WorldLootDrop.SpawnGoldCoin(center, offset, Random.Range(260, 421));
            }

            // 2. Rơi 1 viên Xích Long Pháp Châu (85% cơ hội)
            if (Random.value < 0.85f)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                Vector3 dOff = new Vector3(Mathf.Cos(ang) * 3.0f, 0f, Mathf.Sin(ang) * 3.0f);
                WorldLootDrop.SpawnRedDiamond(center, dOff);
            }

            // 3. Tỉ lệ xứng đáng (65% tổng): 25% rơi Trang Bị Đỏ Thần Thoại, 40% rơi Trang Bị Hoàng Kim Cam!
            float wRoll = Random.value;
            if (wRoll < 0.65f)
            {
                GearRarity wRarity = wRoll < 0.25f ? GearRarity.Red : GearRarity.Orange;
                RedItemKind[] pool =
                {
                    RedItemKind.CrimsonDragonBlade,
                    RedItemKind.CrimsonDragonGauntlets,
                    RedItemKind.CrimsonDragonOrb,
                    RedItemKind.CrimsonDragonArmor,
                    RedItemKind.CrimsonDragonPants,
                    RedItemKind.CrimsonDragonBoots,
                    RedItemKind.CrimsonDragonWings
                };
                RedItemKind chosen = pool[Random.Range(0, pool.Length)];
                float ang = Random.Range(0f, Mathf.PI * 2f);
                Vector3 eOff = new Vector3(Mathf.Cos(ang) * 2.2f, 0f, Mathf.Sin(ang) * 2.2f);
                WorldLootDrop.SpawnRedEquipment(center, eOff, chosen, wRarity == GearRarity.Red ? killerOwnerId : "", wRarity);
            }
        }

        #region Burn VFX & Floating HP Bar

        private void ClearSwordMarkEffect()
        {
            _swordMarkTimer = 0f;
            _swordMarkDps = 0f;
            _swordMarkTickAccum = 0f;
            _swordMarkStacks = 0;
            if (_swordMarkVfxRoot != null)
                _swordMarkVfxRoot.SetActive(false);
        }

        private void UpdateSwordMarkEffect()
        {
            if (_swordMarkTimer <= 0f || _swordMarkStacks <= 0)
            {
                if (_swordMarkVfxRoot != null && _swordMarkVfxRoot.activeSelf)
                    ClearSwordMarkEffect();
                return;
            }

            _swordMarkTimer -= Time.deltaTime;
            _swordMarkTickAccum += Time.deltaTime;

            while (_swordMarkTickAccum >= 0.5f && !_isDead)
            {
                _swordMarkTickAccum -= 0.5f;
                TakeDamage(_swordMarkDps * 0.5f, true);
            }

            if (_isDead || _swordMarkVfxRoot == null) return;

            if (_swordMarkTimer <= 0f)
            {
                ClearSwordMarkEffect();
                UpdateHpBar(true);
                return;
            }

            if (_swordMarkRingPivot != null)
            {
                float spinSpeed = _swordMarkStacks >= 2 ? 360f : 220f;
                _swordMarkRingPivot.Rotate(0f, spinSpeed * Time.deltaTime, 0f);
            }

            if (_swordMarkBladeRenderers != null)
            {
                if (_swordMarkMpb == null) _swordMarkMpb = new MaterialPropertyBlock();
                float fade = Mathf.Clamp01(_swordMarkTimer / 0.45f);
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 12f);
                Color c1 = _swordMarkStacks >= 2
                    ? Color.Lerp(new Color(0.58f, 0.25f, 1.0f, 0.92f * fade), new Color(0.32f, 0.88f, 1.0f, 0.95f * fade), pulse)
                    : Color.Lerp(new Color(0.24f, 0.78f, 1.0f, 0.86f * fade), new Color(0.65f, 0.35f, 1.0f, 0.90f * fade), pulse);

                for (int i = 0; i < _swordMarkBladeRenderers.Length; i++)
                {
                    if (_swordMarkBladeRenderers[i] != null && _swordMarkBladeRenderers[i].gameObject.activeSelf)
                        SetColorBlock(_swordMarkBladeRenderers[i], _swordMarkMpb, c1);
                }
            }
        }

        private void BuildSwordMarkVfx()
        {
            EnsureSharedEnemyVfxAssets();

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i);
                if (c.name == "__EnemySwordMarkVFX")
                {
                    if (Application.isPlaying) Destroy(c.gameObject);
                    else DestroyImmediate(c.gameObject);
                }
            }

            _swordMarkVfxRoot = new GameObject("__EnemySwordMarkVFX");
            _swordMarkVfxRoot.transform.SetParent(transform, false);

            float scaleMul = enemyType == EnemyType.OneHornDemon ? 1.24f : 1.0f;
            var ringGo = new GameObject("SwordMarkRing");
            ringGo.transform.SetParent(_swordMarkVfxRoot.transform, false);
            ringGo.transform.localPosition = new Vector3(0f, 1.22f * scaleMul, 0f);
            _swordMarkRingPivot = ringGo.transform;

            _swordMarkBlades = new Transform[4];
            _swordMarkBladeRenderers = new MeshRenderer[4];
            float orbitR = 0.92f * scaleMul;

            for (int i = 0; i < 4; i++)
            {
                float ang = i * 90f;
                float rad = ang * Mathf.Deg2Rad;
                Vector3 pos = new Vector3(Mathf.Cos(rad) * orbitR, 0f, Mathf.Sin(rad) * orbitR);
                Quaternion rot = Quaternion.Euler(24f, -ang + 90f, -18f);
                var mr = CreateVfxPart($"MarkBlade_{i}", _swordMarkRingPivot, pos, rot,
                    new Vector3(0.11f * scaleMul, 0.92f * scaleMul, 0.20f * scaleMul), _sharedUnitCubeMesh, _sharedBurnAddMat);
                _swordMarkBlades[i] = mr.transform;
                _swordMarkBladeRenderers[i] = mr;
            }

            _swordMarkVfxRoot.SetActive(_swordMarkStacks > 0);
        }

        private IEnumerator SpawnSwordDetonateVfxRoutine(Vector3 centerPos)
        {
            EnsureSharedEnemyVfxAssets();

            var root = new GameObject("SwordMarkDetonateVFX");
            root.transform.position = centerPos;
            root.transform.rotation = _cachedMainCam != null ? _cachedMainCam.transform.rotation : Quaternion.identity;

            var slashA = CreateVfxPart("CrossSlashA", root.transform, Vector3.zero, Quaternion.Euler(0f, 0f, 45f), new Vector3(3.4f, 0.24f, 0.24f), _sharedUnitCubeMesh, _sharedBurnAddMat);
            var slashB = CreateVfxPart("CrossSlashB", root.transform, Vector3.zero, Quaternion.Euler(0f, 0f, -45f), new Vector3(3.4f, 0.24f, 0.24f), _sharedUnitCubeMesh, _sharedBurnAddMat);
            var burst = CreateVfxPart("BurstRing", root.transform, Vector3.zero, Quaternion.Euler(0f, 45f, 45f), Vector3.one * 0.6f, _sharedUnitCubeMesh, _sharedBurnAddMat);

            var mpb = new MaterialPropertyBlock();
            float dur = 0.32f;
            float t = 0f;
            while (t < dur && root != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                float ease = 1f - (1f - r) * (1f - r);

                if (_cachedMainCam != null)
                    root.transform.rotation = _cachedMainCam.transform.rotation;

                float crossLen = Mathf.Lerp(1.8f, 4.4f, ease);
                float crossThick = Mathf.Lerp(0.30f, 0.04f, r);
                slashA.transform.localScale = new Vector3(crossLen, crossThick, crossThick);
                slashB.transform.localScale = new Vector3(crossLen, crossThick, crossThick);
                burst.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 2.8f, ease);

                Color c = Color.Lerp(new Color(0.55f, 0.95f, 1.0f, 1.0f), new Color(0.68f, 0.25f, 1.0f, 0f), r);
                SetColorBlock(slashA, mpb, c);
                SetColorBlock(slashB, mpb, c);
                SetColorBlock(burst, mpb, new Color(1.0f, 0.88f, 0.35f, (1f - r) * 0.85f));
                yield return null;
            }

            if (root != null) Destroy(root);
        }

        private void ClearBurnEffect()
        {
            _burnTimer = 0f;
            _burnDps = 0f;
            _burnTickAccum = 0f;
            if (_burnVfxRoot != null)
                _burnVfxRoot.SetActive(false);
        }

        private void UpdateBurnEffect()
        {
            if (_burnTimer <= 0f)
            {
                if (_burnVfxRoot != null && _burnVfxRoot.activeSelf)
                    ClearBurnEffect();
                return;
            }

            _burnTimer -= Time.deltaTime;
            _burnTickAccum += Time.deltaTime;

            while (_burnTickAccum >= 0.5f && !_isDead)
            {
                _burnTickAccum -= 0.5f;
                TakeDamage(_burnDps * 0.5f, true);
            }

            if (_isDead || _burnVfxRoot == null) return;

            if (_burnMpb == null) _burnMpb = new MaterialPropertyBlock();
            float fade = Mathf.Clamp01(_burnTimer / 0.45f);
            float scaleMul = enemyType == EnemyType.OneHornDemon ? 1.24f : 1.0f;
            float time = Time.time;

            // 3 lưỡi lửa bập bùng quanh thân quái
            if (_burnFlameTransforms != null && _burnFlameRenderers != null)
            {
                for (int i = 0; i < _burnFlameTransforms.Length; i++)
                {
                    Transform ft = _burnFlameTransforms[i];
                    MeshRenderer mr = _burnFlameRenderers[i];
                    if (ft == null || mr == null) continue;

                    float wave = Mathf.Sin(time * 16f + i * 2.1f);
                    float sH = (0.86f + wave * 0.18f) * scaleMul * Mathf.Lerp(0.45f, 1.0f, fade);
                    float sW = (0.90f - wave * 0.08f) * scaleMul * Mathf.Lerp(0.55f, 1.0f, fade);

                    if (i == 0)
                    {
                        ft.localScale = new Vector3(1.22f * sW, 1.90f * sH, 1.22f * sW);
                        ft.localRotation = Quaternion.Euler(wave * 5f, time * 55f, Mathf.Cos(time * 12f) * 5f);
                        SetColorBlock(mr, _burnMpb, Color.Lerp(new Color(0.92f, 0.18f, 0.03f, 0.72f * fade), new Color(1.0f, 0.34f, 0.06f, 0.84f * fade), 0.5f + 0.5f * wave));
                    }
                    else if (i == 1)
                    {
                        ft.localScale = new Vector3(0.74f * sW, 1.48f * sH, 0.74f * sW);
                        ft.localRotation = Quaternion.Euler(-wave * 6f, -time * 75f, 0f);
                        SetColorBlock(mr, _burnMpb, new Color(1.0f, 0.76f, 0.20f, 0.90f * fade));
                    }
                    else
                    {
                        ft.localScale = new Vector3(0.58f * sW, 1.18f * sH, 0.58f * sW);
                        ft.localRotation = Quaternion.Euler(10f + wave * 6f, time * 40f, -16f);
                        SetColorBlock(mr, _burnMpb, new Color(1.0f, 0.44f, 0.08f, 0.80f * fade));
                    }
                }
            }

            // 3 tàn lửa xoáy bay lên liên tục
            if (_burnEmberTransforms != null && _burnEmberRenderers != null)
            {
                for (int i = 0; i < _burnEmberTransforms.Length; i++)
                {
                    Transform et = _burnEmberTransforms[i];
                    MeshRenderer mr = _burnEmberRenderers[i];
                    if (et == null || mr == null) continue;

                    float life = Mathf.Repeat(time * 1.35f + _burnEmberPhases[i], 1f);
                    float ang = time * 3.8f + _burnEmberPhases[i] * Mathf.PI * 2f;
                    float rad = Mathf.Lerp(0.45f, 0.22f, life) * scaleMul;
                    et.localPosition = new Vector3(Mathf.Cos(ang) * rad, Mathf.Lerp(0.45f, 2.35f, life) * scaleMul, Mathf.Sin(ang) * rad);
                    et.localScale = Vector3.one * (Mathf.Lerp(0.18f, 0.04f, life) * scaleMul);
                    SetColorBlock(mr, _burnMpb, new Color(1.0f, Mathf.Lerp(0.85f, 0.35f, life), 0.14f, (1f - life) * fade));
                }
            }
        }

        private void BuildBurnVfx()
        {
            EnsureSharedEnemyVfxAssets();

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i);
                if (c.name == "__EnemyBurnVFX")
                {
                    if (Application.isPlaying) Destroy(c.gameObject);
                    else DestroyImmediate(c.gameObject);
                }
            }

            _burnVfxRoot = new GameObject("__EnemyBurnVFX");
            _burnVfxRoot.transform.SetParent(transform, false);

            float scaleMul = enemyType == EnemyType.OneHornDemon ? 1.24f : 1.0f;

            _burnFlameTransforms = new Transform[3];
            _burnFlameRenderers = new MeshRenderer[3];

            var mr0 = CreateVfxPart("BurnFlameOuter", _burnVfxRoot.transform, new Vector3(0f, 0.45f * scaleMul, 0f), Quaternion.identity, Vector3.one, _sharedBurnFlameMesh, _sharedBurnAlphaMat);
            var mr1 = CreateVfxPart("BurnFlameCore", _burnVfxRoot.transform, new Vector3(0f, 0.55f * scaleMul, 0.04f), Quaternion.identity, Vector3.one, _sharedBurnFlameMesh, _sharedBurnAddMat);
            var mr2 = CreateVfxPart("BurnFlameSide", _burnVfxRoot.transform, new Vector3(-0.24f * scaleMul, 0.78f * scaleMul, -0.04f), Quaternion.Euler(12f, 24f, -16f), Vector3.one, _sharedBurnFlameMesh, _sharedBurnAddMat);

            _burnFlameTransforms[0] = mr0.transform; _burnFlameRenderers[0] = mr0;
            _burnFlameTransforms[1] = mr1.transform; _burnFlameRenderers[1] = mr1;
            _burnFlameTransforms[2] = mr2.transform; _burnFlameRenderers[2] = mr2;

            _burnEmberTransforms = new Transform[3];
            _burnEmberRenderers = new MeshRenderer[3];
            _burnEmberPhases = new float[] { 0.0f, 0.33f, 0.67f };
            for (int i = 0; i < 3; i++)
            {
                var emr = CreateVfxPart($"BurnEmber_{i}", _burnVfxRoot.transform, Vector3.up, Quaternion.identity, Vector3.one * 0.14f, _sharedUnitCubeMesh, _sharedBurnAddMat);
                _burnEmberTransforms[i] = emr.transform;
                _burnEmberRenderers[i] = emr;
            }

            _burnVfxRoot.SetActive(_burnTimer > 0f);
        }

        private void BuildHpBar()
        {
            EnsureSharedEnemyVfxAssets();

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i);
                if (c.name == "__EnemyHpBar")
                {
                    if (Application.isPlaying) Destroy(c.gameObject);
                    else DestroyImmediate(c.gameObject);
                }
            }

            float barY = enemyType == EnemyType.AncientDragonBoss ? 9.40f
                       : (IsBoss ? 6.30f
                       : (enemyType == EnemyType.MagmaGolem ? 3.65f
                       : (enemyType == EnemyType.AshenWraith ? 3.45f
                       : (enemyType == EnemyType.AbyssalScorpion ? 2.55f
                       : (enemyType == EnemyType.OneHornDemon ? 3.50f
                       : (enemyType == EnemyType.FlowerFlamethrower ? 2.70f : 2.65f))))));

            var rootGo = new GameObject("__EnemyHpBar");
            rootGo.transform.SetParent(transform, false);
            rootGo.transform.localPosition = new Vector3(0f, barY, 0f);
            if (IsBoss)
                rootGo.transform.localScale = Vector3.one * (enemyType == EnemyType.AncientDragonBoss ? 2.0f : 1.55f);
            _hpBarRoot = rootGo.transform;

            if (_hpMpb == null) _hpMpb = new MaterialPropertyBlock();

            var frameMr = CreateVfxPart("HpFrame", _hpBarRoot, new Vector3(0f, 0f, 0.020f), Quaternion.identity, new Vector3(1.58f, 0.24f, 0.02f), _sharedUnitCubeMesh, _sharedHpUnlitMat);
            SetColorBlock(frameMr, _hpMpb, new Color(0.08f, 0.08f, 0.11f, 1f));

            var bgMr = CreateVfxPart("HpBg", _hpBarRoot, new Vector3(0f, 0f, 0.00f), Quaternion.identity, new Vector3(1.48f, 0.16f, 0.015f), _sharedUnitCubeMesh, _sharedHpUnlitMat);
            SetColorBlock(bgMr, _hpMpb, new Color(0.24f, 0.06f, 0.07f, 1f));

            _hpGhostMr = CreateVfxPart("HpGhostFill", _hpBarRoot, new Vector3(0f, 0f, -0.015f), Quaternion.identity, new Vector3(HpBarWidth, HpBarHeight, 0.014f), _sharedUnitCubeMesh, _sharedHpUnlitMat);
            _hpGhostTr = _hpGhostMr.transform;
            SetColorBlock(_hpGhostMr, _hpMpb, new Color(1.0f, 0.82f, 0.28f, 1f));

            _hpFillMr = CreateVfxPart("HpFill", _hpBarRoot, new Vector3(0f, 0f, -0.030f), Quaternion.identity, new Vector3(HpBarWidth, HpBarHeight, 0.014f), _sharedUnitCubeMesh, _sharedHpUnlitMat);
            _hpFillTr = _hpFillMr.transform;
            SetColorBlock(_hpFillMr, _hpMpb, new Color(0.95f, 0.18f, 0.16f, 1f));

            _hpBurnIconMr = CreateVfxPart("BurnIcon", _hpBarRoot, new Vector3(-0.92f, 0f, -0.020f), Quaternion.Euler(0f, 0f, 45f), new Vector3(0.17f, 0.17f, 0.03f), _sharedUnitCubeMesh, _sharedHpUnlitMat);
            _hpBurnIconTr = _hpBurnIconMr.transform;
            _hpBurnIconTr.gameObject.SetActive(false);

            var textGo = new GameObject("HpText");
            textGo.transform.SetParent(_hpBarRoot, false);
            textGo.transform.localPosition = new Vector3(0f, 0.15f, -0.032f);
            _hpTextMesh = textGo.AddComponent<TextMesh>();
            if (_hpTextMesh.font == null)
                _hpTextMesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _hpTextMesh.anchor = TextAnchor.LowerCenter;
            _hpTextMesh.alignment = TextAlignment.Center;
            _hpTextMesh.fontSize = 36;
            _hpTextMesh.characterSize = 0.042f;
            _hpTextMesh.fontStyle = FontStyle.Bold;
            _hpTextMesh.color = Color.white;
            var tmr = textGo.GetComponent<MeshRenderer>();
            if (tmr != null)
            {
                tmr.shadowCastingMode = ShadowCastingMode.Off;
                tmr.receiveShadows = false;
            }

            _lastDisplayedHp = -1;
            _lastDisplayedBurn = false;
            _lastDisplayedSwordStacks = 0;
            rootGo.SetActive(false);
            UpdateHpBar(true);
        }

        private void UpdateHpBar(bool forceImmediate)
        {
            if (_hpBarRoot == null) return;

            if (!ShouldShowHealthBar)
            {
                if (_hpBarRoot.gameObject.activeSelf)
                    _hpBarRoot.gameObject.SetActive(false);
                return;
            }

            if (_cachedMainCam == null)
                _cachedMainCam = Camera.main;

            if (_cachedMainCam != null)
            {
                Vector3 camDiff = _cachedMainCam.transform.position - transform.position;
                float maxViewDist = IsBoss ? 110f : 42f;
                bool inRange = camDiff.sqrMagnitude <= maxViewDist * maxViewDist;
                if (_hpBarRoot.gameObject.activeSelf != inRange)
                    _hpBarRoot.gameObject.SetActive(inRange);
                if (!inRange) return;

                _hpBarRoot.rotation = _cachedMainCam.transform.rotation;
            }
            else if (!_hpBarRoot.gameObject.activeSelf)
            {
                _hpBarRoot.gameObject.SetActive(true);
            }

            float targetRatio = maxHp > 0.001f ? Mathf.Clamp01(currentHp / maxHp) : 0f;
            if (forceImmediate || _displayHpRatio < targetRatio)
                _displayHpRatio = targetRatio;
            else if (_displayHpRatio > targetRatio)
                _displayHpRatio = Mathf.MoveTowards(_displayHpRatio, targetRatio, 1.35f * Time.deltaTime);

            if (_hpMpb == null) _hpMpb = new MaterialPropertyBlock();
            bool isBurning = _burnTimer > 0f;
            int swordStacks = _swordMarkTimer > 0f ? _swordMarkStacks : 0;
            bool hasSwordMark = swordStacks > 0;
            bool showIcon = isBurning || hasSwordMark;

            if (_hpFillTr != null && _hpFillMr != null)
            {
                float fillW = Mathf.Max(0.0001f, HpBarWidth * targetRatio);
                _hpFillTr.localScale = new Vector3(targetRatio > 0.001f ? fillW : 0f, HpBarHeight, 0.014f);
                _hpFillTr.localPosition = new Vector3(-HpBarWidth * 0.5f + fillW * 0.5f, 0f, -0.030f);

                Color fillCol = isBurning
                    ? Color.Lerp(new Color(1.0f, 0.38f, 0.06f, 1f), new Color(1.0f, 0.72f, 0.16f, 1f), 0.5f + 0.5f * Mathf.Sin(Time.time * 14f))
                    : hasSwordMark
                    ? Color.Lerp(new Color(0.85f, 0.16f, 0.42f, 1f), new Color(0.55f, 0.35f, 0.98f, 1f), 0.5f + 0.5f * Mathf.Sin(Time.time * 10f))
                    : new Color(0.95f, 0.18f, 0.16f, 1f);
                SetColorBlock(_hpFillMr, _hpMpb, fillCol);
            }

            if (_hpGhostTr != null)
            {
                float ghostW = Mathf.Max(0.0001f, HpBarWidth * _displayHpRatio);
                _hpGhostTr.localScale = new Vector3(_displayHpRatio > 0.001f ? ghostW : 0f, HpBarHeight, 0.014f);
                _hpGhostTr.localPosition = new Vector3(-HpBarWidth * 0.5f + ghostW * 0.5f, 0f, -0.015f);
            }

            if (_hpBurnIconTr != null && _hpBurnIconMr != null)
            {
                if (_hpBurnIconTr.gameObject.activeSelf != showIcon)
                    _hpBurnIconTr.gameObject.SetActive(showIcon);
                if (showIcon)
                {
                    float pulse = 1f + Mathf.Sin(Time.time * 16f) * 0.18f;
                    _hpBurnIconTr.localScale = new Vector3(0.17f * pulse, 0.17f * pulse, 0.03f);
                    Color iconCol = isBurning
                        ? Color.Lerp(new Color(1.0f, 0.42f, 0.08f, 1f), new Color(1.0f, 0.88f, 0.24f, 1f), 0.5f + 0.5f * Mathf.Sin(Time.time * 12f))
                        : Color.Lerp(new Color(0.28f, 0.85f, 1.0f, 1f), new Color(0.72f, 0.32f, 1.0f, 1f), 0.5f + 0.5f * Mathf.Sin(Time.time * 12f));
                    SetColorBlock(_hpBurnIconMr, _hpMpb, iconCol);
                }
            }

            int hpInt = Mathf.CeilToInt(currentHp);
            int maxInt = Mathf.CeilToInt(maxHp);
            bool curEn = GameSettingsManager.IsEnglish;
            if (_hpTextMesh != null && (hpInt != _lastDisplayedHp || isBurning != _lastDisplayedBurn || swordStacks != _lastDisplayedSwordStacks || curEn != _lastDisplayedEnglish || forceImmediate))
            {
                _lastDisplayedHp = hpInt;
                _lastDisplayedBurn = isBurning;
                _lastDisplayedSwordStacks = swordStacks;
                _lastDisplayedEnglish = curEn;

                if (isBurning && hasSwordMark)
                {
                    _hpTextMesh.text = curEn ? $"{hpInt:N0}/{maxInt:N0} [BURN|MARK x{swordStacks}]" : $"{hpInt:N0}/{maxInt:N0} [CHÁY|KIẾM x{swordStacks}]";
                    _hpTextMesh.color = new Color(1.0f, 0.82f, 0.32f, 1f);
                }
                else if (isBurning)
                {
                    _hpTextMesh.text = curEn ? $"{hpInt:N0}/{maxInt:N0} [BURN]" : $"{hpInt:N0}/{maxInt:N0} [CHÁY]";
                    _hpTextMesh.color = new Color(1.0f, 0.82f, 0.32f, 1f);
                }
                else if (hasSwordMark)
                {
                    _hpTextMesh.text = curEn ? $"{hpInt:N0}/{maxInt:N0} [MARK x{swordStacks}]" : $"{hpInt:N0}/{maxInt:N0} [KIẾM x{swordStacks}]";
                    _hpTextMesh.color = new Color(0.62f, 0.90f, 1.0f, 1f);
                }
                else
                {
                    _hpTextMesh.text = $"{hpInt:N0}/{maxInt:N0}";
                    _hpTextMesh.color = Color.white;
                }
            }
        }

        private static void EnsureSharedEnemyVfxAssets()
        {
            if (_sharedUnitCubeMesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _sharedUnitCubeMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                DestroyImmediate(tmp);
            }

            if (_sharedBurnFlameMesh == null)
                _sharedBurnFlameMesh = BuildBurnFlameMesh();

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (_sharedBurnAlphaMat == null)
                _sharedBurnAlphaMat = CreateSharedUnlitMat(unlit, true, false);
            if (_sharedBurnAddMat == null)
                _sharedBurnAddMat = CreateSharedUnlitMat(unlit, true, true);
            if (_sharedHpUnlitMat == null)
                _sharedHpUnlitMat = CreateSharedUnlitMat(unlit, false, false);
        }

        private static Mesh BuildBurnFlameMesh()
        {
            const int levels = 3;
            float[] yVals = { 0.00f, 0.24f, 0.62f, 1.00f };
            float[] rVals = { 0.36f, 0.48f, 0.26f, 0.00f };
            float[] twistDeg = { 0f, 18f, 36f, 54f };

            var verts = new Vector3[(levels + 1) * 4];
            var tris = new int[levels * 24];

            for (int l = 0; l <= levels; l++)
            {
                float y = yVals[l];
                float r = rVals[l];
                float twist = twistDeg[l] * Mathf.Deg2Rad;
                int vi = l * 4;
                for (int k = 0; k < 4; k++)
                {
                    float ang = twist + k * (Mathf.PI * 0.5f);
                    verts[vi + k] = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
                }
            }

            int ti = 0;
            for (int l = 0; l < levels; l++)
            {
                int a = l * 4;
                int b = (l + 1) * 4;
                for (int k = 0; k < 4; k++)
                {
                    int kNext = (k + 1) & 3;
                    tris[ti++] = a + k;
                    tris[ti++] = b + k;
                    tris[ti++] = b + kNext;

                    tris[ti++] = a + k;
                    tris[ti++] = b + kNext;
                    tris[ti++] = a + kNext;
                }
            }

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                if (float.IsNaN(v.x) || float.IsInfinity(v.x) ||
                    float.IsNaN(v.y) || float.IsInfinity(v.y) ||
                    float.IsNaN(v.z) || float.IsInfinity(v.z))
                    verts[i] = Vector3.zero;
            }

            var mesh = new Mesh { name = "EnemyBurnFlameMesh" };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Material CreateSharedUnlitMat(Shader shader, bool transparent, bool additive)
        {
            var mat = new Material(shader);
            if (transparent)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", additive ? 2f : 0f);
                mat.SetInt("_Cull", (int)CullMode.Off);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                mat.SetInt("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent + (additive ? 1 : 0);
            }
            else
            {
                mat.SetFloat("_Surface", 0f);
                mat.SetInt("_Cull", (int)CullMode.Back);
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.SetInt("_ZWrite", 1);
                mat.renderQueue = (int)RenderQueue.Geometry;
            }
            mat.SetColor(BaseColorId, Color.white);
            mat.color = Color.white;
            return mat;
        }

        private static MeshRenderer CreateVfxPart(string name, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 localScale, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return mr;
        }

        private static void SetColorBlock(Renderer r, MaterialPropertyBlock mpb, Color col)
        {
            if (r == null) return;
            mpb.SetColor(BaseColorId, col);
            mpb.SetColor(ColorId, col);
            r.SetPropertyBlock(mpb);
        }

        #endregion

        #region Enemy Skills & Attacks

        private IEnumerator PerformAttackRoutine()
        {
            _isAttacking = true;
            switch (enemyType)
            {
                case EnemyType.ArmoredSkeleton:
                    yield return StartCoroutine(SkeletonSlashAttack());
                    break;
                case EnemyType.OneHornDemon:
                    yield return StartCoroutine(DemonHornLightningAttack());
                    break;
                case EnemyType.FlowerFlamethrower:
                    yield return StartCoroutine(FlowerFlamethrowerAttack());
                    break;
                case EnemyType.AncientDragonBoss:
                    yield return StartCoroutine(DragonBossAttackRoutine());
                    break;
                case EnemyType.SkeletonLordBoss:
                    yield return StartCoroutine(SkeletonLordBossAttackRoutine());
                    break;
                case EnemyType.ThunderDemonBoss:
                    yield return StartCoroutine(ThunderDemonBossAttackRoutine());
                    break;
                case EnemyType.InfernoFloraBoss:
                    yield return StartCoroutine(InfernoFloraBossAttackRoutine());
                    break;
                case EnemyType.MagmaGolem:
                    yield return StartCoroutine(MagmaGolemQuakeSlamAttack());
                    break;
                case EnemyType.AbyssalScorpion:
                    yield return StartCoroutine(AbyssalScorpionVenomAttack());
                    break;
                case EnemyType.AshenWraith:
                    yield return StartCoroutine(AshenWraithScytheWaveAttack());
                    break;
                case EnemyType.ColossusTitanBoss:
                    yield return StartCoroutine(ColossusTitanBossAttackRoutine());
                    break;
                case EnemyType.ScorpionEmperorBoss:
                    yield return StartCoroutine(ScorpionEmperorBossAttackRoutine());
                    break;
                case EnemyType.ReaperArchonBoss:
                    yield return StartCoroutine(ReaperArchonBossAttackRoutine());
                    break;
            }
            _isAttacking = false;
        }

        private IEnumerator SkeletonSlashAttack()
        {
            ProceduralSfxManager.PlayMobSkeletonClang(transform.position);
            float t = 0f;
            while (t < 0.25f)
            {
                t += Time.deltaTime;
                if (_rightArmPivot != null)
                    _rightArmPivot.localRotation = Quaternion.Euler(Mathf.Lerp(-110f, 45f, t / 0.25f), 0f, 0f);
                yield return null;
            }
            if (_player != null && Vector3.Distance(transform.position, _player.position) <= attackRange + 0.8f)
            {
                DealDamageToPlayer(18f);
            }
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
        }

        private IEnumerator DemonHornLightningAttack()
        {
            // Quỷ 1 sừng tụ điện ở đầu sừng trong 0.45s rồi bắn tia sét zigzag thẳng từ sừng tới Player!
            Vector3 hornPos = _hornTip != null ? _hornTip.position : (transform.position + Vector3.up * 2.5f);
            GameObject chargeBall = CreateEmissiveCube("HornCharge", hornPos, Vector3.one * 0.35f, new Color(0.35f, 0.90f, 1.0f), new Color(1.0f, 3.2f, 4.0f));

            float chargeTime = 0.45f;
            float t = 0f;
            while (t < chargeTime)
            {
                t += Time.deltaTime;
                if (_player != null)
                {
                    Vector3 look = _player.position - transform.position;
                    look.y = 0f;
                    if (look.sqrMagnitude > 0.01f)
                        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look.normalized), 10f * Time.deltaTime);
                }
                if (chargeBall != null && _hornTip != null)
                {
                    chargeBall.transform.position = _hornTip.position;
                    chargeBall.transform.localScale = Vector3.one * Mathf.Lerp(0.25f, 0.72f, t / chargeTime);
                }
                yield return null;
            }
            if (chargeBall != null) Destroy(chargeBall);

            // Bắn tia sét zigzag từ đầu sừng tới vị trí Player
            Vector3 startPos = _hornTip != null ? _hornTip.position : (transform.position + Vector3.up * 2.5f);
            Vector3 targetPos = _player != null ? (_player.position + Vector3.up * 1.1f) : (startPos + transform.forward * 10f);

            ProceduralSfxManager.PlayMobThunderZap(transform.position);
            List<GameObject> boltSegments = SpawnZigzagLightning(startPos, targetPos);
            if (_player != null && Vector3.Distance(_player.position, targetPos) < 2.2f)
                DealDamageToPlayer(24f);

            yield return new WaitForSeconds(0.28f);
            foreach (var seg in boltSegments)
                if (seg != null) Destroy(seg);
        }

        private List<GameObject> SpawnZigzagLightning(Vector3 start, Vector3 end)
        {
            var list = new List<GameObject>();
            int segments = 8;
            Vector3 prev = start;
            for (int i = 1; i <= segments; i++)
            {
                float r = (float)i / segments;
                Vector3 next = Vector3.Lerp(start, end, r);
                if (i < segments)
                    next += new Vector3(Random.Range(-0.55f, 0.55f), Random.Range(-0.4f, 0.4f), Random.Range(-0.55f, 0.55f));

                Vector3 mid = (prev + next) * 0.5f;
                float len = Vector3.Distance(prev, next);
                var seg = CreateEmissiveCube($"LightningSeg_{i}", mid, new Vector3(0.16f, 0.16f, len + 0.08f),
                    new Color(0.55f, 0.95f, 1.0f), new Color(1.4f, 3.6f, 4.5f));
                seg.transform.LookAt(next);
                list.Add(seg);
                prev = next;
            }
            return list;
        }

        private IEnumerator FlowerFlamethrowerAttack()
        {
            // Bông hoa hình người giơ súng phun lửa và phun luồng lửa liên tục trong 1.1s về phía Player!
            ProceduralSfxManager.PlayMobFlameSpray(transform.position);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-85f, 0f, 0f);

            float sprayDur = 1.1f;
            float elapsed = 0f;
            float flameTimer = 0f;
            float dmgTick = 0f;

            while (elapsed < sprayDur)
            {
                elapsed += Time.deltaTime;
                flameTimer += Time.deltaTime;
                dmgTick += Time.deltaTime;

                if (_player != null)
                {
                    Vector3 look = _player.position - transform.position;
                    look.y = 0f;
                    if (look.sqrMagnitude > 0.01f)
                        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look.normalized), 8f * Time.deltaTime);
                }

                if (flameTimer >= 0.06f)
                {
                    flameTimer = 0f;
                    Vector3 nozzle = _flamethrowerNozzle != null ? _flamethrowerNozzle.position : (transform.position + transform.forward * 1.2f + Vector3.up * 1.2f);
                    StartCoroutine(FireStreamParticleRoutine(nozzle, transform.forward));
                }

                if (dmgTick >= 0.35f)
                {
                    dmgTick = 0f;
                    if (_player != null)
                    {
                        Vector3 toP = _player.position - transform.position;
                        if (toP.magnitude <= attackRange + 1.0f && Vector3.Dot(transform.forward, toP.normalized) > 0.65f)
                            DealDamageToPlayer(9f);
                    }
                }

                yield return null;
            }

            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-25f, 0f, 0f);
        }

        private IEnumerator FireStreamParticleRoutine(Vector3 start, Vector3 forward)
        {
            Vector3 spread = new Vector3(Random.Range(-0.18f, 0.18f), Random.Range(-0.10f, 0.16f), Random.Range(-0.18f, 0.18f));
            Vector3 dir = (forward + spread).normalized;
            var flame = CreateEmissiveCube("FlamePuff", start, Vector3.one * 0.28f,
                new Color(1.0f, 0.45f, 0.08f), new Color(3.6f, 1.3f, 0.15f));

            float dur = 0.55f;
            float t = 0f;
            while (t < dur && flame != null)
            {
                t += Time.deltaTime;
                float r = t / dur;
                flame.transform.position += dir * 15f * Time.deltaTime + Vector3.up * 1.2f * Time.deltaTime;
                flame.transform.localScale = Vector3.one * Mathf.Lerp(0.28f, 0.95f, r);
                flame.transform.Rotate(240f * Time.deltaTime, 180f * Time.deltaTime, 0f);
                yield return null;
            }
            if (flame != null) Destroy(flame);
        }

        #endregion

        #region Procedural 3D Enemy Models

        private void BuildEnemyVisual()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i);
                if (c.name == "__EnemyBody" || c.name == "__EnemyHpBar" || c.name == "__EnemyBurnVFX" || c.name == "__EnemySwordMarkVFX")
                {
                    if (Application.isPlaying) Destroy(c.gameObject);
                    else DestroyImmediate(c.gameObject);
                }
            }
            _burnVfxRoot = null;
            _swordMarkVfxRoot = null;
            _hpBarRoot = null;

            _bodyRoot = new GameObject("__EnemyBody").transform;
            _bodyRoot.SetParent(transform, false);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            switch (enemyType)
            {
                case EnemyType.ArmoredSkeleton:
                    BuildArmoredSkeleton(urpLit);
                    break;
                case EnemyType.OneHornDemon:
                    BuildOneHornDemon(urpLit);
                    break;
                case EnemyType.FlowerFlamethrower:
                    BuildFlowerFlamethrower(urpLit);
                    break;
                case EnemyType.AncientDragonBoss:
                    BuildAncientDragonBoss(urpLit);
                    break;
                case EnemyType.SkeletonLordBoss:
                    BuildSkeletonLordBoss(urpLit);
                    break;
                case EnemyType.ThunderDemonBoss:
                    BuildThunderDemonBoss(urpLit);
                    break;
                case EnemyType.InfernoFloraBoss:
                    BuildInfernoFloraBoss(urpLit);
                    break;
                case EnemyType.MagmaGolem:
                    BuildMagmaGolem(urpLit);
                    break;
                case EnemyType.AbyssalScorpion:
                    BuildAbyssalScorpion(urpLit);
                    break;
                case EnemyType.AshenWraith:
                    BuildAshenWraith(urpLit);
                    break;
                case EnemyType.ColossusTitanBoss:
                    BuildColossusTitanBoss(urpLit);
                    break;
                case EnemyType.ScorpionEmperorBoss:
                    BuildScorpionEmperorBoss(urpLit);
                    break;
                case EnemyType.ReaperArchonBoss:
                    BuildReaperArchonBoss(urpLit);
                    break;
            }

            BuildHpBar();
        }

        private void BuildArmoredSkeleton(Shader shader)
        {
            EnsureBossSharedMeshes();
            Material boneMat = MakeMat(shader, new Color(0.94f, 0.92f, 0.86f), null, 0.05f, 0.24f, PbrSurfaceKind.RoughStone);
            Material darkBoneMat = MakeMat(shader, new Color(0.14f, 0.12f, 0.18f), null, 0f, 0.12f);
            Material ironMat = MakeMat(shader, new Color(0.46f, 0.52f, 0.62f), null, 0.84f, 0.70f, PbrSurfaceKind.ForgedMetal);
            Material ironTrimMat = MakeMat(shader, new Color(0.94f, 0.76f, 0.26f), new Color(0.28f, 0.18f, 0.02f), 0.88f, 0.76f, PbrSurfaceKind.ForgedMetal);
            Material eyeGlowMat = MakeMat(shader, new Color(0.24f, 0.95f, 0.48f), new Color(0.28f, 1.35f, 0.50f), 0f, 0.45f);
            Material footRingMat = MakeMat(shader, new Color(0.18f, 0.82f, 0.42f), new Color(0.10f, 0.48f, 0.22f), 0f, 0.3f);
            Material bladeEdgeMat = MakeMat(shader, new Color(0.68f, 0.92f, 0.84f), new Color(0.16f, 0.65f, 0.38f), 0.78f, 0.78f);

            _bodyRoot.localScale = Vector3.one * 1.14f;

            // Vòng hồn lục dịu dưới chân (không dùng HDR cao để tránh nổ Bloom trắng)
            MakeMeshPart("SkelFootRing", _bodyRoot, _bossRingMesh, new Vector3(0f, 0.04f, 0f), Quaternion.identity, new Vector3(0.86f, 1f, 0.86f), footRingMat);

            // Chân xương + ủng giáp sắt bóng kim loại
            _leftLegPivot = MakePivot("Leg_L", _bodyRoot, new Vector3(-0.18f, 0.82f, 0f));
            MakePart("BoneLeg_L", _leftLegPivot, new Vector3(0f, -0.25f, 0f), new Vector3(0.14f, 0.50f, 0.14f), boneMat);
            MakePart("Boot_L", _leftLegPivot, new Vector3(0f, -0.62f, 0.03f), new Vector3(0.23f, 0.35f, 0.28f), ironMat);
            MakePart("KneeGuard_L", _leftLegPivot, new Vector3(0f, -0.44f, 0.13f), new Vector3(0.18f, 0.12f, 0.08f), ironTrimMat);

            _rightLegPivot = MakePivot("Leg_R", _bodyRoot, new Vector3(0.18f, 0.82f, 0f));
            MakePart("BoneLeg_R", _rightLegPivot, new Vector3(0f, -0.25f, 0f), new Vector3(0.14f, 0.50f, 0.14f), boneMat);
            MakePart("Boot_R", _rightLegPivot, new Vector3(0f, -0.62f, 0.03f), new Vector3(0.23f, 0.35f, 0.28f), ironMat);
            MakePart("KneeGuard_R", _rightLegPivot, new Vector3(0f, -0.44f, 0.13f), new Vector3(0.18f, 0.12f, 0.08f), ironTrimMat);

            // Xương sống + Giáp ngực sắt + Huy hiệu hồn lục + Đai vàng
            MakePart("Spine", _bodyRoot, new Vector3(0f, 1.18f, 0f), new Vector3(0.22f, 0.72f, 0.18f), boneMat);
            MakePart("ChestArmor", _bodyRoot, new Vector3(0f, 1.24f, 0f), new Vector3(0.68f, 0.58f, 0.40f), ironMat);
            MakePart("ArmorTrim", _bodyRoot, new Vector3(0f, 1.24f, 0.21f), new Vector3(0.42f, 0.12f, 0.04f), ironTrimMat);
            MakePart("ChestSoulGem", _bodyRoot, new Vector3(0f, 1.32f, 0.22f), new Vector3(0.14f, 0.14f, 0.05f), eyeGlowMat);

            // Đầu sọ + Mũ giáp sắt có chóp gai nhọn + che tai + Mắt hồn lục rực sáng
            Transform skull = MakePart("Skull", _bodyRoot, new Vector3(0f, 1.84f, 0f), new Vector3(0.48f, 0.48f, 0.48f), boneMat).transform;
            MakePart("HelmetTop", skull, new Vector3(0f, 0.22f, -0.02f), new Vector3(0.56f, 0.22f, 0.56f), ironMat);
            MakeMeshPart("HelmetSpike", skull, _bossSpikeMesh, new Vector3(0f, 0.32f, 0f), Quaternion.identity, new Vector3(0.16f, 0.32f, 0.16f), ironTrimMat);
            MakePart("HelmetCrest", skull, new Vector3(0f, 0.34f, -0.04f), new Vector3(0.10f, 0.16f, 0.50f), ironTrimMat);
            MakePart("EarGuard_L", skull, new Vector3(-0.27f, 0.02f, 0f), new Vector3(0.08f, 0.26f, 0.18f), ironMat);
            MakePart("EarGuard_R", skull, new Vector3(0.27f, 0.02f, 0f), new Vector3(0.08f, 0.26f, 0.18f), ironMat);
            MakePart("EyeSocket_L", skull, new Vector3(-0.11f, 0.05f, 0.245f), new Vector3(0.12f, 0.10f, 0.02f), darkBoneMat);
            MakePart("EyeSocket_R", skull, new Vector3(0.11f, 0.05f, 0.245f), new Vector3(0.12f, 0.10f, 0.02f), darkBoneMat);
            MakePart("EyeGlow_L", skull, new Vector3(-0.11f, 0.05f, 0.256f), new Vector3(0.065f, 0.065f, 0.02f), eyeGlowMat);
            MakePart("EyeGlow_R", skull, new Vector3(0.11f, 0.05f, 0.256f), new Vector3(0.065f, 0.065f, 0.02f), eyeGlowMat);
            MakePart("NoseCavity", skull, new Vector3(0f, -0.03f, 0.248f), new Vector3(0.06f, 0.07f, 0.025f), darkBoneMat);
            MakePart("Jaw", skull, new Vector3(0f, -0.14f, 0.245f), new Vector3(0.25f, 0.06f, 0.02f), darkBoneMat);

            // Tay trái cầm Khiên sắt viền vàng + lõi hồn lục
            _leftArmPivot = MakePivot("Arm_L", _bodyRoot, new Vector3(-0.48f, 1.44f, 0f));
            MakePart("Pauldron_L", _leftArmPivot, new Vector3(0f, 0.06f, 0f), new Vector3(0.34f, 0.26f, 0.38f), ironMat);
            MakeMeshPart("PauldronSpike_L", _leftArmPivot, _bossSpikeMesh, new Vector3(-0.12f, 0.18f, 0f), Quaternion.Euler(0f, 0f, 22f), new Vector3(0.12f, 0.24f, 0.12f), ironTrimMat);
            MakePart("BoneArm_L", _leftArmPivot, new Vector3(0f, -0.28f, 0f), new Vector3(0.14f, 0.54f, 0.14f), boneMat);
            MakePart("Shield", _leftArmPivot, new Vector3(-0.14f, -0.46f, 0.18f), new Vector3(0.10f, 0.72f, 0.56f), ironMat);
            MakePart("ShieldRim", _leftArmPivot, new Vector3(-0.18f, -0.46f, 0.18f), new Vector3(0.05f, 0.76f, 0.60f), ironTrimMat);
            MakePart("ShieldEmblem", _leftArmPivot, new Vector3(-0.21f, -0.46f, 0.18f), new Vector3(0.04f, 0.24f, 0.20f), eyeGlowMat);

            // Tay phải cầm Kiếm vát kim cương sắc nhọn phát sáng!
            _rightArmPivot = MakePivot("Arm_R", _bodyRoot, new Vector3(0.48f, 1.44f, 0f));
            MakePart("Pauldron_R", _rightArmPivot, new Vector3(0f, 0.06f, 0f), new Vector3(0.34f, 0.26f, 0.38f), ironMat);
            MakeMeshPart("PauldronSpike_R", _rightArmPivot, _bossSpikeMesh, new Vector3(0.12f, 0.18f, 0f), Quaternion.Euler(0f, 0f, -22f), new Vector3(0.12f, 0.24f, 0.12f), ironTrimMat);
            MakePart("BoneArm_R", _rightArmPivot, new Vector3(0f, -0.28f, 0f), new Vector3(0.14f, 0.54f, 0.14f), boneMat);
            MakePart("SwordGuard", _rightArmPivot, new Vector3(0f, -0.56f, 0.24f), new Vector3(0.34f, 0.09f, 0.09f), ironTrimMat);
            MakeMeshPart("SwordBlade", _rightArmPivot, _bossBladeMesh, new Vector3(0f, -0.56f, 0.28f), Quaternion.identity, new Vector3(0.16f, 0.09f, 1.38f), bladeEdgeMat);
        }

        private void BuildOneHornDemon(Shader shader)
        {
            EnsureBossSharedMeshes();
            Material demonSkin = MakeMat(shader, new Color(0.68f, 0.12f, 0.24f), null, 0.12f, 0.30f, PbrSurfaceKind.RoughStone);
            Material demonNose = MakeMat(shader, new Color(0.52f, 0.08f, 0.18f), null, 0.1f, 0.25f);
            Material darkArmor = MakeMat(shader, new Color(0.18f, 0.11f, 0.28f), null, 0.72f, 0.58f, PbrSurfaceKind.ForgedMetal);
            Material hornLightningMat = MakeMat(shader, new Color(0.38f, 0.88f, 1.0f), new Color(0.35f, 1.15f, 1.55f), 0.2f, 0.80f);
            Material demonRingMat = MakeMat(shader, new Color(0.30f, 0.76f, 0.95f), new Color(0.14f, 0.45f, 0.65f), 0f, 0.3f);
            Material eyeMat = MakeMat(shader, new Color(1.0f, 0.90f, 0.22f), new Color(1.4f, 1.05f, 0.15f), 0f, 0.5f);
            Material fangMat = MakeMat(shader, new Color(0.98f, 0.96f, 0.90f), null, 0.1f, 0.4f);

            _bodyRoot.localScale = Vector3.one * 1.24f;

            // Vòng lôi điện dịu dưới chân
            MakeMeshPart("DemonFootRing", _bodyRoot, _bossRingMesh, new Vector3(0f, 0.04f, 0f), Quaternion.identity, new Vector3(0.94f, 1f, 0.94f), demonRingMat);

            _leftLegPivot = MakePivot("Leg_L", _bodyRoot, new Vector3(-0.22f, 0.84f, 0f));
            MakePart("DemonLeg_L", _leftLegPivot, new Vector3(0f, -0.42f, 0f), new Vector3(0.30f, 0.84f, 0.30f), darkArmor);

            _rightLegPivot = MakePivot("Leg_R", _bodyRoot, new Vector3(0.22f, 0.84f, 0f));
            MakePart("DemonLeg_R", _rightLegPivot, new Vector3(0f, -0.42f, 0f), new Vector3(0.30f, 0.84f, 0.30f), darkArmor);

            // Thân quỷ lực lưỡng + Giáp vai gắn gai + Ấn sét ngực + Áo choàng tối
            MakePart("DemonTorso", _bodyRoot, new Vector3(0f, 1.24f, 0f), new Vector3(0.84f, 0.86f, 0.48f), demonSkin);
            MakePart("DemonChestBand", _bodyRoot, new Vector3(0f, 1.34f, 0.02f), new Vector3(0.88f, 0.24f, 0.52f), darkArmor);
            MakePart("DemonChestSigil", _bodyRoot, new Vector3(0f, 1.34f, 0.28f), new Vector3(0.18f, 0.18f, 0.04f), hornLightningMat);
            MakePart("DemonBelt", _bodyRoot, new Vector3(0f, 0.90f, 0f), new Vector3(0.88f, 0.18f, 0.52f), darkArmor);
            MakePart("DemonCape", _bodyRoot, new Vector3(0f, 1.15f, -0.28f), new Vector3(0.76f, 1.18f, 0.08f), darkArmor);

            // Đầu Quỷ sắc nét + 1 SỪNG SÉT CHÓP NHỌN VÁT CONE GIỮA TRÁN + Quả cầu sét ở đỉnh sừng!
            Transform head = MakePart("DemonHead", _bodyRoot, new Vector3(0f, 1.94f, 0f), new Vector3(0.54f, 0.52f, 0.52f), demonSkin).transform;
            var earL = MakeMeshPart("DemonEar_L", head, _bossSpikeMesh, new Vector3(-0.28f, 0.04f, -0.02f), Quaternion.Euler(0f, 0f, 72f), new Vector3(0.12f, 0.24f, 0.10f), demonSkin);
            var earR = MakeMeshPart("DemonEar_R", head, _bossSpikeMesh, new Vector3(0.28f, 0.04f, -0.02f), Quaternion.Euler(0f, 0f, -72f), new Vector3(0.12f, 0.24f, 0.10f), demonSkin);
            _ = earL; _ = earR;

            MakePart("Brow_L", head, new Vector3(-0.14f, 0.13f, 0.265f), new Vector3(0.14f, 0.04f, 0.03f), darkArmor);
            MakePart("Brow_R", head, new Vector3(0.14f, 0.13f, 0.265f), new Vector3(0.14f, 0.04f, 0.03f), darkArmor);
            MakePart("Eye_L", head, new Vector3(-0.13f, 0.05f, 0.265f), new Vector3(0.11f, 0.07f, 0.03f), eyeMat);
            MakePart("Eye_R", head, new Vector3(0.13f, 0.05f, 0.265f), new Vector3(0.11f, 0.07f, 0.03f), eyeMat);
            MakePart("DemonNose", head, new Vector3(0f, -0.03f, 0.28f), new Vector3(0.08f, 0.08f, 0.06f), demonNose);
            MakePart("Mouth", head, new Vector3(0f, -0.14f, 0.265f), new Vector3(0.24f, 0.07f, 0.03f), darkArmor);
            MakePart("Fang_L", head, new Vector3(-0.08f, -0.12f, 0.278f), new Vector3(0.04f, 0.08f, 0.03f), fangMat);
            MakePart("Fang_R", head, new Vector3(0.08f, -0.12f, 0.278f), new Vector3(0.04f, 0.08f, 0.03f), fangMat);

            // Sừng Lôi Điện chóp nhọn sắc bén + vòng điện quanh gốc sừng + cầu sét phát sáng ở đỉnh
            MakeMeshPart("SingleHornSpike", head, _bossSpikeMesh, new Vector3(0f, 0.22f, 0.08f), Quaternion.Euler(14f, 0f, 0f), new Vector3(0.24f, 0.78f, 0.24f), hornLightningMat);
            MakeMeshPart("HornHaloRing", head, _bossRingMesh, new Vector3(0f, 0.44f, 0.14f), Quaternion.Euler(14f, 0f, 0f), new Vector3(0.26f, 1f, 0.26f), hornLightningMat);
            MakePrimitivePart("HornTipOrb", head, PrimitiveType.Sphere, new Vector3(0f, 0.96f, 0.26f), Quaternion.identity, Vector3.one * 0.16f, hornLightningMat);

            var tipObj = new GameObject("HornLightningTip");
            tipObj.transform.SetParent(head, false);
            tipObj.transform.localPosition = new Vector3(0f, 0.96f, 0.26f);
            _hornTip = tipObj.transform;

            _leftArmPivot = MakePivot("Arm_L", _bodyRoot, new Vector3(-0.58f, 1.54f, 0f));
            MakePart("DemonPauldron_L", _leftArmPivot, new Vector3(-0.04f, 0.06f, 0f), new Vector3(0.36f, 0.26f, 0.38f), darkArmor);
            MakeMeshPart("DemonSpike_L", _leftArmPivot, _bossSpikeMesh, new Vector3(-0.14f, 0.18f, 0f), Quaternion.Euler(0f, 0f, 28f), new Vector3(0.14f, 0.28f, 0.14f), hornLightningMat);
            MakePart("DemonArm_L", _leftArmPivot, new Vector3(0f, -0.34f, 0f), new Vector3(0.28f, 0.70f, 0.28f), demonSkin);
            MakePart("DemonBrace_L", _leftArmPivot, new Vector3(0f, -0.58f, 0f), new Vector3(0.32f, 0.14f, 0.32f), hornLightningMat);

            _rightArmPivot = MakePivot("Arm_R", _bodyRoot, new Vector3(0.58f, 1.54f, 0f));
            MakePart("DemonPauldron_R", _rightArmPivot, new Vector3(0.04f, 0.06f, 0f), new Vector3(0.36f, 0.26f, 0.38f), darkArmor);
            MakeMeshPart("DemonSpike_R", _rightArmPivot, _bossSpikeMesh, new Vector3(0.14f, 0.18f, 0f), Quaternion.Euler(0f, 0f, -28f), new Vector3(0.14f, 0.28f, 0.14f), hornLightningMat);
            MakePart("DemonArm_R", _rightArmPivot, new Vector3(0f, -0.34f, 0f), new Vector3(0.28f, 0.70f, 0.28f), demonSkin);
            MakePart("DemonBrace_R", _rightArmPivot, new Vector3(0f, -0.58f, 0f), new Vector3(0.32f, 0.14f, 0.32f), hornLightningMat);
        }

        private void BuildFlowerFlamethrower(Shader shader)
        {
            EnsureBossSharedMeshes();
            Material stemGreen = MakeMat(shader, new Color(0.22f, 0.68f, 0.24f), null, 0f, 0.22f, PbrSurfaceKind.OrganicBark);
            Material leafDark = MakeMat(shader, new Color(0.14f, 0.48f, 0.16f), null, 0f, 0.18f, PbrSurfaceKind.OrganicBark);
            Material centerYellow = MakeMat(shader, new Color(1.0f, 0.86f, 0.22f), new Color(0.35f, 0.24f, 0.02f), 0f, 0.22f);
            Material noseOrange = MakeMat(shader, new Color(0.95f, 0.58f, 0.14f), null, 0f, 0.25f);
            Material petalPink = MakeMat(shader, new Color(1.0f, 0.34f, 0.62f), new Color(0.28f, 0.06f, 0.14f), 0f, 0.28f);
            Material petalOrange = MakeMat(shader, new Color(1.0f, 0.56f, 0.18f), new Color(0.32f, 0.14f, 0.03f), 0f, 0.28f);
            Material gunMetal = MakeMat(shader, new Color(0.32f, 0.35f, 0.42f), null, 0.84f, 0.66f, PbrSurfaceKind.ForgedMetal);
            Material fuelRed = MakeMat(shader, new Color(0.95f, 0.22f, 0.12f), new Color(0.45f, 0.08f, 0.02f), 0.55f, 0.60f);
            Material nozzleFire = MakeMat(shader, new Color(1.0f, 0.46f, 0.10f), new Color(1.35f, 0.52f, 0.08f), 0.2f, 0.5f);
            Material flowerRingMat = MakeMat(shader, new Color(0.95f, 0.42f, 0.14f), new Color(0.48f, 0.18f, 0.04f), 0f, 0.3f);
            Material whiteEye = MakeMat(shader, Color.white, null, 0f, 0.4f);
            Material darkEye = MakeMat(shader, new Color(0.12f, 0.08f, 0.10f), null, 0f, 0.3f);

            _bodyRoot.localScale = Vector3.one * 1.15f;

            // Vòng lửa hoa dịu dưới chân
            MakeMeshPart("FlowerFootRing", _bodyRoot, _bossRingMesh, new Vector3(0f, 0.04f, 0f), Quaternion.identity, new Vector3(0.84f, 1f, 0.84f), flowerRingMat);

            _leftLegPivot = MakePivot("Leg_L", _bodyRoot, new Vector3(-0.16f, 0.75f, 0f));
            MakePart("StemLeg_L", _leftLegPivot, new Vector3(0f, -0.38f, 0f), new Vector3(0.20f, 0.75f, 0.20f), stemGreen);

            _rightLegPivot = MakePivot("Leg_R", _bodyRoot, new Vector3(0.16f, 0.75f, 0f));
            MakePart("StemLeg_R", _rightLegPivot, new Vector3(0f, -0.38f, 0f), new Vector3(0.20f, 0.75f, 0.20f), stemGreen);

            // Thân cành xanh + Cổ áo lá + Bình xăng trụ tròn bóng kim loại sau lưng
            MakePart("StemTorso", _bodyRoot, new Vector3(0f, 1.12f, 0f), new Vector3(0.52f, 0.76f, 0.34f), stemGreen);
            MakePart("LeafCollar", _bodyRoot, new Vector3(0f, 1.50f, 0f), new Vector3(0.72f, 0.14f, 0.54f), leafDark);
            MakePrimitivePart("FuelTank", _bodyRoot, PrimitiveType.Cylinder, new Vector3(0f, 1.20f, -0.30f), Quaternion.identity, new Vector3(0.36f, 0.32f, 0.36f), fuelRed);

            // Đầu Bông Hoa + 10 Cánh Hoa vát nhọn 2 tầng bung rực rỡ!
            Transform flowerHead = MakePart("FlowerFace", _bodyRoot, new Vector3(0f, 1.88f, 0f), new Vector3(0.52f, 0.52f, 0.34f), centerYellow).transform;
            MakePart("LeafEar_L", flowerHead, new Vector3(-0.30f, 0f, 0.04f), new Vector3(0.14f, 0.16f, 0.08f), stemGreen);
            MakePart("LeafEar_R", flowerHead, new Vector3(0.30f, 0f, 0.04f), new Vector3(0.14f, 0.16f, 0.08f), stemGreen);
            MakePart("FlowerEyeW_L", flowerHead, new Vector3(-0.11f, 0.07f, 0.176f), new Vector3(0.12f, 0.12f, 0.02f), whiteEye);
            MakePart("FlowerEyeW_R", flowerHead, new Vector3(0.11f, 0.07f, 0.176f), new Vector3(0.12f, 0.12f, 0.02f), whiteEye);
            MakePart("FlowerEye_L", flowerHead, new Vector3(-0.11f, 0.07f, 0.186f), new Vector3(0.065f, 0.075f, 0.02f), darkEye);
            MakePart("FlowerEye_R", flowerHead, new Vector3(0.11f, 0.07f, 0.186f), new Vector3(0.065f, 0.075f, 0.02f), darkEye);
            MakePart("FlowerNose", flowerHead, new Vector3(0f, -0.02f, 0.19f), new Vector3(0.07f, 0.06f, 0.05f), noseOrange);
            MakePart("FlowerMouth", flowerHead, new Vector3(0f, -0.12f, 0.18f), new Vector3(0.18f, 0.05f, 0.02f), darkEye);

            for (int i = 0; i < 10; i++)
            {
                float ang = i * 36f * Mathf.Deg2Rad;
                Vector3 pPos = new Vector3(Mathf.Cos(ang) * 0.28f, Mathf.Sin(ang) * 0.28f, -0.03f);
                Quaternion pRot = Quaternion.Euler(0f, 0f, i * 36f - 90f) * Quaternion.Euler(-90f, 0f, 0f);
                MakeMeshPart($"Petal_{i}", flowerHead, _bossBladeMesh, pPos, pRot, new Vector3(0.28f, 0.10f, 0.44f), (i % 2 == 0) ? petalPink : petalOrange);
            }

            _leftArmPivot = MakePivot("Arm_L", _bodyRoot, new Vector3(-0.38f, 1.38f, 0f));
            MakePart("LeafArm_L", _leftArmPivot, new Vector3(0f, -0.26f, 0f), new Vector3(0.18f, 0.52f, 0.18f), stemGreen);

            _rightArmPivot = MakePivot("Arm_R", _bodyRoot, new Vector3(0.38f, 1.38f, 0f));
            _rightArmPivot.localRotation = Quaternion.Euler(-25f, 0f, 0f);
            MakePart("LeafArm_R", _rightArmPivot, new Vector3(0f, -0.26f, 0f), new Vector3(0.18f, 0.52f, 0.18f), stemGreen);

            MakePart("FlamethrowerBody", _rightArmPivot, new Vector3(0f, -0.52f, 0.35f), new Vector3(0.22f, 0.24f, 0.85f), gunMetal);
            MakePrimitivePart("FlamethrowerBarrel", _rightArmPivot, PrimitiveType.Cylinder, new Vector3(0f, -0.52f, 0.92f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.16f, 0.26f, 0.16f), gunMetal);
            MakePrimitivePart("FlamethrowerNozzle", _rightArmPivot, PrimitiveType.Sphere, new Vector3(0f, -0.52f, 1.22f), Quaternion.identity, Vector3.one * 0.22f, nozzleFire);

            var nozzleObj = new GameObject("NozzleTip");
            nozzleObj.transform.SetParent(_rightArmPivot, false);
            nozzleObj.transform.localPosition = new Vector3(0f, -0.52f, 1.34f);
            _flamethrowerNozzle = nozzleObj.transform;
        }

        /// <summary>
        /// Dựng mô hình 3D Procedural World Boss: XÍCH DIỄM LONG VƯƠNG (cao ~9m, dài ~14m, sải cánh ~18m).
        /// </summary>
        private float _dragonPatrolAngle;
        private float _dragonFlightAltitude = 5.5f;

        private void BuildAncientDragonBoss(Shader shader)
        {
            // Nạp đúng model FBX Rồng Boss gốc (ecdragonearthboss.fbx + dragonearthmored.png), kích thước gốc 1:1, ẩn sạch hitbox & xoay đầu nhìn thẳng +Z!
            _bossAuraRing = null;
            GameObject dragonModel = DragonFbxAnimPlayer.SpawnFbxModel(
                "Models/DragonBoss/ecdragonearthboss",
                "Models/DragonBoss/dragonearthmored",
                _bodyRoot,
                1.0f,
                true,
                new Color(0.32f, 0.30f, 0.28f),
                out _dragonFbxAnim,
                true);

            _dragonFlightAltitude = 5.5f;
            if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, _dragonFlightAltitude, 0f);

            Transform mouthAnchor = null;
            if (dragonModel != null)
            {
                var allTr = dragonModel.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < allTr.Length; i++)
                {
                    string n = allTr[i].name.ToLowerInvariant();
                    if (n == "h_mouth" || n == "p_jaws" || (mouthAnchor == null && n == "h_head"))
                    {
                        mouthAnchor = allTr[i];
                        if (n == "h_mouth") break;
                    }
                }
            }

            var mouthObj = new GameObject("DragonMouthTip");
            mouthObj.hideFlags = HideFlags.DontSave;
            if (mouthAnchor != null)
            {
                mouthObj.transform.SetParent(mouthAnchor, false);
                mouthObj.transform.localPosition = Vector3.zero;
            }
            else
            {
                mouthObj.transform.SetParent(_bodyRoot, false);
                mouthObj.transform.localPosition = new Vector3(0f, 3.5f, 4.5f);
            }
            _bossMouthTip = mouthObj.transform;

            if (_dragonFbxAnim != null)
                _dragonFbxAnim.Play("flapping", true, 0.05f, 1.0f);
        }

        /// <summary>
        /// Hoạt ảnh xuất hiện (Entrance Cutscene) của World Boss Xích Diễm Long Vương trên Map 1:
        /// - Mọi người chơi đang ở Map 1 đều được Camera chiếu thẳng vào con Rồng đang giáng thế.
        /// - Dùng 100% animation gốc của ecdragonearthboss.fbx: fall -> landing -> groundroar (+ gầm vang) -> takeoff -> flapping (bay vút đi khỏi Đấu Trường)!
        /// </summary>
        private IEnumerator DragonBossSpawnIntroRoutine()
        {
            _isPlayingSpawnIntro = true;
            _isAttacking = false;
            ActiveDragonIntroBoss = this;
            IsDragonIntroFlyingAway = false;

            const float diveDur = 0.65f;
            float landDur = 0.72f;
            float roarDur = 1.65f;
            float takeDur = 0.88f;
            const float flyAwayDur = 1.95f;
            float totalDur = diveDur + landDur + roarDur + takeDur + flyAwayDur;

            ActiveDragonIntroDuration = totalDur;
            ActiveDragonIntroElapsed = 0f;
            ActiveDragonIntroRemaining = totalDur;

            // Pha 1A: Từ bầu trời cao (y = 28m) xé gió lao vút xuống đấu trường (clip gốc: fall + Sấm rền giáng thế)
            if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, 28.0f, 0f);
            if (_dragonFbxAnim != null)
                _dragonFbxAnim.Play("fall", true, 0.04f, 1.15f);
            ProceduralSfxManager.PlayDragonSkyDescent(1.05f);

            float t = 0f;
            while (t < diveDur)
            {
                if (_isDead || _isHiddenForDaytime) yield break;
                float dt = Time.deltaTime;
                t += dt;
                ActiveDragonIntroElapsed += dt;
                ActiveDragonIntroRemaining = Mathf.Max(0.02f, totalDur - ActiveDragonIntroElapsed);

                float u = Mathf.Clamp01(t / diveDur);
                float curY = Mathf.Lerp(28.0f, 5.2f, u * u);
                if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, curY, 0f);
                yield return null;
            }

            // Pha 1B: Đáp chân dậm mạnh xuống mặt sân Đấu Trường Long Vương (clip gốc: landing + Địa chấn đá vỡ!)
            ProceduralSfxManager.PlayDragonWingFlap(0.95f);
            if (_dragonFbxAnim != null)
                landDur = Mathf.Clamp(_dragonFbxAnim.Play("landing", false, 0.08f, 1.05f), 0.55f, 0.95f);

            totalDur = diveDur + landDur + roarDur + takeDur + flyAwayDur;
            ActiveDragonIntroDuration = totalDur;

            bool landImpactTriggered = false;
            t = 0f;
            while (t < landDur)
            {
                if (_isDead || _isHiddenForDaytime) yield break;
                float dt = Time.deltaTime;
                t += dt;
                ActiveDragonIntroElapsed += dt;
                ActiveDragonIntroRemaining = Mathf.Max(0.02f, totalDur - ActiveDragonIntroElapsed);

                float u = Mathf.Clamp01(t / landDur);
                // Lao dứt khoát xuống mặt đá để cú chạm chân có trọng lượng ngàn cân
                float landCurve = 1f - Mathf.Pow(1f - u, 2.2f);
                float curY = Mathf.Lerp(5.2f, 0f, Mathf.Clamp01(landCurve * 1.18f));
                if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, curY, 0f);

                if (!landImpactTriggered && curY <= 0.25f)
                {
                    landImpactTriggered = true;
                    TriggerDragonHeavyTouchdownVfxAndSfx(1.18f, 19.5f, 0.72f);
                }
                yield return null;
            }
            if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;
            if (!landImpactTriggered)
                TriggerDragonHeavyTouchdownVfxAndSfx(1.18f, 19.5f, 0.72f);

            // Pha 2: Giương cánh ngửa cổ gầm vang uy chấn toàn Map 1 (clip gốc: groundroar + Đại Long Gầm 2.45s!)
            ProceduralSfxManager.PlayDragonColossalRoar(1.18f);
            MultiClassPlayerController.TriggerGlobalCameraShake(1.25f, 0.30f);
            StartCoroutine(SpawnBossShockwaveRoutine(
                transform.position + Vector3.up * 0.25f,
                2.2f, 22.0f, 0.65f,
                new Color(1.0f, 0.32f, 0.06f),
                new Color(1.0f, 0.82f, 0.28f)));
            if (_dragonFbxAnim != null)
                roarDur = Mathf.Clamp(_dragonFbxAnim.Play("groundroar", false, 0.10f, 1.0f), 1.45f, 2.15f);

            totalDur = diveDur + landDur + roarDur + takeDur + flyAwayDur;
            ActiveDragonIntroDuration = totalDur;

            t = 0f;
            while (t < roarDur)
            {
                if (_isDead || _isHiddenForDaytime) yield break;
                float dt = Time.deltaTime;
                t += dt;
                ActiveDragonIntroElapsed += dt;
                ActiveDragonIntroRemaining = Mathf.Max(0.02f, totalDur - ActiveDragonIntroElapsed);
                if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;
                yield return null;
            }

            // Pha 3: Đập cánh cất cánh lên khỏi mặt sân (clip gốc: takeoff + Quật cánh xé gió)
            ProceduralSfxManager.PlayDragonWingFlap(1.05f);
            if (_dragonFbxAnim != null)
                takeDur = Mathf.Clamp(_dragonFbxAnim.Play("takeoff", false, 0.12f, 1.08f), 0.70f, 1.15f);

            totalDur = diveDur + landDur + roarDur + takeDur + flyAwayDur;
            ActiveDragonIntroDuration = totalDur;

            t = 0f;
            while (t < takeDur)
            {
                if (_isDead || _isHiddenForDaytime) yield break;
                float dt = Time.deltaTime;
                t += dt;
                ActiveDragonIntroElapsed += dt;
                ActiveDragonIntroRemaining = Mathf.Max(0.02f, totalDur - ActiveDragonIntroElapsed);

                float u = Mathf.Clamp01(t / takeDur);
                _dragonFlightAltitude = Mathf.SmoothStep(0f, 7.2f, u);
                if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, _dragonFlightAltitude, 0f);
                yield return null;
            }

            // Pha 4: Vỗ cánh bay vút lên cao & bay đi khỏi Đấu Trường trong khi Camera vẫn dõi theo (clip gốc: flapping)
            IsDragonIntroFlyingAway = true;
            if (_dragonFbxAnim != null)
                _dragonFbxAnim.Play("flapping", true, 0.12f, 1.18f);

            Vector3 flyAwayDir = transform.forward;
            flyAwayDir.y = 0f;
            if (flyAwayDir.sqrMagnitude < 0.01f) flyAwayDir = Vector3.forward;
            flyAwayDir.Normalize();
            Vector3 flyAwayTarget = transform.position + flyAwayDir * 115f;

            float nextFlapSfx = 0.12f;
            t = 0f;
            while (t < flyAwayDur)
            {
                if (_isDead || _isHiddenForDaytime) yield break;
                float dt = Time.deltaTime;
                t += dt;
                ActiveDragonIntroElapsed += dt;
                ActiveDragonIntroRemaining = Mathf.Max(0f, totalDur - ActiveDragonIntroElapsed);

                if (t >= nextFlapSfx)
                {
                    nextFlapSfx += 0.56f;
                    ProceduralSfxManager.PlayDragonWingFlap(0.82f);
                }

                float u = Mathf.Clamp01(t / flyAwayDur);
                // Tăng tốc dần rồi bay vút cao thoáng trên mọi tán cây (7.2m -> 16.5m)
                float speedScale = Mathf.Lerp(0.90f, 1.75f, u);
                _dragonFlightAltitude = Mathf.SmoothStep(7.2f, 16.5f, u);
                if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, _dragonFlightAltitude, 0f);
                FlyMoveTowards(flyAwayTarget, moveSpeed * speedScale, true);
                yield return null;
            }

            _dragonFlightAltitude = 10.5f;
            if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, _dragonFlightAltitude, 0f);
            if (_dragonFbxAnim != null)
                _dragonFbxAnim.Play("flapping", true, 0.14f, 1.05f);

            IsDragonIntroFlyingAway = false;
            _isPlayingSpawnIntro = false;
            _dragonSpawnIntroCo = null;
            if (ActiveDragonIntroBoss == this)
            {
                ActiveDragonIntroBoss = null;
                ActiveDragonIntroRemaining = 0f;
            }
        }

        private bool _dragonGroundedMode;
        private int _dragonPhaseAttacksLeft = 2;
        private int _lastDragonPattern = -1;
        private float _dragonWalkStepTimer;

        private void TriggerDragonHeavyTouchdownVfxAndSfx(float sfxVol, float shockRadius, float camShakeMag)
        {
            ProceduralSfxManager.PlayDragonGroundImpact(sfxVol);
            MultiClassPlayerController.TriggerGlobalCameraShake(0.45f, camShakeMag);

            Vector3 hitPos = transform.position;
            StartCoroutine(SpawnBossShockwaveRoutine(
                hitPos + Vector3.up * 0.15f,
                1.6f, shockRadius, 0.52f,
                new Color(1.0f, 0.44f, 0.10f),
                new Color(0.95f, 0.85f, 0.42f)));
            MultiLayerCombatVfx.SpawnBossSkillBurst(EnemyType.AncientDragonBoss, hitPos, Mathf.Min(7.5f, shockRadius * 0.38f));
        }

        // Sát thương chuẩn World Boss Xích Diễm Long Vương (600,000 HP) — ép người chơi né đòn nhưng không one-shot vô lý!
        private const float DragonMeleeDamage = 3600f;
        private const float DragonBreathTickDamage = 1650f;
        private const float DragonBoulderDamage = 4600f;
        private const float DragonImplosionDamage = 9200f;

        private void UpdateDragonFlyingRoamAndCombat()
        {
            if (_isDead) return;
            if (_isPlayingSpawnIntro) return;
            if (_isAttacking) return;

            Vector3 toPlayer = _player.position - transform.position;
            toPlayer.y = 0f;
            float distToPlayer = toPlayer.magnitude;

            // 1. Khi phát hiện người chơi (bán kính rộng 130m): Chiến đấu linh hoạt cả Trên Không (flapping) lẫn Dưới Đất (walking/waiting)!
            if (distToPlayer <= aggroRange)
            {
                if (_dragonGroundedMode)
                {
                    // Nếu đang dưới đất mà người chơi chạy ra quá xa (> 38m) -> cất cánh bay đuổi theo!
                    if (distToPlayer > 38f)
                    {
                        StartCoroutine(DragonTakeoffTransitionRoutine());
                        return;
                    }

                    _dragonFlightAltitude = Mathf.Lerp(_dragonFlightAltitude, 0f, 8f * Time.deltaTime);
                    if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, _dragonFlightAltitude, 0f);
                    FacePlayerSmooth(9f);

                    if (distToPlayer > 21.5f)
                    {
                        if (_dragonFbxAnim != null) _dragonFbxAnim.Play("walking", true, 0.16f, 1.15f);
                        FlyMoveTowards(_player.position, moveSpeed * 0.65f, true);
                        _dragonWalkStepTimer -= Time.deltaTime;
                        if (_dragonWalkStepTimer <= 0f)
                        {
                            _dragonWalkStepTimer = 0.68f;
                            if (distToPlayer < 46f)
                            {
                                ProceduralSfxManager.PlayDragonGroundImpact(0.42f);
                                MultiClassPlayerController.TriggerGlobalCameraShake(0.12f, 0.10f);
                            }
                        }
                    }
                    else if (distToPlayer < 14.5f)
                    {
                        if (_dragonFbxAnim != null) _dragonFbxAnim.Play("walking", true, 0.16f, 0.95f);
                        Vector3 backDir = toPlayer.sqrMagnitude > 0.01f ? -toPlayer.normalized : -transform.forward;
                        FlyMoveTowards(transform.position + backDir * 7f, moveSpeed * 0.48f, false);
                        FacePlayerSmooth(12f);
                    }
                    else
                    {
                        if (_dragonFbxAnim != null) _dragonFbxAnim.Play("waiting", true, 0.18f, 1.0f);
                        FacePlayerSmooth(11f);
                    }

                    if (distToPlayer <= attackRange && _attackTimer <= 0f)
                    {
                        _attackTimer = attackCooldown;
                        StartCoroutine(PerformAttackRoutine());
                    }
                    return;
                }

                // Trạng thái Trên Không (flapping) — nâng độ cao chiến đấu 4.6m để sải cánh thoáng không quệt cây/đá
                if (_dragonFbxAnim != null)
                    _dragonFbxAnim.Play("flapping", true, 0.18f, 1.05f);

                float targetAlt = 4.6f + Mathf.Sin(Time.time * 2.6f) * 0.45f;
                _dragonFlightAltitude = Mathf.Lerp(_dragonFlightAltitude, targetAlt, 3.5f * Time.deltaTime);
                if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, _dragonFlightAltitude, 0f);

                if (toPlayer.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toPlayer.normalized), 5.2f * Time.deltaTime);

                if (distToPlayer > 23.0f)
                {
                    FlyMoveTowards(_player.position, moveSpeed, true);
                }
                else if (distToPlayer < 15.0f)
                {
                    // Con Rồng kích thước 1:1 rất to -> nếu quá sát (< 15m) thì lùi giãn nhẹ ra để giữ tầm nhìn đẹp, không dí mặt vào Camera!
                    Vector3 backDir = toPlayer.sqrMagnitude > 0.01f ? -toPlayer.normalized : -transform.forward;
                    FlyMoveTowards(transform.position + backDir * 8f, moveSpeed * 0.72f, false);
                    FacePlayerSmooth(12f);
                }
                else
                {
                    // Bay lượn vòng giữ cự ly đẹp 15m..23m trước mặt người chơi, đầu Rồng luôn hướng thẳng vào người chơi!
                    Vector3 orbitDir = (toPlayer.normalized * 0.25f + transform.right * 0.75f).normalized;
                    FlyMoveTowards(transform.position + orbitDir * 6f, moveSpeed * 0.50f, false);
                    FacePlayerSmooth(12f);
                }

                if (distToPlayer <= attackRange && _attackTimer <= 0f)
                {
                    _attackTimer = attackCooldown;
                    StartCoroutine(PerformAttackRoutine());
                }
            }
            else
            {
                // 2. Khi người chơi ở xa: nếu đang dưới đất thì cất cánh, rồi bay tuần tra rộng khắp bầu trời toàn bản đồ!
                if (_dragonGroundedMode)
                {
                    StartCoroutine(DragonTakeoffTransitionRoutine());
                    return;
                }

                if (_dragonFbxAnim != null)
                    _dragonFbxAnim.Play("flapping", true, 0.18f, 1.05f);

                float targetAlt = 11.2f + Mathf.Sin(Time.time * 2.2f) * 0.75f;
                _dragonFlightAltitude = Mathf.Lerp(_dragonFlightAltitude, targetAlt, 2.5f * Time.deltaTime);
                if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, _dragonFlightAltitude, 0f);

                _dragonPatrolAngle += 0.14f * Time.deltaTime;
                var map = ProceduralSkyIslandMap.ActiveInstance;
                Vector3 mapOrigin = map != null ? map.transform.position : Vector3.zero;
                float patrolRad = map != null ? (map.gridHalfSize * map.cellSizeXZ * 0.56f) : 240f;
                Vector3 mapCenter = new Vector3(mapOrigin.x, transform.position.y, mapOrigin.z);
                Vector3 waypoint = mapCenter + new Vector3(Mathf.Cos(_dragonPatrolAngle) * patrolRad, 0f, Mathf.Sin(_dragonPatrolAngle * 1.3f) * patrolRad);
                FlyMoveTowards(waypoint, moveSpeed * 0.88f, true);
            }
        }

        private IEnumerator DragonLandingTransitionRoutine()
        {
            _isAttacking = true;
            float startAlt = _dragonFlightAltitude;
            ProceduralSfxManager.PlayDragonWingFlap(0.88f);
            float landDur = _dragonFbxAnim != null ? Mathf.Clamp(_dragonFbxAnim.Play("landing", false, 0.14f, 1.55f), 1.0f, 2.2f) : 1.2f;
            float t = 0f;
            bool slammed = false;
            while (t < landDur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / landDur);
                _dragonFlightAltitude = Mathf.SmoothStep(startAlt, 0f, r);
                if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, _dragonFlightAltitude, 0f);
                if (!slammed && r >= 0.78f)
                {
                    slammed = true;
                    if (_player == null || Vector3.Distance(_player.position, transform.position) <= 55f)
                        TriggerDragonHeavyTouchdownVfxAndSfx(0.92f, 13.5f, 0.36f);
                }
                if (_player != null)
                {
                    Vector3 toP = _player.position - transform.position;
                    toP.y = 0f;
                    if (toP.magnitude < 16.5f && toP.sqrMagnitude > 0.01f)
                        FlyMoveTowards(transform.position - toP.normalized * 6f, moveSpeed * 0.72f, false);
                }
                FacePlayerSmooth(13f);
                yield return null;
            }
            _dragonFlightAltitude = 0f;
            if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;
            _dragonGroundedMode = true;
            _dragonPhaseAttacksLeft = Random.Range(2, 4);
            _isAttacking = false;
        }

        private IEnumerator DragonTakeoffTransitionRoutine()
        {
            _isAttacking = true;
            ProceduralSfxManager.PlayDragonWingFlap(0.95f);
            float takeDur = _dragonFbxAnim != null ? Mathf.Clamp(_dragonFbxAnim.Play("takeoff", false, 0.14f, 1.50f), 1.0f, 2.1f) : 1.2f;
            float t = 0f;
            while (t < takeDur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / takeDur);
                _dragonFlightAltitude = Mathf.SmoothStep(0f, 4.6f, r);
                if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, _dragonFlightAltitude, 0f);
                FacePlayerSmooth(12f);
                yield return null;
            }
            _dragonGroundedMode = false;
            _dragonPhaseAttacksLeft = Random.Range(2, 4);
            _isAttacking = false;
        }

        private void FlyMoveTowards(Vector3 worldTarget, float speed, bool alignRotationToMove = true)
        {
            Vector3 dir = worldTarget - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) return;
            dir.Normalize();

            if (alignRotationToMove)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 5.5f * Time.deltaTime);
            float speedMul = _swordMarkTimer > 0f ? 0.70f : 1f;
            Vector3 nextPos = transform.position + dir * (speed * speedMul * Time.deltaTime);
            // Giữ trong biên an toàn của Đảo Bay (tự tính theo kích thước thực của ProceduralSkyIslandMap để bay khắp đảo mà không ra ngoài vực!)
            var map = ProceduralSkyIslandMap.ActiveInstance;
            float maxBound = map != null ? Mathf.Max(80f, (map.gridHalfSize - 22) * map.cellSizeXZ) : 380f;
            Vector3 origin = map != null ? map.transform.position : Vector3.zero;
            nextPos.x = Mathf.Clamp(nextPos.x, origin.x - maxBound, origin.x + maxBound);
            nextPos.z = Mathf.Clamp(nextPos.z, origin.z - maxBound, origin.z + maxBound);
            nextPos.y = SampleGroundOnlyY(nextPos, nextPos.y, 8f, 24f);
            transform.position = nextPos;
        }

        private IEnumerator WaitWhileFacingPlayer(float duration, float turnSpeed)
        {
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                FacePlayerSmooth(turnSpeed);
                yield return null;
            }
        }

        private IEnumerator DragonBossAttackRoutine()
        {
            // Trước khi tung đòn, đảm bảo đầu Rồng đã xoay thẳng về phía người chơi (không ra chiêu khi đang quay ngang/lưng!)
            if (_player != null)
            {
                float alignTimer = 0f;
                while (alignTimer < 0.28f)
                {
                    Vector3 toP = _player.position - transform.position;
                    toP.y = 0f;
                    if (toP.sqrMagnitude < 0.01f || Vector3.Angle(transform.forward, toP.normalized) <= 10f)
                        break;
                    FacePlayerSmooth(18f);
                    alignTimer += Time.deltaTime;
                    yield return null;
                }
            }

            _dragonPhaseAttacksLeft--;

            if (!_dragonGroundedMode)
            {
                // Pha TRÊN KHÔNG: chọn ngẫu nhiên không lặp trong 3 chiêu bay (flymelee / flybreath / flyskill)
                int pick = PickNonRepeatingDragonSkill(0, 3);
                switch (pick)
                {
                    case 0:
                        BossHudOverlay.ShowSkillWarning("KHÔNG KÍCH LONG TRẢO", "AERIAL CLAW SWOOP", 1.15f, true);
                        yield return StartCoroutine(DragonBossSwoopFlyMeleeAttack());
                        break;
                    case 1:
                        BossHudOverlay.ShowSkillWarning("LONG TỨC PHỦ THIÊN", "AERIAL DRAGON BREATH", 1.35f, true);
                        yield return StartCoroutine(DragonBossAerialBreathAttack());
                        break;
                    default:
                        BossHudOverlay.ShowSkillWarning("THIÊN THẠCH DUNG NHAM", "MAGMA BOULDER BARRAGE", 1.30f, true);
                        yield return StartCoroutine(DragonBossAerialBoulderAttack());
                        break;
                }

                // Hết số đòn trên không -> tự đáp đất (landing) chuyển sang pha chiến đấu Dưới Đất!
                if (_dragonPhaseAttacksLeft <= 0 && !_isDead)
                {
                    float startAlt = _dragonFlightAltitude;
                    float landDur = _dragonFbxAnim != null ? Mathf.Clamp(_dragonFbxAnim.Play("landing", false, 0.14f, 1.55f), 1.0f, 2.2f) : 1.2f;
                    float lt = 0f;
                    while (lt < landDur)
                    {
                        lt += Time.deltaTime;
                        float r = Mathf.Clamp01(lt / landDur);
                        _dragonFlightAltitude = Mathf.SmoothStep(startAlt, 0f, r);
                        if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, _dragonFlightAltitude, 0f);
                        FacePlayerSmooth(13f);
                        yield return null;
                    }
                    _dragonFlightAltitude = 0f;
                    if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;
                    _dragonGroundedMode = true;
                    _dragonPhaseAttacksLeft = Random.Range(2, 4);
                }
            }
            else
            {
                // Pha DƯỚI ĐẤT: chọn ngẫu nhiên không lặp trong 4 chiêu mặt đất (groundmelee / groundbreath / groundskill / groundroar)
                int pick = PickNonRepeatingDragonSkill(3, 7);
                switch (pick)
                {
                    case 3:
                        BossHudOverlay.ShowSkillWarning("CUỒNG LONG TRẢO TRẢM", "SAVAGE CLAW REND", 1.05f, false);
                        yield return StartCoroutine(DragonBossGroundMeleeAttack());
                        break;
                    case 4:
                        BossHudOverlay.ShowSkillWarning("XÍCH DIỄM HƠI THỞ RỒNG", "CRIMSON FLAME BREATH", 1.35f, true);
                        yield return StartCoroutine(DragonBossGroundBreathAttack());
                        break;
                    case 5:
                        BossHudOverlay.ShowSkillWarning("LIÊN HOÀN CẦU LỬA LONG TỘC", "DRAGON FIREBALL VOLLEY", 1.25f, true);
                        yield return StartCoroutine(DragonBossGroundSkillAttack());
                        break;
                    default:
                        BossHudOverlay.ShowSkillWarning("ĐỊA CẦU HỦY DIỆT — CHẠY NGAY!", "PLANETARY IMPLOSION — DODGE!", 1.85f, true);
                        yield return StartCoroutine(DragonBossGroundPlanetImplosionAttack());
                        break;
                }

                // Hết số đòn dưới đất -> tự cất cánh (takeoff) bay vút lên lại bầu trời!
                if (_dragonPhaseAttacksLeft <= 0 && !_isDead)
                {
                    float takeDur = _dragonFbxAnim != null ? Mathf.Clamp(_dragonFbxAnim.Play("takeoff", false, 0.14f, 1.50f), 1.0f, 2.1f) : 1.2f;
                    float tt = 0f;
                    while (tt < takeDur)
                    {
                        tt += Time.deltaTime;
                        float r = Mathf.Clamp01(tt / takeDur);
                        _dragonFlightAltitude = Mathf.SmoothStep(0f, 3.8f, r);
                        if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, _dragonFlightAltitude, 0f);
                        FacePlayerSmooth(12f);
                        yield return null;
                    }
                    _dragonGroundedMode = false;
                    _dragonPhaseAttacksLeft = Random.Range(2, 4);
                }
            }
        }

        private int PickNonRepeatingDragonSkill(int minInclusive, int maxExclusive)
        {
            int count = maxExclusive - minInclusive;
            if (count <= 1) return minInclusive;
            int pick = Random.Range(minInclusive, maxExclusive);
            if (pick == _lastDragonPattern)
                pick = minInclusive + ((pick - minInclusive + Random.Range(1, count)) % count);
            _lastDragonPattern = pick;
            return pick;
        }

        private Vector3 GetDragonMouthOrigin()
        {
            if (_bossMouthTip != null) return _bossMouthTip.position;
            return transform.position + transform.forward * 11.5f + Vector3.up * (_dragonFlightAltitude + 2.8f);
        }

        private IEnumerator DragonBossSwoopFlyMeleeAttack()
        {
            // Chiêu Bay 1: Phát TRỌN VẸN clip flymelee (4.5s @ 1.45x ~ 3.1s) bổ nhào vồ/cắn + sóng lửa va chạm!
            ProceduralSfxManager.PlayDragonWingFlap(0.95f);
            float clipDur = _dragonFbxAnim != null ? Mathf.Clamp(_dragonFbxAnim.Play("flymelee", false, 0.12f, 1.45f), 2.2f, 3.4f) : 2.6f;
            float startAlt = _dragonFlightAltitude;
            float t = 0f;
            bool dealtDmg = false;

            while (t < clipDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / clipDur);
                FacePlayerSmooth(15f);

                // Lao nhanh xuống sát người chơi rồi vút lên lại
                float swoopCurve = Mathf.Sin(u * Mathf.PI);
                float curAlt = Mathf.Lerp(startAlt, 0.75f, swoopCurve);
                if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, curAlt, 0f);

                if (u < 0.60f && _player != null)
                {
                    Vector3 flatToP = _player.position - transform.position;
                    flatToP.y = 0f;
                    if (flatToP.magnitude > 14.5f)
                        FlyMoveTowards(_player.position, moveSpeed * 1.25f, false);
                }

                if (!dealtDmg && u >= 0.45f)
                {
                    dealtDmg = true;
                    Vector3 hitCenter = transform.position + transform.forward * 12.5f;
                    ProceduralSfxManager.PlaySkillExplosion(0.92f);
                    MultiClassPlayerController.TriggerGlobalCameraShake(0.24f, 0.32f);
                    StartCoroutine(SpawnBossShockwaveRoutine(hitCenter, 0.9f, 7.5f, 0.36f, new Color(1.0f, 0.38f, 0.06f), new Color(1.0f, 0.88f, 0.32f)));
                    if (_player != null && Vector3.Distance(_player.position, hitCenter) <= 7.8f)
                    {
                        if (_playerStats != null) _playerStats.TakeDamage(DragonMeleeDamage);
                    }
                }
                yield return null;
            }
            _dragonFlightAltitude = 4.6f;
            if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, _dragonFlightAltitude, 0f);
        }

        private IEnumerator DragonBossAerialBreathAttack()
        {
            // Chiêu Bay 2: Phát TRỌN VẸN clip flybreath (5.5s @ 1.35x ~ 4.0s) phun luồng LỬA LONG DIỄM rực rỡ từ miệng Rồng!
            float clipDur = _dragonFbxAnim != null ? Mathf.Clamp(_dragonFbxAnim.Play("flybreath", false, 0.14f, 1.35f), 2.8f, 4.3f) : 3.4f;
            float t = 0f;
            float tickAccum = 0f;
            float flameAccum = 0f;
            while (t < clipDur)
            {
                t += Time.deltaTime;
                FacePlayerSmooth(13f);
                if (t > clipDur * 0.22f && t < clipDur * 0.86f)
                {
                    flameAccum += Time.deltaTime;
                    if (flameAccum >= 0.06f)
                    {
                        flameAccum = 0f;
                        Vector3 mouth = GetDragonMouthOrigin();
                        Vector3 aimTarget = _player != null ? (_player.position + Vector3.up * 0.7f) : (transform.position + transform.forward * 22f);
                        Vector3 fireDir = (aimTarget - mouth).normalized;
                        StartCoroutine(DragonFireBreathPuffRoutine(mouth, fireDir));
                    }

                    tickAccum += Time.deltaTime;
                    if (tickAccum >= 0.25f)
                    {
                        tickAccum = 0f;
                        if (_player != null)
                        {
                            Vector3 toP = _player.position - transform.position;
                            toP.y = 0f;
                            if (toP.magnitude <= 27.0f && Vector3.Angle(transform.forward, toP.normalized) <= 35f)
                            {
                                if (_playerStats != null) _playerStats.TakeDamage(DragonBreathTickDamage);
                            }
                        }
                    }
                }
                yield return null;
            }
        }

        private IEnumerator DragonBossAerialBoulderAttack()
        {
            // Chiêu Bay 3: Phát TRỌN VẸN clip flyskill (8.0s @ 1.75x ~ 4.5s) — khạc 3 Quả Cầu LỬA LONG DIỄM khổng lồ (thay cho đá)!
            float clipDur = _dragonFbxAnim != null ? Mathf.Clamp(_dragonFbxAnim.Play("flyskill", false, 0.14f, 1.75f), 3.0f, 4.8f) : 3.6f;
            float windup = Mathf.Clamp(clipDur * 0.28f, 0.75f, 1.25f);
            yield return StartCoroutine(WaitWhileFacingPlayer(windup, 14f));

            ProceduralSfxManager.PlayDragonRoar();
            for (int i = 0; i < 3; i++)
            {
                FacePlayerSmooth(16f);
                Vector3 origin = GetDragonMouthOrigin();
                Vector3 target = _player != null ? (_player.position + Vector3.up * 0.8f) : (transform.position + transform.forward * 22f);
                Vector3 dir = Quaternion.Euler(0f, (i - 1) * 11f, 0f) * (target - origin).normalized;
                StartCoroutine(DragonFireballProjectileRoutine(origin, dir, 1.55f));
                yield return StartCoroutine(WaitWhileFacingPlayer(0.45f, 14f));
            }

            float remain = Mathf.Max(0.25f, clipDur - windup - 1.35f);
            yield return StartCoroutine(WaitWhileFacingPlayer(remain, 12f));
        }

        private IEnumerator DragonBossGroundMeleeAttack()
        {
            // Chiêu Đất 1: Phát TRỌN VẸN clip groundmelee (1.5s @ 1.0f) — cắn/vả mạnh + sóng lửa + đẩy lùi nhẹ!
            if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;
            float clipDur = _dragonFbxAnim != null ? Mathf.Clamp(_dragonFbxAnim.Play("groundmelee", false, 0.12f, 1.0f), 1.1f, 1.8f) : 1.5f;
            float t = 0f;
            bool dealtDmg = false;
            while (t < clipDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / clipDur);
                FacePlayerSmooth(14f);
                if (!dealtDmg && u >= 0.45f)
                {
                    dealtDmg = true;
                    Vector3 hitCenter = transform.position + transform.forward * 12.5f;
                    StartCoroutine(SpawnBossShockwaveRoutine(hitCenter, 1.0f, 8.5f, 0.38f, new Color(1.0f, 0.34f, 0.06f), new Color(1.0f, 0.86f, 0.30f)));
                    if (_player != null && Vector3.Distance(_player.position, hitCenter) <= 8.2f)
                    {
                        if (_playerStats != null) _playerStats.TakeDamage(DragonMeleeDamage);
                        var playerCtrl = _player.GetComponent<MultiClassPlayerController>();
                        if (playerCtrl != null)
                        {
                            Vector3 pushDir = _player.position - transform.position;
                            pushDir.y = 0f;
                            if (pushDir.sqrMagnitude < 0.01f) pushDir = transform.forward;
                            playerCtrl.ApplyBossKnockback(pushDir.normalized * 13.5f, 6.5f, 0.55f);
                        }
                    }
                }
                yield return null;
            }
        }

        private IEnumerator DragonBossGroundBreathAttack()
        {
            // Chiêu Đất 2: Phát TRỌN VẸN clip groundbreath (4.0s @ 1.15x ~ 3.4s) phun luồng LỬA LONG DIỄM quét rộng mặt đất!
            if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;
            float clipDur = _dragonFbxAnim != null ? Mathf.Clamp(_dragonFbxAnim.Play("groundbreath", false, 0.12f, 1.15f), 2.5f, 3.8f) : 3.2f;
            float t = 0f;
            float tickAccum = 0f;
            float flameAccum = 0f;
            while (t < clipDur)
            {
                t += Time.deltaTime;
                FacePlayerSmooth(11f);
                if (t > clipDur * 0.22f && t < clipDur * 0.86f)
                {
                    flameAccum += Time.deltaTime;
                    if (flameAccum >= 0.055f)
                    {
                        flameAccum = 0f;
                        Vector3 mouth = GetDragonMouthOrigin();
                        Vector3 aimTarget = _player != null ? (_player.position + Vector3.up * 0.8f) : (transform.position + transform.forward * 24f);
                        Vector3 fireDir = (aimTarget - mouth).normalized;
                        StartCoroutine(DragonFireBreathPuffRoutine(mouth, fireDir));
                    }

                    tickAccum += Time.deltaTime;
                    if (tickAccum >= 0.25f)
                    {
                        tickAccum = 0f;
                        if (_player != null)
                        {
                            Vector3 toP = _player.position - transform.position;
                            toP.y = 0f;
                            if (toP.magnitude <= 27.5f && Vector3.Angle(transform.forward, toP.normalized) <= 38f)
                            {
                                if (_playerStats != null) _playerStats.TakeDamage(DragonBreathTickDamage);
                            }
                        }
                    }
                }
                yield return null;
            }
        }

        private IEnumerator DragonBossGroundSkillAttack()
        {
            // Chiêu Đất 3: Phát TRỌN VẸN clip groundskill (3.0s @ 1.05x ~ 2.85s) — phóng 5 Quả Cầu LỬA LONG DIỄM hình quạt rộng (thay cho đá)!
            if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;
            float clipDur = _dragonFbxAnim != null ? Mathf.Clamp(_dragonFbxAnim.Play("groundskill", false, 0.12f, 1.05f), 2.2f, 3.2f) : 2.8f;
            float windup = Mathf.Clamp(clipDur * 0.30f, 0.65f, 1.0f);
            yield return StartCoroutine(WaitWhileFacingPlayer(windup, 14f));

            ProceduralSfxManager.PlayDragonRoar();
            for (int i = 0; i < 5; i++)
            {
                FacePlayerSmooth(15f);
                Vector3 origin = GetDragonMouthOrigin();
                Vector3 target = _player != null ? (_player.position + Vector3.up * 0.8f) : (transform.position + transform.forward * 24f);
                Vector3 dir = Quaternion.Euler(0f, (i - 2) * 11f, 0f) * (target - origin).normalized;
                StartCoroutine(DragonFireballProjectileRoutine(origin, dir, 1.45f));
                yield return StartCoroutine(WaitWhileFacingPlayer(0.18f, 14f));
            }

            float remain = Mathf.Max(0.25f, clipDur - windup - 0.90f);
            yield return StartCoroutine(WaitWhileFacingPlayer(remain, 12f));
        }

        private IEnumerator DragonFireBreathPuffRoutine(Vector3 start, Vector3 forward)
        {
            Vector3 spread = new Vector3(Random.Range(-0.14f, 0.14f), Random.Range(-0.08f, 0.10f), Random.Range(-0.14f, 0.14f));
            Vector3 dir = (forward + spread).normalized;
            const string puffPoolKey = "Vfx_DragonBreathFlamePuff";
            var puff = PoolManager.Instance.Spawn(puffPoolKey, start, Quaternion.identity,
                () => CreateEmissiveCube("DragonBreathFlame", Vector3.zero, Vector3.one * 0.85f,
                    new Color(1.0f, 0.42f, 0.06f), new Color(3.4f, 1.15f, 0.12f)));
            puff.transform.localScale = Vector3.one * 0.85f;

            float dur = 0.72f;
            float t = 0f;
            while (t < dur && puff != null && puff.activeInHierarchy)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                puff.transform.position += dir * 28.0f * Time.deltaTime + Vector3.up * 0.8f * Time.deltaTime;
                puff.transform.localScale = Vector3.one * Mathf.Lerp(0.85f, 2.65f, r) * (1f - r * 0.35f);
                puff.transform.Rotate(220f * Time.deltaTime, 170f * Time.deltaTime, 0f);
                yield return null;
            }
            if (puff != null) PoolManager.Instance.Despawn(puffPoolKey, puff);
        }

        private IEnumerator DragonFireballProjectileRoutine(Vector3 start, Vector3 dir, float scaleMul)
        {
            float dur = 1.65f;
            var orb = MultiLayerCombatVfx.SpawnPooledFireball(
                start,
                dir,
                scaleMul,
                new Color(1.0f, 0.90f, 0.45f),
                new Color(0.95f, 0.28f, 0.06f),
                dur + 0.15f);

            float t = 0f;
            bool hit = false;
            Vector3 lastPos = start;
            while (t < dur && orb != null && orb.activeInHierarchy)
            {
                t += Time.deltaTime;
                orb.transform.position += dir * 24.0f * Time.deltaTime;
                lastPos = orb.transform.position;

                if (!hit && _player != null && Vector3.Distance(lastPos, _player.position + Vector3.up * 1.0f) < 3.0f)
                {
                    hit = true;
                    if (_playerStats != null) _playerStats.TakeDamage(DragonBoulderDamage);
                    break;
                }
                yield return null;
            }
            if (orb != null)
                MultiLayerCombatVfx.DespawnPooledFireball(orb, true);
            else
                MultiLayerCombatVfx.SpawnBossSkillBurst(EnemyType.AncientDragonBoss, lastPos, 4.2f);
        }

        private IEnumerator DragonBossGroundPlanetImplosionAttack()
        {
            // Chiêu Đất 4: Phát TRỌN VẸN clip groundroar (4.6s @ 1.30x ~ 3.5s) chụp quả cầu edplanet_implosion.fbx NHỐT người chơi -> NỔ LỚN 38,000 dame hất văng ra xa!
            if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;

            float roarDur = _dragonFbxAnim != null ? Mathf.Clamp(_dragonFbxAnim.Play("groundroar", false, 0.12f, 1.30f), 2.4f, 3.8f) : 2.8f;
            yield return StartCoroutine(WaitWhileFacingPlayer(roarDur * 0.32f, 13f));

            Vector3 targetCenter = _player != null ? _player.position : (transform.position + transform.forward * 16f);
            targetCenter.y = SampleGroundOnlyY(targetCenter, targetCenter.y, 6f, 18f);

            var implosionRoot = new GameObject("DragonPlanetImplosion");
            implosionRoot.hideFlags = HideFlags.DontSave;
            implosionRoot.transform.position = targetCenter;
            DragonFbxAnimPlayer.SpawnFbxModel(
                "Models/DragonBoss/edplanet_implosion",
                "Models/DragonBoss/planet_implosion",
                implosionRoot.transform,
                1.0f,
                true,
                new Color(0.42f, 0.36f, 0.34f),
                out DragonFbxAnimPlayer impAnim);
            float impDur = impAnim != null ? Mathf.Clamp(impAnim.Play("active", false, 0.02f, 1.0f), 1.35f, 2.4f) : 1.65f;

            // 1. NHỐT NGƯỜI CHƠI VÀO BÊN TRONG QUẢ CẦU ĐỊA CẦU TRONG LÚC TỤ LỰC NỔ!
            float chargeDur = Mathf.Clamp(impDur * 0.62f, 0.85f, 1.35f);
            MultiClassPlayerController playerCtrl = _player != null ? _player.GetComponent<MultiClassPlayerController>() : null;
            bool trappedPlayer = false;
            if (_player != null)
            {
                Vector3 diff = _player.position - targetCenter;
                diff.y = 0f;
                if (diff.magnitude <= 7.5f && Mathf.Abs(_player.position.y - targetCenter.y) < 4.5f)
                {
                    trappedPlayer = true;
                    if (playerCtrl != null)
                        playerCtrl.ApplyBossTrap(targetCenter, chargeDur + 0.05f);
                }
            }

            yield return StartCoroutine(WaitWhileFacingPlayer(chargeDur, 13f));

            // 2. KÍCH NỔ LỚN: Gây sát thương + Sóng xung kích + Nổ Long Viêm + HẤT VĂNG NGƯỜI CHƠI RA XA!
            ProceduralSfxManager.PlaySkillExplosion(1.12f);
            ProceduralSfxManager.PlayDragonRoar();
            MultiClassPlayerController.TriggerGlobalCameraShake(0.42f, 0.55f);
            StartCoroutine(SpawnBossShockwaveRoutine(targetCenter, 1.4f, 14.5f, 0.55f, new Color(1.0f, 0.45f, 0.08f), new Color(1.0f, 0.92f, 0.36f)));

            if (_player != null)
            {
                Vector3 diff = _player.position - targetCenter;
                diff.y = 0f;
                if (trappedPlayer || (diff.magnitude <= 10.5f && Mathf.Abs(_player.position.y - targetCenter.y) < 4.5f))
                {
                    if (_playerStats != null) _playerStats.TakeDamage(DragonImplosionDamage);

                    Vector3 pushDir = _player.position - transform.position;
                    pushDir.y = 0f;
                    if (pushDir.sqrMagnitude < 0.01f) pushDir = transform.forward;
                    pushDir.Normalize();

                    if (playerCtrl != null)
                        playerCtrl.ApplyBossKnockback(pushDir * 24.5f, 12.5f, 1.05f);
                }
            }

            float remainImp = Mathf.Max(0.25f, Mathf.Max(impDur - chargeDur, roarDur * 0.68f - chargeDur));
            yield return StartCoroutine(WaitWhileFacingPlayer(remainImp, 12f));
            if (implosionRoot != null) Destroy(implosionRoot);
        }

        private void FacePlayerSmooth(float turnSpeed)
        {
            if (_player == null) return;
            Vector3 look = _player.position - transform.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look.normalized), turnSpeed * Time.deltaTime);
        }

        private IEnumerator BossFireballProjectileRoutine(Vector3 start, Vector3 dir)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var orb = new GameObject("BossFireball");
            orb.transform.position = start;
            orb.transform.rotation = Quaternion.LookRotation(dir);
            MakePrimitivePart("Core", orb.transform, PrimitiveType.Sphere, Vector3.zero, Quaternion.identity, Vector3.one * 0.72f,
                MakeMat(s, new Color(1.0f, 0.90f, 0.52f), new Color(2.0f, 1.25f, 0.25f)));
            Material outerMat = CreateBossVfxMat(new Color(1.0f, 0.30f, 0.05f, 0.85f), true);
            MakePrimitivePart("Aura", orb.transform, PrimitiveType.Sphere, Vector3.zero, Quaternion.identity, Vector3.one * 1.25f, outerMat);
            MakeMeshPart("Tail", orb.transform, _bossSpikeMesh, new Vector3(0f, 0f, -0.35f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0.75f, 1.85f, 0.75f), outerMat);

            float dur = 1.15f;
            float t = 0f;
            bool hitPlayer = false;
            Vector3 lastPos = start;
            while (t < dur && orb != null)
            {
                t += Time.deltaTime;
                orb.transform.position += dir * 18.5f * Time.deltaTime;
                lastPos = orb.transform.position;
                if (!hitPlayer && _player != null && Vector3.Distance(lastPos, _player.position + Vector3.up * 1.0f) < 1.95f)
                {
                    hitPlayer = true;
                    DealDamageToPlayer(95f);
                    break;
                }
                yield return null;
            }
            if (orb != null) Destroy(orb);
            Destroy(outerMat);
            StartCoroutine(SpawnBossShockwaveRoutine(lastPos, 0.6f, 2.8f, 0.28f, new Color(1.0f, 0.42f, 0.08f), new Color(1.0f, 0.88f, 0.35f)));
        }

        private IEnumerator DragonBossFlameRingSlamAttack()
        {
            // Vòng cảnh báo TRÒN 2 tầng nạp đầy từ tâm ra mép trong 0.95s cực kỳ rõ ràng!
            Vector3 center = transform.position;
            StartCoroutine(SpawnBossTelegraphRoutine(center, 9.4f, 0.95f, new Color(1.0f, 0.20f, 0.08f)));

            float t = 0f;
            while (t < 0.95f)
            {
                t += Time.deltaTime;
                float r = t / 0.95f;
                if (_bodyRoot != null)
                    _bodyRoot.localPosition = new Vector3(0f, Mathf.Sin(r * Mathf.PI * 0.5f) * 2.5f, 0f);
                yield return null;
            }

            // Dậm xuống đất -> Gây sát thương + bung 2 tầng sóng lửa TRÒN + 8 cột lửa bùng xung quanh!
            if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;
            if (_player != null)
            {
                Vector3 diff = _player.position - transform.position;
                diff.y = 0f;
                if (diff.magnitude <= 9.4f && _player.position.y - transform.position.y < 2.8f)
                {
                    DealDamageToPlayer(140f);
                }
            }

            StartCoroutine(SpawnBossShockwaveRoutine(center, 1.8f, 11.5f, 0.52f, new Color(1.0f, 0.38f, 0.06f), new Color(1.0f, 0.86f, 0.28f)));

            // 8 Cột lửa chóp nhọn bùng vọt thành vòng tròn quanh Boss
            var pillarsRoot = new GameObject("DragonSlamFirePillars");
            pillarsRoot.transform.position = center;
            Material flameMat = CreateBossVfxMat(new Color(1.0f, 0.48f, 0.10f, 0.92f), true);
            var spikes = new Transform[8];
            for (int i = 0; i < 8; i++)
            {
                float ang = i * 45f * Mathf.Deg2Rad;
                Vector3 p = new Vector3(Mathf.Cos(ang) * 6.5f, 0.1f, Mathf.Sin(ang) * 6.5f);
                spikes[i] = MakeMeshPart($"FlameSpike_{i}", pillarsRoot.transform, _bossSpikeMesh, p, Quaternion.identity, new Vector3(1.8f, 0.2f, 1.8f), flameMat).transform;
            }

            float st = 0f;
            while (st < 0.50f && pillarsRoot != null)
            {
                st += Time.deltaTime;
                float u = Mathf.Clamp01(st / 0.50f);
                float h = Mathf.Sin(u * Mathf.PI) * 5.8f;
                float w = Mathf.Lerp(2.1f, 0.6f, u);
                for (int i = 0; i < 8; i++)
                    if (spikes[i] != null) spikes[i].localScale = new Vector3(w, Mathf.Max(0.1f, h), w);
                if (flameMat.HasProperty("_BaseColor"))
                    flameMat.SetColor("_BaseColor", new Color(1.0f, 0.48f, 0.10f, 0.92f * (1f - u)));
                yield return null;
            }
            if (pillarsRoot != null) Destroy(pillarsRoot);
            Destroy(flameMat);
        }

        private void AnimateArenaBossContinuous()
        {
            float dt = Time.deltaTime;
            if (_bossAuraRing != null)
                _bossAuraRing.Rotate(0f, 32f * dt, 0f, Space.Self);

            if (_bossBackHalo != null)
            {
                if (enemyType == EnemyType.ThunderDemonBoss)
                    _bossBackHalo.Rotate(0f, 0f, 58f * dt, Space.Self);
                else if (enemyType == EnemyType.InfernoFloraBoss)
                    _bossBackHalo.Rotate(0f, 0f, (_isAttacking ? 185f : 38f) * dt, Space.Self);
                else
                    _bossBackHalo.Rotate(0f, 45f * dt, 0f, Space.Self);
            }
        }

        #region 3 Boss Bãi Quái: Mô Hình 3D & 9 Kỹ Năng Đa Dạng

        private void BuildSkeletonLordBoss(Shader shader)
        {
            EnsureBossSharedMeshes();
            Material boneMat = MakeMat(shader, new Color(0.94f, 0.92f, 0.86f), null, 0.08f, 0.26f, PbrSurfaceKind.RoughStone);
            Material darkArmor = MakeMat(shader, new Color(0.16f, 0.18f, 0.26f), null, 0.86f, 0.72f, PbrSurfaceKind.ForgedMetal);
            Material goldTrim = MakeMat(shader, new Color(0.94f, 0.76f, 0.26f), new Color(0.22f, 0.14f, 0.02f), 0.86f, 0.72f, PbrSurfaceKind.ForgedMetal);
            Material soulGreen = MakeMat(shader, new Color(0.20f, 0.95f, 0.52f), new Color(0.24f, 1.20f, 0.50f), 0.1f, 0.55f);
            Material soulRingMat = MakeMat(shader, new Color(0.18f, 0.85f, 0.46f), new Color(0.12f, 0.55f, 0.24f), 0f, 0.3f);
            Material capeDark = MakeMat(shader, new Color(0.08f, 0.16f, 0.14f), null, 0.1f, 0.2f, PbrSurfaceKind.WovenCloth);

            _bodyRoot.localScale = Vector3.one * 2.20f;

            // Vòng pháp trận Hồn Lục TRÒN 2 tầng sắc nét, giữ đúng màu xanh lục không lóa trắng!
            _bossAuraRing = MakePivot("BossAuraRing", _bodyRoot, new Vector3(0f, 0.05f, 0f));
            MakeMeshPart("SoulRingOuter", _bossAuraRing, _bossRingMesh, Vector3.zero, Quaternion.identity, new Vector3(1.65f, 1f, 1.65f), soulRingMat);
            MakeMeshPart("SoulRingInner", _bossAuraRing, _bossRingMesh, Vector3.up * 0.02f, Quaternion.identity, new Vector3(1.22f, 1f, 1.22f), goldTrim);

            _leftLegPivot = MakePivot("Leg_L", _bodyRoot, new Vector3(-0.22f, 0.84f, 0f));
            MakePart("LordLeg_L", _leftLegPivot, new Vector3(0f, -0.42f, 0f), new Vector3(0.26f, 0.84f, 0.28f), darkArmor);

            _rightLegPivot = MakePivot("Leg_R", _bodyRoot, new Vector3(0.22f, 0.84f, 0f));
            MakePart("LordLeg_R", _rightLegPivot, new Vector3(0f, -0.42f, 0f), new Vector3(0.26f, 0.84f, 0.28f), darkArmor);

            MakePart("LordTorso", _bodyRoot, new Vector3(0f, 1.28f, 0f), new Vector3(0.86f, 0.78f, 0.48f), darkArmor);
            MakePrimitivePart("LordChestCore", _bodyRoot, PrimitiveType.Sphere, new Vector3(0f, 1.32f, 0.25f), Quaternion.identity, new Vector3(0.28f, 0.28f, 0.12f), soulGreen);
            MakePart("LordBelt", _bodyRoot, new Vector3(0f, 0.90f, 0f), new Vector3(0.90f, 0.16f, 0.52f), goldTrim);
            MakePart("LordCape", _bodyRoot, new Vector3(0f, 1.05f, -0.30f), new Vector3(0.92f, 1.45f, 0.07f), capeDark);

            // Đầu sọ đội Vương Miện 6 Gai Nhọn Vàng Kim + Mắt Hồn Lục rực cháy
            Transform skull = MakePart("LordSkull", _bodyRoot, new Vector3(0f, 1.92f, 0f), new Vector3(0.48f, 0.48f, 0.48f), boneMat).transform;
            MakePart("CrownBase", skull, new Vector3(0f, 0.24f, 0f), new Vector3(0.56f, 0.14f, 0.56f), goldTrim);
            for (int c = 0; c < 6; c++)
            {
                float ang = c * 60f * Mathf.Deg2Rad;
                MakeMeshPart($"CrownSpike_{c}", skull, _bossSpikeMesh, new Vector3(Mathf.Cos(ang) * 0.24f, 0.30f, Mathf.Sin(ang) * 0.24f),
                    Quaternion.identity, new Vector3(0.11f, 0.34f, 0.11f), goldTrim);
            }
            MakePart("Eye_L", skull, new Vector3(-0.11f, 0.05f, 0.25f), new Vector3(0.11f, 0.08f, 0.03f), soulGreen);
            MakePart("Eye_R", skull, new Vector3(0.11f, 0.05f, 0.25f), new Vector3(0.11f, 0.08f, 0.03f), soulGreen);

            _leftArmPivot = MakePivot("Arm_L", _bodyRoot, new Vector3(-0.56f, 1.54f, 0f));
            MakePart("Pauldron_L", _leftArmPivot, new Vector3(-0.06f, 0.08f, 0f), new Vector3(0.44f, 0.34f, 0.46f), darkArmor);
            MakeMeshPart("PauldronSpike_L", _leftArmPivot, _bossSpikeMesh, new Vector3(-0.18f, 0.24f, 0f), Quaternion.Euler(0f, 0f, 26f), new Vector3(0.16f, 0.38f, 0.16f), goldTrim);
            MakePart("ArmBone_L", _leftArmPivot, new Vector3(0f, -0.32f, 0f), new Vector3(0.20f, 0.62f, 0.20f), darkArmor);
            MakePart("GreatShield", _leftArmPivot, new Vector3(-0.18f, -0.48f, 0.22f), new Vector3(0.12f, 1.08f, 0.74f), darkArmor);
            MakePart("ShieldRim", _leftArmPivot, new Vector3(-0.22f, -0.48f, 0.22f), new Vector3(0.06f, 1.14f, 0.80f), goldTrim);
            MakePart("ShieldCore", _leftArmPivot, new Vector3(-0.26f, -0.48f, 0.22f), new Vector3(0.05f, 0.58f, 0.38f), soulGreen);

            // Đại Kiếm Cự Cốt vát kim cương sắc lẹm + lõi hồn lục phát sáng!
            _rightArmPivot = MakePivot("Arm_R", _bodyRoot, new Vector3(0.56f, 1.54f, 0f));
            MakePart("Pauldron_R", _rightArmPivot, new Vector3(0.06f, 0.08f, 0f), new Vector3(0.44f, 0.34f, 0.46f), darkArmor);
            MakeMeshPart("PauldronSpike_R", _rightArmPivot, _bossSpikeMesh, new Vector3(0.18f, 0.24f, 0f), Quaternion.Euler(0f, 0f, -26f), new Vector3(0.16f, 0.38f, 0.16f), goldTrim);
            MakePart("ArmBone_R", _rightArmPivot, new Vector3(0f, -0.32f, 0f), new Vector3(0.20f, 0.62f, 0.20f), darkArmor);
            MakePart("GreatSwordGuard", _rightArmPivot, new Vector3(0f, -0.58f, 0.24f), new Vector3(0.56f, 0.14f, 0.14f), goldTrim);
            MakeMeshPart("GreatSwordBlade", _rightArmPivot, _bossBladeMesh, new Vector3(0f, -0.58f, 0.28f), Quaternion.identity, new Vector3(0.32f, 0.12f, 2.25f), darkArmor);
            MakeMeshPart("GreatSwordEdge", _rightArmPivot, _bossBladeMesh, new Vector3(0f, -0.58f, 0.32f), Quaternion.identity, new Vector3(0.38f, 0.06f, 2.15f), soulGreen);
        }

        private void BuildThunderDemonBoss(Shader shader)
        {
            EnsureBossSharedMeshes();
            Material demonSkin = MakeMat(shader, new Color(0.58f, 0.08f, 0.26f), null, 0.15f, 0.36f, PbrSurfaceKind.RoughStone);
            Material voidArmor = MakeMat(shader, new Color(0.14f, 0.08f, 0.26f), null, 0.78f, 0.68f, PbrSurfaceKind.ForgedMetal);
            Material thunderCyan = MakeMat(shader, new Color(0.30f, 0.90f, 1.0f), new Color(0.32f, 1.15f, 1.55f), 0.2f, 0.80f);
            Material thunderPurple = MakeMat(shader, new Color(0.65f, 0.26f, 1.0f), new Color(0.65f, 0.24f, 1.35f), 0.2f, 0.75f);
            Material thunderRingMat = MakeMat(shader, new Color(0.28f, 0.82f, 0.98f), new Color(0.14f, 0.48f, 0.68f), 0f, 0.3f);
            Material eyeGold = MakeMat(shader, new Color(1.0f, 0.92f, 0.22f), new Color(1.4f, 1.1f, 0.14f), 0f, 0.6f);

            _bodyRoot.localScale = Vector3.one * 2.28f;

            // Vòng pháp trận Lôi Điện TRÒN 2 tầng dưới chân dịu sắc nét
            _bossAuraRing = MakePivot("BossAuraRing", _bodyRoot, new Vector3(0f, 0.05f, 0f));
            MakeMeshPart("ThunderRingOuter", _bossAuraRing, _bossRingMesh, Vector3.zero, Quaternion.identity, new Vector3(1.68f, 1f, 1.68f), thunderRingMat);
            MakeMeshPart("ThunderRingInner", _bossAuraRing, _bossRingMesh, Vector3.up * 0.02f, Quaternion.identity, new Vector3(1.24f, 1f, 1.24f), thunderPurple);

            // Vòng 6 Trống Lôi Thần TRÒN (Raijin Drums) gắn trên vòng hào quang xoay sau lưng!
            _bossBackHalo = MakePivot("RaijinHalo", _bodyRoot, new Vector3(0f, 1.58f, -0.44f));
            MakeMeshPart("RaijinRing", _bossBackHalo, _bossRingMesh, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(0.96f, 1f, 0.96f), thunderCyan);
            for (int d = 0; d < 6; d++)
            {
                float ang = d * 60f * Mathf.Deg2Rad;
                Vector3 dp = new Vector3(Mathf.Cos(ang) * 0.94f, Mathf.Sin(ang) * 0.94f, 0f);
                MakePrimitivePart($"ThunderDrum_{d}", _bossBackHalo, PrimitiveType.Cylinder, dp, Quaternion.Euler(90f, 0f, 0f), new Vector3(0.30f, 0.08f, 0.30f), voidArmor);
                MakePrimitivePart($"ThunderDrumCore_{d}", _bossBackHalo, PrimitiveType.Sphere, dp + new Vector3(0f, 0f, 0.05f), Quaternion.identity, Vector3.one * 0.18f, (d % 2 == 0) ? thunderCyan : thunderPurple);
            }

            _leftLegPivot = MakePivot("Leg_L", _bodyRoot, new Vector3(-0.24f, 0.86f, 0f));
            MakePart("DemonLeg_L", _leftLegPivot, new Vector3(0f, -0.43f, 0f), new Vector3(0.32f, 0.86f, 0.32f), voidArmor);

            _rightLegPivot = MakePivot("Leg_R", _bodyRoot, new Vector3(0.24f, 0.86f, 0f));
            MakePart("DemonLeg_R", _rightLegPivot, new Vector3(0f, -0.43f, 0f), new Vector3(0.32f, 0.86f, 0.32f), voidArmor);

            MakePart("DemonTorso", _bodyRoot, new Vector3(0f, 1.28f, 0f), new Vector3(0.92f, 0.88f, 0.50f), demonSkin);
            MakePart("DemonArmorChest", _bodyRoot, new Vector3(0f, 1.32f, 0.02f), new Vector3(0.96f, 0.52f, 0.54f), voidArmor);
            MakePrimitivePart("DemonChestSigil", _bodyRoot, PrimitiveType.Sphere, new Vector3(0f, 1.32f, 0.30f), Quaternion.identity, new Vector3(0.28f, 0.32f, 0.12f), thunderCyan);

            Transform head = MakePart("DemonHead", _bodyRoot, new Vector3(0f, 1.96f, 0f), new Vector3(0.56f, 0.54f, 0.54f), demonSkin).transform;
            MakePart("Eye_L", head, new Vector3(-0.14f, 0.05f, 0.28f), new Vector3(0.12f, 0.08f, 0.03f), eyeGold);
            MakePart("Eye_R", head, new Vector3(0.14f, 0.05f, 0.28f), new Vector3(0.12f, 0.08f, 0.03f), eyeGold);

            // Cự Giác Lôi Thần chóp nhọn sắc bén + vòng điện + cầu sét trên đỉnh sừng
            MakeMeshPart("MegaHornSpike", head, _bossSpikeMesh, new Vector3(0f, 0.24f, 0.08f), Quaternion.Euler(14f, 0f, 0f), new Vector3(0.30f, 1.05f, 0.30f), thunderCyan);
            MakeMeshPart("MegaHornHalo", head, _bossRingMesh, new Vector3(0f, 0.58f, 0.16f), Quaternion.Euler(14f, 0f, 0f), new Vector3(0.32f, 1f, 0.32f), thunderPurple);
            MakePrimitivePart("MegaHornOrb", head, PrimitiveType.Sphere, new Vector3(0f, 1.24f, 0.32f), Quaternion.identity, Vector3.one * 0.22f, thunderCyan);
            MakeMeshPart("SideHorn_L", head, _bossSpikeMesh, new Vector3(-0.28f, 0.18f, 0f), Quaternion.Euler(0f, 0f, 36f), new Vector3(0.16f, 0.48f, 0.16f), thunderPurple);
            MakeMeshPart("SideHorn_R", head, _bossSpikeMesh, new Vector3(0.28f, 0.18f, 0f), Quaternion.Euler(0f, 0f, -36f), new Vector3(0.16f, 0.48f, 0.16f), thunderPurple);

            var tipObj = new GameObject("HornLightningTip");
            tipObj.transform.SetParent(head, false);
            tipObj.transform.localPosition = new Vector3(0f, 1.24f, 0.32f);
            _hornTip = tipObj.transform;

            _leftArmPivot = MakePivot("Arm_L", _bodyRoot, new Vector3(-0.62f, 1.56f, 0f));
            MakePart("DemonArm_L", _leftArmPivot, new Vector3(0f, -0.36f, 0f), new Vector3(0.32f, 0.74f, 0.32f), demonSkin);
            MakePrimitivePart("Gauntlet_L", _leftArmPivot, PrimitiveType.Sphere, new Vector3(0f, -0.66f, 0f), Quaternion.identity, Vector3.one * 0.42f, thunderCyan);

            _rightArmPivot = MakePivot("Arm_R", _bodyRoot, new Vector3(0.62f, 1.56f, 0f));
            MakePart("DemonArm_R", _rightArmPivot, new Vector3(0f, -0.36f, 0f), new Vector3(0.32f, 0.74f, 0.32f), demonSkin);
            MakePrimitivePart("Gauntlet_R", _rightArmPivot, PrimitiveType.Sphere, new Vector3(0f, -0.66f, 0f), Quaternion.identity, Vector3.one * 0.42f, thunderCyan);
        }

        private void BuildInfernoFloraBoss(Shader shader)
        {
            EnsureBossSharedMeshes();
            Material stemDark = MakeMat(shader, new Color(0.14f, 0.40f, 0.16f), null, 0f, 0.12f, PbrSurfaceKind.OrganicBark);
            Material vineArmor = MakeMat(shader, new Color(0.22f, 0.50f, 0.18f), null, 0f, 0.14f, PbrSurfaceKind.OrganicBark);
            Material centerSun = MakeMat(shader, new Color(0.98f, 0.80f, 0.16f), new Color(1.1f, 0.68f, 0.10f), 0.05f, 0.22f, PbrSurfaceKind.OrganicBark);
            Material petalCrimson = MakeMat(shader, new Color(0.92f, 0.18f, 0.32f), new Color(0.55f, 0.08f, 0.12f), 0f, 0.18f, PbrSurfaceKind.WovenCloth);
            Material petalFlame = MakeMat(shader, new Color(0.98f, 0.48f, 0.12f), new Color(0.95f, 0.34f, 0.06f), 0f, 0.20f, PbrSurfaceKind.WovenCloth);
            Material gunMetal = MakeMat(shader, new Color(0.24f, 0.26f, 0.34f), null, 0.86f, 0.62f, PbrSurfaceKind.ForgedMetal);
            Material magmaFuel = MakeMat(shader, new Color(1.0f, 0.36f, 0.08f), new Color(1.25f, 0.42f, 0.06f), 0.15f, 0.4f);
            Material floraRingMat = MakeMat(shader, new Color(0.96f, 0.34f, 0.10f), new Color(0.48f, 0.16f, 0.04f), 0f, 0.3f);
            Material darkEye = MakeMat(shader, new Color(0.10f, 0.04f, 0.06f), null, 0f, 0.25f);

            _bodyRoot.localScale = Vector3.one * 2.18f;

            // Vòng pháp trận Hỏa Hoa TRÒN 2 tầng dưới chân dịu sắc nét
            _bossAuraRing = MakePivot("BossAuraRing", _bodyRoot, new Vector3(0f, 0.05f, 0f));
            MakeMeshPart("FloraRingOuter", _bossAuraRing, _bossRingMesh, Vector3.zero, Quaternion.identity, new Vector3(1.64f, 1f, 1.64f), floraRingMat);
            MakeMeshPart("FloraRingInner", _bossAuraRing, _bossRingMesh, Vector3.up * 0.02f, Quaternion.identity, new Vector3(1.20f, 1f, 1.20f), petalCrimson);

            _leftLegPivot = MakePivot("Leg_L", _bodyRoot, new Vector3(-0.20f, 0.78f, 0f));
            MakePart("RootLeg_L", _leftLegPivot, new Vector3(0f, -0.39f, 0f), new Vector3(0.26f, 0.78f, 0.26f), stemDark);

            _rightLegPivot = MakePivot("Leg_R", _bodyRoot, new Vector3(0.20f, 0.78f, 0f));
            MakePart("RootLeg_R", _rightLegPivot, new Vector3(0f, -0.39f, 0f), new Vector3(0.26f, 0.78f, 0.26f), stemDark);

            MakePart("QueenTorso", _bodyRoot, new Vector3(0f, 1.18f, 0f), new Vector3(0.64f, 0.82f, 0.42f), vineArmor);
            MakePart("LeafMantle", _bodyRoot, new Vector3(0f, 1.54f, 0f), new Vector3(0.94f, 0.18f, 0.66f), stemDark);
            MakePrimitivePart("MagmaTank_L", _bodyRoot, PrimitiveType.Cylinder, new Vector3(-0.20f, 1.24f, -0.34f), Quaternion.identity, new Vector3(0.28f, 0.36f, 0.28f), magmaFuel);
            MakePrimitivePart("MagmaTank_R", _bodyRoot, PrimitiveType.Cylinder, new Vector3(0.20f, 1.24f, -0.34f), Quaternion.identity, new Vector3(0.28f, 0.36f, 0.28f), magmaFuel);

            // Đầu Đóa Hoa Mặt Trời + 12 Cánh Hoa Lửa vát nhọn xoay rực rỡ phía sau!
            Transform flowerHead = MakePart("QueenFace", _bodyRoot, new Vector3(0f, 1.94f, 0f), new Vector3(0.56f, 0.56f, 0.36f), centerSun).transform;
            MakePart("Eye_L", flowerHead, new Vector3(-0.12f, 0.06f, 0.19f), new Vector3(0.11f, 0.11f, 0.03f), darkEye);
            MakePart("Eye_R", flowerHead, new Vector3(0.12f, 0.06f, 0.19f), new Vector3(0.11f, 0.11f, 0.03f), darkEye);
            MakePart("Mouth", flowerHead, new Vector3(0f, -0.12f, 0.19f), new Vector3(0.20f, 0.06f, 0.03f), darkEye);

            _bossBackHalo = MakePivot("BlazingPetalsRing", flowerHead, new Vector3(0f, 0f, -0.06f));
            for (int i = 0; i < 12; i++)
            {
                float ang = i * 30f * Mathf.Deg2Rad;
                Vector3 pPos = new Vector3(Mathf.Cos(ang) * 0.30f, Mathf.Sin(ang) * 0.30f, 0f);
                Quaternion pRot = Quaternion.Euler(0f, 0f, i * 30f - 90f) * Quaternion.Euler(-90f, 0f, 0f);
                MakeMeshPart($"QueenPetal_{i}", _bossBackHalo, _bossBladeMesh, pPos, pRot, new Vector3(0.32f, 0.12f, 0.62f), (i % 2 == 0) ? petalCrimson : petalFlame);
            }

            // 2 Tay cầm 2 Khẩu Pháo Phun Lửa Hỏa Ngục nòng trụ tròn phát sáng lõi magma!
            _leftArmPivot = MakePivot("Arm_L", _bodyRoot, new Vector3(-0.46f, 1.42f, 0f));
            _leftArmPivot.localRotation = Quaternion.Euler(-22f, 0f, 0f);
            MakePart("VineArm_L", _leftArmPivot, new Vector3(0f, -0.28f, 0f), new Vector3(0.22f, 0.56f, 0.22f), stemDark);
            MakePrimitivePart("CannonBody_L", _leftArmPivot, PrimitiveType.Cylinder, new Vector3(0f, -0.52f, 0.48f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.28f, 0.48f, 0.28f), gunMetal);
            MakePrimitivePart("CannonNozzle_L", _leftArmPivot, PrimitiveType.Sphere, new Vector3(0f, -0.52f, 1.00f), Quaternion.identity, Vector3.one * 0.28f, magmaFuel);
            var nozL = new GameObject("NozzleTip_L");
            nozL.transform.SetParent(_leftArmPivot, false);
            nozL.transform.localPosition = new Vector3(0f, -0.52f, 1.18f);
            _flamethrowerNozzleLeft = nozL.transform;

            _rightArmPivot = MakePivot("Arm_R", _bodyRoot, new Vector3(0.46f, 1.42f, 0f));
            _rightArmPivot.localRotation = Quaternion.Euler(-22f, 0f, 0f);
            MakePart("VineArm_R", _rightArmPivot, new Vector3(0f, -0.28f, 0f), new Vector3(0.22f, 0.56f, 0.22f), stemDark);
            MakePrimitivePart("CannonBody_R", _rightArmPivot, PrimitiveType.Cylinder, new Vector3(0f, -0.52f, 0.48f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.28f, 0.48f, 0.28f), gunMetal);
            MakePrimitivePart("CannonNozzle_R", _rightArmPivot, PrimitiveType.Sphere, new Vector3(0f, -0.52f, 1.00f), Quaternion.identity, Vector3.one * 0.28f, magmaFuel);
            var nozR = new GameObject("NozzleTip_R");
            nozR.transform.SetParent(_rightArmPivot, false);
            nozR.transform.localPosition = new Vector3(0f, -0.52f, 1.18f);
            _flamethrowerNozzle = nozR.transform;
        }

        // --- KỸ NĂNG BOSS 1: CỐT VƯƠNG THIẾT GIÁP (3 CHIÊU) ---
        private IEnumerator SkeletonLordBossAttackRoutine()
        {
            BossHudOverlay.SetTrackedBoss(this);
            _bossAttackCycle++;
            int mode = _bossAttackCycle % 3;
            if (mode == 1)
            {
                BossHudOverlay.ShowSkillWarning("VÒNG TRẢM HỒN LỤC", "SOUL WHIRLWIND SLASH", 0.95f, true);
                yield return StartCoroutine(SkeletonBossWhirlwindAttack());
            }
            else if (mode == 2)
            {
                BossHudOverlay.ShowSkillWarning("TAM TRÙNG KIẾM KHÍ", "TRIPLE SOUL WAVE", 0.95f, false);
                yield return StartCoroutine(SkeletonBossTripleWaveAttack());
            }
            else
            {
                BossHudOverlay.ShowSkillWarning("CỐT TRỤ TRỒI ĐẤT", "ERUPTING BONE PILLARS", 1.15f, true);
                yield return StartCoroutine(SkeletonBossBonePillarAttack());
            }
        }

        private IEnumerator SkeletonBossWhirlwindAttack()
        {
            // Chiêu 1: Vòng Trảm Hồn Lục — vòng cảnh báo tròn nạp đầy -> 2 lưỡi liềm kiếm khí trăng khuyết xoay tít 720°!
            StartCoroutine(SpawnBossTelegraphRoutine(transform.position, 6.8f, 0.58f, new Color(0.20f, 1.0f, 0.54f)));
            yield return new WaitForSeconds(0.58f);

            var spinRoot = new GameObject("SoulWhirlCrescents");
            spinRoot.transform.position = transform.position + Vector3.up * 1.65f;
            Material slashMat = CreateBossVfxMat(new Color(0.22f, 1.0f, 0.56f, 0.94f), true);
            Material coreMat = CreateBossVfxMat(new Color(0.82f, 1.0f, 0.92f, 0.96f), true);
            MakeMeshPart("Crescent1", spinRoot.transform, _bossCrescentMesh, Vector3.zero, Quaternion.identity, new Vector3(6.6f, 1f, 6.6f), slashMat);
            MakeMeshPart("Crescent2", spinRoot.transform, _bossCrescentMesh, Vector3.up * 0.35f, Quaternion.Euler(0f, 180f, 0f), new Vector3(5.8f, 1f, 5.8f), coreMat);

            float t = 0f;
            bool hit = false;
            while (t < 0.72f)
            {
                t += Time.deltaTime;
                if (_bodyRoot != null) _bodyRoot.Rotate(0f, 1000f * Time.deltaTime, 0f, Space.Self);
                if (spinRoot != null)
                {
                    spinRoot.transform.position = transform.position + Vector3.up * 1.65f;
                    spinRoot.transform.Rotate(0f, 960f * Time.deltaTime, 0f);
                }
                if (!hit && _player != null && Vector3.Distance(_player.position, transform.position) <= 6.8f)
                {
                    hit = true;
                    DealDamageToPlayer(95f);
                }
                yield return null;
            }
            if (_bodyRoot != null) _bodyRoot.localRotation = Quaternion.identity;
            if (spinRoot != null) Destroy(spinRoot);
            Destroy(slashMat);
            Destroy(coreMat);
        }

        private IEnumerator SkeletonBossTripleWaveAttack()
        {
            // Chiêu 2: Kiếm Khí Xé Đất — bổ đại kiếm phóng 3 lưỡi kiếm khí trăng khuyết xanh lục hình quạt!
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-135f, 0f, 0f);
            yield return new WaitForSeconds(0.45f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(35f, 0f, 0f);

            float[] angles = { -22f, 0f, 22f };
            for (int i = 0; i < angles.Length; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, angles[i], 0f) * transform.forward;
                StartCoroutine(BossWaveProjectileRoutine(transform.position + Vector3.up * 1.45f + dir * 1.8f, dir,
                    new Color(0.20f, 1.0f, 0.54f), new Color(0.75f, 3.4f, 1.3f), 80f));
            }
            yield return new WaitForSeconds(0.35f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
        }

        private IEnumerator SkeletonBossBonePillarAttack()
        {
            // Chiêu 3: Địa Ngục Cốt Trụ — 4 vòng cảnh báo tròn nạp đầy -> 4 Cột Gai Xương chóp nhọn đâm trồi từ mặt đất + sóng hồn lục!
            Vector3 center = _player != null ? _player.position : (transform.position + transform.forward * 8f);
            Vector3[] pts = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                float ang = i * 90f * Mathf.Deg2Rad + Random.Range(-0.25f, 0.25f);
                Vector3 p = center + new Vector3(Mathf.Cos(ang) * (i == 0 ? 0.5f : 4.2f), 0f, Mathf.Sin(ang) * (i == 0 ? 0.5f : 4.2f));
                if (Physics.Raycast(p + Vector3.up * 12f, Vector3.down, out RaycastHit h, 28f)) p.y = h.point.y;
                pts[i] = p;
                StartCoroutine(SpawnBossTelegraphRoutine(p, 2.3f, 0.80f, new Color(0.22f, 1.0f, 0.55f)));
            }

            yield return new WaitForSeconds(0.80f);

            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material boneSpikeMat = MakeMat(s, new Color(0.92f, 0.94f, 0.86f), new Color(0.35f, 1.6f, 0.78f), 0.1f, 0.35f);
            GameObject[] pillars = new GameObject[4];
            bool hit = false;
            for (int i = 0; i < 4; i++)
            {
                var pRoot = new GameObject($"BoneSpikePillar_{i}");
                pRoot.transform.position = pts[i];
                MakeMeshPart("MainSpike", pRoot.transform, _bossSpikeMesh, Vector3.zero, Quaternion.identity, new Vector3(1.8f, 5.2f, 1.8f), boneSpikeMat);
                MakeMeshPart("SubSpikeL", pRoot.transform, _bossSpikeMesh, new Vector3(-0.55f, 0f, 0.25f), Quaternion.Euler(14f, 0f, 18f), new Vector3(0.9f, 3.0f, 0.9f), boneSpikeMat);
                MakeMeshPart("SubSpikeR", pRoot.transform, _bossSpikeMesh, new Vector3(0.55f, 0f, -0.25f), Quaternion.Euler(-14f, 0f, -18f), new Vector3(0.9f, 3.0f, 0.9f), boneSpikeMat);
                pillars[i] = pRoot;
                StartCoroutine(SpawnBossShockwaveRoutine(pts[i], 0.5f, 2.8f, 0.36f, new Color(0.22f, 1.0f, 0.55f), new Color(0.85f, 1.0f, 0.90f)));

                if (!hit && _player != null && Vector3.Distance(_player.position, pts[i]) <= 2.4f)
                {
                    hit = true;
                    DealDamageToPlayer(115f);
                }
            }
            yield return new WaitForSeconds(0.70f);
            for (int i = 0; i < 4; i++) if (pillars[i] != null) Destroy(pillars[i]);
        }

        // --- KỸ NĂNG BOSS 2: LÔI ĐẾ ĐỘC GIÁC (3 CHIÊU) ---
        private IEnumerator ThunderDemonBossAttackRoutine()
        {
            BossHudOverlay.SetTrackedBoss(this);
            _bossAttackCycle++;
            int mode = _bossAttackCycle % 3;
            if (mode == 1)
            {
                BossHudOverlay.ShowSkillWarning("LÔI ĐÌNH PHÁN QUYẾT", "SKY THUNDER STRIKES", 1.10f, true);
                yield return StartCoroutine(ThunderBossSkyStrikesAttack());
            }
            else if (mode == 2)
            {
                BossHudOverlay.ShowSkillWarning("LIÊN XẠ HỒ QUANG LÔI", "ARC LIGHTNING VOLLEY", 0.95f, false);
                yield return StartCoroutine(ThunderBossChainVolleyAttack());
            }
            else
            {
                BossHudOverlay.ShowSkillWarning("ĐẠI BÙNG NỔ LÔI VỰC", "THUNDER NOVA SURGE", 1.20f, true);
                yield return StartCoroutine(ThunderBossNovaAttack());
            }
        }

        private IEnumerator ThunderBossSkyStrikesAttack()
        {
            // Chiêu 1: Lôi Đình Phán Quyết — 5 vòng cảnh báo tròn -> 5 Tia Thiên Lôi Zigzag 3D giáng từ trời + sóng điện tròn!
            Vector3 center = _player != null ? _player.position : (transform.position + transform.forward * 10f);
            Vector3[] pts = new Vector3[5];
            for (int i = 0; i < 5; i++)
            {
                float ang = i * 72f * Mathf.Deg2Rad;
                float rad = i == 0 ? 0.4f : 4.8f;
                Vector3 p = center + new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                if (Physics.Raycast(p + Vector3.up * 12f, Vector3.down, out RaycastHit h, 28f)) p.y = h.point.y;
                pts[i] = p;
                StartCoroutine(SpawnBossTelegraphRoutine(p, 2.3f, 0.80f, new Color(0.35f, 0.94f, 1.0f)));
            }
            yield return new WaitForSeconds(0.80f);

            var allBoltSegs = new List<GameObject>();
            bool hit = false;
            for (int i = 0; i < 5; i++)
            {
                allBoltSegs.AddRange(SpawnZigzagLightning(pts[i] + Vector3.up * 18f, pts[i] + Vector3.up * 0.2f));
                StartCoroutine(SpawnBossShockwaveRoutine(pts[i], 0.5f, 3.0f, 0.35f, new Color(0.38f, 0.94f, 1.0f), new Color(0.75f, 0.35f, 1.0f)));
                if (!hit && _player != null && Vector3.Distance(_player.position, pts[i]) <= 2.4f)
                {
                    hit = true;
                    DealDamageToPlayer(185f);
                }
            }
            yield return new WaitForSeconds(0.36f);
            for (int i = 0; i < allBoltSegs.Count; i++) if (allBoltSegs[i] != null) Destroy(allBoltSegs[i]);
        }

        private IEnumerator ThunderBossChainVolleyAttack()
        {
            // Chiêu 2: Bão Sét Liên Hoàn — bắn 3 tia sét zigzag lớn liên tiếp + nổ vòng điện tại điểm chạm
            for (int s = 0; s < 3; s++)
            {
                Vector3 startPos = _hornTip != null ? _hornTip.position : (transform.position + Vector3.up * 5.0f);
                Vector3 targetPos = _player != null ? (_player.position + Vector3.up * 1.1f) : (startPos + transform.forward * 14f);
                List<GameObject> segs = SpawnZigzagLightning(startPos, targetPos);
                StartCoroutine(SpawnBossShockwaveRoutine(targetPos, 0.4f, 2.5f, 0.28f, new Color(0.42f, 0.94f, 1.0f), new Color(0.78f, 0.35f, 1.0f)));
                if (_player != null && Vector3.Distance(_player.position, targetPos) < 2.6f)
                    DealDamageToPlayer(105f);
                yield return new WaitForSeconds(0.24f);
                foreach (var g in segs) if (g != null) Destroy(g);
                yield return new WaitForSeconds(0.16f);
            }
        }

        private IEnumerator ThunderBossNovaAttack()
        {
            // Chiêu 3: Lôi Vực Bộc Phá — vòng cảnh báo tròn tím-lam nạp đầy -> bung 2 tầng sóng điện tròn + 8 tia sét 360°!
            StartCoroutine(SpawnBossTelegraphRoutine(transform.position, 9.5f, 0.85f, new Color(0.68f, 0.30f, 1.0f)));
            float t = 0f;
            while (t < 0.85f)
            {
                t += Time.deltaTime;
                if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, Mathf.Sin((t / 0.85f) * Mathf.PI) * 1.8f, 0f);
                yield return null;
            }
            if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;

            if (_player != null && Vector3.Distance(_player.position, transform.position) <= 9.5f)
                DealDamageToPlayer(210f);

            StartCoroutine(SpawnBossShockwaveRoutine(transform.position, 1.5f, 11.0f, 0.48f, new Color(0.40f, 0.94f, 1.0f), new Color(0.72f, 0.28f, 1.0f)));
            var radialBolts = new List<GameObject>();
            Vector3 origin = transform.position + Vector3.up * 2.2f;
            for (int i = 0; i < 8; i++)
            {
                float ang = i * 45f * Mathf.Deg2Rad;
                Vector3 endPt = transform.position + new Vector3(Mathf.Cos(ang) * 9.5f, 0.3f, Mathf.Sin(ang) * 9.5f);
                radialBolts.AddRange(SpawnZigzagLightning(origin, endPt));
            }
            yield return new WaitForSeconds(0.32f);
            for (int i = 0; i < radialBolts.Count; i++) if (radialBolts[i] != null) Destroy(radialBolts[i]);
        }

        // --- KỸ NĂNG BOSS 3: HỎA HOA NỮ HOÀNG (3 CHIÊU) ---
        private IEnumerator InfernoFloraBossAttackRoutine()
        {
            BossHudOverlay.SetTrackedBoss(this);
            _bossAttackCycle++;
            int mode = _bossAttackCycle % 3;
            if (mode == 1)
            {
                BossHudOverlay.ShowSkillWarning("HỎA LONG QUÉT NGANG", "DUAL FLAME SWEEP", 1.10f, false);
                yield return StartCoroutine(FloraBossDualSweepAttack());
            }
            else if (mode == 2)
            {
                BossHudOverlay.ShowSkillWarning("MƯA CÁNH HOA LỬA", "INFERNO PETAL RAIN", 1.15f, true);
                yield return StartCoroutine(FloraBossPetalRainAttack());
            }
            else
            {
                BossHudOverlay.ShowSkillWarning("XOÁY LỬA ĐỊA NGỤC", "HELLFIRE VORTEX", 1.25f, true);
                yield return StartCoroutine(FloraBossVortexAttack());
            }
        }

        private IEnumerator FloraBossDualSweepAttack()
        {
            // Chiêu 1: Hỏa Long Quét Ngang — 2 khẩu pháo phun lửa song song quét chữ V
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-85f, -15f, 0f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-85f, 15f, 0f);

            float elapsed = 0f, sprayTick = 0f, dmgTick = 0f;
            while (elapsed < 1.35f)
            {
                elapsed += Time.deltaTime;
                sprayTick += Time.deltaTime;
                dmgTick += Time.deltaTime;
                float sweep = Mathf.Sin(elapsed * 4.5f) * 28f;
                Vector3 dirL = Quaternion.Euler(0f, -18f + sweep, 0f) * transform.forward;
                Vector3 dirR = Quaternion.Euler(0f, 18f + sweep, 0f) * transform.forward;

                if (sprayTick >= 0.08f)
                {
                    sprayTick = 0f;
                    Vector3 nL = _flamethrowerNozzleLeft != null ? _flamethrowerNozzleLeft.position : (transform.position + Vector3.up * 2.4f);
                    Vector3 nR = _flamethrowerNozzle != null ? _flamethrowerNozzle.position : (transform.position + Vector3.up * 2.4f);
                    StartCoroutine(FireStreamParticleRoutine(nL, dirL));
                    StartCoroutine(FireStreamParticleRoutine(nR, dirR));
                }
                if (dmgTick >= 0.40f)
                {
                    dmgTick = 0f;
                    if (_player != null)
                    {
                        Vector3 toP = _player.position - transform.position;
                        if (toP.magnitude <= 13f && Vector3.Dot(transform.forward, toP.normalized) > 0.52f)
                            DealDamageToPlayer(68f);
                    }
                }
                yield return null;
            }
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-22f, 0f, 0f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-22f, 0f, 0f);
        }

        private IEnumerator FloraBossPetalRainAttack()
        {
            // Chiêu 2: Mưa Hạt Bộc Phá — 6 vòng cảnh báo tròn -> 6 thiên thạch hạt hoa lửa rơi từ trên cao nổ cầu lửa & sóng tròn!
            Vector3 center = _player != null ? _player.position : (transform.position + transform.forward * 9f);
            Vector3[] pts = new Vector3[6];
            for (int i = 0; i < 6; i++)
            {
                float ang = i * 60f * Mathf.Deg2Rad;
                float rad = i == 0 ? 0.5f : 5.2f;
                Vector3 p = center + new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                if (Physics.Raycast(p + Vector3.up * 12f, Vector3.down, out RaycastHit h, 28f)) p.y = h.point.y;
                pts[i] = p;
                StartCoroutine(SpawnBossTelegraphRoutine(p, 2.4f, 0.85f, new Color(1.0f, 0.28f, 0.16f)));
            }
            yield return new WaitForSeconds(0.55f);

            // 6 Hạt lửa rơi lao từ độ cao +14m xuống trong 0.30s
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material seedMat = MakeMat(s, new Color(1.0f, 0.45f, 0.12f), new Color(1.9f, 0.68f, 0.12f));
            var meteors = new GameObject[6];
            for (int i = 0; i < 6; i++)
                meteors[i] = MakePrimitivePart($"FireSeed_{i}", null, PrimitiveType.Sphere, pts[i] + Vector3.up * 14f, Quaternion.identity, Vector3.one * 1.15f, seedMat);

            float ft = 0f;
            while (ft < 0.30f)
            {
                ft += Time.deltaTime;
                float u = Mathf.Clamp01(ft / 0.30f);
                for (int i = 0; i < 6; i++)
                    if (meteors[i] != null) meteors[i].transform.position = pts[i] + Vector3.up * Mathf.Lerp(14f, 0.6f, u * u);
                yield return null;
            }
            for (int i = 0; i < 6; i++) if (meteors[i] != null) Destroy(meteors[i]);

            bool hit = false;
            for (int i = 0; i < 6; i++)
            {
                StartCoroutine(SpawnBossShockwaveRoutine(pts[i], 0.5f, 3.2f, 0.38f, new Color(1.0f, 0.32f, 0.14f), new Color(1.0f, 0.86f, 0.26f)));
                if (!hit && _player != null && Vector3.Distance(_player.position, pts[i]) <= 2.4f)
                {
                    hit = true;
                    DealDamageToPlayer(145f);
                }
            }
            yield return new WaitForSeconds(0.30f);
        }

        private IEnumerator FloraBossVortexAttack()
        {
            // Chiêu 3: Lốc Xoáy Phấn Lửa — bắn 10 cánh hoa lửa sắc nhọn tỏa tròn 360°!
            StartCoroutine(SpawnBossTelegraphRoutine(transform.position, 4.2f, 0.40f, new Color(1.0f, 0.38f, 0.18f)));
            yield return new WaitForSeconds(0.40f);
            for (int i = 0; i < 10; i++)
            {
                float ang = i * 36f;
                Vector3 dir = Quaternion.Euler(0f, ang, 0f) * Vector3.forward;
                StartCoroutine(BossWaveProjectileRoutine(transform.position + Vector3.up * 2.2f + dir * 1.5f, dir,
                    new Color(1.0f, 0.34f, 0.24f), new Color(3.6f, 0.9f, 0.25f), 110f));
            }
            yield return new WaitForSeconds(0.45f);
        }

        private IEnumerator BossWaveProjectileRoutine(Vector3 start, Vector3 dir, Color col, Color em, float dmg)
        {
            EnsureBossSharedMeshes();
            var proj = new GameObject("BossWaveProj");
            proj.transform.position = start;
            proj.transform.rotation = Quaternion.LookRotation(dir);

            Material outerMat = CreateBossVfxMat(new Color(col.r, col.g, col.b, 0.95f), true);
            Material coreMat = CreateBossVfxMat(new Color(1f, 0.98f, 0.92f, 0.96f), true);
            if (enemyType == EnemyType.SkeletonLordBoss || enemyType == EnemyType.AshenWraith || enemyType == EnemyType.ReaperArchonBoss)
            {
                // Lưỡi kiếm/liềm khí trăng khuyết đứng dọc sắc lẹm!
                MakeMeshPart("SlashArcOuter", proj.transform, _bossCrescentMesh, Vector3.zero, Quaternion.Euler(0f, 0f, 90f), new Vector3(2.4f, 1f, 2.4f), outerMat);
                MakeMeshPart("SlashArcCore", proj.transform, _bossCrescentMesh, Vector3.zero, Quaternion.Euler(0f, 0f, 90f), new Vector3(1.85f, 1f, 1.85f), coreMat);
            }
            else
            {
                // Cánh hoa lửa / lưỡi năng lượng vát kim cương sắc nhọn!
                MakeMeshPart("BladeOuter", proj.transform, _bossBladeMesh, new Vector3(0f, 0f, -0.8f), Quaternion.identity, new Vector3(1.25f, 0.35f, 2.35f), outerMat);
                MakeMeshPart("BladeCore", proj.transform, _bossBladeMesh, new Vector3(0f, 0f, -0.6f), Quaternion.identity, new Vector3(0.60f, 0.22f, 1.85f), coreMat);
            }

            float t = 0f;
            bool hit = false;
            Vector3 lastPos = start;
            while (t < 1.15f && proj != null)
            {
                t += Time.deltaTime;
                proj.transform.position += dir * 17f * Time.deltaTime;
                lastPos = proj.transform.position;
                if (!hit && _player != null && Vector3.Distance(lastPos, _player.position + Vector3.up * 1.0f) < 1.95f)
                {
                    hit = true;
                    DealDamageToPlayer(dmg);
                    break;
                }
                yield return null;
            }
            if (proj != null) Destroy(proj);
            Destroy(outerMat);
            Destroy(coreMat);
            if (hit)
                StartCoroutine(SpawnBossShockwaveRoutine(lastPos, 0.4f, 2.2f, 0.24f, col, Color.white));
        }

        // =================================================================================================
        // HỆ SINH THÁI 6 LOÀI QUÁI & ĐẠI BOSS MỚI 100% ĐỘC QUYỀN CHO MAP 2 (XÍCH VIÊM CỔ THÀNH)
        // (Hoàn toàn không dùng chung ngoại hình hay chiêu thức với Skeleton / Quỷ 1 Sừng / Hoa của Map 1!)
        // =================================================================================================

        private void BuildMagmaGolem(Shader shader, bool isBossTitan = false)
        {
            EnsureBossSharedMeshes();
            Material basaltMat = MakeMat(shader, new Color(0.26f, 0.23f, 0.24f), null, 0.08f, 0.14f, PbrSurfaceKind.RoughStone);
            Material slagMat = MakeMat(shader, new Color(0.42f, 0.22f, 0.16f), null, 0.12f, 0.18f, PbrSurfaceKind.RoughStone);
            Material bronzeChainMat = MakeMat(shader, new Color(0.76f, 0.52f, 0.22f), new Color(0.18f, 0.09f, 0.02f), 0.86f, 0.68f, PbrSurfaceKind.ForgedMetal);
            Material moltenCoreMat = MakeMat(shader, new Color(1.0f, 0.46f, 0.10f), new Color(2.4f, 0.82f, 0.12f), 0.0f, 0.35f);
            Material amberCrystalMat = MakeMat(shader, new Color(1.0f, 0.68f, 0.18f), new Color(1.65f, 0.72f, 0.10f), 0.25f, 0.72f);

            _bodyRoot.localScale = Vector3.one * (isBossTitan ? 2.15f : 1.28f);

            MakeMeshPart("GolemLavaRing", _bodyRoot, _bossRingMesh, new Vector3(0f, 0.04f, 0f), Quaternion.identity, new Vector3(1.18f, 1f, 1.18f), moltenCoreMat);

            // Đôi chân trụ đá bazan thô kệch đeo vòng sắt rèn
            _leftLegPivot = MakePivot("Leg_LPivot", _bodyRoot, new Vector3(-0.34f, 0.88f, 0f));
            MakePart("RockPillarLeg_L", _leftLegPivot, new Vector3(0f, -0.44f, 0f), new Vector3(0.38f, 0.86f, 0.42f), basaltMat);
            MakePart("MagmaAnkle_L", _leftLegPivot, new Vector3(0f, -0.62f, 0.04f), new Vector3(0.44f, 0.16f, 0.46f), bronzeChainMat);

            _rightLegPivot = MakePivot("Leg_RPivot", _bodyRoot, new Vector3(0.34f, 0.88f, 0f));
            MakePart("RockPillarLeg_R", _rightLegPivot, new Vector3(0f, -0.44f, 0f), new Vector3(0.38f, 0.86f, 0.42f), basaltMat);
            MakePart("MagmaAnkle_R", _rightLegPivot, new Vector3(0f, -0.62f, 0.04f), new Vector3(0.44f, 0.16f, 0.46f), bronzeChainMat);

            // Thân Cự Nhân Bazan rỗng giữa ngực chứa Lõi Lò Lửa Nóng Chảy (không có đầu sọ người!)
            MakePart("PelvisBoulder", _bodyRoot, new Vector3(0f, 0.96f, 0f), new Vector3(0.82f, 0.34f, 0.56f), slagMat);
            MakePart("ChestArchLeft", _bodyRoot, new Vector3(-0.36f, 1.54f, 0f), new Vector3(0.42f, 0.86f, 0.64f), basaltMat);
            MakePart("ChestArchRight", _bodyRoot, new Vector3(0.36f, 1.54f, 0f), new Vector3(0.42f, 0.86f, 0.64f), basaltMat);
            MakePart("ChestUpperBridge", _bodyRoot, new Vector3(0f, 1.94f, 0f), new Vector3(1.12f, 0.32f, 0.68f), slagMat);
            MakePart("FurnaceCoreGem", _bodyRoot, new Vector3(0f, 1.52f, 0.06f), new Vector3(0.38f, 0.44f, 0.38f), moltenCoreMat)
                .transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            MakePart("ChestChainBelt", _bodyRoot, new Vector3(0f, 1.18f, 0f), new Vector3(0.94f, 0.12f, 0.64f), bronzeChainMat);

            // Khối Đá Mắt Lò Lửa thụt sâu giữa hai vai + Cọc Tinh Thể Hổ Phách mọc chéo trên lưng
            Transform visorHead = MakePart("FurnaceVisorBlock", _bodyRoot, new Vector3(0f, 2.22f, 0.12f), new Vector3(0.52f, 0.34f, 0.48f), basaltMat).transform;
            MakePart("VisorSlitGlow", visorHead, new Vector3(0f, 0.02f, 0.25f), new Vector3(0.38f, 0.09f, 0.04f), moltenCoreMat);
            MakeMeshPart("BackCrystal_L", _bodyRoot, _bossSpikeMesh, new Vector3(-0.46f, 2.28f, -0.14f), Quaternion.Euler(-22f, 0f, 24f), new Vector3(0.26f, 0.72f, 0.26f), amberCrystalMat);
            MakeMeshPart("BackCrystal_R", _bodyRoot, _bossSpikeMesh, new Vector3(0.46f, 2.28f, -0.14f), Quaternion.Euler(-22f, 0f, -24f), new Vector3(0.26f, 0.72f, 0.26f), amberCrystalMat);

            // Hai Cánh Tay Búa Đá Khổng Lồ (Crusher Boulders)
            _leftArmPivot = MakePivot("Arm_LPivot", _bodyRoot, new Vector3(-0.78f, 1.88f, 0f));
            MakePart("BoulderShoulder_L", _leftArmPivot, new Vector3(-0.10f, 0.04f, 0f), new Vector3(0.48f, 0.46f, 0.48f), slagMat);
            MakePart("ForearmCrusher_L", _leftArmPivot, new Vector3(-0.14f, -0.62f, 0.08f), new Vector3(0.46f, 0.82f, 0.50f), basaltMat);
            MakePart("FistMagmaVein_L", _leftArmPivot, new Vector3(-0.14f, -0.96f, 0.10f), new Vector3(0.50f, 0.20f, 0.54f), moltenCoreMat);

            _rightArmPivot = MakePivot("Arm_RPivot", _bodyRoot, new Vector3(0.78f, 1.88f, 0f));
            MakePart("BoulderShoulder_R", _rightArmPivot, new Vector3(0.10f, 0.04f, 0f), new Vector3(0.48f, 0.46f, 0.48f), slagMat);
            MakePart("ForearmCrusher_R", _rightArmPivot, new Vector3(0.14f, -0.62f, 0.08f), new Vector3(0.46f, 0.82f, 0.50f), basaltMat);
            MakePart("FistMagmaVein_R", _rightArmPivot, new Vector3(0.14f, -0.96f, 0.10f), new Vector3(0.50f, 0.20f, 0.54f), moltenCoreMat);

            if (isBossTitan)
            {
                _bossAuraRing = MakePivot("BossAuraRingPivot", _bodyRoot, new Vector3(0f, 0.08f, 0f));
                MakeMeshPart("TitanRing", _bossAuraRing, _bossRingMesh, Vector3.zero, Quaternion.identity, new Vector3(1.65f, 1f, 1.65f), moltenCoreMat);
                _bossBackHalo = MakePivot("BossBackHaloPivot", _bodyRoot, new Vector3(0f, 2.05f, -0.38f));
                MakeMeshPart("TitanCrownHalo", _bossBackHalo, _bossRingMesh, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(1.15f, 1f, 1.15f), bronzeChainMat);
                MakeMeshPart("TitanCrownCenterSpike", visorHead, _bossSpikeMesh, new Vector3(0f, 0.42f, 0f), Quaternion.identity, new Vector3(0.24f, 0.65f, 0.24f), moltenCoreMat);
            }
        }

        private void BuildColossusTitanBoss(Shader shader) => BuildMagmaGolem(shader, true);

        private void BuildAbyssalScorpion(Shader shader, bool isEmperor = false)
        {
            EnsureBossSharedMeshes();
            Material carapaceMat = MakeMat(shader, isEmperor ? new Color(0.22f, 0.14f, 0.26f) : new Color(0.18f, 0.17f, 0.24f), null, 0.45f, 0.58f, PbrSurfaceKind.ForgedMetal);
            Material goldTrimMat = MakeMat(shader, isEmperor ? new Color(0.95f, 0.72f, 0.22f) : new Color(0.68f, 0.36f, 0.18f), null, 0.85f, 0.72f, PbrSurfaceKind.ForgedMetal);
            Material venomGlowMat = MakeMat(shader, new Color(1.0f, 0.36f, 0.12f), new Color(2.45f, 0.62f, 0.16f), 0f, 0.45f);
            Material eyeClusterMat = MakeMat(shader, new Color(1.0f, 0.85f, 0.20f), new Color(2.2f, 1.6f, 0.18f), 0f, 0.5f);

            _bodyRoot.localScale = Vector3.one * (isEmperor ? 1.95f : 1.18f);

            // Thân Bò Cạp Giáp Xác Dị Hình nằm ngang sát mặt đất + 6 Chân Đốt Nhọn hai bên hông
            MakePart("ThoraxCarapace", _bodyRoot, new Vector3(0f, 0.62f, 0.12f), new Vector3(0.92f, 0.42f, 1.38f), carapaceMat);
            MakePart("CarapaceRidge", _bodyRoot, new Vector3(0f, 0.86f, 0.08f), new Vector3(0.46f, 0.14f, 1.18f), goldTrimMat);
            MakePart("MandibleHead", _bodyRoot, new Vector3(0f, 0.58f, 0.86f), new Vector3(0.58f, 0.30f, 0.38f), carapaceMat);
            for (int e = -1; e <= 1; e++)
                MakePart($"ScorpEye_{e}", _bodyRoot, new Vector3(e * 0.14f, 0.66f, 1.06f), new Vector3(0.07f, 0.07f, 0.04f), eyeClusterMat);

            _leftLegPivot = MakePivot("Leg_LPivot", _bodyRoot, new Vector3(-0.46f, 0.56f, 0.10f));
            _rightLegPivot = MakePivot("Leg_RPivot", _bodyRoot, new Vector3(0.46f, 0.56f, 0.10f));
            for (int k = -1; k <= 1; k++)
            {
                float zOff = k * 0.44f;
                MakePart($"LegSegUpper_L_{k}", _leftLegPivot, new Vector3(-0.28f, 0.08f, zOff), new Vector3(0.52f, 0.12f, 0.12f), goldTrimMat)
                    .transform.localRotation = Quaternion.Euler(0f, k * 14f, 22f);
                MakeMeshPart($"LegClaw_L_{k}", _leftLegPivot, _bossSpikeMesh, new Vector3(-0.56f, -0.26f, zOff), Quaternion.Euler(180f, 0f, -16f), new Vector3(0.12f, 0.56f, 0.12f), carapaceMat);

                MakePart($"LegSegUpper_R_{k}", _rightLegPivot, new Vector3(0.28f, 0.08f, zOff), new Vector3(0.52f, 0.12f, 0.12f), goldTrimMat)
                    .transform.localRotation = Quaternion.Euler(0f, -k * 14f, -22f);
                MakeMeshPart($"LegClaw_R_{k}", _rightLegPivot, _bossSpikeMesh, new Vector3(0.56f, -0.26f, zOff), Quaternion.Euler(180f, 0f, 16f), new Vector3(0.12f, 0.56f, 0.12f), carapaceMat);
            }

            // Hai Càng Kẹp Thép Nung Khổng Lồ vươn ra phía trước
            _leftArmPivot = MakePivot("Arm_LPivot", _bodyRoot, new Vector3(-0.52f, 0.64f, 0.68f));
            MakePart("PincerArm_L", _leftArmPivot, new Vector3(-0.18f, 0f, 0.36f), new Vector3(0.22f, 0.20f, 0.68f), goldTrimMat);
            MakePart("PincerClawOuter_L", _leftArmPivot, new Vector3(-0.30f, 0f, 0.84f), new Vector3(0.18f, 0.24f, 0.54f), carapaceMat);
            MakeMeshPart("PincerHotEdge_L", _leftArmPivot, _bossBladeMesh, new Vector3(-0.12f, 0f, 0.92f), Quaternion.identity, new Vector3(0.18f, 0.12f, 0.52f), venomGlowMat);

            _rightArmPivot = MakePivot("Arm_RPivot", _bodyRoot, new Vector3(0.52f, 0.64f, 0.68f));
            MakePart("PincerArm_R", _rightArmPivot, new Vector3(0.18f, 0f, 0.36f), new Vector3(0.22f, 0.20f, 0.68f), goldTrimMat);
            MakePart("PincerClawOuter_R", _rightArmPivot, new Vector3(0.30f, 0f, 0.84f), new Vector3(0.18f, 0.24f, 0.54f), carapaceMat);
            MakeMeshPart("PincerHotEdge_R", _rightArmPivot, _bossBladeMesh, new Vector3(0.12f, 0f, 0.92f), Quaternion.identity, new Vector3(0.18f, 0.12f, 0.52f), venomGlowMat);

            // Đuôi Bò Cạp Cong 5 Đốt vểnh cao trên lưng + Ngòi Kim Tinh Độc Hỏa (Boss có Song Vĩ 2 Đuôi!)
            int tailCount = isEmperor ? 2 : 1;
            for (int tIdx = 0; tIdx < tailCount; tIdx++)
            {
                float xTail = isEmperor ? (tIdx == 0 ? -0.28f : 0.28f) : 0f;
                Vector3[] segPos =
                {
                    new Vector3(xTail, 0.78f, -0.68f),
                    new Vector3(xTail, 1.14f, -0.96f),
                    new Vector3(xTail, 1.58f, -0.88f),
                    new Vector3(xTail, 1.96f, -0.52f),
                    new Vector3(xTail, 2.14f, -0.06f)
                };
                for (int s = 0; s < segPos.Length; s++)
                {
                    float sc = Mathf.Lerp(0.36f, 0.22f, s / 4f);
                    MakePart($"TailSeg_{tIdx}_{s}", _bodyRoot, segPos[s], new Vector3(sc, sc, 0.38f), (s & 1) == 0 ? carapaceMat : goldTrimMat);
                }
                var stinger = MakeMeshPart($"TailStinger_{tIdx}", _bodyRoot, _bossSpikeMesh, new Vector3(xTail, 2.12f, 0.34f), Quaternion.Euler(78f, 0f, 0f), new Vector3(0.26f, 0.68f, 0.26f), venomGlowMat);
                if (tIdx == 0) _hornTip = stinger.transform;
            }

            if (isEmperor)
            {
                _bossAuraRing = MakePivot("BossAuraRingPivot", _bodyRoot, new Vector3(0f, 0.06f, 0f));
                MakeMeshPart("EmperorRing", _bossAuraRing, _bossRingMesh, Vector3.zero, Quaternion.identity, new Vector3(1.75f, 1f, 1.75f), venomGlowMat);
            }
        }

        private void BuildScorpionEmperorBoss(Shader shader) => BuildAbyssalScorpion(shader, true);

        private void BuildAshenWraith(Shader shader, bool isArchon = false)
        {
            EnsureBossSharedMeshes();
            Material ashCloakMat = MakeMat(shader, new Color(0.20f, 0.18f, 0.24f), null, 0.05f, 0.12f, PbrSurfaceKind.RoughStone);
            Material bronzeMaskMat = MakeMat(shader, new Color(0.78f, 0.58f, 0.28f), new Color(0.20f, 0.12f, 0.03f), 0.88f, 0.74f, PbrSurfaceKind.ForgedMetal);
            Material soulFlameMat = MakeMat(shader, new Color(1.0f, 0.42f, 0.14f), new Color(2.5f, 0.75f, 0.22f), 0f, 0.45f);
            Material scytheSteelMat = MakeMat(shader, new Color(0.62f, 0.68f, 0.78f), new Color(0.35f, 0.12f, 0.04f), 0.90f, 0.82f, PbrSurfaceKind.ForgedMetal);

            _bodyRoot.localScale = Vector3.one * (isArchon ? 1.98f : 1.20f);

            // Vòng xoáy tàn tro dưới đáy + 5 dải tà áo rách lơ lửng trên không (KHÔNG CÓ CHÂN!)
            MakeMeshPart("WraithVortexRing", _bodyRoot, _bossRingMesh, new Vector3(0f, 0.08f, 0f), Quaternion.identity, new Vector3(0.95f, 1f, 0.95f), soulFlameMat);
            _leftLegPivot = MakePivot("Leg_LPivot", _bodyRoot, new Vector3(-0.18f, 0.95f, 0f));
            _rightLegPivot = MakePivot("Leg_RPivot", _bodyRoot, new Vector3(0.18f, 0.95f, 0f));
            MakeMeshPart("TatterShroud_L1", _leftLegPivot, _bossSpikeMesh, new Vector3(-0.08f, -0.35f, -0.06f), Quaternion.Euler(180f, 0f, 10f), new Vector3(0.28f, 0.82f, 0.22f), ashCloakMat);
            MakeMeshPart("TatterShroud_R1", _rightLegPivot, _bossSpikeMesh, new Vector3(0.08f, -0.35f, -0.06f), Quaternion.Euler(180f, 0f, -10f), new Vector3(0.28f, 0.82f, 0.22f), ashCloakMat);
            MakeMeshPart("TatterCenter", _bodyRoot, _bossSpikeMesh, new Vector3(0f, 0.68f, -0.14f), Quaternion.Euler(172f, 0f, 0f), new Vector3(0.42f, 0.96f, 0.28f), ashCloakMat);

            // Thân trên lơ lửng bọc giáp lồng ngực đồng cổ & lõi lửa hư không
            MakePart("WraithCoreFlame", _bodyRoot, new Vector3(0f, 1.42f, 0f), new Vector3(0.34f, 0.56f, 0.28f), soulFlameMat);
            MakePart("MantleCloakTorso", _bodyRoot, new Vector3(0f, 1.58f, -0.04f), new Vector3(0.76f, 0.68f, 0.44f), ashCloakMat);
            MakePart("BronzeRibCollar", _bodyRoot, new Vector3(0f, 1.82f, 0.06f), new Vector3(0.86f, 0.18f, 0.48f), bronzeMaskMat);

            // Mũ trùm nhọn & Mặt nạ đồng cổ 3 mắt lửa rực cháy
            Transform cowl = MakePart("WraithHood", _bodyRoot, new Vector3(0f, 2.22f, 0.02f), new Vector3(0.50f, 0.54f, 0.52f), ashCloakMat).transform;
            MakePart("BronzeVisageMask", cowl, new Vector3(0f, -0.02f, 0.26f), new Vector3(0.38f, 0.42f, 0.06f), bronzeMaskMat);
            MakePart("MaskEye_L", cowl, new Vector3(-0.09f, 0.04f, 0.30f), new Vector3(0.08f, 0.05f, 0.03f), soulFlameMat);
            MakePart("MaskEye_R", cowl, new Vector3(0.09f, 0.04f, 0.30f), new Vector3(0.08f, 0.05f, 0.03f), soulFlameMat);
            MakePart("MaskThirdEye", cowl, new Vector3(0f, 0.14f, 0.30f), new Vector3(0.06f, 0.10f, 0.03f), soulFlameMat);

            // Tay phải vác Đại Liềm Hắc Hỏa (Reaper Scythe) lưỡi bán nguyệt khổng lồ!
            _leftArmPivot = MakePivot("Arm_LPivot", _bodyRoot, new Vector3(-0.54f, 1.76f, 0f));
            MakePart("WraithSleeve_L", _leftArmPivot, new Vector3(-0.08f, -0.34f, 0.12f), new Vector3(0.22f, 0.62f, 0.24f), ashCloakMat);
            if (isArchon)
            {
                // Tử Thần Boss cầm SONG ĐẠI LIỀM VỰC THẲM + 4 Cánh Lửa sau lưng!
                MakePart("ScytheShaft_L", _leftArmPivot, new Vector3(-0.10f, -0.22f, 0.58f), new Vector3(0.08f, 0.08f, 2.05f), bronzeMaskMat);
                MakeMeshPart("ScytheCrescent_L", _leftArmPivot, _bossCrescentMesh, new Vector3(-0.10f, -0.22f, 1.48f), Quaternion.Euler(0f, 90f, 90f), new Vector3(1.15f, 1f, 1.15f), soulFlameMat);
            }

            _rightArmPivot = MakePivot("Arm_RPivot", _bodyRoot, new Vector3(0.54f, 1.76f, 0f));
            MakePart("WraithSleeve_R", _rightArmPivot, new Vector3(0.08f, -0.34f, 0.12f), new Vector3(0.22f, 0.62f, 0.24f), ashCloakMat);
            MakePart("ScytheShaft_R", _rightArmPivot, new Vector3(0.10f, -0.22f, 0.62f), new Vector3(0.08f, 0.08f, 2.15f), bronzeMaskMat);
            MakeMeshPart("ScytheSteelBack_R", _rightArmPivot, _bossCrescentMesh, new Vector3(0.10f, -0.22f, 1.52f), Quaternion.Euler(0f, 90f, 90f), new Vector3(1.18f, 1f, 1.18f), scytheSteelMat);
            var tipBlade = MakeMeshPart("ScytheFlameEdge_R", _rightArmPivot, _bossCrescentMesh, new Vector3(0.10f, -0.22f, 1.58f), Quaternion.Euler(0f, 90f, 90f), new Vector3(0.95f, 1f, 0.95f), soulFlameMat);
            _hornTip = tipBlade.transform;

            if (isArchon)
            {
                _bossAuraRing = MakePivot("BossAuraRingPivot", _bodyRoot, new Vector3(0f, 0.08f, 0f));
                MakeMeshPart("ArchonRing", _bossAuraRing, _bossRingMesh, Vector3.zero, Quaternion.identity, new Vector3(1.70f, 1f, 1.70f), soulFlameMat);
                _bossBackHalo = MakePivot("BossBackHaloPivot", _bodyRoot, new Vector3(0f, 1.95f, -0.28f));
                for (int w = 0; w < 4; w++)
                {
                    float wAng = (w < 2 ? -1f : 1f) * (32f + (w % 2) * 28f);
                    MakeMeshPart($"ArchonWing_{w}", _bossBackHalo, _bossBladeMesh, new Vector3(Mathf.Sign(wAng) * 0.45f, (w % 2) * 0.35f, 0f),
                        Quaternion.Euler(0f, 0f, wAng), new Vector3(0.36f, 0.12f, 1.65f), soulFlameMat);
                }
            }
        }

        private void BuildReaperArchonBoss(Shader shader) => BuildAshenWraith(shader, true);

        // --- CHIÊU THỨC ĐỘC QUYỀN CỦA 3 QUÁI THƯỜNG & 3 BOSS MAP 2 ---

        private IEnumerator MagmaGolemQuakeSlamAttack()
        {
            // Nham Thạch Cự Nhân giơ cao 2 búa đá rồi nện ầm xuống mặt đất tạo sóng địa chấn dung nham!
            float windup = 0.38f;
            float t = 0f;
            while (t < windup)
            {
                t += Time.deltaTime;
                FacePlayerSmooth(10f);
                float a = Mathf.Lerp(0f, -125f, t / windup);
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(a, 0f, 0f);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(a, 0f, 0f);
                yield return null;
            }

            float slamT = 0f;
            while (slamT < 0.14f)
            {
                slamT += Time.deltaTime;
                float a = Mathf.Lerp(-125f, 42f, slamT / 0.14f);
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(a, 0f, 0f);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(a, 0f, 0f);
                yield return null;
            }

            Vector3 hitCenter = transform.position + transform.forward * 1.6f;
            ProceduralSfxManager.PlayMobGolemCrush(hitCenter);
            StartCoroutine(SpawnBossShockwaveRoutine(hitCenter, 0.6f, 4.4f, 0.32f, new Color(1.0f, 0.42f, 0.08f), new Color(1.0f, 0.86f, 0.28f)));
            if (_player != null && Vector3.Distance(_player.position, hitCenter) <= 4.5f)
                DealDamageToPlayer(24f);

            yield return new WaitForSeconds(0.24f);
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
        }

        private IEnumerator AbyssalScorpionVenomAttack()
        {
            // Bò Cạp Hắc Diện khép càng + quất ngòi đuôi bắn pháo dung nham độc hỏa tốc độ cao!
            float t = 0f;
            while (t < 0.32f)
            {
                t += Time.deltaTime;
                FacePlayerSmooth(12f);
                float pinch = Mathf.Sin((t / 0.32f) * Mathf.PI) * 28f;
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(0f, pinch, 0f);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(0f, -pinch, 0f);
                yield return null;
            }

            Vector3 startPos = _hornTip != null ? _hornTip.position : (transform.position + Vector3.up * 2.1f);
            Vector3 targetPos = _player != null ? (_player.position + Vector3.up * 0.9f) : (startPos + transform.forward * 12f);
            Vector3 dir = (targetPos - startPos).normalized;
            ProceduralSfxManager.PlayMobFlameSpray(startPos);
            StartCoroutine(BossWaveProjectileRoutine(startPos, dir, new Color(1.0f, 0.36f, 0.12f), new Color(2.6f, 0.75f, 0.18f), 20f));
            yield return new WaitForSeconds(0.22f);
        }

        private IEnumerator AshenWraithScytheWaveAttack()
        {
            // U Linh Tàn Tro vung Đại Liềm chém ra lưỡi trăng khuyết Hắc Hỏa tầm xa!
            float t = 0f;
            while (t < 0.28f)
            {
                t += Time.deltaTime;
                FacePlayerSmooth(12f);
                if (_rightArmPivot != null)
                    _rightArmPivot.localRotation = Quaternion.Euler(Mathf.Lerp(-95f, 52f, t / 0.28f), -18f, 0f);
                yield return null;
            }

            Vector3 origin = transform.position + Vector3.up * 1.35f + transform.forward * 1.2f;
            Vector3 aimDir = _player != null ? (_player.position + Vector3.up * 1.0f - origin).normalized : transform.forward;
            ProceduralSfxManager.PlayMobWraithScythe(origin);
            StartCoroutine(BossWaveProjectileRoutine(origin, aimDir, new Color(1.0f, 0.44f, 0.14f), new Color(2.8f, 0.85f, 0.22f), 22f));

            yield return new WaitForSeconds(0.20f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
        }

        private IEnumerator ColossusTitanBossAttackRoutine()
        {
            _bossAttackCycle = (_bossAttackCycle + 1) % 2;
            BossHudOverlay.SetTrackedBoss(this);
            if (_bossAttackCycle == 0)
            {
                BossHudOverlay.ShowSkillWarning("TAM LIÊN ĐỊA CHẤN DUNG NHAM!", "TRIPLE MAGMA TECTONIC SLAM!", 0.75f, true);
                yield return StartCoroutine(WaitWhileFacingPlayer(0.75f, 9f));
                for (int i = 0; i < 3; i++)
                {
                    if (_isDead) yield break;
                    FacePlayerSmooth(12f);
                    ProceduralSfxManager.PlaySkillExplosion(0.95f);
                    MultiClassPlayerController.TriggerGlobalCameraShake(0.24f, 0.30f);
                    float maxR = 6.5f + i * 2.8f;
                    StartCoroutine(SpawnBossShockwaveRoutine(transform.position, 1.0f, maxR, 0.42f, new Color(1.0f, 0.42f, 0.08f), new Color(1.0f, 0.88f, 0.30f)));
                    if (_player != null && Vector3.Distance(_player.position, transform.position) <= maxR)
                        DealDamageToPlayer(85f);
                    yield return new WaitForSeconds(0.38f);
                }
            }
            else
            {
                BossHudOverlay.ShowSkillWarning("PHÁO ĐÁ NÚI LỬA BÙNG NỔ!", "VOLCANIC BOULDER BARRAGE!", 0.65f, false);
                yield return StartCoroutine(WaitWhileFacingPlayer(0.65f, 10f));
                ProceduralSfxManager.PlayDragonRoar();
                for (int i = -1; i <= 1; i++)
                {
                    Vector3 origin = transform.position + Vector3.up * 2.6f;
                    Vector3 baseDir = _player != null ? (_player.position - transform.position).normalized : transform.forward;
                    baseDir.y = 0f;
                    if (baseDir.sqrMagnitude < 0.01f) baseDir = transform.forward;
                    Vector3 dir = Quaternion.Euler(0f, i * 16f, 0f) * baseDir.normalized;
                    StartCoroutine(BossWaveProjectileRoutine(origin, dir, new Color(1.0f, 0.50f, 0.12f), new Color(2.8f, 1.1f, 0.2f), 78f));
                }
                yield return new WaitForSeconds(0.35f);
            }
        }

        private IEnumerator ScorpionEmperorBossAttackRoutine()
        {
            _bossAttackCycle = (_bossAttackCycle + 1) % 2;
            BossHudOverlay.SetTrackedBoss(this);
            if (_bossAttackCycle == 0)
            {
                BossHudOverlay.ShowSkillWarning("NGŨ VĨ ĐỘC HỎA LIÊN XẠ!", "FIVE-STINGER VENOM VOLLEY!", 0.65f, false);
                yield return StartCoroutine(WaitWhileFacingPlayer(0.65f, 11f));
                ProceduralSfxManager.PlaySkillExplosion(0.88f);
                Vector3 origin = _hornTip != null ? _hornTip.position : (transform.position + Vector3.up * 3.2f);
                Vector3 toP = _player != null ? (_player.position + Vector3.up * 1.0f - origin).normalized : transform.forward;
                for (int i = -2; i <= 2; i++)
                {
                    Vector3 dir = Quaternion.Euler(0f, i * 11f, 0f) * toP;
                    StartCoroutine(BossWaveProjectileRoutine(origin, dir, new Color(1.0f, 0.30f, 0.18f), new Color(2.8f, 0.65f, 0.25f), 74f));
                }
                yield return new WaitForSeconds(0.40f);
            }
            else
            {
                BossHudOverlay.ShowSkillWarning("SONG CÀNG HẮC DIỆN CHẤN ĐỊA!", "OBSIDIAN PINCER CRUSH!", 0.70f, true);
                yield return StartCoroutine(WaitWhileFacingPlayer(0.70f, 12f));
                Vector3 crushPos = transform.position + transform.forward * 3.2f;
                ProceduralSfxManager.PlaySkillExplosion(1.0f);
                MultiClassPlayerController.TriggerGlobalCameraShake(0.28f, 0.34f);
                StartCoroutine(SpawnBossShockwaveRoutine(crushPos, 1.1f, 8.8f, 0.42f, new Color(0.95f, 0.28f, 0.16f), new Color(1.0f, 0.85f, 0.28f)));
                if (_player != null && Vector3.Distance(_player.position, crushPos) <= 8.8f)
                    DealDamageToPlayer(92f);
                yield return new WaitForSeconds(0.35f);
            }
        }

        private IEnumerator ReaperArchonBossAttackRoutine()
        {
            _bossAttackCycle = (_bossAttackCycle + 1) % 2;
            BossHudOverlay.SetTrackedBoss(this);
            if (_bossAttackCycle == 0)
            {
                BossHudOverlay.ShowSkillWarning("SONG LIỀM HẮC HỎA TRẢM!", "TWIN BLACKFLAME SCYTHE SEVER!", 0.65f, true);
                yield return StartCoroutine(WaitWhileFacingPlayer(0.65f, 12f));
                for (int wave = 0; wave < 2; wave++)
                {
                    if (_isDead) yield break;
                    FacePlayerSmooth(14f);
                    ProceduralSfxManager.PlaySwordSlash(true);
                    Vector3 origin = transform.position + Vector3.up * 2.1f + transform.forward * 1.5f;
                    Vector3 baseDir = _player != null ? (_player.position + Vector3.up * 1.0f - origin).normalized : transform.forward;
                    for (int s = -1; s <= 1; s++)
                    {
                        Vector3 dir = Quaternion.Euler(0f, s * 13f, 0f) * baseDir;
                        StartCoroutine(BossWaveProjectileRoutine(origin, dir, new Color(1.0f, 0.38f, 0.12f), new Color(3.0f, 0.85f, 0.22f), 80f));
                    }
                    yield return new WaitForSeconds(0.30f);
                }
            }
            else
            {
                BossHudOverlay.ShowSkillWarning("LỐC XOÁY TỬ VONG VỰC THẲM!", "ABYSSAL SOUL REAPER NOVA!", 0.75f, true);
                yield return StartCoroutine(WaitWhileFacingPlayer(0.75f, 11f));
                ProceduralSfxManager.PlaySkillExplosion(1.05f);
                MultiClassPlayerController.TriggerGlobalCameraShake(0.32f, 0.38f);
                StartCoroutine(SpawnBossShockwaveRoutine(transform.position, 1.2f, 10.5f, 0.48f, new Color(1.0f, 0.34f, 0.10f), new Color(1.0f, 0.88f, 0.32f)));
                if (_player != null && Vector3.Distance(_player.position, transform.position) <= 10.5f)
                    DealDamageToPlayer(98f);
                yield return new WaitForSeconds(0.38f);
            }
        }

        #endregion

        // Đã loại bỏ hoàn toàn OnGUI() trên từng instance ProceduralEnemy (tránh 60x3 callback IMGUI/frame!).
        // Toàn bộ Thanh HP Boss & Cảnh báo chiêu đã do singleton BossHudOverlay đảm nhiệm.

        private static Mesh _bossRingMesh;
        private static Mesh _bossDiscMesh;
        private static Mesh _bossSpikeMesh;
        private static Mesh _bossBladeMesh;
        private static Mesh _bossCrescentMesh;

        private static void EnsureBossSharedMeshes()
        {
            if (_bossRingMesh == null) _bossRingMesh = BuildBossHollowRingMesh(36, 0.80f, 1.0f);
            if (_bossDiscMesh == null) _bossDiscMesh = BuildBossDiscMesh(32);
            if (_bossSpikeMesh == null) _bossSpikeMesh = BuildBossSpikeConeMesh(8);
            if (_bossBladeMesh == null) _bossBladeMesh = BuildBossDiamondBladeMesh();
            if (_bossCrescentMesh == null) _bossCrescentMesh = BuildBossCrescentMesh(20, 155f);
        }

        private static void FinalizeSafePbrMesh(Mesh mesh, Vector3[] explicitNormals = null)
        {
            var verts = mesh.vertices;
            int n = verts.Length;

            // 1. Gán UV hợp lệ nếu chưa có (tránh ddx/ddy UV = 0 trong URP Lit Normal Map)
            if (mesh.uv == null || mesh.uv.Length != n)
            {
                var uvs = new Vector2[n];
                for (int i = 0; i < n; i++)
                {
                    Vector3 v = verts[i];
                    uvs[i] = new Vector2(v.x + v.z * 0.5f, v.y + v.z * 0.5f);
                }
                mesh.uv = uvs;
            }

            // 2. Tính hoặc gán Normals và bảo vệ tuyệt đối không có Normal = (0,0,0) -> chống NaN trong Bloom!
            if (explicitNormals != null && explicitNormals.Length == n)
                mesh.normals = explicitNormals;
            else
                mesh.RecalculateNormals();

            var norms = mesh.normals;
            if (norms == null || norms.Length != n)
                norms = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 nm = norms[i];
                if (float.IsNaN(nm.x) || float.IsNaN(nm.y) || float.IsNaN(nm.z) || nm.sqrMagnitude < 0.0001f)
                    norms[i] = Vector3.up;
                else
                    norms[i] = nm.normalized;
            }
            mesh.normals = norms;

            // 3. Tính Tangents và bảo vệ tuyệt đối không có Tangent = (0,0,0,0) -> chống chia cho 0 trong URP _NORMALMAP!
            mesh.RecalculateTangents();
            var tangs = mesh.tangents;
            if (tangs == null || tangs.Length != n)
                tangs = new Vector4[n];
            for (int i = 0; i < n; i++)
            {
                Vector4 tg = tangs[i];
                float lenSq = tg.x * tg.x + tg.y * tg.y + tg.z * tg.z;
                if (float.IsNaN(lenSq) || float.IsInfinity(lenSq) || lenSq < 0.0001f)
                {
                    Vector3 nm = norms[i];
                    Vector3 refAxis = Mathf.Abs(nm.y) < 0.9f ? Vector3.up : Vector3.right;
                    Vector3 ortho = Vector3.Cross(refAxis, nm).normalized;
                    tangs[i] = new Vector4(ortho.x, ortho.y, ortho.z, 1f);
                }
                else
                {
                    float inv = 1f / Mathf.Sqrt(lenSq);
                    tangs[i] = new Vector4(tg.x * inv, tg.y * inv, tg.z * inv, tg.w < 0f ? -1f : 1f);
                }
            }
            mesh.tangents = tangs;
            mesh.RecalculateBounds();
        }

        private static Mesh BuildBossHollowRingMesh(int segs, float innerR, float outerR)
        {
            // Tách riêng vertex mặt trên (+Y) và mặt dưới (-Y) để Normal KHÔNG BAO GIỜ cộng triệt tiêu thành (0,0,0)!
            var mesh = new Mesh { name = "BossHollowRing" };
            int topCount = segs * 2;
            var verts = new Vector3[topCount * 2];
            var norms = new Vector3[topCount * 2];
            var uvs = new Vector2[topCount * 2];
            var tris = new int[segs * 12];

            for (int i = 0; i < segs; i++)
            {
                float u = i / (float)segs;
                float a = u * Mathf.PI * 2f;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                Vector3 pIn = new Vector3(c * innerR, 0f, s * innerR);
                Vector3 pOut = new Vector3(c * outerR, 0f, s * outerR);

                int t0 = i * 2;
                verts[t0] = pIn;      norms[t0] = Vector3.up;   uvs[t0] = new Vector2(u, 0f);
                verts[t0 + 1] = pOut; norms[t0 + 1] = Vector3.up; uvs[t0 + 1] = new Vector2(u, 1f);

                int b0 = topCount + i * 2;
                verts[b0] = pIn;      norms[b0] = Vector3.down; uvs[b0] = new Vector2(u, 0f);
                verts[b0 + 1] = pOut; norms[b0 + 1] = Vector3.down; uvs[b0 + 1] = new Vector2(u, 1f);
            }
            int ti = 0;
            for (int i = 0; i < segs; i++)
            {
                int i0 = i * 2, i1 = i0 + 1;
                int n0 = ((i + 1) % segs) * 2, n1 = n0 + 1;
                // Mặt trên hướng +Y
                tris[ti++] = i0; tris[ti++] = n0; tris[ti++] = n1;
                tris[ti++] = i0; tris[ti++] = n1; tris[ti++] = i1;
                // Mặt dưới hướng -Y (dùng bộ đỉnh riêng!)
                int bi0 = topCount + i0, bi1 = topCount + i1;
                int bn0 = topCount + n0, bn1 = topCount + n1;
                tris[ti++] = bi0; tris[ti++] = bn1; tris[ti++] = bn0;
                tris[ti++] = bi0; tris[ti++] = bi1; tris[ti++] = bn1;
            }
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            FinalizeSafePbrMesh(mesh, norms);
            return mesh;
        }

        private static Mesh BuildBossDiscMesh(int segs)
        {
            var mesh = new Mesh { name = "BossFlatDisc" };
            int topCount = segs + 1;
            var verts = new Vector3[topCount * 2];
            var norms = new Vector3[topCount * 2];
            var uvs = new Vector2[topCount * 2];
            var tris = new int[segs * 6];

            verts[0] = Vector3.zero; norms[0] = Vector3.up; uvs[0] = new Vector2(0.5f, 0.5f);
            verts[topCount] = Vector3.zero; norms[topCount] = Vector3.down; uvs[topCount] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                Vector3 p = new Vector3(c, 0f, s);
                Vector2 uv = new Vector2(c * 0.5f + 0.5f, s * 0.5f + 0.5f);
                verts[i + 1] = p; norms[i + 1] = Vector3.up; uvs[i + 1] = uv;
                verts[topCount + i + 1] = p; norms[topCount + i + 1] = Vector3.down; uvs[topCount + i + 1] = uv;
            }
            int ti = 0;
            for (int i = 0; i < segs; i++)
            {
                int cur = i + 1;
                int nxt = (i + 1) % segs + 1;
                tris[ti++] = 0; tris[ti++] = nxt; tris[ti++] = cur;
                tris[ti++] = topCount; tris[ti++] = topCount + cur; tris[ti++] = topCount + nxt;
            }
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            FinalizeSafePbrMesh(mesh, norms);
            return mesh;
        }

        private static Mesh BuildBossSpikeConeMesh(int sides)
        {
            var mesh = new Mesh { name = "BossSpikeCone" };
            var verts = new Vector3[sides + 2];
            var uvs = new Vector2[sides + 2];
            verts[0] = new Vector3(0f, 1f, 0f); uvs[0] = new Vector2(0.5f, 1f);
            verts[1] = Vector3.zero;            uvs[1] = new Vector2(0.5f, 0f);
            for (int i = 0; i < sides; i++)
            {
                float u = i / (float)sides;
                float a = u * Mathf.PI * 2f;
                verts[i + 2] = new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f);
                uvs[i + 2] = new Vector2(u, 0f);
            }
            var tris = new int[sides * 6];
            int ti = 0;
            for (int i = 0; i < sides; i++)
            {
                int c = i + 2;
                int n = (i + 1) % sides + 2;
                tris[ti++] = 0; tris[ti++] = n; tris[ti++] = c;
                tris[ti++] = 1; tris[ti++] = c; tris[ti++] = n;
            }
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            FinalizeSafePbrMesh(mesh);
            return mesh;
        }

        private static Mesh BuildBossDiamondBladeMesh()
        {
            var mesh = new Mesh { name = "BossDiamondBlade" };
            Vector3[] v =
            {
                new Vector3(0f, 0f, 1.0f),
                new Vector3(-0.5f, 0f, 0.78f),
                new Vector3(0.5f, 0f, 0.78f),
                new Vector3(0f, 0.5f, 0.78f),
                new Vector3(0f, -0.5f, 0.78f),
                new Vector3(-0.44f, 0f, 0.0f),
                new Vector3(0.44f, 0f, 0.0f),
                new Vector3(0f, 0.5f, 0.0f),
                new Vector3(0f, -0.5f, 0.0f)
            };
            Vector2[] uv =
            {
                new Vector2(0.5f, 1.0f),
                new Vector2(0.0f, 0.78f),
                new Vector2(1.0f, 0.78f),
                new Vector2(0.5f, 0.78f),
                new Vector2(0.5f, 0.78f),
                new Vector2(0.0f, 0.0f),
                new Vector2(1.0f, 0.0f),
                new Vector2(0.5f, 0.0f),
                new Vector2(0.5f, 0.0f)
            };
            int[] t =
            {
                0, 3, 1,  0, 2, 3,  0, 1, 4,  0, 4, 2,
                1, 3, 7,  1, 7, 5,
                3, 2, 6,  3, 6, 7,
                4, 1, 5,  4, 5, 8,
                2, 4, 8,  2, 8, 6,
                5, 7, 6,  5, 6, 8
            };
            mesh.vertices = v;
            mesh.uv = uv;
            mesh.triangles = t;
            FinalizeSafePbrMesh(mesh);
            return mesh;
        }

        private static Mesh BuildBossCrescentMesh(int segs, float arcDeg)
        {
            var mesh = new Mesh { name = "BossCrescentArc" };
            int topCount = (segs + 1) * 2;
            var verts = new Vector3[topCount * 2];
            var norms = new Vector3[topCount * 2];
            var uvs = new Vector2[topCount * 2];
            var tris = new int[segs * 12];
            float halfRad = arcDeg * 0.5f * Mathf.Deg2Rad;
            for (int i = 0; i <= segs; i++)
            {
                float u = i / (float)segs;
                float ang = Mathf.Lerp(-halfRad, halfRad, u);
                float taper = Mathf.Sin(u * Mathf.PI);
                float outerR = 1.0f;
                float innerR = Mathf.Lerp(0.98f, 0.54f, taper);
                float sx = Mathf.Sin(ang), cz = Mathf.Cos(ang);
                Vector3 pIn = new Vector3(sx * innerR, 0f, cz * innerR);
                Vector3 pOut = new Vector3(sx * outerR, 0f, cz * outerR);

                int t0 = i * 2;
                verts[t0] = pIn;      norms[t0] = Vector3.up;   uvs[t0] = new Vector2(u, 0f);
                verts[t0 + 1] = pOut; norms[t0 + 1] = Vector3.up; uvs[t0 + 1] = new Vector2(u, 1f);

                int b0 = topCount + i * 2;
                verts[b0] = pIn;      norms[b0] = Vector3.down; uvs[b0] = new Vector2(u, 0f);
                verts[b0 + 1] = pOut; norms[b0 + 1] = Vector3.down; uvs[b0 + 1] = new Vector2(u, 1f);
            }
            int ti = 0;
            for (int i = 0; i < segs; i++)
            {
                int i0 = i * 2, i1 = i0 + 1, n0 = i0 + 2, n1 = i0 + 3;
                tris[ti++] = i0; tris[ti++] = n0; tris[ti++] = n1;
                tris[ti++] = i0; tris[ti++] = n1; tris[ti++] = i1;

                int bi0 = topCount + i0, bi1 = topCount + i1, bn0 = topCount + n0, bn1 = topCount + n1;
                tris[ti++] = bi0; tris[ti++] = bn1; tris[ti++] = bn0;
                tris[ti++] = bi0; tris[ti++] = bi1; tris[ti++] = bn1;
            }
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            FinalizeSafePbrMesh(mesh, norms);
            return mesh;
        }

        private static readonly Dictionary<Material, Material> _noNormalMapMatCache = new Dictionary<Material, Material>();

        private static Material GetSafeProceduralMeshMat(Material srcMat)
        {
            if (srcMat == null) return null;
            if (!srcMat.IsKeywordEnabled("_NORMALMAP") && (!srcMat.HasProperty("_BumpMap") || srcMat.GetTexture("_BumpMap") == null))
                return srcMat;
            if (_noNormalMapMatCache.TryGetValue(srcMat, out Material cached) && cached != null)
                return cached;

            // Tắt _NORMALMAP trên mesh procedural vát nhọn/seam 360° để tránh nội suy Tangent qua 0 gây NaN Bloom lập lờ trắng!
            var clean = new Material(srcMat);
            clean.DisableKeyword("_NORMALMAP");
            if (clean.HasProperty("_BumpMap")) clean.SetTexture("_BumpMap", null);
            if (clean.HasProperty("_BumpScale")) clean.SetFloat("_BumpScale", 0f);
            _noNormalMapMatCache[srcMat] = clean;
            return clean;
        }

        private GameObject MakeMeshPart(string name, Transform parent, Mesh mesh, Vector3 localPos, Quaternion localRot, Vector3 scale, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetSafeProceduralMeshMat(mat);
            return go;
        }

        private GameObject MakePrimitivePart(string name, Transform parent, PrimitiveType type, Vector3 localPos, Quaternion localRot, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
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

        private Material CreateBossVfxMat(Color color, bool additive)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var mat = new Material(s);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + (additive ? 120 : 60);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            return mat;
        }

        private IEnumerator SpawnBossTelegraphRoutine(Vector3 center, float radius, float duration, Color color)
        {
            EnsureBossSharedMeshes();
            var root = new GameObject("BossTelegraphCircle");
            root.transform.position = center + Vector3.up * 0.14f;

            // Dùng Alpha Blend dịu (không Additive HDR) để vòng cảnh báo tròn rõ màu, không bao giờ lóa trắng!
            Material ringMat = CreateBossVfxMat(new Color(color.r, color.g, color.b, 0.78f), false);
            Material fillMat = CreateBossVfxMat(new Color(color.r, color.g, color.b, 0.20f), false);

            var outer = MakeMeshPart("TeleOuterRing", root.transform, _bossRingMesh, Vector3.zero, Quaternion.identity, new Vector3(radius, 1f, radius), ringMat);
            var innerFill = MakeMeshPart("TeleFillDisc", root.transform, _bossDiscMesh, Vector3.up * 0.02f, Quaternion.identity, new Vector3(0.1f, 1f, 0.1f), fillMat);
            var innerRing = MakeMeshPart("TeleProgressRing", root.transform, _bossRingMesh, Vector3.up * 0.04f, Quaternion.identity, new Vector3(0.1f, 1f, 0.1f), ringMat);
            outer.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            innerFill.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            innerRing.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            float t = 0f;
            while (t < duration && root != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / Mathf.Max(0.05f, duration));
                float curR = Mathf.Lerp(radius * 0.08f, radius, u);
                outer.transform.Rotate(0f, 85f * Time.deltaTime, 0f, Space.Self);
                innerFill.transform.localScale = new Vector3(curR, 1f, curR);
                innerRing.transform.localScale = new Vector3(curR, 1f, curR);
                innerRing.transform.Rotate(0f, -140f * Time.deltaTime, 0f, Space.Self);
                yield return null;
            }
            if (root != null) Destroy(root);
            Destroy(ringMat);
            Destroy(fillMat);
        }

        private IEnumerator SpawnBossShockwaveRoutine(Vector3 center, float startR, float endR, float duration, Color outerCol, Color innerCol)
        {
            EnsureBossSharedMeshes();
            var root = new GameObject("BossShockwaveRing");
            root.transform.position = center + Vector3.up * 0.28f;

            Material mat1 = CreateBossVfxMat(new Color(outerCol.r, outerCol.g, outerCol.b, 0.68f), true);
            Material mat2 = CreateBossVfxMat(new Color(innerCol.r, innerCol.g, innerCol.b, 0.58f), true);

            var r1 = MakeMeshPart("WaveOuter", root.transform, _bossRingMesh, Vector3.zero, Quaternion.identity, new Vector3(startR, 1f, startR), mat1);
            var r2 = MakeMeshPart("WaveInner", root.transform, _bossRingMesh, Vector3.up * 0.35f, Quaternion.identity, new Vector3(startR * 0.72f, 1f, startR * 0.72f), mat2);
            r1.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r2.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            float t = 0f;
            while (t < duration && root != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / Mathf.Max(0.05f, duration));
                float ease = 1f - (1f - u) * (1f - u);
                float s1 = Mathf.Lerp(startR, endR, ease);
                float s2 = Mathf.Lerp(startR * 0.72f, endR * 0.85f, ease);
                r1.transform.localScale = new Vector3(s1, 1f, s1);
                r2.transform.localScale = new Vector3(s2, 1f, s2);
                r1.transform.Rotate(0f, 120f * Time.deltaTime, 0f, Space.Self);
                r2.transform.Rotate(0f, -160f * Time.deltaTime, 0f, Space.Self);

                float a = 1f - u;
                Color c1 = new Color(outerCol.r, outerCol.g, outerCol.b, 0.68f * a);
                Color c2 = new Color(innerCol.r, innerCol.g, innerCol.b, 0.58f * a);
                if (mat1.HasProperty("_BaseColor")) mat1.SetColor("_BaseColor", c1);
                if (mat2.HasProperty("_BaseColor")) mat2.SetColor("_BaseColor", c2);
                yield return null;
            }
            if (root != null) Destroy(root);
            Destroy(mat1);
            Destroy(mat2);
        }

        private Transform MakePivot(string name, Transform parent, Vector3 localPos)
        {
            var go = new GameObject(name + "Pivot");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        private static Mesh GetSharedUnitCubeMesh()
        {
            if (_sharedUnitCubeMesh != null) return _sharedUnitCubeMesh;
            _sharedUnitCubeMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            if (_sharedUnitCubeMesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _sharedUnitCubeMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                if (Application.isPlaying) Destroy(tmp);
                else DestroyImmediate(tmp);
            }
            return _sharedUnitCubeMesh;
        }

        private GameObject MakePart(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = GetSharedUnitCubeMesh();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            // Tắt đổ bóng trên các chi tiết viền/mắt/đinh tán siêu nhỏ để giảm >65% chi phí ShadowCaster cho 60 quái!
            if (Mathf.Abs(scale.x * scale.y * scale.z) < 0.045f)
            {
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            return go;
        }

        private GameObject CreateEmissiveCube(string name, Vector3 pos, Vector3 scale, Color color, Color emission)
        {
            var go = new GameObject(name);
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = GetSharedUnitCubeMesh();
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = MakeMat(s, color, emission);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        private static readonly Dictionary<string, Material> _sharedMatCache = new Dictionary<string, Material>();

        private Material MakeMat(Shader shader, Color baseColor, Color? emission = null, float metallic = 0f, float smoothness = 0.2f, PbrSurfaceKind surfaceKind = PbrSurfaceKind.Auto)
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
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            ProceduralPbrTextures.ApplySmartPbr(mat, surfaceKind, metallic, smoothness, strongEmission);
            _sharedMatCache[key] = mat;
            return mat;
        }

        #endregion
    }
}
