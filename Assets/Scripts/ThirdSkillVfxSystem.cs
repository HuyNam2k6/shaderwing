using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Shaderwing.Procedural;

namespace Shaderwing
{
    /// <summary>
    /// Hệ thống VFX 3D Đa Lớp (100% Procedural Mesh + PBR + Controlled HDR + PoolManager + MaterialPropertyBlock, Zero-GC) cho Chiêu Thứ 3:
    /// - Kiếm Thánh (1B / 1A): NGŨ ẢNH TRẢM TRẬN &amp; THIÊN KIẾM GIÁNG THẾ
    /// - Long Tộc   (2C / 2A / 2B): LONG TRẢO XÉ ĐẤT, SONG LONG PHÁ THIÊN &amp; HỎA LONG THIÊN VẪN
    /// - Tu La      (3A): TU LA ĐỊA NGỤC TRẢO (Đại Quỷ Thần Vực Thẳm 10 ngón vuốt bóp nghiến + Huyết Lôi)
    /// </summary>
    public class ThirdSkillVfxSystem : MonoBehaviour
    {
        private const string PoolKeyFiveShadow = "TSV_FiveShadow";
        private const string PoolKeyHeavenlySword = "TSV_HeavenlySword";
        private const string PoolKeyDragonClawRend = "TSV_DragonClawRend";
        private const string PoolKeyTwinDragon = "TSV_TwinDragon";
        private const string PoolKeyMeteorSeal = "TSV_MeteorSeal";
        private const string PoolKeyMeteorSingle = "TSV_MeteorSingle";
        private const string PoolKeyMeteorMega = "TSV_MeteorMega";
        private const string PoolKeyAsuraInfernal = "TSV_AsuraInfernal";

        private const int MaxActiveSkillLights = 2;

        private static Mesh _curvedTalonMesh;
        private static int _activeSkillLights;

        private static readonly Func<GameObject> _fiveShadowFactory = CreateFiveShadowRig;
        private static readonly Func<GameObject> _heavenlySwordFactory = CreateHeavenlySwordRig;
        private static readonly Func<GameObject> _dragonClawRendFactory = CreateDragonClawRendRig;
        private static readonly Func<GameObject> _twinDragonFactory = CreateTwinDragonRig;
        private static readonly Func<GameObject> _meteorSealFactory = CreateMeteorSealRig;
        private static readonly Func<GameObject> _meteorSingleFactory = () => CreateSingleMeteorRig(false);
        private static readonly Func<GameObject> _meteorMegaFactory = () => CreateSingleMeteorRig(true);
        private static readonly Func<GameObject> _asuraInfernalFactory = CreateAsuraInfernalRig;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticThirdSkillState()
        {
            _curvedTalonMesh = null;
            _activeSkillLights = 0;
        }

        // Vòng tâm ngắm 3D trên mặt đất (0 new Material, cập nhật bằng MaterialPropertyBlock)
        private GameObject _reticleRoot;
        private Transform _reticleOuter;
        private Transform _reticleOcta;
        private Transform _reticleDisc;
        private Transform _reticleBeacon;
        private MeshRenderer _reticleOuterMr;
        private MeshRenderer _reticleOctaMr;
        private MeshRenderer _reticleDiscMr;
        private MeshRenderer _reticleBeaconMr;
        private MaterialPropertyBlock _reticleMpb;

        // Theo dõi các rig đang active để trả sạch về PoolManager nếu nhân vật bị Disable/Destroy giữa chừng
        private readonly List<(string key, GameObject go)> _rentedRigs = new List<(string key, GameObject go)>(8);
        private Transform _pendingUntargetableCaster;
        private Vector3 _pendingCasterStartPos;
        private GameObject _pendingCasterVisual;
        private PlayerStats _pendingCasterStats;
        private Action _pendingFinishCallback;

        private void OnDisable()
        {
            CleanupActiveState();
            if (_reticleRoot != null && _reticleRoot.activeSelf)
                _reticleRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            CleanupActiveState();
            if (_reticleRoot != null)
            {
                Destroy(_reticleRoot);
                _reticleRoot = null;
            }
        }

        private void CleanupActiveState()
        {
            StopAllCoroutines();

            if (_pendingCasterStats != null || _pendingCasterVisual != null || _pendingFinishCallback != null)
            {
                if (_pendingUntargetableCaster != null) _pendingUntargetableCaster.position = _pendingCasterStartPos;
                if (_pendingCasterVisual != null) _pendingCasterVisual.SetActive(true);
                if (_pendingCasterStats != null) _pendingCasterStats.isUntargetable = false;
                var cb = _pendingFinishCallback;
                ClearPendingCasterRestore();
                cb?.Invoke();
            }

            for (int i = _rentedRigs.Count - 1; i >= 0; i--)
            {
                var item = _rentedRigs[i];
                if (item.go != null)
                {
                    if (PoolManager.HasInstance)
                        PoolManager.Instance.Despawn(item.key, item.go);
                    else
                        item.go.SetActive(false);
                }
            }
            _rentedRigs.Clear();
        }

        private void ClearPendingCasterRestore()
        {
            _pendingUntargetableCaster = null;
            _pendingCasterVisual = null;
            _pendingCasterStats = null;
            _pendingFinishCallback = null;
        }

        private T RentRig<T>(string poolKey, Vector3 pos, Quaternion rot, Func<GameObject> factory) where T : Component
        {
            EnsureAssets();
            if (PoolManager.Instance == null) return null;
            GameObject go = PoolManager.Instance.Spawn(poolKey, pos, rot, factory);
            if (go == null) return null;
            _rentedRigs.Add((poolKey, go));
            return go.GetComponent<T>();
        }

        private void ReturnRig(string poolKey, GameObject go)
        {
            if (go == null) return;
            for (int i = _rentedRigs.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(_rentedRigs[i].go, go))
                {
                    int last = _rentedRigs.Count - 1;
                    _rentedRigs[i] = _rentedRigs[last];
                    _rentedRigs.RemoveAt(last);
                    break;
                }
            }

            if (PoolManager.HasInstance)
                PoolManager.Instance.Despawn(poolKey, go);
            else
                go.SetActive(false);
        }

        #region Tâm Ngắm 3D & Tự Khóa Mục Tiêu

        public void UpdateTargetReticle(bool active, Vector3 worldPos, Color col, float radius = 8.5f)
        {
            if (!active)
            {
                if (_reticleRoot != null && _reticleRoot.activeSelf)
                    _reticleRoot.SetActive(false);
                return;
            }

            EnsureAssets();
            if (_reticleRoot == null)
            {
                _reticleRoot = new GameObject("ThirdSkill_TargetReticle");

                _reticleDisc = MultiLayerCombatVfx.CreateChildMesh("ReticleBaseDisc", _reticleRoot.transform,
                    MultiLayerCombatVfx.FlatRadialDiscMesh, MultiLayerCombatVfx.SharedDarkContrastAlphaMat,
                    new Vector3(0f, 0.12f, 0f), Quaternion.identity, Vector3.one, out _reticleDiscMr);

                _reticleOuter = MultiLayerCombatVfx.CreateChildMesh("ReticleOuterRing", _reticleRoot.transform,
                    MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                    new Vector3(0f, 0.18f, 0f), Quaternion.identity, Vector3.one, out _reticleOuterMr);

                _reticleOcta = MultiLayerCombatVfx.CreateChildMesh("ReticleOctagram", _reticleRoot.transform,
                    MultiLayerCombatVfx.OctagramSealMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                    new Vector3(0f, 0.22f, 0f), Quaternion.identity, Vector3.one, out _reticleOctaMr);

                _reticleBeacon = MultiLayerCombatVfx.CreateChildMesh("ReticleCenterBeacon", _reticleRoot.transform,
                    MultiLayerCombatVfx.DiamondBladeMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                    new Vector3(0f, 0.18f, 0f), Quaternion.Euler(180f, 0f, 0f), new Vector3(0.45f, 4.2f, 0.45f), out _reticleBeaconMr);
            }

            if (!_reticleRoot.activeSelf)
                _reticleRoot.SetActive(true);

            _reticleRoot.transform.position = worldPos;
            _reticleDisc.localScale = new Vector3(radius * 0.98f, 1f, radius * 0.98f);
            _reticleOuter.localScale = new Vector3(radius, 0.35f, radius);
            _reticleOcta.localScale = Vector3.one * (radius * 0.88f);
            _reticleBeacon.localPosition = new Vector3(0f, 4.35f, 0f);

            _reticleMpb ??= new MaterialPropertyBlock();
            float pulse = 0.86f + 0.14f * Mathf.Sin(Time.time * 8f);
            Color ringHdr = MultiLayerCombatVfx.ClampControlledHdr(col, 1.28f * pulse, 0.92f * pulse, 1.52f);
            Color beaconHdr = MultiLayerCombatVfx.ClampControlledHdr(Color.Lerp(col, Color.white, 0.3f), 1.32f * pulse, 0.72f * pulse, 1.55f);
            Color discAlpha = new Color(col.r * 0.35f, col.g * 0.35f, col.b * 0.35f, 0.32f * pulse);

            MultiLayerCombatVfx.ApplyUnlitBlock(_reticleOuterMr, _reticleMpb, ringHdr);
            MultiLayerCombatVfx.ApplyUnlitBlock(_reticleOctaMr, _reticleMpb, beaconHdr);
            MultiLayerCombatVfx.ApplyUnlitBlock(_reticleBeaconMr, _reticleMpb, beaconHdr);
            MultiLayerCombatVfx.ApplyUnlitBlock(_reticleDiscMr, _reticleMpb, discAlpha);

            float dt = Time.deltaTime;
            _reticleOuter.Rotate(0f, 75f * dt, 0f, Space.Self);
            _reticleOcta.Rotate(0f, -110f * dt, 0f, Space.Self);
            _reticleBeacon.Rotate(0f, 140f * dt, 0f, Space.Self);
        }

        private static Vector3 SnapToGround(Vector3 pos, float fallbackY)
        {
            if (Physics.Raycast(pos + Vector3.up * 18f, Vector3.down, out RaycastHit hit, 50f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return hit.point;
            pos.y = fallbackY;
            return pos;
        }

        public Vector3 ResolveTargetCenter(Vector3 origin, Vector3 dir, float defaultRange, float autoLockRadius = 5.5f)
        {
            Vector3 flatDir = Vector3.ProjectOnPlane(dir, Vector3.up);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
            flatDir.Normalize();

            Vector3 desired = origin + flatDir * defaultRange;
            ProceduralEnemy best = null;
            float bestScore = float.MaxValue;
            var enemies = ProceduralEnemy.ActiveEnemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                Vector3 toE = Vector3.ProjectOnPlane(e.transform.position - origin, Vector3.up);
                float dist = toE.magnitude;
                if (dist > defaultRange + 7f || dist < 1.5f) continue;
                float dot = Vector3.Dot(toE.normalized, flatDir);
                if (dot < 0.55f) continue;
                float distToDesired = Vector3.Distance(e.transform.position, desired);
                if (distToDesired <= autoLockRadius && distToDesired < bestScore)
                {
                    bestScore = distToDesired;
                    best = e;
                }
            }

            Vector3 target = best != null ? best.transform.position : desired;
            return SnapToGround(target, origin.y);
        }

        #endregion

        #region 1B. HỆ KIẾM THÁNH: NGŨ ẢNH TRẢM TRẬN (Pooled + MPB)

        public Coroutine CastFiveShadowUntargetableSlash(
            Transform casterRoot,
            GameObject casterVisualRoot,
            PlayerStats stats,
            Vector3 exactCenter,
            float dmgMult,
            Action onFinished)
        {
            EnsureAssets();
            Vector3 startPos = casterRoot != null ? casterRoot.position : exactCenter;
            Vector3 center = SnapToGround(exactCenter, startPos.y);
            return StartCoroutine(FiveShadowSlashRoutine(casterRoot, casterVisualRoot, stats, startPos, center, dmgMult, onFinished));
        }

        private IEnumerator FiveShadowSlashRoutine(
            Transform casterRoot,
            GameObject casterVisualRoot,
            PlayerStats stats,
            Vector3 startPos,
            Vector3 center,
            float dmgMult,
            Action onFinished)
        {
            _pendingUntargetableCaster = casterRoot;
            _pendingCasterStartPos = startPos;
            _pendingCasterVisual = casterVisualRoot;
            _pendingCasterStats = stats;
            _pendingFinishCallback = onFinished;

            if (stats != null) stats.isUntargetable = true;
            if (casterVisualRoot != null) casterVisualRoot.SetActive(false);

            var rig = RentRig<FiveShadowRig>(PoolKeyFiveShadow, center, Quaternion.identity, _fiveShadowFactory);
            if (rig == null)
            {
                if (casterRoot != null) casterRoot.position = startPos;
                if (casterVisualRoot != null) casterVisualRoot.SetActive(true);
                if (stats != null) stats.isUntargetable = false;
                ClearPendingCasterRestore();
                onFinished?.Invoke();
                yield break;
            }

            bool isRedBlade = RedLootInventory.HasEquippedRedWeapon(HeroClass.KiemThanh);
            Color cyanGlow = isRedBlade ? new Color(0.96f, 0.16f, 0.08f) : new Color(0.24f, 0.84f, 1.0f);
            Color iceWhite = isRedBlade ? new Color(1.0f, 0.84f, 0.28f) : new Color(0.88f, 0.98f, 1.0f);
            Color royalBlue = isRedBlade ? new Color(0.82f, 0.08f, 0.12f) : new Color(0.26f, 0.48f, 0.98f);
            Color returnCol = isRedBlade ? new Color(1.0f, 0.36f, 0.12f) : new Color(0.40f, 0.92f, 1.0f);

            const float radius = 8.4f;
            Vector3 localStart = startPos - center;
            rig.Prepare(localStart, radius, cyanGlow, iceWhite, royalBlue, returnCol);

            // === GIAI ĐOẠN 1: TÁCH 5 ẢO ẢNH BUNG TỎA RA 5 ĐỈNH NGÔI SAO (0.24s) ===
            const float splitDur = 0.24f;
            for (float t = 0f; t < splitDur; t += Time.deltaTime)
            {
                float dt = Time.deltaTime;
                float u = Mathf.Clamp01(t / splitDur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);

                rig.OuterRing.localScale = new Vector3(Mathf.Lerp(0.8f, radius + 0.8f, ease), 0.45f, Mathf.Lerp(0.8f, radius + 0.8f, ease));
                rig.InnerOcta.localScale = Vector3.one * Mathf.Lerp(0.6f, radius * 0.86f, ease);
                rig.OuterRing.Rotate(0f, 140f * dt, 0f, Space.Self);
                rig.InnerOcta.Rotate(0f, -170f * dt, 0f, Space.Self);
                rig.ReturnRing.Rotate(0f, -160f * dt, 0f, Space.Self);
                rig.ReturnOcta.Rotate(0f, 200f * dt, 0f, Space.Self);

                for (int i = 0; i < 5; i++)
                    rig.Clones[i].localPosition = Vector3.Lerp(localStart, rig.StarPts[i], ease);

                var enemies = ProceduralEnemy.ActiveEnemies;
                for (int i = enemies.Count - 1; i >= 0; i--)
                {
                    var e = enemies[i];
                    if (e == null || e.IsDead) continue;
                    Vector3 delta = Vector3.ProjectOnPlane(center - e.transform.position, Vector3.up);
                    float mag = delta.magnitude;
                    if (mag <= radius + 1.5f)
                    {
                        if (mag > 1.5f) e.transform.position += delta.normalized * (6.5f * dt);
                        e.ApplyStun(0.40f);
                    }
                }
                yield return null;
            }

            // === GIAI ĐOẠN 2: 5 ẢO ẢNH CHẠY VẼ NGÔI SAO 5 CÁNH & CHÉM LIÊN HOÀN ===
            for (int step = 0; step < 5; step++)
            {
                rig.ActivateStarEdgeBeam(step, cyanGlow, iceWhite);

                const float dashTime = 0.13f;
                for (float dtAcc = 0f; dtAcc < dashTime; dtAcc += Time.deltaTime)
                {
                    float dt = Time.deltaTime;
                    float u = Mathf.Clamp01(dtAcc / dashTime);
                    for (int c = 0; c < 5; c++)
                    {
                        int fromIdx = (c + step * 2) % 5;
                        int toIdx = (fromIdx + 2) % 5;
                        Vector3 pFrom = rig.StarPts[fromIdx];
                        Vector3 pTo = rig.StarPts[toIdx];
                        rig.Clones[c].localPosition = Vector3.Lerp(pFrom, pTo, u);
                        Vector3 dRun = pTo - pFrom;
                        if (dRun.sqrMagnitude > 0.01f)
                            rig.Clones[c].localRotation = Quaternion.LookRotation(dRun.normalized, Vector3.up);
                    }
                    rig.OuterRing.Rotate(0f, 165f * dt, 0f, Space.Self);
                    rig.InnerOcta.Rotate(0f, -210f * dt, 0f, Space.Self);
                    rig.ReturnRing.Rotate(0f, -160f * dt, 0f, Space.Self);
                    yield return null;
                }

                rig.SetLightIntensity(18f);
                var enemies = ProceduralEnemy.ActiveEnemies;
                for (int i = enemies.Count - 1; i >= 0; i--)
                {
                    var e = enemies[i];
                    if (e == null || e.IsDead) continue;
                    if (Vector3.Distance(e.transform.position, center) <= radius + 1.3f)
                    {
                        e.TakeDamage(28f * dmgMult);
                        e.ApplyStun(0.50f);
                        e.ApplySwordMark(4.5f, 15f * dmgMult, 1);
                    }
                }
            }

            // === GIAI ĐOẠN 3: HỘI TỤ 5 ẢO ẢNH -> BÓNG ĐẠI KIẾM THÁNH CHÉM CHÉO KẾT LIỄU ===
            for (int i = 0; i < 5; i++) rig.ConvergeFrom[i] = rig.Clones[i].localPosition;
            const float convDur = 0.14f;
            for (float t = 0f; t < convDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / convDur);
                float ease = u * u;
                for (int i = 0; i < 5; i++)
                {
                    rig.Clones[i].localPosition = Vector3.Lerp(rig.ConvergeFrom[i], Vector3.zero, ease);
                    Vector3 toC = -rig.ConvergeFrom[i];
                    if (toC.sqrMagnitude > 0.01f) rig.Clones[i].localRotation = Quaternion.LookRotation(toC.normalized, Vector3.up);
                }
                yield return null;
            }
            for (int i = 0; i < 5; i++) rig.Clones[i].gameObject.SetActive(false);

            Vector3 finDir = Vector3.ProjectOnPlane(center - startPos, Vector3.up);
            if (finDir.sqrMagnitude < 0.01f) finDir = Vector3.forward;
            finDir.Normalize();
            Quaternion finRot = Quaternion.LookRotation(finDir, Vector3.up);

            rig.GiantShadow.gameObject.SetActive(true);
            rig.GiantShadow.localPosition = -finDir * 4.2f;
            rig.GiantShadow.localRotation = finRot;
            rig.GiantShadow.localScale = Vector3.one * 0.2f;

            Quaternion poseReady = Quaternion.Euler(-46f, 66f, -38f);
            Quaternion poseFinish = Quaternion.Euler(26f, -72f, -38f);
            const float raiseDur = 0.20f;
            for (float t = 0f; t < raiseDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / raiseDur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                rig.GiantShadow.localScale = Vector3.one * Mathf.Lerp(0.4f, 4.6f, ease);
                rig.GiantArmPivot.localRotation = Quaternion.Slerp(Quaternion.Euler(-15f, 20f, -20f), poseReady, ease);
                rig.SetLightIntensity(Mathf.Lerp(18f, 24f, ease));
                yield return null;
            }

            Quaternion diagSlashRot = finRot * Quaternion.Euler(0f, 34f, -36f);
            rig.SlashArcCore.gameObject.SetActive(true);
            rig.SlashArcOuter.gameObject.SetActive(true);
            rig.SlashArcCore.localRotation = diagSlashRot * Quaternion.Euler(-90f, 0f, 0f);
            rig.SlashArcOuter.localRotation = diagSlashRot * Quaternion.Euler(90f, 0f, 0f);

            const float slashDownDur = 0.13f;
            for (float t = 0f; t < slashDownDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / slashDownDur);
                float slam = u * u * u;
                rig.GiantArmPivot.localRotation = Quaternion.Slerp(poseReady, poseFinish, slam);
                float curLen = Mathf.Lerp(2f, 22.5f, slam);
                rig.SlashArcCore.localPosition = new Vector3(0f, 3.2f, 0f) + (diagSlashRot * Vector3.forward) * (curLen * 0.5f);
                rig.SlashArcCore.localScale = new Vector3(Mathf.Lerp(0.5f, 1.45f, slam), curLen, 0.35f);
                rig.SlashArcOuter.localPosition = new Vector3(0f, 3.2f, 0f) - (diagSlashRot * Vector3.forward) * (curLen * 0.5f);
                rig.SlashArcOuter.localScale = new Vector3(Mathf.Lerp(1.2f, 3.8f, slam), curLen, 0.55f);
                yield return null;
            }

            // Vụ nổ kiếm khí kết liễu
            rig.TriggerFinisherDetonation(finRot, cyanGlow, iceWhite, royalBlue);
            var hitList = ProceduralEnemy.ActiveEnemies;
            for (int i = hitList.Count - 1; i >= 0; i--)
            {
                var e = hitList[i];
                if (e == null || e.IsDead) continue;
                if (Vector3.Distance(e.transform.position, center) <= radius + 2.6f)
                {
                    e.TakeDamage(185f * dmgMult, false, true);
                    e.ApplyStun(1.85f);
                    e.ApplySwordMark(5.5f, 20f * dmgMult, 2);
                }
            }

            // === GIAI ĐOẠN 4: HIỆN HÌNH NHÂN VẬT VỀ CHỖ CŨ & TIÊU BIẾN ĐA LỚP ===
            const float returnDur = 0.24f;
            const float p3Dur = 0.78f;
            bool restoredCaster = false;
            for (float t = 0f; t < p3Dur; t += Time.deltaTime)
            {
                float dt = Time.deltaTime;
                float u = Mathf.Clamp01(t / p3Dur);
                if (t < returnDur)
                {
                    float ru = Mathf.Clamp01(t / returnDur);
                    rig.GiantShadow.localScale = Vector3.one * Mathf.Lerp(4.6f, 0.2f, ru * ru);
                    rig.GiantShadow.localPosition = Vector3.Lerp(-finDir * 4.2f, localStart, ru * ru);
                }
                else if (!restoredCaster)
                {
                    restoredCaster = true;
                    rig.GiantShadow.gameObject.SetActive(false);
                    if (casterRoot != null) casterRoot.position = startPos;
                    if (casterVisualRoot != null) casterVisualRoot.SetActive(true);
                    if (stats != null) stats.isUntargetable = false;
                    ClearPendingCasterRestore();
                    onFinished?.Invoke();
                }

                rig.TickFinisherDissipation(u, dt, cyanGlow, iceWhite, royalBlue, returnCol);
                yield return null;
            }

