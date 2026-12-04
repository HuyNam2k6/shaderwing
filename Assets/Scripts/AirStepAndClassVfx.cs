using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Shaderwing.Procedural;

namespace Shaderwing
{
    /// <summary>
    /// Quản lý VFX Chiến Đấu &amp; Di Chuyển tối ưu Mobile/PC URP (100% Object Pooling + Zero-GC + Chống Đồ Họa Nhựa):
    /// - Không Bộ 5 lần kiểu Sanji (bậc 1 bụi đá nảy, bậc 2-3 sóng khí nén sắc nét, bậc 4-5 bung mây đa diện &amp; 3 tầng sóng Geppo).
    /// - Tam Liên Long Hỏa &amp; Cầu Lửa Truy Kích của Hệ Long Tộc (lõi tinh thể + vỏ nham thạch PBR xoay ngược + tàn lửa kéo đuôi).
    /// - Combo [J+K] Long Tức Quét Ngang (Đầu Rồng PBR + 3 tầng luồng plasma/hoàng kim/chu sa + tia lửa xoắn ốc).
    /// - Tam Liên Tu La Quyền, Combo [J+K] Tu La Bộc Phá (dư ảnh võ thần điêu khắc + gai đá nham thạch PBR) &amp; Sóng Thức Tỉnh Susanoo.
    /// </summary>
    public class AirStepAndClassVfx : MonoBehaviour
    {
        private const string PoolKeyGroundJump = "ASV_GroundJump";
        private const string PoolKeyLightAirStep = "ASV_LightAirStep";
        private const string PoolKeySanjiGeppo = "ASV_SanjiGeppo";
        private const string PoolKeyDragonFireball = "ASV_DragonFireballProj";
        private const string PoolKeyFireballBurst = "ASV_DragonFireballBurst";
        private const string PoolKeyDragonBeam = "ASV_DragonBreathBeam";
        private const string PoolKeyAsuraPunch = "ASV_AsuraPunchArc";
        private const string PoolKeyAsuraQuake = "ASV_AsuraGroundQuake";
        private const string PoolKeyAsuraBurstDash = "ASV_AsuraBurstDash";
        private const string PoolKeySusanooWave = "ASV_SusanooWave";

        private const int MaxActiveVfxLights = 3;
        private const int MaxActiveGeppoBursts = 12;
        private const int MaxActiveDragonBeams = 6;
        private const int MaxActiveFireballs = 24;

        private static Mesh _beamConeMesh;
        private static Mesh _asuraSilhouetteMesh;
        private static Mesh _dragonUpperCrimsonMesh;
        private static Mesh _dragonUpperGoldMesh;
        private static Mesh _dragonUpperBrightMesh;
        private static Mesh _dragonLowerJawMesh;
        private static Mesh _dragonLowerFangsMesh;

        private static Material _dragonHeadCrimsonLitMat;
        private static Material _dragonHeadGoldLitMat;
        private static Material _dragonHeadJawLitMat;
        private static Material _dragonHeadBrightLitMat;

        private static int _activeVfxLights;
        private static int _activeGeppoBursts;
        private static int _activeDragonBeams;
        private static int _activeFireballs;

        private static readonly Func<GameObject> _groundJumpFactory = () => BuildPooledRigObject("ASV_GroundJumpRig", RigKind.GroundJump);
        private static readonly Func<GameObject> _lightAirStepFactory = () => BuildPooledRigObject("ASV_LightAirStepRig", RigKind.LightAirStep);
        private static readonly Func<GameObject> _sanjiGeppoFactory = () => BuildPooledRigObject("ASV_SanjiGeppoRig", RigKind.SanjiGeppo);
        private static readonly Func<GameObject> _dragonFireballFactory = () => BuildPooledRigObject("ASV_DragonFireballProjRig", RigKind.DragonFireballProj);
        private static readonly Func<GameObject> _fireballBurstFactory = () => BuildPooledRigObject("ASV_DragonFireballBurstRig", RigKind.FireballBurst);
        private static readonly Func<GameObject> _dragonBeamFactory = () => BuildPooledRigObject("ASV_DragonBreathBeamRig", RigKind.DragonBeam);
        private static readonly Func<GameObject> _asuraPunchFactory = () => BuildPooledRigObject("ASV_AsuraPunchArcRig", RigKind.AsuraPunch);
        private static readonly Func<GameObject> _asuraQuakeFactory = () => BuildPooledRigObject("ASV_AsuraGroundQuakeRig", RigKind.AsuraQuake);
        private static readonly Func<GameObject> _asuraBurstDashFactory = () => BuildPooledRigObject("ASV_AsuraBurstDashRig", RigKind.AsuraBurstDash);
        private static readonly Func<GameObject> _susanooWaveFactory = () => BuildPooledRigObject("ASV_SusanooWaveRig", RigKind.SusanooWave);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticVfxState()
        {
            _beamConeMesh = null;
            _asuraSilhouetteMesh = null;
            _dragonUpperCrimsonMesh = null;
            _dragonUpperGoldMesh = null;
            _dragonUpperBrightMesh = null;
            _dragonLowerJawMesh = null;
            _dragonLowerFangsMesh = null;

            _dragonHeadCrimsonLitMat = null;
            _dragonHeadGoldLitMat = null;
            _dragonHeadJawLitMat = null;
            _dragonHeadBrightLitMat = null;

            _activeVfxLights = 0;
            _activeGeppoBursts = 0;
            _activeDragonBeams = 0;
            _activeFireballs = 0;
        }

        private readonly List<PooledClassVfxRig> _activeRigs = new List<PooledClassVfxRig>(32);
        private PlayerStats _stats;

        // Mũi tên ngắm 3D dưới chân nhân vật (tái sử dụng trọn đời nhân vật, 0 GC mỗi frame)
        private GameObject _aimIndicatorRoot;
        private Transform _aimDirPivot;
        private Transform _aimShaftCoreTr, _aimShaftGlowTr, _aimHeadLTr, _aimHeadRTr, _aimTipRingTr, _aimTipOctaTr;
        private MeshRenderer _aimBaseRingMr, _aimShaftCoreMr, _aimShaftGlowMr, _aimHeadLMr, _aimHeadRMr, _aimTipRingMr, _aimTipOctaMr;
        private MaterialPropertyBlock _aimMpb;

        internal PlayerStats EnsureStats()
        {
            if (_stats == null) _stats = GetComponent<PlayerStats>();
            return _stats;
        }

        private void Update()
        {
            int count = _activeRigs.Count;
            if (count == 0) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            for (int i = count - 1; i >= 0; i--)
            {
                PooledClassVfxRig rig = _activeRigs[i];
                if (rig == null || !rig.gameObject.activeInHierarchy)
                {
                    RemoveRigAt(i);
                    continue;
                }

                if (!rig.Tick(dt))
                {
                    RemoveRigAt(i);
                    if (PoolManager.HasInstance)
                        PoolManager.Instance.Despawn(rig.PoolKey, rig.gameObject);
                    else
                        rig.gameObject.SetActive(false);
                }
            }
        }

        private void RemoveRigAt(int idx)
        {
            int last = _activeRigs.Count - 1;
            _activeRigs[idx] = _activeRigs[last];
            _activeRigs.RemoveAt(last);
        }

        private void OnDisable()
        {
            DespawnAllActiveRigs();
            if (_aimIndicatorRoot != null && _aimIndicatorRoot.activeSelf)
                _aimIndicatorRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            DespawnAllActiveRigs();
            if (_aimIndicatorRoot != null)
            {
                Destroy(_aimIndicatorRoot);
                _aimIndicatorRoot = null;
                _aimDirPivot = null;
            }
        }

        private void DespawnAllActiveRigs()
        {
            for (int i = _activeRigs.Count - 1; i >= 0; i--)
            {
                PooledClassVfxRig rig = _activeRigs[i];
                if (rig != null)
                {
                    rig.ReleaseCounters();
                    if (PoolManager.HasInstance)
                        PoolManager.Instance.Despawn(rig.PoolKey, rig.gameObject);
                    else if (rig.gameObject != null)
                        rig.gameObject.SetActive(false);
                }
            }
            _activeRigs.Clear();
        }

        private PooledClassVfxRig SpawnRig(string poolKey, Vector3 pos, Quaternion rot, Func<GameObject> factory)
        {
            EnsureSharedAssets();
            if (PoolManager.Instance == null) return null;

            GameObject go = PoolManager.Instance.Spawn(poolKey, pos, rot, factory);
            if (go == null || !go.TryGetComponent(out PooledClassVfxRig rig)) return null;

            rig.Owner = this;
            rig.PoolKey = poolKey;
            _activeRigs.Add(rig);
            return rig;
        }

        #region Không Bộ 5 Lần (Sanji Sky Walk / Geppo)

        /// <summary>
        /// Phát hiệu ứng nhảy theo bậc 1..5 (100% Pooled, Zero-GC, không dùng khối cầu trơn):
        /// - Bậc 1: sóng đất + bụi đá đa diện + mảnh sỏi nảy có trọng lực.
        /// - Bậc 2-3: chớp nén chân + vòng sóng khí vát cạnh + bụi khí &amp; tia gió bắn chéo xuống.
        /// - Bậc 4-5: lõi tinh thể nén khí + 3 tầng sóng Geppo + mây bụi đa diện cuộn xoáy &amp; kim gió sắc nét.
        /// </summary>
        public void SpawnJumpVfx(Vector3 footPos, Vector3 moveDir, int jumpIndex)
        {
            EnsureSharedAssets();
            Vector3 flatMove = new Vector3(moveDir.x, 0f, moveDir.z);
            if (flatMove.sqrMagnitude < 0.001f) flatMove = Vector3.forward;
            else flatMove.Normalize();

            if (jumpIndex <= 1)
            {
                var rig = SpawnRig(PoolKeyGroundJump, footPos + Vector3.up * 0.06f, Quaternion.identity, _groundJumpFactory);
                rig?.InitGroundJump();
                return;
            }

            if (jumpIndex <= 3)
            {
                if (_activeGeppoBursts >= MaxActiveGeppoBursts) return;
                Quaternion tiltRot = Quaternion.LookRotation(flatMove, Vector3.up) * Quaternion.Euler(-7f, 0f, 0f);
                var rig = SpawnRig(PoolKeyLightAirStep, footPos + Vector3.up * 0.05f, tiltRot, _lightAirStepFactory);
                rig?.InitLightAirStep();
                return;
            }

            if (_activeGeppoBursts >= MaxActiveGeppoBursts) return;
            Quaternion geppoRot = Quaternion.LookRotation(flatMove, Vector3.up) * Quaternion.Euler(-10f, 0f, 0f);
            var maxRig = SpawnRig(PoolKeySanjiGeppo, footPos + Vector3.up * 0.06f, geppoRot, _sanjiGeppoFactory);
            maxRig?.InitSanjiGeppo(jumpIndex >= 5);
        }

        #endregion

        #region Hệ Long Tộc: Cầu Lửa AoE, Truy Kích & Long Tức Quét Ngang

        public void LaunchDragonFireball(
            Vector3 startPos,
            Vector3 dir,
            float speed,
            float maxRange,
            float radius,
            float damage,
            float burnDuration,
            float burnDps,
            float scale,
            ProceduralEnemy homingTarget = null,
            HashSet<ProceduralEnemy> sharedVolleyHits = null,
            float repeatHitDamage = 0f,
            Action<float, float> shakeCallback = null)
        {
            EnsureSharedAssets();
            Vector3 normalizedDir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward;
            var rig = SpawnRig(PoolKeyDragonFireball, startPos, Quaternion.LookRotation(normalizedDir), _dragonFireballFactory);
            rig?.InitDragonFireballProj(
                normalizedDir, speed, maxRange, radius, damage, burnDuration, burnDps,
                scale, homingTarget, sharedVolleyHits, repeatHitDamage, shakeCallback);
        }

        internal void DetonateFireballInternal(
            Vector3 explodePos,
            float radius,
            float damage,
            float burnDuration,
            float burnDps,
            float scale,
            HashSet<ProceduralEnemy> sharedVolleyHits,
            float repeatHitDamage,
            Action<float, float> shakeCallback)
        {
            var enemies = ProceduralEnemy.ActiveEnemies;
            int hitCount = 0;
            float atkMult = EnsureStats() != null ? _stats.BasicAttackMultiplier : 1f;

            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;

                Vector3 diff = e.transform.position - explodePos;
                if (Mathf.Abs(diff.y) > (e.IsBoss ? 8.5f : 4.5f)) continue;
                diff.y = 0f;

                float effR = radius + (e.IsBoss ? e.HitRadius : 0f);
                if (diff.sqrMagnitude <= effR * effR)
                {
                    float dealt = damage;
                    if (sharedVolleyHits != null)
                    {
                        if (sharedVolleyHits.Contains(e))
                            dealt = repeatHitDamage;
                        else
                            sharedVolleyHits.Add(e);
                    }

                    if (dealt > 0f)
                    {
                        e.TakeDamage(dealt * atkMult);
                        hitCount++;
                    }
                    if (!e.IsDead && burnDuration > 0f && burnDps > 0f)
                        e.ApplyBurn(burnDuration, burnDps * atkMult);
                }
            }

            if (hitCount > 0 && shakeCallback != null)
                shakeCallback.Invoke(0.06f, Mathf.Min(0.14f, 0.05f * scale));

            var burstRig = SpawnRig(PoolKeyFireballBurst, explodePos, Quaternion.identity, _fireballBurstFactory);
            burstRig?.InitFireballBurst(radius, scale);
        }

        /// <summary>
        /// Combo [J+K] Long Tộc: Long Tức Quét Ngang — Đầu Rồng PBR + luồng lửa rồng 3 tầng 24m + 3 nhịp sát thương + Thiêu đốt 4.5s.
        /// </summary>
        public void LaunchDragonBreathBeam(Transform caster, Vector3 fallbackOrigin, Vector3 dir, Action<float, float> shakeCallback)
        {
            EnsureSharedAssets();
            if (_activeDragonBeams >= MaxActiveDragonBeams) return;

            Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = Vector3.forward;
            else flatDir.Normalize();

            Vector3 startOrigin = (caster != null) ? caster.position + flatDir * 1.3f + Vector3.up * 1.35f : fallbackOrigin;
            Quaternion beamRot = Quaternion.LookRotation(flatDir, Vector3.up);

            var rig = SpawnRig(PoolKeyDragonBeam, startOrigin, beamRot, _dragonBeamFactory);
            rig?.InitDragonBreathBeam(caster, flatDir, shakeCallback);
        }

