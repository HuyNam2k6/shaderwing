using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Shaderwing.Procedural;

namespace Shaderwing
{
    public enum EnemyType
    {
        ArmoredSkeleton,    // 1. Skeleton đội giáp (cận chiến kiếm & khiên)
        OneHornDemon,       // 2. Quỷ 1 sừng (bắn tia sét từ sừng)
        FlowerFlamethrower, // 3. Bông hoa hình người cầm súng phun lửa
        AncientDragonBoss,  // 4. World Boss Đấu Trường: Xích Diễm Long Vương (25,000 HP)
        SkeletonLordBoss,   // 5. Boss Bãi Đất Đỏ: Cốt Vương Thiết Giáp (14,000 HP)
        ThunderDemonBoss,   // 6. Boss Cao Nguyên Đông Bắc: Lôi Đế Độc Giác (18,000 HP)
        InfernoFloraBoss    // 7. Boss Rừng Xanh Phía Tây: Hỏa Hoa Nữ Hoàng (16,000 HP)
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
            _bossGuiWhiteTex = null;
            _bossTitleStyle = null;
            _bossHpTextStyle = null;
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

        private const float CritChance = 0.28f;
        private const float CritDamageMultiplier = 1.65f;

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
        private float _bossLastHitTime = -99f;
        private int _bossAttackCycle;
        private static Texture2D _bossGuiWhiteTex;
        private static GUIStyle _bossTitleStyle;
        private static GUIStyle _bossHpTextStyle;

        public bool IsBoss =>
            enemyType == EnemyType.AncientDragonBoss ||
            enemyType == EnemyType.SkeletonLordBoss ||
            enemyType == EnemyType.ThunderDemonBoss ||
            enemyType == EnemyType.InfernoFloraBoss;

        public float HitRadius =>
            enemyType == EnemyType.AncientDragonBoss ? 5.4f :
            IsBoss ? 2.1f : 0.65f;

        private float _attackTimer;
        private float _walkTime;
        private bool _isAttacking;
        private bool _isDead;
        private Coroutine _hitShakeCo;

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
                    maxHp = 120f;
                    moveSpeed = 4.2f;
                    attackRange = 2.6f;
                    attackCooldown = 1.6f;
                    break;
                case EnemyType.OneHornDemon:
                    maxHp = 150f;
                    moveSpeed = 3.6f;
                    attackRange = 13.5f;
                    attackCooldown = 2.8f;
                    break;
                case EnemyType.FlowerFlamethrower:
                    maxHp = 110f;
                    moveSpeed = 3.2f;
                    attackRange = 9.5f;
                    attackCooldown = 2.6f;
                    break;
                case EnemyType.AncientDragonBoss:
                    maxHp = 5000000f; // 5,000,000 HP — World Boss Rồng Toàn Map 1 (7 kỹ năng Trên Không & Dưới Đất)!
                    moveSpeed = 9.8f;
                    aggroRange = 130f;
                    attackRange = 28.0f;
                    attackCooldown = 2.8f;
                    break;
                case EnemyType.SkeletonLordBoss:
                    maxHp = 14000f;
                    moveSpeed = 4.6f;
                    aggroRange = 28f;
                    attackRange = 8.5f;
                    attackCooldown = 3.6f;
                    break;
                case EnemyType.ThunderDemonBoss:
                    maxHp = 18000f;
                    moveSpeed = 4.2f;
                    aggroRange = 32f;
                    attackRange = 16.0f;
                    attackCooldown = 3.8f;
                    break;
                case EnemyType.InfernoFloraBoss:
                    maxHp = 16000f;
                    moveSpeed = 3.6f;
                    aggroRange = 30f;
                    attackRange = 15.0f;
                    attackCooldown = 3.8f;
                    break;
            }
            currentHp = maxHp;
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
            var pObj = GameObject.FindWithTag("Player");
            if (pObj != null)
            {
                _player = pObj.transform;
                _playerStats = pObj.GetComponent<PlayerStats>();
            }

