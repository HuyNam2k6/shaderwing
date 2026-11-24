using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shaderwing
{
    public enum EnemyType
    {
        ArmoredSkeleton,    // 1. Skeleton đội giáp (cận chiến kiếm & khiên)
        OneHornDemon,       // 2. Quỷ 1 sừng (bắn tia sét từ sừng)
        FlowerFlamethrower  // 3. Bông hoa hình người cầm súng phun lửa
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

        private float _attackTimer;
        private float _walkTime;
        private bool _isAttacking;
        private bool _isDead;
        private Coroutine _hitShakeCo;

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
            }
            currentHp = maxHp;
            _displayHpRatio = 1f;
            _lastDisplayedHp = -1;
            _lastDisplayedSwordStacks = 0;
            ClearBurnEffect();
            ClearSwordMarkEffect();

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
            if (_isAttacking) return;

            Vector3 toPlayer = _player.position - transform.position;
            toPlayer.y = 0f;
            float distToPlayer = toPlayer.magnitude;

            Vector3 toHome = _homePos - transform.position;
            toHome.y = 0f;

            if (distToPlayer <= aggroRange && toHome.magnitude < 26f)
            {
                // Quay mặt về phía Player
                if (toPlayer.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toPlayer.normalized), 10f * Time.deltaTime);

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
            if (!isCrit && !isBurnTick && Random.value < CritChance)
            {
                isCrit = true;
                finalDmg = dmg * CritDamageMultiplier;
            }

            currentHp = Mathf.Max(0f, currentHp - finalDmg);

            float popupY = enemyType == EnemyType.OneHornDemon ? 2.55f : 1.95f;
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
                _playerStats.goldCoins += 25;
                _playerStats.GainEnergy(15f);
            }

            yield return new WaitForSeconds(8.0f);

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

            float barY = enemyType == EnemyType.OneHornDemon ? 3.50f
                       : (enemyType == EnemyType.FlowerFlamethrower ? 2.70f : 2.65f);

            var rootGo = new GameObject("__EnemyHpBar");
            rootGo.transform.SetParent(transform, false);
            rootGo.transform.localPosition = new Vector3(0f, barY, 0f);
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
                bool inRange = camDiff.sqrMagnitude <= 42f * 42f;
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

        private Material MakeMat(Shader shader, Color baseColor, Color? emission = null, float metallic = 0f, float smoothness = 0.2f)
        {
            Color em = emission ?? Color.black;
            string key = string.Concat(
                shader != null ? shader.name : "null", "|",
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
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            _sharedMatCache[key] = mat;
            return mat;
        }

        #endregion
    }
}