        internal void ApplyDragonBreathTickDamage(Vector3 beamOrigin, Vector3 flatDir, float beamLen, float halfWidth, float dmg)
        {
            float breathMult = EnsureStats() != null ? _stats.HiddenSkillDamageMultiplier : 1f;
            float scaledDmg = dmg * breathMult;
            float scaledBurn = 16f * breathMult;
            var enemies = ProceduralEnemy.ActiveEnemies;

            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;

                Vector3 diff = e.transform.position - beamOrigin;
                if (Mathf.Abs(diff.y) > (e.IsBoss ? 8.5f : 3.8f)) continue;

                diff.y = 0f;
                float proj = Vector3.Dot(diff, flatDir);
                float bossPad = e.IsBoss ? e.HitRadius : 0f;
                if (proj < -0.8f - bossPad || proj > beamLen + 0.2f + bossPad) continue;

                Vector3 perp = diff - flatDir * proj;
                float effHW = halfWidth + bossPad;
                if (perp.sqrMagnitude <= effHW * effHW)
                {
                    e.TakeDamage(scaledDmg);
                    if (!e.IsDead)
                        e.ApplyBurn(4.5f, scaledBurn);
                }
            }
        }

        #endregion

        #region Hệ Tu La: Tam Liên Quyền & Combo [J+K] Bộc Phá

        public void SpawnAsuraPunchVfx(Vector3 origin, Quaternion rot, int step)
        {
            EnsureSharedAssets();
            if (step == 3)
            {
                var quakeRig = SpawnRig(PoolKeyAsuraQuake, origin + Vector3.up * 0.08f, rot, _asuraQuakeFactory);
                quakeRig?.InitAsuraGroundQuake();
            }
            else
            {
                float roll = (step == 1) ? -22f : 22f;
                var arcRig = SpawnRig(PoolKeyAsuraPunch, origin, rot * Quaternion.Euler(0f, 0f, roll), _asuraPunchFactory);
                arcRig?.InitAsuraPunchArc();
            }
        }

        /// <summary>
        /// VFX Combo [J+K] Tu La Bộc Phá: 3 dư ảnh võ thần điêu khắc dọc đường lướt + 2 vòng địa chấn + 8 cột gai đá nham thạch PBR + tia lửa.
        /// </summary>
        public void SpawnAsuraBurstDashVfx(Vector3 dashStart, Vector3 dashEnd, Vector3 slamCenter, float slamRadius, Action<float, float> shakeCallback)
        {
            EnsureSharedAssets();
            var rig = SpawnRig(PoolKeyAsuraBurstDash, Vector3.zero, Quaternion.identity, _asuraBurstDashFactory);
            rig?.InitAsuraBurstDash(dashStart, dashEnd, slamCenter, slamRadius, shakeCallback);
        }

        #endregion

        #region Mũi Tên Chỉ Hướng 3D (Joystick Ngắm) & Sóng Thức Tỉnh Susanoo

        /// <summary>
        /// Hiển thị mũi tên chỉ hướng 3D vát cạnh sắc nét dưới chân nhân vật khi kéo Joystick chiêu thức (0 GC mỗi frame).
        /// </summary>
        public void UpdateAimIndicator(bool visible, Vector3 playerPos, Vector3 worldDir, Color primaryCol, float length = 6.5f)
        {
            if (!visible)
            {
                if (_aimIndicatorRoot != null && _aimIndicatorRoot.activeSelf)
                    _aimIndicatorRoot.SetActive(false);
                return;
            }

            EnsureSharedAssets();
            if (_aimIndicatorRoot == null)
            {
                _aimIndicatorRoot = new GameObject("SkillAimIndicator3D");

                MultiLayerCombatVfx.CreateChildMesh("AimFootRing", _aimIndicatorRoot.transform,
                    MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                    Vector3.zero, Quaternion.identity, new Vector3(1.38f, 0.32f, 1.38f), out _aimBaseRingMr);

                var pivotGo = new GameObject("AimDirPivot");
                pivotGo.transform.SetParent(_aimIndicatorRoot.transform, false);
                _aimDirPivot = pivotGo.transform;

                _aimShaftGlowTr = MultiLayerCombatVfx.CreateChildMesh("AimShaftGlow", _aimDirPivot,
                    MultiLayerCombatVfx.DiamondBladeMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                    new Vector3(0f, 0.02f, 0.72f), Quaternion.Euler(90f, 0f, 0f),
                    new Vector3(0.56f, 5.4f, 0.06f), out _aimShaftGlowMr);

                _aimShaftCoreTr = MultiLayerCombatVfx.CreateChildMesh("AimShaftCore", _aimDirPivot,
                    MultiLayerCombatVfx.DiamondBladeMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                    new Vector3(0f, 0.03f, 0.72f), Quaternion.Euler(90f, 0f, 0f),
                    new Vector3(0.22f, 5.4f, 0.05f), out _aimShaftCoreMr);

                _aimHeadLTr = MultiLayerCombatVfx.CreateChildMesh("AimHeadL", _aimDirPivot,
                    MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                    new Vector3(-0.36f, 0.035f, 6.08f), Quaternion.Euler(0f, 38f, 0f),
                    new Vector3(0.22f, 0.06f, 1.25f), out _aimHeadLMr);

                _aimHeadRTr = MultiLayerCombatVfx.CreateChildMesh("AimHeadR", _aimDirPivot,
                    MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                    new Vector3(0.36f, 0.035f, 6.08f), Quaternion.Euler(0f, -38f, 0f),
                    new Vector3(0.22f, 0.06f, 1.25f), out _aimHeadRMr);

                _aimTipRingTr = MultiLayerCombatVfx.CreateChildMesh("AimTipRing", _aimDirPivot,
                    MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                    new Vector3(0f, 0.025f, 6.5f), Quaternion.identity,
                    new Vector3(0.62f, 0.32f, 0.62f), out _aimTipRingMr);

                _aimTipOctaTr = MultiLayerCombatVfx.CreateChildMesh("AimTipOcta", _aimDirPivot,
                    MultiLayerCombatVfx.OctagramSealMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                    new Vector3(0f, 0.03f, 6.5f), Quaternion.identity,
                    Vector3.one * 0.52f, out _aimTipOctaMr);
            }

            if (!_aimIndicatorRoot.activeSelf)
                _aimIndicatorRoot.SetActive(true);

            Vector3 flatDir = new Vector3(worldDir.x, 0f, worldDir.z);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = Vector3.forward;
            else flatDir.Normalize();

            _aimIndicatorRoot.transform.position = playerPos + Vector3.up * 0.14f;
            if (_aimDirPivot != null)
                _aimDirPivot.rotation = Quaternion.LookRotation(flatDir, Vector3.up);

            float clampedLen = Mathf.Max(2.2f, length);
            float shaftLen = Mathf.Max(0.8f, clampedLen - 0.82f);
            if (_aimShaftGlowTr != null)
            {
                _aimShaftGlowTr.localPosition = new Vector3(0f, 0.02f, clampedLen - 0.1f);
                _aimShaftGlowTr.localScale = new Vector3(0.58f, shaftLen, 0.06f);
            }
            if (_aimShaftCoreTr != null)
            {
                _aimShaftCoreTr.localPosition = new Vector3(0f, 0.03f, clampedLen - 0.1f);
                _aimShaftCoreTr.localScale = new Vector3(0.22f, shaftLen, 0.05f);
            }
            if (_aimHeadLTr != null) _aimHeadLTr.localPosition = new Vector3(-0.36f, 0.035f, clampedLen - 0.42f);
            if (_aimHeadRTr != null) _aimHeadRTr.localPosition = new Vector3(0.36f, 0.035f, clampedLen - 0.42f);
            if (_aimTipRingTr != null) _aimTipRingTr.localPosition = new Vector3(0f, 0.025f, clampedLen);
            if (_aimTipOctaTr != null)
            {
                _aimTipOctaTr.localPosition = new Vector3(0f, 0.03f, clampedLen);
                _aimTipOctaTr.Rotate(0f, 95f * Time.deltaTime, 0f, Space.Self);
            }

            _aimMpb ??= new MaterialPropertyBlock();
            float pulse = 0.80f + 0.20f * Mathf.Sin(Time.time * 10f);
            Color glowCol = MultiLayerCombatVfx.ClampControlledHdr(primaryCol, 1.12f * pulse, 0.56f * pulse, 1.42f);
            Color brightCol = MultiLayerCombatVfx.ClampControlledHdr(
                Color.Lerp(primaryCol, Color.white, 0.28f), 1.32f * pulse, 0.92f * pulse, 1.55f);

            MultiLayerCombatVfx.ApplyUnlitBlock(_aimBaseRingMr, _aimMpb, brightCol);
            MultiLayerCombatVfx.ApplyUnlitBlock(_aimShaftGlowMr, _aimMpb, glowCol);
            MultiLayerCombatVfx.ApplyUnlitBlock(_aimShaftCoreMr, _aimMpb, brightCol);
            MultiLayerCombatVfx.ApplyUnlitBlock(_aimHeadLMr, _aimMpb, brightCol);
            MultiLayerCombatVfx.ApplyUnlitBlock(_aimHeadRMr, _aimMpb, brightCol);
            MultiLayerCombatVfx.ApplyUnlitBlock(_aimTipRingMr, _aimMpb, brightCol);
            MultiLayerCombatVfx.ApplyUnlitBlock(_aimTipOctaMr, _aimMpb, glowCol);
        }

        /// <summary>
        /// Sóng thức tỉnh định hướng khi Hệ Tu La bật Chiêu cuối [L] (Susanoo).
        /// </summary>
        public void SpawnSusanooAwakeningWave(Vector3 origin, Vector3 dir, Action<float, float> shakeCallback)
        {
            EnsureSharedAssets();
            Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = Vector3.forward;
            else flatDir.Normalize();

            var rig = SpawnRig(PoolKeySusanooWave, origin + Vector3.up * 0.12f, Quaternion.identity, _susanooWaveFactory);
            rig?.InitSusanooWave(origin, flatDir, shakeCallback);
        }

        #endregion

        #region Pooled Rig Component (Zero-GC Update State Machine)

        private enum RigKind
        {
            GroundJump,
            LightAirStep,
            SanjiGeppo,
            DragonFireballProj,
            FireballBurst,
            DragonBeam,
            AsuraPunch,
            AsuraQuake,
            AsuraBurstDash,
            SusanooWave
        }

        private static GameObject BuildPooledRigObject(string name, RigKind kind)
        {
            EnsureSharedAssets();
            var go = new GameObject(name);
            var rig = go.AddComponent<PooledClassVfxRig>();
            rig.BuildForKind(kind);
            go.AddComponent<PooledVfxInstance>();
            return go;
        }

        private sealed class PooledClassVfxRig : MonoBehaviour, IPoolable
        {
            public AirStepAndClassVfx Owner;
            public string PoolKey;
            private RigKind _kind;
            private MaterialPropertyBlock _mpb;

            private float _t;
            private float _dur;
            private bool _countedGeppo;
            private bool _countedFireball;
            private bool _countedBeam;
            private bool _countedLight;

            // Node tham chiếu dùng chung giữa các RigKind (cấp phát đúng 1 lần khi tạo bucket pool)
            private Transform _nodeA, _nodeB, _nodeC, _nodeD, _nodeE, _nodeF, _nodeG;
            private MeshRenderer _mrA, _mrB, _mrC, _mrD, _mrE, _mrF;
            private Light _vfxLight;

            private Transform[] _group1Tr;
            private MeshRenderer[] _group1Mr;
            private Vector3[] _group1Vel;
            private Vector3[] _group1Aux;
            private Color[] _group1Col;
            private float[] _group1StartS;
            private float[] _group1EndS;

            private Transform[] _group2Tr;
            private MeshRenderer[] _group2Mr;
            private Vector3[] _group2Vel;
            private float[] _group2AuxF;

            // Dữ liệu chuyên biệt cho Cầu lửa / Long Tức / Tu La Bộc Phá / Susanoo
            private bool _isFifthMax;
            private Vector3 _dirVec;
            private Vector3 _originVec;
            private float _speed;
            private float _maxRange;
            private float _traveled;
            private float _radius;
            private float _damage;
            private float _burnDur;
            private float _burnDps;
            private float _scale;
            private float _repeatHitDmg;
            private int _tickStage;
            private ProceduralEnemy _homingTarget;
            private HashSet<ProceduralEnemy> _sharedHits;
            private HashSet<ProceduralEnemy> _localHitSet;
            private Action<float, float> _shakeCallback;

            public void BuildForKind(RigKind kind)
            {
                _kind = kind;
                _mpb = new MaterialPropertyBlock();

                switch (kind)
                {
                    case RigKind.GroundJump:
                        _nodeA = MultiLayerCombatVfx.CreateChildMesh("GroundRipple", transform,
                            MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one * 0.3f, out _mrA);
                        AllocGroup1(6, "EarthDust", MultiLayerCombatVfx.CraggySmokeMesh, MultiLayerCombatVfx.SharedSoftSmokeAlphaMat);
                        AllocGroup2(5, "PebbleShard", MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedPbrRoughStoneMat);
                        break;

                    case RigKind.LightAirStep:
                        _nodeA = MultiLayerCombatVfx.CreateChildMesh("AirRing", transform,
                            MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one * 0.35f, out _mrA);
                        _nodeB = MultiLayerCombatVfx.CreateChildMesh("FootStarFlash", transform,
                            MultiLayerCombatVfx.StarFlareMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one * 0.45f, out _mrB);
                        AllocGroup1(6, "AirPuff", MultiLayerCombatVfx.CraggySmokeMesh, MultiLayerCombatVfx.SharedSoftSmokeAlphaMat);
                        AllocGroup2(5, "WindNeedle", MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat);
                        break;

                    case RigKind.SanjiGeppo:
                        _nodeA = MultiLayerCombatVfx.CreateChildMesh("CompressionCrystal", transform,
                            MultiLayerCombatVfx.FacetedCoreMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                            Vector3.zero, Quaternion.identity, new Vector3(0.4f, 0.2f, 0.4f), out _mrA);
                        _nodeB = MultiLayerCombatVfx.CreateChildMesh("InnerSonicRing", transform,
                            MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one, out _mrB);
                        _nodeC = MultiLayerCombatVfx.CreateChildMesh("OuterSonicRing", transform,
                            MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one, out _mrC);
                        _nodeD = MultiLayerCombatVfx.CreateChildMesh("LowerSonicRing", transform,
                            MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedSoftSmokeAlphaMat,
                            new Vector3(0f, -0.22f, 0f), Quaternion.identity, Vector3.one, out _mrD);
                        AllocGroup1(14, "GeppoCumulus", MultiLayerCombatVfx.CraggySmokeMesh, MultiLayerCombatVfx.SharedSoftSmokeAlphaMat);
                        AllocGroup2(8, "GeppoWindBlade", MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat);
                        break;

                    case RigKind.DragonFireballProj:
                        _nodeA = MultiLayerCombatVfx.CreateChildMesh("FireCrystalCore", transform,
                            MultiLayerCombatVfx.FacetedCoreMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one * 0.55f, out _mrA);
                        _nodeB = MultiLayerCombatVfx.CreateChildMesh("FireMagmaCage", transform,
                            MultiLayerCombatVfx.CraggyMeteorMesh, MultiLayerCombatVfx.SharedPbrRoughStoneMat,
                            Vector3.zero, Quaternion.identity, Vector3.one * 0.78f, out _mrB);
                        _nodeC = MultiLayerCombatVfx.CreateChildMesh("FireCoronaRing", transform,
                            MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                            Vector3.zero, Quaternion.Euler(78f, 0f, 0f), new Vector3(1.12f, 0.6f, 1.12f), out _mrC);
                        _nodeD = MultiLayerCombatVfx.CreateChildMesh("FireHelixTail", transform,
                            MultiLayerCombatVfx.HelixRibbonMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                            new Vector3(0f, 0f, -0.16f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0.65f, 2.1f, 0.65f), out _mrD);
                        AllocGroup2(6, "ProjEmber", MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat);
                        break;

                    case RigKind.FireballBurst:
                        _nodeA = MultiLayerCombatVfx.CreateChildMesh("BurstDarkContrast", transform,
                            MultiLayerCombatVfx.FacetedCoreMesh, MultiLayerCombatVfx.SharedDarkContrastAlphaMat,
                            Vector3.zero, Quaternion.identity, Vector3.one * 0.45f, out _mrA);
                        _nodeB = MultiLayerCombatVfx.CreateChildMesh("BurstPlasmaCrystal", transform,
                            MultiLayerCombatVfx.FacetedCoreMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one * 0.35f, out _mrB);
                        _nodeC = MultiLayerCombatVfx.CreateChildMesh("BurstStarFlare", transform,
                            MultiLayerCombatVfx.StarFlareMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one * 0.65f, out _mrC);
                        _nodeD = MultiLayerCombatVfx.CreateChildMesh("BurstRingCrimson", transform,
                            MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one * 0.5f, out _mrD);
                        _nodeE = MultiLayerCombatVfx.CreateChildMesh("BurstRingCrossA", transform,
                            MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedDarkContrastAlphaMat,
                            Vector3.zero, Quaternion.Euler(48f, 25f, -32f), Vector3.one * 0.45f, out _mrE);
                        _nodeF = MultiLayerCombatVfx.CreateChildMesh("BurstRingGold", transform,
                            MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                            Vector3.zero, Quaternion.Euler(-42f, -30f, 38f), Vector3.one * 0.40f, out _mrF);
                        AllocGroup1(5, "BurstAshSmoke", MultiLayerCombatVfx.CraggySmokeMesh, MultiLayerCombatVfx.SharedSoftSmokeAlphaMat);
                        AllocGroup2(10, "BurstMagmaShard", MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat);
                        break;

                    case RigKind.DragonBeam:
                        BuildDragonBeamHierarchy();
                        break;

                    case RigKind.AsuraPunch:
                        _nodeA = MultiLayerCombatVfx.CreateChildMesh("PunchShadowArc", transform,
                            MultiLayerCombatVfx.CrescentSlashMesh, MultiLayerCombatVfx.SharedDarkContrastAlphaMat,
                            new Vector3(0f, -0.02f, -0.04f), Quaternion.identity, Vector3.one, out _mrA);
                        _nodeB = MultiLayerCombatVfx.CreateChildMesh("PunchOuterArc", transform,
                            MultiLayerCombatVfx.CrescentSlashMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one, out _mrB);
                        _nodeC = MultiLayerCombatVfx.CreateChildMesh("PunchInnerArc", transform,
                            MultiLayerCombatVfx.CrescentSlashMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                            new Vector3(0f, 0.02f, 0.06f), Quaternion.identity, Vector3.one, out _mrC);
                        _nodeD = MultiLayerCombatVfx.CreateChildMesh("FistStarFlash", transform,
                            MultiLayerCombatVfx.StarFlareMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                            new Vector3(0f, 0f, 0.85f), Quaternion.identity, Vector3.one * 0.55f, out _mrD);
                        AllocGroup2(6, "PunchSpark", MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat);
                        break;

                    case RigKind.AsuraQuake:
                        _nodeA = MultiLayerCombatVfx.CreateChildMesh("QuakeDarkSeal", transform,
                            MultiLayerCombatVfx.FlatRadialDiscMesh, MultiLayerCombatVfx.SharedDarkContrastAlphaMat,
                            Vector3.up * 0.02f, Quaternion.identity, Vector3.one, out _mrA);
                        _nodeB = MultiLayerCombatVfx.CreateChildMesh("QuakeRingOuter", transform,
                            MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                            Vector3.up * 0.05f, Quaternion.identity, Vector3.one, out _mrB);
                        _nodeC = MultiLayerCombatVfx.CreateChildMesh("QuakeRingInner", transform,
                            MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                            Vector3.up * 0.10f, Quaternion.identity, Vector3.one, out _mrC);
                        AllocGroup1(8, "QuakeMagmaSpike", MultiLayerCombatVfx.JaggedSpikeMesh, MultiLayerCombatVfx.SharedPbrRoughStoneMat);
                        AllocGroup2(10, "QuakeSpark", MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat);
                        break;

                    case RigKind.AsuraBurstDash:
                        _nodeA = MultiLayerCombatVfx.CreateChildMesh("DashFlameWake", transform,
                            MultiLayerCombatVfx.DiamondBladeMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one, out _mrA);
                        _nodeB = MultiLayerCombatVfx.CreateChildMesh("SlamDarkContrast", transform,
                            MultiLayerCombatVfx.FacetedCoreMesh, MultiLayerCombatVfx.SharedDarkContrastAlphaMat,
                            Vector3.zero, Quaternion.identity, Vector3.one, out _mrB);
                        _nodeC = MultiLayerCombatVfx.CreateChildMesh("SlamPlasmaCrystal", transform,
                            MultiLayerCombatVfx.FacetedCoreMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one, out _mrC);
                        _nodeD = MultiLayerCombatVfx.CreateChildMesh("SlamRingOuter", transform,
                            MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one, out _mrD);
                        _nodeE = MultiLayerCombatVfx.CreateChildMesh("SlamRingInner", transform,
                            MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one, out _mrE);
                        // 3 dư ảnh võ thần điêu khắc + 8 cột gai nham thạch PBR = 11 phần tử trong Group1 (3 đầu là Ghost, 8 sau là Pillar)
                        _group1Tr = new Transform[11];
                        _group1Mr = new MeshRenderer[11];
                        _group1Vel = new Vector3[11];
                        for (int i = 0; i < 3; i++)
                        {
                            _group1Tr[i] = MultiLayerCombatVfx.CreateChildMesh($"AsuraSculptedGhost_{i}", transform,
                                _asuraSilhouetteMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                                Vector3.zero, Quaternion.identity, Vector3.one, out _group1Mr[i]);
                        }
                        for (int i = 3; i < 11; i++)
                        {
                            _group1Tr[i] = MultiLayerCombatVfx.CreateChildMesh($"SlamMagmaSpire_{i - 3}", transform,
                                MultiLayerCombatVfx.JaggedSpikeMesh, MultiLayerCombatVfx.SharedPbrRoughStoneMat,
                                Vector3.zero, Quaternion.identity, Vector3.one, out _group1Mr[i]);
                        }
                        AllocGroup2(12, "SlamEmberShard", MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat);
                        break;

                    case RigKind.SusanooWave:
                        _localHitSet = new HashSet<ProceduralEnemy>();
                        _nodeA = MultiLayerCombatVfx.CreateChildMesh("AwakenGroundRing", transform,
                            MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one, out _mrA);
                        _nodeB = MultiLayerCombatVfx.CreateChildMesh("AwakenOctagram", transform,
                            MultiLayerCombatVfx.OctagramSealMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                            Vector3.up * 0.04f, Quaternion.identity, Vector3.one, out _mrB);

                        var wavePivot = new GameObject("AwakenWaveBody").transform;
                        wavePivot.SetParent(transform, false);
                        _nodeC = wavePivot;

                        _nodeD = MultiLayerCombatVfx.CreateChildMesh("WaveShadow", wavePivot,
                            MultiLayerCombatVfx.CrescentSlashMesh, MultiLayerCombatVfx.SharedDarkContrastAlphaMat,
                            new Vector3(0f, 0f, -0.08f), Quaternion.identity, Vector3.one, out _mrD);
                        _nodeE = MultiLayerCombatVfx.CreateChildMesh("WaveOuterAbyss", wavePivot,
                            MultiLayerCombatVfx.CrescentSlashMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                            Vector3.zero, Quaternion.identity, Vector3.one, out _mrE);
                        _nodeF = MultiLayerCombatVfx.CreateChildMesh("WaveCoreGold", wavePivot,
                            MultiLayerCombatVfx.CrescentSlashMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                            new Vector3(0f, 0f, 0.08f), Quaternion.identity, Vector3.one, out _mrF);

                        AllocGroup1(2, "SusanooLightning", MultiLayerCombatVfx.ZigZagBoltMesh, MultiLayerCombatVfx.SharedCrispAddMat);
                        for (int i = 0; i < 2; i++)
                            _group1Tr[i].SetParent(wavePivot, false);
                        AllocGroup2(8, "SusanooAuraSpark", MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat);
                        break;
                }
            }

            private void BuildDragonBeamHierarchy()
            {
                const float muzzleY = 1.05f;
                const float muzzleZ = 2.65f;
                Quaternion perpRingRot = Quaternion.Euler(90f, 0f, 0f);

                // _nodeA = DragonHeadRoot, _nodeB = UpperHeadPivot, _nodeC = LowerJawPivot
                _nodeA = new GameObject("DragonRoarHeadRoot").transform;
                _nodeA.SetParent(transform, false);
                _nodeA.localPosition = new Vector3(0f, 1.35f, 0.25f);

                _nodeB = new GameObject("UpperHeadPivot").transform;
                _nodeB.SetParent(_nodeA, false);
                MultiLayerCombatVfx.CreateChildMesh("DragonUpperCrimson", _nodeB, _dragonUpperCrimsonMesh, _dragonHeadCrimsonLitMat, Vector3.zero, Quaternion.identity, Vector3.one, out _);
                MultiLayerCombatVfx.CreateChildMesh("DragonUpperGold", _nodeB, _dragonUpperGoldMesh, _dragonHeadGoldLitMat, Vector3.zero, Quaternion.identity, Vector3.one, out _);
                MultiLayerCombatVfx.CreateChildMesh("DragonUpperBright", _nodeB, _dragonUpperBrightMesh, _dragonHeadBrightLitMat, Vector3.zero, Quaternion.identity, Vector3.one, out _);

                _nodeC = new GameObject("LowerJawPivot").transform;
                _nodeC.SetParent(_nodeA, false);
                _nodeC.localPosition = new Vector3(0f, -0.14f, 0.16f);
                MultiLayerCombatVfx.CreateChildMesh("DragonLowerJaw", _nodeC, _dragonLowerJawMesh, _dragonHeadJawLitMat, Vector3.zero, Quaternion.identity, Vector3.one, out _);
                MultiLayerCombatVfx.CreateChildMesh("DragonLowerFangs", _nodeC, _dragonLowerFangsMesh, _dragonHeadBrightLitMat, Vector3.zero, Quaternion.identity, Vector3.one, out _);

                // Lõi lửa tinh thể trong vòm họng rồng (thay Sphere trơn)
                _nodeD = MultiLayerCombatVfx.CreateChildMesh("ThroatPlasmaCrystal", _nodeA,
                    MultiLayerCombatVfx.FacetedCoreMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                    new Vector3(0f, -0.14f, 0.85f), Quaternion.identity, Vector3.one * 0.42f, out _mrA);

                // Hào quang Long Ấn sau gáy + 2 vòng sóng âm gầm
                _nodeE = MultiLayerCombatVfx.CreateChildMesh("DragonHeadHalo", transform,
                    MultiLayerCombatVfx.OctagramSealMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                    new Vector3(0f, 1.45f, -0.45f), perpRingRot, Vector3.one * 2.8f, out _mrB);
                _nodeF = MultiLayerCombatVfx.CreateChildMesh("RoarSonicRing_A", transform,
                    MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                    new Vector3(0f, muzzleY, muzzleZ + 0.3f), perpRingRot, Vector3.one * 0.8f, out _mrC);
                _nodeG = MultiLayerCombatVfx.CreateChildMesh("RoarSonicRing_B", transform,
                    MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                    new Vector3(0f, muzzleY, muzzleZ + 0.6f), perpRingRot, Vector3.one * 0.7f, out _mrD);

                // Group1: 3 ống nón Long Tức (0=Core, 1=Mid, 2=Outer) + 5 vòng áp suất dọc thân tia (3..7) = 8 phần tử
                _group1Tr = new Transform[8];
                _group1Mr = new MeshRenderer[8];
                _group1StartS = new float[8];
                _group1Tr[0] = MultiLayerCombatVfx.CreateChildMesh("BreathCorePlasma", transform, _beamConeMesh, MultiLayerCombatVfx.SharedCrispAddMat,
                    new Vector3(0f, muzzleY, muzzleZ), Quaternion.identity, Vector3.one, out _group1Mr[0]);
                _group1Tr[1] = MultiLayerCombatVfx.CreateChildMesh("BreathMidGold", transform, _beamConeMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                    new Vector3(0f, muzzleY, muzzleZ), Quaternion.identity, Vector3.one, out _group1Mr[1]);
                _group1Tr[2] = MultiLayerCombatVfx.CreateChildMesh("BreathOuterCrimson", transform, _beamConeMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                    new Vector3(0f, muzzleY, muzzleZ), Quaternion.identity, Vector3.one, out _group1Mr[2]);
                for (int i = 0; i < 5; i++)
                {
                    _group1StartS[3 + i] = i / 5f;
                    _group1Tr[3 + i] = MultiLayerCombatVfx.CreateChildMesh($"PressureRing_{i}", transform,
                        MultiLayerCombatVfx.BeveledRingMesh, MultiLayerCombatVfx.SharedWispyAddMat,
                        new Vector3(0f, muzzleY, muzzleZ), perpRingRot, Vector3.one, out _group1Mr[3 + i]);
                }

                // Group2: 14 kim lửa xoắn ốc dọc luồng Long Tức
                AllocGroup2(14, "BreathSparkShard", MultiLayerCombatVfx.TaperedShardMesh, MultiLayerCombatVfx.SharedCrispAddMat);

                var lightGo = new GameObject("DragonBreathControlledLight");
                lightGo.transform.SetParent(transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 1.6f, 4.2f);
                _vfxLight = lightGo.AddComponent<Light>();
                _vfxLight.type = LightType.Point;
                _vfxLight.color = new Color(1.0f, 0.56f, 0.16f);
                _vfxLight.range = 20f;
                _vfxLight.shadows = LightShadows.None;
                _vfxLight.enabled = false;
            }

            private void AllocGroup1(int count, string prefix, Mesh mesh, Material mat)
            {
                _group1Tr = new Transform[count];
                _group1Mr = new MeshRenderer[count];
                _group1Vel = new Vector3[count];
                _group1Aux = new Vector3[count];
                _group1Col = new Color[count];
                _group1StartS = new float[count];
                _group1EndS = new float[count];
                for (int i = 0; i < count; i++)
                {
                    _group1Tr[i] = MultiLayerCombatVfx.CreateChildMesh($"{prefix}_{i}", transform, mesh, mat,
                        Vector3.zero, Quaternion.identity, Vector3.one * 0.2f, out _group1Mr[i]);
                }
            }

            private void AllocGroup2(int count, string prefix, Mesh mesh, Material mat)
            {
                _group2Tr = new Transform[count];
                _group2Mr = new MeshRenderer[count];
                _group2Vel = new Vector3[count];
                _group2AuxF = new float[count];
                for (int i = 0; i < count; i++)
                {
                    _group2Tr[i] = MultiLayerCombatVfx.CreateChildMesh($"{prefix}_{i}", transform, mesh, mat,
                        Vector3.zero, Quaternion.identity, Vector3.one * 0.15f, out _group2Mr[i]);
                }
            }

            #region Initializers

            public void InitGroundJump()
            {
                _t = 0f;
                _dur = 0.34f;
                for (int i = 0; i < _group1Tr.Length; i++)
                {
                    float ang = i * (Mathf.PI * 2f / _group1Tr.Length) + MultiLayerCombatVfx.NextRange(-0.2f, 0.2f);
                    Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    _group1Tr[i].localPosition = radial * 0.22f;
                    _group1Tr[i].localRotation = Quaternion.Euler(MultiLayerCombatVfx.NextRange(0f, 180f), MultiLayerCombatVfx.NextRange(0f, 180f), 0f);
                    _group1Vel[i] = radial * MultiLayerCombatVfx.NextRange(1.6f, 2.5f) + Vector3.up * MultiLayerCombatVfx.NextRange(0.25f, 0.65f);
                    _group1Col[i] = (i & 1) == 0 ? new Color(0.90f, 0.88f, 0.80f, 0.56f) : new Color(0.78f, 0.75f, 0.68f, 0.48f);
                }
                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    float ang = i * (Mathf.PI * 2f / _group2Tr.Length) + 0.3f;
                    Vector3 dir = new Vector3(Mathf.Cos(ang) * 0.8f, MultiLayerCombatVfx.NextRange(0.8f, 1.4f), Mathf.Sin(ang) * 0.8f).normalized;
                    _group2Tr[i].localPosition = new Vector3(dir.x * 0.18f, 0.05f, dir.z * 0.18f);
                    _group2Vel[i] = dir * MultiLayerCombatVfx.NextRange(2.8f, 4.4f);
                }
            }

            public void InitLightAirStep()
            {
                _t = 0f;
                _dur = 0.30f;
                AcquireGeppoSlot();
                _nodeB.gameObject.SetActive(true);

                for (int i = 0; i < _group1Tr.Length; i++)
                {
                    float ang = i * (Mathf.PI * 2f / _group1Tr.Length);
                    Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    _group1Tr[i].localPosition = radial * 0.24f;
                    _group1Tr[i].localRotation = Quaternion.Euler(MultiLayerCombatVfx.NextRange(0f, 180f), MultiLayerCombatVfx.NextRange(0f, 180f), 0f);
                    _group1Vel[i] = radial * MultiLayerCombatVfx.NextRange(2.3f, 3.4f) + Vector3.down * MultiLayerCombatVfx.NextRange(0.65f, 1.3f);
                }
                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    float ang = i * (Mathf.PI * 2f / _group2Tr.Length) + 0.25f;
                    Vector3 outDir = new Vector3(Mathf.Cos(ang) * 0.7f, -0.72f, Mathf.Sin(ang) * 0.7f).normalized;
                    _group2Tr[i].localPosition = outDir * 0.20f;
                    _group2Tr[i].localRotation = Quaternion.LookRotation(outDir);
                    _group2Vel[i] = outDir * 6.8f;
                }
            }

            public void InitSanjiGeppo(bool isFifthMax)
            {
                _t = 0f;
                _isFifthMax = isFifthMax;
                _dur = isFifthMax ? 0.68f : 0.56f;
                AcquireGeppoSlot();

                _nodeA.gameObject.SetActive(isFifthMax);
                _nodeB.gameObject.SetActive(true);
                _nodeC.gameObject.SetActive(true);
                _nodeD.gameObject.SetActive(isFifthMax);

                int activeClouds = isFifthMax ? 14 : 10;
                for (int i = 0; i < _group1Tr.Length; i++)
                {
                    bool on = i < activeClouds;
                    _group1Tr[i].gameObject.SetActive(on);
                    if (!on) continue;

                    bool outerTier = isFifthMax && i >= 8;
                    int tierIdx = outerTier ? (i - 8) : i;
                    int tierTotal = isFifthMax ? (outerTier ? 6 : 8) : activeClouds;
                    float angle = (tierIdx / (float)tierTotal) * Mathf.PI * 2f + (outerTier ? 0.35f : 0f) + MultiLayerCombatVfx.NextRange(-0.14f, 0.14f);
                    Vector3 radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));

                    float spawnR = isFifthMax ? (outerTier ? 0.48f : 0.30f) : 0.35f;
                    float yOff = outerTier ? -0.10f : 0.02f;
                    _group1StartS[i] = isFifthMax ? (outerTier ? 0.30f : 0.26f) : 0.24f;
                    _group1EndS[i] = isFifthMax ? (outerTier ? 1.12f : 0.94f) : 0.86f;

                    _group1Tr[i].localPosition = radial * spawnR + new Vector3(0f, yOff, 0f);
                    _group1Tr[i].localRotation = Quaternion.Euler(MultiLayerCombatVfx.NextRange(0f, 180f), MultiLayerCombatVfx.NextRange(0f, 180f), 0f);

                    float spd = isFifthMax
                        ? (outerTier ? MultiLayerCombatVfx.NextRange(4.8f, 7.2f) : MultiLayerCombatVfx.NextRange(3.2f, 4.8f))
                        : MultiLayerCombatVfx.NextRange(3.8f, 5.6f);
                    float downSpd = isFifthMax ? MultiLayerCombatVfx.NextRange(1.2f, 1.9f) : MultiLayerCombatVfx.NextRange(1.0f, 1.5f);
                    _group1Vel[i] = radial * spd + Vector3.down * downSpd;
                    _group1Aux[i] = new Vector3(MultiLayerCombatVfx.NextRange(-65f, 65f), MultiLayerCombatVfx.NextRange(-85f, 85f), MultiLayerCombatVfx.NextRange(-65f, 65f));
                    _group1Col[i] = isFifthMax
                        ? (outerTier ? new Color(0.84f, 0.83f, 0.78f, 0.72f) : new Color(0.96f, 0.97f, 0.99f, 0.84f))
                        : ((i & 1) == 0 ? new Color(0.94f, 0.96f, 0.99f, 0.76f) : new Color(0.85f, 0.84f, 0.80f, 0.66f));
                }

                int activeStreaks = isFifthMax ? 8 : 6;
                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    bool on = i < activeStreaks;
                    _group2Tr[i].gameObject.SetActive(on);
                    if (!on) continue;

                    float ang = i * (Mathf.PI * 2f / activeStreaks);
                    Vector3 outDir = new Vector3(Mathf.Cos(ang) * 0.72f, -0.70f, Mathf.Sin(ang) * 0.72f).normalized;
                    _group2Tr[i].localPosition = outDir * 0.25f;
                    _group2Tr[i].localRotation = Quaternion.LookRotation(outDir);
                    _group2Vel[i] = outDir * (isFifthMax ? 10.5f : 8.5f);
                }
            }

            public void InitDragonFireballProj(
                Vector3 dir, float speed, float maxRange, float radius, float damage,
                float burnDur, float burnDps, float scale, ProceduralEnemy homingTarget,
                HashSet<ProceduralEnemy> sharedHits, float repeatHitDmg, Action<float, float> shakeCb)
            {
                _t = 0f;
                _traveled = 0f;
                _dirVec = dir;
                _speed = speed;
                _maxRange = maxRange;
                _dur = Mathf.Max(0.25f, maxRange / Mathf.Max(1f, speed)) + 0.15f;
                _radius = radius;
                _damage = damage;
                _burnDur = burnDur;
                _burnDps = burnDps;
                _scale = scale;
                _homingTarget = homingTarget;
                _sharedHits = sharedHits;
                _repeatHitDmg = repeatHitDmg;
                _shakeCallback = shakeCb;

                bool rich = _activeFireballs < MaxActiveFireballs;
                if (rich) AcquireFireballSlot();
                _nodeB.gameObject.SetActive(rich);
                _nodeC.gameObject.SetActive(rich);
                _nodeD.gameObject.SetActive(rich);

                MultiLayerCombatVfx.ApplyUnlitBlock(_mrA, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.92f, 0.48f), 1.48f, 0.96f, 1.65f));
                if (rich)
                {
                    MultiLayerCombatVfx.ApplyPbrBlock(_mrB, _mpb, new Color(0.16f, 0.05f, 0.03f), new Color(1.0f, 0.34f, 0.06f), 1.45f);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_mrC, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.62f, 0.14f), 1.28f, 0.84f, 1.55f));
                    MultiLayerCombatVfx.ApplyUnlitBlock(_mrD, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.44f, 0.08f), 1.22f, 0.80f, 1.50f));
                }

                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    _group2Tr[i].gameObject.SetActive(rich);
                    _group2AuxF[i] = i / (float)_group2Tr.Length;
                }
            }

            public void InitFireballBurst(float radius, float scale)
            {
                _t = 0f;
                _dur = 0.40f;
                _radius = radius;
                _scale = scale;

                for (int i = 0; i < _group1Tr.Length; i++)
                {
                    float ang = i * (Mathf.PI * 2f / _group1Tr.Length) + MultiLayerCombatVfx.NextRange(-0.2f, 0.2f);
                    Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    _group1Tr[i].localPosition = radial * (0.25f * scale) + Vector3.up * 0.15f;
                    _group1Tr[i].localRotation = Quaternion.Euler(MultiLayerCombatVfx.NextRange(0f, 360f), MultiLayerCombatVfx.NextRange(0f, 360f), 0f);
                    _group1Vel[i] = radial * MultiLayerCombatVfx.NextRange(2.2f, 3.8f) + Vector3.up * MultiLayerCombatVfx.NextRange(1.8f, 3.2f);
                }

                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    Vector3 d = new Vector3(
                        MultiLayerCombatVfx.NextRange(-1f, 1f),
                        MultiLayerCombatVfx.NextRange(0.35f, 1.25f),
                        MultiLayerCombatVfx.NextRange(-1f, 1f)).normalized;
                    _group2Vel[i] = d * MultiLayerCombatVfx.NextRange(7.2f, 13.5f);
                    _group2Tr[i].localPosition = d * 0.15f;
                    _group2Tr[i].localRotation = Quaternion.LookRotation(d);
                }
            }

            public void InitDragonBreathBeam(Transform caster, Vector3 flatDir, Action<float, float> shakeCb)
            {
                _t = 0f;
                _dur = 0.88f;
                _tickStage = 0;
                _dirVec = flatDir;
                _nodeA.localScale = Vector3.one * 0.45f;
                _nodeF.gameObject.SetActive(true);
                _nodeG.gameObject.SetActive(false);
                _originVec = caster != null ? caster.position : transform.position;
                AcquireBeamSlot();
                AcquireLightSlot();

                const float muzzleY = 1.05f;
                const float muzzleZ = 2.65f;
                const float beamLen = 24f;
                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    float ang = i * (Mathf.PI * 2f / _group2Tr.Length);
                    float rOff = MultiLayerCombatVfx.NextRange(0.35f, 1.35f);
                    _group2Vel[i] = new Vector3(Mathf.Cos(ang) * rOff, muzzleY + Mathf.Sin(ang) * rOff, muzzleZ + MultiLayerCombatVfx.NextRange(0f, beamLen * 0.45f));
                    _group2AuxF[i] = MultiLayerCombatVfx.NextRange(28f, 44f);
                    _group2Tr[i].localPosition = _group2Vel[i];
                    _group2Tr[i].localRotation = Quaternion.identity;
                    _group2Tr[i].localScale = new Vector3(0.14f, 0.14f, 1.05f);
                }

                shakeCb?.Invoke(0.38f, 0.44f);
            }

            public void InitAsuraPunchArc()
            {
                _t = 0f;
                _dur = 0.24f;
                _dirVec = transform.rotation * Vector3.forward;
                _nodeD.gameObject.SetActive(true);

                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    float ang = Mathf.Lerp(-55f, 55f, i / (float)(_group2Tr.Length - 1)) * Mathf.Deg2Rad;
                    Vector3 d = new Vector3(Mathf.Sin(ang), MultiLayerCombatVfx.NextRange(-0.15f, 0.30f), Mathf.Cos(ang)).normalized;
                    _group2Tr[i].localPosition = d * 1.15f;
                    _group2Tr[i].localRotation = Quaternion.LookRotation(d);
                    _group2Vel[i] = d * MultiLayerCombatVfx.NextRange(6.0f, 10.5f);
                }
            }

            public void InitAsuraGroundQuake()
            {
                _t = 0f;
                _dur = 0.44f;
                for (int i = 0; i < _group1Tr.Length; i++)
                {
                    float ang = i * (Mathf.PI * 2f / _group1Tr.Length) + MultiLayerCombatVfx.NextRange(-0.12f, 0.12f);
                    Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    _group1Vel[i] = radial * 2.15f;
                    _group1Tr[i].localPosition = _group1Vel[i];
                    _group1Tr[i].localRotation = Quaternion.LookRotation(radial, Vector3.up) * Quaternion.Euler(-66f, 0f, 0f);
                }
                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    float ang = i * (Mathf.PI * 2f / _group2Tr.Length);
                    Vector3 d = new Vector3(Mathf.Cos(ang) * 0.8f, MultiLayerCombatVfx.NextRange(0.65f, 1.4f), Mathf.Sin(ang) * 0.8f).normalized;
                    _group2Tr[i].localPosition = d * 0.3f;
                    _group2Tr[i].localRotation = Quaternion.LookRotation(d);
                    _group2Vel[i] = d * MultiLayerCombatVfx.NextRange(7.5f, 12.5f);
                }
            }

            public void InitAsuraBurstDash(Vector3 dashStart, Vector3 dashEnd, Vector3 slamCenter, float slamRadius, Action<float, float> shakeCb)
            {
                _t = 0f;
                _dur = 0.50f;
                _radius = slamRadius;
                _originVec = slamCenter + Vector3.up * 0.10f;

                Vector3 dashDelta = dashEnd - dashStart;
                float dashDist = Mathf.Max(0.5f, new Vector3(dashDelta.x, 0f, dashDelta.z).magnitude);
                Vector3 flatDash = new Vector3(dashDelta.x, 0f, dashDelta.z);
                Quaternion dashRot = Quaternion.LookRotation(flatDash.sqrMagnitude > 0.001f ? flatDash.normalized : Vector3.forward);

                _nodeA.gameObject.SetActive(true);
                _nodeA.position = Vector3.Lerp(dashEnd, dashStart, 0.05f) + Vector3.up * 0.92f;
                _nodeA.rotation = dashRot * Quaternion.Euler(-90f, 0f, 0f);
                _nodeA.localScale = new Vector3(0.65f, dashDist, 0.22f);

                float[] ghostTs = { 0.16f, 0.50f, 0.84f };
                for (int i = 0; i < 3; i++)
                {
                    _group1Tr[i].gameObject.SetActive(true);
                    _group1Tr[i].position = Vector3.Lerp(dashStart, dashEnd, ghostTs[i]);
                    _group1Tr[i].rotation = dashRot;
                    _group1Tr[i].localScale = Vector3.one * 1.05f;
                }

                _nodeB.position = _originVec + Vector3.up * 0.35f;
                _nodeC.position = _originVec + Vector3.up * 0.42f;
                _nodeD.position = _originVec;
                _nodeE.position = _originVec + Vector3.up * 0.10f;

                for (int i = 0; i < 8; i++)
                {
                    int idx = 3 + i;
                    float ang = i * (Mathf.PI * 2f / 8f);
                    Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    _group1Vel[idx] = _originVec + radial * (slamRadius * 0.64f);
                    _group1Tr[idx].position = _group1Vel[idx];
                    _group1Tr[idx].rotation = Quaternion.LookRotation(radial, Vector3.up) * Quaternion.Euler(-68f, 0f, 0f);
                }

                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    float ang = i * (Mathf.PI * 2f / _group2Tr.Length) + 0.15f;
                    Vector3 d = new Vector3(Mathf.Cos(ang) * 0.85f, MultiLayerCombatVfx.NextRange(0.6f, 1.45f), Mathf.Sin(ang) * 0.85f).normalized;
                    _group2Tr[i].position = _originVec + Vector3.up * 0.35f;
                    _group2Tr[i].rotation = Quaternion.LookRotation(d);
                    _group2Vel[i] = d * MultiLayerCombatVfx.NextRange(8.5f, 15.0f);
                }

                shakeCb?.Invoke(0.28f, 0.36f);
            }

            public void InitSusanooWave(Vector3 origin, Vector3 flatDir, Action<float, float> shakeCb)
            {
                _t = 0f;
                _dur = 0.44f;
                _originVec = origin;
                _dirVec = flatDir;
                _localHitSet.Clear();

                _nodeA.gameObject.SetActive(true);
                _nodeB.gameObject.SetActive(true);
                _nodeC.rotation = Quaternion.LookRotation(flatDir, Vector3.up);

                for (int i = 0; i < 2; i++)
                {
                    float side = i == 0 ? -1.4f : 1.4f;
                    _group1Tr[i].localPosition = new Vector3(side, -0.4f, 0.2f);
                    _group1Tr[i].localRotation = Quaternion.Euler(0f, 0f, side * -32f);
                }
                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    _group2AuxF[i] = i / (float)_group2Tr.Length;
                }

                shakeCb?.Invoke(0.24f, 0.30f);
            }

            #endregion

            #region Per-Frame Zero-GC Tick

            public bool Tick(float dt)
            {
                switch (_kind)
                {
                    case RigKind.GroundJump: return TickGroundJump(dt);
                    case RigKind.LightAirStep: return TickLightAirStep(dt);
                    case RigKind.SanjiGeppo: return TickSanjiGeppo(dt);
                    case RigKind.DragonFireballProj: return TickDragonFireballProj(dt);
                    case RigKind.FireballBurst: return TickFireballBurst(dt);
                    case RigKind.DragonBeam: return TickDragonBeam(dt);
                    case RigKind.AsuraPunch: return TickAsuraPunch(dt);
                    case RigKind.AsuraQuake: return TickAsuraQuake(dt);
                    case RigKind.AsuraBurstDash: return TickAsuraBurstDash(dt);
                    case RigKind.SusanooWave: return TickSusanooWave(dt);
                    default: return false;
                }
            }

            private bool TickGroundJump(float dt)
            {
                _t += dt;
                float r = Mathf.Clamp01(_t / _dur);
                float ease = 1f - (1f - r) * (1f - r);
                float fade = 1f - r * r;

                float rs = Mathf.Lerp(0.32f, 1.35f, ease);
                _nodeA.localScale = new Vector3(rs, Mathf.Lerp(0.55f, 0.14f, r), rs);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrA, _mpb, new Color(0.92f, 0.90f, 0.84f, 0.45f * fade));

                for (int i = 0; i < _group1Tr.Length; i++)
                {
                    _group1Tr[i].localPosition += _group1Vel[i] * (dt * (1f - 0.55f * r));
                    _group1Tr[i].Rotate(35f * dt, 50f * dt, 0f, Space.Self);
                    float cs = Mathf.Lerp(0.16f, 0.44f, ease);
                    _group1Tr[i].localScale = new Vector3(cs * 1.15f, cs * 0.82f, cs * 1.15f);
                    Color c = _group1Col[i];
                    c.a *= fade;
                    MultiLayerCombatVfx.ApplyUnlitBlock(_group1Mr[i], _mpb, c);
                }

                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    _group2Vel[i].y -= 18f * dt;
                    Vector3 lp = _group2Tr[i].localPosition + _group2Vel[i] * dt;
                    if (lp.y < 0.02f) lp.y = 0.02f;
                    _group2Tr[i].localPosition = lp;
                    _group2Tr[i].Rotate(240f * dt, 180f * dt, 0f, Space.Self);
                    _group2Tr[i].localScale = Vector3.one * (0.08f * (1f - r));
                    MultiLayerCombatVfx.ApplyPbrBlock(_group2Mr[i], _mpb, new Color(0.46f, 0.42f, 0.36f), Color.black, 0f);
                }

                return _t < _dur;
            }

            private bool TickLightAirStep(float dt)
            {
                _t += dt;
                float r = Mathf.Clamp01(_t / _dur);
                float ease = 1f - Mathf.Pow(1f - r, 2.5f);
                float fade = 1f - r * r;

                float s = Mathf.Lerp(0.35f, 1.62f, ease);
                _nodeA.localScale = new Vector3(s, Mathf.Lerp(0.82f, 0.24f, r), s);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrA, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(0.88f, 0.96f, 1.0f), 1.22f, 0.68f * fade, 1.48f));

                if (_t <= 0.14f)
                {
                    float rf = _t / 0.14f;
                    _nodeB.localScale = Vector3.one * Mathf.Lerp(0.55f, 0.12f, rf);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_mrB, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(0.92f, 0.98f, 1.0f), 1.32f, 0.85f * (1f - rf), 1.52f));
                }
                else if (_nodeB.gameObject.activeSelf)
                {
                    _nodeB.gameObject.SetActive(false);
                }

                for (int i = 0; i < _group1Tr.Length; i++)
                {
                    _group1Tr[i].localPosition += _group1Vel[i] * (dt * (1f - 0.38f * r));
                    _group1Tr[i].Rotate(45f * dt, 65f * dt, 0f, Space.Self);
                    float cs = Mathf.Lerp(0.17f, 0.50f, ease);
                    _group1Tr[i].localScale = new Vector3(cs * 1.12f, cs * 0.84f, cs * 1.12f);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_group1Mr[i], _mpb, new Color(0.92f, 0.95f, 0.98f, 0.58f * fade));
                }

                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    _group2Tr[i].localPosition += _group2Vel[i] * dt;
                    _group2Tr[i].localScale = new Vector3(0.06f * (1f - r), 0.06f * (1f - r), Mathf.Lerp(0.45f, 0.10f, r));
                    MultiLayerCombatVfx.ApplyUnlitBlock(_group2Mr[i], _mpb, new Color(0.90f, 0.97f, 1.0f, 0.78f * (1f - r)));
                }

                return _t < _dur;
            }

            private bool TickSanjiGeppo(float dt)
            {
                _t += dt;
                float rTotal = Mathf.Clamp01(_t / _dur);
                float innerRingDur = _isFifthMax ? 0.38f : 0.36f;
                float outerRingDur = _isFifthMax ? 0.52f : 0.46f;
                float streakDur = _isFifthMax ? 0.30f : 0.26f;

                if (_isFifthMax)
                {
                    if (_t <= 0.18f)
                    {
                        float rc = Mathf.Clamp01(_t / 0.18f);
                        float xz = Mathf.Lerp(0.45f, 2.35f, 1f - (1f - rc) * (1f - rc));
                        float yy = Mathf.Lerp(0.24f, 0.05f, rc);
                        _nodeA.localScale = new Vector3(xz, yy, xz);
                        _nodeA.Rotate(0f, 280f * dt, 0f, Space.Self);
                        MultiLayerCombatVfx.ApplyUnlitBlock(_mrA, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(0.92f, 0.97f, 1.0f), 1.35f, 0.86f * (1f - rc), 1.55f));
                    }
                    else if (_nodeA.gameObject.activeSelf)
                    {
                        _nodeA.gameObject.SetActive(false);
                    }
                }

                if (_t <= innerRingDur)
                {
                    float ri = Mathf.Clamp01(_t / innerRingDur);
                    float ease = 1f - Mathf.Pow(1f - ri, 3f);
                    float s = Mathf.Lerp(_isFifthMax ? 0.35f : 0.30f, _isFifthMax ? 3.25f : 2.68f, ease);
                    _nodeB.localScale = new Vector3(s, Mathf.Lerp(1.1f, 0.30f, ri), s);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_mrB, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(0.94f, 0.98f, 1.0f), 1.32f, 0.88f * (1f - ri * ri), 1.52f));
                }
                else if (_nodeB.gameObject.activeSelf)
                {
                    _nodeB.gameObject.SetActive(false);
                }

                if (_t <= outerRingDur)
                {
                    float ro = Mathf.Clamp01(_t / outerRingDur);
                    float ease = 1f - Mathf.Pow(1f - ro, 2.4f);
                    float s = Mathf.Lerp(_isFifthMax ? 0.50f : 0.45f, _isFifthMax ? 4.35f : 3.48f, ease);
                    _nodeC.localScale = new Vector3(s, Mathf.Lerp(0.9f, 0.22f, ro), s);
                    Color col = _isFifthMax ? new Color(0.82f, 0.93f, 1.0f) : new Color(0.88f, 0.95f, 1.0f);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_mrC, _mpb, MultiLayerCombatVfx.ClampControlledHdr(col, 1.18f, 0.72f * (1f - ro * ro), 1.45f));
                }
                else if (_nodeC.gameObject.activeSelf)
                {
                    _nodeC.gameObject.SetActive(false);
                }

                if (_isFifthMax)
                {
                    if (_t <= 0.42f)
                    {
                        float rl = Mathf.Clamp01(_t / 0.42f);
                        float ease = 1f - Mathf.Pow(1f - rl, 2.6f);
                        float s = Mathf.Lerp(0.30f, 2.65f, ease);
                        _nodeD.localScale = new Vector3(s, Mathf.Lerp(0.75f, 0.20f, rl), s);
                        MultiLayerCombatVfx.ApplyUnlitBlock(_mrD, _mpb, new Color(0.90f, 0.91f, 0.94f, 0.64f * (1f - rl * rl)));
                    }
                    else if (_nodeD.gameObject.activeSelf)
                    {
                        _nodeD.gameObject.SetActive(false);
                    }
                }

                int cloudCount = _isFifthMax ? 14 : 10;
                float cloudDrag = Mathf.Lerp(1.0f, 0.26f, rTotal);
                float cloudEase = 1f - Mathf.Pow(1f - rTotal, 2.2f);
                float cloudFade = (rTotal < 0.20f)
                    ? Mathf.Lerp(0.55f, 1.0f, rTotal / 0.20f)
                    : Mathf.Clamp01(1f - Mathf.Pow((rTotal - 0.20f) / 0.80f, 1.6f));

                for (int i = 0; i < cloudCount; i++)
                {
                    Transform ct = _group1Tr[i];
                    ct.localPosition += _group1Vel[i] * (dt * cloudDrag);
                    ct.Rotate(_group1Aux[i] * dt, Space.Self);
                    float cs = Mathf.Lerp(_group1StartS[i], _group1EndS[i], cloudEase);
                    ct.localScale = new Vector3(cs * 1.14f, cs * 0.84f, cs * 1.14f);
                    Color cc = _group1Col[i];
                    cc.a *= cloudFade;
                    MultiLayerCombatVfx.ApplyUnlitBlock(_group1Mr[i], _mpb, cc);
                }

                int streakCount = _isFifthMax ? 8 : 6;
                for (int i = 0; i < streakCount; i++)
                {
                    Transform st = _group2Tr[i];
                    if (_t <= streakDur)
                    {
                        float rs = Mathf.Clamp01(_t / streakDur);
                        st.localPosition += _group2Vel[i] * dt;
                        float len = Mathf.Lerp(_isFifthMax ? 0.78f : 0.62f, 0.14f, rs);
                        float thick = Mathf.Lerp(_isFifthMax ? 0.10f : 0.085f, 0.02f, rs);
                        st.localScale = new Vector3(thick, thick, len);
                        MultiLayerCombatVfx.ApplyUnlitBlock(_group2Mr[i], _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(0.92f, 0.97f, 1.0f), 1.25f, 0.85f * (1f - rs), 1.48f));
                    }
                    else if (st.gameObject.activeSelf)
                    {
                        st.gameObject.SetActive(false);
                    }
                }

                return _t < _dur;
            }

            private bool TickDragonFireballProj(float dt)
            {
                _t += dt;
                Vector3 prevPos = transform.position;

                if (_homingTarget != null && !_homingTarget.IsDead)
                {
                    Vector3 toTarget = (_homingTarget.transform.position + Vector3.up * 1.15f) - prevPos;
                    if (toTarget.sqrMagnitude > 0.04f)
                    {
                        _dirVec = Vector3.Slerp(_dirVec, toTarget.normalized, 9f * dt).normalized;
                        transform.rotation = Quaternion.LookRotation(_dirVec);
                    }
                }

                float stepDist = _speed * dt;
                Vector3 nextPos = prevPos + _dirVec * stepDist;
                Vector3 explodePos = nextPos;
                bool collided = false;

                Transform ownerTr = Owner != null ? Owner.transform : null;
                if (stepDist > 0.001f && Physics.Raycast(prevPos, _dirVec, out RaycastHit rayHit, stepDist + 0.12f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (ownerTr == null || !rayHit.collider.transform.IsChildOf(ownerTr))
                    {
                        explodePos = rayHit.point;
                        collided = true;
                    }
                }

                if (!collided)
                {
                    float hitThreshold = 1.35f + _scale * 0.45f;
                    float hitThresholdSq = hitThreshold * hitThreshold;
                    var enemies = ProceduralEnemy.ActiveEnemies;
                    for (int i = enemies.Count - 1; i >= 0; i--)
                    {
                        var e = enemies[i];
                        if (e == null || e.IsDead) continue;
                        Vector3 enemyCenter = e.transform.position + Vector3.up * (e.IsBoss ? 2.6f : 1.1f);
                        float effHitSq = e.IsBoss ? (e.HitRadius + 1.0f) * (e.HitRadius + 1.0f) : hitThresholdSq;
                        if (DistSqPointToSegment3D(enemyCenter, prevPos, nextPos) <= effHitSq)
                        {
                            explodePos = enemyCenter;
                            collided = true;
                            break;
                        }
                    }
                }

                if (!collided)
                {
                    transform.position = nextPos;
                    _traveled += stepDist;
                }

                float pulse = 1f + Mathf.Sin(_t * 28f) * 0.09f;
                _nodeA.localScale = Vector3.one * (0.54f * _scale * pulse);
                _nodeA.Rotate(240f * dt, 360f * dt, 180f * dt, Space.Self);

                if (_nodeB.gameObject.activeSelf)
                {
                    _nodeB.localScale = Vector3.one * (0.76f * _scale * (2f - pulse));
                    _nodeB.Rotate(-200f * dt, -310f * dt, 140f * dt, Space.Self);
                    _nodeC.localScale = new Vector3(1.15f * _scale, 0.65f * _scale, 1.15f * _scale);
                    _nodeC.Rotate(0f, 380f * dt, 220f * dt, Space.Self);
                    _nodeD.localScale = new Vector3(0.66f * _scale, 2.15f * _scale, 0.66f * _scale);
                    _nodeD.Rotate(0f, 520f * dt, 0f, Space.Self);

                    for (int i = 0; i < _group2Tr.Length; i++)
                    {
                        float p = (_group2AuxF[i] + _t * 3.2f) % 1f;
                        float ang = i * (Mathf.PI * 2f / _group2Tr.Length);
                        float sp = Mathf.Lerp(0.16f, 0.56f, p) * _scale;
                        _group2Tr[i].localPosition = new Vector3(Mathf.Cos(ang) * sp, Mathf.Sin(ang) * sp - p * p * 0.22f, -Mathf.Lerp(0.15f, 2.2f, p) * _scale);
                        float s = (1f - p) * _scale;
                        _group2Tr[i].localScale = new Vector3(0.10f * s, 0.10f * s, Mathf.Lerp(0.50f, 0.12f, p) * _scale);
                        Color ec = Color.Lerp(new Color(1.0f, 0.92f, 0.50f), new Color(1.0f, 0.28f, 0.05f), p);
                        MultiLayerCombatVfx.ApplyUnlitBlock(_group2Mr[i], _mpb, MultiLayerCombatVfx.ClampControlledHdr(ec, 1.32f, 0.92f * (1f - p), 1.55f));
                    }
                }

                if (collided || _traveled >= _maxRange || _t >= _dur)
                {
                    if (!collided) explodePos = transform.position;
                    ReleaseCounters();
                    Owner?.DetonateFireballInternal(
                        explodePos, _radius, _damage, _burnDur, _burnDps,
                        _scale, _sharedHits, _repeatHitDmg, _shakeCallback);
                    return false;
                }
                return true;
            }

            private bool TickFireballBurst(float dt)
            {
                _t += dt;
                float r = Mathf.Clamp01(_t / _dur);
                float ease = 1f - (1f - r) * (1f - r);
                float fade = 1f - r * r;

                _nodeA.localScale = Vector3.one * Mathf.Lerp(0.50f * _scale, Mathf.Max(1.7f, _radius * 0.72f), ease);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrA, _mpb, new Color(0.09f, 0.03f, 0.03f, 0.74f * fade));

                _nodeB.localScale = Vector3.one * Mathf.Lerp(0.42f * _scale, Mathf.Max(1.42f, _radius * 0.54f), ease);
                _nodeB.Rotate(220f * dt, 310f * dt, 0f, Space.Self);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrB, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.92f, 0.58f), 1.45f, 0.94f * fade, 1.65f));

                _nodeC.localScale = Vector3.one * Mathf.Lerp(0.75f * _scale, Mathf.Max(1.9f, _radius * 0.76f), ease) * (1f - r);
                _nodeC.Rotate(0f, -280f * dt, 0f, Space.Self);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrC, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.84f, 0.36f), 1.38f, fade, 1.58f));

                float rs1 = Mathf.Lerp(0.55f, Mathf.Max(2.4f, _radius * 1.24f), ease);
                _nodeD.localScale = new Vector3(rs1, Mathf.Lerp(0.85f, 0.16f, r), rs1);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrD, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.22f, 0.06f), 1.32f, 0.92f * fade, 1.55f));

                float rs2 = Mathf.Lerp(0.45f, Mathf.Max(2.0f, _radius * 1.02f), ease);
                _nodeE.localScale = new Vector3(rs2, Mathf.Lerp(0.80f, 0.16f, r), rs2);
                _nodeE.Rotate(0f, 240f * dt, 0f, Space.Self);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrE, _mpb, new Color(0.14f, 0.05f, 0.04f, 0.84f * fade));

                float rs3 = Mathf.Lerp(0.40f, Mathf.Max(1.85f, _radius * 0.90f), ease);
                _nodeF.localScale = new Vector3(rs3, Mathf.Lerp(0.70f, 0.15f, r), rs3);
                _nodeF.Rotate(0f, -280f * dt, 0f, Space.Self);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrF, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.76f, 0.16f), 1.30f, 0.90f * fade, 1.52f));

                // Khói tro bốc lên
                for (int i = 0; i < _group1Tr.Length; i++)
                {
                    _group1Tr[i].localPosition += _group1Vel[i] * (dt * (1f - 0.5f * r));
                    _group1Tr[i].Rotate(50f * dt, 70f * dt, 0f, Space.Self);
                    float smS = Mathf.Lerp(0.28f * _scale, Mathf.Max(0.85f, _radius * 0.36f), ease);
                    _group1Tr[i].localScale = new Vector3(smS * 1.15f, smS * 0.85f, smS * 1.15f);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_group1Mr[i], _mpb, new Color(0.11f, 0.05f, 0.04f, 0.62f * fade));
                }

                // Mảnh lửa văng cầu vồng chịu trọng lực
                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    _group2Vel[i].y -= 23f * dt;
                    _group2Tr[i].localPosition += _group2Vel[i] * dt;
                    if (_group2Vel[i].sqrMagnitude > 0.04f)
                        _group2Tr[i].localRotation = Quaternion.LookRotation(_group2Vel[i]);
                    _group2Tr[i].localScale = new Vector3(0.13f, 0.13f, 0.58f) * Mathf.Lerp(1.1f, 0.15f, r);
                    Color sc = (i % 3 == 0) ? new Color(1.0f, 0.90f, 0.52f)
                             : (i % 3 == 1) ? new Color(1.0f, 0.52f, 0.08f)
                                            : new Color(1.0f, 0.16f, 0.06f);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_group2Mr[i], _mpb, MultiLayerCombatVfx.ClampControlledHdr(sc, 1.38f, 0.95f * fade, 1.60f));
                }

                return _t < _dur;
            }

            private bool TickDragonBeam(float dt)
            {
                _t += dt;
                const float beamLen = 24f;
                const float muzzleY = 1.05f;
                const float muzzleZ = 2.65f;

                if (Owner != null)
                    transform.position = Owner.transform.position + _dirVec * 1.1f + Vector3.up * 1.35f;

                if (_tickStage == 0 && _t >= 0.14f)
                {
                    _tickStage = 1;
                    Owner?.ApplyDragonBreathTickDamage(transform.position, _dirVec, beamLen + 2f, 2.4f, 85f);
                }
                else if (_tickStage == 1 && _t >= 0.36f)
                {
                    _tickStage = 2;
                    Owner?.ApplyDragonBreathTickDamage(transform.position, _dirVec, beamLen + 2f, 2.4f, 90f);
                }
                else if (_tickStage == 2 && _t >= 0.58f)
                {
                    _tickStage = 3;
                    Owner?.ApplyDragonBreathTickDamage(transform.position, _dirVec, beamLen + 2f, 2.4f, 100f);
                }

                float headScale, upperPitch, jawPitch, headRoll = 0f, headFade;
                if (_t < 0.15f)
                {
                    float pr = Mathf.Clamp01(_t / 0.15f);
                    const float c1 = 1.70158f;
                    const float c3 = c1 + 1f;
                    float popEase = 1f + c3 * Mathf.Pow(pr - 1f, 3f) + c1 * Mathf.Pow(pr - 1f, 2f);
                    headScale = Mathf.LerpUnclamped(0.45f, 2.65f, popEase);
                    upperPitch = Mathf.Lerp(6f, -15f, pr);
                    jawPitch = Mathf.Lerp(0f, 52f, pr);
                    headFade = Mathf.Clamp01(pr * 1.4f);
                }
                else if (_t < 0.70f)
                {
                    headScale = 2.65f + 0.08f * Mathf.Sin(_t * 42f);
                    upperPitch = -15f + Mathf.Sin(_t * 48f) * 3.2f;
                    jawPitch = 52f + Mathf.Sin(_t * 54f) * 4.5f;
                    headRoll = Mathf.Cos(_t * 36f) * 3.5f;
                    headFade = 1.0f;
                }
                else
                {
                    float fr = Mathf.Clamp01((_t - 0.70f) / 0.18f);
                    headScale = Mathf.Lerp(2.65f, 0.15f, fr * fr);
                    upperPitch = Mathf.Lerp(-15f, 4f, fr);
                    jawPitch = Mathf.Lerp(52f, 6f, fr);
                    headFade = 1f - fr * fr;
                }

                _nodeA.localScale = Vector3.one * headScale;
                _nodeA.localRotation = Quaternion.Euler(0f, 0f, headRoll);
                _nodeB.localRotation = Quaternion.Euler(upperPitch, 0f, 0f);
                _nodeC.localRotation = Quaternion.Euler(jawPitch, 0f, 0f);

                float throatScale = Mathf.Lerp(0.35f, 0.88f, Mathf.Clamp01(_t / 0.16f)) * (0.90f + 0.16f * Mathf.Sin(_t * 45f));
                _nodeD.localScale = Vector3.one * throatScale;
                _nodeD.Rotate(240f * dt, 340f * dt, 0f, Space.Self);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrA, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.94f, 0.64f), 1.48f, 0.96f * headFade, 1.65f));

                float hs = Mathf.Lerp(1.8f, 4.4f, Mathf.Clamp01(_t / 0.18f)) * (0.94f + 0.06f * Mathf.Sin(_t * 28f)) * headFade;
                _nodeE.localScale = Vector3.one * hs;
                _nodeE.Rotate(0f, 220f * dt, 0f, Space.Self);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrB, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.24f, 0.08f), 1.28f, 0.86f * headFade, 1.52f));

                if (_t <= 0.46f)
                {
                    float ra = Mathf.Clamp01(_t / 0.46f);
                    float s = Mathf.Lerp(0.8f, 5.6f, 1f - (1f - ra) * (1f - ra));
                    _nodeF.localPosition = new Vector3(0f, muzzleY, Mathf.Lerp(muzzleZ + 0.3f, muzzleZ + 4.8f, ra));
                    _nodeF.localScale = new Vector3(s, 0.9f, s);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_mrC, _mpb, new Color(0.94f, 0.88f, 0.80f, 0.85f * (1f - ra * ra)));
                }
                else if (_nodeF.gameObject.activeSelf)
                {
                    _nodeF.gameObject.SetActive(false);
                }

                float tb = _t - 0.10f;
                if (tb >= 0f && tb <= 0.42f)
                {
                    if (!_nodeG.gameObject.activeSelf) _nodeG.gameObject.SetActive(true);
                    float rb = Mathf.Clamp01(tb / 0.42f);
                    float s = Mathf.Lerp(0.7f, 5.0f, 1f - (1f - rb) * (1f - rb));
                    _nodeG.localPosition = new Vector3(0f, muzzleY, Mathf.Lerp(muzzleZ + 0.6f, muzzleZ + 5.8f, rb));
                    _nodeG.localScale = new Vector3(s, 0.8f, s);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_mrD, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.18f, 0.06f), 1.28f, 0.90f * (1f - rb * rb), 1.52f));
                }
                else if (_nodeG.gameObject.activeSelf)
                {
                    _nodeG.gameObject.SetActive(false);
                }

                float openRamp = Mathf.Clamp01((_t - 0.06f) / 0.12f);
                float reachRatio = Mathf.Clamp01((_t - 0.06f) / 0.18f);
                float tailFade = (_t < 0.70f) ? 1f : Mathf.Clamp01(1f - (_t - 0.70f) / 0.18f);
                float pulse = 1f + Mathf.Sin(_t * 42f) * 0.10f;
                float curLen = Mathf.Lerp(2f, beamLen, reachRatio);

                float coreW = 0.86f * openRamp * pulse * tailFade;
                _group1Tr[0].localScale = new Vector3(coreW, coreW, curLen);
                MultiLayerCombatVfx.ApplyUnlitBlock(_group1Mr[0], _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.94f, 0.68f), 1.45f, 0.95f * openRamp * tailFade, 1.62f));

                float midW = 1.56f * openRamp * pulse * Mathf.Lerp(0.70f, 1.0f, tailFade);
                _group1Tr[1].localScale = new Vector3(midW, midW, curLen + 0.2f);
                MultiLayerCombatVfx.ApplyUnlitBlock(_group1Mr[1], _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.54f, 0.08f), 1.25f, 0.82f * openRamp * tailFade, 1.50f));

                float outerW = 2.48f * openRamp * pulse * Mathf.Lerp(0.65f, 1.0f, tailFade);
                _group1Tr[2].localScale = new Vector3(outerW, outerW, curLen + 0.45f);
                MultiLayerCombatVfx.ApplyUnlitBlock(_group1Mr[2], _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(0.92f, 0.10f, 0.05f), 1.18f, 0.68f * openRamp * tailFade, 1.42f));

                for (int i = 0; i < 5; i++)
                {
                    int rIdx = 3 + i;
                    float prog = (_group1StartS[rIdx] + _t * 2.4f) % 1f;
                    float zPos = muzzleZ + prog * curLen;
                    float ringSize = Mathf.Lerp(1.15f, 2.75f, prog) * openRamp * tailFade;
                    _group1Tr[rIdx].localPosition = new Vector3(0f, muzzleY, zPos);
                    _group1Tr[rIdx].localScale = new Vector3(ringSize, 0.95f, ringSize);
                    Color rc = (i % 3 == 0) ? new Color(1.0f, 0.14f, 0.05f)
                             : (i % 3 == 1) ? new Color(0.95f, 0.86f, 0.72f)
                                            : new Color(1.0f, 0.62f, 0.10f);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_group1Mr[rIdx], _mpb,
                        MultiLayerCombatVfx.ClampControlledHdr(rc, 1.28f, 0.88f * (1f - prog * 0.35f) * openRamp * tailFade, 1.52f));
                }

                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    Vector3 sp = _group2Vel[i];
                    sp.z += _group2AuxF[i] * dt;
                    if (sp.z > curLen + muzzleZ) sp.z = muzzleZ + 0.3f;

                    float swirlAng = dt * ((i & 1) == 0 ? 4.4f : -4.4f);
                    float dx = sp.x;
                    float dy = sp.y - muzzleY;
                    float cosA = Mathf.Cos(swirlAng);
                    float sinA = Mathf.Sin(swirlAng);
                    sp.x = dx * cosA - dy * sinA;
                    sp.y = muzzleY + dx * sinA + dy * cosA;
                    _group2Vel[i] = sp;
                    _group2Tr[i].localPosition = sp;

                    Color sc = (i % 3 == 0) ? new Color(1.0f, 0.92f, 0.60f)
                             : (i % 3 == 1) ? new Color(1.0f, 0.56f, 0.08f)
                                            : new Color(1.0f, 0.14f, 0.05f);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_group2Mr[i], _mpb, MultiLayerCombatVfx.ClampControlledHdr(sc, 1.35f, 0.94f * openRamp * tailFade, 1.58f));
                }

                if (_countedLight && _vfxLight != null)
                    _vfxLight.intensity = 16f * headFade;

                if (_t >= _dur)
                {
                    ReleaseCounters();
                    return false;
                }
                return true;
            }

            private bool TickAsuraPunch(float dt)
            {
                _t += dt;
                float r = Mathf.Clamp01(_t / _dur);
                float ease = 1f - (1f - r) * (1f - r);
                float fade = 1f - r * r;

                transform.position += _dirVec * (3.4f * dt);
                float sc = Mathf.Lerp(1.4f, 2.75f, ease);

                _nodeA.localScale = new Vector3(sc * 1.06f, Mathf.Lerp(1.25f, 0.55f, r), sc * 1.06f);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrA, _mpb, new Color(0.08f, 0.02f, 0.03f, 0.62f * fade));

                _nodeB.localScale = new Vector3(sc, Mathf.Lerp(1.2f, 0.52f, r), sc);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrB, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.22f, 0.06f), 1.32f, 0.92f * fade, 1.55f));

                _nodeC.localScale = new Vector3(sc * 0.82f, Mathf.Lerp(0.95f, 0.42f, r), sc * 0.82f);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrC, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.84f, 0.34f), 1.42f, 0.96f * fade, 1.62f));

                if (_t <= 0.12f)
                {
                    float rf = _t / 0.12f;
                    _nodeD.localScale = Vector3.one * Mathf.Lerp(0.75f, 0.15f, rf);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_mrD, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.90f, 0.45f), 1.40f, 1f - rf, 1.60f));
                }
                else if (_nodeD.gameObject.activeSelf)
                {
                    _nodeD.gameObject.SetActive(false);
                }

                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    _group2Vel[i].y -= 15f * dt;
                    _group2Tr[i].localPosition += _group2Vel[i] * dt;
                    _group2Tr[i].localScale = new Vector3(0.09f * (1f - r), 0.09f * (1f - r), Mathf.Lerp(0.50f, 0.10f, r));
                    Color spCol = (i & 1) == 0 ? new Color(1.0f, 0.85f, 0.35f) : new Color(1.0f, 0.26f, 0.08f);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_group2Mr[i], _mpb, MultiLayerCombatVfx.ClampControlledHdr(spCol, 1.35f, fade, 1.58f));
                }

                return _t < _dur;
            }

            private bool TickAsuraQuake(float dt)
            {
                _t += dt;
                float r = Mathf.Clamp01(_t / _dur);
                float ease = 1f - Mathf.Pow(1f - r, 2.5f);
                float fade = 1f - r * r;

                float ds = Mathf.Lerp(0.9f, 3.8f, ease);
                _nodeA.localScale = new Vector3(ds, 1f, ds);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrA, _mpb, new Color(0.08f, 0.02f, 0.02f, 0.68f * fade));

                float sOut = Mathf.Lerp(1.0f, 4.35f, ease);
                _nodeB.localScale = new Vector3(sOut, Mathf.Lerp(1.2f, 0.26f, r), sOut);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrB, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.22f, 0.05f), 1.30f, 0.88f * fade, 1.52f));

                float sIn = Mathf.Lerp(0.8f, 3.65f, ease);
                _nodeC.localScale = new Vector3(sIn, Mathf.Lerp(1.3f, 0.30f, r), sIn);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrC, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.72f, 0.16f), 1.38f, 0.92f * fade, 1.58f));

                float hFactor = (r < 0.28f) ? Mathf.Lerp(0.2f, 1.0f, r / 0.28f) : Mathf.Lerp(1.0f, 0.06f, (r - 0.28f) / 0.72f);
                for (int i = 0; i < _group1Tr.Length; i++)
                {
                    float h = 2.25f * hFactor;
                    float w = 0.42f * (1f - r * 0.45f);
                    _group1Tr[i].localPosition = _group1Vel[i] * Mathf.Lerp(0.75f, 1.45f, ease);
                    _group1Tr[i].localScale = new Vector3(w, Mathf.Max(0.03f, h), w);
                    MultiLayerCombatVfx.ApplyPbrBlock(_group1Mr[i], _mpb, new Color(0.14f, 0.05f, 0.04f), new Color(1.0f, 0.34f, 0.07f), 1.48f * fade);
                }

                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    _group2Vel[i].y -= 24f * dt;
                    Vector3 lp = _group2Tr[i].localPosition + _group2Vel[i] * dt;
                    if (lp.y < 0.03f) lp.y = 0.03f;
                    _group2Tr[i].localPosition = lp;
                    if (_group2Vel[i].sqrMagnitude > 0.04f)
                        _group2Tr[i].localRotation = Quaternion.LookRotation(_group2Vel[i]);
                    _group2Tr[i].localScale = new Vector3(0.11f * (1f - r), 0.11f * (1f - r), Mathf.Lerp(0.55f, 0.12f, r));
                    MultiLayerCombatVfx.ApplyUnlitBlock(_group2Mr[i], _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.64f, 0.16f), 1.35f, fade, 1.58f));
                }

                return _t < _dur;
            }

            private bool TickAsuraBurstDash(float dt)
            {
                _t += dt;
                float r = Mathf.Clamp01(_t / _dur);
                float ease = 1f - Mathf.Pow(1f - r, 2.4f);
                float fade = 1f - r * r;

                float ghostAlpha = (_t < 0.28f) ? Mathf.Clamp01(1f - _t / 0.28f) * 0.80f : 0f;
                if (ghostAlpha > 0f)
                {
                    MultiLayerCombatVfx.ApplyUnlitBlock(_mrA, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.24f, 0.08f), 1.28f, ghostAlpha, 1.50f));
                    for (int i = 0; i < 3; i++)
                    {
                        float a = ghostAlpha * Mathf.Lerp(0.62f, 1.0f, i * 0.5f);
                        MultiLayerCombatVfx.ApplyUnlitBlock(_group1Mr[i], _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(0.88f, 0.14f, 0.12f), 1.25f, a, 1.48f));
                    }
                }
                else if (_nodeA.gameObject.activeSelf)
                {
                    _nodeA.gameObject.SetActive(false);
                    for (int i = 0; i < 3; i++) _group1Tr[i].gameObject.SetActive(false);
                }

                _nodeB.localScale = Vector3.one * Mathf.Lerp(0.85f, _radius * 0.78f, ease);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrB, _mpb, new Color(0.08f, 0.02f, 0.03f, 0.76f * fade));

                _nodeC.localScale = Vector3.one * Mathf.Lerp(0.75f, _radius * 0.64f, ease);
                _nodeC.Rotate(210f * dt, 310f * dt, 0f, Space.Self);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrC, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.58f, 0.16f), 1.42f, 0.88f * (1f - Mathf.Min(1f, r * 1.35f)), 1.62f));

                float sOut = Mathf.Lerp(1.2f, _radius * 1.15f, ease);
                _nodeD.localScale = new Vector3(sOut, Mathf.Lerp(1.4f, 0.28f, r), sOut);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrD, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(0.95f, 0.18f, 0.06f), 1.30f, 0.88f * fade, 1.52f));

                float sIn = Mathf.Lerp(1.0f, _radius * 0.92f, ease);
                _nodeE.localScale = new Vector3(sIn, Mathf.Lerp(1.5f, 0.34f, r), sIn);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrE, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.74f, 0.18f), 1.38f, 0.94f * fade, 1.58f));

                float hFactor = (r < 0.28f) ? Mathf.Lerp(0.15f, 1.0f, r / 0.28f) : Mathf.Lerp(1.0f, 0.05f, (r - 0.28f) / 0.72f);
                for (int i = 3; i < 11; i++)
                {
                    float h = 3.05f * hFactor;
                    float w = 0.52f * (1f - r * 0.42f);
                    _group1Tr[i].localScale = new Vector3(w, Mathf.Max(0.03f, h), w);
                    MultiLayerCombatVfx.ApplyPbrBlock(_group1Mr[i], _mpb, new Color(0.13f, 0.04f, 0.04f), new Color(1.0f, 0.30f, 0.07f), 1.48f * fade);
                }

                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    _group2Vel[i].y -= 25f * dt;
                    Vector3 wp = _group2Tr[i].position + _group2Vel[i] * dt;
                    if (wp.y < _originVec.y) wp.y = _originVec.y;
                    _group2Tr[i].position = wp;
                    if (_group2Vel[i].sqrMagnitude > 0.04f)
                        _group2Tr[i].rotation = Quaternion.LookRotation(_group2Vel[i]);
                    _group2Tr[i].localScale = new Vector3(0.12f * (1f - r), 0.12f * (1f - r), Mathf.Lerp(0.65f, 0.14f, r));
                    Color spC = (i & 1) == 0 ? new Color(1.0f, 0.80f, 0.24f) : new Color(1.0f, 0.22f, 0.08f);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_group2Mr[i], _mpb, MultiLayerCombatVfx.ClampControlledHdr(spC, 1.38f, fade, 1.60f));
                }

                return _t < _dur;
            }

            private bool TickSusanooWave(float dt)
            {
                _t += dt;
                float r = Mathf.Clamp01(_t / _dur);
                float ease = 1f - (1f - r) * (1f - r);
                float fade = r < 0.70f ? 1f : Mathf.Clamp01(1f - (r - 0.70f) / 0.30f);

                if (r <= 0.65f)
                {
                    float rr = Mathf.Clamp01(r / 0.65f);
                    float gs = Mathf.Lerp(0.8f, 4.6f, 1f - (1f - rr) * (1f - rr));
                    _nodeA.localScale = new Vector3(gs, Mathf.Lerp(1.1f, 0.22f, rr), gs);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_mrA, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.24f, 0.10f), 1.30f, 0.88f * (1f - rr * rr), 1.52f));

                    _nodeB.localScale = Vector3.one * (gs * 0.86f);
                    _nodeB.Rotate(0f, 180f * dt, 0f, Space.Self);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_mrB, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(0.72f, 0.20f, 1.0f), 1.25f, 0.82f * (1f - rr * rr), 1.50f));
                }
                else if (_nodeA.gameObject.activeSelf)
                {
                    _nodeA.gameObject.SetActive(false);
                    _nodeB.gameObject.SetActive(false);
                }

                const float travelDist = 14f;
                Vector3 worldWavePos = _originVec + Vector3.up * 1.25f + _dirVec * (0.9f + travelDist * ease);
                _nodeC.position = worldWavePos;

                float sc = Mathf.Lerp(0.85f, 1.20f, ease);
                _nodeD.localScale = new Vector3(4.65f * sc, 2.35f * (1f - r * 0.25f), 4.0f * sc);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrD, _mpb, new Color(0.06f, 0.01f, 0.08f, 0.72f * fade));

                _nodeE.localScale = new Vector3(4.4f * sc, 2.2f * (1f - r * 0.25f), 3.8f * sc);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrE, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(0.88f, 0.14f, 0.30f), 1.32f, 0.90f * fade, 1.55f));

                _nodeF.localScale = new Vector3(3.6f * sc, 1.6f * (1f - r * 0.25f), 3.0f * sc);
                MultiLayerCombatVfx.ApplyUnlitBlock(_mrF, _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.82f, 0.28f), 1.42f, 0.95f * fade, 1.62f));

                for (int i = 0; i < 2; i++)
                {
                    _group1Tr[i].localScale = new Vector3(0.45f, 2.6f, 0.45f) * fade;
                    _group1Tr[i].Rotate(0f, 420f * dt, 0f, Space.Self);
                    MultiLayerCombatVfx.ApplyUnlitBlock(_group1Mr[i], _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(0.82f, 0.28f, 1.0f), 1.38f, fade, 1.58f));
                }

                for (int i = 0; i < _group2Tr.Length; i++)
                {
                    float p = (_group2AuxF[i] + _t * 3.8f) % 1f;
                    float xOff = Mathf.Lerp(-2.1f, 2.1f, i / (float)(_group2Tr.Length - 1));
                    _group2Tr[i].position = worldWavePos + _nodeC.right * xOff + Vector3.up * Mathf.Sin(p * Mathf.PI * 2f) * 0.35f - _dirVec * (p * 2.4f);
                    _group2Tr[i].rotation = _nodeC.rotation;
                    _group2Tr[i].localScale = new Vector3(0.10f, 0.10f, 0.65f) * (1f - p) * fade;
                    MultiLayerCombatVfx.ApplyUnlitBlock(_group2Mr[i], _mpb, MultiLayerCombatVfx.ClampControlledHdr(new Color(1.0f, 0.72f, 0.22f), 1.32f, (1f - p) * fade, 1.55f));
                }

                float s1Mult = (Owner != null && Owner.EnsureStats() != null) ? Owner._stats.Skill1DamageMultiplier : 1f;
                var enemies = ProceduralEnemy.ActiveEnemies;
                for (int i = enemies.Count - 1; i >= 0; i--)
                {
                    var e = enemies[i];
                    if (e == null || e.IsDead || _localHitSet.Contains(e)) continue;
                    Vector3 diff = e.transform.position - worldWavePos;
                    if (Mathf.Abs(diff.y) > 4.5f) continue;
                    diff.y = 0f;
                    if (diff.sqrMagnitude <= 2.6f * 2.6f)
                    {
                        _localHitSet.Add(e);
                        e.TakeDamage(65f * s1Mult);
                        if (!e.IsDead)
                            e.ApplyBurn(3.5f, 12f * s1Mult);
                    }
                }

                return _t < _dur;
            }

            #endregion

            #region Counter Management & IPoolable

            private void AcquireGeppoSlot()
            {
                if (_countedGeppo) return;
                _countedGeppo = true;
                _activeGeppoBursts++;
            }

            private void AcquireFireballSlot()
            {
                if (_countedFireball) return;
                _countedFireball = true;
                _activeFireballs++;
            }

            private void AcquireBeamSlot()
            {
                if (_countedBeam) return;
                _countedBeam = true;
                _activeDragonBeams++;
            }

            private void AcquireLightSlot()
            {
                if (_countedLight || _vfxLight == null || _activeVfxLights >= MaxActiveVfxLights) return;
                _countedLight = true;
                _activeVfxLights++;
                _vfxLight.enabled = true;
            }

            public void ReleaseCounters()
            {
                if (_countedGeppo)
                {
                    _countedGeppo = false;
                    _activeGeppoBursts = Mathf.Max(0, _activeGeppoBursts - 1);
                }
                if (_countedFireball)
                {
                    _countedFireball = false;
                    _activeFireballs = Mathf.Max(0, _activeFireballs - 1);
                }
                if (_countedBeam)
                {
                    _countedBeam = false;
                    _activeDragonBeams = Mathf.Max(0, _activeDragonBeams - 1);
                }
                if (_countedLight)
                {
                    _countedLight = false;
                    _activeVfxLights = Mathf.Max(0, _activeVfxLights - 1);
                }
                if (_vfxLight != null)
                    _vfxLight.enabled = false;
            }

            public void OnSpawned()
            {
                _t = 0f;
            }

            public void OnDespawned()
            {
                ReleaseCounters();
                _homingTarget = null;
                _sharedHits = null;
                _shakeCallback = null;
                _localHitSet?.Clear();
            }

            private void OnDestroy()
            {
                ReleaseCounters();
            }

            #endregion
        }

        #endregion

        #region Shared Procedural Meshes & PBR Dragon Head Assets

        private static float DistSqPointToSegment3D(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float abLenSq = ab.sqrMagnitude;
            if (abLenSq <= 0.00001f)
                return (p - a).sqrMagnitude;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / abLenSq);
            Vector3 closest = a + ab * t;
            return (p - closest).sqrMagnitude;
        }

        private static void EnsureSharedAssets()
        {
            MultiLayerCombatVfx.EnsureSharedAssets();

            if (_beamConeMesh == null)
                _beamConeMesh = BuildFlutedBeamConeMesh();

            if (_asuraSilhouetteMesh == null)
                _asuraSilhouetteMesh = BuildAsuraMartialSilhouetteMesh();

            if (_dragonUpperCrimsonMesh == null)
                BuildDragonRoarHeadMeshes();

            if (_dragonHeadCrimsonLitMat == null || _dragonHeadGoldLitMat == null ||
                _dragonHeadJawLitMat == null || _dragonHeadBrightLitMat == null)
            {
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                _dragonHeadCrimsonLitMat = CreateDragonHeadLitMat(urpLit, new Color(0.72f, 0.10f, 0.08f), new Color(0.18f, 0.03f, 0.01f), 0.42f, 0.48f, PbrSurfaceKind.DragonScale);
                _dragonHeadGoldLitMat = CreateDragonHeadLitMat(urpLit, new Color(0.95f, 0.72f, 0.20f), new Color(0.32f, 0.20f, 0.04f), 0.80f, 0.60f, PbrSurfaceKind.ForgedMetal);
                _dragonHeadJawLitMat = CreateDragonHeadLitMat(urpLit, new Color(0.54f, 0.08f, 0.06f), new Color(0.12f, 0.02f, 0.01f), 0.38f, 0.44f, PbrSurfaceKind.DragonScale);
                // Mắt & răng nanh rồng: HDR có kiểm soát (<= 1.65), không cháy trắng lóa
                _dragonHeadBrightLitMat = CreateDragonHeadLitMat(urpLit, new Color(1.0f, 0.94f, 0.62f), new Color(1.62f, 1.25f, 0.38f), 0f, 0.42f, PbrSurfaceKind.Auto);
            }
        }

        private static Material CreateDragonHeadLitMat(Shader shader, Color baseCol, Color emissionCol, float metallic, float smoothness, PbrSurfaceKind surfaceKind)
        {
            var mat = new Material(shader);
            mat.color = baseCol;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseCol);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            bool strongEmission = (emissionCol.r + emissionCol.g + emissionCol.b) > 1.35f;
            if (emissionCol.r + emissionCol.g + emissionCol.b > 0.01f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emissionCol);
            }
            ProceduralPbrTextures.ApplySmartPbr(mat, surfaceKind, metallic, smoothness, strongEmission);
            return mat;
        }

        private static void AddPartToCombine(List<CombineInstance> list, Mesh partMesh, Vector3 localPos, Vector3 scale, Quaternion rot)
        {
            list.Add(new CombineInstance
            {
                mesh = partMesh,
                transform = Matrix4x4.TRS(localPos, rot, scale)
            });
        }

        private static Mesh BuildCombinedValidatedMesh(string meshName, List<CombineInstance> parts)
        {
            var mesh = new Mesh { name = meshName };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            return MultiLayerCombatVfx.FinalizeMesh(mesh);
        }

        private static Mesh BuildAsuraMartialSilhouetteMesh()
        {
            // Dư ảnh Võ Thần Tu La điêu khắc 3D (thay thế khối hộp thô cứng!)
            Mesh prism = MultiLayerCombatVfx.BeveledPrismMesh;
            Mesh shard = MultiLayerCombatVfx.TaperedShardMesh;
            var parts = new List<CombineInstance>(10);

            AddPartToCombine(parts, prism, new Vector3(0f, 1.22f, 0.05f), new Vector3(0.64f, 0.82f, 0.36f), Quaternion.Euler(16f, 0f, 0f));
            AddPartToCombine(parts, prism, new Vector3(0f, 1.82f, 0.16f), new Vector3(0.42f, 0.42f, 0.42f), Quaternion.identity);
            // Cặp sừng Tu La trên trán dư ảnh
            AddPartToCombine(parts, shard, new Vector3(-0.18f, 2.08f, 0.22f), new Vector3(0.10f, 0.10f, 0.48f), Quaternion.Euler(-45f, -18f, 0f));
            AddPartToCombine(parts, shard, new Vector3(0.18f, 2.08f, 0.22f), new Vector3(0.10f, 0.10f, 0.48f), Quaternion.Euler(-45f, 18f, 0f));
            // Tay đấm vươn trước + Tay thu sau + 2 chân tấn lướt
            AddPartToCombine(parts, prism, new Vector3(0.42f, 1.35f, 0.42f), new Vector3(0.22f, 0.22f, 0.76f), Quaternion.Euler(8f, -10f, 0f));
            AddPartToCombine(parts, prism, new Vector3(-0.42f, 1.28f, -0.18f), new Vector3(0.20f, 0.62f, 0.22f), Quaternion.Euler(-32f, 0f, 18f));
            AddPartToCombine(parts, prism, new Vector3(0.20f, 0.52f, 0.28f), new Vector3(0.24f, 0.82f, 0.26f), Quaternion.Euler(28f, 0f, 0f));
            AddPartToCombine(parts, prism, new Vector3(-0.20f, 0.48f, -0.26f), new Vector3(0.24f, 0.82f, 0.26f), Quaternion.Euler(-30f, 0f, 0f));

            return BuildCombinedValidatedMesh("ASV_AsuraMartialSilhouette", parts);
        }

        private static void BuildDragonRoarHeadMeshes()
        {
            Mesh prism = MultiLayerCombatVfx.BeveledPrismMesh;
            Mesh shard = MultiLayerCombatVfx.TaperedShardMesh;
            var upperCrimson = new List<CombineInstance>(8);
            var upperGold = new List<CombineInstance>(20);
            var upperBright = new List<CombineInstance>(8);
            var lowerJaw = new List<CombineInstance>(4);
            var lowerFangs = new List<CombineInstance>(4);

            // 1. Sọ, sống mũi, mõm trên & giáp má vảy đỏ vát cạnh (không dùng hộp vuông gắt)
            AddPartToCombine(upperCrimson, prism, new Vector3(0f, 0.14f, 0.02f), new Vector3(0.98f, 0.78f, 1.06f), Quaternion.identity);
            AddPartToCombine(upperCrimson, prism, new Vector3(0f, 0.24f, 0.74f), new Vector3(0.58f, 0.30f, 0.88f), Quaternion.identity);
            AddPartToCombine(upperCrimson, prism, new Vector3(0f, 0.06f, 0.86f), new Vector3(0.74f, 0.38f, 0.92f), Quaternion.identity);
            AddPartToCombine(upperCrimson, prism, new Vector3(0f, 0.22f, 1.24f), new Vector3(0.48f, 0.28f, 0.30f), Quaternion.Euler(-18f, 0f, 0f));
            AddPartToCombine(upperCrimson, prism, new Vector3(-0.52f, 0.04f, 0.22f), new Vector3(0.22f, 0.42f, 0.78f), Quaternion.Euler(0f, -14f, 0f));
            AddPartToCombine(upperCrimson, prism, new Vector3(0.52f, 0.04f, 0.22f), new Vector3(0.22f, 0.42f, 0.78f), Quaternion.Euler(0f, 14f, 0f));

            // 2. Sừng hươu 2 nhánh, lông mày rồng, râu uốn & bờm lửa 8 tia vát nhọn
            AddPartToCombine(upperGold, prism, new Vector3(-0.34f, 0.74f, -0.32f), new Vector3(0.15f, 0.88f, 0.15f), Quaternion.Euler(-42f, 0f, 20f));
            AddPartToCombine(upperGold, shard, new Vector3(-0.58f, 1.02f, -0.64f), new Vector3(0.14f, 0.14f, 0.68f), Quaternion.Euler(-68f, -32f, 0f));
            AddPartToCombine(upperGold, prism, new Vector3(0.34f, 0.74f, -0.32f), new Vector3(0.15f, 0.88f, 0.15f), Quaternion.Euler(-42f, 0f, -20f));
            AddPartToCombine(upperGold, shard, new Vector3(0.58f, 1.02f, -0.64f), new Vector3(0.14f, 0.14f, 0.68f), Quaternion.Euler(-68f, 32f, 0f));

            AddPartToCombine(upperGold, prism, new Vector3(-0.40f, 0.44f, 0.44f), new Vector3(0.24f, 0.12f, 0.54f), Quaternion.Euler(-12f, -10f, 16f));
            AddPartToCombine(upperGold, prism, new Vector3(0.40f, 0.44f, 0.44f), new Vector3(0.24f, 0.12f, 0.54f), Quaternion.Euler(-12f, 10f, -16f));

            AddPartToCombine(upperGold, prism, new Vector3(-0.62f, -0.02f, 1.06f), new Vector3(0.68f, 0.07f, 0.07f), Quaternion.Euler(0f, 32f, -12f));
            AddPartToCombine(upperGold, prism, new Vector3(-1.08f, -0.14f, 0.74f), new Vector3(0.58f, 0.06f, 0.06f), Quaternion.Euler(0f, 68f, -24f));
            AddPartToCombine(upperGold, prism, new Vector3(0.62f, -0.02f, 1.06f), new Vector3(0.68f, 0.07f, 0.07f), Quaternion.Euler(0f, -32f, 12f));
            AddPartToCombine(upperGold, prism, new Vector3(1.08f, -0.14f, 0.74f), new Vector3(0.58f, 0.06f, 0.06f), Quaternion.Euler(0f, -68f, 24f));

            for (int m = 0; m < 8; m++)
            {
                float a = m * 45f * Mathf.Deg2Rad;
                AddPartToCombine(upperGold, shard,
                    new Vector3(Mathf.Cos(a) * 0.62f, Mathf.Sin(a) * 0.56f + 0.08f, -0.58f),
                    new Vector3(0.30f, 0.30f, 0.88f),
                    Quaternion.Euler(Mathf.Sin(a) * 24f, 180f - Mathf.Cos(a) * 24f, 0f));
            }

            // 3. Mắt phát sáng & 4 răng nanh trên sắc nhọn
            AddPartToCombine(upperBright, prism, new Vector3(-0.46f, 0.26f, 0.46f), new Vector3(0.16f, 0.18f, 0.24f), Quaternion.identity);
            AddPartToCombine(upperBright, prism, new Vector3(0.46f, 0.26f, 0.46f), new Vector3(0.16f, 0.18f, 0.24f), Quaternion.identity);
            AddPartToCombine(upperBright, prism, new Vector3(-0.20f, 0.26f, 1.24f), new Vector3(0.10f, 0.10f, 0.14f), Quaternion.identity);
            AddPartToCombine(upperBright, prism, new Vector3(0.20f, 0.26f, 1.24f), new Vector3(0.10f, 0.10f, 0.14f), Quaternion.identity);
            AddPartToCombine(upperBright, shard, new Vector3(-0.26f, -0.16f, 1.16f), new Vector3(0.13f, 0.13f, 0.34f), Quaternion.Euler(90f, 0f, 0f));
            AddPartToCombine(upperBright, shard, new Vector3(0.26f, -0.16f, 1.16f), new Vector3(0.13f, 0.13f, 0.34f), Quaternion.Euler(90f, 0f, 0f));
            AddPartToCombine(upperBright, shard, new Vector3(-0.31f, -0.13f, 0.82f), new Vector3(0.11f, 0.11f, 0.26f), Quaternion.Euler(90f, 0f, 0f));
            AddPartToCombine(upperBright, shard, new Vector3(0.31f, -0.13f, 0.82f), new Vector3(0.11f, 0.11f, 0.26f), Quaternion.Euler(90f, 0f, 0f));

            // 4. Hàm dưới tách rời khớp để há miệng gầm
            AddPartToCombine(lowerJaw, prism, new Vector3(0f, -0.10f, 0.48f), new Vector3(0.64f, 0.22f, 0.96f), Quaternion.identity);
            AddPartToCombine(lowerJaw, prism, new Vector3(0f, -0.14f, 0.94f), new Vector3(0.44f, 0.18f, 0.28f), Quaternion.Euler(14f, 0f, 0f));
            AddPartToCombine(lowerJaw, prism, new Vector3(0f, -0.26f, 0.56f), new Vector3(0.30f, 0.16f, 0.56f), Quaternion.Euler(18f, 0f, 0f));

            // 5. 4 răng nanh hàm dưới nhọn hoắt chỉa ngược lên
            AddPartToCombine(lowerFangs, shard, new Vector3(-0.22f, 0.08f, 0.90f), new Vector3(0.12f, 0.12f, 0.30f), Quaternion.Euler(-82f, 0f, 0f));
            AddPartToCombine(lowerFangs, shard, new Vector3(0.22f, 0.08f, 0.90f), new Vector3(0.12f, 0.12f, 0.30f), Quaternion.Euler(-82f, 0f, 0f));
            AddPartToCombine(lowerFangs, shard, new Vector3(-0.26f, 0.06f, 0.58f), new Vector3(0.10f, 0.10f, 0.24f), Quaternion.Euler(-86f, 0f, 0f));
            AddPartToCombine(lowerFangs, shard, new Vector3(0.26f, 0.06f, 0.58f), new Vector3(0.10f, 0.10f, 0.24f), Quaternion.Euler(-86f, 0f, 0f));

            _dragonUpperCrimsonMesh = BuildCombinedValidatedMesh("RoarDragonUpperCrimsonMesh", upperCrimson);
            _dragonUpperGoldMesh = BuildCombinedValidatedMesh("RoarDragonUpperGoldMesh", upperGold);
            _dragonUpperBrightMesh = BuildCombinedValidatedMesh("RoarDragonUpperBrightMesh", upperBright);
            _dragonLowerJawMesh = BuildCombinedValidatedMesh("RoarDragonLowerJawMesh", lowerJaw);
            _dragonLowerFangsMesh = BuildCombinedValidatedMesh("RoarDragonLowerFangsMesh", lowerFangs);
        }

        private static Mesh BuildFlutedBeamConeMesh()
        {
            const int segs = 20;
            var verts = new Vector3[(segs + 1) * 2];
            var uvs = new Vector2[verts.Length];
            var tris = new int[segs * 6];

            for (int i = 0; i <= segs; i++)
            {
                float u = i / (float)segs;
                float theta = (i == segs) ? 0f : u * Mathf.PI * 2f;
                float flute = ((i & 1) == 0) ? 1.0f : 0.88f;
                float startR = 0.36f * flute;
                float endR = 0.58f * flute;
                float cx = Mathf.Cos(theta);
                float cy = Mathf.Sin(theta);

                int vi = i * 2;
                verts[vi + 0] = new Vector3(cx * startR, cy * startR, 0f);
                verts[vi + 1] = new Vector3(cx * endR, cy * endR, 1f);
                uvs[vi + 0] = new Vector2(u * 2f, 0.50f);
                uvs[vi + 1] = new Vector2(u * 2f, 0.88f);
            }

            int ti = 0;
            for (int i = 0; i < segs; i++)
            {
                int a = i * 2;
                int b = (i + 1) * 2;
                tris[ti++] = a + 0; tris[ti++] = b + 0; tris[ti++] = b + 1;
                tris[ti++] = a + 0; tris[ti++] = b + 1; tris[ti++] = a + 1;
            }

            var mesh = new Mesh { name = "ASV_FlutedBeamConeMesh" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            return MultiLayerCombatVfx.FinalizeMesh(mesh);
        }

        #endregion
    }
}
