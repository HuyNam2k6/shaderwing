using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Shaderwing.Procedural;

namespace Shaderwing
{
    /// <summary>
    /// Quản lý VFX tối ưu Mobile/URP cho:
    /// - Không Bộ 5 lần kiểu Sanji (bậc 2-3 nhẹ, bậc 4-5 bung mây bụi & vòng sóng khí nén nhiều lớp).
    /// - Tam Liên Long Hỏa & Cầu Lửa Truy Kích của Hệ Long Tộc.
    /// - Combo [J+K] Long Tức Quét Ngang (tia lửa rồng 22m).
    /// - Tam Liên Tu La Quyền & Combo [J+K] Tu La Bộc Phá của Hệ Tu La.
    /// </summary>
    public class AirStepAndClassVfx : MonoBehaviour
    {
        private readonly List<GameObject> _transientRoots = new List<GameObject>();
        private PlayerStats _stats;

        private PlayerStats EnsureStats()
        {
            if (_stats == null) _stats = GetComponent<PlayerStats>();
            return _stats;
        }

        private int _instanceLights;
        private int _instanceGeppo;
        private int _instanceBeams;
        private int _instanceFireballs;

        private GameObject _aimIndicatorRoot;
        private Transform _aimDirPivot;
        private Transform _aimShaftTr, _aimHeadLTr, _aimHeadRTr, _aimTipRingTr;
        private MeshRenderer _aimBaseRingMr, _aimShaftMr, _aimHeadLMr, _aimHeadRMr, _aimTipRingMr;
        private MaterialPropertyBlock _aimMpb;

        private static Mesh _sonicRingMesh;
        private static Mesh _beamConeMesh;
        private static Mesh _punchArcMesh;
        private static Mesh _dragonUpperCrimsonMesh;
        private static Mesh _dragonUpperGoldMesh;
        private static Mesh _dragonUpperBrightMesh;
        private static Mesh _dragonLowerJawMesh;
        private static Mesh _dragonLowerFangsMesh;
        private static Mesh _unitSphereMesh;
        private static Mesh _unitCubeMesh;
        private static Material _sharedAlphaMat;
        private static Material _sharedAddMat;
        private static Material _dragonHeadCrimsonLitMat;
        private static Material _dragonHeadGoldLitMat;
        private static Material _dragonHeadJawLitMat;
        private static Material _dragonHeadBrightLitMat;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private static int _activeVfxLights;
        private static int _activeGeppoBursts;
        private static int _activeDragonBeams;
        private static int _activeFireballs;

        private const int MaxActiveVfxLights = 4;
        private const int MaxActiveGeppoBursts = 12;
        private const int MaxActiveDragonBeams = 6;
        private const int MaxActiveFireballs = 24;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticVfxState()
        {
            _sonicRingMesh = null;
            _beamConeMesh = null;
            _punchArcMesh = null;
            _dragonUpperCrimsonMesh = null;
            _dragonUpperGoldMesh = null;
            _dragonUpperBrightMesh = null;
            _dragonLowerJawMesh = null;
            _dragonLowerFangsMesh = null;
            _unitSphereMesh = null;
            _unitCubeMesh = null;
            _sharedAlphaMat = null;
            _sharedAddMat = null;
            _dragonHeadCrimsonLitMat = null;
            _dragonHeadGoldLitMat = null;
            _dragonHeadJawLitMat = null;
            _dragonHeadBrightLitMat = null;
            _activeVfxLights = 0;
            _activeGeppoBursts = 0;
            _activeDragonBeams = 0;
            _activeFireballs = 0;
        }

        private void OnDisable()
        {
            CleanupAllTransientVfx();
        }

        private void OnDestroy()
        {
            CleanupAllTransientVfx();
        }

        private void CleanupAllTransientVfx()
        {
            StopAllCoroutines();

            if (_instanceLights > 0)
            {
                _activeVfxLights = Mathf.Max(0, _activeVfxLights - _instanceLights);
                _instanceLights = 0;
            }
            if (_instanceGeppo > 0)
            {
                _activeGeppoBursts = Mathf.Max(0, _activeGeppoBursts - _instanceGeppo);
                _instanceGeppo = 0;
            }
            if (_instanceBeams > 0)
            {
                _activeDragonBeams = Mathf.Max(0, _activeDragonBeams - _instanceBeams);
                _instanceBeams = 0;
            }
            if (_instanceFireballs > 0)
            {
                _activeFireballs = Mathf.Max(0, _activeFireballs - _instanceFireballs);
                _instanceFireballs = 0;
            }

            for (int i = 0; i < _transientRoots.Count; i++)
            {
                if (_transientRoots[i] != null)
                    Destroy(_transientRoots[i]);
            }
            _transientRoots.Clear();
            _aimIndicatorRoot = null;
            _aimDirPivot = null;
        }

        private void RegisterTransientRoot(GameObject root)
        {
            if (root != null)
                _transientRoots.Add(root);
        }

        private void DestroyTransientRoot(GameObject root)
        {
            if (root == null) return;
            _transientRoots.Remove(root);
            Destroy(root);
        }

        #region Không Bộ 5 Lần (Sanji Sky Walk / Geppo)

        /// <summary>
        /// Phát hiệu ứng nhảy theo bậc 1..5:
        /// - Bậc 1: bụi nhẹ dưới đất.
        /// - Bậc 2-3: 1 vòng sóng khí + bụi nhỏ trên không.
        /// - Bậc 4-5: bùng nổ mây bụi trắng/kem & vòng khí nén Geppo kiểu Sanji.
        /// </summary>
        public void SpawnJumpVfx(Vector3 footPos, Vector3 moveDir, int jumpIndex)
        {
            EnsureSharedAssets();
            Vector3 flatMove = new Vector3(moveDir.x, 0f, moveDir.z);
            if (flatMove.sqrMagnitude < 0.001f) flatMove = Vector3.forward;
            else flatMove.Normalize();

            if (jumpIndex <= 1)
            {
                StartCoroutine(GroundJumpDustRoutine(footPos + Vector3.up * 0.06f));
                return;
            }

            if (jumpIndex <= 3)
            {
                if (_activeGeppoBursts < MaxActiveGeppoBursts)
                    StartCoroutine(LightAirStepRoutine(footPos + Vector3.up * 0.05f, flatMove));
                return;
            }

            if (_activeGeppoBursts < MaxActiveGeppoBursts)
                StartCoroutine(SanjiGeppoDustBurstRoutine(footPos + Vector3.up * 0.06f, flatMove, jumpIndex >= 5));
        }

        private IEnumerator GroundJumpDustRoutine(Vector3 origin)
        {
            var root = new GameObject("GroundJumpDustVFX");
            root.transform.position = origin;
            RegisterTransientRoot(root);

            var mpb = new MaterialPropertyBlock();
            const int count = 5;
            var puffs = new Transform[count];
            var mrs = new MeshRenderer[count];
            var dirs = new Vector3[count];
            var cols = new Color[count];

            for (int i = 0; i < count; i++)
            {
                float ang = i * (360f / count) * Mathf.Deg2Rad + UnityEngine.Random.Range(-0.22f, 0.22f);
                Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                puffs[i] = CreateVfxObj($"Dust_{i}", root.transform, radial * 0.22f, Quaternion.identity, Vector3.one * 0.16f, _unitSphereMesh, _sharedAlphaMat, out mrs[i]);
                dirs[i] = radial * UnityEngine.Random.Range(1.4f, 2.2f) + Vector3.up * UnityEngine.Random.Range(0.15f, 0.45f);
                cols[i] = (i % 2 == 0) ? new Color(0.92f, 0.90f, 0.84f, 0.55f) : new Color(0.84f, 0.82f, 0.76f, 0.50f);
            }

            const float dur = 0.30f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                float ease = 1f - (1f - r) * (1f - r);
                float fade = 1f - r * r;

                for (int i = 0; i < count; i++)
                {
                    if (puffs[i] == null) continue;
                    puffs[i].localPosition += dirs[i] * (Time.deltaTime * (1f - 0.5f * r));
                    puffs[i].localScale = Vector3.one * Mathf.Lerp(0.16f, 0.42f, ease);
                    Color c = cols[i];
                    c.a *= fade;
                    SetColorBlock(mrs[i], mpb, c);
                }
                yield return null;
            }

            DestroyTransientRoot(root);
        }

        private IEnumerator LightAirStepRoutine(Vector3 origin, Vector3 flatMove)
        {
            _activeGeppoBursts++;
            _instanceGeppo++;

            var root = new GameObject("LightAirStepVFX");
            root.transform.position = origin;
            Quaternion tiltRot = Quaternion.LookRotation(flatMove, Vector3.up) * Quaternion.Euler(-7f, 0f, 0f);
            root.transform.rotation = tiltRot;
            RegisterTransientRoot(root);

            var mpb = new MaterialPropertyBlock();
            Transform ringTr = CreateVfxObj("AirRing", root.transform, Vector3.zero, Quaternion.identity, new Vector3(0.35f, 0.7f, 0.35f), _sonicRingMesh, _sharedAlphaMat, out MeshRenderer ringMr);

            const int puffCount = 5;
            var puffs = new Transform[puffCount];
            var puffMrs = new MeshRenderer[puffCount];
            var puffVel = new Vector3[puffCount];
            for (int i = 0; i < puffCount; i++)
            {
                float ang = i * (360f / puffCount) * Mathf.Deg2Rad;
                Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                puffs[i] = CreateVfxObj($"AirDust_{i}", root.transform, radial * 0.24f, Quaternion.identity, Vector3.one * 0.16f, _unitSphereMesh, _sharedAlphaMat, out puffMrs[i]);
                puffVel[i] = radial * UnityEngine.Random.Range(2.2f, 3.2f) + Vector3.down * UnityEngine.Random.Range(0.6f, 1.2f);
            }

            const float dur = 0.28f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                float ease = 1f - Mathf.Pow(1f - r, 2.5f);
                float fade = 1f - r * r;

                if (ringTr != null)
                {
                    float s = Mathf.Lerp(0.35f, 1.55f, ease);
                    ringTr.localScale = new Vector3(s, Mathf.Lerp(0.8f, 0.28f, r), s);
                    SetColorBlock(ringMr, mpb, new Color(0.95f, 0.98f, 1.0f, 0.65f * fade));
                }

                for (int i = 0; i < puffCount; i++)
                {
                    if (puffs[i] == null) continue;
                    puffs[i].localPosition += puffVel[i] * (Time.deltaTime * (1f - 0.35f * r));
                    puffs[i].localScale = Vector3.one * Mathf.Lerp(0.16f, 0.48f, ease);
                    SetColorBlock(puffMrs[i], mpb, new Color(0.93f, 0.95f, 0.98f, 0.56f * fade));
                }
                yield return null;
            }