            // World Boss Xích Diễm Long Vương chỉ xuất hiện vào Ban Đêm
            if (enemyType == EnemyType.AncientDragonBoss)
            {
                SyncNightDragonPresence(true);
            }
        }

        private void SyncNightDragonPresence(bool initialCheck)
        {
            // Luôn đảm bảo Xích Diễm Long Vương đúng chuẩn 5,000,000 HP (tránh giá trị cũ trong scene)
            if (maxHp < 4999999f)
            {
                maxHp = 5000000f;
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

                if (!ActiveEnemies.Contains(this)) ActiveEnemies.Add(this);
                if (_bodyRoot != null) _bodyRoot.gameObject.SetActive(true);
                if (_hpBarRoot != null) _hpBarRoot.gameObject.SetActive(true);
                UpdateHpBar(true);

                IsNightDragonWarningBanner = false;
                NightDragonSpawnAnnouncement = GameSettingsManager.L(
                    "XÍCH DIỄM LONG VƯƠNG (5,000,000 HP) ĐÃ XUẤT HIỆN TẠI ĐẤU TRƯỜNG LONG VƯƠNG!",
                    "CRIMSON DRAGON LORD (5,000,000 HP) HAS APPEARED AT THE DRAGON ARENA!");
                NightDragonAnnouncementTimer = 8.0f;

                if (!ProceduralSkyIslandMap.IsVolcanicMap2 && Application.isPlaying)
                {
                    if (_dragonSpawnIntroCo != null)
                        StopCoroutine(_dragonSpawnIntroCo);
                    _dragonSpawnIntroCo = StartCoroutine(DragonBossSpawnIntroRoutine());
                }
                else
                {
                    ProceduralSfxManager.PlayDragonRoar();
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

            UpdateBurnEffect();
            if (_isDead) return;
            UpdateSwordMarkEffect();
            if (_isDead) return;
            UpdateStunEffect();
            if (_stunTimer > 0f)
            {
                float baseY = enemyType == EnemyType.AncientDragonBoss ? _dragonFlightAltitude : 0f;
                if (_bodyRoot != null)
                    _bodyRoot.localPosition = new Vector3(Mathf.Sin(Time.time * 48f) * 0.08f, baseY, 0f);
                return;
            }

            if (_player == null)
            {
                var pObj = GameObject.FindWithTag("Player");
                if (pObj != null)
                {
                    _player = pObj.transform;
                    _playerStats = pObj.GetComponent<PlayerStats>();
                }
                return;
            }

            if (_attackTimer > 0f) _attackTimer -= Time.deltaTime;

            if (enemyType == EnemyType.AncientDragonBoss)
            {
                UpdateDragonFlyingRoamAndCombat();
                return;
            }

            if (IsBoss)
                AnimateArenaBossContinuous();

            if (_isAttacking) return;

            Vector3 toPlayer = _player.position - transform.position;
            toPlayer.y = 0f;
            float distToPlayer = toPlayer.magnitude;

            Vector3 toHome = _homePos - transform.position;
            toHome.y = 0f;

            float maxLeash = IsBoss ? 14f : 26f;
            if (distToPlayer <= aggroRange && toHome.magnitude < maxLeash)
            {
                // Quay mặt về phía Player
                if (toPlayer.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toPlayer.normalized), (IsBoss ? 4.5f : 10f) * Time.deltaTime);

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
            else if (toHome.magnitude > 2.0f)
            {
                MoveTowards(_homePos);
            }
            else
            {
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
            nextPos.y = SampleGroundOnlyY(nextPos, nextPos.y, 4.5f, 12f);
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
            if (!Application.isPlaying) return;
            UpdateHpBar(false);
        }

        public void TakeDamage(float dmg, bool isBurnTick = false, bool forceCrit = false)
        {
            if (_isDead || _isHiddenForDaytime || dmg <= 0f) return;

            bool isCrit = forceCrit;
            float finalDmg = dmg;
            float effCritChance = _playerStats != null ? _playerStats.CurrentCritChance : CritChance;
            float effCritMult = _playerStats != null ? _playerStats.CurrentCritDamageMultiplier : CritDamageMultiplier;

            if (!isCrit && !isBurnTick && (SusanooController.IsAnySusanooActive || Random.value < effCritChance))
            {
                isCrit = true;
                finalDmg = dmg * effCritMult;
            }
            else if (isCrit && !isBurnTick && SusanooController.IsAnySusanooActive)
            {
                // Đảm bảo sát thương Chí Mạng trong Pháp Tướng cũng được nhân hệ số bạo kích đầy đủ
                finalDmg = dmg * effCritMult;
            }

            currentHp = Mathf.Max(0f, currentHp - finalDmg);
            if (IsBoss)
                _bossLastHitTime = Time.time;

            // Cơ chế Dragon Boy: mỗi đòn đánh trúng quái/Boss cộng Linh Lực vừa phải theo sát thương
            if (!isBurnTick && _playerStats != null)
            {
                int hitPotential = Mathf.Clamp(Mathf.RoundToInt(finalDmg * (IsBoss ? 0.055f : 0.035f)), 1, 16);
                _playerStats.AddPotentialHit(hitPotential);
            }

            float popupY = enemyType == EnemyType.AncientDragonBoss ? 6.80f
                         : (IsBoss ? 4.85f
                         : (enemyType == EnemyType.OneHornDemon ? 2.55f : 1.95f));
            FloatingDamagePopup.Show(transform.position + Vector3.up * popupY, finalDmg, isCrit, isBurnTick);

            if (!isBurnTick)
            {
                CombatFeelManager.RegisterHit(isCrit, finalDmg >= 5000f);
                if (_hitShakeCo != null) StopCoroutine(_hitShakeCo);
                _hitShakeCo = StartCoroutine(HitShakeRoutine());
            }

            UpdateHpBar(true);

            if (currentHp <= 0f)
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
                TakeDamage(85f, false, true);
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
                if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;
                float fallDur = Mathf.Clamp(_dragonFbxAnim.Play("dying", false, 0.12f, 1.0f), 1.0f, 2.4f);
                if (_hpBarRoot != null) _hpBarRoot.gameObject.SetActive(false);
                yield return new WaitForSeconds(fallDur);
            }
            if (_bodyRoot != null)
            {
                _bodyRoot.localPosition = Vector3.zero;
                _bodyRoot.gameObject.SetActive(false);
            }
            if (_hpBarRoot != null)
                _hpBarRoot.gameObject.SetActive(false);

            if (_playerStats != null)
            {
                _playerStats.GainEnergy(IsBoss ? 100f : 15f);
                _playerStats.AddSkillPoints(IsBoss ? 1000 : 90);
                _playerStats.GainExp(enemyType == EnemyType.AncientDragonBoss ? 3500L : (IsBoss ? 800L : 120L));
                _playerStats.RecordEnemyKill(IsBoss, enemyType == EnemyType.AncientDragonBoss);

                if (enemyType == EnemyType.AncientDragonBoss)
                {
                    _killedThisNight = true;
                    CombatFeelManager.TriggerBossKillSlowMo();
                    ProceduralSfxManager.PlayRedLootDrop();
                    SpawnNightDragonBossLoot("LocalPlayer");
                }
                else if (IsBoss)
                {
                    SpawnMonsterGoldDrops(8, 110, 175, 1.8f, 4.5f);
                    string droppedItem = PickRandomWardrobeDrop();
                    _playerStats.NotifyNewWardrobeItem(droppedItem);

                    // 3 Boss khu vực: chỉ 28% cơ hội rơi trang bị (16% Xanh Dương, 8.5% Tím, 3.5% Cam)
                    float bRoll = Random.value;
                    if (bRoll < 0.28f)
                    {
                        GearRarity bossDropRarity = bRoll < 0.035f ? GearRarity.Orange
                                                  : (bRoll < 0.12f ? GearRarity.Purple : GearRarity.Blue);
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
                        float bAng = Random.Range(0f, Mathf.PI * 2f);
                        Vector3 bOff = new Vector3(Mathf.Cos(bAng) * 2.2f, 0f, Mathf.Sin(bAng) * 2.2f);
                        WorldLootDrop.SpawnRedEquipment(transform.position, bOff, bPool[Random.Range(0, bPool.Length)], "", bossDropRarity);
                    }
                }
                else
                {
                    // Quái thường: tỉ lệ rơi trang bị RẤT THẤP (tổng chỉ 3.0% — hiếm khi rơi):
                    // - 42.0%: Rơi 2–4 Xu Vàng 3D
                    // - 2.10%: Trang Bị Xanh Lá (Thanh Phong)
                    // - 0.65%: Trang Bị Xanh Dương (Băng Lam)
                    // - 0.18%: Trang Bị Tím (Tử Hư)
                    // - 0.07%: Trang Bị Cam (Hoàng Kim)
                    // - 55.0%: Không rơi gì cả
                    float roll = Random.value;
                    if (roll < 0.42f)
                    {
                        int coinCount = enemyType == EnemyType.OneHornDemon ? Random.Range(3, 5)
                                      : (enemyType == EnemyType.FlowerFlamethrower ? 3 : Random.Range(2, 4));
                        int minVal = enemyType == EnemyType.OneHornDemon ? 50 : (enemyType == EnemyType.FlowerFlamethrower ? 35 : 25);
                        int maxVal = enemyType == EnemyType.OneHornDemon ? 85 : (enemyType == EnemyType.FlowerFlamethrower ? 60 : 48);
                        SpawnMonsterGoldDrops(coinCount, minVal, maxVal, 1.0f, 2.8f);
                    }
                    else if (roll < 0.45f)
                    {
                        GearRarity dropRarity = roll < 0.4410f ? GearRarity.Green
                                              : (roll < 0.4475f ? GearRarity.Blue
                                              : (roll < 0.4493f ? GearRarity.Purple : GearRarity.Orange));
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

            yield return new WaitForSeconds(IsBoss ? 6.0f : 8.0f);

            // Hồi sinh tại bãi quái gốc
            currentHp = maxHp;
            _displayHpRatio = 1f;
            _lastDisplayedHp = -1;
            _lastDisplayedSwordStacks = 0;
            transform.position = _homePos;
            SnapToGround();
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

            // 1. Mưa 18 Đồng Xu Vàng Rồng văng khắp đấu trường để chạy nhặt
            int coinCount = 18;
            for (int i = 0; i < coinCount; i++)
            {
                float ang = (i / (float)coinCount) * Mathf.PI * 2f + Random.Range(-0.22f, 0.22f);
                float dist = Random.Range(2.4f, 8.2f);
                Vector3 offset = new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                WorldLootDrop.SpawnGoldCoin(center, offset, Random.Range(180, 340));
            }

            // 2. Rơi đúng 1 viên Kim Cương Đỏ Đột Phá (75% cơ hội, không khóa chủ sở hữu)
            if (Random.value < 0.75f)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                Vector3 dOff = new Vector3(Mathf.Cos(ang) * 3.0f, 0f, Mathf.Sin(ang) * 3.0f);
                WorldLootDrop.SpawnRedDiamond(center, dOff);
            }

            // 3. Tỉ lệ hiếm (35% tổng): 12% rơi Trang Bị Đỏ Thần Thoại (khóa 60s cho người kết liễu), 23% rơi Trang Bị Hoàng Kim Cam!
            float wRoll = Random.value;
            if (wRoll < 0.35f)
            {
                GearRarity wRarity = wRoll < 0.12f ? GearRarity.Red : GearRarity.Orange;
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
                       : (IsBoss ? 6.10f
                       : (enemyType == EnemyType.OneHornDemon ? 3.50f
                       : (enemyType == EnemyType.FlowerFlamethrower ? 2.70f : 2.65f)));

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
            UpdateHpBar(true);
        }

        private void UpdateHpBar(bool forceImmediate)
        {
            if (_hpBarRoot == null) return;

            if (_isDead || _isHiddenForDaytime)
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
            }
            _isAttacking = false;
        }

        private IEnumerator SkeletonSlashAttack()
        {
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
                if (_playerStats != null) _playerStats.TakeDamage(8f);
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

            List<GameObject> boltSegments = SpawnZigzagLightning(startPos, targetPos);
            if (_player != null && Vector3.Distance(_player.position, targetPos) < 2.2f && _playerStats != null)
                _playerStats.TakeDamage(12f);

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
                            if (_playerStats != null) _playerStats.TakeDamage(5f);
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

            // Pha 1A: Từ bầu trời cao (y = 24m) lao vút xuống đấu trường (clip gốc: fall)
            if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, 24.0f, 0f);
            if (_dragonFbxAnim != null)
                _dragonFbxAnim.Play("fall", true, 0.04f, 1.15f);

            float t = 0f;
            while (t < diveDur)
            {
                if (_isDead || _isHiddenForDaytime) yield break;
                float dt = Time.deltaTime;
                t += dt;
                ActiveDragonIntroElapsed += dt;
                ActiveDragonIntroRemaining = Mathf.Max(0.02f, totalDur - ActiveDragonIntroElapsed);

                float u = Mathf.Clamp01(t / diveDur);
                float curY = Mathf.Lerp(24.0f, 5.2f, u * u);
                if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, curY, 0f);
                yield return null;
            }

            // Pha 1B: Đáp chân dậm xuống mặt sân Đấu Trường Long Vương (clip gốc: landing)
            if (_dragonFbxAnim != null)
                landDur = Mathf.Clamp(_dragonFbxAnim.Play("landing", false, 0.08f, 1.05f), 0.55f, 0.95f);

            totalDur = diveDur + landDur + roarDur + takeDur + flyAwayDur;
            ActiveDragonIntroDuration = totalDur;

            t = 0f;
            while (t < landDur)
            {
                if (_isDead || _isHiddenForDaytime) yield break;
                float dt = Time.deltaTime;
                t += dt;
                ActiveDragonIntroElapsed += dt;
                ActiveDragonIntroRemaining = Mathf.Max(0.02f, totalDur - ActiveDragonIntroElapsed);

                float u = Mathf.Clamp01(t / landDur);
                float curY = Mathf.SmoothStep(5.2f, 0f, u);
                if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, curY, 0f);
                yield return null;
            }
            if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;

            // Pha 2: Giương cánh ngửa cổ gầm vang uy chấn toàn Map 1 (clip gốc: groundroar + PlayDragonRoar)
            ProceduralSfxManager.PlayDragonRoar();
            if (_dragonFbxAnim != null)
                roarDur = Mathf.Clamp(_dragonFbxAnim.Play("groundroar", false, 0.10f, 1.0f), 1.25f, 2.05f);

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

            // Pha 3: Đập cánh cất cánh lên khỏi mặt sân (clip gốc: takeoff)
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
                _dragonFlightAltitude = Mathf.SmoothStep(0f, 5.8f, u);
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
            Vector3 flyAwayTarget = transform.position + flyAwayDir * 90f;

            t = 0f;
            while (t < flyAwayDur)
            {
                if (_isDead || _isHiddenForDaytime) yield break;
                float dt = Time.deltaTime;
                t += dt;
                ActiveDragonIntroElapsed += dt;
                ActiveDragonIntroRemaining = Mathf.Max(0f, totalDur - ActiveDragonIntroElapsed);

                float u = Mathf.Clamp01(t / flyAwayDur);
                // Tăng tốc dần rồi bay vút lên độ cao bầu trời (5.8m -> 13.5m)
                float speedScale = Mathf.Lerp(0.85f, 1.65f, u);
                _dragonFlightAltitude = Mathf.SmoothStep(5.8f, 13.5f, u);
                if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, _dragonFlightAltitude, 0f);
                FlyMoveTowards(flyAwayTarget, moveSpeed * speedScale, true);
                yield return null;
            }

            _dragonFlightAltitude = 7.2f;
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

        // Sát thương chuẩn World Boss Xích Diễm Long Vương (5,000,000 HP) — tương xứng sức mạnh người chơi Lv.25+
        private const float DragonMeleeDamage = 18000f;
        private const float DragonBreathTickDamage = 8500f;
        private const float DragonBoulderDamage = 22000f;
        private const float DragonImplosionDamage = 38000f;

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

                // Trạng thái Trên Không (flapping)
                if (_dragonFbxAnim != null)
                    _dragonFbxAnim.Play("flapping", true, 0.18f, 1.05f);

                float targetAlt = 3.6f + Mathf.Sin(Time.time * 2.6f) * 0.45f;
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

                float targetAlt = 7.6f + Mathf.Sin(Time.time * 2.2f) * 0.65f;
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
            float landDur = _dragonFbxAnim != null ? Mathf.Clamp(_dragonFbxAnim.Play("landing", false, 0.14f, 1.55f), 1.0f, 2.2f) : 1.2f;
            float t = 0f;
            while (t < landDur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / landDur);
                _dragonFlightAltitude = Mathf.SmoothStep(startAlt, 0f, r);
                if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, _dragonFlightAltitude, 0f);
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
            float takeDur = _dragonFbxAnim != null ? Mathf.Clamp(_dragonFbxAnim.Play("takeoff", false, 0.14f, 1.50f), 1.0f, 2.1f) : 1.2f;
            float t = 0f;
            while (t < takeDur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / takeDur);
                _dragonFlightAltitude = Mathf.SmoothStep(0f, 3.8f, r);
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
                        yield return StartCoroutine(DragonBossSwoopFlyMeleeAttack());
                        break;
                    case 1:
                        yield return StartCoroutine(DragonBossAerialBreathAttack());
                        break;
                    default:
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
                        yield return StartCoroutine(DragonBossGroundMeleeAttack());
                        break;
                    case 4:
                        yield return StartCoroutine(DragonBossGroundBreathAttack());
                        break;
                    case 5:
                        yield return StartCoroutine(DragonBossGroundSkillAttack());
                        break;
                    default:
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
                    StartCoroutine(SpawnBossShockwaveRoutine(hitCenter, 0.9f, 7.5f, 0.36f, new Color(1.0f, 0.38f, 0.06f), new Color(1.0f, 0.88f, 0.32f)));
                    if (_player != null && Vector3.Distance(_player.position, hitCenter) <= 7.8f)
                    {
                        if (_playerStats != null) _playerStats.TakeDamage(DragonMeleeDamage);
                    }
                }
                yield return null;
            }
            _dragonFlightAltitude = 3.6f;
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
            var puff = CreateEmissiveCube("DragonBreathFlame", start, Vector3.one * 0.85f,
                new Color(1.0f, 0.42f, 0.06f), new Color(3.4f, 1.15f, 0.12f));
            puff.hideFlags = HideFlags.DontSave;

            float dur = 0.72f;
            float t = 0f;
            while (t < dur && puff != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                puff.transform.position += dir * 28.0f * Time.deltaTime + Vector3.up * 0.8f * Time.deltaTime;
                puff.transform.localScale = Vector3.one * Mathf.Lerp(0.85f, 2.65f, r) * (1f - r * 0.35f);
                puff.transform.Rotate(220f * Time.deltaTime, 170f * Time.deltaTime, 0f);
                yield return null;
            }
            if (puff != null) Destroy(puff);
        }

        private IEnumerator DragonFireballProjectileRoutine(Vector3 start, Vector3 dir, float scaleMul)
        {
            EnsureBossSharedMeshes();
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var orb = new GameObject("DragonFireballSkill");
            orb.hideFlags = HideFlags.DontSave;
            orb.transform.position = start;
            orb.transform.rotation = Quaternion.LookRotation(dir);
            orb.transform.localScale = Vector3.one * scaleMul;

            MakePrimitivePart("Core", orb.transform, PrimitiveType.Sphere, Vector3.zero, Quaternion.identity, Vector3.one * 0.95f,
                MakeMat(s, new Color(1.0f, 0.92f, 0.50f), new Color(2.4f, 1.45f, 0.28f)));
            Material outerMat = CreateBossVfxMat(new Color(1.0f, 0.30f, 0.05f, 0.88f), true);
            MakePrimitivePart("Aura", orb.transform, PrimitiveType.Sphere, Vector3.zero, Quaternion.identity, Vector3.one * 1.55f, outerMat);
            MakeMeshPart("Tail", orb.transform, _bossSpikeMesh, new Vector3(0f, 0f, -0.45f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(1.0f, 2.6f, 1.0f), outerMat);

            float t = 0f;
            float dur = 1.65f;
            bool hit = false;
            Vector3 lastPos = start;
            while (t < dur && orb != null)
            {
                t += Time.deltaTime;
                orb.transform.position += dir * 24.0f * Time.deltaTime;
                orb.transform.Rotate(0f, 0f, 340f * Time.deltaTime, Space.Self);
                lastPos = orb.transform.position;

                if (!hit && _player != null && Vector3.Distance(lastPos, _player.position + Vector3.up * 1.0f) < 3.0f)
                {
                    hit = true;
                    if (_playerStats != null) _playerStats.TakeDamage(DragonBoulderDamage);
                    break;
                }
                yield return null;
            }
            if (orb != null) Destroy(orb);
            Destroy(outerMat);
            StartCoroutine(SpawnBossShockwaveRoutine(lastPos, 0.8f, 4.8f, 0.34f, new Color(1.0f, 0.38f, 0.06f), new Color(1.0f, 0.90f, 0.32f)));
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

            // 2. KÍCH NỔ LỚN: Gây sát thương 38,000 + Sóng xung kích + HẤT VĂNG NGƯỜI CHƠI RA XA!
            ProceduralSfxManager.PlayDragonRoar();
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
                    if (_playerStats != null) _playerStats.TakeDamage(7f);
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
                    if (_playerStats != null) _playerStats.TakeDamage(12f);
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
            _bossAttackCycle++;
            int mode = _bossAttackCycle % 3;
            if (mode == 1) yield return StartCoroutine(SkeletonBossWhirlwindAttack());
            else if (mode == 2) yield return StartCoroutine(SkeletonBossTripleWaveAttack());
            else yield return StartCoroutine(SkeletonBossBonePillarAttack());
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
                    if (_playerStats != null) _playerStats.TakeDamage(10f);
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
                    new Color(0.20f, 1.0f, 0.54f), new Color(0.75f, 3.4f, 1.3f), 9f));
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
                    if (_playerStats != null) _playerStats.TakeDamage(11f);
                }
            }
            yield return new WaitForSeconds(0.70f);
            for (int i = 0; i < 4; i++) if (pillars[i] != null) Destroy(pillars[i]);
        }

        // --- KỸ NĂNG BOSS 2: LÔI ĐẾ ĐỘC GIÁC (3 CHIÊU) ---
        private IEnumerator ThunderDemonBossAttackRoutine()
        {
            _bossAttackCycle++;
            int mode = _bossAttackCycle % 3;
            if (mode == 1) yield return StartCoroutine(ThunderBossSkyStrikesAttack());
            else if (mode == 2) yield return StartCoroutine(ThunderBossChainVolleyAttack());
            else yield return StartCoroutine(ThunderBossNovaAttack());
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
                    if (_playerStats != null) _playerStats.TakeDamage(11f);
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
                if (_player != null && Vector3.Distance(_player.position, targetPos) < 2.6f && _playerStats != null)
                    _playerStats.TakeDamage(7f);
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

            if (_player != null && Vector3.Distance(_player.position, transform.position) <= 9.5f && _playerStats != null)
                _playerStats.TakeDamage(12f);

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
            _bossAttackCycle++;
            int mode = _bossAttackCycle % 3;
            if (mode == 1) yield return StartCoroutine(FloraBossDualSweepAttack());
            else if (mode == 2) yield return StartCoroutine(FloraBossPetalRainAttack());
            else yield return StartCoroutine(FloraBossVortexAttack());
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
                        if (toP.magnitude <= 13f && Vector3.Dot(transform.forward, toP.normalized) > 0.52f && _playerStats != null)
                            _playerStats.TakeDamage(6f);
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
                    if (_playerStats != null) _playerStats.TakeDamage(10f);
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
                    new Color(1.0f, 0.34f, 0.24f), new Color(3.6f, 0.9f, 0.25f), 8f));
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
            if (enemyType == EnemyType.SkeletonLordBoss)
            {
                // Lưỡi kiếm khí trăng khuyết đứng dọc sắc lẹm!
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
                    if (_playerStats != null) _playerStats.TakeDamage(dmg);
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

        private bool IsPrimaryDisplayedBoss()
        {
            if (IsMap1DragonIntroActive)
                return ActiveDragonIntroBoss == this;

            ProceduralEnemy best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < ActiveEnemies.Count; i++)
            {
                var e = ActiveEnemies[i];
                if (e == null || !e.IsBoss || e._isDead || e._isHiddenForDaytime || e._player == null) continue;
                float distSq = (e._player.position - e.transform.position).sqrMagnitude;
                bool recent = (Time.time - e._bossLastHitTime) <= 8.5f;
                if (distSq > 68f * 68f && !recent) continue;
                float score = recent ? (distSq * 0.25f) : distSq;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = e;
                }
            }
            return best == this;
        }

        #endregion

        private void OnGUI()
        {
            if (!Application.isPlaying || !IsBoss || _isDead || _isHiddenForDaytime) return;
            if (_playerStats != null && _playerStats.hideHud) return;
            if (_player == null || !IsPrimaryDisplayedBoss()) return;

            if (_bossGuiWhiteTex == null)
            {
                _bossGuiWhiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _bossGuiWhiteTex.SetPixel(0, 0, Color.white);
                _bossGuiWhiteTex.Apply();
            }
            if (_bossTitleStyle == null)
            {
                _bossTitleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    font = GameSettingsManager.GetUnicodeUiFont()
                };
            }
            if (_bossHpTextStyle == null)
            {
                _bossHpTextStyle = new GUIStyle(GUI.skin.label)
                {
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    font = GameSettingsManager.GetUnicodeUiFont()
                };
            }

            float uiScale = Mathf.Clamp(Screen.height / 720f, 0.80f, 1.45f);
            float barW = Mathf.Min(Screen.width - 40f, 540f * uiScale);
            float barH = 22f * uiScale;
            float x = (Screen.width - barW) * 0.5f;
            float y = 106f * uiScale;

            // Tiêu đề & màu thanh máu riêng cho từng Boss (đồng bộ cả 9 ngôn ngữ!)
            _bossTitleStyle.fontSize = Mathf.RoundToInt(17f * uiScale);
            string statusTag = "";
            if (_stunTimer > 0f) statusTag += " [" + GameSettingsManager.L("CHOÁNG!", "STUNNED!") + "]";
            if (_burnTimer > 0f) statusTag += " [" + GameSettingsManager.L("THIÊU ĐỐT", "BURNING") + "]";
            if (_swordMarkTimer > 0f && _swordMarkStacks > 0) statusTag += $" [{GameSettingsManager.L("ẤN KIẾM", "SWORD MARK")} x{_swordMarkStacks}]";

            string bossName = enemyType == EnemyType.AncientDragonBoss
                                ? GameSettingsManager.L("✦ XÍCH DIỄM LONG VƯƠNG [WORLD BOSS] ✦", "✦ CRIMSON DRAGON LORD [WORLD BOSS] ✦")
                            : enemyType == EnemyType.SkeletonLordBoss
                                ? GameSettingsManager.L("✦ CỐT VƯƠNG THIẾT GIÁP [BOSS ĐẤT ĐỎ] ✦", "✦ IRONCLAD BONE KING [RED MESA BOSS] ✦")
                            : enemyType == EnemyType.ThunderDemonBoss
                                ? GameSettingsManager.L("✦ LÔI ĐẾ ĐỘC GIÁC [BOSS CAO NGUYÊN] ✦", "✦ THUNDER HORN EMPEROR [HIGHLAND BOSS] ✦")
                                : GameSettingsManager.L("✦ HỎA HOA NỮ HOÀNG [BOSS RỪNG XANH] ✦", "✦ INFERNO FLORA QUEEN [FOREST BOSS] ✦");

            Color bossBarCol = enemyType == EnemyType.AncientDragonBoss ? new Color(0.92f, 0.14f, 0.10f, 1f)
                             : enemyType == EnemyType.SkeletonLordBoss ? new Color(0.16f, 0.78f, 0.38f, 1f)
                             : enemyType == EnemyType.ThunderDemonBoss ? new Color(0.46f, 0.24f, 0.96f, 1f)
                             : new Color(0.96f, 0.32f, 0.16f, 1f);

            string title = bossName + statusTag;

            Rect titleRect = new Rect(x - 40f, y - 2f, barW + 80f, 24f * uiScale);
            GUI.color = new Color(0f, 0f, 0f, 0.90f);
            GUI.Label(new Rect(titleRect.x + 1.5f, titleRect.y + 1.5f, titleRect.width, titleRect.height), title, _bossTitleStyle);
            GUI.color = new Color(1.0f, 0.84f, 0.24f, 1f);
            GUI.Label(titleRect, title, _bossTitleStyle);

            float barY = y + 23f * uiScale;

            // Viền vàng kim & nền tối
            GUI.color = new Color(0.95f, 0.72f, 0.22f, 0.95f);
            GUI.DrawTexture(new Rect(x - 3f, barY - 3f, barW + 6f, barH + 6f), _bossGuiWhiteTex);
            GUI.color = new Color(0.10f, 0.03f, 0.04f, 0.94f);
            GUI.DrawTexture(new Rect(x, barY, barW, barH), _bossGuiWhiteTex);

            float ratio = maxHp > 0.001f ? Mathf.Clamp01(currentHp / maxHp) : 0f;
            float ghostRatio = Mathf.Clamp01(_displayHpRatio);

            // Thanh Ghost tụt chậm màu vàng cam khi ăn combo
            if (ghostRatio > 0.001f)
            {
                GUI.color = new Color(1.0f, 0.82f, 0.25f, 0.88f);
                GUI.DrawTexture(new Rect(x, barY, barW * ghostRatio, barH), _bossGuiWhiteTex);
            }

            // Thanh máu chính theo màu chủ đề từng Boss
            if (ratio > 0.001f)
            {
                GUI.color = bossBarCol;
                GUI.DrawTexture(new Rect(x, barY, barW * ratio, barH), _bossGuiWhiteTex);
                // Dải sáng bóng phía trên thanh máu
                GUI.color = new Color(1.0f, 1.0f, 1.0f, 0.30f);
                GUI.DrawTexture(new Rect(x, barY, barW * ratio, barH * 0.36f), _bossGuiWhiteTex);
            }

            // Chữ HP chính xác ở giữa thanh máu
            _bossHpTextStyle.fontSize = Mathf.RoundToInt(14f * uiScale);
            string hpText = $"{Mathf.CeilToInt(currentHp):N0} / {Mathf.CeilToInt(maxHp):N0} HP  ({ratio * 100f:0.0}%)";
            Rect hpRect = new Rect(x, barY - 1f, barW, barH + 2f);
            GUI.color = new Color(0f, 0f, 0f, 0.92f);
            GUI.Label(new Rect(hpRect.x + 1.5f, hpRect.y + 1.5f, hpRect.width, hpRect.height), hpText, _bossHpTextStyle);
            GUI.color = Color.white;
            GUI.Label(hpRect, hpText, _bossHpTextStyle);
        }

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

        private GameObject CreateEmissiveCube(string name, Vector3 pos, Vector3 scale, Color color, Color emission)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = pos;
            go.transform.localScale = scale;
            Destroy(go.GetComponent<Collider>());
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            go.GetComponent<MeshRenderer>().sharedMaterial = MakeMat(s, color, emission);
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
