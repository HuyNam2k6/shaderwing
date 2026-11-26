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

        // Khớp chuyển động riêng cho các Boss (Rồng, Cốt Vương, Lôi Đế, Hỏa Hoa Nữ Hoàng)
        private Transform _bossNeckPivot, _bossHeadPivot, _bossJawPivot, _bossMouthTip;
        private Transform _bossLeftWingPivot, _bossRightWingPivot, _bossLeftWingTip, _bossRightWingTip;
        private Transform[] _bossTailSegments;
        private Transform _bossAuraRing;
        private Transform _bossBackHalo;
        private Transform _flamethrowerNozzleLeft;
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
            enemyType == EnemyType.AncientDragonBoss ? 4.2f :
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
        private Camera _cachedMainCam;

        public bool IsDead => _isDead;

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
                    maxHp = 25000f;
                    moveSpeed = 3.4f;
                    aggroRange = 36f;
                    attackRange = 16.5f;
                    attackCooldown = 4.2f;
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
        }

        private void Update()
        {
            if (!Application.isPlaying || _isDead) return;

            UpdateBurnEffect();
            if (_isDead) return;
            UpdateSwordMarkEffect();
            if (_isDead) return;
            UpdateStunEffect();
            if (_stunTimer > 0f)
            {
                if (_bodyRoot != null)
                    _bodyRoot.localPosition = new Vector3(Mathf.Sin(Time.time * 48f) * 0.08f, 0f, 0f);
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
                AnimateDragonBossContinuous();
            else if (IsBoss)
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
            if (Physics.Raycast(new Vector3(nextPos.x, nextPos.y + 4f, nextPos.z), Vector3.down, out RaycastHit hit, 10f))
                nextPos.y = hit.point.y;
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

        private void SnapToGround()
        {
            Vector3 pos = transform.position;
            if (Physics.Raycast(new Vector3(pos.x, pos.y + 15f, pos.z), Vector3.down, out RaycastHit hit, 40f))
            {
                pos.y = hit.point.y;
                transform.position = pos;
            }
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying) return;
            UpdateHpBar(false);
        }

        public void TakeDamage(float dmg, bool isBurnTick = false, bool forceCrit = false)
        {
            if (_isDead || dmg <= 0f) return;

            bool isCrit = forceCrit;
            float finalDmg = dmg;
            if (!isCrit && !isBurnTick && (SusanooController.IsAnySusanooActive || Random.value < CritChance))
            {
                isCrit = true;
                finalDmg = dmg * CritDamageMultiplier;
            }
            else if (isCrit && !isBurnTick && SusanooController.IsAnySusanooActive)
            {
                // Đảm bảo sát thương Chí Mạng trong Susanoo cũng được nhân hệ số bạo kích đầy đủ
                finalDmg = dmg * CritDamageMultiplier;
            }

            currentHp = Mathf.Max(0f, currentHp - finalDmg);
            if (IsBoss)
                _bossLastHitTime = Time.time;

            float popupY = enemyType == EnemyType.AncientDragonBoss ? 6.80f
                         : (IsBoss ? 4.85f
                         : (enemyType == EnemyType.OneHornDemon ? 2.55f : 1.95f));
            FloatingDamagePopup.Show(transform.position + Vector3.up * popupY, finalDmg, isCrit, isBurnTick);

            if (!isBurnTick)
            {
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
        /// Gắn Ấn Kiếm Ý (Hệ Kiếm Thánh): làm chậm 35%, chảy máu kiếm khí, đủ 3 tầng nổ bạo kích 75 sát thương!
        /// </summary>
        public void ApplySwordMark(float duration = 4.0f, float bleedDps = 9f, int addStacks = 1)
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
                TakeDamage(75f, false, true);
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
            if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, 0.14f, -0.22f);
            yield return new WaitForSeconds(0.10f);
            if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;
            _hitShakeCo = null;
        }

        private IEnumerator DieAndRespawnRoutine()
        {
            _isDead = true;
            ClearBurnEffect();
            ClearSwordMarkEffect();
            ClearStunEffect();
            if (_hitShakeCo != null)
            {
                StopCoroutine(_hitShakeCo);
                _hitShakeCo = null;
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
                _playerStats.goldCoins += IsBoss ? 500 : 25;
                _playerStats.GainEnergy(IsBoss ? 100f : 15f);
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

            if (_isDead)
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
            if (_hpTextMesh != null && (hpInt != _lastDisplayedHp || isBurning != _lastDisplayedBurn || swordStacks != _lastDisplayedSwordStacks || forceImmediate))
            {
                _lastDisplayedHp = hpInt;
                _lastDisplayedBurn = isBurning;
                _lastDisplayedSwordStacks = swordStacks;

                if (isBurning && hasSwordMark)
                {
                    _hpTextMesh.text = $"{hpInt}/{maxInt} [CHÁY|KIẾM x{swordStacks}]";
                    _hpTextMesh.color = new Color(1.0f, 0.82f, 0.32f, 1f);
                }
                else if (isBurning)
                {
                    _hpTextMesh.text = $"{hpInt}/{maxInt} [CHÁY]";
                    _hpTextMesh.color = new Color(1.0f, 0.82f, 0.32f, 1f);
                }
                else if (hasSwordMark)
                {
                    _hpTextMesh.text = $"{hpInt}/{maxInt} [KIẾM x{swordStacks}]";
                    _hpTextMesh.color = new Color(0.62f, 0.90f, 1.0f, 1f);
                }
                else
                {
                    _hpTextMesh.text = $"{hpInt}/{maxInt}";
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
            Material boneMat = MakeMat(shader, new Color(0.92f, 0.90f, 0.84f), null, 0.05f, 0.22f);
            Material darkBoneMat = MakeMat(shader, new Color(0.16f, 0.14f, 0.18f), null, 0f, 0.1f);
            Material ironMat = MakeMat(shader, new Color(0.50f, 0.54f, 0.62f), null, 0.82f, 0.68f);
            Material ironTrimMat = MakeMat(shader, new Color(0.88f, 0.72f, 0.28f), null, 0.85f, 0.72f);
            Material eyeGlowMat = MakeMat(shader, new Color(0.35f, 0.98f, 0.48f), new Color(0.7f, 2.8f, 0.9f), 0f, 0.5f);

            // Chân xương + ủng giáp sắt bóng kim loại
            _leftLegPivot = MakePivot("Leg_L", _bodyRoot, new Vector3(-0.18f, 0.82f, 0f));
            MakePart("BoneLeg_L", _leftLegPivot, new Vector3(0f, -0.25f, 0f), new Vector3(0.14f, 0.50f, 0.14f), boneMat);
            MakePart("Boot_L", _leftLegPivot, new Vector3(0f, -0.62f, 0.03f), new Vector3(0.22f, 0.34f, 0.26f), ironMat);

            _rightLegPivot = MakePivot("Leg_R", _bodyRoot, new Vector3(0.18f, 0.82f, 0f));
            MakePart("BoneLeg_R", _rightLegPivot, new Vector3(0f, -0.25f, 0f), new Vector3(0.14f, 0.50f, 0.14f), boneMat);
            MakePart("Boot_R", _rightLegPivot, new Vector3(0f, -0.62f, 0.03f), new Vector3(0.22f, 0.34f, 0.26f), ironMat);

            // Xương sống + Giáp ngực sắt + Đai vàng
            MakePart("Spine", _bodyRoot, new Vector3(0f, 1.18f, 0f), new Vector3(0.22f, 0.72f, 0.18f), boneMat);
            MakePart("ChestArmor", _bodyRoot, new Vector3(0f, 1.24f, 0f), new Vector3(0.66f, 0.56f, 0.38f), ironMat);
            MakePart("ArmorTrim", _bodyRoot, new Vector3(0f, 1.24f, 0.20f), new Vector3(0.38f, 0.12f, 0.04f), ironTrimMat);

            // Đầu sọ + Mũ giáp sắt có che tai 2 bên + Mắt, Hốc mũi, Miệng rõ nét
            Transform skull = MakePart("Skull", _bodyRoot, new Vector3(0f, 1.82f, 0f), new Vector3(0.46f, 0.46f, 0.46f), boneMat).transform;
            MakePart("HelmetTop", skull, new Vector3(0f, 0.22f, -0.02f), new Vector3(0.54f, 0.22f, 0.54f), ironMat);
            MakePart("HelmetCrest", skull, new Vector3(0f, 0.36f, 0f), new Vector3(0.10f, 0.16f, 0.52f), ironTrimMat);
            // Che tai giáp 2 bên đầu
            MakePart("EarGuard_L", skull, new Vector3(-0.26f, 0.02f, 0f), new Vector3(0.08f, 0.24f, 0.18f), ironMat);
            MakePart("EarGuard_R", skull, new Vector3(0.26f, 0.02f, 0f), new Vector3(0.08f, 0.24f, 0.18f), ironMat);
            // Mắt, Hốc mũi & Hàm răng
            MakePart("EyeSocket_L", skull, new Vector3(-0.11f, 0.05f, 0.235f), new Vector3(0.11f, 0.09f, 0.02f), darkBoneMat);
            MakePart("EyeSocket_R", skull, new Vector3(0.11f, 0.05f, 0.235f), new Vector3(0.11f, 0.09f, 0.02f), darkBoneMat);
            MakePart("EyeGlow_L", skull, new Vector3(-0.11f, 0.05f, 0.245f), new Vector3(0.055f, 0.055f, 0.02f), eyeGlowMat);
            MakePart("EyeGlow_R", skull, new Vector3(0.11f, 0.05f, 0.245f), new Vector3(0.055f, 0.055f, 0.02f), eyeGlowMat);
            MakePart("NoseCavity", skull, new Vector3(0f, -0.03f, 0.238f), new Vector3(0.06f, 0.07f, 0.025f), darkBoneMat);
            MakePart("Jaw", skull, new Vector3(0f, -0.14f, 0.235f), new Vector3(0.24f, 0.06f, 0.02f), darkBoneMat);

            // Tay trái cầm Khiên sắt + Vai giáp
            _leftArmPivot = MakePivot("Arm_L", _bodyRoot, new Vector3(-0.46f, 1.44f, 0f));
            MakePart("Pauldron_L", _leftArmPivot, new Vector3(0f, 0.05f, 0f), new Vector3(0.32f, 0.26f, 0.36f), ironMat);
            MakePart("BoneArm_L", _leftArmPivot, new Vector3(0f, -0.28f, 0f), new Vector3(0.14f, 0.54f, 0.14f), boneMat);
            MakePart("Shield", _leftArmPivot, new Vector3(-0.14f, -0.46f, 0.18f), new Vector3(0.10f, 0.68f, 0.52f), ironMat);

            // Tay phải cầm Kiếm sắt + Vai giáp
            _rightArmPivot = MakePivot("Arm_R", _bodyRoot, new Vector3(0.46f, 1.44f, 0f));
            MakePart("Pauldron_R", _rightArmPivot, new Vector3(0f, 0.05f, 0f), new Vector3(0.32f, 0.26f, 0.36f), ironMat);
            MakePart("BoneArm_R", _rightArmPivot, new Vector3(0f, -0.28f, 0f), new Vector3(0.14f, 0.54f, 0.14f), boneMat);
            MakePart("SwordGuard", _rightArmPivot, new Vector3(0f, -0.56f, 0.26f), new Vector3(0.28f, 0.08f, 0.08f), ironTrimMat);
            MakePart("SwordBlade", _rightArmPivot, new Vector3(0f, -0.56f, 0.90f), new Vector3(0.10f, 0.06f, 1.25f), ironMat);
        }

        private void BuildOneHornDemon(Shader shader)
        {
            Material demonSkin = MakeMat(shader, new Color(0.66f, 0.12f, 0.24f), null, 0.1f, 0.30f);
            Material demonNose = MakeMat(shader, new Color(0.52f, 0.08f, 0.18f), null, 0.1f, 0.25f);
            Material darkArmor = MakeMat(shader, new Color(0.20f, 0.12f, 0.28f), null, 0.65f, 0.55f);
            Material hornLightningMat = MakeMat(shader, new Color(0.45f, 0.92f, 1.0f), new Color(1.0f, 2.8f, 3.6f), 0.2f, 0.8f);
            Material eyeMat = MakeMat(shader, new Color(1.0f, 0.92f, 0.22f), new Color(3.2f, 2.5f, 0.3f), 0f, 0.5f);
            Material fangMat = MakeMat(shader, new Color(0.98f, 0.96f, 0.90f), null, 0.1f, 0.4f);

            _bodyRoot.localScale = Vector3.one * 1.18f;

            _leftLegPivot = MakePivot("Leg_L", _bodyRoot, new Vector3(-0.22f, 0.84f, 0f));
            MakePart("DemonLeg_L", _leftLegPivot, new Vector3(0f, -0.42f, 0f), new Vector3(0.30f, 0.84f, 0.30f), darkArmor);

            _rightLegPivot = MakePivot("Leg_R", _bodyRoot, new Vector3(0.22f, 0.84f, 0f));
            MakePart("DemonLeg_R", _rightLegPivot, new Vector3(0f, -0.42f, 0f), new Vector3(0.30f, 0.84f, 0.30f), darkArmor);

            // Thân quỷ lực lưỡng + Áo choàng tối
            MakePart("DemonTorso", _bodyRoot, new Vector3(0f, 1.24f, 0f), new Vector3(0.82f, 0.86f, 0.46f), demonSkin);
            MakePart("DemonBelt", _bodyRoot, new Vector3(0f, 0.90f, 0f), new Vector3(0.86f, 0.18f, 0.50f), darkArmor);
            MakePart("DemonCape", _bodyRoot, new Vector3(0f, 1.15f, -0.28f), new Vector3(0.74f, 1.15f, 0.08f), darkArmor);

            // Đầu Quỷ có đầy đủ: Tai quỷ nhọn 2 bên, Lông mày, Mắt vàng rực, Mũi, Miệng có 2 nanh + 1 SỪNG SÉT GIỮA TRÁN
            Transform head = MakePart("DemonHead", _bodyRoot, new Vector3(0f, 1.92f, 0f), new Vector3(0.54f, 0.52f, 0.52f), demonSkin).transform;
            var earL = MakePart("DemonEar_L", head, new Vector3(-0.32f, 0.04f, -0.02f), new Vector3(0.16f, 0.12f, 0.08f), demonSkin);
            earL.transform.localRotation = Quaternion.Euler(0f, 0f, -24f);
            var earR = MakePart("DemonEar_R", head, new Vector3(0.32f, 0.04f, -0.02f), new Vector3(0.16f, 0.12f, 0.08f), demonSkin);
            earR.transform.localRotation = Quaternion.Euler(0f, 0f, 24f);

            MakePart("Brow_L", head, new Vector3(-0.14f, 0.13f, 0.265f), new Vector3(0.14f, 0.04f, 0.03f), darkArmor);
            MakePart("Brow_R", head, new Vector3(0.14f, 0.13f, 0.265f), new Vector3(0.14f, 0.04f, 0.03f), darkArmor);
            MakePart("Eye_L", head, new Vector3(-0.13f, 0.05f, 0.265f), new Vector3(0.11f, 0.07f, 0.03f), eyeMat);
            MakePart("Eye_R", head, new Vector3(0.13f, 0.05f, 0.265f), new Vector3(0.11f, 0.07f, 0.03f), eyeMat);
            MakePart("DemonNose", head, new Vector3(0f, -0.03f, 0.28f), new Vector3(0.08f, 0.08f, 0.06f), demonNose);
            MakePart("Mouth", head, new Vector3(0f, -0.14f, 0.265f), new Vector3(0.24f, 0.07f, 0.03f), darkArmor);
            MakePart("Fang_L", head, new Vector3(-0.08f, -0.12f, 0.278f), new Vector3(0.04f, 0.07f, 0.03f), fangMat);
            MakePart("Fang_R", head, new Vector3(0.08f, -0.12f, 0.278f), new Vector3(0.04f, 0.07f, 0.03f), fangMat);

            // Sừng duy nhất mọc vươn lên từ chính giữa trán (2 đốt hơi cong về trước)
            MakePart("SingleHornBase", head, new Vector3(0f, 0.38f, 0.10f), new Vector3(0.18f, 0.44f, 0.18f), hornLightningMat);
            var hornTipPart = MakePart("SingleHornTip", head, new Vector3(0f, 0.72f, 0.18f), new Vector3(0.11f, 0.42f, 0.11f), hornLightningMat);
            hornTipPart.transform.localRotation = Quaternion.Euler(18f, 0f, 0f);

            var tipObj = new GameObject("HornLightningTip");
            tipObj.transform.SetParent(head, false);
            tipObj.transform.localPosition = new Vector3(0f, 0.94f, 0.24f);
            _hornTip = tipObj.transform;

            _leftArmPivot = MakePivot("Arm_L", _bodyRoot, new Vector3(-0.56f, 1.54f, 0f));
            MakePart("DemonArm_L", _leftArmPivot, new Vector3(0f, -0.34f, 0f), new Vector3(0.28f, 0.70f, 0.28f), demonSkin);

            _rightArmPivot = MakePivot("Arm_R", _bodyRoot, new Vector3(0.56f, 1.54f, 0f));
            MakePart("DemonArm_R", _rightArmPivot, new Vector3(0f, -0.34f, 0f), new Vector3(0.28f, 0.70f, 0.28f), demonSkin);
        }

        private void BuildFlowerFlamethrower(Shader shader)
        {
            Material stemGreen = MakeMat(shader, new Color(0.22f, 0.66f, 0.22f), null, 0f, 0.25f);
            Material leafDark = MakeMat(shader, new Color(0.14f, 0.48f, 0.16f), null, 0f, 0.20f);
            Material centerYellow = MakeMat(shader, new Color(1.0f, 0.85f, 0.24f), null, 0f, 0.22f);
            Material noseOrange = MakeMat(shader, new Color(0.95f, 0.58f, 0.14f), null, 0f, 0.25f);
            Material petalPink = MakeMat(shader, new Color(1.0f, 0.36f, 0.62f), null, 0f, 0.30f);
            Material petalOrange = MakeMat(shader, new Color(1.0f, 0.56f, 0.24f), null, 0f, 0.30f);
            Material gunMetal = MakeMat(shader, new Color(0.36f, 0.38f, 0.44f), null, 0.82f, 0.65f);
            Material fuelRed = MakeMat(shader, new Color(0.92f, 0.20f, 0.12f), null, 0.55f, 0.60f);
            Material nozzleFire = MakeMat(shader, new Color(1.0f, 0.50f, 0.10f), new Color(3.0f, 1.1f, 0.15f), 0.2f, 0.5f);
            Material whiteEye = MakeMat(shader, Color.white, null, 0f, 0.4f);
            Material darkEye = MakeMat(shader, new Color(0.12f, 0.08f, 0.10f), null, 0f, 0.3f);

            // Chân rễ xanh
            _leftLegPivot = MakePivot("Leg_L", _bodyRoot, new Vector3(-0.16f, 0.75f, 0f));
            MakePart("StemLeg_L", _leftLegPivot, new Vector3(0f, -0.38f, 0f), new Vector3(0.20f, 0.75f, 0.20f), stemGreen);

            _rightLegPivot = MakePivot("Leg_R", _bodyRoot, new Vector3(0.16f, 0.75f, 0f));
            MakePart("StemLeg_R", _rightLegPivot, new Vector3(0f, -0.38f, 0f), new Vector3(0.20f, 0.75f, 0.20f), stemGreen);

            // Thân cành xanh + Cổ áo lá + Bình xăng đỏ bóng kim loại sau lưng
            MakePart("StemTorso", _bodyRoot, new Vector3(0f, 1.12f, 0f), new Vector3(0.52f, 0.76f, 0.34f), stemGreen);
            MakePart("LeafCollar", _bodyRoot, new Vector3(0f, 1.50f, 0f), new Vector3(0.68f, 0.14f, 0.52f), leafDark);
            MakePart("FuelTank", _bodyRoot, new Vector3(0f, 1.18f, -0.30f), new Vector3(0.38f, 0.58f, 0.26f), fuelRed);

            // ĐẦU BÔNG HOA: Nhụy vàng có đầy đủ Mắt (trắng+đen), Mũi, Miệng, Tai lá 2 bên + 8 CÁNH HOA nở bung!
            Transform flowerHead = MakePart("FlowerFace", _bodyRoot, new Vector3(0f, 1.86f, 0f), new Vector3(0.50f, 0.50f, 0.34f), centerYellow).transform;
            MakePart("LeafEar_L", flowerHead, new Vector3(-0.30f, 0f, 0.04f), new Vector3(0.14f, 0.16f, 0.08f), stemGreen);
            MakePart("LeafEar_R", flowerHead, new Vector3(0.30f, 0f, 0.04f), new Vector3(0.14f, 0.16f, 0.08f), stemGreen);
            MakePart("FlowerEyeW_L", flowerHead, new Vector3(-0.11f, 0.07f, 0.176f), new Vector3(0.11f, 0.11f, 0.02f), whiteEye);
            MakePart("FlowerEyeW_R", flowerHead, new Vector3(0.11f, 0.07f, 0.176f), new Vector3(0.11f, 0.11f, 0.02f), whiteEye);
            MakePart("FlowerEye_L", flowerHead, new Vector3(-0.11f, 0.07f, 0.186f), new Vector3(0.06f, 0.07f, 0.02f), darkEye);
            MakePart("FlowerEye_R", flowerHead, new Vector3(0.11f, 0.07f, 0.186f), new Vector3(0.06f, 0.07f, 0.02f), darkEye);
            MakePart("FlowerNose", flowerHead, new Vector3(0f, -0.02f, 0.19f), new Vector3(0.07f, 0.06f, 0.05f), noseOrange);
            MakePart("FlowerMouth", flowerHead, new Vector3(0f, -0.12f, 0.18f), new Vector3(0.18f, 0.05f, 0.02f), darkEye);

            for (int i = 0; i < 8; i++)
            {
                float ang = i * 45f * Mathf.Deg2Rad;
                Vector3 pPos = new Vector3(Mathf.Cos(ang) * 0.42f, Mathf.Sin(ang) * 0.42f, -0.02f);
                var petal = MakePart($"Petal_{i}", flowerHead, pPos, new Vector3(0.28f, 0.34f, 0.12f), (i % 2 == 0) ? petalPink : petalOrange);
                petal.transform.localRotation = Quaternion.Euler(0f, 0f, i * 45f - 90f);
            }

            _leftArmPivot = MakePivot("Arm_L", _bodyRoot, new Vector3(-0.38f, 1.38f, 0f));
            MakePart("LeafArm_L", _leftArmPivot, new Vector3(0f, -0.26f, 0f), new Vector3(0.18f, 0.52f, 0.18f), stemGreen);

            _rightArmPivot = MakePivot("Arm_R", _bodyRoot, new Vector3(0.38f, 1.38f, 0f));
            _rightArmPivot.localRotation = Quaternion.Euler(-25f, 0f, 0f);
            MakePart("LeafArm_R", _rightArmPivot, new Vector3(0f, -0.26f, 0f), new Vector3(0.18f, 0.52f, 0.18f), stemGreen);

            MakePart("FlamethrowerBody", _rightArmPivot, new Vector3(0f, -0.52f, 0.35f), new Vector3(0.22f, 0.24f, 0.85f), gunMetal);
            MakePart("FlamethrowerBarrel", _rightArmPivot, new Vector3(0f, -0.52f, 0.92f), new Vector3(0.14f, 0.14f, 0.48f), gunMetal);
            MakePart("FlamethrowerNozzle", _rightArmPivot, new Vector3(0f, -0.52f, 1.20f), new Vector3(0.18f, 0.18f, 0.14f), nozzleFire);

            var nozzleObj = new GameObject("NozzleTip");
            nozzleObj.transform.SetParent(_rightArmPivot, false);
            nozzleObj.transform.localPosition = new Vector3(0f, -0.52f, 1.32f);
            _flamethrowerNozzle = nozzleObj.transform;
        }

        /// <summary>
        /// Dựng mô hình 3D Procedural World Boss: XÍCH DIỄM LONG VƯƠNG (cao ~9m, dài ~14m, sải cánh ~18m).
        /// </summary>
        private void BuildAncientDragonBoss(Shader shader)
        {
            Material crimsonScale = MakeMat(shader, new Color(0.62f, 0.09f, 0.10f), new Color(0.10f, 0.01f, 0.01f), 0.38f, 0.44f, PbrSurfaceKind.DragonScale);
            Material obsidianArmor = MakeMat(shader, new Color(0.13f, 0.10f, 0.16f), null, 0.74f, 0.56f, PbrSurfaceKind.ForgedMetal);
            Material bellyMagma = MakeMat(shader, new Color(0.95f, 0.36f, 0.06f), new Color(1.5f, 0.42f, 0.05f), 0.12f, 0.30f, PbrSurfaceKind.RoughStone);
            Material royalGold = MakeMat(shader, new Color(0.90f, 0.70f, 0.20f), new Color(0.24f, 0.15f, 0.02f), 0.86f, 0.65f, PbrSurfaceKind.ForgedMetal);
            Material wingMembrane = MakeMat(shader, new Color(0.66f, 0.14f, 0.09f), new Color(0.16f, 0.02f, 0.01f), 0.06f, 0.16f, PbrSurfaceKind.WovenCloth);
            Material eyeBlaze = MakeMat(shader, new Color(1.0f, 0.94f, 0.24f), new Color(4.0f, 2.8f, 0.30f), 0f, 0.5f);
            Material fangWhite = MakeMat(shader, new Color(0.88f, 0.85f, 0.78f), null, 0.05f, 0.24f, PbrSurfaceKind.RoughStone);
            Material auraFire = MakeMat(shader, new Color(1.0f, 0.36f, 0.06f), new Color(2.4f, 0.70f, 0.10f), 0f, 0.4f);

            // 1. Vòng hào quang ma pháp xoay dưới chân Boss
            _bossAuraRing = MakePivot("BossAuraRing", _bodyRoot, new Vector3(0f, 0.12f, 0f));
            for (int i = 0; i < 12; i++)
            {
                float ang = i * 30f * Mathf.Deg2Rad;
                Vector3 rp = new Vector3(Mathf.Cos(ang) * 5.2f, 0f, Mathf.Sin(ang) * 5.2f);
                var rune = MakePart($"AuraRune_{i}", _bossAuraRing, rp, new Vector3(1.1f, 0.12f, 0.45f), (i % 2 == 0) ? auraFire : royalGold);
                rune.transform.localRotation = Quaternion.Euler(0f, -i * 30f, 0f);
            }

            // 2. Thân Rồng đồ sộ & giáp ngực nham thạch
            MakePart("DragonChest", _bodyRoot, new Vector3(0f, 3.4f, 0.6f), new Vector3(3.4f, 2.7f, 4.4f), crimsonScale);
            MakePart("DragonBellyGlow", _bodyRoot, new Vector3(0f, 2.35f, 0.8f), new Vector3(2.4f, 0.75f, 3.8f), bellyMagma);
            MakePart("DragonBackPlate", _bodyRoot, new Vector3(0f, 4.75f, 0.3f), new Vector3(2.8f, 0.65f, 4.0f), obsidianArmor);
            MakePart("DragonPelvis", _bodyRoot, new Vector3(0f, 3.0f, -2.2f), new Vector3(2.7f, 2.1f, 2.8f), crimsonScale);

            // Hàng gai sống lưng hoàng kim dọc thân
            for (int s = 0; s < 5; s++)
            {
                float sz = 2.1f - s * 1.15f;
                float sh = 1.15f - s * 0.08f;
                var spike = MakePart($"BackSpike_{s}", _bodyRoot, new Vector3(0f, 5.25f - s * 0.12f, sz), new Vector3(0.32f, sh, 0.52f), royalGold);
                spike.transform.localRotation = Quaternion.Euler(-22f, 0f, 0f);
            }

            // 3. Bốn chân rồng cơ bắp + móng vuốt hoàng kim bám đấu trường
            _leftLegPivot = MakePivot("FrontLeg_L", _bodyRoot, new Vector3(-2.0f, 2.7f, 1.7f));
            MakePart("UpperFL", _leftLegPivot, new Vector3(0f, -0.85f, 0.25f), new Vector3(1.05f, 1.75f, 1.15f), obsidianArmor);
            MakePart("LowerFL", _leftLegPivot, new Vector3(0f, -2.05f, 0.45f), new Vector3(0.88f, 1.25f, 0.98f), crimsonScale);
            MakePart("ClawFL_1", _leftLegPivot, new Vector3(-0.28f, -2.55f, 1.05f), new Vector3(0.24f, 0.34f, 0.72f), royalGold);
            MakePart("ClawFL_2", _leftLegPivot, new Vector3(0f, -2.55f, 1.15f), new Vector3(0.24f, 0.36f, 0.80f), royalGold);
            MakePart("ClawFL_3", _leftLegPivot, new Vector3(0.28f, -2.55f, 1.05f), new Vector3(0.24f, 0.34f, 0.72f), royalGold);

            _rightLegPivot = MakePivot("FrontLeg_R", _bodyRoot, new Vector3(2.0f, 2.7f, 1.7f));
            MakePart("UpperFR", _rightLegPivot, new Vector3(0f, -0.85f, 0.25f), new Vector3(1.05f, 1.75f, 1.15f), obsidianArmor);
            MakePart("LowerFR", _rightLegPivot, new Vector3(0f, -2.05f, 0.45f), new Vector3(0.88f, 1.25f, 0.98f), crimsonScale);
            MakePart("ClawFR_1", _rightLegPivot, new Vector3(-0.28f, -2.55f, 1.05f), new Vector3(0.24f, 0.34f, 0.72f), royalGold);
            MakePart("ClawFR_2", _rightLegPivot, new Vector3(0f, -2.55f, 1.15f), new Vector3(0.24f, 0.36f, 0.80f), royalGold);
            MakePart("ClawFR_3", _rightLegPivot, new Vector3(0.28f, -2.55f, 1.05f), new Vector3(0.24f, 0.34f, 0.72f), royalGold);

            // 2 chân sau vững chãi
            for (int side = -1; side <= 1; side += 2)
            {
                string tag = side < 0 ? "L" : "R";
                var hind = MakePivot($"HindLeg_{tag}", _bodyRoot, new Vector3(side * 1.85f, 2.55f, -2.1f));
                MakePart($"UpperH_{tag}", hind, new Vector3(0f, -0.80f, -0.15f), new Vector3(1.12f, 1.70f, 1.32f), crimsonScale);
                MakePart($"LowerH_{tag}", hind, new Vector3(0f, -1.95f, 0.15f), new Vector3(0.86f, 1.25f, 0.96f), obsidianArmor);
                MakePart($"ClawH_{tag}", hind, new Vector3(0f, -2.42f, 0.72f), new Vector3(0.75f, 0.32f, 0.88f), royalGold);
            }

            // 4. Cổ Rồng vươn cao uy nghi & Đầu Rồng khổng lồ có hàm mở gầm
            _bossNeckPivot = MakePivot("DragonNeck", _bodyRoot, new Vector3(0f, 4.25f, 2.55f));
            var neck1 = MakePart("NeckSeg1", _bossNeckPivot, new Vector3(0f, 0.85f, 0.65f), new Vector3(1.75f, 1.85f, 1.75f), crimsonScale);
            neck1.transform.localRotation = Quaternion.Euler(26f, 0f, 0f);
            MakePart("NeckBelly1", _bossNeckPivot, new Vector3(0f, 0.65f, 1.25f), new Vector3(1.15f, 1.55f, 0.55f), bellyMagma);
            var neck2 = MakePart("NeckSeg2", _bossNeckPivot, new Vector3(0f, 2.15f, 1.35f), new Vector3(1.48f, 1.70f, 1.55f), crimsonScale);
            neck2.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
            MakePart("NeckSpike1", _bossNeckPivot, new Vector3(0f, 1.45f, -0.10f), new Vector3(0.28f, 0.85f, 0.45f), royalGold);
            MakePart("NeckSpike2", _bossNeckPivot, new Vector3(0f, 2.55f, 0.45f), new Vector3(0.26f, 0.82f, 0.42f), royalGold);

            _bossHeadPivot = MakePivot("DragonHead", _bossNeckPivot, new Vector3(0f, 3.05f, 1.85f));
            MakePart("HeadCranium", _bossHeadPivot, new Vector3(0f, 0.32f, 0.35f), new Vector3(1.85f, 1.25f, 2.15f), obsidianArmor);
            MakePart("UpperSnout", _bossHeadPivot, new Vector3(0f, 0.16f, 1.95f), new Vector3(1.38f, 0.72f, 1.75f), crimsonScale);
            MakePart("NoseHorn", _bossHeadPivot, new Vector3(0f, 0.75f, 2.55f), new Vector3(0.28f, 0.72f, 0.36f), royalGold);
            MakePart("Brow_L", _bossHeadPivot, new Vector3(-0.78f, 0.62f, 0.95f), new Vector3(0.45f, 0.24f, 0.88f), obsidianArmor);
            MakePart("Brow_R", _bossHeadPivot, new Vector3(0.78f, 0.62f, 0.95f), new Vector3(0.45f, 0.24f, 0.88f), obsidianArmor);
            MakePart("Eye_L", _bossHeadPivot, new Vector3(-0.84f, 0.38f, 1.10f), new Vector3(0.22f, 0.24f, 0.48f), eyeBlaze);
            MakePart("Eye_R", _bossHeadPivot, new Vector3(0.84f, 0.38f, 1.10f), new Vector3(0.22f, 0.24f, 0.48f), eyeBlaze);

            // Răng nanh hàm trên
            MakePart("UpperFang_L", _bossHeadPivot, new Vector3(-0.48f, -0.26f, 2.38f), new Vector3(0.16f, 0.36f, 0.16f), fangWhite);
            MakePart("UpperFang_R", _bossHeadPivot, new Vector3(0.48f, -0.26f, 2.38f), new Vector3(0.16f, 0.36f, 0.16f), fangWhite);

            // 2 cặp Sừng Hoàng Kim cong vút về sau cực ngầu
            for (int side = -1; side <= 1; side += 2)
            {
                string tag = side < 0 ? "L" : "R";
                var h1 = MakePart($"MainHorn1_{tag}", _bossHeadPivot, new Vector3(side * 0.72f, 1.12f, -0.45f), new Vector3(0.32f, 1.45f, 0.34f), royalGold);
                h1.transform.localRotation = Quaternion.Euler(-46f, 0f, side * -18f);
                var h2 = MakePart($"MainHorn2_{tag}", _bossHeadPivot, new Vector3(side * 1.05f, 1.92f, -1.35f), new Vector3(0.22f, 1.35f, 0.24f), royalGold);
                h2.transform.localRotation = Quaternion.Euler(-60f, 0f, side * -24f);
                var hSide = MakePart($"CheekHorn_{tag}", _bossHeadPivot, new Vector3(side * 1.15f, 0.22f, -0.20f), new Vector3(0.20f, 0.92f, 0.22f), royalGold);
                hSide.transform.localRotation = Quaternion.Euler(-55f, 0f, side * -48f);
            }

            // Hàm dưới có khớp xoay để há rộng khi gầm & phun lửa
            _bossJawPivot = MakePivot("DragonJaw", _bossHeadPivot, new Vector3(0f, -0.22f, 0.60f));
            MakePart("LowerJaw", _bossJawPivot, new Vector3(0f, -0.18f, 1.18f), new Vector3(1.18f, 0.42f, 1.75f), crimsonScale);
            MakePart("JawCoreGlow", _bossJawPivot, new Vector3(0f, 0.06f, 0.95f), new Vector3(0.75f, 0.22f, 1.10f), auraFire);
            MakePart("LowerFang_L", _bossJawPivot, new Vector3(-0.42f, 0.16f, 1.75f), new Vector3(0.14f, 0.30f, 0.14f), fangWhite);
            MakePart("LowerFang_R", _bossJawPivot, new Vector3(0.42f, 0.16f, 1.75f), new Vector3(0.14f, 0.30f, 0.14f), fangWhite);

            var mouthObj = new GameObject("DragonMouthTip");
            mouthObj.transform.SetParent(_bossHeadPivot, false);
            mouthObj.transform.localPosition = new Vector3(0f, -0.10f, 2.95f);
            _bossMouthTip = mouthObj.transform;

            // 5. Đôi Cánh Rồng Khổng Lồ 2 khớp (sải rộng ~18m)
            _bossLeftWingPivot = MakePivot("WingRoot_L", _bodyRoot, new Vector3(-1.65f, 4.45f, 0.85f));
            BuildDragonWingHalf(_bossLeftWingPivot, -1f, obsidianArmor, wingMembrane, royalGold, out _bossLeftWingTip);

            _bossRightWingPivot = MakePivot("WingRoot_R", _bodyRoot, new Vector3(1.65f, 4.45f, 0.85f));
            BuildDragonWingHalf(_bossRightWingPivot, 1f, obsidianArmor, wingMembrane, royalGold, out _bossRightWingTip);

            // 6. Đuôi Rồng dài 6 đốt uốn sóng + chóp đuôi gai lửa
            _bossTailSegments = new Transform[6];
            Transform prevTail = _bodyRoot;
            for (int t = 0; t < _bossTailSegments.Length; t++)
            {
                Vector3 localPos = t == 0 ? new Vector3(0f, 2.85f, -3.55f) : new Vector3(0f, -0.18f, -1.45f);
                var segPivot = MakePivot($"TailSeg_{t}", prevTail, localPos);
                float thick = Mathf.Lerp(1.65f, 0.52f, t / 5f);
                MakePart($"TailBody_{t}", segPivot, new Vector3(0f, 0f, -0.68f), new Vector3(thick, thick * 0.85f, 1.55f), (t % 2 == 0) ? crimsonScale : obsidianArmor);
                MakePart($"TailSpike_{t}", segPivot, new Vector3(0f, thick * 0.56f, -0.68f), new Vector3(0.22f, 0.58f - t * 0.05f, 0.38f), royalGold);
                if (t == _bossTailSegments.Length - 1)
                {
                    var tipBlade = MakePart("TailFlameTip", segPivot, new Vector3(0f, 0.15f, -1.75f), new Vector3(0.92f, 0.24f, 1.45f), auraFire);
                    tipBlade.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
                }
                _bossTailSegments[t] = segPivot;
                prevTail = segPivot;
            }
        }

        private void BuildDragonWingHalf(Transform wingRoot, float side, Material boneMat, Material memMat, Material goldMat, out Transform outerTip)
        {
            // Đoạn cánh trong (4.4m)
            var armIn = MakePart("WingBoneIn", wingRoot, new Vector3(side * 2.2f, 0.95f, -0.35f), new Vector3(4.5f, 0.42f, 0.48f), boneMat);
            armIn.transform.localRotation = Quaternion.Euler(0f, side * -12f, side * 22f);
            var memIn = MakePart("WingMemIn", wingRoot, new Vector3(side * 2.1f, 0.15f, -1.65f), new Vector3(4.3f, 0.12f, 2.95f), memMat);
            memIn.transform.localRotation = Quaternion.Euler(14f, side * -12f, side * 18f);
            MakePart("WingThumbClaw", wingRoot, new Vector3(side * 4.25f, 2.05f, 0.25f), new Vector3(0.32f, 0.95f, 0.32f), goldMat);

            // Khớp cánh ngoài (5.2m)
            outerTip = MakePivot("WingTip", wingRoot, new Vector3(side * 4.15f, 1.75f, -0.65f));
            var armOut = MakePart("WingBoneOut", outerTip, new Vector3(side * 2.55f, -0.35f, -0.45f), new Vector3(5.3f, 0.34f, 0.38f), boneMat);
            armOut.transform.localRotation = Quaternion.Euler(0f, side * -8f, side * -12f);
            var memOut = MakePart("WingMemOut", outerTip, new Vector3(side * 2.45f, -0.95f, -1.85f), new Vector3(5.1f, 0.10f, 3.25f), memMat);
            memOut.transform.localRotation = Quaternion.Euler(10f, side * -8f, side * -10f);
            var rib1 = MakePart("WingRib1", outerTip, new Vector3(side * 1.45f, -1.15f, -1.75f), new Vector3(0.22f, 0.20f, 3.35f), boneMat);
            rib1.transform.localRotation = Quaternion.Euler(10f, side * 12f, 0f);
            var rib2 = MakePart("WingRib2", outerTip, new Vector3(side * 3.45f, -1.25f, -1.95f), new Vector3(0.20f, 0.18f, 3.15f), boneMat);
            rib2.transform.localRotation = Quaternion.Euler(8f, side * -16f, 0f);
        }

        private void AnimateDragonBossContinuous()
        {
            float t = Time.time;

            // Vỗ cánh oai phong nhịp nhàng
            float flap = Mathf.Sin(t * 2.4f);
            float wingAngle = 14f + flap * 24f;
            float tipAngle = -10f + Mathf.Sin(t * 2.4f - 0.7f) * 20f;
            if (_bossLeftWingPivot != null)
                _bossLeftWingPivot.localRotation = Quaternion.Euler(0f, 8f, -wingAngle);
            if (_bossRightWingPivot != null)
                _bossRightWingPivot.localRotation = Quaternion.Euler(0f, -8f, wingAngle);
            if (_bossLeftWingTip != null)
                _bossLeftWingTip.localRotation = Quaternion.Euler(0f, 0f, -tipAngle);
            if (_bossRightWingTip != null)
                _bossRightWingTip.localRotation = Quaternion.Euler(0f, 0f, tipAngle);

            // Thở & lắc nhẹ cổ + đầu
            if (_bossNeckPivot != null)
                _bossNeckPivot.localRotation = Quaternion.Euler(Mathf.Sin(t * 1.6f) * 5f, Mathf.Sin(t * 0.9f) * 6f, 0f);
            if (_bossJawPivot != null && !_isAttacking)
                _bossJawPivot.localRotation = Quaternion.Euler(6f + Mathf.Sin(t * 2.1f) * 4f, 0f, 0f);

            // Đuôi 6 đốt uốn sóng sin mềm mại
            if (_bossTailSegments != null)
            {
                for (int i = 0; i < _bossTailSegments.Length; i++)
                {
                    if (_bossTailSegments[i] == null) continue;
                    float yaw = Mathf.Sin(t * 2.2f - i * 0.65f) * (10f + i * 2.5f);
                    float pitch = Mathf.Cos(t * 1.8f - i * 0.5f) * 4f;
                    _bossTailSegments[i].localRotation = Quaternion.Euler(pitch, yaw, 0f);
                }
            }

            // Vòng ma pháp xoay chậm dưới chân
            if (_bossAuraRing != null)
                _bossAuraRing.Rotate(0f, 22f * Time.deltaTime, 0f, Space.Self);
        }

        private IEnumerator DragonBossAttackRoutine()
        {
            _bossAttackCycle++;
            if (_bossAttackCycle % 2 == 1)
                yield return StartCoroutine(DragonBossFireBreathAttack());
            else
                yield return StartCoroutine(DragonBossFlameRingSlamAttack());
        }

        private IEnumerator DragonBossFireBreathAttack()
        {
            // Há rộng hàm + tụ cầu lửa rực sáng 0.75s báo hiệu rõ ràng
            Vector3 mouthPos = _bossMouthTip != null ? _bossMouthTip.position : (transform.position + transform.forward * 4.5f + Vector3.up * 5.8f);
            GameObject chargeOrb = CreateEmissiveCube("BossFireCharge", mouthPos, Vector3.one * 0.55f,
                new Color(1.0f, 0.52f, 0.08f), new Color(4.0f, 1.6f, 0.2f));

            float t = 0f;
            while (t < 0.75f)
            {
                t += Time.deltaTime;
                float r = t / 0.75f;
                if (_bossJawPivot != null)
                    _bossJawPivot.localRotation = Quaternion.Euler(Mathf.Lerp(8f, 44f, r), 0f, 0f);
                if (_player != null)
                {
                    Vector3 look = _player.position - transform.position;
                    look.y = 0f;
                    if (look.sqrMagnitude > 0.01f)
                        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look.normalized), 5f * Time.deltaTime);
                }
                if (chargeOrb != null && _bossMouthTip != null)
                {
                    chargeOrb.transform.position = _bossMouthTip.position;
                    chargeOrb.transform.localScale = Vector3.one * Mathf.Lerp(0.45f, 1.45f, r);
                }
                yield return null;
            }
            if (chargeOrb != null) Destroy(chargeOrb);

            // Phun 8 cầu lửa liên tiếp tốc độ vừa phải (dễ né để test combo)
            for (int shot = 0; shot < 8; shot++)
            {
                Vector3 start = _bossMouthTip != null ? _bossMouthTip.position : (transform.position + transform.forward * 4.5f + Vector3.up * 5.5f);
                Vector3 target = _player != null ? (_player.position + Vector3.up * 1.0f) : (start + transform.forward * 14f);
                Vector3 dir = (target - start).normalized;
                dir = Quaternion.Euler(Random.Range(-4f, 4f), Random.Range(-10f, 10f), 0f) * dir;
                StartCoroutine(BossFireballProjectileRoutine(start, dir));
                yield return new WaitForSeconds(0.11f);
            }

            if (_bossJawPivot != null)
                _bossJawPivot.localRotation = Quaternion.Euler(8f, 0f, 0f);
        }

        private IEnumerator BossFireballProjectileRoutine(Vector3 start, Vector3 dir)
        {
            var orb = CreateEmissiveCube("BossFireball", start, Vector3.one * 0.95f,
                new Color(1.0f, 0.34f, 0.06f), new Color(3.8f, 1.1f, 0.14f));

            float dur = 1.15f;
            float t = 0f;
            bool hitPlayer = false;
            while (t < dur && orb != null)
            {
                t += Time.deltaTime;
                orb.transform.position += dir * 18f * Time.deltaTime;
                orb.transform.Rotate(240f * Time.deltaTime, 190f * Time.deltaTime, 0f);
                if (!hitPlayer && _player != null && Vector3.Distance(orb.transform.position, _player.position + Vector3.up * 1.0f) < 1.85f)
                {
                    hitPlayer = true;
                    if (_playerStats != null) _playerStats.TakeDamage(7f);
                    break;
                }
                yield return null;
            }
            if (orb != null) Destroy(orb);
        }

        private IEnumerator DragonBossFlameRingSlamAttack()
        {
            // Hiện vòng cảnh báo đỏ 0.95s rồi dậm tạo sóng lửa
            Vector3 center = transform.position + Vector3.up * 0.25f;
            var warnRing = CreateEmissiveCube("BossSlamWarn", center, new Vector3(17f, 0.10f, 17f),
                new Color(1.0f, 0.12f, 0.08f), new Color(2.4f, 0.22f, 0.10f));

            float t = 0f;
            while (t < 0.95f)
            {
                t += Time.deltaTime;
                float r = t / 0.95f;
                if (_bodyRoot != null)
                    _bodyRoot.localPosition = new Vector3(0f, Mathf.Sin(r * Mathf.PI * 0.5f) * 2.4f, 0f);
                if (warnRing != null)
                {
                    float pulse = 0.85f + 0.15f * Mathf.Sin(t * 24f);
                    warnRing.transform.localScale = new Vector3(17f * pulse, 0.10f, 17f * pulse);
                }
                yield return null;
            }
            if (warnRing != null) Destroy(warnRing);

            // Dậm xuống đất
            if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;
            if (_player != null)
            {
                Vector3 diff = _player.position - transform.position;
                diff.y = 0f;
                if (diff.magnitude <= 9.2f && _player.position.y - transform.position.y < 2.8f)
                {
                    if (_playerStats != null) _playerStats.TakeDamage(12f);
                }
            }

            // Vòng sóng lửa tỏa rộng
            var shock = CreateEmissiveCube("BossFlameWave", transform.position + Vector3.up * 0.55f, new Vector3(4f, 0.65f, 4f),
                new Color(1.0f, 0.44f, 0.08f), new Color(4.0f, 1.4f, 0.18f));
            float st = 0f;
            while (st < 0.45f && shock != null)
            {
                st += Time.deltaTime;
                float sr = st / 0.45f;
                float s = Mathf.Lerp(4f, 20f, sr);
                shock.transform.localScale = new Vector3(s, Mathf.Lerp(0.85f, 0.10f, sr), s);
                yield return null;
            }
            if (shock != null) Destroy(shock);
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
            Material boneMat = MakeMat(shader, new Color(0.92f, 0.90f, 0.84f), null, 0.08f, 0.25f);
            Material darkArmor = MakeMat(shader, new Color(0.16f, 0.18f, 0.24f), null, 0.86f, 0.72f);
            Material goldTrim = MakeMat(shader, new Color(0.95f, 0.78f, 0.26f), new Color(0.32f, 0.22f, 0.04f), 0.88f, 0.75f);
            Material soulGreen = MakeMat(shader, new Color(0.22f, 1.0f, 0.56f), new Color(0.65f, 3.2f, 1.35f), 0.1f, 0.6f);
            Material capeDark = MakeMat(shader, new Color(0.08f, 0.14f, 0.12f), null, 0.1f, 0.2f);

            _bodyRoot.localScale = Vector3.one * 2.15f;

            // Vòng linh hồn xanh lục xoay dưới chân
            _bossAuraRing = MakePivot("BossAuraRing", _bodyRoot, new Vector3(0f, 0.05f, 0f));
            for (int i = 0; i < 8; i++)
            {
                float ang = i * 45f * Mathf.Deg2Rad;
                var rune = MakePart($"SoulRune_{i}", _bossAuraRing, new Vector3(Mathf.Cos(ang) * 1.45f, 0f, Mathf.Sin(ang) * 1.45f),
                    new Vector3(0.38f, 0.05f, 0.18f), (i % 2 == 0) ? soulGreen : goldTrim);
                rune.transform.localRotation = Quaternion.Euler(0f, -i * 45f, 0f);
            }

            _leftLegPivot = MakePivot("Leg_L", _bodyRoot, new Vector3(-0.22f, 0.84f, 0f));
            MakePart("LordLeg_L", _leftLegPivot, new Vector3(0f, -0.42f, 0f), new Vector3(0.26f, 0.84f, 0.28f), darkArmor);

            _rightLegPivot = MakePivot("Leg_R", _bodyRoot, new Vector3(0.22f, 0.84f, 0f));
            MakePart("LordLeg_R", _rightLegPivot, new Vector3(0f, -0.42f, 0f), new Vector3(0.26f, 0.84f, 0.28f), darkArmor);

            // Giáp ngực hắc kim + lõi linh hồn xanh lục + áo choàng vương giả
            MakePart("LordTorso", _bodyRoot, new Vector3(0f, 1.28f, 0f), new Vector3(0.86f, 0.78f, 0.48f), darkArmor);
            MakePart("LordChestCore", _bodyRoot, new Vector3(0f, 1.32f, 0.25f), new Vector3(0.26f, 0.26f, 0.06f), soulGreen);
            MakePart("LordBelt", _bodyRoot, new Vector3(0f, 0.90f, 0f), new Vector3(0.90f, 0.16f, 0.52f), goldTrim);
            MakePart("LordCape", _bodyRoot, new Vector3(0f, 1.05f, -0.30f), new Vector3(0.92f, 1.45f, 0.07f), capeDark);

            // Đầu sọ đội Vương Miện Gai Vàng Kim + Mắt Hồn Lục rực cháy
            Transform skull = MakePart("LordSkull", _bodyRoot, new Vector3(0f, 1.92f, 0f), new Vector3(0.48f, 0.48f, 0.48f), boneMat).transform;
            MakePart("CrownBase", skull, new Vector3(0f, 0.24f, 0f), new Vector3(0.56f, 0.14f, 0.56f), goldTrim);
            for (int c = 0; c < 4; c++)
            {
                float ang = c * 90f * Mathf.Deg2Rad;
                MakePart($"CrownSpike_{c}", skull, new Vector3(Mathf.Cos(ang) * 0.24f, 0.40f, Mathf.Sin(ang) * 0.24f),
                    new Vector3(0.10f, 0.24f, 0.10f), goldTrim);
            }
            MakePart("Eye_L", skull, new Vector3(-0.11f, 0.05f, 0.25f), new Vector3(0.10f, 0.07f, 0.03f), soulGreen);
            MakePart("Eye_R", skull, new Vector3(0.11f, 0.05f, 0.25f), new Vector3(0.10f, 0.07f, 0.03f), soulGreen);

            // Tay trái cầm Đại Khiên Hồn Lục
            _leftArmPivot = MakePivot("Arm_L", _bodyRoot, new Vector3(-0.56f, 1.54f, 0f));
            MakePart("Pauldron_L", _leftArmPivot, new Vector3(-0.06f, 0.08f, 0f), new Vector3(0.42f, 0.34f, 0.44f), darkArmor);
            MakePart("ArmBone_L", _leftArmPivot, new Vector3(0f, -0.32f, 0f), new Vector3(0.20f, 0.62f, 0.20f), darkArmor);
            MakePart("GreatShield", _leftArmPivot, new Vector3(-0.18f, -0.48f, 0.22f), new Vector3(0.12f, 1.05f, 0.72f), darkArmor);
            MakePart("ShieldCore", _leftArmPivot, new Vector3(-0.25f, -0.48f, 0.22f), new Vector3(0.05f, 0.55f, 0.36f), soulGreen);

            // Tay phải cầm Đại Kiếm Cự Cốt phát sáng xanh lục (dài ~3.8m sau scale)
            _rightArmPivot = MakePivot("Arm_R", _bodyRoot, new Vector3(0.56f, 1.54f, 0f));
            MakePart("Pauldron_R", _rightArmPivot, new Vector3(0.06f, 0.08f, 0f), new Vector3(0.42f, 0.34f, 0.44f), darkArmor);
            MakePart("ArmBone_R", _rightArmPivot, new Vector3(0f, -0.32f, 0f), new Vector3(0.20f, 0.62f, 0.20f), darkArmor);
            MakePart("GreatSwordGuard", _rightArmPivot, new Vector3(0f, -0.58f, 0.26f), new Vector3(0.48f, 0.12f, 0.12f), goldTrim);
            MakePart("GreatSwordBlade", _rightArmPivot, new Vector3(0f, -0.58f, 1.25f), new Vector3(0.22f, 0.08f, 1.95f), darkArmor);
            MakePart("GreatSwordEdge", _rightArmPivot, new Vector3(0f, -0.58f, 1.30f), new Vector3(0.26f, 0.04f, 1.85f), soulGreen);
        }

        private void BuildThunderDemonBoss(Shader shader)
        {
            Material demonSkin = MakeMat(shader, new Color(0.54f, 0.08f, 0.24f), null, 0.15f, 0.35f);
            Material voidArmor = MakeMat(shader, new Color(0.14f, 0.08f, 0.24f), null, 0.75f, 0.65f);
            Material thunderCyan = MakeMat(shader, new Color(0.35f, 0.92f, 1.0f), new Color(0.95f, 3.0f, 4.2f), 0.2f, 0.85f);
            Material thunderPurple = MakeMat(shader, new Color(0.68f, 0.26f, 1.0f), new Color(1.9f, 0.65f, 3.6f), 0.2f, 0.80f);
            Material eyeGold = MakeMat(shader, new Color(1.0f, 0.94f, 0.22f), new Color(3.6f, 2.8f, 0.3f), 0f, 0.6f);

            _bodyRoot.localScale = Vector3.one * 2.25f;

            // Vòng lôi điện xoay dưới chân
            _bossAuraRing = MakePivot("BossAuraRing", _bodyRoot, new Vector3(0f, 0.05f, 0f));
            for (int i = 0; i < 8; i++)
            {
                float ang = i * 45f * Mathf.Deg2Rad;
                var rune = MakePart($"ThunderRune_{i}", _bossAuraRing, new Vector3(Mathf.Cos(ang) * 1.48f, 0f, Mathf.Sin(ang) * 1.48f),
                    new Vector3(0.40f, 0.05f, 0.16f), (i % 2 == 0) ? thunderCyan : thunderPurple);
                rune.transform.localRotation = Quaternion.Euler(0f, -i * 45f, 0f);
            }

            // Vòng 6 Trống Lôi Thần (Raijin Drums) xoay rực rỡ sau lưng!
            _bossBackHalo = MakePivot("RaijinHalo", _bodyRoot, new Vector3(0f, 1.55f, -0.42f));
            for (int d = 0; d < 6; d++)
            {
                float ang = d * 60f * Mathf.Deg2Rad;
                Vector3 dp = new Vector3(Mathf.Cos(ang) * 0.92f, Mathf.Sin(ang) * 0.92f, 0f);
                MakePart($"ThunderDrum_{d}", _bossBackHalo, dp, new Vector3(0.26f, 0.26f, 0.14f), voidArmor);
                MakePart($"ThunderDrumCore_{d}", _bossBackHalo, dp + new Vector3(0f, 0f, 0.06f), new Vector3(0.16f, 0.16f, 0.06f), (d % 2 == 0) ? thunderCyan : thunderPurple);
            }

            _leftLegPivot = MakePivot("Leg_L", _bodyRoot, new Vector3(-0.24f, 0.86f, 0f));
            MakePart("DemonLeg_L", _leftLegPivot, new Vector3(0f, -0.43f, 0f), new Vector3(0.32f, 0.86f, 0.32f), voidArmor);

            _rightLegPivot = MakePivot("Leg_R", _bodyRoot, new Vector3(0.24f, 0.86f, 0f));
            MakePart("DemonLeg_R", _rightLegPivot, new Vector3(0f, -0.43f, 0f), new Vector3(0.32f, 0.86f, 0.32f), voidArmor);

            MakePart("DemonTorso", _bodyRoot, new Vector3(0f, 1.28f, 0f), new Vector3(0.92f, 0.88f, 0.50f), demonSkin);
            MakePart("DemonArmorChest", _bodyRoot, new Vector3(0f, 1.32f, 0.02f), new Vector3(0.96f, 0.52f, 0.54f), voidArmor);
            MakePart("DemonChestSigil", _bodyRoot, new Vector3(0f, 1.32f, 0.30f), new Vector3(0.26f, 0.30f, 0.05f), thunderCyan);

            Transform head = MakePart("DemonHead", _bodyRoot, new Vector3(0f, 1.96f, 0f), new Vector3(0.56f, 0.54f, 0.54f), demonSkin).transform;
            MakePart("Eye_L", head, new Vector3(-0.14f, 0.05f, 0.28f), new Vector3(0.12f, 0.08f, 0.03f), eyeGold);
            MakePart("Eye_R", head, new Vector3(0.14f, 0.05f, 0.28f), new Vector3(0.12f, 0.08f, 0.03f), eyeGold);

            // Cự Giác Lôi Thần khổng lồ giữa trán + 2 sừng phụ bên thái dương
            MakePart("MegaHornBase", head, new Vector3(0f, 0.44f, 0.10f), new Vector3(0.22f, 0.52f, 0.22f), thunderPurple);
            var tip = MakePart("MegaHornTip", head, new Vector3(0f, 0.88f, 0.20f), new Vector3(0.14f, 0.55f, 0.14f), thunderCyan);
            tip.transform.localRotation = Quaternion.Euler(16f, 0f, 0f);
            MakePart("SideHorn_L", head, new Vector3(-0.34f, 0.26f, 0f), new Vector3(0.10f, 0.32f, 0.10f), thunderCyan).transform.localRotation = Quaternion.Euler(0f, 0f, 32f);
            MakePart("SideHorn_R", head, new Vector3(0.34f, 0.26f, 0f), new Vector3(0.10f, 0.32f, 0.10f), thunderCyan).transform.localRotation = Quaternion.Euler(0f, 0f, -32f);

            var tipObj = new GameObject("HornLightningTip");
            tipObj.transform.SetParent(head, false);
            tipObj.transform.localPosition = new Vector3(0f, 1.18f, 0.26f);
            _hornTip = tipObj.transform;

            _leftArmPivot = MakePivot("Arm_L", _bodyRoot, new Vector3(-0.62f, 1.56f, 0f));
            MakePart("DemonArm_L", _leftArmPivot, new Vector3(0f, -0.36f, 0f), new Vector3(0.32f, 0.74f, 0.32f), demonSkin);
            MakePart("Gauntlet_L", _leftArmPivot, new Vector3(0f, -0.62f, 0f), new Vector3(0.38f, 0.28f, 0.38f), thunderCyan);

            _rightArmPivot = MakePivot("Arm_R", _bodyRoot, new Vector3(0.62f, 1.56f, 0f));
            MakePart("DemonArm_R", _rightArmPivot, new Vector3(0f, -0.36f, 0f), new Vector3(0.32f, 0.74f, 0.32f), demonSkin);
            MakePart("Gauntlet_R", _rightArmPivot, new Vector3(0f, -0.62f, 0f), new Vector3(0.38f, 0.28f, 0.38f), thunderCyan);
        }

        private void BuildInfernoFloraBoss(Shader shader)
        {
            Material stemDark = MakeMat(shader, new Color(0.14f, 0.38f, 0.16f), null, 0f, 0.12f, PbrSurfaceKind.OrganicBark);
            Material vineArmor = MakeMat(shader, new Color(0.22f, 0.48f, 0.18f), null, 0f, 0.14f, PbrSurfaceKind.OrganicBark);
            Material centerSun = MakeMat(shader, new Color(0.95f, 0.78f, 0.16f), new Color(0.85f, 0.55f, 0.08f), 0.05f, 0.20f, PbrSurfaceKind.OrganicBark);
            Material petalCrimson = MakeMat(shader, new Color(0.84f, 0.18f, 0.30f), new Color(0.35f, 0.05f, 0.08f), 0f, 0.16f, PbrSurfaceKind.WovenCloth);
            Material petalFlame = MakeMat(shader, new Color(0.92f, 0.44f, 0.12f), new Color(0.65f, 0.22f, 0.04f), 0f, 0.18f, PbrSurfaceKind.WovenCloth);
            Material gunMetal = MakeMat(shader, new Color(0.24f, 0.26f, 0.32f), null, 0.85f, 0.58f, PbrSurfaceKind.ForgedMetal);
            Material magmaFuel = MakeMat(shader, new Color(1.0f, 0.34f, 0.08f), new Color(2.8f, 0.85f, 0.10f), 0.15f, 0.4f);
            Material darkEye = MakeMat(shader, new Color(0.10f, 0.04f, 0.06f), null, 0f, 0.25f);

            _bodyRoot.localScale = Vector3.one * 2.15f;

            // Vòng hoa lửa xoay dưới chân
            _bossAuraRing = MakePivot("BossAuraRing", _bodyRoot, new Vector3(0f, 0.05f, 0f));
            for (int i = 0; i < 8; i++)
            {
                float ang = i * 45f * Mathf.Deg2Rad;
                var rune = MakePart($"FloraRune_{i}", _bossAuraRing, new Vector3(Mathf.Cos(ang) * 1.45f, 0f, Mathf.Sin(ang) * 1.45f),
                    new Vector3(0.38f, 0.05f, 0.18f), (i % 2 == 0) ? petalFlame : petalCrimson);
                rune.transform.localRotation = Quaternion.Euler(0f, -i * 45f, 0f);
            }

            _leftLegPivot = MakePivot("Leg_L", _bodyRoot, new Vector3(-0.20f, 0.78f, 0f));
            MakePart("RootLeg_L", _leftLegPivot, new Vector3(0f, -0.39f, 0f), new Vector3(0.26f, 0.78f, 0.26f), stemDark);

            _rightLegPivot = MakePivot("Leg_R", _bodyRoot, new Vector3(0.20f, 0.78f, 0f));
            MakePart("RootLeg_R", _rightLegPivot, new Vector3(0f, -0.39f, 0f), new Vector3(0.26f, 0.78f, 0.26f), stemDark);

            MakePart("QueenTorso", _bodyRoot, new Vector3(0f, 1.18f, 0f), new Vector3(0.64f, 0.82f, 0.42f), vineArmor);
            MakePart("LeafMantle", _bodyRoot, new Vector3(0f, 1.54f, 0f), new Vector3(0.92f, 0.18f, 0.64f), stemDark);
            MakePart("MagmaTank_L", _bodyRoot, new Vector3(-0.18f, 1.24f, -0.34f), new Vector3(0.26f, 0.66f, 0.26f), magmaFuel);
            MakePart("MagmaTank_R", _bodyRoot, new Vector3(0.18f, 1.24f, -0.34f), new Vector3(0.26f, 0.66f, 0.26f), magmaFuel);

            // Đầu Đóa Hoa Mặt Trời + 12 Cánh Hoa Lửa xoay phía sau!
            Transform flowerHead = MakePart("QueenFace", _bodyRoot, new Vector3(0f, 1.94f, 0f), new Vector3(0.56f, 0.56f, 0.36f), centerSun).transform;
            MakePart("Eye_L", flowerHead, new Vector3(-0.12f, 0.06f, 0.19f), new Vector3(0.10f, 0.10f, 0.03f), darkEye);
            MakePart("Eye_R", flowerHead, new Vector3(0.12f, 0.06f, 0.19f), new Vector3(0.10f, 0.10f, 0.03f), darkEye);
            MakePart("Mouth", flowerHead, new Vector3(0f, -0.12f, 0.19f), new Vector3(0.20f, 0.06f, 0.03f), darkEye);

            _bossBackHalo = MakePivot("BlazingPetalsRing", flowerHead, new Vector3(0f, 0f, -0.06f));
            for (int i = 0; i < 12; i++)
            {
                float ang = i * 30f * Mathf.Deg2Rad;
                Vector3 pPos = new Vector3(Mathf.Cos(ang) * 0.54f, Mathf.Sin(ang) * 0.54f, 0f);
                var petal = MakePart($"QueenPetal_{i}", _bossBackHalo, pPos, new Vector3(0.28f, 0.44f, 0.12f), (i % 2 == 0) ? petalCrimson : petalFlame);
                petal.transform.localRotation = Quaternion.Euler(0f, 0f, i * 30f - 90f);
            }

            // 2 Tay cầm 2 Khẩu Pháo Phun Lửa Hỏa Ngục song song
            _leftArmPivot = MakePivot("Arm_L", _bodyRoot, new Vector3(-0.46f, 1.42f, 0f));
            _leftArmPivot.localRotation = Quaternion.Euler(-22f, 0f, 0f);
            MakePart("VineArm_L", _leftArmPivot, new Vector3(0f, -0.28f, 0f), new Vector3(0.22f, 0.56f, 0.22f), stemDark);
            MakePart("CannonBody_L", _leftArmPivot, new Vector3(0f, -0.52f, 0.42f), new Vector3(0.26f, 0.28f, 0.96f), gunMetal);
            MakePart("CannonNozzle_L", _leftArmPivot, new Vector3(0f, -0.52f, 0.98f), new Vector3(0.22f, 0.22f, 0.18f), magmaFuel);
            var nozL = new GameObject("NozzleTip_L");
            nozL.transform.SetParent(_leftArmPivot, false);
            nozL.transform.localPosition = new Vector3(0f, -0.52f, 1.15f);
            _flamethrowerNozzleLeft = nozL.transform;

            _rightArmPivot = MakePivot("Arm_R", _bodyRoot, new Vector3(0.46f, 1.42f, 0f));
            _rightArmPivot.localRotation = Quaternion.Euler(-22f, 0f, 0f);
            MakePart("VineArm_R", _rightArmPivot, new Vector3(0f, -0.28f, 0f), new Vector3(0.22f, 0.56f, 0.22f), stemDark);
            MakePart("CannonBody_R", _rightArmPivot, new Vector3(0f, -0.52f, 0.42f), new Vector3(0.26f, 0.28f, 0.96f), gunMetal);
            MakePart("CannonNozzle_R", _rightArmPivot, new Vector3(0f, -0.52f, 0.98f), new Vector3(0.22f, 0.22f, 0.18f), magmaFuel);
            var nozR = new GameObject("NozzleTip_R");
            nozR.transform.SetParent(_rightArmPivot, false);
            nozR.transform.localPosition = new Vector3(0f, -0.52f, 1.15f);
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
            // Chiêu 1: Vòng Trảm Hồn Lục — quay tròn 720° quét đại kiếm tạo 2 vòng kiếm khí xanh lục
            var warn = CreateEmissiveCube("SkelWhirlWarn", transform.position + Vector3.up * 0.18f, new Vector3(13f, 0.08f, 13f),
                new Color(0.15f, 0.95f, 0.45f), new Color(0.4f, 2.2f, 0.8f));
            yield return new WaitForSeconds(0.55f);
            if (warn != null) Destroy(warn);

            float t = 0f;
            bool hit = false;
            var ring = CreateEmissiveCube("SoulWhirlRing", transform.position + Vector3.up * 1.6f, new Vector3(11.5f, 0.22f, 11.5f),
                new Color(0.22f, 1.0f, 0.56f), new Color(0.75f, 3.4f, 1.4f));
            while (t < 0.72f)
            {
                t += Time.deltaTime;
                if (_bodyRoot != null) _bodyRoot.Rotate(0f, 1000f * Time.deltaTime, 0f, Space.Self);
                if (ring != null)
                {
                    ring.transform.position = transform.position + Vector3.up * 1.6f;
                    ring.transform.Rotate(0f, 720f * Time.deltaTime, 0f);
                }
                if (!hit && _player != null && Vector3.Distance(_player.position, transform.position) <= 6.8f)
                {
                    hit = true;
                    if (_playerStats != null) _playerStats.TakeDamage(10f);
                }
                yield return null;
            }
            if (_bodyRoot != null) _bodyRoot.localRotation = Quaternion.identity;
            if (ring != null) Destroy(ring);
        }

        private IEnumerator SkeletonBossTripleWaveAttack()
        {
            // Chiêu 2: Kiếm Khí Xé Đất — bổ đại kiếm phóng 3 luồng sóng xanh lục hình quạt
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-135f, 0f, 0f);
            yield return new WaitForSeconds(0.45f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(35f, 0f, 0f);

            float[] angles = { -22f, 0f, 22f };
            for (int i = 0; i < angles.Length; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, angles[i], 0f) * transform.forward;
                StartCoroutine(BossWaveProjectileRoutine(transform.position + Vector3.up * 1.1f + dir * 1.5f, dir,
                    new Color(0.20f, 1.0f, 0.54f), new Color(0.7f, 3.2f, 1.2f), 9f));
            }
            yield return new WaitForSeconds(0.35f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
        }

        private IEnumerator SkeletonBossBonePillarAttack()
        {
            // Chiêu 3: Địa Ngục Cốt Trụ — hiện 4 vòng cảnh báo rồi 4 cột gai xương trồi đất
            Vector3 center = _player != null ? _player.position : (transform.position + transform.forward * 8f);
            Vector3[] pts = new Vector3[4];
            GameObject[] warns = new GameObject[4];
            for (int i = 0; i < 4; i++)
            {
                float ang = i * 90f * Mathf.Deg2Rad + Random.Range(-0.25f, 0.25f);
                Vector3 p = center + new Vector3(Mathf.Cos(ang) * (i == 0 ? 0.5f : 4.2f), 0f, Mathf.Sin(ang) * (i == 0 ? 0.5f : 4.2f));
                if (Physics.Raycast(p + Vector3.up * 12f, Vector3.down, out RaycastHit h, 28f)) p.y = h.point.y;
                pts[i] = p;
                warns[i] = CreateEmissiveCube($"BoneWarn_{i}", p + Vector3.up * 0.15f, new Vector3(3.4f, 0.08f, 3.4f),
                    new Color(0.22f, 1.0f, 0.55f), new Color(0.6f, 2.6f, 1.0f));
            }

            yield return new WaitForSeconds(0.80f);
            for (int i = 0; i < 4; i++) if (warns[i] != null) Destroy(warns[i]);

            GameObject[] pillars = new GameObject[4];
            bool hit = false;
            for (int i = 0; i < 4; i++)
            {
                pillars[i] = CreateEmissiveCube($"BonePillar_{i}", pts[i] + Vector3.up * 2.2f, new Vector3(1.4f, 4.6f, 1.4f),
                    new Color(0.90f, 0.94f, 0.86f), new Color(0.45f, 1.8f, 0.85f));
                if (!hit && _player != null && Vector3.Distance(_player.position, pts[i]) <= 2.4f)
                {
                    hit = true;
                    if (_playerStats != null) _playerStats.TakeDamage(11f);
                }
            }
            yield return new WaitForSeconds(0.65f);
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
            // Chiêu 1: Lôi Đình Phán Quyết — giáng 5 cột thiên lôi từ trên trời xuống!
            Vector3 center = _player != null ? _player.position : (transform.position + transform.forward * 10f);
            Vector3[] pts = new Vector3[5];
            GameObject[] warns = new GameObject[5];
            for (int i = 0; i < 5; i++)
            {
                float ang = i * 72f * Mathf.Deg2Rad;
                float rad = i == 0 ? 0.4f : 4.8f;
                Vector3 p = center + new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                if (Physics.Raycast(p + Vector3.up * 12f, Vector3.down, out RaycastHit h, 28f)) p.y = h.point.y;
                pts[i] = p;
                warns[i] = CreateEmissiveCube($"SkyBoltWarn_{i}", p + Vector3.up * 0.15f, new Vector3(3.2f, 0.08f, 3.2f),
                    new Color(0.35f, 0.92f, 1.0f), new Color(0.9f, 2.8f, 4.0f));
            }
            yield return new WaitForSeconds(0.80f);
            for (int i = 0; i < 5; i++) if (warns[i] != null) Destroy(warns[i]);

            GameObject[] bolts = new GameObject[5];
            bool hit = false;
            for (int i = 0; i < 5; i++)
            {
                bolts[i] = CreateEmissiveCube($"SkyBolt_{i}", pts[i] + Vector3.up * 8.5f, new Vector3(0.85f, 17f, 0.85f),
                    new Color(0.55f, 0.95f, 1.0f), new Color(1.5f, 3.8f, 5.0f));
                if (!hit && _player != null && Vector3.Distance(_player.position, pts[i]) <= 2.3f)
                {
                    hit = true;
                    if (_playerStats != null) _playerStats.TakeDamage(11f);
                }
            }
            yield return new WaitForSeconds(0.38f);
            for (int i = 0; i < 5; i++) if (bolts[i] != null) Destroy(bolts[i]);
        }

        private IEnumerator ThunderBossChainVolleyAttack()
        {
            // Chiêu 2: Bão Sét Liên Hoàn — bắn 3 tia sét zigzag lớn liên tiếp
            for (int s = 0; s < 3; s++)
            {
                Vector3 startPos = _hornTip != null ? _hornTip.position : (transform.position + Vector3.up * 5.0f);
                Vector3 targetPos = _player != null ? (_player.position + Vector3.up * 1.1f) : (startPos + transform.forward * 14f);
                List<GameObject> segs = SpawnZigzagLightning(startPos, targetPos);
                if (_player != null && Vector3.Distance(_player.position, targetPos) < 2.6f && _playerStats != null)
                    _playerStats.TakeDamage(7f);
                yield return new WaitForSeconds(0.24f);
                foreach (var g in segs) if (g != null) Destroy(g);
                yield return new WaitForSeconds(0.16f);
            }
        }

        private IEnumerator ThunderBossNovaAttack()
        {
            // Chiêu 3: Lôi Vực Bộc Phá — lơ lửng tích điện rồi bung sóng xung kích xanh-tím
            var warn = CreateEmissiveCube("ThunderNovaWarn", transform.position + Vector3.up * 0.2f, new Vector3(18f, 0.08f, 18f),
                new Color(0.65f, 0.30f, 1.0f), new Color(1.8f, 0.7f, 3.6f));
            float t = 0f;
            while (t < 0.85f)
            {
                t += Time.deltaTime;
                if (_bodyRoot != null) _bodyRoot.localPosition = new Vector3(0f, Mathf.Sin((t / 0.85f) * Mathf.PI) * 1.8f, 0f);
                yield return null;
            }
            if (_bodyRoot != null) _bodyRoot.localPosition = Vector3.zero;
            if (warn != null) Destroy(warn);

            if (_player != null && Vector3.Distance(_player.position, transform.position) <= 9.5f && _playerStats != null)
                _playerStats.TakeDamage(12f);

            var nova = CreateEmissiveCube("ThunderNovaBlast", transform.position + Vector3.up * 0.9f, new Vector3(3f, 1.2f, 3f),
                new Color(0.40f, 0.92f, 1.0f), new Color(1.2f, 3.5f, 4.8f));
            float st = 0f;
            while (st < 0.40f && nova != null)
            {
                st += Time.deltaTime;
                float s = Mathf.Lerp(3f, 20f, st / 0.40f);
                nova.transform.localScale = new Vector3(s, Mathf.Lerp(1.2f, 0.12f, st / 0.40f), s);
                yield return null;
            }
            if (nova != null) Destroy(nova);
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
            // Chiêu 2: Mưa Hạt Bộc Phá — 6 vòng cảnh báo đỏ rồi 6 cầu lửa rơi từ trên cao phát nổ
            Vector3 center = _player != null ? _player.position : (transform.position + transform.forward * 9f);
            Vector3[] pts = new Vector3[6];
            GameObject[] warns = new GameObject[6];
            for (int i = 0; i < 6; i++)
            {
                float ang = i * 60f * Mathf.Deg2Rad;
                float rad = i == 0 ? 0.5f : 5.2f;
                Vector3 p = center + new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                if (Physics.Raycast(p + Vector3.up * 12f, Vector3.down, out RaycastHit h, 28f)) p.y = h.point.y;
                pts[i] = p;
                warns[i] = CreateEmissiveCube($"PetalWarn_{i}", p + Vector3.up * 0.15f, new Vector3(3.4f, 0.08f, 3.4f),
                    new Color(1.0f, 0.24f, 0.18f), new Color(2.6f, 0.45f, 0.18f));
            }
            yield return new WaitForSeconds(0.85f);
            for (int i = 0; i < 6; i++) if (warns[i] != null) Destroy(warns[i]);

            GameObject[] booms = new GameObject[6];
            bool hit = false;
            for (int i = 0; i < 6; i++)
            {
                booms[i] = CreateEmissiveCube($"PetalBoom_{i}", pts[i] + Vector3.up * 1.1f, Vector3.one * 2.6f,
                    new Color(1.0f, 0.42f, 0.12f), new Color(3.8f, 1.2f, 0.2f));
                if (!hit && _player != null && Vector3.Distance(_player.position, pts[i]) <= 2.4f)
                {
                    hit = true;
                    if (_playerStats != null) _playerStats.TakeDamage(10f);
                }
            }
            yield return new WaitForSeconds(0.35f);
            for (int i = 0; i < 6; i++) if (booms[i] != null) Destroy(booms[i]);
        }

        private IEnumerator FloraBossVortexAttack()
        {
            // Chiêu 3: Lốc Xoáy Phấn Lửa — bắn 10 tia hoa lửa tỏa tròn 360°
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
            var proj = CreateEmissiveCube("BossWaveProj", start, new Vector3(1.1f, 0.75f, 1.35f), col, em);
            proj.transform.rotation = Quaternion.LookRotation(dir);
            float t = 0f;
            bool hit = false;
            while (t < 1.15f && proj != null)
            {
                t += Time.deltaTime;
                proj.transform.position += dir * 16f * Time.deltaTime;
                if (!hit && _player != null && Vector3.Distance(proj.transform.position, _player.position + Vector3.up * 1.0f) < 1.85f)
                {
                    hit = true;
                    if (_playerStats != null) _playerStats.TakeDamage(dmg);
                    break;
                }
                yield return null;
            }
            if (proj != null) Destroy(proj);
        }

        private bool IsPrimaryDisplayedBoss()
        {
            ProceduralEnemy best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < ActiveEnemies.Count; i++)
            {
                var e = ActiveEnemies[i];
                if (e == null || !e.IsBoss || e._isDead || e._player == null) continue;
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
            if (!Application.isPlaying || !IsBoss || _isDead) return;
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
                    alignment = TextAnchor.MiddleCenter
                };
            }
            if (_bossHpTextStyle == null)
            {
                _bossHpTextStyle = new GUIStyle(GUI.skin.label)
                {
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
            }

            float uiScale = Mathf.Clamp(Screen.height / 720f, 0.80f, 1.45f);
            float barW = Mathf.Min(Screen.width - 40f, 540f * uiScale);
            float barH = 22f * uiScale;
            float x = (Screen.width - barW) * 0.5f;
            float y = 106f * uiScale;

            // Tiêu đề & màu thanh máu riêng cho từng Boss
            _bossTitleStyle.fontSize = Mathf.RoundToInt(17f * uiScale);
            string statusTag = "";
            if (_stunTimer > 0f) statusTag += " [CHOÁNG!]";
            if (_burnTimer > 0f) statusTag += " [THIÊU ĐỐT]";
            if (_swordMarkTimer > 0f && _swordMarkStacks > 0) statusTag += $" [ẤN KIẾM x{_swordMarkStacks}]";

            string bossName = enemyType == EnemyType.AncientDragonBoss ? "✦ XÍCH DIỄM LONG VƯƠNG [WORLD BOSS] ✦"
                            : enemyType == EnemyType.SkeletonLordBoss ? "✦ CỐT VƯƠNG THIẾT GIÁP [BOSS ĐẤT ĐỎ] ✦"
                            : enemyType == EnemyType.ThunderDemonBoss ? "✦ LÔI ĐẾ ĐỘC GIÁC [BOSS CAO NGUYÊN] ✦"
                            : "✦ HỎA HOA NỮ HOÀNG [BOSS RỪNG XANH] ✦";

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