            DestroyTransientRoot(root);
            _activeGeppoBursts = Mathf.Max(0, _activeGeppoBursts - 1);
            _instanceGeppo = Mathf.Max(0, _instanceGeppo - 1);
        }

        private IEnumerator SanjiGeppoDustBurstRoutine(Vector3 origin, Vector3 flatMove, bool isFifthMax)
        {
            _activeGeppoBursts++;
            _instanceGeppo++;

            var root = new GameObject(isFifthMax ? "SanjiGeppoMaxBurst" : "SanjiGeppoBurst4");
            root.transform.position = origin;
            Quaternion tiltRot = Quaternion.LookRotation(flatMove, Vector3.up) * Quaternion.Euler(-10f, 0f, 0f);
            root.transform.rotation = tiltRot;
            RegisterTransientRoot(root);

            var mpb = new MaterialPropertyBlock();

            // 1. Lõi nén khí trắng rực (bậc 5) & các vòng sóng khí nén đồng tâm kiểu Geppo
            Transform coreDisc = null;
            MeshRenderer coreDiscMr = null;
            if (isFifthMax)
            {
                coreDisc = CreateVfxObj("CompressionCore", root.transform, Vector3.zero, Quaternion.identity,
                    new Vector3(0.4f, 0.25f, 0.4f), _unitSphereMesh, _sharedAddMat, out coreDiscMr);
            }

            Transform innerRing = CreateVfxObj("InnerSonicRing", root.transform, Vector3.zero, Quaternion.identity,
                new Vector3(0.30f, 1.0f, 0.30f), _sonicRingMesh, _sharedAddMat, out MeshRenderer innerRingMr);
            Transform outerRing = CreateVfxObj("OuterSonicRing", root.transform, Vector3.zero, Quaternion.identity,
                new Vector3(0.45f, 0.9f, 0.45f), _sonicRingMesh, _sharedAlphaMat, out MeshRenderer outerRingMr);

            Transform lowerRing = null;
            MeshRenderer lowerRingMr = null;
            if (isFifthMax)
            {
                lowerRing = CreateVfxObj("LowerSonicRing", root.transform, new Vector3(0f, -0.22f, 0f), Quaternion.identity,
                    new Vector3(0.30f, 0.7f, 0.30f), _sonicRingMesh, _sharedAlphaMat, out lowerRingMr);
            }

            // 2. Mây bụi trắng / kem dày đặc tỏa tròn & trôi xuống dưới chân (10 đám ở bậc 4, 14 đám 2 tầng ở bậc 5)
            int cloudCount = isFifthMax ? 14 : 10;
            var clouds = new Transform[cloudCount];
            var cloudMrs = new MeshRenderer[cloudCount];
            var cloudVels = new Vector3[cloudCount];
            var cloudRotSpeeds = new Vector3[cloudCount];
            var cloudCols = new Color[cloudCount];
            var cloudStartScale = new float[cloudCount];
            var cloudEndScale = new float[cloudCount];

            for (int i = 0; i < cloudCount; i++)
            {
                bool outerTier = isFifthMax && i >= 8;
                int tierIdx = outerTier ? (i - 8) : i;
                int tierTotal = isFifthMax ? (outerTier ? 6 : 8) : cloudCount;
                float angle = (tierIdx / (float)tierTotal) * Mathf.PI * 2f + (outerTier ? 0.35f : 0f) + UnityEngine.Random.Range(-0.14f, 0.14f);
                Vector3 radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));

                float spawnR = isFifthMax ? (outerTier ? 0.48f : 0.30f) : 0.35f;
                float yOff = outerTier ? -0.10f : 0.02f;
                cloudStartScale[i] = isFifthMax ? (outerTier ? 0.32f : 0.28f) : 0.24f;
                cloudEndScale[i] = isFifthMax ? (outerTier ? 1.15f : 0.96f) : 0.88f;

                clouds[i] = CreateVfxObj($"DustCloud_{i}", root.transform, radial * spawnR + new Vector3(0f, yOff, 0f),
                    Quaternion.Euler(UnityEngine.Random.Range(0f, 180f), UnityEngine.Random.Range(0f, 180f), 0f),
                    Vector3.one * cloudStartScale[i], _unitSphereMesh, _sharedAlphaMat, out cloudMrs[i]);

                float speed = isFifthMax
                    ? (outerTier ? UnityEngine.Random.Range(4.8f, 7.2f) : UnityEngine.Random.Range(3.2f, 4.8f))
                    : UnityEngine.Random.Range(3.8f, 5.6f);
                float downSpeed = isFifthMax ? UnityEngine.Random.Range(1.2f, 1.9f) : UnityEngine.Random.Range(1.0f, 1.5f);
                cloudVels[i] = radial * speed + Vector3.down * downSpeed;
                cloudRotSpeeds[i] = new Vector3(UnityEngine.Random.Range(-65f, 65f), UnityEngine.Random.Range(-80f, 80f), UnityEngine.Random.Range(-65f, 65f));

                if (isFifthMax)
                {
                    cloudCols[i] = outerTier
                        ? new Color(0.85f, 0.84f, 0.80f, 0.72f)
                        : new Color(0.98f, 0.98f, 1.00f, 0.84f);
                }
                else
                {
                    cloudCols[i] = (i % 2 == 0)
                        ? new Color(0.96f, 0.97f, 0.99f, 0.78f)
                        : new Color(0.86f, 0.85f, 0.82f, 0.68f);
                }
            }

            // 3. Các vệt khí nén bắn chéo xuống từ bàn chân khi đạp không khí
            int streakCount = isFifthMax ? 8 : 6;
            var streaks = new Transform[streakCount];
            var streakMrs = new MeshRenderer[streakCount];
            var streakDirs = new Vector3[streakCount];
            for (int i = 0; i < streakCount; i++)
            {
                float ang = i * (360f / streakCount) * Mathf.Deg2Rad;
                Vector3 outDir = new Vector3(Mathf.Cos(ang) * 0.72f, -0.70f, Mathf.Sin(ang) * 0.72f).normalized;
                streakDirs[i] = outDir * (isFifthMax ? 10.5f : 8.5f);
                streaks[i] = CreateVfxObj($"AirStreak_{i}", root.transform, outDir * 0.25f,
                    Quaternion.LookRotation(outDir),
                    new Vector3(isFifthMax ? 0.095f : 0.08f, isFifthMax ? 0.095f : 0.08f, isFifthMax ? 0.68f : 0.55f),
                    _unitCubeMesh, _sharedAddMat, out streakMrs[i]);
            }

            float totalDur = isFifthMax ? 0.68f : 0.56f;
            float innerRingDur = isFifthMax ? 0.38f : 0.36f;
            float outerRingDur = isFifthMax ? 0.52f : 0.46f;
            float streakDur = isFifthMax ? 0.30f : 0.26f;

            float t = 0f;
            while (t < totalDur)
            {
                float dt = Time.deltaTime;
                t += dt;
                float rTotal = Mathf.Clamp01(t / totalDur);

                if (coreDisc != null)
                {
                    if (t <= 0.18f)
                    {
                        float rc = Mathf.Clamp01(t / 0.18f);
                        float xz = Mathf.Lerp(0.4f, 2.4f, 1f - (1f - rc) * (1f - rc));
                        float yy = Mathf.Lerp(0.25f, 0.06f, rc);
                        coreDisc.localScale = new Vector3(xz, yy, xz);
                        SetColorBlock(coreDiscMr, mpb, new Color(1f, 1f, 1f, 0.88f * (1f - rc)));
                    }
                    else
                    {
                        coreDisc.gameObject.SetActive(false);
                    }
                }

                if (innerRing != null)
                {
                    if (t <= innerRingDur)
                    {
                        float ri = Mathf.Clamp01(t / innerRingDur);
                        float ease = 1f - Mathf.Pow(1f - ri, 3f);
                        float s = Mathf.Lerp(isFifthMax ? 0.35f : 0.30f, isFifthMax ? 3.2f : 2.65f, ease);
                        innerRing.localScale = new Vector3(s, Mathf.Lerp(1.1f, 0.35f, ri), s);
                        SetColorBlock(innerRingMr, mpb, new Color(0.98f, 0.99f, 1.0f, 0.86f * (1f - ri * ri)));
                    }
                    else
                    {
                        innerRing.gameObject.SetActive(false);
                    }
                }

                if (outerRing != null)
                {
                    if (t <= outerRingDur)
                    {
                        float ro = Mathf.Clamp01(t / outerRingDur);
                        float ease = 1f - Mathf.Pow(1f - ro, 2.4f);
                        float s = Mathf.Lerp(isFifthMax ? 0.50f : 0.45f, isFifthMax ? 4.3f : 3.45f, ease);
                        outerRing.localScale = new Vector3(s, Mathf.Lerp(0.9f, 0.25f, ro), s);
                        Color col = isFifthMax ? new Color(0.86f, 0.94f, 1.0f, 0.72f) : new Color(0.90f, 0.95f, 1.0f, 0.65f);
                        col.a *= (1f - ro * ro);
                        SetColorBlock(outerRingMr, mpb, col);
                    }
                    else
                    {
                        outerRing.gameObject.SetActive(false);
                    }
                }

                if (lowerRing != null)
                {
                    if (t <= 0.42f)
                    {
                        float rl = Mathf.Clamp01(t / 0.42f);
                        float ease = 1f - Mathf.Pow(1f - rl, 2.6f);
                        float s = Mathf.Lerp(0.30f, 2.6f, ease);
                        lowerRing.localScale = new Vector3(s, Mathf.Lerp(0.75f, 0.22f, rl), s);
                        SetColorBlock(lowerRingMr, mpb, new Color(0.92f, 0.92f, 0.94f, 0.62f * (1f - rl * rl)));
                    }
                    else
                    {
                        lowerRing.gameObject.SetActive(false);
                    }
                }

                float cloudDrag = Mathf.Lerp(1.0f, 0.28f, rTotal);
                float cloudEase = 1f - Mathf.Pow(1f - rTotal, 2.2f);
                float cloudFade = (rTotal < 0.20f) ? Mathf.Lerp(0.55f, 1.0f, rTotal / 0.20f) : Mathf.Clamp01(1f - Mathf.Pow((rTotal - 0.20f) / 0.80f, 1.6f));
                for (int i = 0; i < cloudCount; i++)
                {
                    if (clouds[i] == null) continue;
                    clouds[i].localPosition += cloudVels[i] * (dt * cloudDrag);
                    clouds[i].Rotate(cloudRotSpeeds[i] * dt, Space.Self);
                    float cs = Mathf.Lerp(cloudStartScale[i], cloudEndScale[i], cloudEase);
                    clouds[i].localScale = new Vector3(cs * 1.12f, cs * 0.86f, cs * 1.12f);
                    Color cc = cloudCols[i];
                    cc.a *= cloudFade;
                    SetColorBlock(cloudMrs[i], mpb, cc);
                }

                for (int i = 0; i < streakCount; i++)
                {
                    if (streaks[i] == null) continue;
                    if (t <= streakDur)
                    {
                        float rs = Mathf.Clamp01(t / streakDur);
                        streaks[i].localPosition += streakDirs[i] * dt;
                        float len = Mathf.Lerp(isFifthMax ? 0.68f : 0.55f, 0.14f, rs);
                        float thick = Mathf.Lerp(isFifthMax ? 0.095f : 0.08f, 0.02f, rs);
                        streaks[i].localScale = new Vector3(thick, thick, len);
                        SetColorBlock(streakMrs[i], mpb, new Color(0.95f, 0.98f, 1.0f, 0.85f * (1f - rs)));
                    }
                    else
                    {
                        streaks[i].gameObject.SetActive(false);
                    }
                }

                yield return null;
            }

            DestroyTransientRoot(root);
            _activeGeppoBursts = Mathf.Max(0, _activeGeppoBursts - 1);
            _instanceGeppo = Mathf.Max(0, _instanceGeppo - 1);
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
            StartCoroutine(DragonFireballProjRoutine(
                startPos, normalizedDir, speed, maxRange, radius, damage, burnDuration, burnDps,
                scale, homingTarget, sharedVolleyHits, repeatHitDamage, shakeCallback));
        }

        private IEnumerator DragonFireballProjRoutine(
            Vector3 startPos,
            Vector3 dir,
            float speed,
            float maxRange,
            float radius,
            float damage,
            float burnDuration,
            float burnDps,
            float scale,
            ProceduralEnemy homingTarget,
            HashSet<ProceduralEnemy> sharedVolleyHits,
            float repeatHitDamage,
            Action<float, float> shakeCallback)
        {
            bool richVfx = _activeFireballs < MaxActiveFireballs;
            if (richVfx)
            {
                _activeFireballs++;
                _instanceFireballs++;
            }

            var root = new GameObject("DragonFireballProj");
            root.transform.position = startPos;
            root.transform.rotation = Quaternion.LookRotation(dir);
            RegisterTransientRoot(root);

            var mpb = new MaterialPropertyBlock();
            Transform coreTr = CreateVfxObj("FireCore", root.transform, Vector3.zero, Quaternion.identity,
                Vector3.one * (0.55f * scale), _unitSphereMesh, _sharedAddMat, out MeshRenderer coreMr);
            SetColorBlock(coreMr, mpb, new Color(1.0f, 0.94f, 0.52f, 0.96f));

            Transform shellTr = null;
            Transform haloTr = null;
            if (richVfx)
            {
                shellTr = CreateVfxObj("FireShell", root.transform, Vector3.zero, Quaternion.identity,
                    Vector3.one * (0.95f * scale), _unitSphereMesh, _sharedAlphaMat, out MeshRenderer shellMr);
                SetColorBlock(shellMr, mpb, new Color(1.0f, 0.36f, 0.06f, 0.80f));

                haloTr = CreateVfxObj("FireHalo", root.transform, Vector3.zero, Quaternion.Euler(78f, 0f, 0f),
                    new Vector3(1.15f * scale, 0.7f * scale, 1.15f * scale), _sonicRingMesh, _sharedAddMat, out MeshRenderer haloMr);
                SetColorBlock(haloMr, mpb, new Color(1.0f, 0.65f, 0.14f, 0.76f));
            }

            float traveled = 0f;
            float hitThreshold = 1.35f + scale * 0.45f;
            float hitThresholdSq = hitThreshold * hitThreshold;
            Vector3 explodePos = startPos;
            bool collided = false;
            float maxFlightTime = Mathf.Max(0.25f, maxRange / Mathf.Max(1f, speed)) + 0.15f;
            float elapsed = 0f;

            while (traveled < maxRange && elapsed < maxFlightTime && !collided)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                Vector3 prevPos = root.transform.position;

                if (homingTarget != null && !homingTarget.IsDead)
                {
                    Vector3 toTarget = (homingTarget.transform.position + Vector3.up * 1.15f - prevPos);
                    if (toTarget.sqrMagnitude > 0.04f)
                    {
                        dir = Vector3.Slerp(dir, toTarget.normalized, 9f * dt).normalized;
                        root.transform.rotation = Quaternion.LookRotation(dir);
                    }
                }

                float stepDist = speed * dt;
                Vector3 nextPos = prevPos + dir * stepDist;

                // Kiểm tra va chạm địa hình/công trình (bỏ qua chính nhân vật bắn)
                if (stepDist > 0.001f && Physics.Raycast(prevPos, dir, out RaycastHit rayHit, stepDist + 0.12f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (!rayHit.collider.transform.IsChildOf(transform))
                    {
                        explodePos = rayHit.point;
                        collided = true;
                        break;
                    }
                }

                // Kiểm tra va chạm trực tiếp với quái trên đoạn đường bay (không bị xuyên lướt ở FPS thấp)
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

                if (collided) break;

                root.transform.position = nextPos;
                traveled += stepDist;

                float pulse = 1f + Mathf.Sin(elapsed * 26f) * 0.08f;
                if (coreTr != null) coreTr.localScale = Vector3.one * (0.55f * scale * pulse);
                if (shellTr != null) shellTr.localScale = Vector3.one * (0.95f * scale * pulse);
                if (haloTr != null) haloTr.Rotate(0f, 380f * dt, 220f * dt, Space.Self);

                yield return null;
            }

            if (!collided)
                explodePos = root.transform.position;

            DestroyTransientRoot(root);
            if (richVfx)
            {
                _activeFireballs = Mathf.Max(0, _activeFireballs - 1);
                _instanceFireballs = Mathf.Max(0, _instanceFireballs - 1);
            }

            DetonateFireball(explodePos, radius, damage, burnDuration, burnDps, scale, sharedVolleyHits, repeatHitDamage, shakeCallback);
        }

        private void DetonateFireball(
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
            float rSq = radius * radius;
            int hitCount = 0;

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

                    float atkMult = EnsureStats() != null ? _stats.BasicAttackMultiplier : 1f;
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

            StartCoroutine(FireballBurstRoutine(explodePos, radius, scale));
        }

        private IEnumerator FireballBurstRoutine(Vector3 pos, float radius, float scale)
        {
            var root = new GameObject("DragonFireballBurst");
            root.transform.position = pos;
            RegisterTransientRoot(root);

            var mpb = new MaterialPropertyBlock();
            // Vụ nổ cầu lửa đa sắc 4 lớp sắc nét: Nền tối tương phản + Lõi Trắng Lam + 2 Vòng rỗng Xanh Ngọc & Đỏ Chu Sa cắt chéo + 8 Tia đa sắc!
            Transform darkBaseTr = CreateVfxObj("BurstDarkCore", root.transform, Vector3.zero, Quaternion.identity,
                Vector3.one * (0.45f * scale), _unitSphereMesh, _sharedAlphaMat, out MeshRenderer darkBaseMr);
            Transform flashTr = CreateVfxObj("BurstPlasmaCore", root.transform, Vector3.zero, Quaternion.identity,
                Vector3.one * (0.35f * scale), _unitSphereMesh, _sharedAddMat, out MeshRenderer flashMr);
            Transform ringCyanTr = CreateVfxObj("BurstRingCyan", root.transform, Vector3.zero, Quaternion.identity,
                new Vector3(0.5f, 0.9f, 0.5f), _sonicRingMesh, _sharedAddMat, out MeshRenderer ringCyanMr);
            Transform ringCrimsonTr = CreateVfxObj("BurstRingCrimson", root.transform, Vector3.zero, Quaternion.Euler(48f, 25f, -32f),
                new Vector3(0.45f, 0.8f, 0.45f), _sonicRingMesh, _sharedAlphaMat, out MeshRenderer ringCrimsonMr);
            Transform ringGoldTr = CreateVfxObj("BurstRingGold", root.transform, Vector3.zero, Quaternion.Euler(-42f, -30f, 38f),
                new Vector3(0.40f, 0.7f, 0.40f), _sonicRingMesh, _sharedAddMat, out MeshRenderer ringGoldMr);

            const int sparkCount = 8;
            var sparks = new Transform[sparkCount];
            var sparkMrs = new MeshRenderer[sparkCount];
            var sparkVels = new Vector3[sparkCount];
            for (int i = 0; i < sparkCount; i++)
            {
                Vector3 dir = new Vector3(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(0.25f, 1.15f), UnityEngine.Random.Range(-1f, 1f)).normalized;
                sparkVels[i] = dir * UnityEngine.Random.Range(6.5f, 11.5f);
                sparks[i] = CreateVfxObj($"FireSpark_{i}", root.transform, Vector3.zero, Quaternion.LookRotation(dir),
                    new Vector3(0.14f, 0.14f, 0.46f), _unitCubeMesh, _sharedAddMat, out sparkMrs[i]);
            }

            const float dur = 0.34f;
            float t = 0f;
            while (t < dur)
            {
                float dt = Time.deltaTime;
                t += dt;
                float r = Mathf.Clamp01(t / dur);
                float ease = 1f - (1f - r) * (1f - r);
                float fade = 1f - r * r;

                if (darkBaseTr != null)
                {
                    darkBaseTr.localScale = Vector3.one * Mathf.Lerp(0.50f * scale, Mathf.Max(1.7f, radius * 0.72f), ease);
                    SetColorBlock(darkBaseMr, mpb, new Color(0.10f, 0.04f, 0.04f, 0.68f * fade));
                }
                if (flashTr != null)
                {
                    flashTr.localScale = Vector3.one * Mathf.Lerp(0.40f * scale, Mathf.Max(1.45f, radius * 0.56f), ease);
                    SetColorBlock(flashMr, mpb, new Color(1.0f, 0.94f, 0.68f, 0.94f * fade));
                }
                if (ringCyanTr != null)
                {
                    float rs = Mathf.Lerp(0.55f, Mathf.Max(2.4f, radius * 1.24f), ease);
                    ringCyanTr.localScale = new Vector3(rs, Mathf.Lerp(0.85f, 0.18f, r), rs);
                    SetColorBlock(ringCyanMr, mpb, new Color(1.0f, 0.12f, 0.06f, 0.92f * fade));
                }
                if (ringCrimsonTr != null)
                {
                    float rs = Mathf.Lerp(0.45f, Mathf.Max(2.0f, radius * 1.02f), ease);
                    ringCrimsonTr.localScale = new Vector3(rs, Mathf.Lerp(0.80f, 0.18f, r), rs);
                    ringCrimsonTr.Rotate(0f, 240f * dt, 0f, Space.Self);
                    SetColorBlock(ringCrimsonMr, mpb, new Color(0.16f, 0.07f, 0.06f, 0.86f * fade));
                }
                if (ringGoldTr != null)
                {
                    float rs = Mathf.Lerp(0.40f, Mathf.Max(1.8f, radius * 0.88f), ease);
                    ringGoldTr.localScale = new Vector3(rs, Mathf.Lerp(0.70f, 0.16f, r), rs);
                    ringGoldTr.Rotate(0f, -280f * dt, 0f, Space.Self);
                    SetColorBlock(ringGoldMr, mpb, new Color(1.0f, 0.78f, 0.16f, 0.90f * fade));
                }
                for (int i = 0; i < sparkCount; i++)
                {
                    if (sparks[i] == null) continue;
                    sparks[i].localPosition += sparkVels[i] * dt;
                    sparks[i].localScale = new Vector3(0.14f, 0.14f, 0.46f) * Mathf.Lerp(1.1f, 0.15f, r);
                    Color sc = (i % 3 == 0) ? new Color(1.0f, 0.92f, 0.56f, 0.95f * fade)
                             : (i % 3 == 1) ? new Color(1.0f, 0.54f, 0.08f, 0.95f * fade)
                                            : new Color(1.0f, 0.12f, 0.06f, 0.95f * fade);
                    SetColorBlock(sparkMrs[i], mpb, sc);
                }
                yield return null;
            }

            DestroyTransientRoot(root);
        }

        /// <summary>
        /// Combo [J+K] Long Tộc: Long Tức Quét Ngang — phun luồng lửa rồng dài 22m gây 3 nhịp sát thương (120 dame) + Thiêu đốt 4.5s.
        /// </summary>
        public void LaunchDragonBreathBeam(Transform caster, Vector3 fallbackOrigin, Vector3 dir, Action<float, float> shakeCallback)
        {
            EnsureSharedAssets();
            if (_activeDragonBeams >= MaxActiveDragonBeams) return;

            Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = Vector3.forward;
            else flatDir.Normalize();

            StartCoroutine(DragonBreathBeamRoutine(caster, fallbackOrigin, flatDir, shakeCallback));
        }

        private IEnumerator DragonBreathBeamRoutine(Transform caster, Vector3 fallbackOrigin, Vector3 flatDir, Action<float, float> shakeCallback)
        {
            _activeDragonBeams++;
            _instanceBeams++;

            Vector3 startOrigin = (caster != null) ? caster.position + flatDir * 1.3f + Vector3.up * 1.35f : fallbackOrigin;
            Quaternion beamRot = Quaternion.LookRotation(flatDir, Vector3.up);

            var root = new GameObject("DragonBreathBeam22m");
            root.transform.position = startOrigin;
            root.transform.rotation = beamRot;
            RegisterTransientRoot(root);

            var mpb = new MaterialPropertyBlock();
            const float beamLen = 24f;
            const float muzzleY = 1.05f;
            const float muzzleZ = 2.65f;

            // 1. Đầu Rồng Phương Đông 3D PBR ĐÚNG KHỐI (ZWrite On + Normal Map Vảy Rồng & Vàng Đồng) — RÕ NÉT CỰC ĐẠI!
            var dragonHeadRoot = new GameObject("DragonRoarHeadRoot").transform;
            dragonHeadRoot.SetParent(root.transform, false);
            dragonHeadRoot.localPosition = new Vector3(0f, 1.35f, 0.25f);
            dragonHeadRoot.localScale = Vector3.one * 0.45f;

            var upperHeadPivot = new GameObject("UpperHeadPivot").transform;
            upperHeadPivot.SetParent(dragonHeadRoot, false);
            CreateVfxObj("DragonUpperCrimson", upperHeadPivot, Vector3.zero, Quaternion.identity, Vector3.one,
                _dragonUpperCrimsonMesh, _dragonHeadCrimsonLitMat, out MeshRenderer upperCrimsonMr);
            CreateVfxObj("DragonUpperGold", upperHeadPivot, Vector3.zero, Quaternion.identity, Vector3.one,
                _dragonUpperGoldMesh, _dragonHeadGoldLitMat, out MeshRenderer upperGoldMr);
            CreateVfxObj("DragonUpperBright", upperHeadPivot, Vector3.zero, Quaternion.identity, Vector3.one,
                _dragonUpperBrightMesh, _dragonHeadBrightLitMat, out MeshRenderer upperBrightMr);

            var lowerJawPivot = new GameObject("LowerJawPivot").transform;
            lowerJawPivot.SetParent(dragonHeadRoot, false);
            lowerJawPivot.localPosition = new Vector3(0f, -0.14f, 0.16f);
            CreateVfxObj("DragonLowerJaw", lowerJawPivot, Vector3.zero, Quaternion.identity, Vector3.one,
                _dragonLowerJawMesh, _dragonHeadJawLitMat, out MeshRenderer lowerJawMr);
            CreateVfxObj("DragonLowerFangs", lowerJawPivot, Vector3.zero, Quaternion.identity, Vector3.one,
                _dragonLowerFangsMesh, _dragonHeadBrightLitMat, out MeshRenderer lowerFangsMr);

            Transform throatCore = CreateVfxObj("ThroatFireCore", dragonHeadRoot, new Vector3(0f, -0.14f, 0.85f),
                Quaternion.identity, Vector3.one * 0.40f, _unitSphereMesh, _sharedAddMat, out MeshRenderer throatCoreMr);

            // Vòng hào quang Long Ấn sau gáy làm nổi bật hình khối Đầu Rồng từ góc nhìn sau lưng
            Quaternion perpRingRot = Quaternion.Euler(90f, 0f, 0f);
            Transform headHalo = CreateVfxObj("DragonHeadHalo", root.transform, new Vector3(0f, 1.45f, -0.45f),
                perpRingRot, new Vector3(2.8f, 0.5f, 2.8f), _sonicRingMesh, _sharedAddMat, out MeshRenderer headHaloMr);

            // 2 vòng sóng âm gầm bung mạnh ra ngay trước đầu mõm rồng
            Transform roarRingA = CreateVfxObj("RoarSonicRing_A", root.transform, new Vector3(0f, muzzleY, muzzleZ + 0.3f),
                perpRingRot, new Vector3(0.7f, 0.8f, 0.7f), _sonicRingMesh, _sharedAddMat, out MeshRenderer roarRingAMr);
            Transform roarRingB = CreateVfxObj("RoarSonicRing_B", root.transform, new Vector3(0f, muzzleY, muzzleZ + 0.6f),
                perpRingRot, new Vector3(0.6f, 0.7f, 0.6f), _sonicRingMesh, _sharedAddMat, out MeshRenderer roarRingBMr);

            // 2. Luồng Long Tức 24m ĐA SẮC 3 TẦNG (Lõi Trắng Xanh Plasma -> Vàng Hoàng Kim -> Vỏ Đỏ Chu Sa) phụt từ ĐÚNG ĐẦU MÕM RỒNG!
            Transform coreTube = CreateVfxObj("BreathCorePlasma", root.transform, new Vector3(0f, muzzleY, muzzleZ), Quaternion.identity,
                new Vector3(0.85f, 0.85f, beamLen), _beamConeMesh, _sharedAddMat, out MeshRenderer coreMr);
            Transform midTube = CreateVfxObj("BreathMidGold", root.transform, new Vector3(0f, muzzleY, muzzleZ), Quaternion.identity,
                new Vector3(1.55f, 1.55f, beamLen + 0.2f), _beamConeMesh, _sharedAlphaMat, out MeshRenderer midMr);
            Transform outerTube = CreateVfxObj("BreathOuterCrimson", root.transform, new Vector3(0f, muzzleY, muzzleZ), Quaternion.identity,
                new Vector3(2.45f, 2.45f, beamLen + 0.45f), _beamConeMesh, _sharedAlphaMat, out MeshRenderer outerMr);

            const int ringCount = 5;
            var rings = new Transform[ringCount];
            var ringMrs = new MeshRenderer[ringCount];
            var ringOffsets = new float[ringCount];
            for (int i = 0; i < ringCount; i++)
            {
                ringOffsets[i] = i / (float)ringCount;
                rings[i] = CreateVfxObj($"PressureRing_{i}", root.transform, new Vector3(0f, muzzleY, muzzleZ + ringOffsets[i] * beamLen), perpRingRot,
                    new Vector3(1.2f, 0.9f, 1.2f), _sonicRingMesh, _sharedAddMat, out ringMrs[i]);
            }

            const int sparkCount = 12;
            var sparks = new Transform[sparkCount];
            var sparkMrs = new MeshRenderer[sparkCount];
            var sparkPos = new Vector3[sparkCount];
            var sparkSpeeds = new float[sparkCount];
            for (int i = 0; i < sparkCount; i++)
            {
                float ang = i * (360f / sparkCount) * Mathf.Deg2Rad;
                float rOff = UnityEngine.Random.Range(0.35f, 1.35f);
                sparkPos[i] = new Vector3(Mathf.Cos(ang) * rOff, muzzleY + Mathf.Sin(ang) * rOff, muzzleZ + UnityEngine.Random.Range(0f, beamLen * 0.45f));
                sparkSpeeds[i] = UnityEngine.Random.Range(28f, 44f);
                sparks[i] = CreateVfxObj($"BreathSpark_{i}", root.transform, sparkPos[i], Quaternion.identity,
                    new Vector3(0.14f, 0.14f, 0.95f), _unitCubeMesh, _sharedAddMat, out sparkMrs[i]);
            }

            Light beamLight = null;
            if (_activeVfxLights < MaxActiveVfxLights)
            {
                var lGo = new GameObject("DragonBreathLight");
                lGo.transform.SetParent(root.transform, false);
                lGo.transform.localPosition = new Vector3(0f, 1.6f, 4.2f);
                beamLight = lGo.AddComponent<Light>();
                beamLight.type = LightType.Point;
                beamLight.color = new Color(1.0f, 0.60f, 0.18f);
                beamLight.range = 20f;
                beamLight.intensity = 20f;
                beamLight.shadows = LightShadows.None;
                _activeVfxLights++;
                _instanceLights++;
            }

            shakeCallback?.Invoke(0.38f, 0.44f);

            const float dur = 0.88f;
            float t = 0f;
            int tickStage = 0;

            while (t < dur)
            {
                float dt = Time.deltaTime;
                t += dt;
                float r = Mathf.Clamp01(t / dur);

                if (caster != null)
                    root.transform.position = caster.position + flatDir * 1.1f + Vector3.up * 1.35f;

                if (tickStage == 0 && t >= 0.14f)
                {
                    tickStage = 1;
                    ApplyDragonBreathTickDamage(root.transform.position, flatDir, beamLen + 2f, 2.4f, 85f);
                }
                else if (tickStage == 1 && t >= 0.36f)
                {
                    tickStage = 2;
                    ApplyDragonBreathTickDamage(root.transform.position, flatDir, beamLen + 2f, 2.4f, 90f);
                }
                else if (tickStage == 2 && t >= 0.58f)
                {
                    tickStage = 3;
                    ApplyDragonBreathTickDamage(root.transform.position, flatDir, beamLen + 2f, 2.4f, 100f);
                }

                // Diễn hoạt 3 pha cho Đầu Rồng Khổng Lồ (scale 2.65x, rõ từng sừng, mắt, răng nanh, vảy rồng 3D!)
                float headScale;
                float upperPitch;
                float jawPitch;
                float headRoll = 0f;
                float headFade;

                if (t < 0.15f)
                {
                    float pr = Mathf.Clamp01(t / 0.15f);
                    float c1 = 1.70158f;
                    float c3 = c1 + 1f;
                    float popEase = 1f + c3 * Mathf.Pow(pr - 1f, 3f) + c1 * Mathf.Pow(pr - 1f, 2f);
                    headScale = Mathf.LerpUnclamped(0.45f, 2.65f, popEase);
                    upperPitch = Mathf.Lerp(6f, -15f, pr);
                    jawPitch = Mathf.Lerp(0f, 52f, pr);
                    headFade = Mathf.Clamp01(pr * 1.4f);
                }
                else if (t < 0.70f)
                {
                    headScale = 2.65f + 0.08f * Mathf.Sin(t * 42f);
                    upperPitch = -15f + Mathf.Sin(t * 48f) * 3.2f;
                    jawPitch = 52f + Mathf.Sin(t * 54f) * 4.5f;
                    headRoll = Mathf.Cos(t * 36f) * 3.5f;
                    headFade = 1.0f;
                }
                else
                {
                    float fr = Mathf.Clamp01((t - 0.70f) / 0.18f);
                    headScale = Mathf.Lerp(2.65f, 0.15f, fr * fr);
                    upperPitch = Mathf.Lerp(-15f, 4f, fr);
                    jawPitch = Mathf.Lerp(52f, 6f, fr);
                    headFade = 1f - fr * fr;
                }

                dragonHeadRoot.localScale = Vector3.one * headScale;
                dragonHeadRoot.localRotation = Quaternion.Euler(0f, 0f, headRoll);
                upperHeadPivot.localRotation = Quaternion.Euler(upperPitch, 0f, 0f);
                lowerJawPivot.localRotation = Quaternion.Euler(jawPitch, 0f, 0f);

                if (headHalo != null)
                {
                    float hs = Mathf.Lerp(1.8f, 4.4f, Mathf.Clamp01(t / 0.18f)) * (0.94f + 0.06f * Mathf.Sin(t * 28f)) * headFade;
                    headHalo.localScale = new Vector3(hs, 0.45f, hs);
                    headHalo.Rotate(0f, 220f * dt, 0f, Space.Self);
                    SetColorBlock(headHaloMr, mpb, new Color(1.0f, 0.16f, 0.06f, 0.84f * headFade));
                }

                float throatScale = Mathf.Lerp(0.35f, 0.92f, Mathf.Clamp01(t / 0.16f)) * (0.90f + 0.18f * Mathf.Sin(t * 45f));
                throatCore.localScale = Vector3.one * throatScale;
                SetColorBlock(throatCoreMr, mpb, new Color(1.0f, 0.96f, 0.72f, 0.96f * headFade));

                if (roarRingA != null)
                {
                    if (t <= 0.46f)
                    {
                        float ra = Mathf.Clamp01(t / 0.46f);
                        float s = Mathf.Lerp(0.8f, 5.6f, 1f - (1f - ra) * (1f - ra));
                        roarRingA.localPosition = new Vector3(0f, muzzleY, Mathf.Lerp(muzzleZ + 0.3f, muzzleZ + 4.8f, ra));
                        roarRingA.localScale = new Vector3(s, 0.9f, s);
                        SetColorBlock(roarRingAMr, mpb, new Color(0.92f, 0.86f, 0.80f, 0.85f * (1f - ra * ra)));
                    }
                    else
                    {
                        roarRingA.gameObject.SetActive(false);
                    }
                }

                if (roarRingB != null)
                {
                    float tb = t - 0.10f;
                    if (tb >= 0f && tb <= 0.42f)
                    {
                        roarRingB.gameObject.SetActive(true);
                        float rb = Mathf.Clamp01(tb / 0.42f);
                        float s = Mathf.Lerp(0.7f, 5.0f, 1f - (1f - rb) * (1f - rb));
                        roarRingB.localPosition = new Vector3(0f, muzzleY, Mathf.Lerp(muzzleZ + 0.6f, muzzleZ + 5.8f, rb));
                        roarRingB.localScale = new Vector3(s, 0.8f, s);
                        SetColorBlock(roarRingBMr, mpb, new Color(1.0f, 0.14f, 0.06f, 0.92f * (1f - rb * rb)));
                    }
                    else
                    {
                        roarRingB.gameObject.SetActive(false);
                    }
                }

                // Luồng lửa chỉ bắt đầu phóng mạnh sau 0.06s khi đầu rồng đã hiện rõ & há to miệng!
                float openRamp = Mathf.Clamp01((t - 0.06f) / 0.12f);
                float reachRatio = Mathf.Clamp01((t - 0.06f) / 0.18f);
                float tailFade = (t < 0.70f) ? 1f : Mathf.Clamp01(1f - (t - 0.70f) / 0.18f);
                float pulse = 1f + Mathf.Sin(t * 42f) * 0.10f;
                float curLen = Mathf.Lerp(2f, beamLen, reachRatio);

                // Tách 3 tầng màu Hỏa Ngục độc bản (KHÔNG trùng triệu hồi): Trắng Vàng Nóng Chảy (lõi) -> Cam Lửa (giữa) -> Đỏ Huyết Sâu (vỏ ngoài)
                if (coreTube != null)
                {
                    float coreW = 0.86f * openRamp * pulse * tailFade;
                    coreTube.localScale = new Vector3(coreW, coreW, curLen);
                    SetColorBlock(coreMr, mpb, new Color(1.0f, 0.96f, 0.74f, 0.96f * openRamp * tailFade));
                }
                if (midTube != null)
                {
                    float midW = 1.56f * openRamp * pulse * Mathf.Lerp(0.70f, 1.0f, tailFade);
                    midTube.localScale = new Vector3(midW, midW, curLen + 0.2f);
                    SetColorBlock(midMr, mpb, new Color(1.0f, 0.56f, 0.08f, 0.78f * openRamp * tailFade));
                }
                if (outerTube != null)
                {
                    float outerW = 2.48f * openRamp * pulse * Mathf.Lerp(0.65f, 1.0f, tailFade);
                    outerTube.localScale = new Vector3(outerW, outerW, curLen + 0.45f);
                    SetColorBlock(outerMr, mpb, new Color(0.88f, 0.08f, 0.04f, 0.62f * openRamp * tailFade));
                }

                for (int i = 0; i < ringCount; i++)
                {
                    if (rings[i] == null) continue;
                    float prog = (ringOffsets[i] + t * 2.4f) % 1f;
                    float zPos = muzzleZ + prog * curLen;
                    float ringSize = Mathf.Lerp(1.15f, 2.75f, prog) * openRamp * tailFade;
                    rings[i].localPosition = new Vector3(0f, muzzleY, zPos);
                    rings[i].localScale = new Vector3(ringSize, 0.95f, ringSize);
                    Color rc = (i % 3 == 0) ? new Color(1.0f, 0.12f, 0.05f, 0.92f * (1f - prog * 0.35f) * openRamp * tailFade)
                             : (i % 3 == 1) ? new Color(0.92f, 0.86f, 0.80f, 0.82f * (1f - prog * 0.35f) * openRamp * tailFade)
                                            : new Color(1.0f, 0.62f, 0.10f, 0.90f * (1f - prog * 0.35f) * openRamp * tailFade);
                    SetColorBlock(ringMrs[i], mpb, rc);
                }

                for (int i = 0; i < sparkCount; i++)
                {
                    if (sparks[i] == null) continue;
                    sparkPos[i].z += sparkSpeeds[i] * dt;
                    if (sparkPos[i].z > curLen + muzzleZ) sparkPos[i].z = muzzleZ + 0.3f;
                    // Xoay nhẹ quanh trục luồng tia cho cảm giác xoắn ốc năng lượng
                    float swirlAng = dt * (i % 2 == 0 ? 4.2f : -4.2f);
                    float dx = sparkPos[i].x;
                    float dy = sparkPos[i].y - muzzleY;
                    sparkPos[i].x = dx * Mathf.Cos(swirlAng) - dy * Mathf.Sin(swirlAng);
                    sparkPos[i].y = muzzleY + dx * Mathf.Sin(swirlAng) + dy * Mathf.Cos(swirlAng);
                    sparks[i].localPosition = sparkPos[i];

                    Color sc = (i % 3 == 0) ? new Color(1.0f, 0.94f, 0.66f, 0.94f * openRamp * tailFade)
                             : (i % 3 == 1) ? new Color(1.0f, 0.56f, 0.08f, 0.94f * openRamp * tailFade)
                                            : new Color(1.0f, 0.12f, 0.05f, 0.94f * openRamp * tailFade);
                    SetColorBlock(sparkMrs[i], mpb, sc);
                }

                if (beamLight != null)
                    beamLight.intensity = 20f * headFade;

                yield return null;
            }

            if (beamLight != null)
            {
                _activeVfxLights = Mathf.Max(0, _activeVfxLights - 1);
                _instanceLights = Mathf.Max(0, _instanceLights - 1);
            }

            DestroyTransientRoot(root);
            _activeDragonBeams = Mathf.Max(0, _activeDragonBeams - 1);
            _instanceBeams = Mathf.Max(0, _instanceBeams - 1);
        }

        private void ApplyDragonBreathTickDamage(Vector3 beamOrigin, Vector3 flatDir, float beamLen, float halfWidth, float dmg)
        {
            float breathMult = EnsureStats() != null ? _stats.HiddenSkillDamageMultiplier : 1f;
            float scaledDmg = dmg * breathMult;
            float scaledBurn = 16f * breathMult;
            var enemies = ProceduralEnemy.ActiveEnemies;
            float halfWidthSq = halfWidth * halfWidth;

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
                StartCoroutine(AsuraGroundQuakeRoutine(origin, rot));
            else
                StartCoroutine(AsuraPunchArcRoutine(origin, rot, step));
        }

        private IEnumerator AsuraPunchArcRoutine(Vector3 origin, Quaternion rot, int step)
        {
            float roll = (step == 1) ? -22f : 22f;
            var root = new GameObject($"AsuraPunchArc_{step}");
            root.transform.position = origin;
            root.transform.rotation = rot * Quaternion.Euler(0f, 0f, roll);
            RegisterTransientRoot(root);

            var mpb = new MaterialPropertyBlock();
            Transform outerTr = CreateVfxObj("OuterArc", root.transform, Vector3.zero, Quaternion.identity,
                new Vector3(1.4f, 1.1f, 1.4f), _punchArcMesh, _sharedAddMat, out MeshRenderer outerMr);
            Transform innerTr = CreateVfxObj("InnerArc", root.transform, new Vector3(0f, 0.02f, 0.05f), Quaternion.identity,
                new Vector3(1.1f, 0.8f, 1.1f), _punchArcMesh, _sharedAddMat, out MeshRenderer innerMr);

            Vector3 fwd = rot * Vector3.forward;
            const float dur = 0.22f;
            float t = 0f;
            while (t < dur)
            {
                float dt = Time.deltaTime;
                t += dt;
                float r = Mathf.Clamp01(t / dur);
                float ease = 1f - (1f - r) * (1f - r);
                float fade = 1f - r * r;

                root.transform.position += fwd * (3.2f * dt);
                float sc = Mathf.Lerp(1.4f, 2.7f, ease);
                if (outerTr != null)
                {
                    outerTr.localScale = new Vector3(sc, Mathf.Lerp(1.2f, 0.55f, r), sc);
                    SetColorBlock(outerMr, mpb, new Color(1.0f, 0.24f, 0.06f, 0.90f * fade));
                }
                if (innerTr != null)
                {
                    innerTr.localScale = new Vector3(sc * 0.82f, Mathf.Lerp(0.95f, 0.45f, r), sc * 0.82f);
                    SetColorBlock(innerMr, mpb, new Color(1.0f, 0.85f, 0.35f, 0.95f * fade));
                }
                yield return null;
            }

            DestroyTransientRoot(root);
        }

        private IEnumerator AsuraGroundQuakeRoutine(Vector3 origin, Quaternion rot)
        {
            var root = new GameObject("AsuraGroundQuake3");
            root.transform.position = origin + Vector3.up * 0.08f;
            root.transform.rotation = rot;
            RegisterTransientRoot(root);

            var mpb = new MaterialPropertyBlock();
            Transform outerRing = CreateVfxObj("QuakeRingOuter", root.transform, Vector3.zero, Quaternion.identity,
                new Vector3(1.0f, 1.1f, 1.0f), _sonicRingMesh, _sharedAlphaMat, out MeshRenderer outerMr);
            Transform innerRing = CreateVfxObj("QuakeRingInner", root.transform, new Vector3(0f, 0.06f, 0f), Quaternion.identity,
                new Vector3(0.8f, 1.2f, 0.8f), _sonicRingMesh, _sharedAddMat, out MeshRenderer innerMr);

            const int spikeCount = 6;
            var spikes = new Transform[spikeCount];
            var spikeMrs = new MeshRenderer[spikeCount];
            var spikeBasePos = new Vector3[spikeCount];
            for (int i = 0; i < spikeCount; i++)
            {
                float ang = i * (360f / spikeCount) * Mathf.Deg2Rad;
                Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                spikeBasePos[i] = radial * 2.1f;
                spikes[i] = CreateVfxObj($"FlameSpike_{i}", root.transform, spikeBasePos[i],
                    Quaternion.LookRotation(radial) * Quaternion.Euler(24f, 0f, 0f),
                    new Vector3(0.32f, 0.3f, 0.32f), _unitCubeMesh, _sharedAddMat, out spikeMrs[i]);
            }

            const float dur = 0.40f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                float ease = 1f - Mathf.Pow(1f - r, 2.5f);
                float fade = 1f - r * r;

                if (outerRing != null)
                {
                    float s = Mathf.Lerp(1.0f, 4.3f, ease);
                    outerRing.localScale = new Vector3(s, Mathf.Lerp(1.2f, 0.3f, r), s);
                    SetColorBlock(outerMr, mpb, new Color(1.0f, 0.22f, 0.05f, 0.85f * fade));
                }
                if (innerRing != null)
                {
                    float s = Mathf.Lerp(0.8f, 3.6f, ease);
                    innerRing.localScale = new Vector3(s, Mathf.Lerp(1.3f, 0.35f, r), s);
                    SetColorBlock(innerMr, mpb, new Color(1.0f, 0.70f, 0.16f, 0.90f * fade));
                }

                float hFactor = (r < 0.30f) ? Mathf.Lerp(0.2f, 1.0f, r / 0.30f) : Mathf.Lerp(1.0f, 0.08f, (r - 0.30f) / 0.70f);
                for (int i = 0; i < spikeCount; i++)
                {
                    if (spikes[i] == null) continue;
                    float h = 2.0f * hFactor;
                    spikes[i].localPosition = spikeBasePos[i] * Mathf.Lerp(0.8f, 1.45f, ease) + Vector3.up * (h * 0.42f);
                    spikes[i].localScale = new Vector3(0.32f * (1f - r * 0.5f), h, 0.32f * (1f - r * 0.5f));
                    SetColorBlock(spikeMrs[i], mpb, new Color(1.0f, 0.35f, 0.08f, 0.88f * fade));
                }

                yield return null;
            }

            DestroyTransientRoot(root);
        }

        /// <summary>
        /// VFX Combo [J+K] Tu La Bộc Phá: 3 dư ảnh đỏ-đen dọc đường lướt + 2 vòng địa chấn + 8 cột gai lửa quanh điểm dậm đất.
        /// </summary>
        public void SpawnAsuraBurstDashVfx(Vector3 dashStart, Vector3 dashEnd, Vector3 slamCenter, float slamRadius, Action<float, float> shakeCallback)
        {
            EnsureSharedAssets();
            StartCoroutine(AsuraBurstDashVfxRoutine(dashStart, dashEnd, slamCenter, slamRadius, shakeCallback));
        }

        private IEnumerator AsuraBurstDashVfxRoutine(Vector3 dashStart, Vector3 dashEnd, Vector3 slamCenter, float slamRadius, Action<float, float> shakeCallback)
        {
            var root = new GameObject("AsuraBurstDashVFX");
            RegisterTransientRoot(root);

            var mpb = new MaterialPropertyBlock();
            Vector3 dashDelta = dashEnd - dashStart;
            float dashDist = Mathf.Max(0.5f, new Vector3(dashDelta.x, 0f, dashDelta.z).magnitude);
            Vector3 dashDir = dashDelta.sqrMagnitude > 0.001f ? dashDelta.normalized : Vector3.forward;
            Quaternion dashRot = Quaternion.LookRotation(new Vector3(dashDir.x, 0f, dashDir.z).sqrMagnitude > 0.001f
                ? new Vector3(dashDir.x, 0f, dashDir.z).normalized
                : Vector3.forward);

            // Dải lửa nối từ điểm xuất phát -> điểm dậm đất
            Transform trailRibbon = CreateVfxObj("DashTrailRibbon", root.transform, Vector3.Lerp(dashStart, dashEnd, 0.5f) + Vector3.up * 0.9f,
                dashRot, new Vector3(0.45f, 0.18f, dashDist), _unitCubeMesh, _sharedAddMat, out MeshRenderer ribbonMr);

            // 3 dư ảnh bóng mờ đỏ-đen
            float[] ghostTs = { 0.15f, 0.50f, 0.85f };
            var ghostMrs = new MeshRenderer[ghostTs.Length];
            var ghostRoots = new Transform[ghostTs.Length];
            for (int i = 0; i < ghostTs.Length; i++)
            {
                Vector3 gPos = Vector3.Lerp(dashStart, dashEnd, ghostTs[i]);
                ghostRoots[i] = CreateVfxObj($"AsuraGhost_{i}", root.transform, gPos + Vector3.up * 1.05f, dashRot,
                    new Vector3(0.68f, 1.55f, 0.42f), _unitCubeMesh, _sharedAlphaMat, out ghostMrs[i]);
            }

            // Vụ nổ địa chấn tại điểm dậm đất
            Vector3 groundSlamPos = slamCenter + Vector3.up * 0.10f;
            Transform burstSphere = CreateVfxObj("BurstCore", root.transform, groundSlamPos + Vector3.up * 0.45f, Quaternion.identity,
                Vector3.one * 0.8f, _unitSphereMesh, _sharedAddMat, out MeshRenderer sphereMr);
            Transform ringOuter = CreateVfxObj("SlamRingOuter", root.transform, groundSlamPos, Quaternion.identity,
                new Vector3(1.2f, 1.2f, 1.2f), _sonicRingMesh, _sharedAlphaMat, out MeshRenderer ringOuterMr);
            Transform ringInner = CreateVfxObj("SlamRingInner", root.transform, groundSlamPos + Vector3.up * 0.1f, Quaternion.identity,
                new Vector3(1.0f, 1.3f, 1.0f), _sonicRingMesh, _sharedAddMat, out MeshRenderer ringInnerMr);

            const int pillarCount = 8;
            var pillars = new Transform[pillarCount];
            var pillarMrs = new MeshRenderer[pillarCount];
            var pillarBase = new Vector3[pillarCount];
            for (int i = 0; i < pillarCount; i++)
            {
                float ang = i * (360f / pillarCount) * Mathf.Deg2Rad;
                Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                pillarBase[i] = groundSlamPos + radial * (slamRadius * 0.65f);
                pillars[i] = CreateVfxObj($"SlamPillar_{i}", root.transform, pillarBase[i],
                    Quaternion.LookRotation(radial) * Quaternion.Euler(18f, 0f, 0f),
                    new Vector3(0.45f, 0.4f, 0.45f), _unitCubeMesh, _sharedAddMat, out pillarMrs[i]);
            }

            shakeCallback?.Invoke(0.28f, 0.36f);

            const float dur = 0.48f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                float ease = 1f - Mathf.Pow(1f - r, 2.4f);
                float fade = 1f - r * r;

                float ghostAlpha = (t < 0.28f) ? Mathf.Clamp01(1f - t / 0.28f) * 0.75f : 0f;
                if (trailRibbon != null)
                {
                    if (ghostAlpha > 0f)
                        SetColorBlock(ribbonMr, mpb, new Color(1.0f, 0.25f, 0.08f, ghostAlpha));
                    else
                        trailRibbon.gameObject.SetActive(false);
                }

                for (int i = 0; i < ghostRoots.Length; i++)
                {
                    if (ghostRoots[i] == null) continue;
                    if (ghostAlpha > 0f)
                    {
                        float a = ghostAlpha * Mathf.Lerp(0.65f, 1.0f, i / (float)(ghostRoots.Length - 1));
                        SetColorBlock(ghostMrs[i], mpb, new Color(0.75f, 0.10f, 0.08f, a));
                    }
                    else
                    {
                        ghostRoots[i].gameObject.SetActive(false);
                    }
                }

                if (burstSphere != null)
                {
                    burstSphere.localScale = Vector3.one * Mathf.Lerp(0.8f, slamRadius * 0.75f, ease);
                    SetColorBlock(sphereMr, mpb, new Color(1.0f, 0.50f, 0.14f, 0.85f * (1f - Mathf.Min(1f, r * 1.4f))));
                }
                if (ringOuter != null)
                {
                    float s = Mathf.Lerp(1.2f, slamRadius * 1.15f, ease);
                    ringOuter.localScale = new Vector3(s, Mathf.Lerp(1.4f, 0.32f, r), s);
                    SetColorBlock(ringOuterMr, mpb, new Color(0.95f, 0.18f, 0.06f, 0.85f * fade));
                }
                if (ringInner != null)
                {
                    float s = Mathf.Lerp(1.0f, slamRadius * 0.92f, ease);
                    ringInner.localScale = new Vector3(s, Mathf.Lerp(1.5f, 0.40f, r), s);
                    SetColorBlock(ringInnerMr, mpb, new Color(1.0f, 0.72f, 0.18f, 0.92f * fade));
                }

                float hFactor = (r < 0.28f) ? Mathf.Lerp(0.15f, 1.0f, r / 0.28f) : Mathf.Lerp(1.0f, 0.05f, (r - 0.28f) / 0.72f);
                for (int i = 0; i < pillarCount; i++)
                {
                    if (pillars[i] == null) continue;
                    float h = 2.8f * hFactor;
                    pillars[i].position = pillarBase[i] + Vector3.up * (h * 0.44f);
                    pillars[i].localScale = new Vector3(0.45f * (1f - r * 0.45f), h, 0.45f * (1f - r * 0.45f));
                    SetColorBlock(pillarMrs[i], mpb, new Color(1.0f, 0.32f, 0.08f, 0.88f * fade));
                }

                yield return null;
            }

            DestroyTransientRoot(root);
        }

        #endregion

        #region Mũi Tên Chỉ Hướng 3D (Joystick Ngắm) & Sóng Thức Tỉnh Susanoo

        /// <summary>
        /// Hiển thị mũi tên chỉ hướng 3D ngay dưới chân nhân vật khi người chơi kéo Joystick chiêu thức (0 cấp phát rác mỗi frame).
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
                RegisterTransientRoot(_aimIndicatorRoot);

                CreateVfxObj("AimFootRing", _aimIndicatorRoot.transform, Vector3.zero, Quaternion.identity,
                    new Vector3(1.35f, 0.35f, 1.35f), _sonicRingMesh, _sharedAddMat, out _aimBaseRingMr);

                var pivotGo = new GameObject("AimDirPivot");
                pivotGo.transform.SetParent(_aimIndicatorRoot.transform, false);
                _aimDirPivot = pivotGo.transform;

                _aimShaftTr = CreateVfxObj("AimShaft", _aimDirPivot, new Vector3(0f, 0.02f, 3.6f), Quaternion.identity,
                    new Vector3(0.34f, 0.04f, 5.4f), _unitCubeMesh, _sharedAlphaMat, out _aimShaftMr);
                _aimHeadLTr = CreateVfxObj("AimHeadL", _aimDirPivot, new Vector3(-0.35f, 0.03f, 6.08f), Quaternion.Euler(0f, 40f, 0f),
                    new Vector3(0.28f, 0.045f, 1.15f), _unitCubeMesh, _sharedAddMat, out _aimHeadLMr);
                _aimHeadRTr = CreateVfxObj("AimHeadR", _aimDirPivot, new Vector3(0.35f, 0.03f, 6.08f), Quaternion.Euler(0f, -40f, 0f),
                    new Vector3(0.28f, 0.045f, 1.15f), _unitCubeMesh, _sharedAddMat, out _aimHeadRMr);
                _aimTipRingTr = CreateVfxObj("AimTipRing", _aimDirPivot, new Vector3(0f, 0.02f, 6.5f), Quaternion.identity,
                    new Vector3(0.55f, 0.35f, 0.55f), _sonicRingMesh, _sharedAddMat, out _aimTipRingMr);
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
            float shaftLen = Mathf.Max(0.8f, clampedLen - 0.8f);
            if (_aimShaftTr != null)
            {
                _aimShaftTr.localPosition = new Vector3(0f, 0.02f, 0.72f + shaftLen * 0.5f);
                _aimShaftTr.localScale = new Vector3(0.34f, 0.04f, shaftLen);
            }
            if (_aimHeadLTr != null) _aimHeadLTr.localPosition = new Vector3(-0.35f, 0.03f, clampedLen - 0.42f);
            if (_aimHeadRTr != null) _aimHeadRTr.localPosition = new Vector3(0.35f, 0.03f, clampedLen - 0.42f);
            if (_aimTipRingTr != null) _aimTipRingTr.localPosition = new Vector3(0f, 0.02f, clampedLen);

            if (_aimMpb == null) _aimMpb = new MaterialPropertyBlock();
            float pulse = 0.78f + 0.22f * Mathf.Sin(Time.time * 10f);
            Color shaftCol = new Color(primaryCol.r, primaryCol.g, primaryCol.b, 0.52f * pulse);
            Color brightCol = new Color(Mathf.Min(1f, primaryCol.r + 0.25f), Mathf.Min(1f, primaryCol.g + 0.25f), Mathf.Min(1f, primaryCol.b + 0.25f), 0.92f * pulse);

            SetColorBlock(_aimBaseRingMr, _aimMpb, brightCol);
            SetColorBlock(_aimShaftMr, _aimMpb, shaftCol);
            SetColorBlock(_aimHeadLMr, _aimMpb, brightCol);
            SetColorBlock(_aimHeadRMr, _aimMpb, brightCol);
            SetColorBlock(_aimTipRingMr, _aimMpb, brightCol);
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

            StartCoroutine(SusanooAwakeningWaveRoutine(origin, flatDir, shakeCallback));
        }

        private IEnumerator SusanooAwakeningWaveRoutine(Vector3 origin, Vector3 flatDir, Action<float, float> shakeCallback)
        {
            var root = new GameObject("SusanooAwakeningWave");
            root.transform.position = origin + Vector3.up * 0.12f;
            RegisterTransientRoot(root);

            var mpb = new MaterialPropertyBlock();
            Transform groundRing = CreateVfxObj("AwakenGroundRing", root.transform, Vector3.zero, Quaternion.identity,
                new Vector3(0.8f, 1.0f, 0.8f), _sonicRingMesh, _sharedAddMat, out MeshRenderer groundRingMr);

            Transform waveRoot = new GameObject("AwakenWaveBody").transform;
            waveRoot.SetParent(root.transform, false);
            waveRoot.localPosition = new Vector3(0f, 1.25f, 0.9f);
            waveRoot.rotation = Quaternion.LookRotation(flatDir, Vector3.up);

            Transform outerCrescent = CreateVfxObj("WaveOuter", waveRoot, Vector3.zero, Quaternion.identity,
                new Vector3(4.4f, 2.2f, 3.8f), _punchArcMesh, _sharedAlphaMat, out MeshRenderer outerMr);
            Transform innerCore = CreateVfxObj("WaveCore", waveRoot, new Vector3(0f, 0f, 0.08f), Quaternion.identity,
                new Vector3(3.6f, 1.6f, 3.0f), _punchArcMesh, _sharedAddMat, out MeshRenderer innerMr);

            shakeCallback?.Invoke(0.24f, 0.30f);

            var hitEnemies = new HashSet<ProceduralEnemy>();
            const float travelDist = 14f;
            const float dur = 0.42f;
            float t = 0f;

            while (t < dur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                float ease = 1f - (1f - r) * (1f - r);
                float fade = r < 0.70f ? 1f : Mathf.Clamp01(1f - (r - 0.70f) / 0.30f);

                if (groundRing != null)
                {
                    if (r <= 0.65f)
                    {
                        float rr = Mathf.Clamp01(r / 0.65f);
                        float gs = Mathf.Lerp(0.8f, 4.6f, 1f - (1f - rr) * (1f - rr));
                        groundRing.localScale = new Vector3(gs, Mathf.Lerp(1.1f, 0.25f, rr), gs);
                        SetColorBlock(groundRingMr, mpb, new Color(1.0f, 0.25f, 0.08f, 0.88f * (1f - rr * rr)));
                    }
                    else
                    {
                        groundRing.gameObject.SetActive(false);
                    }
                }

                Vector3 worldWavePos = origin + Vector3.up * 1.25f + flatDir * (0.9f + travelDist * ease);
                waveRoot.position = worldWavePos;

                float sc = Mathf.Lerp(0.85f, 1.18f, ease);
                if (outerCrescent != null)
                {
                    outerCrescent.localScale = new Vector3(4.4f * sc, 2.2f * (1f - r * 0.25f), 3.8f * sc);
                    SetColorBlock(outerMr, mpb, new Color(0.88f, 0.14f, 0.28f, 0.86f * fade));
                }
                if (innerCore != null)
                {
                    innerCore.localScale = new Vector3(3.6f * sc, 1.6f * (1f - r * 0.25f), 3.0f * sc);
                    SetColorBlock(innerMr, mpb, new Color(1.0f, 0.82f, 0.28f, 0.94f * fade));
                }

                var enemies = ProceduralEnemy.ActiveEnemies;
                for (int i = enemies.Count - 1; i >= 0; i--)
                {
                    var e = enemies[i];
                    if (e == null || e.IsDead || hitEnemies.Contains(e)) continue;
                    Vector3 diff = e.transform.position - worldWavePos;
                    if (Mathf.Abs(diff.y) > 4.5f) continue;
                    diff.y = 0f;
                    if (diff.sqrMagnitude <= 2.6f * 2.6f)
                    {
                        hitEnemies.Add(e);
                        float s1Mult = EnsureStats() != null ? _stats.Skill1DamageMultiplier : 1f;
                        e.TakeDamage(65f * s1Mult);
                        if (!e.IsDead)
                            e.ApplyBurn(3.5f, 12f * s1Mult);
                    }
                }

                yield return null;
            }

            DestroyTransientRoot(root);
        }

        #endregion

        #region Shared Procedural Meshes, Materials & Geometry Helpers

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

        private static void SetColorBlock(Renderer r, MaterialPropertyBlock mpb, Color col)
        {
            if (r == null) return;
            mpb.SetColor(BaseColorId, col);
            mpb.SetColor(ColorId, col);
            r.SetPropertyBlock(mpb);
        }

        private static Transform CreateVfxObj(string name, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 localScale, Mesh mesh, Material mat, out MeshRenderer mr)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go.transform;
        }

        private static void EnsureSharedAssets()
        {
            if (_unitCubeMesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _unitCubeMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                DestroyImmediate(tmp);
            }

            if (_unitSphereMesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _unitSphereMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                DestroyImmediate(tmp);
            }

            if (_sonicRingMesh == null)
                _sonicRingMesh = BuildSonicRingMesh();

            if (_beamConeMesh == null)
                _beamConeMesh = BuildBeamConeMesh();

            if (_punchArcMesh == null)
                _punchArcMesh = BuildPunchArcMesh();

            if (_dragonUpperCrimsonMesh == null)
                BuildDragonRoarHeadMeshes();

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (_sharedAlphaMat == null)
                _sharedAlphaMat = CreateSharedUnlitMat(unlit, false);
            if (_sharedAddMat == null)
                _sharedAddMat = CreateSharedUnlitMat(unlit, true);

            // Vật liệu 3D PBR ĐÚNG KHỐI (ZWrite On + Normal Map Vảy Rồng & Vàng Đồng) cho Đầu Rồng Gầm chiêu [J+K]
            if (_dragonHeadCrimsonLitMat == null || _dragonHeadGoldLitMat == null ||
                _dragonHeadJawLitMat == null || _dragonHeadBrightLitMat == null)
            {
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                _dragonHeadCrimsonLitMat = CreateDragonHeadLitMat(urpLit, new Color(0.72f, 0.10f, 0.08f), new Color(0.18f, 0.03f, 0.01f), 0.42f, 0.48f, PbrSurfaceKind.DragonScale);
                _dragonHeadGoldLitMat = CreateDragonHeadLitMat(urpLit, new Color(0.95f, 0.72f, 0.20f), new Color(0.32f, 0.20f, 0.04f), 0.80f, 0.60f, PbrSurfaceKind.ForgedMetal);
                _dragonHeadJawLitMat = CreateDragonHeadLitMat(urpLit, new Color(0.54f, 0.08f, 0.06f), new Color(0.12f, 0.02f, 0.01f), 0.38f, 0.44f, PbrSurfaceKind.DragonScale);
                _dragonHeadBrightLitMat = CreateDragonHeadLitMat(urpLit, new Color(1.0f, 0.96f, 0.65f), new Color(2.8f, 2.1f, 0.45f), 0f, 0.45f, PbrSurfaceKind.Auto);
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

        private static void AddPartToCombine(List<CombineInstance> list, Mesh cubeMesh, Vector3 localPos, Vector3 scale, Quaternion rot)
        {
            list.Add(new CombineInstance
            {
                mesh = cubeMesh,
                transform = Matrix4x4.TRS(localPos, rot, scale)
            });
        }

        private static Mesh BuildCombinedValidatedMesh(string meshName, List<CombineInstance> parts)
        {
            var mesh = new Mesh { name = meshName };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            Vector3[] verts = mesh.vertices;
            bool fixedAny = false;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                if (float.IsNaN(v.x) || float.IsInfinity(v.x) ||
                    float.IsNaN(v.y) || float.IsInfinity(v.y) ||
                    float.IsNaN(v.z) || float.IsInfinity(v.z))
                {
                    verts[i] = Vector3.zero;
                    fixedAny = true;
                }
            }
            if (fixedAny) mesh.vertices = verts;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void BuildDragonRoarHeadMeshes()
        {
            Mesh cube = _unitCubeMesh;
            var upperCrimson = new List<CombineInstance>(8);
            var upperGold = new List<CombineInstance>(20);
            var upperBright = new List<CombineInstance>(8);
            var lowerJaw = new List<CombineInstance>(4);
            var lowerFangs = new List<CombineInstance>(4);

            // 1. Sọ, sống mũi, mõm trên & giáp má vảy đỏ rực
            AddPartToCombine(upperCrimson, cube, new Vector3(0f, 0.14f, 0.02f), new Vector3(0.96f, 0.78f, 1.05f), Quaternion.identity);
            AddPartToCombine(upperCrimson, cube, new Vector3(0f, 0.24f, 0.74f), new Vector3(0.58f, 0.30f, 0.88f), Quaternion.identity);
            AddPartToCombine(upperCrimson, cube, new Vector3(0f, 0.06f, 0.86f), new Vector3(0.74f, 0.38f, 0.92f), Quaternion.identity);
            AddPartToCombine(upperCrimson, cube, new Vector3(0f, 0.22f, 1.24f), new Vector3(0.48f, 0.28f, 0.30f), Quaternion.Euler(-18f, 0f, 0f));
            AddPartToCombine(upperCrimson, cube, new Vector3(-0.52f, 0.04f, 0.22f), new Vector3(0.22f, 0.42f, 0.78f), Quaternion.Euler(0f, -14f, 0f));
            AddPartToCombine(upperCrimson, cube, new Vector3(0.52f, 0.04f, 0.22f), new Vector3(0.22f, 0.42f, 0.78f), Quaternion.Euler(0f, 14f, 0f));

            // 2. Sừng hươu 2 nhánh, lông mày rồng, râu uốn & bờm lửa 8 tia
            AddPartToCombine(upperGold, cube, new Vector3(-0.34f, 0.74f, -0.32f), new Vector3(0.14f, 0.88f, 0.14f), Quaternion.Euler(-42f, 0f, 20f));
            AddPartToCombine(upperGold, cube, new Vector3(-0.58f, 1.02f, -0.64f), new Vector3(0.10f, 0.56f, 0.10f), Quaternion.Euler(-22f, 0f, 42f));
            AddPartToCombine(upperGold, cube, new Vector3(0.34f, 0.74f, -0.32f), new Vector3(0.14f, 0.88f, 0.14f), Quaternion.Euler(-42f, 0f, -20f));
            AddPartToCombine(upperGold, cube, new Vector3(0.58f, 1.02f, -0.64f), new Vector3(0.10f, 0.56f, 0.10f), Quaternion.Euler(-22f, 0f, -42f));

            AddPartToCombine(upperGold, cube, new Vector3(-0.40f, 0.44f, 0.44f), new Vector3(0.24f, 0.12f, 0.54f), Quaternion.Euler(-12f, -10f, 16f));
            AddPartToCombine(upperGold, cube, new Vector3(0.40f, 0.44f, 0.44f), new Vector3(0.24f, 0.12f, 0.54f), Quaternion.Euler(-12f, 10f, -16f));

            AddPartToCombine(upperGold, cube, new Vector3(-0.62f, -0.02f, 1.06f), new Vector3(0.68f, 0.07f, 0.07f), Quaternion.Euler(0f, 32f, -12f));
            AddPartToCombine(upperGold, cube, new Vector3(-1.08f, -0.14f, 0.74f), new Vector3(0.58f, 0.06f, 0.06f), Quaternion.Euler(0f, 68f, -24f));
            AddPartToCombine(upperGold, cube, new Vector3(0.62f, -0.02f, 1.06f), new Vector3(0.68f, 0.07f, 0.07f), Quaternion.Euler(0f, -32f, 12f));
            AddPartToCombine(upperGold, cube, new Vector3(1.08f, -0.14f, 0.74f), new Vector3(0.58f, 0.06f, 0.06f), Quaternion.Euler(0f, -68f, 24f));

            for (int m = 0; m < 8; m++)
            {
                float a = m * 45f * Mathf.Deg2Rad;
                AddPartToCombine(upperGold, cube,
                    new Vector3(Mathf.Cos(a) * 0.62f, Mathf.Sin(a) * 0.56f + 0.08f, -0.56f),
                    new Vector3(0.26f, 0.26f, 0.76f),
                    Quaternion.Euler(-Mathf.Sin(a) * 24f, Mathf.Cos(a) * 24f, 0f));
            }

            // 3. Mắt phát sáng & 4 răng nanh trên
            AddPartToCombine(upperBright, cube, new Vector3(-0.46f, 0.26f, 0.46f), new Vector3(0.16f, 0.18f, 0.24f), Quaternion.identity);
            AddPartToCombine(upperBright, cube, new Vector3(0.46f, 0.26f, 0.46f), new Vector3(0.16f, 0.18f, 0.24f), Quaternion.identity);
            AddPartToCombine(upperBright, cube, new Vector3(-0.20f, 0.26f, 1.24f), new Vector3(0.10f, 0.10f, 0.14f), Quaternion.identity);
            AddPartToCombine(upperBright, cube, new Vector3(0.20f, 0.26f, 1.24f), new Vector3(0.10f, 0.10f, 0.14f), Quaternion.identity);
            AddPartToCombine(upperBright, cube, new Vector3(-0.26f, -0.16f, 1.16f), new Vector3(0.11f, 0.28f, 0.11f), Quaternion.Euler(14f, 0f, 0f));
            AddPartToCombine(upperBright, cube, new Vector3(0.26f, -0.16f, 1.16f), new Vector3(0.11f, 0.28f, 0.11f), Quaternion.Euler(14f, 0f, 0f));
            AddPartToCombine(upperBright, cube, new Vector3(-0.31f, -0.13f, 0.82f), new Vector3(0.10f, 0.22f, 0.10f), Quaternion.identity);
            AddPartToCombine(upperBright, cube, new Vector3(0.31f, -0.13f, 0.82f), new Vector3(0.10f, 0.22f, 0.10f), Quaternion.identity);

            // 4. Hàm dưới tách rời khớp để há miệng gầm
            AddPartToCombine(lowerJaw, cube, new Vector3(0f, -0.10f, 0.48f), new Vector3(0.64f, 0.22f, 0.96f), Quaternion.identity);
            AddPartToCombine(lowerJaw, cube, new Vector3(0f, -0.14f, 0.94f), new Vector3(0.44f, 0.18f, 0.28f), Quaternion.Euler(14f, 0f, 0f));
            AddPartToCombine(lowerJaw, cube, new Vector3(0f, -0.26f, 0.56f), new Vector3(0.30f, 0.16f, 0.56f), Quaternion.Euler(18f, 0f, 0f));

            // 5. 4 răng nanh hàm dưới chỉa ngược lên
            AddPartToCombine(lowerFangs, cube, new Vector3(-0.22f, 0.08f, 0.90f), new Vector3(0.10f, 0.24f, 0.10f), Quaternion.Euler(-12f, 0f, 0f));
            AddPartToCombine(lowerFangs, cube, new Vector3(0.22f, 0.08f, 0.90f), new Vector3(0.10f, 0.24f, 0.10f), Quaternion.Euler(-12f, 0f, 0f));
            AddPartToCombine(lowerFangs, cube, new Vector3(-0.26f, 0.06f, 0.58f), new Vector3(0.09f, 0.19f, 0.09f), Quaternion.identity);
            AddPartToCombine(lowerFangs, cube, new Vector3(0.26f, 0.06f, 0.58f), new Vector3(0.09f, 0.19f, 0.09f), Quaternion.identity);

            _dragonUpperCrimsonMesh = BuildCombinedValidatedMesh("RoarDragonUpperCrimsonMesh", upperCrimson);
            _dragonUpperGoldMesh = BuildCombinedValidatedMesh("RoarDragonUpperGoldMesh", upperGold);
            _dragonUpperBrightMesh = BuildCombinedValidatedMesh("RoarDragonUpperBrightMesh", upperBright);
            _dragonLowerJawMesh = BuildCombinedValidatedMesh("RoarDragonLowerJawMesh", lowerJaw);
            _dragonLowerFangsMesh = BuildCombinedValidatedMesh("RoarDragonLowerFangsMesh", lowerFangs);
        }

        private static Mesh BuildSonicRingMesh()
        {
            const int segs = 24;
            var verts = new Vector3[(segs + 1) * 4];
            var tris = new int[segs * 24];

            for (int i = 0; i <= segs; i++)
            {
                float theta = (i == segs) ? 0f : (i / (float)segs) * Mathf.PI * 2f;
                Vector3 radDir = new Vector3(Mathf.Sin(theta), 0f, Mathf.Cos(theta));
                const float outerR = 1.0f;
                const float innerR = 0.58f;
                const float midR = 0.80f;
                const float halfY = 0.06f;

                int vi = i * 4;
                verts[vi + 0] = radDir * outerR;
                verts[vi + 1] = radDir * midR + Vector3.up * halfY;
                verts[vi + 2] = radDir * innerR;
                verts[vi + 3] = radDir * midR - Vector3.up * halfY;
            }

            int ti = 0;
            for (int i = 0; i < segs; i++)
            {
                int a = i * 4;
                int b = (i + 1) * 4;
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

            return CreateValidatedMesh("AirStepSonicRingMesh", verts, tris);
        }

        private static Mesh BuildBeamConeMesh()
        {
            const int segs = 16;
            var verts = new Vector3[(segs + 1) * 2];
            var tris = new int[segs * 6];

            const float startR = 0.36f;
            const float endR = 0.56f;

            for (int i = 0; i <= segs; i++)
            {
                float theta = (i == segs) ? 0f : (i / (float)segs) * Mathf.PI * 2f;
                float cx = Mathf.Cos(theta);
                float cy = Mathf.Sin(theta);

                int vi = i * 2;
                verts[vi + 0] = new Vector3(cx * startR, cy * startR, 0f);
                verts[vi + 1] = new Vector3(cx * endR, cy * endR, 1f);
            }

            int ti = 0;
            for (int i = 0; i < segs; i++)
            {
                int a = i * 2;
                int b = (i + 1) * 2;
                tris[ti++] = a + 0;
                tris[ti++] = b + 0;
                tris[ti++] = b + 1;

                tris[ti++] = a + 0;
                tris[ti++] = b + 1;
                tris[ti++] = a + 1;
            }

            return CreateValidatedMesh("DragonBreathBeamConeMesh", verts, tris);
        }

        private static Mesh BuildPunchArcMesh()
        {
            const int segs = 14;
            const float totalDeg = 120f;
            float halfRad = (totalDeg * 0.5f) * Mathf.Deg2Rad;

            var verts = new Vector3[(segs + 1) * 4];
            var tris = new int[segs * 24];

            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                float theta = Mathf.Lerp(-halfRad, halfRad, t);
                float sinVal = (i == 0 || i == segs) ? 0f : Mathf.Clamp01(Mathf.Sin(t * Mathf.PI));
                float taper = sinVal > 0.0001f ? Mathf.Pow(sinVal, 0.72f) : 0f;

                Vector3 radDir = new Vector3(Mathf.Sin(theta), 0f, Mathf.Cos(theta));
                const float outerR = 1.0f;
                float width = 0.46f * taper;
                float halfY = 0.09f * taper;

                int vi = i * 4;
                verts[vi + 0] = radDir * outerR;
                verts[vi + 1] = radDir * (outerR - width * 0.36f) + Vector3.up * halfY;
                verts[vi + 2] = radDir * (outerR - width);
                verts[vi + 3] = radDir * (outerR - width * 0.36f) - Vector3.up * halfY;
            }

            int ti = 0;
            for (int i = 0; i < segs; i++)
            {
                int a = i * 4;
                int b = (i + 1) * 4;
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

            return CreateValidatedMesh("AsuraPunchArcMesh", verts, tris);
        }

        private static Mesh CreateValidatedMesh(string meshName, Vector3[] verts, int[] tris)
        {
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                if (float.IsNaN(v.x) || float.IsInfinity(v.x) ||
                    float.IsNaN(v.y) || float.IsInfinity(v.y) ||
                    float.IsNaN(v.z) || float.IsInfinity(v.z))
                {
                    verts[i] = Vector3.zero;
                }
            }

            var mesh = new Mesh { name = meshName };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Material CreateSharedUnlitMat(Shader shader, bool additive)
        {
            var mat = new Material(shader);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetInt("_Cull", (int)CullMode.Off);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent + (additive ? 1 : 0);
            mat.SetColor(BaseColorId, Color.white);
            mat.color = Color.white;
            return mat;
        }

        #endregion
    }
}