            if (!restoredCaster)
            {
                if (casterRoot != null) casterRoot.position = startPos;
                if (casterVisualRoot != null) casterVisualRoot.SetActive(true);
                if (stats != null) stats.isUntargetable = false;
                ClearPendingCasterRestore();
                onFinished?.Invoke();
            }

            ReturnRig(PoolKeyFiveShadow, rig.gameObject);
        }

        #endregion

        #region 1A. HỆ KIẾM THÁNH: THIÊN KIẾM GIÁNG THẾ (Pooled + PBR + MPB)

        public Coroutine CastHeavenlySwordDescent(Vector3 exactCenter, float dmgMult)
        {
            EnsureAssets();
            Vector3 center = SnapToGround(exactCenter, exactCenter.y);
            return StartCoroutine(HeavenlySwordRoutine(center, dmgMult));
        }

        private IEnumerator HeavenlySwordRoutine(Vector3 center, float dmgMult)
        {
            var rig = RentRig<HeavenlySwordRig>(PoolKeyHeavenlySword, center, Quaternion.identity, _heavenlySwordFactory);
            if (rig == null) yield break;

            bool redBlade = RedLootInventory.HasEquippedRedWeapon(HeroClass.KiemThanh);
            Color cyanGlow = redBlade ? new Color(0.96f, 0.16f, 0.08f) : new Color(0.26f, 0.85f, 1.0f);
            Color iceWhite = redBlade ? new Color(1.0f, 0.86f, 0.34f) : new Color(0.88f, 0.98f, 1.0f);
            rig.Prepare(cyanGlow, iceWhite);

            // GIAI ĐOẠN 1: KHAI KIẾM TRẬN & HÚT QUÁI (0.42s)
            const float p1Dur = 0.42f;
            for (float t = 0f; t < p1Dur; t += Time.deltaTime)
            {
                float dt = Time.deltaTime;
                float u = Mathf.Clamp01(t / p1Dur);
                rig.TickPhase1(u, dt);

                var enemies = ProceduralEnemy.ActiveEnemies;
                for (int i = enemies.Count - 1; i >= 0; i--)
                {
                    var e = enemies[i];
                    if (e == null || e.IsDead) continue;
                    Vector3 delta = Vector3.ProjectOnPlane(center - e.transform.position, Vector3.up);
                    float d = delta.magnitude;
                    if (d > 1.2f && d <= 10.5f)
                        e.transform.position += delta.normalized * (8.5f * dt);
                }
                yield return null;
            }

            // GIAI ĐOẠN 2: CỰ KIẾM 22M GIÁNG THẲNG TỪ TRỜI XUỐNG (0.20s)
            rig.BeginSwordDrop();
            const float p2Dur = 0.20f;
            for (float t = 0f; t < p2Dur; t += Time.deltaTime)
            {
                float dt = Time.deltaTime;
                float u = Mathf.Clamp01(t / p2Dur);
                rig.TickPhase2(u * u * u, dt);
                yield return null;
            }

            // GIAI ĐOẠN 3: BÙNG NỔ SÓNG KIẾM KHÍ + 12 TIỂU KIẾM CẮM VÒNG TRÒN
            rig.BeginImpactBurst(cyanGlow, iceWhite);
            var hitEnemies = ProceduralEnemy.ActiveEnemies;
            for (int i = hitEnemies.Count - 1; i >= 0; i--)
            {
                var e = hitEnemies[i];
                if (e == null || e.IsDead) continue;
                if (Vector3.Distance(e.transform.position, center) <= 10.8f)
                {
                    e.TakeDamage(150f * dmgMult, false, true);
                    e.ApplyStun(1.45f);
                    e.ApplySwordMark(5.0f, 12f * dmgMult, 2);
                }
            }

            const float p3Dur = 1.45f;
            bool secondPulseDone = false;
            for (float t = 0f; t < p3Dur; t += Time.deltaTime)
            {
                float dt = Time.deltaTime;
                float u = Mathf.Clamp01(t / p3Dur);
                rig.TickPhase3(t, u, dt, cyanGlow, iceWhite);

                if (!secondPulseDone && t >= 1.05f)
                {
                    secondPulseDone = true;
                    var list = ProceduralEnemy.ActiveEnemies;
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        var e = list[i];
                        if (e == null || e.IsDead) continue;
                        if (Vector3.Distance(e.transform.position, center) <= 9.2f)
                            e.TakeDamage(68f * dmgMult);
                    }
                }
                yield return null;
            }

            ReturnRig(PoolKeyHeavenlySword, rig.gameObject);
        }

        #endregion

        #region 2C. HỆ LONG TỘC: LONG TRẢO XÉ ĐẤT (Pooled + PBR + MPB)

        public Coroutine CastDragonClawGroundRend(Vector3 exactTargetPos, Vector3 dir, float dmgMult)
        {
            EnsureAssets();
            Vector3 center = SnapToGround(exactTargetPos, exactTargetPos.y);
            Vector3 flatDir = Vector3.ProjectOnPlane(dir, Vector3.up);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
            return StartCoroutine(DragonClawGroundRendRoutine(center, flatDir.normalized, dmgMult));
        }

        private IEnumerator DragonClawGroundRendRoutine(Vector3 center, Vector3 forwardDir, float dmgMult)
        {
            Quaternion rot = Quaternion.LookRotation(forwardDir, Vector3.up);
            var rig = RentRig<DragonClawRendRig>(PoolKeyDragonClawRend, center, rot, _dragonClawRendFactory);
            if (rig == null) yield break;

            rig.Prepare();

            const float totalSwipeDur = 0.56f;
            const float leftStartDelay = 0.16f;
            for (float t = 0f; t < totalSwipeDur; t += Time.deltaTime)
            {
                rig.AnimateLegSwipe(rig.ClawLegR, rig.SlashGroupR, 0, t, 1f, rig.HitR, dmgMult);
                rig.AnimateLegSwipe(rig.ClawLegL, rig.SlashGroupL, 3, t - leftStartDelay, -1f, rig.HitL, dmgMult);
                yield return null;
            }
            rig.ClawLegR.gameObject.SetActive(false);
            rig.ClawLegL.gameObject.SetActive(false);

            const float chargeDur = 0.26f;
            for (float t = 0f; t < chargeDur; t += Time.deltaTime)
            {
                rig.TickCharge(Mathf.Clamp01(t / chargeDur));
                yield return null;
            }

            // Phun trào gai đá nham thạch PBR + lưỡi lửa + đá văng có trọng lực
            rig.BeginEruption();
            var enemies = ProceduralEnemy.ActiveEnemies;
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                if (Vector3.Distance(e.transform.position, center) <= 10.2f)
                {
                    e.TakeDamage(205f * dmgMult, false, true);
                    e.ApplyBurn(4.5f, 18f * dmgMult);
                    e.ApplyStun(1.50f);
                }
            }

            const float eruptDur = 1.05f;
            for (float t = 0f; t < eruptDur; t += Time.deltaTime)
            {
                rig.TickEruption(t, Mathf.Clamp01(t / eruptDur), Time.deltaTime);
                yield return null;
            }

            ReturnRig(PoolKeyDragonClawRend, rig.gameObject);
        }

        #endregion

        #region 2A. HỆ LONG TỘC: SONG LONG PHÁ THIÊN (Pooled + PBR + MPB)

        public Coroutine CastTwinDragonBreakSky(Vector3 startPos, Vector3 exactTargetPos, float dmgMult)
        {
            EnsureAssets();
            Vector3 target = SnapToGround(exactTargetPos, startPos.y);
            return StartCoroutine(TwinDragonBreakSkyRoutine(startPos + Vector3.up * 1.4f, target + Vector3.up * 1.4f, dmgMult));
        }

        private IEnumerator TwinDragonBreakSkyRoutine(Vector3 startPos, Vector3 endPos, float dmgMult)
        {
            var rig = RentRig<TwinDragonRig>(PoolKeyTwinDragon, startPos, Quaternion.identity, _twinDragonFactory);
            if (rig == null) yield break;

            Vector3 travel = endPos - startPos;
            float dist = Mathf.Clamp(travel.magnitude, 11f, 25f);
            Vector3 fwd = travel.sqrMagnitude > 0.01f ? travel.normalized : transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            if (right.sqrMagnitude < 0.01f) right = Vector3.right;
            Vector3 up = Vector3.Cross(fwd, right).normalized;
            Vector3 actualEnd = startPos + fwd * dist;

            rig.PrepareFlight(fwd);
            float flightDur = Mathf.Clamp(dist / 28f, 0.42f, 0.82f);

            for (float t = 0f; t < flightDur; t += Time.deltaTime)
            {
                float dt = Time.deltaTime;
                float u = Mathf.Clamp01(t / flightDur);
                Vector3 headCenter = rig.TickFlight(startPos, fwd, right, up, dist, t, u, dt);

                var enemies = ProceduralEnemy.ActiveEnemies;
                for (int i = enemies.Count - 1; i >= 0; i--)
                {
                    var e = enemies[i];
                    if (e == null || e.IsDead || rig.HitAlongPath.Contains(e)) continue;
                    if (Vector3.Distance(e.transform.position, headCenter) <= 4.8f)
                    {
                        rig.HitAlongPath.Add(e);
                        e.TakeDamage(95f * dmgMult);
                        e.ApplyBurn(4.0f, 12f * dmgMult);
                        e.transform.position += fwd * 2.2f;
                    }
                }
                yield return null;
            }

            Vector3 impactCenter = SnapToGround(actualEnd, endPos.y);
            var hitList = ProceduralEnemy.ActiveEnemies;
            for (int i = hitList.Count - 1; i >= 0; i--)
            {
                var e = hitList[i];
                if (e == null || e.IsDead) continue;
                if (Vector3.Distance(e.transform.position, impactCenter) <= 10.5f)
                {
                    e.TakeDamage(280f * dmgMult, false, true);
                    e.ApplyBurn(4.5f, 18f * dmgMult);
                    e.ApplyStun(1.40f);
                    Vector3 push = Vector3.ProjectOnPlane(e.transform.position - impactCenter, Vector3.up).normalized;
                    if (push.sqrMagnitude > 0.01f) e.transform.position += push * 2.6f;
                }
            }

            rig.BeginDetonation(impactCenter - startPos, impactCenter);
            const float expDur = 0.88f;
            for (float t = 0f; t < expDur; t += Time.deltaTime)
            {
                rig.TickDetonation(Mathf.Clamp01(t / expDur), Time.deltaTime);
                yield return null;
            }

            ReturnRig(PoolKeyTwinDragon, rig.gameObject);
        }

        #endregion

        #region 2B. HỆ LONG TỘC: HỎA LONG THIÊN VẪN (Pooled + PBR + MPB)

        public Coroutine CastFireDragonMeteorShower(Vector3 exactCenter, float dmgMult)
        {
            EnsureAssets();
            Vector3 center = SnapToGround(exactCenter, exactCenter.y);
            return StartCoroutine(FireDragonMeteorRoutine(center, dmgMult));
        }

        private static readonly Vector3[] MeteorOffsets =
        {
            new Vector3(-4.2f, 0f, -2.8f),
            new Vector3(4.4f, 0f, -2.2f),
            new Vector3(-3.4f, 0f, 3.8f),
            new Vector3(3.8f, 0f, 3.5f),
            Vector3.zero
        };

        private IEnumerator FireDragonMeteorRoutine(Vector3 center, float dmgMult)
        {
            var sealRig = RentRig<MeteorSealRig>(PoolKeyMeteorSeal, center, Quaternion.identity, _meteorSealFactory);
            if (sealRig == null) yield break;
            sealRig.Prepare();

            const float openDur = 0.28f;
            for (float t = 0f; t < openDur; t += Time.deltaTime)
            {
                sealRig.TickOpen(Mathf.Clamp01(t / openDur), Time.deltaTime);
                yield return null;
            }

            for (int i = 0; i < MeteorOffsets.Length; i++)
            {
                bool isMega = (i == MeteorOffsets.Length - 1);
                Vector3 dropGround = SnapToGround(center + MeteorOffsets[i], center.y);
                StartCoroutine(SingleMeteorStrikeRoutine(dropGround, isMega, dmgMult));

                float wait = isMega ? 0.95f : 0.23f;
                for (float w = 0f; w < wait; w += Time.deltaTime)
                {
                    sealRig.TickSpin(Time.deltaTime);
                    yield return null;
                }
            }

            const float fadeDur = 0.55f;
            for (float t = 0f; t < fadeDur; t += Time.deltaTime)
            {
                sealRig.TickFade(1f - Mathf.Clamp01(t / fadeDur), Time.deltaTime);
                yield return null;
            }

            ReturnRig(PoolKeyMeteorSeal, sealRig.gameObject);
        }

        private IEnumerator SingleMeteorStrikeRoutine(Vector3 impactPos, bool isMega, float dmgMult)
        {
            string poolKey = isMega ? PoolKeyMeteorMega : PoolKeyMeteorSingle;
            Func<GameObject> fac = isMega ? _meteorMegaFactory : _meteorSingleFactory;
            var mRig = RentRig<SingleMeteorRig>(poolKey, impactPos, Quaternion.identity, fac);
            if (mRig == null) yield break;

            mRig.Prepare(impactPos, isMega);
            float fallDur = isMega ? 0.38f : 0.28f;
            for (float t = 0f; t < fallDur; t += Time.deltaTime)
            {
                mRig.TickFall(Mathf.Clamp01(t / fallDur), Time.deltaTime);
                yield return null;
            }

            float blastR = isMega ? 11.2f : 6.2f;
            float dmg = (isMega ? 142f : 58f) * dmgMult;
            var enemies = ProceduralEnemy.ActiveEnemies;
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                if (Vector3.Distance(e.transform.position, impactPos) <= blastR)
                {
                    e.TakeDamage(dmg, false, isMega);
                    e.ApplyBurn(4.2f, (isMega ? 18f : 10f) * dmgMult);
                    if (isMega)
                    {
                        e.ApplyStun(1.25f);
                        Vector3 push = Vector3.ProjectOnPlane(e.transform.position - impactPos, Vector3.up).normalized;
                        if (push.sqrMagnitude > 0.01f) e.transform.position += push * 2.8f;
                    }
                }
            }

            mRig.BeginBlast();
            float expDur = isMega ? 0.95f : 0.62f;
            for (float t = 0f; t < expDur; t += Time.deltaTime)
            {
                mRig.TickBlast(Mathf.Clamp01(t / expDur), Time.deltaTime);
                yield return null;
            }

            ReturnRig(poolKey, mRig.gameObject);
        }

        #endregion

        #region 3A. HỆ TU LA: TU LA ĐỊA NGỤC TRẢO (Pooled + PBR + MPB)

        public Coroutine CastAsuraInfernalClaws(Vector3 exactCenter, Vector3 dir, float dmgMult)
        {
            EnsureAssets();
            Vector3 center = SnapToGround(exactCenter, exactCenter.y);
            Vector3 flatDir = Vector3.ProjectOnPlane(dir, Vector3.up);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
            return StartCoroutine(AsuraInfernalClawsRoutine(center, flatDir.normalized, dmgMult));
        }

        private IEnumerator AsuraInfernalClawsRoutine(Vector3 center, Vector3 forwardDir, float dmgMult)
        {
            Quaternion rot = Quaternion.LookRotation(forwardDir, Vector3.up);
            var rig = RentRig<AsuraInfernalRig>(PoolKeyAsuraInfernal, center, rot, _asuraInfernalFactory);
            if (rig == null) yield break;

            rig.Prepare();

            // GIAI ĐOẠN 1: MA TRẬN MỞ & XIỀNG XÍCH TRÓI CHÂN (0.34s) + CHẤN ĐỘNG HÚT MÁU ĐẦU
            var initPullEnemies = ProceduralEnemy.ActiveEnemies;
            for (int i = initPullEnemies.Count - 1; i >= 0; i--)
            {
                var e = initPullEnemies[i];
                if (e == null || e.IsDead) continue;
                if (Vector3.Distance(e.transform.position, center) <= 9.6f)
                    e.TakeDamage(60f * dmgMult);
            }

            const float p1Dur = 0.34f;
            for (float t = 0f; t < p1Dur; t += Time.deltaTime)
            {
                float dt = Time.deltaTime;
                rig.TickPhase1(Mathf.Clamp01(t / p1Dur), dt);

                var enemies = ProceduralEnemy.ActiveEnemies;
                for (int i = enemies.Count - 1; i >= 0; i--)
                {
                    var e = enemies[i];
                    if (e == null || e.IsDead) continue;
                    Vector3 delta = Vector3.ProjectOnPlane(center - e.transform.position, Vector3.up);
                    float d = delta.magnitude;
                    if (d <= 9.6f)
                    {
                        if (d > 1.4f) e.transform.position += delta.normalized * (9.5f * dt);
                        e.ApplyStun(0.45f);
                    }
                }
                yield return null;
            }

            // GIAI ĐOẠN 2: ĐẠI QUỶ THẦN VỰC THẲM TRỒI LÊN & BÓP NGHIẾN
            rig.DemonRoot.gameObject.SetActive(true);
            const float riseDur = 0.30f;
            for (float t = 0f; t < riseDur; t += Time.deltaTime)
            {
                rig.TickDemonRise(Mathf.Clamp01(t / riseDur), Time.deltaTime);
                yield return null;
            }

            const float holdDur = 0.10f;
            for (float t = 0f; t < holdDur; t += Time.deltaTime)
                yield return null;

            const float crushDur = 0.15f;
            for (float t = 0f; t < crushDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / crushDur);
                rig.TickDemonCrush(u * u * u);
                yield return null;
            }

            // GIAI ĐOẠN 3: NỔ VÒNG VÀNG + HUYẾT LÔI + TIA SÉT + THIÊU ĐỐT TU LA
            var hitList = ProceduralEnemy.ActiveEnemies;
            for (int i = hitList.Count - 1; i >= 0; i--)
            {
                var e = hitList[i];
                if (e == null || e.IsDead) continue;
                if (Vector3.Distance(e.transform.position, center) <= 10.2f)
                {
                    e.TakeDamage(215f * dmgMult, false, true);
                    if (!e.IsDead)
                    {
                        e.ApplyBurn(4.0f, 18f * dmgMult);
                        e.ApplyStun(1.85f);
                    }
                }
            }

            rig.BeginCrushBurst();
            const float p3Dur = 1.08f;
            for (float t = 0f; t < p3Dur; t += Time.deltaTime)
            {
                rig.TickCrushBurst(t, Mathf.Clamp01(t / p3Dur), Time.deltaTime);
                yield return null;
            }

            ReturnRig(PoolKeyAsuraInfernal, rig.gameObject);
        }

        #endregion

        #region Shared Assets & Non-Plastic Sculpted Rig Builders

        private static void EnsureAssets()
        {
            MultiLayerCombatVfx.EnsureSharedAssets();
            if (_curvedTalonMesh == null)
                _curvedTalonMesh = MultiLayerCombatVfx.FinalizeMesh(BuildCurvedTalonMesh(10, 8));
        }

        private static Mesh BuildCurvedTalonMesh(int lengthSteps, int radialSegments)
        {
            var mesh = new Mesh { name = "ThirdSkill_CurvedTalon" };
            var verts = new List<Vector3>((lengthSteps + 1) * radialSegments);
            var tris = new List<int>(lengthSteps * radialSegments * 6);

            for (int i = 0; i <= lengthSteps; i++)
            {
                float u = i / (float)lengthSteps;
                float z = Mathf.Sin(u * Mathf.PI * 0.54f) * 1.0f;
                float y = -Mathf.Pow(u, 1.85f) * 0.62f;
                Vector3 center = new Vector3(0f, y, z);

                float taper = Mathf.Pow(1f - u, 0.85f);
                float rx = 0.34f * taper;
                float ry = 0.46f * taper;

                float dz = Mathf.Cos(u * Mathf.PI * 0.54f) * (Mathf.PI * 0.54f);
                float dy = -1.85f * Mathf.Pow(Mathf.Max(0.001f, u), 0.85f) * 0.62f;
                Vector3 tang = new Vector3(0f, dy, dz).normalized;
                Vector3 upDir = Vector3.Cross(tang, Vector3.right).normalized;

                for (int r = 0; r < radialSegments; r++)
                {
                    float ang = r * Mathf.PI * 2f / radialSegments;
                    float ca = Mathf.Cos(ang);
                    float sa = Mathf.Sin(ang);
                    float sharpY = sa * ry * (sa < 0f ? 1.25f : 1.0f);
                    verts.Add(center + Vector3.right * (ca * rx) + upDir * sharpY);
                }
            }

            for (int i = 0; i < lengthSteps; i++)
            {
                int rowA = i * radialSegments;
                int rowB = (i + 1) * radialSegments;
                for (int r = 0; r < radialSegments; r++)
                {
                    int rn = (r + 1) % radialSegments;
                    tris.Add(rowA + r); tris.Add(rowB + r); tris.Add(rowA + rn);
                    tris.Add(rowA + rn); tris.Add(rowB + r); tris.Add(rowB + rn);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            return mesh;
        }

        private abstract class PooledThirdSkillBase : MonoBehaviour, IPoolable
        {
            protected MaterialPropertyBlock Mpb;
            private Light _skillLight;
            private bool _hasLightSlot;

            protected void CreateControlledLight(Vector3 localPos, Color col, float range)
            {
                Mpb ??= new MaterialPropertyBlock();
                var go = new GameObject("ControlledSkillLight");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = localPos;
                _skillLight = go.AddComponent<Light>();
                _skillLight.type = LightType.Point;
                _skillLight.color = col;
                _skillLight.range = range;
                _skillLight.shadows = LightShadows.None;
                _skillLight.enabled = false;
            }

            protected void AcquireSkillLight(Color col, float intensity, float range)
            {
                ReleaseSkillLight();
                if (_skillLight != null && _activeSkillLights < MaxActiveSkillLights)
                {
                    _activeSkillLights++;
                    _hasLightSlot = true;
                    _skillLight.color = col;
                    _skillLight.range = range;
                    _skillLight.intensity = Mathf.Min(26f, intensity);
                    _skillLight.enabled = true;
                }
            }

            public void SetLightIntensity(float intensity)
            {
                if (_hasLightSlot && _skillLight != null)
                    _skillLight.intensity = Mathf.Min(26f, intensity);
            }

            protected void ReleaseSkillLight()
            {
                if (_hasLightSlot)
                {
                    _hasLightSlot = false;
                    _activeSkillLights = Mathf.Max(0, _activeSkillLights - 1);
                }
                if (_skillLight != null)
                    _skillLight.enabled = false;
            }

            public virtual void OnSpawned() => Mpb ??= new MaterialPropertyBlock();
            public virtual void OnDespawned() => ReleaseSkillLight();
            protected virtual void OnDisable() => ReleaseSkillLight();
        }

        // --- RIG 1B: NGŨ ẢNH TRẢM TRẬN ---
        private static GameObject CreateFiveShadowRig()
        {
            EnsureAssets();
            var go = new GameObject("Pooled_NguAnhTramTran");
            var rig = go.AddComponent<FiveShadowRig>();
            rig.Build();
            go.AddComponent<PooledVfxInstance>();
            return go;
        }

        private sealed class FiveShadowRig : PooledThirdSkillBase
        {
            private static readonly int[] StarOrder = { 0, 2, 4, 1, 3, 0 };

            public Transform ReturnRing, ReturnOcta, OuterRing, InnerOcta;
            public MeshRenderer ReturnRingMr, ReturnOctaMr, OuterRingMr, InnerOctaMr;
            public readonly Transform[] Clones = new Transform[5];
            public readonly List<MeshRenderer> CloneBodyMrs = new List<MeshRenderer>(36);
            public readonly List<MeshRenderer> CloneSwordMrs = new List<MeshRenderer>(10);
            public readonly Vector3[] StarPts = new Vector3[5];
            public readonly Vector3[] ConvergeFrom = new Vector3[5];

            private readonly Transform[] _starBeams = new Transform[5];
            private readonly MeshRenderer[] _starBeamOuterMrs = new MeshRenderer[5];
            private readonly MeshRenderer[] _starBeamCoreMrs = new MeshRenderer[5];
            private readonly MeshRenderer[] _starBeamArcMrs = new MeshRenderer[5];

            public Transform GiantShadow, GiantArmPivot;
            public Transform SlashArcCore, SlashArcOuter;
            public MeshRenderer SlashArcCoreMr, SlashArcOuterMr;

            private Transform _groundCleaver, _groundCleaverGlow, _wave1, _wave2, _starFlare;
            private MeshRenderer _groundCleaverMr, _groundCleaverGlowMr, _wave1Mr, _wave2Mr, _starFlareMr;

            private readonly Transform[] _shards = new Transform[16];
            private readonly MeshRenderer[] _shardMrs = new MeshRenderer[16];
            private readonly Vector3[] _shardVels = new Vector3[16];

            public void Build()
            {
                Mpb = new MaterialPropertyBlock();
                ReturnRing = MultiLayerCombatVfx.CreateChildMesh("ReturnMarkRing", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, Vector3.zero, Quaternion.identity, Vector3.one * 1.9f, out ReturnRingMr);
                ReturnOcta = MultiLayerCombatVfx.CreateChildMesh("ReturnMarkOcta", transform, MultiLayerCombatVfx.OctagramSealMesh, MultiLayerCombatVfx.SharedCrispAddMat, Vector3.zero, Quaternion.identity, Vector3.one * 1.6f, out ReturnOctaMr);
                OuterRing = MultiLayerCombatVfx.CreateChildMesh("StarOuterRing", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 0.16f, 0f), Quaternion.identity, Vector3.one * 0.5f, out OuterRingMr);
                InnerOcta = MultiLayerCombatVfx.CreateChildMesh("StarInnerOcta", transform, MultiLayerCombatVfx.OctagramSealMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(0f, 0.20f, 0f), Quaternion.identity, Vector3.one * 0.4f, out InnerOctaMr);
                CreateControlledLight(new Vector3(0f, 2.8f, 0f), new Color(0.32f, 0.86f, 1f), 28f);

                for (int i = 0; i < 5; i++)
                    Clones[i] = BuildSculptedClone($"SwordClone_{i}", transform, CloneBodyMrs, CloneSwordMrs);

                for (int i = 0; i < 5; i++)
                {
                    var holder = new GameObject($"StarSlash_{i}").transform;
                    holder.SetParent(transform, false);
                    _starBeams[i] = holder;
                    MultiLayerCombatVfx.CreateChildMesh("SlashOuter", holder, MultiLayerCombatVfx.DiamondBladeMesh, MultiLayerCombatVfx.SharedWispyAddMat, Vector3.zero, Quaternion.Euler(-90f, 0f, 0f), Vector3.one, out _starBeamOuterMrs[i]);
                    MultiLayerCombatVfx.CreateChildMesh("SlashCore", holder, MultiLayerCombatVfx.DiamondBladeMesh, MultiLayerCombatVfx.SharedCrispAddMat, Vector3.zero, Quaternion.Euler(-90f, 0f, 0f), Vector3.one, out _starBeamCoreMrs[i]);
                    MultiLayerCombatVfx.CreateChildMesh("SlashArc", holder, MultiLayerCombatVfx.DiamondBladeMesh, MultiLayerCombatVfx.SharedWispyAddMat, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), Vector3.one, out _starBeamArcMrs[i]);
                }

                GiantShadow = BuildSculptedGiantFinisher("GiantSwordSaintShadow", transform, CloneBodyMrs, CloneSwordMrs, out GiantArmPivot);
                SlashArcCore = MultiLayerCombatVfx.CreateChildMesh("FinisherDiagSlashCore", transform, MultiLayerCombatVfx.DiamondBladeMesh, MultiLayerCombatVfx.SharedCrispAddMat, Vector3.zero, Quaternion.identity, Vector3.one, out SlashArcCoreMr);
                SlashArcOuter = MultiLayerCombatVfx.CreateChildMesh("FinisherDiagSlashOuter", transform, MultiLayerCombatVfx.DiamondBladeMesh, MultiLayerCombatVfx.SharedWispyAddMat, Vector3.zero, Quaternion.identity, Vector3.one, out SlashArcOuterMr);

                _groundCleaver = MultiLayerCombatVfx.CreateChildMesh("GroundSwordCleave", transform, MultiLayerCombatVfx.DiamondBladeMesh, MultiLayerCombatVfx.SharedCrispAddMat, Vector3.zero, Quaternion.identity, Vector3.one, out _groundCleaverMr);
                _groundCleaverGlow = MultiLayerCombatVfx.CreateChildMesh("GroundSwordCleaveGlow", transform, MultiLayerCombatVfx.DiamondBladeMesh, MultiLayerCombatVfx.SharedWispyAddMat, Vector3.zero, Quaternion.identity, Vector3.one, out _groundCleaverGlowMr);
                _wave1 = MultiLayerCombatVfx.CreateChildMesh("StarWave1", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 0.50f, 0f), Quaternion.identity, Vector3.one, out _wave1Mr);
                _wave2 = MultiLayerCombatVfx.CreateChildMesh("StarWave2", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 1.15f, 0f), Quaternion.identity, Vector3.one, out _wave2Mr);
                _starFlare = MultiLayerCombatVfx.CreateChildMesh("FinisherStarFlare", transform, MultiLayerCombatVfx.StarFlareMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(0f, 1.6f, 0f), Quaternion.identity, Vector3.one, out _starFlareMr);

                for (int i = 0; i < 16; i++)
                {
                    _shards[i] = MultiLayerCombatVfx.CreateChildMesh($"StarShard_{i}", transform, MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat, Vector3.up, Quaternion.identity, new Vector3(0.32f, 0.32f, 1.85f), out _shardMrs[i]);
                }
            }

            public void Prepare(Vector3 localStart, float radius, Color cyanGlow, Color iceWhite, Color royalBlue, Color returnCol)
            {
                AcquireSkillLight(cyanGlow, 14f, 28f);

                ReturnRing.localPosition = localStart + new Vector3(0f, 0.18f, 0f);
                ReturnRing.localScale = new Vector3(1.9f, 0.35f, 1.9f);
                ReturnOcta.localPosition = localStart + new Vector3(0f, 0.22f, 0f);
                ReturnOcta.localScale = Vector3.one * 1.6f;

                MultiLayerCombatVfx.ApplyUnlitBlock(ReturnRingMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(returnCol, 1.25f, 0.90f, 1.50f));
                MultiLayerCombatVfx.ApplyUnlitBlock(ReturnOctaMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(returnCol, 1.28f, 0.90f, 1.52f));
                MultiLayerCombatVfx.ApplyUnlitBlock(OuterRingMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(cyanGlow, 1.30f, 0.94f, 1.55f));
                MultiLayerCombatVfx.ApplyUnlitBlock(InnerOctaMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(iceWhite, 1.35f, 0.96f, 1.58f));

                Color bodyHdr = MultiLayerCombatVfx.ClampControlledHdr(cyanGlow, 1.22f, 0.86f, 1.48f);
                Color swordHdr = MultiLayerCombatVfx.ClampControlledHdr(iceWhite, 1.42f, 0.96f, 1.62f);
                for (int i = 0; i < CloneBodyMrs.Count; i++) MultiLayerCombatVfx.ApplyUnlitBlock(CloneBodyMrs[i], Mpb, bodyHdr);
                for (int i = 0; i < CloneSwordMrs.Count; i++) MultiLayerCombatVfx.ApplyUnlitBlock(CloneSwordMrs[i], Mpb, swordHdr);

                for (int i = 0; i < 5; i++)
                {
                    float ang = i * Mathf.PI * 2f / 5f - Mathf.PI * 0.5f;
                    StarPts[i] = new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
                    Clones[i].gameObject.SetActive(true);
                    Clones[i].localPosition = localStart;
                    Vector3 outDir = StarPts[i] - localStart;
                    if (outDir.sqrMagnitude > 0.01f)
                        Clones[i].localRotation = Quaternion.LookRotation(outDir.normalized, Vector3.up);
                    _starBeams[i].gameObject.SetActive(false);
                }

                GiantShadow.gameObject.SetActive(false);
                SlashArcCore.gameObject.SetActive(false);
                SlashArcOuter.gameObject.SetActive(false);
                _groundCleaver.gameObject.SetActive(false);
                _groundCleaverGlow.gameObject.SetActive(false);
                _wave1.gameObject.SetActive(false);
                _wave2.gameObject.SetActive(false);
                _starFlare.gameObject.SetActive(false);
                for (int i = 0; i < 16; i++) _shards[i].gameObject.SetActive(false);
            }

            public void ActivateStarEdgeBeam(int step, Color cyanGlow, Color iceWhite)
            {
                Vector3 a = StarPts[StarOrder[step]] + Vector3.up * 1.15f;
                Vector3 b = StarPts[StarOrder[step + 1]] + Vector3.up * 1.15f;
                Vector3 segDir = b - a;
                float segLen = segDir.magnitude;
                Quaternion segRot = Quaternion.LookRotation(segDir.normalized, Vector3.up);

                Transform holder = _starBeams[step];
                holder.gameObject.SetActive(true);
                holder.localPosition = a;
                holder.localRotation = segRot;

                _starBeamOuterMrs[step].transform.localPosition = Vector3.zero;
                _starBeamOuterMrs[step].transform.localScale = new Vector3(0.56f, segLen, 0.16f);
                _starBeamCoreMrs[step].transform.localPosition = Vector3.zero;
                _starBeamCoreMrs[step].transform.localScale = new Vector3(0.22f, segLen, 0.24f);
                _starBeamArcMrs[step].transform.localPosition = new Vector3(0f, 0f, segLen);
                _starBeamArcMrs[step].transform.localScale = new Vector3(0.88f, segLen, 0.28f);

                Color lineC = MultiLayerCombatVfx.ClampControlledHdr(cyanGlow, 1.32f, 0.94f, 1.55f);
                Color coreC = MultiLayerCombatVfx.ClampControlledHdr(iceWhite, 1.45f, 0.98f, 1.62f);
                MultiLayerCombatVfx.ApplyUnlitBlock(_starBeamOuterMrs[step], Mpb, lineC);
                MultiLayerCombatVfx.ApplyUnlitBlock(_starBeamArcMrs[step], Mpb, lineC);
                MultiLayerCombatVfx.ApplyUnlitBlock(_starBeamCoreMrs[step], Mpb, coreC);
            }

            public void TriggerFinisherDetonation(Quaternion finRot, Color cyanGlow, Color iceWhite, Color royalBlue)
            {
                SetLightIntensity(26f);
                Quaternion groundDiagRot = finRot * Quaternion.Euler(0f, 34f, 0f);

                _groundCleaver.gameObject.SetActive(true);
                _groundCleaver.localPosition = new Vector3(0f, 0.26f, 0f) - (groundDiagRot * Vector3.forward) * 10.25f;
                _groundCleaver.localRotation = groundDiagRot * Quaternion.Euler(-90f, 0f, 0f);

                _groundCleaverGlow.gameObject.SetActive(true);
                _groundCleaverGlow.localPosition = new Vector3(0f, 0.20f, 0f) - (groundDiagRot * Vector3.forward) * 10.75f;
                _groundCleaverGlow.localRotation = groundDiagRot * Quaternion.Euler(-90f, 0f, 0f);

                _wave1.gameObject.SetActive(true);
                _wave2.gameObject.SetActive(true);
                _starFlare.gameObject.SetActive(true);

                for (int i = 0; i < 16; i++)
                {
                    _shards[i].gameObject.SetActive(true);
                    float ang = i * Mathf.PI * 2f / 16f;
                    Vector3 v = new Vector3(Mathf.Cos(ang), MultiLayerCombatVfx.NextRange(0.75f, 1.65f), Mathf.Sin(ang)).normalized * MultiLayerCombatVfx.NextRange(11f, 19f);
                    _shardVels[i] = v;
                    _shards[i].localPosition = Vector3.up * 1.0f;
                    _shards[i].localRotation = Quaternion.LookRotation(v);
                }
            }

            public void TickFinisherDissipation(float u, float dt, Color cyanGlow, Color iceWhite, Color royalBlue, Color returnCol)
            {
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                float a = 1f - u;

                float w1 = Mathf.Lerp(1.5f, 16.5f, ease);
                float w2 = Mathf.Lerp(1.2f, 13.5f, ease);
                _wave1.localScale = new Vector3(w1, Mathf.Lerp(1.1f, 0.2f, u), w1);
                _wave2.localScale = new Vector3(w2, Mathf.Lerp(0.95f, 0.18f, u), w2);
                _starFlare.localScale = Vector3.one * Mathf.Lerp(4.8f, 0.4f, u);
                _starFlare.Rotate(0f, 240f * dt, 0f, Space.Self);

                SlashArcCore.localScale = new Vector3(Mathf.Lerp(1.45f, 0.08f, u), 22.5f, 0.35f * a);
                SlashArcOuter.localScale = new Vector3(Mathf.Lerp(3.8f, 0.15f, u), 22.5f, 0.55f * a);
                _groundCleaver.localScale = new Vector3(Mathf.Lerp(1.55f, 0.1f, u), 20.5f, 0.22f);
                _groundCleaverGlow.localScale = new Vector3(Mathf.Lerp(3.40f, 0.2f, u), 21.5f, 0.16f);

                Color coreHdr = MultiLayerCombatVfx.ClampControlledHdr(iceWhite, 1.42f, 0.98f * a, 1.62f);
                Color cyanHdr = MultiLayerCombatVfx.ClampControlledHdr(cyanGlow, 1.30f, 0.95f * a, 1.55f);
                Color blueHdr = MultiLayerCombatVfx.ClampControlledHdr(royalBlue, 1.25f, 0.90f * a, 1.50f);

                MultiLayerCombatVfx.ApplyUnlitBlock(_wave1Mr, Mpb, coreHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(_wave2Mr, Mpb, blueHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(_starFlareMr, Mpb, coreHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(SlashArcCoreMr, Mpb, coreHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(SlashArcOuterMr, Mpb, cyanHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(_groundCleaverMr, Mpb, coreHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(_groundCleaverGlowMr, Mpb, cyanHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(OuterRingMr, Mpb, cyanHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(InnerOctaMr, Mpb, coreHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(ReturnRingMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(returnCol, 1.2f, 0.88f * a, 1.45f));
                MultiLayerCombatVfx.ApplyUnlitBlock(ReturnOctaMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(returnCol, 1.2f, 0.88f * a, 1.45f));

                for (int i = 0; i < 5; i++)
                {
                    MultiLayerCombatVfx.ApplyUnlitBlock(_starBeamOuterMrs[i], Mpb, cyanHdr);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_starBeamArcMrs[i], Mpb, cyanHdr);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_starBeamCoreMrs[i], Mpb, coreHdr);
                }

                for (int i = 0; i < 16; i++)
                {
                    _shardVels[i].y -= 25f * dt;
                    _shards[i].localPosition += _shardVels[i] * dt;
                    if (_shardVels[i].sqrMagnitude > 0.05f)
                        _shards[i].localRotation = Quaternion.LookRotation(_shardVels[i]);
                    _shards[i].localScale = Vector3.Lerp(new Vector3(0.32f, 0.32f, 1.85f), Vector3.zero, u);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_shardMrs[i], Mpb, cyanHdr);
                }

                SetLightIntensity(26f * a * a);
                OuterRing.Rotate(0f, 90f * dt, 0f, Space.Self);
            }

            private static Transform BuildSculptedClone(string name, Transform parent, List<MeshRenderer> bodyMrs, List<MeshRenderer> swordMrs)
            {
                var clone = new GameObject(name).transform;
                clone.SetParent(parent, false);
                Mesh prism = MultiLayerCombatVfx.BeveledPrismMesh;
                Mesh limb = MultiLayerCombatVfx.TaperedLimbMesh;
                Material bodyMat = MultiLayerCombatVfx.SharedWispyAddMat;
                Material swordMat = MultiLayerCombatVfx.SharedCrispAddMat;

                MultiLayerCombatVfx.CreateChildMesh("Torso", clone, prism, bodyMat, new Vector3(0f, 1.25f, 0f), Quaternion.Euler(14f, 0f, 0f), new Vector3(0.56f, 0.78f, 0.32f), out var mr1); bodyMrs.Add(mr1);
                MultiLayerCombatVfx.CreateChildMesh("Head", clone, prism, bodyMat, new Vector3(0f, 1.85f, 0.08f), Quaternion.identity, new Vector3(0.42f, 0.42f, 0.42f), out var mr2); bodyMrs.Add(mr2);
                MultiLayerCombatVfx.CreateChildMesh("LegL", clone, limb, bodyMat, new Vector3(-0.18f, 0.48f, -0.15f), Quaternion.Euler(-22f, 0f, 0f), new Vector3(0.12f, 0.40f, 0.12f), out var mr3); bodyMrs.Add(mr3);
                MultiLayerCombatVfx.CreateChildMesh("LegR", clone, limb, bodyMat, new Vector3(0.18f, 0.48f, 0.18f), Quaternion.Euler(24f, 0f, 0f), new Vector3(0.12f, 0.40f, 0.12f), out var mr4); bodyMrs.Add(mr4);
                MultiLayerCombatVfx.CreateChildMesh("ArmR", clone, limb, bodyMat, new Vector3(0.42f, 1.35f, 0.22f), Quaternion.Euler(-55f, 0f, -15f), new Vector3(0.10f, 0.35f, 0.10f), out var mr5); bodyMrs.Add(mr5);
                MultiLayerCombatVfx.CreateChildMesh("CloneSword", clone, MultiLayerCombatVfx.DiamondBladeMesh, swordMat, new Vector3(0.45f, 1.25f, 2.35f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0.26f, 2.25f, 0.12f), out var sMr); swordMrs.Add(sMr);
                return clone;
            }

            private static Transform BuildSculptedGiantFinisher(string name, Transform parent, List<MeshRenderer> bodyMrs, List<MeshRenderer> swordMrs, out Transform armPivot)
            {
                var giant = new GameObject(name).transform;
                giant.SetParent(parent, false);
                Mesh prism = MultiLayerCombatVfx.BeveledPrismMesh;
                Mesh limb = MultiLayerCombatVfx.TaperedLimbMesh;
                Material bodyMat = MultiLayerCombatVfx.SharedWispyAddMat;
                Material swordMat = MultiLayerCombatVfx.SharedCrispAddMat;

                MultiLayerCombatVfx.CreateChildMesh("Torso", giant, prism, bodyMat, new Vector3(0f, 1.32f, 0f), Quaternion.identity, new Vector3(0.68f, 0.92f, 0.38f), out var m1); bodyMrs.Add(m1);
                MultiLayerCombatVfx.CreateChildMesh("ShoulderL", giant, prism, swordMat, new Vector3(-0.46f, 1.72f, 0f), Quaternion.Euler(0f, 0f, 16f), new Vector3(0.32f, 0.22f, 0.42f), out var s1); swordMrs.Add(s1);
                MultiLayerCombatVfx.CreateChildMesh("ShoulderR", giant, prism, swordMat, new Vector3(0.46f, 1.72f, 0f), Quaternion.Euler(0f, 0f, -16f), new Vector3(0.32f, 0.22f, 0.42f), out var s2); swordMrs.Add(s2);
                MultiLayerCombatVfx.CreateChildMesh("Head", giant, prism, bodyMat, new Vector3(0f, 2.02f, 0f), Quaternion.identity, new Vector3(0.46f, 0.46f, 0.46f), out var m2); bodyMrs.Add(m2);
                MultiLayerCombatVfx.CreateChildMesh("Cape", giant, prism, bodyMat, new Vector3(0f, 1.15f, -0.26f), Quaternion.Euler(14f, 0f, 0f), new Vector3(0.86f, 1.35f, 0.10f), out var m3); bodyMrs.Add(m3);
                MultiLayerCombatVfx.CreateChildMesh("LegL", giant, limb, bodyMat, new Vector3(-0.22f, 0.48f, -0.10f), Quaternion.Euler(-14f, 0f, 0f), new Vector3(0.14f, 0.46f, 0.14f), out var m4); bodyMrs.Add(m4);
                MultiLayerCombatVfx.CreateChildMesh("LegR", giant, limb, bodyMat, new Vector3(0.22f, 0.48f, 0.14f), Quaternion.Euler(18f, 0f, 0f), new Vector3(0.14f, 0.46f, 0.14f), out var m5); bodyMrs.Add(m5);

                armPivot = new GameObject("GiantTwoHandSwordPivot").transform;
                armPivot.SetParent(giant, false);
                armPivot.localPosition = new Vector3(0f, 1.56f, 0.14f);

                MultiLayerCombatVfx.CreateChildMesh("ArmR", armPivot, limb, bodyMat, new Vector3(0.24f, -0.06f, 0.42f), Quaternion.Euler(74f, -24f, 0f), new Vector3(0.11f, 0.42f, 0.11f), out var m6); bodyMrs.Add(m6);
                MultiLayerCombatVfx.CreateChildMesh("ArmL", armPivot, limb, bodyMat, new Vector3(-0.24f, -0.06f, 0.42f), Quaternion.Euler(74f, 24f, 0f), new Vector3(0.11f, 0.42f, 0.11f), out var m7); bodyMrs.Add(m7);
                MultiLayerCombatVfx.CreateChildMesh("GiantHilt", armPivot, limb, bodyMat, new Vector3(0f, -0.08f, 0.72f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.06f, 0.34f, 0.06f), out var m8); bodyMrs.Add(m8);
                MultiLayerCombatVfx.CreateChildMesh("GiantGuard", armPivot, prism, swordMat, new Vector3(0f, -0.08f, 0.96f), Quaternion.identity, new Vector3(0.76f, 0.14f, 0.18f), out var s3); swordMrs.Add(s3);
                MultiLayerCombatVfx.CreateChildMesh("GiantFinisherBlade", armPivot, MultiLayerCombatVfx.DiamondBladeMesh, swordMat, new Vector3(0f, -0.08f, 3.85f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0.42f, 2.90f, 0.18f), out var s4); swordMrs.Add(s4);
                return giant;
            }
        }

        // --- RIG 1A: THIÊN KIẾM GIÁNG THẾ ---
        private static GameObject CreateHeavenlySwordRig()
        {
            EnsureAssets();
            var go = new GameObject("Pooled_ThienKiemGiangThe");
            var rig = go.AddComponent<HeavenlySwordRig>();
            rig.Build();
            go.AddComponent<PooledVfxInstance>();
            return go;
        }

        private sealed class HeavenlySwordRig : PooledThirdSkillBase
        {
            private Transform _outerRing, _octagram, _innerRing, _skyPortal, _skyOcta, _skyBeam;
            private MeshRenderer _outerRingMr, _octaMr, _innerRingMr, _skyPortalMr, _skyOctaMr, _skyBeamMr;

            private Transform _giantSword, _helix1, _helix2, _wave1, _wave2, _impactPillar;
            private MeshRenderer _helix1Mr, _helix2Mr, _wave1Mr, _wave2Mr, _impactPillarMr;

            private readonly Transform[] _miniSwords = new Transform[12];
            private readonly List<MeshRenderer> _bladePbrMrs = new List<MeshRenderer>(16);
            private readonly List<MeshRenderer> _bladeCoreMrs = new List<MeshRenderer>(32);
            private readonly List<MeshRenderer> _guardPbrMrs = new List<MeshRenderer>(42);
            private readonly List<MeshRenderer> _handlePbrMrs = new List<MeshRenderer>(16);

            private readonly Transform[] _shards = new Transform[16];
            private readonly MeshRenderer[] _shardMrs = new MeshRenderer[16];
            private readonly Vector3[] _shardVels = new Vector3[16];

            private Color _cyanGlow, _iceWhite;

            public void Build()
            {
                Mpb = new MaterialPropertyBlock();
                _outerRing = MultiLayerCombatVfx.CreateChildMesh("OuterRing", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 0.14f, 0f), Quaternion.identity, Vector3.one * 0.1f, out _outerRingMr);
                _octagram = MultiLayerCombatVfx.CreateChildMesh("Octagram", transform, MultiLayerCombatVfx.OctagramSealMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(0f, 0.18f, 0f), Quaternion.identity, Vector3.one * 0.1f, out _octaMr);
                _innerRing = MultiLayerCombatVfx.CreateChildMesh("InnerRing", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 0.22f, 0f), Quaternion.identity, Vector3.one * 0.1f, out _innerRingMr);
                _skyPortal = MultiLayerCombatVfx.CreateChildMesh("SkyPortal", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 27f, 0f), Quaternion.identity, Vector3.one * 0.1f, out _skyPortalMr);
                _skyOcta = MultiLayerCombatVfx.CreateChildMesh("SkyOcta", transform, MultiLayerCombatVfx.OctagramSealMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(0f, 26.8f, 0f), Quaternion.identity, Vector3.one * 0.1f, out _skyOctaMr);
                _skyBeam = MultiLayerCombatVfx.CreateChildMesh("SkyBeam", transform, MultiLayerCombatVfx.TaperedLimbMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 13.5f, 0f), Quaternion.identity, new Vector3(0.4f, 13.5f, 0.4f), out _skyBeamMr);

                CreateControlledLight(new Vector3(0f, 3.2f, 0f), new Color(0.35f, 0.88f, 1f), 28f);

                _giantSword = BuildSculptedSword("GiantHeavenlySword", transform, 22.0f, 2.35f, _bladePbrMrs, _bladeCoreMrs, _guardPbrMrs, _handlePbrMrs);
                _helix1 = MultiLayerCombatVfx.CreateChildMesh("SwordHelix1", _giantSword, MultiLayerCombatVfx.HelixRibbonMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 1.5f, 0f), Quaternion.identity, new Vector3(2.4f, 17f, 2.4f), out _helix1Mr);
                _helix2 = MultiLayerCombatVfx.CreateChildMesh("SwordHelix2", _giantSword, MultiLayerCombatVfx.HelixRibbonMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(0f, 1.5f, 0f), Quaternion.Euler(0f, 180f, 0f), new Vector3(1.85f, 17f, 1.85f), out _helix2Mr);

                _wave1 = MultiLayerCombatVfx.CreateChildMesh("ImpactWave1", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 0.45f, 0f), Quaternion.identity, Vector3.one, out _wave1Mr);
                _wave2 = MultiLayerCombatVfx.CreateChildMesh("ImpactWave2", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 1.15f, 0f), Quaternion.identity, Vector3.one, out _wave2Mr);
                _impactPillar = MultiLayerCombatVfx.CreateChildMesh("ImpactStarPillar", transform, MultiLayerCombatVfx.TaperedLimbMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 9f, 0f), Quaternion.identity, new Vector3(3.4f, 9f, 3.4f), out _impactPillarMr);

                for (int i = 0; i < 12; i++)
                {
                    float ang = i * Mathf.PI * 2f / 12f;
                    Vector3 dirOut = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    _miniSwords[i] = BuildSculptedSword($"MiniSword_{i}", transform, 4.6f, 0.56f, _bladePbrMrs, _bladeCoreMrs, _guardPbrMrs, _handlePbrMrs);
                    _miniSwords[i].localPosition = dirOut * 6.8f + Vector3.up * 5.2f;
                    _miniSwords[i].localRotation = Quaternion.LookRotation(dirOut, Vector3.up) * Quaternion.Euler(198f, 0f, 0f);
                }

                for (int i = 0; i < 16; i++)
                {
                    _shards[i] = MultiLayerCombatVfx.CreateChildMesh($"Shard_{i}", transform, MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat, Vector3.up * 0.8f, Quaternion.identity, new Vector3(0.32f, 0.32f, 1.75f), out _shardMrs[i]);
                }
            }

            public void Prepare(Color cyanGlow, Color iceWhite)
            {
                _cyanGlow = cyanGlow;
                _iceWhite = iceWhite;
                AcquireSkillLight(cyanGlow, 10f, 26f);

                _skyBeam.gameObject.SetActive(true);
                _giantSword.gameObject.SetActive(false);
                _wave1.gameObject.SetActive(false);
                _wave2.gameObject.SetActive(false);
                _impactPillar.gameObject.SetActive(false);
                for (int i = 0; i < 12; i++) _miniSwords[i].gameObject.SetActive(false);
                for (int i = 0; i < 16; i++) _shards[i].gameObject.SetActive(false);

                Color goldTrim = new Color(0.96f, 0.78f, 0.24f);
                for (int i = 0; i < _bladePbrMrs.Count; i++) MultiLayerCombatVfx.ApplyPbrBlock(_bladePbrMrs[i], Mpb, new Color(0.78f, 0.94f, 1f), cyanGlow, 1.48f);
                for (int i = 0; i < _bladeCoreMrs.Count; i++) MultiLayerCombatVfx.ApplyUnlitBlock(_bladeCoreMrs[i], Mpb, MultiLayerCombatVfx.ClampControlledHdr(iceWhite, 1.45f, 0.96f, 1.62f));
                for (int i = 0; i < _guardPbrMrs.Count; i++) MultiLayerCombatVfx.ApplyPbrBlock(_guardPbrMrs[i], Mpb, goldTrim, goldTrim, 1.05f);
                for (int i = 0; i < _handlePbrMrs.Count; i++) MultiLayerCombatVfx.ApplyPbrBlock(_handlePbrMrs[i], Mpb, new Color(0.12f, 0.18f, 0.36f), cyanGlow, 0.45f);

                MultiLayerCombatVfx.ApplyUnlitBlock(_outerRingMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(cyanGlow, 1.28f, 0.92f, 1.52f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_octaMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(iceWhite, 1.35f, 0.95f, 1.58f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_innerRingMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(cyanGlow, 1.32f, 0.90f, 1.55f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_skyPortalMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(cyanGlow, 1.25f, 0.85f, 1.50f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_skyOctaMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(iceWhite, 1.32f, 0.92f, 1.55f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_skyBeamMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(cyanGlow, 1.15f, 0.44f, 1.42f));
            }

            public void TickPhase1(float u, float dt)
            {
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                float rOut = Mathf.Lerp(0.5f, 8.8f, ease);
                float rIn = Mathf.Lerp(0.3f, 4.4f, ease);
                float rSky = Mathf.Lerp(0.5f, 9.5f, ease);
                _outerRing.localScale = new Vector3(rOut, 0.4f, rOut);
                _octagram.localScale = Vector3.one * Mathf.Lerp(0.4f, 7.8f, ease);
                _innerRing.localScale = new Vector3(rIn, 0.35f, rIn);
                _skyPortal.localScale = new Vector3(rSky, 0.45f, rSky);
                _skyOcta.localScale = Vector3.one * Mathf.Lerp(0.4f, 8.2f, ease);
                float bw = Mathf.Lerp(0.5f, 2.2f, ease);
                _skyBeam.localScale = new Vector3(bw, 13.5f, bw);

                _outerRing.Rotate(0f, 95f * dt, 0f, Space.Self);
                _octagram.Rotate(0f, -140f * dt, 0f, Space.Self);
                _innerRing.Rotate(0f, 180f * dt, 0f, Space.Self);
                _skyPortal.Rotate(0f, -120f * dt, 0f, Space.Self);
                _skyOcta.Rotate(0f, 160f * dt, 0f, Space.Self);
                SetLightIntensity(Mathf.Lerp(8f, 18f, ease));
            }

            public void BeginSwordDrop()
            {
                _giantSword.gameObject.SetActive(true);
                _giantSword.localRotation = Quaternion.Euler(180f, 0f, 0f);
                _giantSword.localScale = Vector3.one;
                _giantSword.localPosition = new Vector3(0f, 36f, 0f);
                MultiLayerCombatVfx.ApplyUnlitBlock(_helix1Mr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(_cyanGlow, 1.28f, 0.86f, 1.52f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_helix2Mr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(_iceWhite, 1.38f, 0.90f, 1.58f));
            }

            public void TickPhase2(float fallEase, float dt)
            {
                _giantSword.localPosition = new Vector3(0f, Mathf.Lerp(36f, -1.6f, fallEase), 0f);
                _helix1.Rotate(0f, 540f * dt, 0f, Space.Self);
                _helix2.Rotate(0f, -540f * dt, 0f, Space.Self);
                _octagram.Rotate(0f, -260f * dt, 0f, Space.Self);
            }

            public void BeginImpactBurst(Color cyanGlow, Color iceWhite)
            {
                _giantSword.localPosition = new Vector3(0f, -1.6f, 0f);
                _skyBeam.gameObject.SetActive(false);
                _wave1.gameObject.SetActive(true);
                _wave2.gameObject.SetActive(true);
                _impactPillar.gameObject.SetActive(true);
                SetLightIntensity(25f);

                for (int i = 0; i < 12; i++)
                {
                    _miniSwords[i].gameObject.SetActive(true);
                    Vector3 lp = _miniSwords[i].localPosition;
                    lp.y = 5.2f;
                    _miniSwords[i].localPosition = lp;
                }

                for (int i = 0; i < 16; i++)
                {
                    _shards[i].gameObject.SetActive(true);
                    float ang = i * Mathf.PI * 2f / 16f + MultiLayerCombatVfx.NextRange(-0.12f, 0.12f);
                    Vector3 v = new Vector3(Mathf.Cos(ang), MultiLayerCombatVfx.NextRange(0.75f, 1.55f), Mathf.Sin(ang)).normalized * MultiLayerCombatVfx.NextRange(10f, 17f);
                    _shardVels[i] = v;
                    _shards[i].localPosition = Vector3.up * 0.8f;
                    _shards[i].localRotation = Quaternion.LookRotation(v);
                }
            }

            public void TickPhase3(float t, float u, float dt, Color cyanGlow, Color iceWhite)
            {
                float waveU = Mathf.Clamp01(t / 0.55f);
                float waveEase = 1f - Mathf.Pow(1f - waveU, 3f);
                float w1 = Mathf.Lerp(1.5f, 16.5f, waveEase);
                float w2 = Mathf.Lerp(1.2f, 13.5f, waveEase);
                _wave1.localScale = new Vector3(w1, Mathf.Lerp(1.0f, 0.2f, waveU), w1);
                _wave2.localScale = new Vector3(w2, Mathf.Lerp(0.85f, 0.18f, waveU), w2);
                MultiLayerCombatVfx.ApplyUnlitBlock(_wave1Mr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(iceWhite, 1.42f, (1f - waveU) * 0.95f, 1.62f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_wave2Mr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(cyanGlow, 1.30f, (1f - waveU) * 0.86f, 1.55f));

                float pillarU = Mathf.Clamp01(t / 0.35f);
                if (pillarU < 1f)
                {
                    float pw = Mathf.Lerp(3.2f, 0.15f, pillarU);
                    _impactPillar.localScale = new Vector3(pw, 9.5f, pw);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_impactPillarMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(iceWhite, 1.35f, 1f - pillarU, 1.58f));
                }
                else if (_impactPillar.gameObject.activeSelf)
                {
                    _impactPillar.gameObject.SetActive(false);
                }

                float msU = Mathf.Clamp01(t / 0.14f);
                for (int i = 0; i < 12; i++)
                {
                    Vector3 lp = _miniSwords[i].localPosition;
                    lp.y = Mathf.Lerp(5.2f, -0.35f, msU * msU);
                    _miniSwords[i].localPosition = lp;
                }

                for (int i = 0; i < 16; i++)
                {
                    _shardVels[i].y -= 24f * dt;
                    _shards[i].localPosition += _shardVels[i] * dt;
                    if (_shardVels[i].sqrMagnitude > 0.1f)
                        _shards[i].localRotation = Quaternion.LookRotation(_shardVels[i]);
                    _shards[i].localScale = Vector3.Lerp(new Vector3(0.32f, 0.32f, 1.75f), Vector3.zero, u);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_shardMrs[i], Mpb, MultiLayerCombatVfx.ClampControlledHdr(cyanGlow, 1.35f, 1f - u, 1.58f));
                }

                _outerRing.Rotate(0f, 65f * dt, 0f, Space.Self);
                _octagram.Rotate(0f, -90f * dt, 0f, Space.Self);
                _helix1.Rotate(0f, 260f * dt, 0f, Space.Self);
                _helix2.Rotate(0f, -260f * dt, 0f, Space.Self);

                float fade = u > 0.72f ? Mathf.InverseLerp(1f, 0.72f, u) : 1f;
                MultiLayerCombatVfx.ApplyUnlitBlock(_outerRingMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(cyanGlow, 1.28f, 0.92f * fade, 1.52f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_octaMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(iceWhite, 1.35f, 0.95f * fade, 1.58f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_innerRingMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(cyanGlow, 1.32f, 0.90f * fade, 1.55f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_skyPortalMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(cyanGlow, 1.25f, 0.85f * (1f - u), 1.50f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_helix1Mr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(cyanGlow, 1.28f, 0.85f * fade, 1.52f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_helix2Mr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(iceWhite, 1.35f, 0.88f * fade, 1.58f));
                SetLightIntensity(Mathf.Lerp(25f, 0f, u));

                if (u > 0.78f)
                {
                    float shrink = Mathf.InverseLerp(1f, 0.78f, u);
                    _giantSword.localScale = new Vector3(shrink, 1f, shrink);
                }
            }

            private static Transform BuildSculptedSword(
                string name, Transform parent, float totalHeight, float bladeWidth,
                List<MeshRenderer> bladeMrs, List<MeshRenderer> coreMrs, List<MeshRenderer> guardMrs, List<MeshRenderer> handleMrs)
            {
                var sword = new GameObject(name).transform;
                sword.SetParent(parent, false);

                float bladeH = totalHeight * 0.76f;
                float guardY = bladeH;
                float handleH = totalHeight * 0.19f;

                MultiLayerCombatVfx.CreateChildMesh("BladeMesh", sword, MultiLayerCombatVfx.DiamondBladeMesh, MultiLayerCombatVfx.SharedPbrForgedMetalMat, Vector3.zero, Quaternion.identity, new Vector3(bladeWidth, bladeH, bladeWidth * 0.34f), out var bMr); bladeMrs.Add(bMr);
                MultiLayerCombatVfx.CreateChildMesh("BladeCore", sword, MultiLayerCombatVfx.DiamondBladeMesh, MultiLayerCombatVfx.SharedCrispAddMat, Vector3.zero, Quaternion.identity, new Vector3(bladeWidth * 0.42f, bladeH * 0.96f, bladeWidth * 0.46f), out var cMr); coreMrs.Add(cMr);

                MultiLayerCombatVfx.CreateChildMesh("GuardCenter", sword, MultiLayerCombatVfx.BeveledPrismMesh, MultiLayerCombatVfx.SharedPbrForgedMetalMat, new Vector3(0f, guardY, 0f), Quaternion.identity, new Vector3(bladeWidth * 2.35f, totalHeight * 0.036f, bladeWidth * 0.62f), out var g1); guardMrs.Add(g1);
                MultiLayerCombatVfx.CreateChildMesh("GuardWingL", sword, MultiLayerCombatVfx.BeveledPrismMesh, MultiLayerCombatVfx.SharedPbrForgedMetalMat, new Vector3(-bladeWidth * 1.15f, guardY - totalHeight * 0.018f, 0f), Quaternion.Euler(0f, 0f, 24f), new Vector3(bladeWidth * 0.95f, totalHeight * 0.025f, bladeWidth * 0.45f), out var g2); guardMrs.Add(g2);
                MultiLayerCombatVfx.CreateChildMesh("GuardWingR", sword, MultiLayerCombatVfx.BeveledPrismMesh, MultiLayerCombatVfx.SharedPbrForgedMetalMat, new Vector3(bladeWidth * 1.15f, guardY - totalHeight * 0.018f, 0f), Quaternion.Euler(0f, 0f, -24f), new Vector3(bladeWidth * 0.95f, totalHeight * 0.025f, bladeWidth * 0.45f), out var g3); guardMrs.Add(g3);

                MultiLayerCombatVfx.CreateChildMesh("Handle", sword, MultiLayerCombatVfx.TaperedLimbMesh, MultiLayerCombatVfx.SharedPbrWovenClothMat, new Vector3(0f, guardY + handleH * 0.5f, 0f), Quaternion.identity, new Vector3(bladeWidth * 0.18f, handleH * 0.5f, bladeWidth * 0.18f), out var hMr); handleMrs.Add(hMr);
                MultiLayerCombatVfx.CreateChildMesh("Pommel", sword, MultiLayerCombatVfx.FacetedCoreMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(0f, guardY + handleH + totalHeight * 0.025f, 0f), Quaternion.identity, Vector3.one * (bladeWidth * 0.52f), out var pMr); coreMrs.Add(pMr);
                return sword;
            }
        }

        // --- RIG 2C: LONG TRẢO XÉ ĐẤT ---
        private static GameObject CreateDragonClawRendRig()
        {
            EnsureAssets();
            var go = new GameObject("Pooled_LongTraoXeDat");
            var rig = go.AddComponent<DragonClawRendRig>();
            rig.Build();
            go.AddComponent<PooledVfxInstance>();
            return go;
        }

        private sealed class DragonClawRendRig : PooledThirdSkillBase
        {
            private const float RendLen = 16.0f;
            private static readonly float[] LaneX = { -2.4f, 0f, 2.4f };

            public Transform SlashGroupR, SlashGroupL, ClawLegR, ClawLegL;
            public readonly HashSet<ProceduralEnemy> HitR = new HashSet<ProceduralEnemy>();
            public readonly HashSet<ProceduralEnemy> HitL = new HashSet<ProceduralEnemy>();

            private readonly List<MeshRenderer> _scalePbrMrs = new List<MeshRenderer>(32);
            private readonly List<MeshRenderer> _goldPbrMrs = new List<MeshRenderer>(32);
            private readonly List<MeshRenderer> _fireAddMrs = new List<MeshRenderer>(24);

            private readonly Transform[] _crackChars = new Transform[6];
            private readonly MeshRenderer[] _crackCharMrs = new MeshRenderer[6];
            private readonly Transform[] _crackLavas = new Transform[6];
            private readonly MeshRenderer[] _crackLavaMrs = new MeshRenderer[6];
            private readonly Transform[] _crackCores = new Transform[6];
            private readonly MeshRenderer[] _crackCoreMrs = new MeshRenderer[6];

            private readonly Transform[] _rockSpikes = new Transform[20];
            private readonly MeshRenderer[] _rockSpikeMrs = new MeshRenderer[20];
            private readonly float[] _rockSpikeDelays = new float[20];
            private readonly Vector3[] _rockSpikeTargets = new Vector3[20];

            private readonly Transform[] _flameBlades = new Transform[14];
            private readonly MeshRenderer[] _flameBladeMrs = new MeshRenderer[14];
            private readonly float[] _flameDelays = new float[14];
            private readonly Vector3[] _flameTargets = new Vector3[14];

            private readonly Transform[] _magmaBolts = new Transform[8];
            private readonly MeshRenderer[] _magmaBoltMrs = new MeshRenderer[8];

            private readonly Transform[] _debris = new Transform[18];
            private readonly MeshRenderer[] _debrisMrs = new MeshRenderer[18];
            private readonly Vector3[] _debrisVels = new Vector3[18];
            private readonly Vector3[] _debrisSpins = new Vector3[18];

            private Transform _centerShock;
            private MeshRenderer _centerShockMr;
            private readonly Transform[] _smokes = new Transform[8];
            private readonly MeshRenderer[] _smokeMrs = new MeshRenderer[8];
            private readonly Vector3[] _smokeVels = new Vector3[8];

            public void Build()
            {
                Mpb = new MaterialPropertyBlock();
                SlashGroupR = new GameObject("DragonSlashRight").transform;
                SlashGroupR.SetParent(transform, false);
                SlashGroupR.localRotation = Quaternion.Euler(0f, -24f, 0f);

                SlashGroupL = new GameObject("DragonSlashLeft").transform;
                SlashGroupL.SetParent(transform, false);
                SlashGroupL.localRotation = Quaternion.Euler(0f, 24f, 0f);

                ClawLegR = BuildSculptedDragonClaw("GiantDragonLeg_Right", SlashGroupR, _scalePbrMrs, _goldPbrMrs, _fireAddMrs);
                ClawLegL = BuildSculptedDragonClaw("GiantDragonLeg_Left", SlashGroupL, _scalePbrMrs, _goldPbrMrs, _fireAddMrs);

                for (int g = 0; g < 2; g++)
                {
                    Transform parentG = g == 0 ? SlashGroupR : SlashGroupL;
                    float yBoost = g * 0.02f;
                    for (int i = 0; i < 3; i++)
                    {
                        int idx = g * 3 + i;
                        _crackChars[idx] = MultiLayerCombatVfx.CreateChildMesh($"CrackChar_{idx}", parentG, MultiLayerCombatVfx.BeveledPrismMesh, MultiLayerCombatVfx.SharedDarkContrastAlphaMat, new Vector3(LaneX[i], 0.08f + yBoost, 0f), Quaternion.identity, Vector3.zero, out _crackCharMrs[idx]);
                        _crackLavas[idx] = MultiLayerCombatVfx.CreateChildMesh($"CrackLava_{idx}", parentG, MultiLayerCombatVfx.BeveledPrismMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(LaneX[i], 0.14f + yBoost, 0f), Quaternion.identity, Vector3.zero, out _crackLavaMrs[idx]);
                        _crackCores[idx] = MultiLayerCombatVfx.CreateChildMesh($"CrackCore_{idx}", parentG, MultiLayerCombatVfx.BeveledPrismMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(LaneX[i], 0.19f + yBoost, 0f), Quaternion.identity, Vector3.zero, out _crackCoreMrs[idx]);
                    }
                }

                int spIdx = 0;
                int fbIdx = 0;
                for (int g = 0; g < 2; g++)
                {
                    Transform parentG = g == 0 ? SlashGroupR : SlashGroupL;
                    for (int step = 0; step < 5; step++)
                    {
                        float zPos = Mathf.Lerp(-RendLen * 0.44f, RendLen * 0.44f, step / 4f);
                        float delay = step * 0.045f + g * 0.04f;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            Quaternion tilt = Quaternion.Euler(0f, step * 55f, side * -16f);
                            _rockSpikes[spIdx] = MultiLayerCombatVfx.CreateChildMesh($"MagmaSpike_{spIdx}", parentG, MultiLayerCombatVfx.JaggedSpikeMesh, MultiLayerCombatVfx.SharedPbrRoughStoneMat, new Vector3(side * 2.35f, -0.2f, zPos), tilt, Vector3.zero, out _rockSpikeMrs[spIdx]);
                            _rockSpikeDelays[spIdx] = delay;
                            spIdx++;
                        }
                        _flameBlades[fbIdx] = MultiLayerCombatVfx.CreateChildMesh($"FlameJet_{fbIdx}", parentG, MultiLayerCombatVfx.DiamondBladeMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 0.1f, zPos), Quaternion.Euler(180f, step * 40f, 0f), Vector3.zero, out _flameBladeMrs[fbIdx]);
                        _flameDelays[fbIdx] = delay;
                        fbIdx++;
                    }
                }

                for (int c = 0; c < 4; c++)
                {
                    _flameBlades[fbIdx] = MultiLayerCombatVfx.CreateChildMesh($"CenterFlame_{c}", transform, MultiLayerCombatVfx.DiamondBladeMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(0f, 0.15f, 0f), Quaternion.Euler(180f, c * 90f + 45f, 0f), Vector3.zero, out _flameBladeMrs[fbIdx]);
                    _flameDelays[fbIdx] = 0.02f;
                    fbIdx++;
                }

                for (int i = 0; i < 8; i++)
                {
                    float ang = i * Mathf.PI * 2f / 8f;
                    _magmaBolts[i] = MultiLayerCombatVfx.CreateChildMesh($"MagmaBolt_{i}", transform, MultiLayerCombatVfx.ZigZagBoltMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(Mathf.Cos(ang) * 2.4f, 0.2f, Mathf.Sin(ang) * 2.4f), Quaternion.Euler(10f, ang * Mathf.Rad2Deg, -10f), Vector3.zero, out _magmaBoltMrs[i]);
                }

                for (int i = 0; i < 18; i++)
                {
                    bool isRock = (i % 3 != 0);
                    _debris[i] = MultiLayerCombatVfx.CreateChildMesh($"LavaDebris_{i}", transform, isRock ? MultiLayerCombatVfx.CraggyMeteorMesh : MultiLayerCombatVfx.TaperedShardMesh, isRock ? MultiLayerCombatVfx.SharedPbrRoughStoneMat : MultiLayerCombatVfx.SharedCrispAddMat, Vector3.zero, Quaternion.identity, Vector3.zero, out _debrisMrs[i]);
                }

                _centerShock = MultiLayerCombatVfx.CreateChildMesh("CenterGroundShock", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 0.35f, 0f), Quaternion.identity, Vector3.zero, out _centerShockMr);
                for (int i = 0; i < 8; i++)
                {
                    _smokes[i] = MultiLayerCombatVfx.CreateChildMesh($"RendSmoke_{i}", transform, MultiLayerCombatVfx.CraggySmokeMesh, MultiLayerCombatVfx.SharedSoftSmokeAlphaMat, Vector3.zero, Quaternion.identity, Vector3.zero, out _smokeMrs[i]);
                }

                CreateControlledLight(new Vector3(0f, 3.2f, 0f), new Color(1f, 0.48f, 0.12f), 30f);
            }

            public void Prepare()
            {
                HitR.Clear();
                HitL.Clear();
                AcquireSkillLight(new Color(1f, 0.48f, 0.12f), 16f, 30f);

                for (int i = 0; i < _scalePbrMrs.Count; i++) MultiLayerCombatVfx.ApplyPbrBlock(_scalePbrMrs[i], Mpb, new Color(0.75f, 0.12f, 0.06f), new Color(1.0f, 0.25f, 0.05f), 1.38f);
                for (int i = 0; i < _goldPbrMrs.Count; i++) MultiLayerCombatVfx.ApplyPbrBlock(_goldPbrMrs[i], Mpb, new Color(0.95f, 0.74f, 0.16f), new Color(1.0f, 0.76f, 0.18f), 1.15f);
                for (int i = 0; i < _fireAddMrs.Count; i++) MultiLayerCombatVfx.ApplyUnlitBlock(_fireAddMrs[i], Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.78f, 0.20f), 1.38f, 0.94f, 1.60f));

                ClawLegR.gameObject.SetActive(true);
                ClawLegL.gameObject.SetActive(false);
                ClawLegR.localPosition = new Vector3(0.6f, 11.5f, -RendLen * 0.5f - 4.0f);
                ClawLegR.localRotation = Quaternion.Euler(-30f, 0f, -8f);

                for (int i = 0; i < 6; i++)
                {
                    _crackChars[i].localScale = Vector3.zero;
                    _crackLavas[i].localScale = Vector3.zero;
                    _crackCores[i].localScale = Vector3.zero;
                    MultiLayerCombatVfx.ApplyUnlitBlock(_crackCharMrs[i], Mpb, new Color(0.06f, 0.02f, 0.02f, 0.92f));
                    MultiLayerCombatVfx.ApplyUnlitBlock(_crackLavaMrs[i], Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.24f, 0.06f), 1.32f, 0.95f, 1.55f));
                    MultiLayerCombatVfx.ApplyUnlitBlock(_crackCoreMrs[i], Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.94f, 0.68f), 1.45f, 0.98f, 1.62f));
                }

                for (int i = 0; i < _rockSpikes.Length; i++) _rockSpikes[i].gameObject.SetActive(false);
                for (int i = 0; i < _flameBlades.Length; i++) _flameBlades[i].gameObject.SetActive(false);
                for (int i = 0; i < _magmaBolts.Length; i++) _magmaBolts[i].gameObject.SetActive(false);
                for (int i = 0; i < _debris.Length; i++) _debris[i].gameObject.SetActive(false);
                _centerShock.gameObject.SetActive(false);
                for (int i = 0; i < _smokes.Length; i++) _smokes[i].gameObject.SetActive(false);
            }

            public void AnimateLegSwipe(Transform legTr, Transform groupTr, int crackOffset, float localT, float rollSign, HashSet<ProceduralEnemy> hitSet, float dmgMult)
            {
                const float legDur = 0.38f;
                if (localT < 0f) return;
                if (!legTr.gameObject.activeSelf && localT < legDur) legTr.gameObject.SetActive(true);
                if (localT >= legDur)
                {
                    if (legTr.gameObject.activeSelf) legTr.gameObject.SetActive(false);
                    return;
                }

                const float windupT = 0.11f;
                if (localT < windupT)
                {
                    float wu = Mathf.Clamp01(localT / windupT);
                    float ease = 1f - (1f - wu) * (1f - wu);
                    legTr.localPosition = new Vector3(rollSign * 0.4f, Mathf.Lerp(11.5f, 5.8f, ease), Mathf.Lerp(-RendLen * 0.5f - 4.0f, -RendLen * 0.5f - 1.0f, ease));
                    legTr.localRotation = Quaternion.Euler(Mathf.Lerp(-30f, 18f, ease), 0f, rollSign * -10f);
                }
                else
                {
                    float su = Mathf.Clamp01((localT - windupT) / (legDur - windupT));
                    float ease = 1f - Mathf.Pow(1f - su, 2.2f);
                    float curZ = Mathf.Lerp(-RendLen * 0.5f, RendLen * 0.5f, ease);
                    float curLen = Mathf.Max(0.2f, curZ + RendLen * 0.5f);

                    float clawY = su < 0.72f ? Mathf.Lerp(2.5f, 1.85f, su / 0.72f) : Mathf.Lerp(1.85f, 5.6f, (su - 0.72f) / 0.28f);
                    float pitch = su < 0.72f ? Mathf.Lerp(22f, 6f, su / 0.72f) : Mathf.Lerp(6f, -34f, (su - 0.72f) / 0.28f);
                    legTr.localPosition = new Vector3(0f, clawY, curZ);
                    legTr.localRotation = Quaternion.Euler(pitch, 0f, rollSign * -8f);

                    float yBoost = crackOffset > 0 ? 0.02f : 0f;
                    float midZ = -RendLen * 0.5f + curLen * 0.5f;
                    for (int i = 0; i < 3; i++)
                    {
                        int idx = crackOffset + i;
                        _crackChars[idx].localPosition = new Vector3(LaneX[i], 0.08f + yBoost, midZ);
                        _crackChars[idx].localScale = new Vector3(1.58f, 0.08f, curLen);
                        _crackLavas[idx].localPosition = new Vector3(LaneX[i], 0.14f + yBoost, midZ);
                        _crackLavas[idx].localScale = new Vector3(0.90f, 0.10f, curLen);
                        _crackCores[idx].localPosition = new Vector3(LaneX[i], 0.19f + yBoost, midZ);
                        _crackCores[idx].localScale = new Vector3(0.35f, 0.10f, curLen);
                    }

                    Vector3 worldClaw = groupTr.TransformPoint(new Vector3(0f, 0f, curZ));
                    var enemies = ProceduralEnemy.ActiveEnemies;
                    for (int i = enemies.Count - 1; i >= 0; i--)
                    {
                        var e = enemies[i];
                        if (e == null || e.IsDead || hitSet.Contains(e)) continue;
                        if (Vector3.Distance(e.transform.position, worldClaw) <= 5.4f)
                        {
                            hitSet.Add(e);
                            e.TakeDamage(62f * dmgMult);
                            e.ApplyStun(0.55f);
                            e.ApplyBurn(3.5f, 10f * dmgMult);
                        }
                    }
                }
            }

            public void TickCharge(float u)
            {
                float pulse = 1.0f + Mathf.Sin(u * Mathf.PI * 5f) * 0.22f;
                Color lavaCol = Color.Lerp(new Color(1.0f, 0.24f, 0.06f), new Color(1.0f, 0.82f, 0.22f), u);
                for (int i = 0; i < 6; i++)
                {
                    _crackLavas[i].localScale = new Vector3(0.92f * pulse, 0.12f, RendLen);
                    _crackCores[i].localScale = new Vector3(0.42f * pulse, 0.14f, RendLen);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_crackLavaMrs[i], Mpb, MultiLayerCombatVfx.ClampControlledHdr(lavaCol, 1.35f, 0.96f, 1.58f));
                }
                SetLightIntensity(Mathf.Lerp(16f, 25f, u));
            }

            public void BeginEruption()
            {
                SetLightIntensity(26f);
                for (int i = 0; i < _rockSpikes.Length; i++)
                {
                    _rockSpikes[i].gameObject.SetActive(true);
                    _rockSpikeTargets[i] = new Vector3(MultiLayerCombatVfx.NextRange(1.05f, 1.55f), MultiLayerCombatVfx.NextRange(4.2f, 7.6f), MultiLayerCombatVfx.NextRange(1.05f, 1.55f));
                }
                for (int i = 0; i < _flameBlades.Length; i++)
                {
                    _flameBlades[i].gameObject.SetActive(true);
                    bool center = i >= 10;
                    _flameTargets[i] = center
                        ? new Vector3(3.6f, 14.8f, 1.3f)
                        : new Vector3(MultiLayerCombatVfx.NextRange(1.8f, 2.8f), MultiLayerCombatVfx.NextRange(8.5f, 12.8f), MultiLayerCombatVfx.NextRange(0.8f, 1.4f));
                }
                for (int i = 0; i < _magmaBolts.Length; i++)
                {
                    _magmaBolts[i].gameObject.SetActive(true);
                    _magmaBolts[i].localScale = new Vector3(0.85f, MultiLayerCombatVfx.NextRange(9f, 13.5f), 0.85f);
                }
                for (int i = 0; i < _debris.Length; i++)
                {
                    _debris[i].gameObject.SetActive(true);
                    float ang = i * Mathf.PI * 2f / 18f + MultiLayerCombatVfx.NextRange(-0.15f, 0.15f);
                    float radSpd = MultiLayerCombatVfx.NextRange(4.5f, 10.5f);
                    _debrisVels[i] = new Vector3(Mathf.Cos(ang) * radSpd, MultiLayerCombatVfx.NextRange(11f, 19f), Mathf.Sin(ang) * radSpd);
                    _debrisSpins[i] = new Vector3(MultiLayerCombatVfx.NextRange(-260f, 260f), MultiLayerCombatVfx.NextRange(-260f, 260f), MultiLayerCombatVfx.NextRange(-260f, 260f));
                    _debris[i].localPosition = new Vector3(MultiLayerCombatVfx.NextRange(-3.5f, 3.5f), 0.5f, MultiLayerCombatVfx.NextRange(-4.5f, 4.5f));
                    _debris[i].localScale = Vector3.one * ((i % 3 != 0) ? MultiLayerCombatVfx.NextRange(0.42f, 0.85f) : 0.48f);
                }

                _centerShock.gameObject.SetActive(true);
                for (int i = 0; i < _smokes.Length; i++)
                {
                    _smokes[i].gameObject.SetActive(true);
                    float ang = i * Mathf.PI * 2f / 8f;
                    _smokes[i].localPosition = new Vector3(Mathf.Cos(ang) * 2.8f, 1.2f, Mathf.Sin(ang) * 3.2f);
                    _smokeVels[i] = new Vector3(Mathf.Cos(ang) * 1.8f, MultiLayerCombatVfx.NextRange(5.0f, 8.2f), Mathf.Sin(ang) * 1.8f);
                }
            }

            public void TickEruption(float t, float u, float dt)
            {
                float a = 1f - u;
                float easeAll = 1f - Mathf.Pow(1f - u, 3f);
                Color goldHdr = MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.82f, 0.22f), 1.38f, 0.95f * a, 1.58f);
                Color fireHdr = MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.38f, 0.08f), 1.32f, 0.92f * a, 1.55f);

                for (int i = 0; i < _rockSpikes.Length; i++)
                {
                    float lt = Mathf.Max(0f, t - _rockSpikeDelays[i]);
                    float lu = Mathf.Clamp01(lt / 0.16f);
                    float pop = 1f - Mathf.Pow(1f - lu, 3f);
                    float sink = u > 0.68f ? Mathf.InverseLerp(1f, 0.68f, u) : 1f;
                    Vector3 ts = _rockSpikeTargets[i];
                    _rockSpikes[i].localScale = new Vector3(ts.x * sink, Mathf.Max(0.05f, ts.y * pop * sink), ts.z * sink);
                    MultiLayerCombatVfx.ApplyPbrBlock(_rockSpikeMrs[i], Mpb, new Color(0.11f, 0.04f, 0.04f), new Color(1.0f, 0.28f, 0.04f), 1.52f * a);
                }

                for (int i = 0; i < _flameBlades.Length; i++)
                {
                    float lt = Mathf.Max(0f, t - _flameDelays[i]);
                    float lu = Mathf.Clamp01(lt / 0.20f);
                    float burst = 1f - Mathf.Pow(1f - lu, 3f);
                    float fadeOut = u > 0.45f ? Mathf.InverseLerp(1f, 0.45f, u) : 1f;
                    Vector3 ts = _flameTargets[i];
                    float curH = ts.y * burst;
                    Vector3 lp = _flameBlades[i].localPosition;
                    lp.y = curH;
                    _flameBlades[i].localPosition = lp;
                    _flameBlades[i].localScale = new Vector3(ts.x * fadeOut, curH, ts.z * fadeOut);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_flameBladeMrs[i], Mpb, (i & 1) == 0 ? goldHdr : fireHdr);
                }

                float boltScale = Mathf.Clamp01(1f - t / 0.42f);
                for (int i = 0; i < _magmaBolts.Length; i++)
                {
                    _magmaBolts[i].localScale = new Vector3(0.85f * boltScale, _magmaBolts[i].localScale.y, 0.85f * boltScale);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_magmaBoltMrs[i], Mpb, goldHdr);
                }

                for (int i = 0; i < _debris.Length; i++)
                {
                    _debrisVels[i].y -= 30f * dt;
                    _debris[i].localPosition += _debrisVels[i] * dt;
                    _debris[i].Rotate(_debrisSpins[i] * dt, Space.Self);
                    if (u > 0.65f) _debris[i].localScale *= Mathf.Max(0.85f, 1f - 3f * dt);
                    if (i % 3 != 0)
                        MultiLayerCombatVfx.ApplyPbrBlock(_debrisMrs[i], Mpb, new Color(0.12f, 0.04f, 0.04f), new Color(1.0f, 0.28f, 0.04f), 1.45f * a);
                    else
                        MultiLayerCombatVfx.ApplyUnlitBlock(_debrisMrs[i], Mpb, goldHdr);
                }

                float cs = Mathf.Lerp(1.2f, 13.5f, easeAll);
                _centerShock.localScale = new Vector3(cs, Mathf.Lerp(1.0f, 0.2f, u), cs);
                MultiLayerCombatVfx.ApplyUnlitBlock(_centerShockMr, Mpb, goldHdr);

                for (int i = 0; i < _smokes.Length; i++)
                {
                    _smokes[i].localPosition += _smokeVels[i] * ((1f - u * 0.5f) * dt);
                    _smokes[i].localScale = Vector3.one * Mathf.Lerp(1.4f, 4.2f, u);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_smokeMrs[i], Mpb, new Color(0.08f, 0.03f, 0.03f, 0.70f * a));
                }

                for (int i = 0; i < 6; i++)
                {
                    MultiLayerCombatVfx.ApplyUnlitBlock(_crackCharMrs[i], Mpb, new Color(0.06f, 0.02f, 0.02f, 0.92f * a));
                    MultiLayerCombatVfx.ApplyUnlitBlock(_crackLavaMrs[i], Mpb, goldHdr);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_crackCoreMrs[i], Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1f, 0.95f, 0.72f), 1.42f, 0.98f * a, 1.60f));
                }
                SetLightIntensity(26f * a * a);
            }

            private static Transform BuildSculptedDragonClaw(string name, Transform parent, List<MeshRenderer> scaleMrs, List<MeshRenderer> goldMrs, List<MeshRenderer> fireMrs)
            {
                var leg = new GameObject(name).transform;
                leg.SetParent(parent, false);
                Mesh limb = MultiLayerCombatVfx.TaperedLimbMesh;
                Mesh prism = MultiLayerCombatVfx.BeveledPrismMesh;
                Mesh core = MultiLayerCombatVfx.FacetedCoreMesh;
                Material scaleMat = MultiLayerCombatVfx.SharedPbrDragonScaleMat;
                Material goldMat = MultiLayerCombatVfx.SharedPbrForgedMetalMat;
                Material fireMat = MultiLayerCombatVfx.SharedWispyAddMat;

                var upperLeg = new GameObject("DragonUpperLeg").transform;
                upperLeg.SetParent(leg, false);
                upperLeg.localPosition = new Vector3(0f, 7.6f, -5.8f);
                upperLeg.localRotation = Quaternion.Euler(34f, 0f, 0f);
                MultiLayerCombatVfx.CreateChildMesh("ThighMuscle", upperLeg, limb, scaleMat, Vector3.zero, Quaternion.identity, new Vector3(1.55f, 3.8f, 1.65f), out var s1); scaleMrs.Add(s1);
                MultiLayerCombatVfx.CreateChildMesh("ThighRidge", upperLeg, prism, goldMat, new Vector3(0f, 0.2f, -1.55f), Quaternion.identity, new Vector3(1.1f, 5.2f, 0.65f), out var g1); goldMrs.Add(g1);
                for (int s = 0; s < 3; s++)
                {
                    MultiLayerCombatVfx.CreateChildMesh($"ThighSpike_{s}", upperLeg, _curvedTalonMesh, goldMat, new Vector3(0f, 1.8f - s * 1.7f, -1.65f), Quaternion.Euler(-135f, 0f, 0f), new Vector3(0.42f, 0.42f, 1.35f), out var gs);
                    goldMrs.Add(gs);
                }

                Vector3 elbowPos = new Vector3(0f, 5.0f, -3.7f);
                MultiLayerCombatVfx.CreateChildMesh("ElbowJoint", leg, core, scaleMat, elbowPos, Quaternion.identity, new Vector3(1.55f, 1.45f, 1.60f), out var s2); scaleMrs.Add(s2);
                MultiLayerCombatVfx.CreateChildMesh("ElbowPlate", leg, prism, goldMat, elbowPos + new Vector3(0f, 0.2f, -1.1f), Quaternion.identity, new Vector3(2.0f, 1.9f, 1.2f), out var g2); goldMrs.Add(g2);
                MultiLayerCombatVfx.CreateChildMesh("ElbowSpur", leg, _curvedTalonMesh, fireMat, elbowPos + new Vector3(0f, 0.1f, -1.5f), Quaternion.Euler(-145f, 0f, 0f), new Vector3(0.75f, 0.75f, 2.65f), out var f1); fireMrs.Add(f1);
                MultiLayerCombatVfx.CreateChildMesh("ElbowManeC", leg, MultiLayerCombatVfx.TaperedShardMesh, fireMat, elbowPos + new Vector3(0f, 0.7f, -2.1f), Quaternion.Euler(-20f, 0f, 0f), new Vector3(0.65f, 0.65f, 3.8f), out var f2); fireMrs.Add(f2);

                var forearm = new GameObject("DragonForearm").transform;
                forearm.SetParent(leg, false);
                forearm.localPosition = new Vector3(0f, 2.95f, -2.05f);
                forearm.localRotation = Quaternion.Euler(42f, 0f, 0f);
                MultiLayerCombatVfx.CreateChildMesh("ForearmCore", forearm, limb, scaleMat, Vector3.zero, Quaternion.identity, new Vector3(1.30f, 3.2f, 1.35f), out var s3); scaleMrs.Add(s3);
                MultiLayerCombatVfx.CreateChildMesh("ForearmBelt", forearm, prism, goldMat, new Vector3(0f, -1.1f, 0f), Quaternion.identity, new Vector3(2.8f, 0.55f, 2.9f), out var g3); goldMrs.Add(g3);
                MultiLayerCombatVfx.CreateChildMesh("ForearmHelix", forearm, MultiLayerCombatVfx.HelixRibbonMesh, fireMat, new Vector3(0f, -2.2f, 0f), Quaternion.identity, new Vector3(1.95f, 4.6f, 1.95f), out var f3); fireMrs.Add(f3);

                MultiLayerCombatVfx.CreateChildMesh("PawPalm", leg, prism, scaleMat, new Vector3(0f, 1.15f, -0.35f), Quaternion.identity, new Vector3(4.6f, 1.95f, 3.2f), out var s4); scaleMrs.Add(s4);
                MultiLayerCombatVfx.CreateChildMesh("PawArmorTop", leg, prism, goldMat, new Vector3(0f, 2.02f, -0.55f), Quaternion.Euler(14f, 0f, 0f), new Vector3(3.8f, 0.45f, 2.4f), out var g4); goldMrs.Add(g4);

                float[] toeX = { -2.25f, 0f, 2.25f };
                float[] toeYaw = { -14f, 0f, 14f };
                float[] toeScale = { 0.94f, 1.12f, 0.94f };
                for (int i = 0; i < 3; i++)
                {
                    float sc = toeScale[i];
                    var toe = new GameObject($"DragonToe_{i}").transform;
                    toe.SetParent(leg, false);
                    toe.localPosition = new Vector3(toeX[i], 1.10f, 0.75f);
                    toe.localRotation = Quaternion.Euler(12f, toeYaw[i], 0f);

                    MultiLayerCombatVfx.CreateChildMesh("Phalanx1", toe, limb, scaleMat, new Vector3(0f, -0.05f, 0.75f * sc), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.58f * sc, 0.95f * sc, 0.58f * sc), out var ts1); scaleMrs.Add(ts1);
                    MultiLayerCombatVfx.CreateChildMesh("Knuckle1", toe, prism, goldMat, new Vector3(0f, 0.15f, 1.45f * sc), Quaternion.identity, new Vector3(1.15f * sc, 0.95f * sc, 1.05f * sc), out var tg1); goldMrs.Add(tg1);

                    var midJoint = new GameObject("MidJoint").transform;
                    midJoint.SetParent(toe, false);
                    midJoint.localPosition = new Vector3(0f, 0.05f, 1.48f * sc);
                    midJoint.localRotation = Quaternion.Euler(26f, 0f, 0f);
                    MultiLayerCombatVfx.CreateChildMesh("Phalanx2", midJoint, limb, scaleMat, new Vector3(0f, 0f, 0.72f * sc), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.48f * sc, 0.85f * sc, 0.48f * sc), out var ts2); scaleMrs.Add(ts2);
                    MultiLayerCombatVfx.CreateChildMesh("TalonCore", midJoint, _curvedTalonMesh, goldMat, new Vector3(0f, 0.02f, 1.38f * sc), Quaternion.Euler(14f, 0f, 0f), new Vector3(0.76f * sc, 0.85f * sc, 3.65f * sc), out var tg2); goldMrs.Add(tg2);
                    MultiLayerCombatVfx.CreateChildMesh("TalonFireEdge", midJoint, _curvedTalonMesh, fireMat, new Vector3(0f, -0.04f, 1.42f * sc), Quaternion.Euler(16f, 0f, 0f), new Vector3(0.94f * sc, 1.02f * sc, 3.95f * sc), out var tf); fireMrs.Add(tf);
                }

                var dew = new GameObject("DragonDewclaw").transform;
                dew.SetParent(leg, false);
                dew.localPosition = new Vector3(0f, 1.15f, -1.75f);
                dew.localRotation = Quaternion.Euler(24f, 180f, 0f);
                MultiLayerCombatVfx.CreateChildMesh("DewTalon", dew, _curvedTalonMesh, fireMat, new Vector3(0f, 0f, 0.85f), Quaternion.Euler(18f, 0f, 0f), new Vector3(0.58f, 0.65f, 2.25f), out var df); fireMrs.Add(df);
                return leg;
            }
        }

        // --- RIG 2A: SONG LONG PHÁ THIÊN ---
        private static GameObject CreateTwinDragonRig()
        {
            EnsureAssets();
            var go = new GameObject("Pooled_SongLongPhaThien");
            var rig = go.AddComponent<TwinDragonRig>();
            rig.Build();
            go.AddComponent<PooledVfxInstance>();
            return go;
        }

        private sealed class TwinDragonRig : PooledThirdSkillBase
        {
            private const int SegCount = 12;
            public readonly HashSet<ProceduralEnemy> HitAlongPath = new HashSet<ProceduralEnemy>();

            private Transform _launchRing, _launchOcta;
            private MeshRenderer _launchRingMr, _launchOctaMr;
            private readonly Transform[] _redSegs = new Transform[SegCount];
            private readonly Transform[] _goldSegs = new Transform[SegCount];
            private readonly List<MeshRenderer> _redScaleMrs = new List<MeshRenderer>(16);
            private readonly List<MeshRenderer> _goldScaleMrs = new List<MeshRenderer>(16);
            private readonly List<MeshRenderer> _accentMrs = new List<MeshRenderer>(24);

            private Transform _darkCore, _orbCore, _slagShell, _waveRed, _waveGold, _helixFire;
            private MeshRenderer _darkCoreMr, _orbCoreMr, _slagShellMr, _waveRedMr, _waveGoldMr, _helixFireMr;

            private readonly Transform[] _sparks = new Transform[16];
            private readonly MeshRenderer[] _sparkMrs = new MeshRenderer[16];
            private readonly Vector3[] _sparkVels = new Vector3[16];

            public void Build()
            {
                Mpb = new MaterialPropertyBlock();
                _launchRing = MultiLayerCombatVfx.CreateChildMesh("LaunchRing", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, Vector3.zero, Quaternion.identity, Vector3.one * 3.8f, out _launchRingMr);
                _launchOcta = MultiLayerCombatVfx.CreateChildMesh("LaunchOcta", transform, MultiLayerCombatVfx.OctagramSealMesh, MultiLayerCombatVfx.SharedCrispAddMat, Vector3.zero, Quaternion.identity, Vector3.one * 3.4f, out _launchOctaMr);

                BuildDragonSegs("RedDragon", transform, _redSegs, _redScaleMrs, _accentMrs);
                BuildDragonSegs("GoldDragon", transform, _goldSegs, _goldScaleMrs, _accentMrs);

                _darkCore = MultiLayerCombatVfx.CreateChildMesh("TwinDarkContrast", transform, MultiLayerCombatVfx.FacetedCoreMesh, MultiLayerCombatVfx.SharedDarkContrastAlphaMat, Vector3.zero, Quaternion.identity, Vector3.one, out _darkCoreMr);
                _orbCore = MultiLayerCombatVfx.CreateChildMesh("TwinCrystalCore", transform, MultiLayerCombatVfx.FacetedCoreMesh, MultiLayerCombatVfx.SharedCrispAddMat, Vector3.zero, Quaternion.identity, Vector3.one, out _orbCoreMr);
                _slagShell = MultiLayerCombatVfx.CreateChildMesh("TwinMagmaCage", transform, MultiLayerCombatVfx.CraggyMeteorMesh, MultiLayerCombatVfx.SharedPbrRoughStoneMat, Vector3.zero, Quaternion.identity, Vector3.one, out _slagShellMr);
                _waveRed = MultiLayerCombatVfx.CreateChildMesh("TwinWaveRed", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, Vector3.zero, Quaternion.identity, Vector3.one, out _waveRedMr);
                _waveGold = MultiLayerCombatVfx.CreateChildMesh("TwinWaveGold", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, Vector3.zero, Quaternion.identity, Vector3.one, out _waveGoldMr);
                _helixFire = MultiLayerCombatVfx.CreateChildMesh("TwinHelixPillar", transform, MultiLayerCombatVfx.HelixRibbonMesh, MultiLayerCombatVfx.SharedWispyAddMat, Vector3.zero, Quaternion.identity, Vector3.one, out _helixFireMr);

                for (int i = 0; i < 16; i++)
                    _sparks[i] = MultiLayerCombatVfx.CreateChildMesh($"DragonSpark_{i}", transform, MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat, Vector3.zero, Quaternion.identity, new Vector3(0.40f, 0.40f, 1.95f), out _sparkMrs[i]);

                CreateControlledLight(Vector3.zero, new Color(1f, 0.52f, 0.14f), 26f);
            }

            public void PrepareFlight(Vector3 fwd)
            {
                HitAlongPath.Clear();
                AcquireSkillLight(new Color(1f, 0.52f, 0.14f), 18f, 24f);

                Quaternion portalRot = Quaternion.LookRotation(fwd) * Quaternion.Euler(90f, 0f, 0f);
                _launchRing.gameObject.SetActive(true);
                _launchRing.localPosition = Vector3.zero;
                _launchRing.localRotation = portalRot;
                _launchOcta.gameObject.SetActive(true);
                _launchOcta.localPosition = fwd * 0.2f;
                _launchOcta.localRotation = portalRot;

                Color redCol = new Color(1.0f, 0.20f, 0.08f);
                Color goldCol = new Color(1.0f, 0.82f, 0.18f);
                MultiLayerCombatVfx.ApplyUnlitBlock(_launchRingMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(redCol, 1.30f, 0.94f, 1.55f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_launchOctaMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(goldCol, 1.35f, 0.95f, 1.58f));

                for (int i = 0; i < _redScaleMrs.Count; i++) MultiLayerCombatVfx.ApplyPbrBlock(_redScaleMrs[i], Mpb, new Color(0.85f, 0.14f, 0.06f), redCol, 1.48f);
                for (int i = 0; i < _goldScaleMrs.Count; i++) MultiLayerCombatVfx.ApplyPbrBlock(_goldScaleMrs[i], Mpb, new Color(0.95f, 0.72f, 0.14f), goldCol, 1.42f);
                for (int i = 0; i < _accentMrs.Count; i++) MultiLayerCombatVfx.ApplyUnlitBlock(_accentMrs[i], Mpb, MultiLayerCombatVfx.ClampControlledHdr(goldCol, 1.38f, 0.96f, 1.58f));

                for (int i = 0; i < SegCount; i++)
                {
                    _redSegs[i].gameObject.SetActive(true);
                    _goldSegs[i].gameObject.SetActive(true);
                }

                _darkCore.gameObject.SetActive(false);
                _orbCore.gameObject.SetActive(false);
                _slagShell.gameObject.SetActive(false);
                _waveRed.gameObject.SetActive(false);
                _waveGold.gameObject.SetActive(false);
                _helixFire.gameObject.SetActive(false);
                for (int i = 0; i < 16; i++) _sparks[i].gameObject.SetActive(false);
            }

            public Vector3 TickFlight(Vector3 startPos, Vector3 fwd, Vector3 right, Vector3 up, float dist, float t, float u, float dt)
            {
                float headDist = u * dist;
                float helixR = Mathf.Sin(u * Mathf.PI) * 2.25f + 0.45f;

                for (int i = 0; i < SegCount; i++)
                {
                    float segDist = Mathf.Max(0f, headDist - i * 0.88f);
                    float phase = segDist * 0.55f - t * 9.5f;
                    float rLocal = helixR * Mathf.Lerp(1.0f, 0.55f, i / (float)SegCount);

                    Vector3 basePos = startPos + fwd * segDist;
                    Vector3 offset = (right * Mathf.Cos(phase) + up * Mathf.Sin(phase)) * rLocal;

                    _redSegs[i].position = basePos + offset;
                    _goldSegs[i].position = basePos - offset;

                    Vector3 tangOffset = (-right * Mathf.Sin(phase) + up * Mathf.Cos(phase)) * (rLocal * 0.55f);
                    _redSegs[i].rotation = Quaternion.LookRotation((fwd + tangOffset).normalized, Vector3.up);
                    _goldSegs[i].rotation = Quaternion.LookRotation((fwd - tangOffset).normalized, Vector3.up);
                }

                _launchRing.Rotate(0f, 220f * dt, 0f, Space.Self);
                _launchOcta.Rotate(0f, -260f * dt, 0f, Space.Self);
                return startPos + fwd * headDist;
            }

            public void BeginDetonation(Vector3 localImpact, Vector3 worldImpact)
            {
                for (int i = 0; i < SegCount; i++)
                {
                    _redSegs[i].gameObject.SetActive(false);
                    _goldSegs[i].gameObject.SetActive(false);
                }
                _launchRing.gameObject.SetActive(false);
                _launchOcta.gameObject.SetActive(false);

                _darkCore.gameObject.SetActive(true); _darkCore.localPosition = localImpact + Vector3.up * 1.4f;
                _orbCore.gameObject.SetActive(true); _orbCore.localPosition = localImpact + Vector3.up * 1.6f;
                _slagShell.gameObject.SetActive(true); _slagShell.localPosition = localImpact + Vector3.up * 1.6f;
                _waveRed.gameObject.SetActive(true); _waveRed.localPosition = localImpact + Vector3.up * 0.45f;
                _waveGold.gameObject.SetActive(true); _waveGold.localPosition = localImpact + Vector3.up * 1.35f;
                _helixFire.gameObject.SetActive(true); _helixFire.localPosition = localImpact + Vector3.up * 0.2f;

                for (int i = 0; i < 16; i++)
                {
                    _sparks[i].gameObject.SetActive(true);
                    float ang = i * Mathf.PI * 2f / 16f;
                    Vector3 v = new Vector3(Mathf.Cos(ang), MultiLayerCombatVfx.NextRange(0.7f, 1.6f), Mathf.Sin(ang)).normalized * MultiLayerCombatVfx.NextRange(12f, 20f);
                    _sparkVels[i] = v;
                    _sparks[i].localPosition = localImpact + Vector3.up * 1.5f;
                    _sparks[i].localRotation = Quaternion.LookRotation(v);
                }
                SetLightIntensity(26f);
            }

            public void TickDetonation(float u, float dt)
            {
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                float a = 1f - u;

                _darkCore.localScale = Vector3.one * Mathf.Lerp(2.8f, 9.4f, ease);
                MultiLayerCombatVfx.ApplyUnlitBlock(_darkCoreMr, Mpb, new Color(0.10f, 0.03f, 0.02f, 0.78f * a));

                _orbCore.localScale = Vector3.one * Mathf.Lerp(2.2f, 7.6f, ease) * a;
                _orbCore.Rotate(200f * dt, 310f * dt, 0f, Space.Self);
                MultiLayerCombatVfx.ApplyUnlitBlock(_orbCoreMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1f, 0.94f, 0.68f), 1.45f, 0.96f * a * a, 1.62f));

                _slagShell.localScale = Vector3.one * Mathf.Lerp(3.0f, 9.8f, ease) * Mathf.Lerp(1f, 0.2f, u);
                _slagShell.Rotate(-180f * dt, -260f * dt, 0f, Space.Self);
                MultiLayerCombatVfx.ApplyPbrBlock(_slagShellMr, Mpb, new Color(0.14f, 0.04f, 0.03f), new Color(1f, 0.26f, 0.06f), 1.48f * a);

                float wr = Mathf.Lerp(1.5f, 17.5f, ease);
                float wg = Mathf.Lerp(1.2f, 14.2f, ease);
                _waveRed.localScale = new Vector3(wr, Mathf.Lerp(1.1f, 0.2f, u), wr);
                _waveGold.localScale = new Vector3(wg, Mathf.Lerp(0.95f, 0.18f, u), wg);
                _helixFire.Rotate(0f, 440f * dt, 0f, Space.Self);
                _helixFire.localScale = new Vector3(Mathf.Lerp(3.0f, 6.2f, ease), Mathf.Lerp(10f, 16.5f, ease), Mathf.Lerp(3.0f, 6.2f, ease));

                Color redHdr = MultiLayerCombatVfx.ClampControlledHdr(new Color(1f, 0.20f, 0.08f), 1.32f, 0.95f * a, 1.55f);
                Color goldHdr = MultiLayerCombatVfx.ClampControlledHdr(new Color(1f, 0.82f, 0.18f), 1.36f, 0.95f * a, 1.58f);
                MultiLayerCombatVfx.ApplyUnlitBlock(_waveRedMr, Mpb, redHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(_waveGoldMr, Mpb, goldHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(_helixFireMr, Mpb, goldHdr);

                for (int i = 0; i < 16; i++)
                {
                    _sparkVels[i].y -= 25f * dt;
                    _sparks[i].localPosition += _sparkVels[i] * dt;
                    if (_sparkVels[i].sqrMagnitude > 0.05f)
                        _sparks[i].localRotation = Quaternion.LookRotation(_sparkVels[i]);
                    _sparks[i].localScale = Vector3.Lerp(new Vector3(0.40f, 0.40f, 1.95f), Vector3.zero, u);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_sparkMrs[i], Mpb, (i & 1) == 0 ? redHdr : goldHdr);
                }
                SetLightIntensity(26f * a * a);
            }

            private static void BuildDragonSegs(string prefix, Transform parent, Transform[] segs, List<MeshRenderer> scaleMrs, List<MeshRenderer> accentMrs)
            {
                Mesh prism = MultiLayerCombatVfx.BeveledPrismMesh;
                Mesh shard = MultiLayerCombatVfx.TaperedShardMesh;
                Material scaleMat = MultiLayerCombatVfx.SharedPbrDragonScaleMat;
                Material accMat = MultiLayerCombatVfx.SharedCrispAddMat;

                for (int i = 0; i < SegCount; i++)
                {
                    var seg = new GameObject($"{prefix}_Seg{i}").transform;
                    seg.SetParent(parent, false);
                    float t = i / (float)(SegCount - 1);
                    float r = Mathf.Lerp(1.05f, 0.24f, t);

                    if (i == 0)
                    {
                        MultiLayerCombatVfx.CreateChildMesh("Skull", seg, prism, scaleMat, Vector3.zero, Quaternion.identity, new Vector3(1.15f, 0.95f, 1.55f), out var m1); scaleMrs.Add(m1);
                        MultiLayerCombatVfx.CreateChildMesh("Snout", seg, prism, scaleMat, new Vector3(0f, -0.10f, 1.05f), Quaternion.identity, new Vector3(0.76f, 0.56f, 0.95f), out var m2); scaleMrs.Add(m2);
                        MultiLayerCombatVfx.CreateChildMesh("HornL", seg, shard, accMat, new Vector3(-0.42f, 0.52f, -0.25f), Quaternion.Euler(-38f, -15f, 0f), new Vector3(0.24f, 0.24f, 1.35f), out var a1); accentMrs.Add(a1);
                        MultiLayerCombatVfx.CreateChildMesh("HornR", seg, shard, accMat, new Vector3(0.42f, 0.52f, -0.25f), Quaternion.Euler(-38f, 15f, 0f), new Vector3(0.24f, 0.24f, 1.35f), out var a2); accentMrs.Add(a2);
                        MultiLayerCombatVfx.CreateChildMesh("EyeL", seg, MultiLayerCombatVfx.FacetedCoreMesh, accMat, new Vector3(-0.48f, 0.16f, 0.45f), Quaternion.identity, Vector3.one * 0.20f, out var a3); accentMrs.Add(a3);
                        MultiLayerCombatVfx.CreateChildMesh("EyeR", seg, MultiLayerCombatVfx.FacetedCoreMesh, accMat, new Vector3(0.48f, 0.16f, 0.45f), Quaternion.identity, Vector3.one * 0.20f, out var a4); accentMrs.Add(a4);
                    }
                    else
                    {
                        MultiLayerCombatVfx.CreateChildMesh("Body", seg, prism, scaleMat, Vector3.zero, Quaternion.identity, new Vector3(r * 1.15f, r * 1.05f, r * 1.45f), out var mb); scaleMrs.Add(mb);
                        if ((i & 1) == 1)
                        {
                            MultiLayerCombatVfx.CreateChildMesh("SpineFin", seg, shard, accMat, new Vector3(0f, r * 0.55f, 0f), Quaternion.Euler(-70f, 0f, 0f), new Vector3(0.18f, 0.18f, r * 1.05f), out var mf);
                            accentMrs.Add(mf);
                        }
                    }
                    segs[i] = seg;
                }
            }
        }

        // --- RIG 2B: HỎA LONG THIÊN VẪN (SEAL + SINGLE/MEGA METEORS) ---
        private static GameObject CreateMeteorSealRig()
        {
            EnsureAssets();
            var go = new GameObject("Pooled_HoaLongSeal");
            var rig = go.AddComponent<MeteorSealRig>();
            rig.Build();
            go.AddComponent<PooledVfxInstance>();
            return go;
        }

        private sealed class MeteorSealRig : PooledThirdSkillBase
        {
            private Transform _skyRing, _skyOcta, _groundRing, _groundOcta;
            private MeshRenderer _skyRingMr, _skyOctaMr, _groundRingMr, _groundOctaMr;

            public void Build()
            {
                Mpb = new MaterialPropertyBlock();
                _skyRing = MultiLayerCombatVfx.CreateChildMesh("DragonSkyRing", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 26f, 0f), Quaternion.identity, Vector3.one * 0.5f, out _skyRingMr);
                _skyOcta = MultiLayerCombatVfx.CreateChildMesh("DragonSkyOcta", transform, MultiLayerCombatVfx.OctagramSealMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(0f, 25.7f, 0f), Quaternion.identity, Vector3.one * 0.4f, out _skyOctaMr);
                _groundRing = MultiLayerCombatVfx.CreateChildMesh("LavaTargetRing", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 0.16f, 0f), Quaternion.identity, Vector3.one * 0.5f, out _groundRingMr);
                _groundOcta = MultiLayerCombatVfx.CreateChildMesh("LavaTargetOcta", transform, MultiLayerCombatVfx.OctagramSealMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(0f, 0.20f, 0f), Quaternion.identity, Vector3.one * 0.4f, out _groundOctaMr);
                CreateControlledLight(new Vector3(0f, 5f, 0f), new Color(1f, 0.45f, 0.12f), 26f);
            }

            public void Prepare()
            {
                AcquireSkillLight(new Color(1f, 0.45f, 0.12f), 14f, 26f);
                ApplyFadeColors(1f);
            }

            public void TickOpen(float u, float dt)
            {
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                float sr = Mathf.Lerp(1f, 13.5f, ease);
                float gr = Mathf.Lerp(0.8f, 9.5f, ease);
                _skyRing.localScale = new Vector3(sr, 0.5f, sr);
                _skyOcta.localScale = Vector3.one * Mathf.Lerp(0.8f, 12.0f, ease);
                _groundRing.localScale = new Vector3(gr, 0.4f, gr);
                _groundOcta.localScale = Vector3.one * Mathf.Lerp(0.6f, 8.2f, ease);
                TickSpin(dt);
            }

            public void TickSpin(float dt)
            {
                _skyRing.Rotate(0f, 95f * dt, 0f, Space.Self);
                _skyOcta.Rotate(0f, -135f * dt, 0f, Space.Self);
                _groundRing.Rotate(0f, -65f * dt, 0f, Space.Self);
                _groundOcta.Rotate(0f, 85f * dt, 0f, Space.Self);
            }

            public void TickFade(float a, float dt)
            {
                ApplyFadeColors(a);
                SetLightIntensity(14f * a);
                TickSpin(dt);
            }

            private void ApplyFadeColors(float a)
            {
                MultiLayerCombatVfx.ApplyUnlitBlock(_skyRingMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1f, 0.24f, 0.06f), 1.32f, 0.94f * a, 1.55f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_skyOctaMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1f, 0.80f, 0.20f), 1.35f, 0.94f * a, 1.58f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_groundRingMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1f, 0.32f, 0.08f), 1.25f, 0.78f * a, 1.50f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_groundOctaMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1f, 0.72f, 0.16f), 1.25f, 0.70f * a, 1.50f));
            }
        }

        private static GameObject CreateSingleMeteorRig(bool isMega)
        {
            EnsureAssets();
            var go = new GameObject(isMega ? "Pooled_MegaDragonMeteor" : "Pooled_DragonMeteor");
            var rig = go.AddComponent<SingleMeteorRig>();
            rig.Build(isMega);
            go.AddComponent<PooledVfxInstance>();
            return go;
        }

        private sealed class SingleMeteorRig : PooledThirdSkillBase
        {
            private bool _isMega;
            private float _scale;
            private Vector3 _startPos, _impactPos;

            private Transform _meteorBody, _rockPart, _plasmaCage, _tailHelix;
            private MeshRenderer _rockMr, _plasmaCageMr, _tailHelixMr;

            private Transform _waveRing, _fireCore, _firePillar, _smokeCloud;
            private MeshRenderer _waveRingMr, _fireCoreMr, _firePillarMr, _smokeCloudMr;

            private Transform[] _debris;
            private MeshRenderer[] _debrisMrs;
            private Vector3[] _debrisVels;

            public void Build(bool isMega)
            {
                _isMega = isMega;
                _scale = isMega ? 2.65f : 1.25f;
                Mpb = new MaterialPropertyBlock();

                _meteorBody = new GameObject("MeteorBody").transform;
                _meteorBody.SetParent(transform, false);
                _rockPart = MultiLayerCombatVfx.CreateChildMesh("RockCore", _meteorBody, MultiLayerCombatVfx.CraggyMeteorMesh, MultiLayerCombatVfx.SharedPbrRoughStoneMat, Vector3.zero, Quaternion.identity, Vector3.one * _scale, out _rockMr);
                _plasmaCage = MultiLayerCombatVfx.CreateChildMesh("PlasmaCrystalAura", _meteorBody, MultiLayerCombatVfx.FacetedCoreMesh, MultiLayerCombatVfx.SharedWispyAddMat, Vector3.zero, Quaternion.identity, Vector3.one * (_scale * 1.45f), out _plasmaCageMr);
                _tailHelix = MultiLayerCombatVfx.CreateChildMesh("FireTailHelix", _meteorBody, MultiLayerCombatVfx.HelixRibbonMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 0f, -_scale * 0.4f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(_scale * 1.15f, _scale * 5.2f, _scale * 1.15f), out _tailHelixMr);

                _waveRing = MultiLayerCombatVfx.CreateChildMesh("LavaWave", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 0.35f, 0f), Quaternion.identity, Vector3.one, out _waveRingMr);
                _fireCore = MultiLayerCombatVfx.CreateChildMesh("BlastCrystalCore", transform, MultiLayerCombatVfx.FacetedCoreMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(0f, _scale * 0.7f, 0f), Quaternion.identity, Vector3.one, out _fireCoreMr);
                _firePillar = MultiLayerCombatVfx.CreateChildMesh("FireHelixPillar", transform, MultiLayerCombatVfx.HelixRibbonMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 0.2f, 0f), Quaternion.identity, Vector3.one, out _firePillarMr);
                _smokeCloud = MultiLayerCombatVfx.CreateChildMesh("SmokeDome", transform, MultiLayerCombatVfx.CraggySmokeMesh, MultiLayerCombatVfx.SharedSoftSmokeAlphaMat, Vector3.zero, Quaternion.identity, Vector3.one, out _smokeCloudMr);

                int shardCount = isMega ? 16 : 8;
                _debris = new Transform[shardCount];
                _debrisMrs = new MeshRenderer[shardCount];
                _debrisVels = new Vector3[shardCount];
                for (int i = 0; i < shardCount; i++)
                    _debris[i] = MultiLayerCombatVfx.CreateChildMesh($"LavaShard_{i}", transform, MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat, Vector3.up * 0.6f, Quaternion.identity, Vector3.one, out _debrisMrs[i]);

                if (isMega)
                    CreateControlledLight(Vector3.up * 2.5f, new Color(1f, 0.42f, 0.08f), 28f);
            }

            public void Prepare(Vector3 impactPos, bool isMega)
            {
                _impactPos = impactPos;
                Vector3 startOffset = new Vector3(MultiLayerCombatVfx.NextRange(-5.5f, 5.5f), isMega ? 31f : 27f, MultiLayerCombatVfx.NextRange(-5.5f, 5.5f));
                _startPos = impactPos + startOffset;

                _meteorBody.gameObject.SetActive(true);
                _meteorBody.position = _startPos;
                _meteorBody.rotation = Quaternion.LookRotation((_impactPos - _startPos).normalized);

                MultiLayerCombatVfx.ApplyPbrBlock(_rockMr, Mpb, new Color(0.14f, 0.06f, 0.04f), new Color(1f, 0.30f, 0.04f), isMega ? 1.65f : 1.45f);
                MultiLayerCombatVfx.ApplyUnlitBlock(_plasmaCageMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1f, 0.44f, 0.08f), 1.32f, 0.84f, 1.55f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_tailHelixMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1f, 0.72f, 0.16f), 1.32f, 0.86f, 1.55f));

                _waveRing.gameObject.SetActive(false);
                _fireCore.gameObject.SetActive(false);
                _firePillar.gameObject.SetActive(false);
                _smokeCloud.gameObject.SetActive(false);
                for (int i = 0; i < _debris.Length; i++) _debris[i].gameObject.SetActive(false);
            }

            public void TickFall(float u, float dt)
            {
                _meteorBody.position = Vector3.Lerp(_startPos, _impactPos + Vector3.up * (_scale * 0.4f), u * u);
                _rockPart.Rotate(240f * dt, 320f * dt, 180f * dt, Space.Self);
                _plasmaCage.Rotate(-190f * dt, -260f * dt, 0f, Space.Self);
                _tailHelix.Rotate(0f, 480f * dt, 0f, Space.Self);
            }

            public void BeginBlast()
            {
                _meteorBody.gameObject.SetActive(false);
                _waveRing.gameObject.SetActive(true);
                _fireCore.gameObject.SetActive(true);
                _firePillar.gameObject.SetActive(true);
                _smokeCloud.gameObject.SetActive(true);
                if (_isMega) AcquireSkillLight(new Color(1f, 0.42f, 0.08f), 25f, 28f);

                for (int i = 0; i < _debris.Length; i++)
                {
                    _debris[i].gameObject.SetActive(true);
                    float ang = i * Mathf.PI * 2f / _debris.Length + MultiLayerCombatVfx.NextRange(-0.18f, 0.18f);
                    Vector3 v = new Vector3(Mathf.Cos(ang), MultiLayerCombatVfx.NextRange(0.9f, 1.8f), Mathf.Sin(ang)).normalized
                              * MultiLayerCombatVfx.NextRange(_isMega ? 12f : 7f, _isMega ? 20f : 12f);
                    _debrisVels[i] = v;
                    _debris[i].localPosition = Vector3.up * 0.6f;
                    _debris[i].localRotation = Quaternion.LookRotation(v);
                }
            }

            public void TickBlast(float u, float dt)
            {
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                float a = 1f - u;

                float wr = Mathf.Lerp(_scale, _isMega ? 17.5f : 8.5f, ease);
                _waveRing.localScale = new Vector3(wr, Mathf.Lerp(1.0f, 0.2f, u), wr);
                _fireCore.localScale = Vector3.one * Mathf.Lerp(_scale * 1.8f, _isMega ? 7.8f : 4.0f, ease) * a;
                _fireCore.Rotate(200f * dt, 300f * dt, 0f, Space.Self);
                _firePillar.localScale = new Vector3(Mathf.Lerp(_scale * 1.5f, _scale * 3.1f, ease), Mathf.Lerp(_scale * 3.5f, _isMega ? 15.5f : 8.5f, ease), Mathf.Lerp(_scale * 1.5f, _scale * 3.1f, ease));
                _firePillar.Rotate(0f, 320f * dt, 0f, Space.Self);
                _smokeCloud.localPosition = new Vector3(0f, Mathf.Lerp(_scale * 0.9f, _isMega ? 7.5f : 4.2f, ease), 0f);
                _smokeCloud.localScale = Vector3.one * Mathf.Lerp(_scale * 1.3f, _isMega ? 6.2f : 3.0f, ease);

                Color waveHdr = MultiLayerCombatVfx.ClampControlledHdr(new Color(1f, 0.32f, 0.06f), 1.35f, 0.95f * a, 1.58f);
                MultiLayerCombatVfx.ApplyUnlitBlock(_waveRingMr, Mpb, waveHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(_fireCoreMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1f, 0.92f, 0.55f), 1.45f, 0.95f * a * a, 1.62f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_firePillarMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1f, 0.72f, 0.16f), 1.30f, 0.85f * a, 1.52f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_smokeCloudMr, Mpb, new Color(0.08f, 0.04f, 0.04f, 0.70f * a));

                float baseS = _isMega ? 0.62f : 0.36f;
                for (int i = 0; i < _debris.Length; i++)
                {
                    _debrisVels[i].y -= 28f * dt;
                    _debris[i].localPosition += _debrisVels[i] * dt;
                    if (_debrisVels[i].sqrMagnitude > 0.05f)
                        _debris[i].localRotation = Quaternion.LookRotation(_debrisVels[i]);
                    _debris[i].localScale = new Vector3(baseS * 0.4f, baseS * 0.4f, baseS * 1.8f) * a;
                    MultiLayerCombatVfx.ApplyUnlitBlock(_debrisMrs[i], Mpb, waveHdr);
                }

                if (_isMega) SetLightIntensity(25f * a * a);
            }
        }

        // --- RIG 3A: TU LA ĐỊA NGỤC TRẢO ---
        private static GameObject CreateAsuraInfernalRig()
        {
            EnsureAssets();
            var go = new GameObject("Pooled_TuLaDiaNgucTrao");
            var rig = go.AddComponent<AsuraInfernalRig>();
            rig.Build();
            go.AddComponent<PooledVfxInstance>();
            return go;
        }

        private sealed class AsuraInfernalRig : PooledThirdSkillBase
        {
            public Transform DemonRoot;
            private Transform _torsoPivot, _headPivot, _jawPivot, _leftShoulder, _rightShoulder, _leftElbow, _rightElbow;
            private readonly List<Transform> _leftFingers = new List<Transform>(8);
            private readonly List<Transform> _rightFingers = new List<Transform>(8);

            private readonly List<MeshRenderer> _skinPbrMrs = new List<MeshRenderer>(28);
            private readonly List<MeshRenderer> _armorPbrMrs = new List<MeshRenderer>(28);
            private readonly List<MeshRenderer> _clawGlowMrs = new List<MeshRenderer>(24);
            private readonly List<MeshRenderer> _eyeGlowMrs = new List<MeshRenderer>(16);

            private Transform _pitDisc, _outerRing, _octagram;
            private MeshRenderer _pitDiscMr, _outerRingMr, _octaMr;
            private readonly Transform[] _chains = new Transform[6];
            private readonly MeshRenderer[] _chainMrs = new MeshRenderer[6];

            private Transform _shock1, _shock2, _goldRingGround, _goldRingVert, _starFlare;
            private MeshRenderer _shock1Mr, _shock2Mr, _goldRingGroundMr, _goldRingVertMr, _starFlareMr;

            private readonly Transform[] _goldSparks = new Transform[18];
            private readonly MeshRenderer[] _goldSparkMrs = new MeshRenderer[18];
            private readonly Vector3[] _goldSparkVels = new Vector3[18];

            private readonly Transform[] _bolts = new Transform[6];
            private readonly MeshRenderer[] _boltMrs = new MeshRenderer[6];

            private readonly Transform[] _smokes = new Transform[10];
            private readonly MeshRenderer[] _smokeMrs = new MeshRenderer[10];
            private readonly Vector3[] _smokeVels = new Vector3[10];

            public void Build()
            {
                Mpb = new MaterialPropertyBlock();
                _pitDisc = MultiLayerCombatVfx.CreateChildMesh("AbyssPit", transform, MultiLayerCombatVfx.FlatRadialDiscMesh, MultiLayerCombatVfx.SharedDarkContrastAlphaMat, new Vector3(0f, 0.06f, 0f), Quaternion.identity, Vector3.one * 0.5f, out _pitDiscMr);
                _outerRing = MultiLayerCombatVfx.CreateChildMesh("AsuraOuterRing", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 0.16f, 0f), Quaternion.identity, Vector3.one * 0.5f, out _outerRingMr);
                _octagram = MultiLayerCombatVfx.CreateChildMesh("AsuraOcta", transform, MultiLayerCombatVfx.OctagramSealMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(0f, 0.20f, 0f), Quaternion.identity, Vector3.one * 0.4f, out _octaMr);

                for (int i = 0; i < 6; i++)
                {
                    float ang = i * Mathf.PI * 2f / 6f;
                    Vector3 dirOut = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    _chains[i] = MultiLayerCombatVfx.CreateChildMesh($"Chain_{i}", transform, MultiLayerCombatVfx.ZigZagBoltMesh, MultiLayerCombatVfx.SharedCrispAddMat, dirOut * 4.2f + Vector3.up * 0.85f, Quaternion.LookRotation(-dirOut) * Quaternion.Euler(90f, 0f, 0f), new Vector3(0.55f, 0.1f, 0.55f), out _chainMrs[i]);
                }

                DemonRoot = BuildSculptedAbyssDemon();

                _shock1 = MultiLayerCombatVfx.CreateChildMesh("BloodShock1", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 1.8f, 0f), Quaternion.identity, Vector3.one, out _shock1Mr);
                _shock2 = MultiLayerCombatVfx.CreateChildMesh("AbyssShock2", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 3.2f, 0f), Quaternion.identity, Vector3.one, out _shock2Mr);
                _goldRingGround = MultiLayerCombatVfx.CreateChildMesh("GoldClapRingGround", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat, new Vector3(0f, 0.65f, 0f), Quaternion.identity, Vector3.one, out _goldRingGroundMr);
                _goldRingVert = MultiLayerCombatVfx.CreateChildMesh("GoldClapRingVertical", transform, MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(0f, 2.5f, 0f), Quaternion.Euler(0f, 0f, 90f), Vector3.one, out _goldRingVertMr);
                _starFlare = MultiLayerCombatVfx.CreateChildMesh("CrushStarFlare", transform, MultiLayerCombatVfx.StarFlareMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(0f, 2.5f, 0f), Quaternion.identity, Vector3.one, out _starFlareMr);

                for (int i = 0; i < 18; i++)
                    _goldSparks[i] = MultiLayerCombatVfx.CreateChildMesh($"GoldClapSpark_{i}", transform, MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(0f, 2.4f, 0f), Quaternion.identity, new Vector3(0.28f, 0.28f, 1.75f), out _goldSparkMrs[i]);

                for (int i = 0; i < 6; i++)
                {
                    float ang = i * Mathf.PI * 2f / 6f + 0.25f;
                    _bolts[i] = MultiLayerCombatVfx.CreateChildMesh($"BloodBolt_{i}", transform, MultiLayerCombatVfx.ZigZagBoltMesh, MultiLayerCombatVfx.SharedCrispAddMat, new Vector3(Mathf.Cos(ang) * 1.6f, 0.5f, Mathf.Sin(ang) * 1.6f), Quaternion.Euler(14f, ang * Mathf.Rad2Deg, -14f), new Vector3(1.1f, 12.5f, 1.1f), out _boltMrs[i]);
                }

                for (int i = 0; i < 10; i++)
                    _smokes[i] = MultiLayerCombatVfx.CreateChildMesh($"AbyssSmoke_{i}", transform, MultiLayerCombatVfx.CraggySmokeMesh, MultiLayerCombatVfx.SharedSoftSmokeAlphaMat, Vector3.zero, Quaternion.identity, Vector3.one, out _smokeMrs[i]);

                CreateControlledLight(new Vector3(0f, 3.5f, 0f), new Color(0.95f, 0.16f, 0.35f), 28f);
            }

            public void Prepare()
            {
                AcquireSkillLight(new Color(0.95f, 0.16f, 0.35f), 14f, 28f);
                DemonRoot.gameObject.SetActive(false);

                for (int i = 0; i < _skinPbrMrs.Count; i++) MultiLayerCombatVfx.ApplyPbrBlock(_skinPbrMrs[i], Mpb, new Color(0.09f, 0.04f, 0.12f), new Color(0.55f, 0.06f, 0.25f), 1.05f);
                for (int i = 0; i < _armorPbrMrs.Count; i++) MultiLayerCombatVfx.ApplyPbrBlock(_armorPbrMrs[i], Mpb, new Color(0.24f, 0.04f, 0.08f), new Color(1.0f, 0.14f, 0.18f), 1.48f);
                for (int i = 0; i < _clawGlowMrs.Count; i++) MultiLayerCombatVfx.ApplyUnlitBlock(_clawGlowMrs[i], Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.28f, 0.22f), 1.38f, 0.96f, 1.58f));
                for (int i = 0; i < _eyeGlowMrs.Count; i++) MultiLayerCombatVfx.ApplyUnlitBlock(_eyeGlowMrs[i], Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.88f, 0.24f), 1.45f, 1.0f, 1.62f));

                ApplySealFade(1f);

                _shock1.gameObject.SetActive(false);
                _shock2.gameObject.SetActive(false);
                _goldRingGround.gameObject.SetActive(false);
                _goldRingVert.gameObject.SetActive(false);
                _starFlare.gameObject.SetActive(false);
                for (int i = 0; i < 18; i++) _goldSparks[i].gameObject.SetActive(false);
                for (int i = 0; i < 6; i++) _bolts[i].gameObject.SetActive(false);
                for (int i = 0; i < 10; i++) _smokes[i].gameObject.SetActive(false);
            }

            public void TickPhase1(float u, float dt)
            {
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                float pd = Mathf.Lerp(0.4f, 8.2f, ease);
                float outerR = Mathf.Lerp(0.5f, 8.8f, ease);
                _pitDisc.localScale = new Vector3(pd, 1f, pd);
                _outerRing.localScale = new Vector3(outerR, 0.45f, outerR);
                _octagram.localScale = Vector3.one * Mathf.Lerp(0.4f, 7.9f, ease);
                _outerRing.Rotate(0f, -120f * dt, 0f, Space.Self);
                _octagram.Rotate(0f, 175f * dt, 0f, Space.Self);

                for (int i = 0; i < 6; i++)
                    _chains[i].localScale = new Vector3(0.55f, Mathf.Lerp(0.2f, 5.2f, ease), 0.55f);
            }

            public void TickDemonRise(float u, float dt)
            {
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                DemonRoot.localPosition = new Vector3(0f, Mathf.Lerp(-10.5f, 0.2f, ease), -4.9f);
                _torsoPivot.localRotation = Quaternion.Euler(Mathf.Lerp(18f, -12f, ease), 0f, 0f);
                _headPivot.localRotation = Quaternion.Euler(Mathf.Lerp(10f, -16f, ease), 0f, 0f);
                _jawPivot.localRotation = Quaternion.Euler(Mathf.Lerp(4f, 34f, ease), 0f, 0f);

                _leftShoulder.localRotation = Quaternion.Euler(-18f, Mathf.Lerp(-15f, -52f, ease), Mathf.Lerp(-10f, -26f, ease));
                _rightShoulder.localRotation = Quaternion.Euler(-18f, Mathf.Lerp(15f, 52f, ease), Mathf.Lerp(10f, 26f, ease));
                _leftElbow.localRotation = Quaternion.Euler(0f, Mathf.Lerp(15f, 34f, ease), 0f);
                _rightElbow.localRotation = Quaternion.Euler(0f, Mathf.Lerp(-15f, -34f, ease), 0f);
                SetHandCurl(_leftFingers, -1f, 0f);
                SetHandCurl(_rightFingers, 1f, 0f);

                _outerRing.Rotate(0f, -110f * dt, 0f, Space.Self);
                _octagram.Rotate(0f, 160f * dt, 0f, Space.Self);
            }

            public void TickDemonCrush(float slam)
            {
                _torsoPivot.localRotation = Quaternion.Euler(Mathf.Lerp(-12f, 22f, slam), 0f, 0f);
                _headPivot.localRotation = Quaternion.Euler(Mathf.Lerp(-16f, 14f, slam), 0f, 0f);
                _jawPivot.localRotation = Quaternion.Euler(Mathf.Lerp(34f, 6f, slam), 0f, 0f);

                _leftShoulder.localRotation = Quaternion.Euler(Mathf.Lerp(-18f, 8f, slam), Mathf.Lerp(-52f, 26f, slam), Mathf.Lerp(-26f, 8f, slam));
                _rightShoulder.localRotation = Quaternion.Euler(Mathf.Lerp(-18f, 8f, slam), Mathf.Lerp(52f, -26f, slam), Mathf.Lerp(26f, -8f, slam));
                _leftElbow.localRotation = Quaternion.Euler(0f, Mathf.Lerp(34f, 44f, slam), 0f);
                _rightElbow.localRotation = Quaternion.Euler(0f, Mathf.Lerp(-34f, -44f, slam), 0f);
                SetHandCurl(_leftFingers, -1f, slam);
                SetHandCurl(_rightFingers, 1f, slam);
            }

            public void BeginCrushBurst()
            {
                SetLightIntensity(26f);
                _shock1.gameObject.SetActive(true);
                _shock2.gameObject.SetActive(true);
                _goldRingGround.gameObject.SetActive(true);
                _goldRingVert.gameObject.SetActive(true);
                _starFlare.gameObject.SetActive(true);

                for (int i = 0; i < 18; i++)
                {
                    _goldSparks[i].gameObject.SetActive(true);
                    float ang = i * Mathf.PI * 2f / 18f + MultiLayerCombatVfx.NextRange(-0.10f, 0.10f);
                    Vector3 v = new Vector3(Mathf.Cos(ang), MultiLayerCombatVfx.NextRange(0.45f, 1.45f), Mathf.Sin(ang)).normalized * MultiLayerCombatVfx.NextRange(11f, 19f);
                    _goldSparkVels[i] = v;
                    _goldSparks[i].localPosition = new Vector3(0f, 2.4f, 0f);
                    _goldSparks[i].localRotation = Quaternion.LookRotation(v);
                }

                for (int i = 0; i < 6; i++) _bolts[i].gameObject.SetActive(true);
                for (int i = 0; i < 10; i++)
                {
                    _smokes[i].gameObject.SetActive(true);
                    float ang = i * Mathf.PI * 2f / 10f;
                    _smokes[i].localPosition = new Vector3(Mathf.Cos(ang) * 1.4f, 2.2f, Mathf.Sin(ang) * 1.4f);
                    _smokeVels[i] = new Vector3(Mathf.Cos(ang) * 4.5f, MultiLayerCombatVfx.NextRange(3.5f, 7.5f), Mathf.Sin(ang) * 4.5f);
                }
            }

            public void TickCrushBurst(float t, float u, float dt)
            {
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                float a = 1f - u;

                float s1 = Mathf.Lerp(1.5f, 16.5f, ease);
                float s2 = Mathf.Lerp(1.2f, 13.8f, ease);
                float gg = Mathf.Lerp(1.1f, 14.8f, ease);
                float gv = Mathf.Lerp(1.0f, 11.5f, ease);
                _shock1.localScale = new Vector3(s1, Mathf.Lerp(1.1f, 0.2f, u), s1);
                _shock2.localScale = new Vector3(s2, Mathf.Lerp(0.95f, 0.18f, u), s2);
                _goldRingGround.localScale = new Vector3(gg, Mathf.Lerp(0.9f, 0.18f, u), gg);
                _goldRingVert.localScale = new Vector3(gv, Mathf.Lerp(0.9f, 0.18f, u), gv);
                _starFlare.localScale = Vector3.one * Mathf.Lerp(5.2f, 0.3f, u);
                _starFlare.Rotate(180f * dt, 260f * dt, 0f, Space.Self);

                Color bloodHdr = MultiLayerCombatVfx.ClampControlledHdr(new Color(0.95f, 0.12f, 0.18f), 1.32f, 0.95f * a, 1.55f);
                Color abyssHdr = MultiLayerCombatVfx.ClampControlledHdr(new Color(0.68f, 0.16f, 1.0f), 1.28f, 0.90f * a, 1.52f);
                Color goldHdr = MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.86f, 0.24f), 1.42f, 0.98f * a, 1.60f);

                MultiLayerCombatVfx.ApplyUnlitBlock(_shock1Mr, Mpb, bloodHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(_shock2Mr, Mpb, abyssHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(_goldRingGroundMr, Mpb, goldHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(_goldRingVertMr, Mpb, goldHdr);
                MultiLayerCombatVfx.ApplyUnlitBlock(_starFlareMr, Mpb, goldHdr);

                for (int i = 0; i < 18; i++)
                {
                    _goldSparkVels[i].y -= 24f * dt;
                    _goldSparks[i].localPosition += _goldSparkVels[i] * dt;
                    if (_goldSparkVels[i].sqrMagnitude > 0.1f)
                        _goldSparks[i].localRotation = Quaternion.LookRotation(_goldSparkVels[i]);
                    _goldSparks[i].localScale = Vector3.Lerp(new Vector3(0.28f, 0.28f, 1.75f), Vector3.zero, u);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_goldSparkMrs[i], Mpb, goldHdr);
                }

                if (u <= 0.42f)
                {
                    float squeeze = 0.92f + 0.08f * Mathf.Sin(t * 48f);
                    SetHandCurl(_leftFingers, -1f, squeeze);
                    SetHandCurl(_rightFingers, 1f, squeeze);
                }
                else
                {
                    float sinkU = Mathf.InverseLerp(0.42f, 1f, u);
                    DemonRoot.localPosition = new Vector3(0f, Mathf.Lerp(0.2f, -12.5f, sinkU * sinkU), -4.9f);
                }

                float boltA = Mathf.Clamp01(1f - t / 0.42f);
                Color boltHdr = MultiLayerCombatVfx.ClampControlledHdr(new Color(1f, 0.30f, 0.45f), 1.40f, boltA, 1.60f);
                for (int i = 0; i < 6; i++)
                {
                    _bolts[i].Rotate(0f, 420f * dt, 0f, Space.Self);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_boltMrs[i], Mpb, boltHdr);
                }

                for (int i = 0; i < 10; i++)
                {
                    _smokes[i].localPosition += _smokeVels[i] * ((1f - u * 0.6f) * dt);
                    _smokes[i].localScale = Vector3.one * Mathf.Lerp(1.4f, 4.4f, ease);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_smokeMrs[i], Mpb, new Color(0.06f, 0.02f, 0.09f, 0.76f * a));
                }

                ApplySealFade(a);
                SetLightIntensity(26f * a * a);
                _outerRing.Rotate(0f, -70f * dt, 0f, Space.Self);
                _octagram.Rotate(0f, 95f * dt, 0f, Space.Self);
            }

            private void ApplySealFade(float fade)
            {
                MultiLayerCombatVfx.ApplyUnlitBlock(_pitDiscMr, Mpb, new Color(0.04f, 0.01f, 0.06f, 0.88f * fade));
                MultiLayerCombatVfx.ApplyUnlitBlock(_outerRingMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(0.95f, 0.12f, 0.18f), 1.30f, 0.95f * fade, 1.55f));
                MultiLayerCombatVfx.ApplyUnlitBlock(_octaMr, Mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(0.68f, 0.16f, 1.0f), 1.28f, 0.92f * fade, 1.52f));
                Color chHdr = MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.24f, 0.30f), 1.30f, 0.92f * fade, 1.55f);
                for (int i = 0; i < 6; i++) MultiLayerCombatVfx.ApplyUnlitBlock(_chainMrs[i], Mpb, chHdr);
            }

            private static void SetHandCurl(List<Transform> joints, float sideSign, float curl01)
            {
                float inward = -sideSign;
                float angBase = Mathf.Lerp(18f, -68f, curl01) * inward;
                float angTip = Mathf.Lerp(10f, -78f, curl01) * inward;
                for (int i = 0; i < joints.Count; i++)
                    joints[i].localRotation = Quaternion.Euler(0f, 0f, (i & 1) == 1 ? angTip : angBase);
            }

            private Transform BuildSculptedAbyssDemon()
            {
                var demon = new GameObject("ColossalAbyssDemon").transform;
                demon.SetParent(transform, false);

                Mesh prism = MultiLayerCombatVfx.BeveledPrismMesh;
                Mesh limb = MultiLayerCombatVfx.TaperedLimbMesh;
                Mesh core = MultiLayerCombatVfx.FacetedCoreMesh;
                Material skinMat = MultiLayerCombatVfx.SharedPbrRoughStoneMat;
                Material armorMat = MultiLayerCombatVfx.SharedPbrForgedMetalMat;
                Material clawMat = MultiLayerCombatVfx.SharedWispyAddMat;
                Material eyeMat = MultiLayerCombatVfx.SharedCrispAddMat;

                _torsoPivot = new GameObject("DemonTorsoPivot").transform;
                _torsoPivot.SetParent(demon, false);
                _torsoPivot.localPosition = new Vector3(0f, 1.2f, 0f);

                MultiLayerCombatVfx.CreateChildMesh("Waist", _torsoPivot, limb, skinMat, new Vector3(0f, 1.2f, 0f), Quaternion.identity, new Vector3(1.8f, 1.8f, 1.25f), out var sk1); _skinPbrMrs.Add(sk1);
                MultiLayerCombatVfx.CreateChildMesh("ChestUpper", _torsoPivot, prism, skinMat, new Vector3(0f, 4.1f, 0.2f), Quaternion.identity, new Vector3(5.8f, 4.1f, 3.6f), out var sk2); _skinPbrMrs.Add(sk2);
                MultiLayerCombatVfx.CreateChildMesh("SternumArmor", _torsoPivot, prism, armorMat, new Vector3(0f, 4.2f, 1.85f), Quaternion.Euler(-8f, 0f, 45f), new Vector3(1.65f, 1.65f, 0.65f), out var ar1); _armorPbrMrs.Add(ar1);
                MultiLayerCombatVfx.CreateChildMesh("AbyssHeart", _torsoPivot, core, clawMat, new Vector3(0f, 4.2f, 2.05f), Quaternion.identity, new Vector3(0.85f, 0.85f, 0.45f), out var cl1); _clawGlowMrs.Add(cl1);

                for (int r = 0; r < 3; r++)
                {
                    float ry = 2.6f + r * 0.95f;
                    MultiLayerCombatVfx.CreateChildMesh($"DemonRibL_{r}", _torsoPivot, _curvedTalonMesh, armorMat, new Vector3(-2.4f, ry, 1.15f), Quaternion.Euler(10f, 58f, -15f), new Vector3(0.55f, 0.55f, 1.95f), out var rl); _armorPbrMrs.Add(rl);
                    MultiLayerCombatVfx.CreateChildMesh($"DemonRibR_{r}", _torsoPivot, _curvedTalonMesh, armorMat, new Vector3(2.4f, ry, 1.15f), Quaternion.Euler(10f, -58f, 15f), new Vector3(0.55f, 0.55f, 1.95f), out var rr); _armorPbrMrs.Add(rr);
                    MultiLayerCombatVfx.CreateChildMesh($"BackSpike_{r}", _torsoPivot, _curvedTalonMesh, clawMat, new Vector3(0f, 3.0f + r * 1.35f, -1.65f), Quaternion.Euler(-135f, 0f, 0f), new Vector3(0.68f, 0.68f, 2.45f), out var bs); _clawGlowMrs.Add(bs);
                }

                _headPivot = new GameObject("DemonHeadPivot").transform;
                _headPivot.SetParent(_torsoPivot, false);
                _headPivot.localPosition = new Vector3(0f, 6.55f, 0.55f);

                MultiLayerCombatVfx.CreateChildMesh("Skull", _headPivot, prism, skinMat, new Vector3(0f, 1.15f, 0f), Quaternion.identity, new Vector3(2.65f, 2.45f, 2.75f), out var sk3); _skinPbrMrs.Add(sk3);
                MultiLayerCombatVfx.CreateChildMesh("CrownPlate", _headPivot, prism, armorMat, new Vector3(0f, 1.95f, 0.95f), Quaternion.Euler(-18f, 0f, 0f), new Vector3(1.85f, 0.68f, 1.15f), out var ar2); _armorPbrMrs.Add(ar2);
                MultiLayerCombatVfx.CreateChildMesh("KingHornL", _headPivot, _curvedTalonMesh, armorMat, new Vector3(-1.05f, 1.85f, 0.25f), Quaternion.Euler(-48f, -52f, -25f), new Vector3(0.85f, 0.85f, 3.85f), out var kh1); _armorPbrMrs.Add(kh1);
                MultiLayerCombatVfx.CreateChildMesh("KingHornR", _headPivot, _curvedTalonMesh, armorMat, new Vector3(1.05f, 1.85f, 0.25f), Quaternion.Euler(-48f, 52f, 25f), new Vector3(0.85f, 0.85f, 3.85f), out var kh2); _armorPbrMrs.Add(kh2);
                MultiLayerCombatVfx.CreateChildMesh("CrownHornL", _headPivot, _curvedTalonMesh, clawMat, new Vector3(-0.52f, 2.25f, 0.55f), Quaternion.Euler(-72f, -18f, 0f), new Vector3(0.52f, 0.52f, 2.45f), out var ch1); _clawGlowMrs.Add(ch1);
                MultiLayerCombatVfx.CreateChildMesh("CrownHornR", _headPivot, _curvedTalonMesh, clawMat, new Vector3(0.52f, 2.25f, 0.55f), Quaternion.Euler(-72f, 18f, 0f), new Vector3(0.52f, 0.52f, 2.45f), out var ch2); _clawGlowMrs.Add(ch2);

                MultiLayerCombatVfx.CreateChildMesh("EyeL", _headPivot, prism, eyeMat, new Vector3(-0.62f, 1.32f, 1.34f), Quaternion.Euler(0f, -16f, -18f), new Vector3(0.68f, 0.24f, 0.18f), out var e1); _eyeGlowMrs.Add(e1);
                MultiLayerCombatVfx.CreateChildMesh("EyeR", _headPivot, prism, eyeMat, new Vector3(0.62f, 1.32f, 1.34f), Quaternion.Euler(0f, 16f, 18f), new Vector3(0.68f, 0.24f, 0.18f), out var e2); _eyeGlowMrs.Add(e2);
                MultiLayerCombatVfx.CreateChildMesh("ThirdEye", _headPivot, core, clawMat, new Vector3(0f, 1.78f, 1.38f), Quaternion.Euler(0f, 0f, 45f), new Vector3(0.28f, 0.28f, 0.14f), out var e3); _clawGlowMrs.Add(e3);

                for (int f = -2; f <= 2; f++)
                {
                    if (f == 0) continue;
                    MultiLayerCombatVfx.CreateChildMesh($"UpperFang_{f}", _headPivot, MultiLayerCombatVfx.TaperedShardMesh, eyeMat, new Vector3(f * 0.32f, 0.58f, 1.35f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.18f, 0.18f, Mathf.Abs(f) == 2 ? 0.65f : 0.44f), out var uf);
                    _eyeGlowMrs.Add(uf);
                }

                for (int m = -2; m <= 2; m++)
                {
                    MultiLayerCombatVfx.CreateChildMesh($"DemonMane_{m}", _headPivot, MultiLayerCombatVfx.DiamondBladeMesh, clawMat, new Vector3(m * 0.45f, 1.45f, -1.25f), Quaternion.Euler(-120f, m * 15f, 0f), new Vector3(0.75f, 2.8f, 0.45f), out var dm);
                    _clawGlowMrs.Add(dm);
                }

                _jawPivot = new GameObject("DemonJawPivot").transform;
                _jawPivot.SetParent(_headPivot, false);
                _jawPivot.localPosition = new Vector3(0f, 0.55f, 0.35f);
                MultiLayerCombatVfx.CreateChildMesh("LowerJaw", _jawPivot, prism, skinMat, new Vector3(0f, -0.22f, 0.68f), Quaternion.identity, new Vector3(1.58f, 0.52f, 1.35f), out var lj); _skinPbrMrs.Add(lj);
                MultiLayerCombatVfx.CreateChildMesh("MawFire", _jawPivot, core, clawMat, new Vector3(0f, 0.08f, 0.55f), Quaternion.identity, new Vector3(0.85f, 0.30f, 0.72f), out var mf); _clawGlowMrs.Add(mf);
                for (int f = -2; f <= 2; f++)
                {
                    if (f == 0) continue;
                    MultiLayerCombatVfx.CreateChildMesh($"LowerFang_{f}", _jawPivot, _curvedTalonMesh, eyeMat, new Vector3(f * 0.34f, 0.05f, 1.25f), Quaternion.Euler(-80f, 0f, 0f), new Vector3(0.20f, 0.20f, Mathf.Abs(f) == 2 ? 0.72f : 0.48f), out var lf);
                    _eyeGlowMrs.Add(lf);
                }

                _leftShoulder = BuildSculptedDemonArm("Left", -1f, out _leftElbow, _leftFingers);
                _rightShoulder = BuildSculptedDemonArm("Right", 1f, out _rightElbow, _rightFingers);
                return demon;
            }

            private Transform BuildSculptedDemonArm(string sideName, float sideSign, out Transform elbowPivot, List<Transform> fingerJoints)
            {
                Mesh prism = MultiLayerCombatVfx.BeveledPrismMesh;
                Mesh limb = MultiLayerCombatVfx.TaperedLimbMesh;
                Material skinMat = MultiLayerCombatVfx.SharedPbrRoughStoneMat;
                Material armorMat = MultiLayerCombatVfx.SharedPbrForgedMetalMat;
                Material clawMat = MultiLayerCombatVfx.SharedWispyAddMat;

                var shoulder = new GameObject($"DemonShoulder_{sideName}").transform;
                shoulder.SetParent(_torsoPivot, false);
                shoulder.localPosition = new Vector3(sideSign * 3.35f, 5.15f, 0.35f);

                MultiLayerCombatVfx.CreateChildMesh("Pauldron", shoulder, prism, armorMat, new Vector3(sideSign * 0.55f, 0.35f, 0f), Quaternion.identity, new Vector3(2.35f, 1.95f, 2.35f), out var a1); _armorPbrMrs.Add(a1);
                MultiLayerCombatVfx.CreateChildMesh("ShoulderSpike1", shoulder, _curvedTalonMesh, clawMat, new Vector3(sideSign * 1.15f, 0.95f, 0f), Quaternion.Euler(-55f, sideSign * 85f, 0f), new Vector3(0.58f, 0.58f, 2.25f), out var c1); _clawGlowMrs.Add(c1);
                MultiLayerCombatVfx.CreateChildMesh("ShoulderSpike2", shoulder, _curvedTalonMesh, armorMat, new Vector3(sideSign * 0.85f, 1.25f, -0.45f), Quaternion.Euler(-68f, sideSign * 115f, 0f), new Vector3(0.46f, 0.46f, 1.85f), out var a2); _armorPbrMrs.Add(a2);
                MultiLayerCombatVfx.CreateChildMesh("UpperArm", shoulder, limb, skinMat, new Vector3(sideSign * 0.35f, -0.35f, 1.85f), Quaternion.Euler(82f, sideSign * 8f, 0f), new Vector3(0.92f, 2.15f, 0.92f), out var s1); _skinPbrMrs.Add(s1);

                elbowPivot = new GameObject($"DemonElbow_{sideName}").transform;
                elbowPivot.SetParent(shoulder, false);
                elbowPivot.localPosition = new Vector3(sideSign * 0.55f, -0.65f, 3.65f);

                MultiLayerCombatVfx.CreateChildMesh("ElbowJoint", elbowPivot, prism, armorMat, Vector3.zero, Quaternion.identity, Vector3.one * 1.85f, out var a3); _armorPbrMrs.Add(a3);
                MultiLayerCombatVfx.CreateChildMesh("ElbowSpur", elbowPivot, _curvedTalonMesh, clawMat, new Vector3(sideSign * 0.65f, 0f, -0.55f), Quaternion.Euler(-25f, sideSign * 145f, 0f), new Vector3(0.55f, 0.55f, 2.15f), out var c2); _clawGlowMrs.Add(c2);
                MultiLayerCombatVfx.CreateChildMesh("Forearm", elbowPivot, limb, skinMat, new Vector3(0f, -0.15f, 1.85f), Quaternion.Euler(86f, 0f, 0f), new Vector3(0.84f, 2.05f, 0.88f), out var s2); _skinPbrMrs.Add(s2);
                MultiLayerCombatVfx.CreateChildMesh("WristShackle", elbowPivot, prism, armorMat, new Vector3(0f, -0.22f, 3.25f), Quaternion.identity, new Vector3(2.05f, 2.45f, 0.78f), out var a4); _armorPbrMrs.Add(a4);

                var hand = new GameObject($"DemonHand_{sideName}").transform;
                hand.SetParent(elbowPivot, false);
                hand.localPosition = new Vector3(0f, -0.25f, 3.65f);
                hand.localRotation = Quaternion.Euler(90f, 0f, 0f);

                float inward = -sideSign;
                MultiLayerCombatVfx.CreateChildMesh("Palm", hand, prism, skinMat, new Vector3(0f, 1.55f, 0f), Quaternion.identity, new Vector3(1.25f, 2.95f, 3.65f), out var s3); _skinPbrMrs.Add(s3);
                MultiLayerCombatVfx.CreateChildMesh("BackArmor", hand, prism, armorMat, new Vector3(sideSign * 0.52f, 1.60f, 0f), Quaternion.identity, new Vector3(0.48f, 2.35f, 3.05f), out var a5); _armorPbrMrs.Add(a5);

                float[] zOffsets = { -1.32f, -0.44f, 0.44f, 1.32f };
                float[] lengths = { 2.35f, 2.85f, 2.75f, 2.15f };
                for (int i = 0; i < 4; i++)
                {
                    var fingerBase = new GameObject($"Finger_{i}").transform;
                    fingerBase.SetParent(hand, false);
                    fingerBase.localPosition = new Vector3(0f, 2.95f, zOffsets[i]);
                    fingerBase.localRotation = Quaternion.Euler(0f, 0f, inward * -22f);
                    fingerJoints.Add(fingerBase);

                    float seg1 = lengths[i] * 0.55f;
                    float seg2 = lengths[i] * 0.48f;
                    MultiLayerCombatVfx.CreateChildMesh("Seg1", fingerBase, limb, skinMat, new Vector3(0f, seg1 * 0.5f, 0f), Quaternion.identity, new Vector3(0.32f, seg1 * 0.55f, 0.32f), out var fs1); _skinPbrMrs.Add(fs1);
                    MultiLayerCombatVfx.CreateChildMesh("Knuckle", fingerBase, prism, armorMat, new Vector3(0f, seg1, 0f), Quaternion.identity, Vector3.one * 0.68f, out var fk); _armorPbrMrs.Add(fk);

                    var tipPivot = new GameObject("TipPivot").transform;
                    tipPivot.SetParent(fingerBase, false);
                    tipPivot.localPosition = new Vector3(0f, seg1, 0f);
                    tipPivot.localRotation = Quaternion.Euler(0f, 0f, inward * -32f);
                    fingerJoints.Add(tipPivot);

                    MultiLayerCombatVfx.CreateChildMesh("Seg2", tipPivot, limb, skinMat, new Vector3(0f, seg2 * 0.5f, 0f), Quaternion.identity, new Vector3(0.26f, seg2 * 0.55f, 0.26f), out var fs2); _skinPbrMrs.Add(fs2);
                    MultiLayerCombatVfx.CreateChildMesh("Claw", tipPivot, _curvedTalonMesh, clawMat, new Vector3(0f, seg2, 0f), Quaternion.Euler(-90f, sideSign * 90f, 0f), new Vector3(0.42f, 0.46f, 1.85f), out var fc); _clawGlowMrs.Add(fc);
                }

                var thumb = new GameObject("Thumb").transform;
                thumb.SetParent(hand, false);
                thumb.localPosition = new Vector3(inward * 0.35f, 1.35f, -1.95f);
                thumb.localRotation = Quaternion.Euler(-38f, 0f, inward * -32f);
                MultiLayerCombatVfx.CreateChildMesh("ThumbSeg", thumb, limb, skinMat, new Vector3(0f, 0.95f, 0f), Quaternion.identity, new Vector3(0.34f, 0.95f, 0.34f), out var ts); _skinPbrMrs.Add(ts);
                MultiLayerCombatVfx.CreateChildMesh("ThumbClaw", thumb, _curvedTalonMesh, clawMat, new Vector3(0f, 1.85f, 0f), Quaternion.Euler(-90f, sideSign * 90f, 0f), new Vector3(0.45f, 0.48f, 1.65f), out var tc); _clawGlowMrs.Add(tc);

                return shoulder;
            }
        }

        #endregion
    }
}
