using System.Collections;
using System.Collections.Generic;
using UnityEngine;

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
    /// </summary>
    public class ProceduralEnemy : MonoBehaviour
    {
        public EnemyType enemyType = EnemyType.ArmoredSkeleton;
        public float maxHp = 100f;
        public float currentHp = 100f;
        public float moveSpeed = 3.8f;
        public float aggroRange = 18f;
        public float attackRange = 2.6f;
        public float attackCooldown = 2.2f;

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

            BuildEnemyVisual();
            SnapToGround();
        }

        private void Start()
        {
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
            Vector3 nextPos = transform.position + dir * moveSpeed * Time.deltaTime;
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

        public void TakeDamage(float dmg)
        {
            if (_isDead) return;
            currentHp -= dmg;
            StartCoroutine(HitShakeRoutine());

            if (currentHp <= 0f)
            {
                currentHp = 0f;
                StartCoroutine(DieAndRespawnRoutine());
            }
        }

        private IEnumerator HitShakeRoutine()
        {
            Vector3 orig = _bodyRoot != null ? _bodyRoot.localPosition : Vector3.zero;
            if (_bodyRoot != null) _bodyRoot.localPosition = orig + new Vector3(0f, 0.15f, -0.25f);
            yield return new WaitForSeconds(0.10f);
            if (_bodyRoot != null) _bodyRoot.localPosition = orig;
        }

        private IEnumerator DieAndRespawnRoutine()
        {
            _isDead = true;
            if (_playerStats != null)
            {
                _playerStats.goldCoins += 25;
                _playerStats.GainEnergy(15f);
            }
            if (_bodyRoot != null) _bodyRoot.gameObject.SetActive(false);

            yield return new WaitForSeconds(8.0f);

            // Hồi sinh tại bãi quái gốc
            currentHp = maxHp;
            transform.position = _homePos;
            SnapToGround();
            if (_bodyRoot != null) _bodyRoot.gameObject.SetActive(true);
            _isDead = false;
        }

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
                if (c.name == "__EnemyBody")
                {
                    if (Application.isPlaying) Destroy(c.gameObject);
                    else DestroyImmediate(c.gameObject);
                }
            }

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

        private Material MakeMat(Shader shader, Color baseColor, Color? emission = null, float metallic = 0f, float smoothness = 0.2f)
        {
            var mat = new Material(shader);
            mat.color = baseColor;
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            return mat;
        }

        #endregion
    }
}
