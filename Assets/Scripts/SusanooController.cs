using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Shaderwing.Procedural;

namespace Shaderwing
{
    /// <summary>
    /// Triệu hồi Quỷ Thức Tỉnh (Susanoo) bán trong suốt rực lửa:
    /// - Giải phẫu Cổ - Vai - Gáy đầy đủ: cổ gáy, cơ cầu vai, giáp gáy, khớp giáp vai tách biệt, cánh tay 2 đốt + khuỷu tay.
    /// - Chém lần 1: vung tay/kiếm trái + xoay thân, vai, khuỷu tay và cổ/đầu bù trừ giữ ánh nhìn khóa mục tiêu.
    /// - Chém lần 2: vung tay/kiếm phải + xoay thân, vai, khuỷu tay và cổ/đầu bù trừ giữ ánh nhìn khóa mục tiêu.
    /// - Chém + Chiêu 1: bổ 2 thanh kiếm phóng ra 1 ngọn lửa dài (~24m) thiêu đốt & gây hiệu ứng cháy trên quái.
    /// - Tối ưu FPS: dùng Mesh chia sẻ, Material chia sẻ + MaterialPropertyBlock (0 leak material, Shadow Off).
    /// </summary>
    public class SusanooController : MonoBehaviour
    {
        public bool IsActive { get; private set; }
        public static bool IsAnySusanooActive { get; private set; }

        private GameObject _susanooRoot;
        private Transform _upperBodyPivot;
        private Transform _neckPivot;
        private Transform _headPivot;

        private Transform _leftClaviclePivot;
        private Transform _rightClaviclePivot;
        private Transform _leftArmPivot;
        private Transform _rightArmPivot;
        private Transform _leftForearmPivot;
        private Transform _rightForearmPivot;
        private Transform _leftBladeTip;
        private Transform _rightBladeTip;
        private Transform _leftWingPivot;
        private Transform _rightWingPivot;
        private Transform _backHaloTr;
        private Transform _chestSealTr;
        private PlayerStats _stats;
        private float _activeTimer;

        private Coroutine _comboCo;
        private Coroutine _leftSwingCo;
        private Coroutine _rightSwingCo;
        private Coroutine _longFlameSlashCo;
        private int _bodyControlSeq;

        private readonly List<GameObject> _transientVfxRoots = new List<GameObject>();
        private int _instanceActiveWaves;
        private int _instanceActiveLights;

        // Tài nguyên VFX & Mesh chi tiết dùng chung giữa mọi Susanoo
        private static Mesh _crescentSlashMesh;
        private static Mesh _flameBladeMesh;
        private static Mesh _flamePillarMesh;
        private static Mesh _unitCubeMesh;
        private static Mesh _curvedTalonMesh;
        private static Mesh _odachiBladeMesh;
        private static Mesh _ribArchMesh;
        private static Mesh _hollowRingMesh;
        private static Material _sharedSlashAlphaMat;
        private static Material _sharedSlashAddMat;
        private static Shader _particleShader;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private static int _activeFlameWaves;
        private static int _activeSlashLights;
        private const int MaxActiveFlameWaves = 10;
        private const int MaxActiveSlashLights = 4;

        private struct FlameSegmentVisual
        {
            public Transform Root;
            public MeshRenderer OuterRenderer;
            public MeshRenderer CoreRenderer;
            public MeshRenderer SideRenderer;
            public MeshRenderer GroundRenderer;
            public Transform EmberTransform;
            public MeshRenderer EmberRenderer;
            public float BaseHeight;
            public float BaseWidth;
            public float Phase;
            public float SpawnTime;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticSusanooResources()
        {
            _crescentSlashMesh = null;
            _flameBladeMesh = null;
            _flamePillarMesh = null;
            _unitCubeMesh = null;
            _curvedTalonMesh = null;
            _odachiBladeMesh = null;
            _ribArchMesh = null;
            _hollowRingMesh = null;
            _sharedSlashAlphaMat = null;
            _sharedSlashAddMat = null;
            _particleShader = null;
            _activeFlameWaves = 0;
            _activeSlashLights = 0;
            IsAnySusanooActive = false;
        }

        private PlayerStats EnsureStats()
        {
            if (_stats == null) _stats = GetComponent<PlayerStats>();
            return _stats;
        }

        public void Activate(float duration = 15f)
        {
            if (_susanooRoot == null)
                BuildSusanooMesh();

            StopArmAndBodyCoroutines();
            ResetRigPose();

            var st = EnsureStats();
            float bonusDur = st != null ? st.skill2Level * 1.5f : 0f;

            _susanooRoot.SetActive(true);
            IsActive = true;
            IsAnySusanooActive = true;
            _activeTimer = duration + bonusDur;

            if (st != null)
                st.SetSusanooBuff(true);
        }

        public void Deactivate()
        {
            StopArmAndBodyCoroutines();
            ResetRigPose();
            IsActive = false;
            IsAnySusanooActive = false;
            if (_susanooRoot != null) _susanooRoot.SetActive(false);
            if (EnsureStats() != null) _stats.SetSusanooBuff(false);
        }

        private void OnDisable()
        {
            if (IsActive)
            {
                IsActive = false;
                IsAnySusanooActive = false;
            }
            if (_stats != null && _stats.isSusanooBuffActive)
                _stats.SetSusanooBuff(false);
        }

        private void Update()
        {
            if (!IsActive) return;

            _activeTimer -= Time.deltaTime;
            if (_activeTimer <= 0f)
            {
                Deactivate();
                return;
            }

            float t = Time.time;
            float dt = Time.deltaTime;
            if (_susanooRoot != null)
            {
                // Thân Susanoo bay lơ lửng nhấp nhô lên xuống rõ ràng, uy nghi
                float bob = Mathf.Sin(t * 2.4f) * 0.30f;
                _susanooRoot.transform.localPosition = new Vector3(0f, 0.76f + bob, -1.22f);
            }

            // Vòng Hào Quang Chiến Thần sau lưng & Lõi Ấn ngực xoay liên tục
            if (_backHaloTr != null)
                _backHaloTr.Rotate(0f, 38f * dt, 0f, Space.Self);
            if (_chestSealTr != null)
                _chestSealTr.Rotate(0f, 0f, -65f * dt, Space.Self);

            // Nhịp thở tự nhiên của thân + Đôi cánh Hắc Hỏa sau lưng
            float breath = Mathf.Sin(t * 2.4f);
            if (_leftWingPivot != null)
                _leftWingPivot.localRotation = Quaternion.Euler(6f, -22f - breath * 5.5f, 12f + breath * 3.5f);
            if (_rightWingPivot != null)
                _rightWingPivot.localRotation = Quaternion.Euler(6f, 22f + breath * 5.5f, -12f - breath * 3.5f);
            if (_longFlameSlashCo == null)
            {
                if (_leftSwingCo == null && _rightSwingCo == null)
                {
                    if (_upperBodyPivot != null)
                        _upperBodyPivot.localRotation = Quaternion.Slerp(_upperBodyPivot.localRotation, Quaternion.Euler(breath * 2.2f, 0f, 0f), 8f * dt);
                    if (_neckPivot != null)
                        _neckPivot.localRotation = Quaternion.Slerp(_neckPivot.localRotation, Quaternion.Euler(-breath * 1.4f, 0f, 0f), 8f * dt);
                    if (_headPivot != null)
                        _headPivot.localRotation = Quaternion.Slerp(_headPivot.localRotation, Quaternion.Euler(-breath * 1.2f, 0f, 0f), 8f * dt);
                }

                if (_leftSwingCo == null)
                    UpdateIdleArmBreath(_leftClaviclePivot, _leftArmPivot, _leftForearmPivot, -1f, breath, dt);

                if (_rightSwingCo == null)
                    UpdateIdleArmBreath(_rightClaviclePivot, _rightArmPivot, _rightForearmPivot, 1f, breath, dt);
            }
        }

        private void UpdateIdleArmBreath(Transform clavicle, Transform arm, Transform forearm, float sideDir, float breath, float dt)
        {
            if (clavicle != null)
                clavicle.localRotation = Quaternion.Slerp(clavicle.localRotation, GetIdleClavicleRot(sideDir) * Quaternion.Euler(0f, 0f, -sideDir * breath * 1.8f), 8f * dt);
            if (arm != null)
                arm.localRotation = Quaternion.Slerp(arm.localRotation, GetIdleUpperArmRot(sideDir) * Quaternion.Euler(breath * 2.5f, 0f, 0f), 8f * dt);
            if (forearm != null)
                forearm.localRotation = Quaternion.Slerp(forearm.localRotation, GetIdleForearmRot(sideDir) * Quaternion.Euler(breath * 2.0f, 0f, 0f), 8f * dt);
        }

        private void OnDestroy()
        {
            if (_instanceActiveWaves > 0)
            {
                _activeFlameWaves = Mathf.Max(0, _activeFlameWaves - _instanceActiveWaves);
                _instanceActiveWaves = 0;
            }
            if (_instanceActiveLights > 0)
            {
                _activeSlashLights = Mathf.Max(0, _activeSlashLights - _instanceActiveLights);
                _instanceActiveLights = 0;
            }

            for (int i = 0; i < _transientVfxRoots.Count; i++)
            {
                if (_transientVfxRoots[i] != null)
                    Destroy(_transientVfxRoots[i]);
            }
            _transientVfxRoots.Clear();
        }

        public void SwingLeftSword()
        {
            if (!IsActive || _leftArmPivot == null) return;
            if (_longFlameSlashCo != null)
            {
                StopCoroutine(_longFlameSlashCo);
                _longFlameSlashCo = null;
            }
            if (_leftSwingCo != null) StopCoroutine(_leftSwingCo);
            int mySeq = ++_bodyControlSeq;
            _leftSwingCo = StartCoroutine(SwingRoutine(_leftClaviclePivot, _leftArmPivot, _leftForearmPivot, _rightClaviclePivot, _leftBladeTip, -1f, mySeq));
        }

        public void SwingRightSword()
        {
            if (!IsActive || _rightArmPivot == null) return;
            if (_longFlameSlashCo != null)
            {
                StopCoroutine(_longFlameSlashCo);
                _longFlameSlashCo = null;
            }
            if (_rightSwingCo != null) StopCoroutine(_rightSwingCo);
            int mySeq = ++_bodyControlSeq;
            _rightSwingCo = StartCoroutine(SwingRoutine(_rightClaviclePivot, _rightArmPivot, _rightForearmPivot, _leftClaviclePivot, _rightBladeTip, 1f, mySeq));
        }

        /// <summary>
        /// Chiêu kết hợp Chém + Chiêu 1: Susanoo giơ 2 kiếm tụ hỏa rồi bổ mạnh phóng ra 1 ngọn lửa dài (~24m).
        /// </summary>
        public void SwingLongFlameSlash(Vector3 origin, Vector3 forward, Action<Vector3, float, float> onAreaDamage = null)
        {
            if (!IsActive) return;

            Vector3 flatFwd = forward;
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude < 0.001f)
            {
                flatFwd = transform.forward;
                flatFwd.y = 0f;
            }
            flatFwd = flatFwd.sqrMagnitude > 0.001f ? flatFwd.normalized : Vector3.forward;

            StopArmAndBodyCoroutines();
            int mySeq = ++_bodyControlSeq;
            _longFlameSlashCo = StartCoroutine(LongFlameSlashAnimRoutine(origin, flatFwd, mySeq, onAreaDamage));
        }

        /// <summary>
        /// Chém 2 tay hình dấu X: tay trái chém chéo trước, 0.16s sau tay phải chém chéo bồi theo (giữ cho Asura cũ).
        /// </summary>
        public void SwingLeftThenRightCombo()
        {
            if (!IsActive) return;
            if (_comboCo != null) StopCoroutine(_comboCo);
            _comboCo = StartCoroutine(LeftThenRightRoutine());
        }

        // Giữ tương thích với AsuraPlayerController cũ
        public void SwingCrossSwords()
        {
            SwingLeftThenRightCombo();
        }

        private static Quaternion GetIdleClavicleRot(float sideDir) => Quaternion.Euler(0f, -sideDir * 6f, -sideDir * 3f);
        private static Quaternion GetIdleUpperArmRot(float sideDir) => Quaternion.Euler(-22f, sideDir * 10f, sideDir * 12f);
        private static Quaternion GetIdleForearmRot(float sideDir) => Quaternion.Euler(-40f, -sideDir * 10f, -sideDir * 8f);

        private void StopArmAndBodyCoroutines()
        {
            if (_comboCo != null) { StopCoroutine(_comboCo); _comboCo = null; }
            if (_leftSwingCo != null) { StopCoroutine(_leftSwingCo); _leftSwingCo = null; }
            if (_rightSwingCo != null) { StopCoroutine(_rightSwingCo); _rightSwingCo = null; }
            if (_longFlameSlashCo != null) { StopCoroutine(_longFlameSlashCo); _longFlameSlashCo = null; }
        }

        private void ResetRigPose()
        {
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            if (_neckPivot != null) _neckPivot.localRotation = Quaternion.identity;
            if (_headPivot != null) _headPivot.localRotation = Quaternion.identity;

            if (_leftClaviclePivot != null) _leftClaviclePivot.localRotation = GetIdleClavicleRot(-1f);
            if (_rightClaviclePivot != null) _rightClaviclePivot.localRotation = GetIdleClavicleRot(1f);
            if (_leftArmPivot != null) _leftArmPivot.localRotation = GetIdleUpperArmRot(-1f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = GetIdleUpperArmRot(1f);
            if (_leftForearmPivot != null) _leftForearmPivot.localRotation = GetIdleForearmRot(-1f);
            if (_rightForearmPivot != null) _rightForearmPivot.localRotation = GetIdleForearmRot(1f);
        }

        private IEnumerator LeftThenRightRoutine()
        {
            SwingLeftSword();
            yield return new WaitForSeconds(0.16f);
            SwingRightSword();
            _comboCo = null;
        }

        private IEnumerator SwingRoutine(
            Transform clavicle, Transform arm, Transform forearm, Transform offClavicle,
            Transform bladeTip, float sideDir, int mySeq)
        {
            // Chém 1 tay chuẩn giải phẫu Cổ - Vai - Gáy & khuỷu tay 2 đốt:
            // sideDir = -1 (tay trái): vai nhấc & kéo lùi -> bắp tay + khuỷu tay quét chéo trước ngực từ trái sang phải-dưới
            // sideDir = +1 (tay phải): vai nhấc & kéo lùi -> bắp tay + khuỷu tay quét chéo trước ngực từ phải sang trái-dưới
            // Cổ & Đầu xoay BÙ TRỪ ngược chiều xoay thân để đầu không gãy cổ và ánh mắt luôn khóa thẳng mục tiêu!

            Quaternion clavInit = clavicle != null ? clavicle.localRotation : GetIdleClavicleRot(sideDir);
            Quaternion armInit = arm != null ? arm.localRotation : GetIdleUpperArmRot(sideDir);
            Quaternion foreInit = forearm != null ? forearm.localRotation : GetIdleForearmRot(sideDir);
            Quaternion offClavInit = offClavicle != null ? offClavicle.localRotation : GetIdleClavicleRot(-sideDir);
            Quaternion bodyInit = _upperBodyPivot != null ? _upperBodyPivot.localRotation : Quaternion.identity;
            Quaternion neckInit = _neckPivot != null ? _neckPivot.localRotation : Quaternion.identity;
            Quaternion headInit = _headPivot != null ? _headPivot.localRotation : Quaternion.identity;

            Quaternion clavWindup = Quaternion.Euler(0f, sideDir * 18f, sideDir * 16f);
            Quaternion armWindup = Quaternion.Euler(-92f, sideDir * 44f, sideDir * 24f);
            Quaternion foreWindup = Quaternion.Euler(-48f, 0f, sideDir * 12f);
            Quaternion offClavWindup = Quaternion.Euler(0f, -sideDir * 10f, -sideDir * 4f);
            Quaternion bodyWindup = Quaternion.Euler(-7f, sideDir * 22f, -sideDir * 5f);
            Quaternion neckWindup = Quaternion.Euler(4f, -sideDir * 8f, sideDir * 2f);
            Quaternion headWindup = Quaternion.Euler(3f, -sideDir * 9f, sideDir * 2f);

            Quaternion clavEnd = Quaternion.Euler(-6f, -sideDir * 20f, -sideDir * 8f);
            Quaternion armEnd = Quaternion.Euler(-32f, -sideDir * 52f, -sideDir * 20f);
            Quaternion foreEnd = Quaternion.Euler(-8f, -sideDir * 16f, -sideDir * 10f);
            Quaternion offClavEnd = Quaternion.Euler(0f, sideDir * 10f, sideDir * 5f);
            Quaternion bodyEnd = Quaternion.Euler(13f, -sideDir * 24f, sideDir * 5f);
            Quaternion neckEnd = Quaternion.Euler(-5f, sideDir * 9f, -sideDir * 2f);
            Quaternion headEnd = Quaternion.Euler(-5f, sideDir * 10f, -sideDir * 2f);

            // Pha 1: Lấy đà kéo vai & co khuỷu tay (0.08s)
            ProceduralSfxManager.PlayAsuraFist(true);
            float windupDur = 0.08f;
            float w = 0f;
            while (w < windupDur)
            {
                w += Time.deltaTime;
                float wt = Mathf.Clamp01(w / windupDur);
                float easeW = wt * wt;

                if (clavicle != null) clavicle.localRotation = Quaternion.Slerp(clavInit, clavWindup, easeW);
                if (arm != null) arm.localRotation = Quaternion.Slerp(armInit, armWindup, easeW);
                if (forearm != null) forearm.localRotation = Quaternion.Slerp(foreInit, foreWindup, easeW);
                if (mySeq == _bodyControlSeq)
                {
                    if (offClavicle != null) offClavicle.localRotation = Quaternion.Slerp(offClavInit, offClavWindup, easeW);
                    if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(bodyInit, bodyWindup, easeW);
                    if (_neckPivot != null) _neckPivot.localRotation = Quaternion.Slerp(neckInit, neckWindup, easeW);
                    if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(headInit, headWindup, easeW);
                }
                yield return null;
            }

            // Pha 2: Quất kiếm dứt khoát & bung khuỷu tay (0.19s)
            float cleaveDur = 0.19f;
            float elapsed = 0f;
            float vfxAccum = 0f;
            bool spawnedArc = false;

            while (elapsed < cleaveDur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / cleaveDur);
                float ease = 1f - Mathf.Pow(Mathf.Max(0f, 1f - t), 3f);

                if (clavicle != null) clavicle.localRotation = Quaternion.Slerp(clavWindup, clavEnd, ease);
                if (arm != null) arm.localRotation = Quaternion.Slerp(armWindup, armEnd, ease);
                if (forearm != null) forearm.localRotation = Quaternion.Slerp(foreWindup, foreEnd, ease);
                if (mySeq == _bodyControlSeq)
                {
                    if (offClavicle != null) offClavicle.localRotation = Quaternion.Slerp(offClavWindup, offClavEnd, ease);
                    if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(bodyWindup, bodyEnd, ease);
                    if (_neckPivot != null) _neckPivot.localRotation = Quaternion.Slerp(neckWindup, neckEnd, ease);
                    if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(headWindup, headEnd, ease);
                }

                if (!spawnedArc && t >= 0.18f)
                {
                    spawnedArc = true;
                    StartCoroutine(SpawnDirectionalSlashArcVFX(sideDir));
                }

                vfxAccum += Time.deltaTime;
                if (bladeTip != null && vfxAccum >= 0.030f)
                {
                    vfxAccum = 0f;
                    Quaternion sparkRot = transform.rotation * Quaternion.Euler(0f, -sideDir * Mathf.Lerp(-35f, 45f, ease), -sideDir * 34f);
                    StartCoroutine(SpawnBladeTipSparkVFX(bladeTip.position, sparkRot, sideDir, 0.34f));
                }

                yield return null;
            }

            // Pha 3: Thu vai, cánh tay, khuỷu tay & cổ về tư thế thủ chiến đấu mượt mà
            float retDur = 0.28f;
            float ret = 0f;
            Quaternion clavIdle = GetIdleClavicleRot(sideDir);
            Quaternion armIdle = GetIdleUpperArmRot(sideDir);
            Quaternion foreIdle = GetIdleForearmRot(sideDir);
            Quaternion offClavIdle = GetIdleClavicleRot(-sideDir);

            Quaternion bodyCur = _upperBodyPivot != null ? _upperBodyPivot.localRotation : Quaternion.identity;
            Quaternion neckCur = _neckPivot != null ? _neckPivot.localRotation : Quaternion.identity;
            Quaternion headCur = _headPivot != null ? _headPivot.localRotation : Quaternion.identity;
            Quaternion offClavCur = offClavicle != null ? offClavicle.localRotation : offClavIdle;

            while (ret < retDur)
            {
                ret += Time.deltaTime;
                float rt = Mathf.Clamp01(ret / retDur);
                float smooth = 1f - Mathf.Pow(Mathf.Max(0f, 1f - rt), 2f);

                if (clavicle != null) clavicle.localRotation = Quaternion.Slerp(clavEnd, clavIdle, smooth);
                if (arm != null) arm.localRotation = Quaternion.Slerp(armEnd, armIdle, smooth);
                if (forearm != null) forearm.localRotation = Quaternion.Slerp(foreEnd, foreIdle, smooth);

                if (mySeq == _bodyControlSeq)
                {
                    if (offClavicle != null) offClavicle.localRotation = Quaternion.Slerp(offClavCur, offClavIdle, smooth);
                    if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(bodyCur, Quaternion.identity, smooth);
                    if (_neckPivot != null) _neckPivot.localRotation = Quaternion.Slerp(neckCur, Quaternion.identity, smooth);
                    if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(headCur, Quaternion.identity, smooth);
                }
                yield return null;
            }

            if (clavicle != null) clavicle.localRotation = clavIdle;
            if (arm != null) arm.localRotation = armIdle;
            if (forearm != null) forearm.localRotation = foreIdle;
            if (mySeq == _bodyControlSeq)
            {
                if (offClavicle != null) offClavicle.localRotation = offClavIdle;
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
                if (_neckPivot != null) _neckPivot.localRotation = Quaternion.identity;
                if (_headPivot != null) _headPivot.localRotation = Quaternion.identity;
            }

            if (sideDir < 0f) _leftSwingCo = null;
            else _rightSwingCo = null;
        }

        private IEnumerator LongFlameSlashAnimRoutine(Vector3 origin, Vector3 flatFwd, int mySeq, Action<Vector3, float, float> onAreaDamage)
        {
            EnsureSharedVfxAssets();

            // 1. Pha tụ hỏa nhanh (0.13s): nâng vai, giơ 2 kiếm cao qua vai, cổ & đầu bù trừ giữ tầm mắt
            float windupDur = 0.13f;
            float elapsed = 0f;

            Quaternion lcStart = _leftClaviclePivot != null ? _leftClaviclePivot.localRotation : GetIdleClavicleRot(-1f);
            Quaternion rcStart = _rightClaviclePivot != null ? _rightClaviclePivot.localRotation : GetIdleClavicleRot(1f);
            Quaternion laStart = _leftArmPivot != null ? _leftArmPivot.localRotation : GetIdleUpperArmRot(-1f);
            Quaternion raStart = _rightArmPivot != null ? _rightArmPivot.localRotation : GetIdleUpperArmRot(1f);
            Quaternion lfStart = _leftForearmPivot != null ? _leftForearmPivot.localRotation : GetIdleForearmRot(-1f);
            Quaternion rfStart = _rightForearmPivot != null ? _rightForearmPivot.localRotation : GetIdleForearmRot(1f);
            Quaternion bStart = _upperBodyPivot != null ? _upperBodyPivot.localRotation : Quaternion.identity;
            Quaternion nStart = _neckPivot != null ? _neckPivot.localRotation : Quaternion.identity;
            Quaternion hStart = _headPivot != null ? _headPivot.localRotation : Quaternion.identity;

            Quaternion lcCharge = Quaternion.Euler(0f, -14f, -20f);
            Quaternion rcCharge = Quaternion.Euler(0f, 14f, 20f);
            Quaternion laCharge = Quaternion.Euler(-112f, -18f, -16f);
            Quaternion raCharge = Quaternion.Euler(-112f, 18f, 16f);
            Quaternion lfCharge = Quaternion.Euler(-44f, 0f, 10f);
            Quaternion rfCharge = Quaternion.Euler(-44f, 0f, -10f);
            Quaternion bCharge = Quaternion.Euler(-16f, 0f, 0f);
            Quaternion nCharge = Quaternion.Euler(8f, 0f, 0f);
            Quaternion hCharge = Quaternion.Euler(6f, 0f, 0f);

            // Vòng sáng tụ hỏa giữa 2 tay kiếm
            var chargeRoot = new GameObject("SusanooFlameChargeRing");
            chargeRoot.transform.position = transform.position + transform.forward * 1.4f + Vector3.up * 4.2f;
            chargeRoot.transform.rotation = Quaternion.LookRotation(flatFwd) * Quaternion.Euler(90f, 0f, 0f);
            _transientVfxRoots.Add(chargeRoot);
            var ringMr = CreateVfxMeshObj("ChargeRing", chargeRoot.transform, Vector3.zero, Quaternion.identity, new Vector3(1.8f, 1.8f, 1.8f), _crescentSlashMesh, _sharedSlashAddMat);
            var ringMpb = new MaterialPropertyBlock();

            while (elapsed < windupDur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / windupDur);
                float ease = t * t;

                if (_leftClaviclePivot != null) _leftClaviclePivot.localRotation = Quaternion.Slerp(lcStart, lcCharge, ease);
                if (_rightClaviclePivot != null) _rightClaviclePivot.localRotation = Quaternion.Slerp(rcStart, rcCharge, ease);
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(laStart, laCharge, ease);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(raStart, raCharge, ease);
                if (_leftForearmPivot != null) _leftForearmPivot.localRotation = Quaternion.Slerp(lfStart, lfCharge, ease);
                if (_rightForearmPivot != null) _rightForearmPivot.localRotation = Quaternion.Slerp(rfStart, rfCharge, ease);
                if (mySeq == _bodyControlSeq)
                {
                    if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(bStart, bCharge, ease);
                    if (_neckPivot != null) _neckPivot.localRotation = Quaternion.Slerp(nStart, nCharge, ease);
                    if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(hStart, hCharge, ease);
                }

                if (chargeRoot != null)
                {
                    chargeRoot.transform.position = transform.position + flatFwd * 1.2f + Vector3.up * Mathf.Lerp(4.0f, 4.6f, t);
                    chargeRoot.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 1.45f, t);
                    Color ringCol = new Color(1.0f, 0.62f, 0.14f, Mathf.Sin(t * Mathf.PI) * 0.9f);
                    SetColorBlock(ringMr, ringMpb, ringCol);
                }

                yield return null;
            }

            _transientVfxRoots.Remove(chargeRoot);
            if (chargeRoot != null) Destroy(chargeRoot);

            // 2. Pha bổ 2 kiếm cực mạnh về trước (0.20s) + phóng ra NGỌN LỬA DÀI (~24m)!
            float cleaveDur = 0.20f;
            elapsed = 0f;
            bool waveLaunched = false;

            Quaternion lcEnd = Quaternion.Euler(-10f, 12f, 6f);
            Quaternion rcEnd = Quaternion.Euler(-10f, -12f, -6f);
            Quaternion laEnd = Quaternion.Euler(-18f, 16f, 8f);
            Quaternion raEnd = Quaternion.Euler(-18f, -16f, -8f);
            Quaternion lfEnd = Quaternion.Euler(-12f, 8f, 0f);
            Quaternion rfEnd = Quaternion.Euler(-12f, -8f, 0f);
            Quaternion bEnd = Quaternion.Euler(20f, 0f, 0f);
            Quaternion nEnd = Quaternion.Euler(-9f, 0f, 0f);
            Quaternion hEnd = Quaternion.Euler(-8f, 0f, 0f);

            while (elapsed < cleaveDur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / cleaveDur);
                float ease = 1f - Mathf.Pow(Mathf.Max(0f, 1f - t), 3f);

                if (_leftClaviclePivot != null) _leftClaviclePivot.localRotation = Quaternion.Slerp(lcCharge, lcEnd, ease);
                if (_rightClaviclePivot != null) _rightClaviclePivot.localRotation = Quaternion.Slerp(rcCharge, rcEnd, ease);
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(laCharge, laEnd, ease);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(raCharge, raEnd, ease);
                if (_leftForearmPivot != null) _leftForearmPivot.localRotation = Quaternion.Slerp(lfCharge, lfEnd, ease);
                if (_rightForearmPivot != null) _rightForearmPivot.localRotation = Quaternion.Slerp(rfCharge, rfEnd, ease);
                if (mySeq == _bodyControlSeq)
                {
                    if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(bCharge, bEnd, ease);
                    if (_neckPivot != null) _neckPivot.localRotation = Quaternion.Slerp(nCharge, nEnd, ease);
                    if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(hCharge, hEnd, ease);
                }

                if (!waveLaunched && t >= 0.35f)
                {
                    waveLaunched = true;
                    Vector3 waveStart = origin;
                    if (Physics.Raycast(waveStart + Vector3.up * 5f, Vector3.down, out RaycastHit gHit, 20f))
                        waveStart.y = gHit.point.y;
                    StartCoroutine(LongFlameWaveRoutine(waveStart, flatFwd, onAreaDamage));
                }

                yield return null;
            }

            // 3. Pha hồi về tư thế thủ mượt mà (0.30s)
            float retDur = 0.30f;
            float ret = 0f;
            Quaternion lcIdle = GetIdleClavicleRot(-1f);
            Quaternion rcIdle = GetIdleClavicleRot(1f);
            Quaternion laIdle = GetIdleUpperArmRot(-1f);
            Quaternion raIdle = GetIdleUpperArmRot(1f);
            Quaternion lfIdle = GetIdleForearmRot(-1f);
            Quaternion rfIdle = GetIdleForearmRot(1f);

            while (ret < retDur)
            {
                ret += Time.deltaTime;
                float rt = Mathf.Clamp01(ret / retDur);
                float smooth = 1f - Mathf.Pow(Mathf.Max(0f, 1f - rt), 2f);

                if (_leftClaviclePivot != null) _leftClaviclePivot.localRotation = Quaternion.Slerp(lcEnd, lcIdle, smooth);
                if (_rightClaviclePivot != null) _rightClaviclePivot.localRotation = Quaternion.Slerp(rcEnd, rcIdle, smooth);
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(laEnd, laIdle, smooth);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(raEnd, raIdle, smooth);
                if (_leftForearmPivot != null) _leftForearmPivot.localRotation = Quaternion.Slerp(lfEnd, lfIdle, smooth);
                if (_rightForearmPivot != null) _rightForearmPivot.localRotation = Quaternion.Slerp(rfEnd, rfIdle, smooth);
                if (mySeq == _bodyControlSeq)
                {
                    if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(bEnd, Quaternion.identity, smooth);
                    if (_neckPivot != null) _neckPivot.localRotation = Quaternion.Slerp(nEnd, Quaternion.identity, smooth);
                    if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(hEnd, Quaternion.identity, smooth);
                }
                yield return null;
            }

            if (mySeq == _bodyControlSeq)
                ResetRigPose();

            _longFlameSlashCo = null;
        }

        private IEnumerator SpawnDirectionalSlashArcVFX(float sideDir)
        {
            EnsureSharedVfxAssets();

            float dur = 0.36f;
            Vector3 startPos = transform.position + transform.forward * 0.7f + Vector3.up * 2.25f;
            float roll = -sideDir * 34f; // Trái (-1) -> nghiêng +34°; Phải (+1) -> nghiêng -34°
            float startYaw = sideDir * 42f;
            float endYaw = -sideDir * 44f;

            var root = new GameObject(sideDir < 0f ? "SusanooLeftSlashArc" : "SusanooRightSlashArc");
            root.transform.position = startPos;
            root.transform.rotation = transform.rotation * Quaternion.Euler(0f, startYaw, roll);
            _transientVfxRoots.Add(root);

            var outerMr = CreateVfxMeshObj("SlashOuter", root.transform, Vector3.zero, Quaternion.identity, new Vector3(4.2f, 3.6f, 4.2f), _crescentSlashMesh, _sharedSlashAlphaMat);
            var coreMr = CreateVfxMeshObj("SlashCore", root.transform, new Vector3(0f, 0f, 0.15f), Quaternion.identity, new Vector3(3.85f, 2.0f, 3.85f), _crescentSlashMesh, _sharedSlashAddMat);

            Light warmLight = null;
            bool countedLight = false;
            if (_activeSlashLights < MaxActiveSlashLights)
            {
                warmLight = root.AddComponent<Light>();
                warmLight.type = LightType.Point;
                warmLight.color = new Color(1.0f, 0.44f, 0.10f);
                warmLight.range = 10.5f;
                warmLight.intensity = 16f;
                warmLight.shadows = LightShadows.None;
                _activeSlashLights++;
                _instanceActiveLights++;
                countedLight = true;
            }

            var outerMpb = new MaterialPropertyBlock();
            var coreMpb = new MaterialPropertyBlock();
            Vector3 fwd = transform.forward;
            float t = 0f;

            while (t < dur && root != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                float ease = 1f - Mathf.Pow(Mathf.Max(0f, 1f - r), 2.5f);

                root.transform.position = startPos + fwd * (2.2f * ease);
                float curYaw = Mathf.Lerp(startYaw, endYaw, ease);
                root.transform.rotation = transform.rotation * Quaternion.Euler(0f, curYaw, roll);
                float scaleMul = Mathf.Lerp(0.86f, 1.24f, ease);
                root.transform.localScale = new Vector3(scaleMul, Mathf.Lerp(1.05f, 0.72f, r), scaleMul);

                float alphaOut = (1f - r * r) * 0.90f;
                float alphaCore = (1f - r) * 0.95f;
                SetColorBlock(outerMr, outerMpb, Color.Lerp(new Color(0.95f, 0.18f, 0.04f, alphaOut), new Color(0.65f, 0.05f, 0.02f, 0f), r));
                SetColorBlock(coreMr, coreMpb, Color.Lerp(new Color(1.0f, 0.78f, 0.24f, alphaCore), new Color(1.0f, 0.30f, 0.05f, 0f), r));

                if (warmLight != null)
                {
                    if (t >= 0.22f)
                    {
                        warmLight.enabled = false;
                        if (countedLight)
                        {
                            countedLight = false;
                            _activeSlashLights = Mathf.Max(0, _activeSlashLights - 1);
                            _instanceActiveLights = Mathf.Max(0, _instanceActiveLights - 1);
                        }
                    }
                    else
                    {
                        warmLight.intensity = 16f * (1f - t / 0.22f);
                    }
                }

                yield return null;
            }

            if (countedLight)
            {
                _activeSlashLights = Mathf.Max(0, _activeSlashLights - 1);
                _instanceActiveLights = Mathf.Max(0, _instanceActiveLights - 1);
            }
            _transientVfxRoots.Remove(root);
            if (root != null) Destroy(root);
        }

        private IEnumerator SpawnBladeTipSparkVFX(Vector3 pos, Quaternion rot, float sideDir, float lifetime)
        {
            EnsureSharedVfxAssets();

            var root = new GameObject("SusanooBladeSparkRoot");
            root.transform.position = pos;
            root.transform.rotation = rot;
            _transientVfxRoots.Add(root);

            var streakMr = CreateVfxMeshObj("Streak", root.transform, Vector3.zero, Quaternion.identity, new Vector3(1.55f, 0.14f, 0.45f), _unitCubeMesh, _sharedSlashAlphaMat);
            var emberMr = CreateVfxMeshObj("Ember", root.transform, UnityEngine.Random.insideUnitSphere * 0.42f, Quaternion.identity, Vector3.one * 0.24f, _unitCubeMesh, _sharedSlashAddMat);

            var streakMpb = new MaterialPropertyBlock();
            var emberMpb = new MaterialPropertyBlock();
            Vector3 drift = new Vector3(UnityEngine.Random.Range(-1.2f, 1.2f) + sideDir * 0.6f, UnityEngine.Random.Range(0.9f, 2.2f), UnityEngine.Random.Range(-1.2f, 1.2f));
            Transform streakTr = streakMr.transform;
            Transform emberTr = emberMr.transform;

            float t = 0f;
            while (t < lifetime && root != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / lifetime);
                float alpha = (1f - r) * 0.85f;
                SetColorBlock(streakMr, streakMpb, Color.Lerp(new Color(1.0f, 0.28f, 0.05f, alpha), new Color(0.80f, 0.08f, 0.02f, 0f), r));
                SetColorBlock(emberMr, emberMpb, new Color(1.0f, 0.72f, 0.22f, (1f - r) * 0.92f));

                if (streakTr != null) streakTr.localScale = Vector3.Lerp(new Vector3(1.55f, 0.14f, 0.45f), new Vector3(0.35f, 0.04f, 0.10f), r);
                if (emberTr != null)
                {
                    emberTr.position += drift * Time.deltaTime;
                    emberTr.localScale = Vector3.one * Mathf.Lerp(0.24f, 0.03f, r);
                }
                yield return null;
            }

            _transientVfxRoots.Remove(root);
            if (root != null) Destroy(root);
        }

        private IEnumerator LongFlameWaveRoutine(Vector3 waveStart, Vector3 flatFwd, Action<Vector3, float, float> onAreaDamage)
        {
            if (_activeFlameWaves >= MaxActiveFlameWaves) yield break;

            EnsureSharedVfxAssets();
            _activeFlameWaves++;
            _instanceActiveWaves++;

            const float waveLength = 24f;
            const int segmentCount = 16;
            const float stepSpacing = waveLength / segmentCount; // 1.5m mỗi đốt
            const float travelSpeed = 38f;
            const float travelDur = waveLength / travelSpeed; // ~0.63s
            const float totalDuration = 1.55f;

            var waveRoot = new GameObject("SusanooLongFlameWave");
            waveRoot.transform.position = waveStart;
            _transientVfxRoots.Add(waveRoot);

            Quaternion fwdRot = Quaternion.LookRotation(flatFwd);

            // Đầu sóng lửa dẫn đường rực rỡ lao về trước
            var headGo = new GameObject("FlameWaveHead");
            headGo.transform.SetParent(waveRoot.transform, false);
            headGo.transform.position = waveStart;
            headGo.transform.rotation = fwdRot;

            var headOuterMr = CreateVfxMeshObj("HeadOuter", headGo.transform, new Vector3(0f, 0.25f, 0.2f), Quaternion.identity, new Vector3(2.3f, 2.4f, 3.2f), _flameBladeMesh, _sharedSlashAlphaMat);
            var headCoreMr = CreateVfxMeshObj("HeadCore", headGo.transform, new Vector3(0f, 0.30f, 0.35f), Quaternion.identity, new Vector3(1.38f, 1.55f, 2.55f), _flameBladeMesh, _sharedSlashAddMat);
            // Lưỡi Kiếm Chữ X Khổng Lồ (Thập Tự Diệt Thế Trảm) bay xuyên 24m!
            var crossBladeA = CreateVfxMeshObj("CrossBladeA", headGo.transform, new Vector3(0f, 2.2f, 0.45f), Quaternion.Euler(0f, 0f, 45f), new Vector3(0.65f, 7.6f, 1.35f), _unitCubeMesh, _sharedSlashAddMat);
            var crossBladeB = CreateVfxMeshObj("CrossBladeB", headGo.transform, new Vector3(0f, 2.2f, 0.45f), Quaternion.Euler(0f, 0f, -45f), new Vector3(0.65f, 7.6f, 1.35f), _unitCubeMesh, _sharedSlashAddMat);
            SetColorBlock(crossBladeA, new MaterialPropertyBlock(), new Color(1.0f, 0.35f, 0.12f, 0.96f));
            SetColorBlock(crossBladeB, new MaterialPropertyBlock(), new Color(1.0f, 0.82f, 0.22f, 0.96f));
            var wingLMr = CreateVfxMeshObj("WingL", headGo.transform, new Vector3(-0.95f, 0.85f, -0.35f), Quaternion.Euler(14f, -38f, 32f), new Vector3(2.2f, 1.4f, 2.2f), _crescentSlashMesh, _sharedSlashAddMat);
            var wingRMr = CreateVfxMeshObj("WingR", headGo.transform, new Vector3(0.95f, 0.85f, -0.35f), Quaternion.Euler(14f, 38f, -32f), new Vector3(2.2f, 1.4f, 2.2f), _crescentSlashMesh, _sharedSlashAddMat);

            Light headLight = null;
            bool countedLight = false;
            if (_activeSlashLights < MaxActiveSlashLights)
            {
                headLight = headGo.AddComponent<Light>();
                headLight.type = LightType.Point;
                headLight.color = new Color(1.0f, 0.46f, 0.12f);
                headLight.range = 13f;
                headLight.intensity = 24f;
                headLight.shadows = LightShadows.None;
                _activeSlashLights++;
                _instanceActiveLights++;
                countedLight = true;
            }

            var segments = new List<FlameSegmentVisual>(segmentCount);
            var hitPrimary = new HashSet<ProceduralEnemy>();
            var hitBurn = new HashSet<ProceduralEnemy>();
            var sharedMpb = new MaterialPropertyBlock();

            float elapsed = 0f;
            float lastGroundY = waveStart.y;
            float prevTravelled = 0f;
            int nextSegToSpawn = 0;
            bool didBurnTick = false;

            while (elapsed < totalDuration && waveRoot != null)
            {
                elapsed += Time.deltaTime;
                float travelled = Mathf.Min(waveLength, elapsed * travelSpeed);
                Vector3 headPos = waveStart + flatFwd * travelled;

                // Bám địa hình liên tục theo chiều cao mặt đất trên đảo
                if (Physics.Raycast(headPos + Vector3.up * 6f, Vector3.down, out RaycastHit gHit, 22f))
                    lastGroundY = gHit.point.y;
                headPos.y = lastGroundY;

                // Sinh thêm các cụm lửa nối đuôi thành 1 ngọn lửa dài liên tục dọc 24m
                while (nextSegToSpawn < segmentCount && travelled >= (nextSegToSpawn + 0.5f) * stepSpacing)
                {
                    float distAt = (nextSegToSpawn + 0.5f) * stepSpacing;
                    Vector3 segPos = waveStart + flatFwd * distAt;
                    if (Physics.Raycast(segPos + Vector3.up * 6f, Vector3.down, out RaycastHit segHit, 22f))
                        segPos.y = segHit.point.y;
                    else
                        segPos.y = lastGroundY;

                    var segGo = new GameObject($"FlameSeg_{nextSegToSpawn}");
                    segGo.transform.SetParent(waveRoot.transform, false);
                    segGo.transform.position = segPos;
                    segGo.transform.rotation = fwdRot;

                    float ratioAlong = nextSegToSpawn / (float)(segmentCount - 1);
                    float arch = Mathf.Sin(Mathf.Clamp01(0.18f + ratioAlong * 0.72f) * Mathf.PI);
                    float baseH = Mathf.Lerp(2.4f, 4.3f, arch) * UnityEngine.Random.Range(0.90f, 1.15f);
                    float baseW = Mathf.Lerp(1.65f, 2.35f, arch);
                    float sideOffset = (nextSegToSpawn % 2 == 0 ? -0.78f : 0.78f);

                    var groundMr = CreateVfxMeshObj("GroundStrip", segGo.transform, new Vector3(0f, 0.08f, 0f), Quaternion.identity, new Vector3(baseW * 1.15f, 0.12f, stepSpacing * 1.48f), _unitCubeMesh, _sharedSlashAddMat);
                    var outerMr = CreateVfxMeshObj("FlameOuter", segGo.transform, Vector3.zero, Quaternion.Euler(14f, nextSegToSpawn * 37f, 0f), new Vector3(baseW, baseH, baseW), _flamePillarMesh, _sharedSlashAlphaMat);
                    var coreMr = CreateVfxMeshObj("FlameCore", segGo.transform, new Vector3(0f, 0.05f, 0f), Quaternion.Euler(10f, -nextSegToSpawn * 29f, 0f), new Vector3(baseW * 0.54f, baseH * 0.74f, baseW * 0.54f), _flamePillarMesh, _sharedSlashAddMat);
                    var sideMr = CreateVfxMeshObj("FlameSide", segGo.transform, new Vector3(sideOffset, 0f, 0.15f), Quaternion.Euler(18f, sideOffset * 28f, -sideOffset * 14f), new Vector3(baseW * 0.55f, baseH * 0.62f, baseW * 0.55f), _flamePillarMesh, _sharedSlashAddMat);
                    var emberMr = CreateVfxMeshObj("Ember", segGo.transform, new Vector3(sideOffset * 0.45f, 0.9f, 0f), Quaternion.identity, Vector3.one * 0.24f, _unitCubeMesh, _sharedSlashAddMat);

                    segments.Add(new FlameSegmentVisual
                    {
                        Root = segGo.transform,
                        OuterRenderer = outerMr,
                        CoreRenderer = coreMr,
                        SideRenderer = sideMr,
                        GroundRenderer = groundMr,
                        EmberTransform = emberMr.transform,
                        EmberRenderer = emberMr,
                        BaseHeight = baseH,
                        BaseWidth = baseW,
                        Phase = nextSegToSpawn * 0.85f,
                        SpawnTime = elapsed
                    });

                    nextSegToSpawn++;
                }

                // Gây sát thương chính + hiệu ứng Thiêu Đốt khi đầu sóng lửa càn quét ngang qua quái
                float waveMult = EnsureStats() != null ? _stats.HiddenSkillDamageMultiplier : 1f;
                if (elapsed <= travelDur + 0.05f && travelled > prevTravelled)
                {
                    Vector3 segA = waveStart + flatFwd * prevTravelled;
                    Vector3 segB = headPos;
                    var enemies = ProceduralEnemy.ActiveEnemies;
                    for (int ei = enemies.Count - 1; ei >= 0; ei--)
                    {
                        var e = enemies[ei];
                        if (e == null || hitPrimary.Contains(e)) continue;
                        float effR = 3.2f + (e.IsBoss ? e.HitRadius : 0f);
                        if (DistanceSqPointToSegmentXZ(e.transform.position, segA, segB) <= effR * effR)
                        {
                            hitPrimary.Add(e);
                            e.TakeDamage(205f * waveMult, false, true);
                            if (!e.IsDead)
                            {
                                e.ApplyBurn(4.5f, 18f * waveMult);
                                e.ApplyStun(1.25f);
                            }
                        }
                    }
                    onAreaDamage?.Invoke(headPos, 3.2f, 110f * waveMult);
                    prevTravelled = travelled;
                }

                // 1 nhịp thiêu đốt bổ sung dọc dải lửa dài 24m + gia hạn cháy
                if (!didBurnTick && elapsed >= 0.85f)
                {
                    didBurnTick = true;
                    Vector3 waveEnd = waveStart + flatFwd * waveLength;
                    var enemies = ProceduralEnemy.ActiveEnemies;
                    for (int ei = enemies.Count - 1; ei >= 0; ei--)
                    {
                        var e = enemies[ei];
                        if (e == null || hitBurn.Contains(e)) continue;
                        float effR = 2.6f + (e.IsBoss ? e.HitRadius : 0f);
                        if (DistanceSqPointToSegmentXZ(e.transform.position, waveStart, waveEnd) <= effR * effR)
                        {
                            hitBurn.Add(e);
                            e.TakeDamage(52f * waveMult);
                            e.ApplyBurn(4.0f, 18f * waveMult);
                        }
                    }
                }

                // Cập nhật đầu sóng lửa
                if (headGo != null)
                {
                    headGo.transform.position = headPos + Vector3.up * 0.35f;
                    float headAlive = elapsed <= travelDur ? 1f : Mathf.Clamp01(1f - (elapsed - travelDur) / 0.25f);
                    float pulse = 1f + Mathf.Sin(Time.time * 24f) * 0.08f;
                    headGo.transform.localScale = new Vector3(pulse, pulse, Mathf.Lerp(1.35f, 1f, headAlive));

                    if (headAlive > 0.01f)
                    {
                        headGo.SetActive(true);
                        SetColorBlock(headOuterMr, sharedMpb, new Color(0.98f, 0.24f, 0.04f, 0.90f * headAlive));
                        SetColorBlock(headCoreMr, sharedMpb, new Color(1.0f, 0.78f, 0.22f, 0.95f * headAlive));
                        SetColorBlock(wingLMr, sharedMpb, new Color(1.0f, 0.44f, 0.08f, 0.85f * headAlive));
                        SetColorBlock(wingRMr, sharedMpb, new Color(1.0f, 0.44f, 0.08f, 0.85f * headAlive));
                        if (headLight != null) headLight.intensity = 24f * headAlive;
                    }
                    else
                    {
                        headGo.SetActive(false);
                        if (countedLight)
                        {
                            countedLight = false;
                            _activeSlashLights = Mathf.Max(0, _activeSlashLights - 1);
                            _instanceActiveLights = Mathf.Max(0, _instanceActiveLights - 1);
                        }
                    }
                }

                // Cập nhật toàn bộ 16 đốt ngọn lửa dài uốn lượn & tắt dần từ gốc đến ngọn
                for (int i = 0; i < segments.Count; i++)
                {
                    var seg = segments[i];
                    if (seg.Root == null) continue;

                    float segAge = elapsed - seg.SpawnTime;
                    float fadeStart = 0.45f + (i / (float)segmentCount) * 0.30f;
                    float fadeDur = 0.50f;
                    float lifeRatio = segAge <= fadeStart ? 1f : Mathf.Clamp01(1f - (segAge - fadeStart) / fadeDur);

                    if (lifeRatio <= 0.01f)
                    {
                        seg.Root.gameObject.SetActive(false);
                        continue;
                    }

                    float flicker = 0.85f + Mathf.Sin(Time.time * 18f + seg.Phase) * 0.18f;
                    float hScale = lifeRatio * flicker;
                    float wScale = Mathf.Lerp(0.45f, 1.0f, lifeRatio);

                    if (seg.OuterRenderer != null)
                    {
                        seg.OuterRenderer.transform.localScale = new Vector3(seg.BaseWidth * wScale, seg.BaseHeight * hScale, seg.BaseWidth * wScale);
                        SetColorBlock(seg.OuterRenderer, sharedMpb, Color.Lerp(new Color(0.75f, 0.08f, 0.02f, 0f), new Color(0.96f, 0.22f, 0.04f, 0.86f), lifeRatio));
                    }
                    if (seg.CoreRenderer != null)
                    {
                        seg.CoreRenderer.transform.localScale = new Vector3(seg.BaseWidth * 0.54f * wScale, seg.BaseHeight * 0.74f * hScale, seg.BaseWidth * 0.54f * wScale);
                        SetColorBlock(seg.CoreRenderer, sharedMpb, new Color(1.0f, 0.72f, 0.18f, 0.90f * lifeRatio));
                    }
                    if (seg.SideRenderer != null)
                    {
                        seg.SideRenderer.transform.localScale = new Vector3(seg.BaseWidth * 0.55f * wScale, seg.BaseHeight * 0.62f * hScale, seg.BaseWidth * 0.55f * wScale);
                        SetColorBlock(seg.SideRenderer, sharedMpb, new Color(1.0f, 0.40f, 0.06f, 0.76f * lifeRatio));
                    }
                    if (seg.GroundRenderer != null)
                    {
                        SetColorBlock(seg.GroundRenderer, sharedMpb, new Color(1.0f, 0.30f, 0.04f, 0.72f * lifeRatio));
                    }
                    if (seg.EmberTransform != null && seg.EmberRenderer != null)
                    {
                        seg.EmberTransform.localPosition += new Vector3(0f, 2.8f * Time.deltaTime, 0f);
                        seg.EmberTransform.localScale = Vector3.one * (0.24f * lifeRatio);
                        SetColorBlock(seg.EmberRenderer, sharedMpb, new Color(1.0f, 0.82f, 0.28f, lifeRatio));
                    }
                }

                yield return null;
            }

            if (countedLight)
            {
                _activeSlashLights = Mathf.Max(0, _activeSlashLights - 1);
                _instanceActiveLights = Mathf.Max(0, _instanceActiveLights - 1);
            }
            _transientVfxRoots.Remove(waveRoot);
            if (waveRoot != null) Destroy(waveRoot);

            _activeFlameWaves = Mathf.Max(0, _activeFlameWaves - 1);
            _instanceActiveWaves = Mathf.Max(0, _instanceActiveWaves - 1);
        }

        private static float DistanceSqPointToSegmentXZ(Vector3 p, Vector3 a, Vector3 b)
        {
            float abx = b.x - a.x;
            float abz = b.z - a.z;
            float apx = p.x - a.x;
            float apz = p.z - a.z;
            float abLenSq = abx * abx + abz * abz;
            if (abLenSq <= 0.0001f) return apx * apx + apz * apz;
            float t = Mathf.Clamp01((apx * abx + apz * abz) / abLenSq);
            float cx = a.x + abx * t - p.x;
            float cz = a.z + abz * t - p.z;
            return cx * cx + cz * cz;
        }

        private static void SetColorBlock(MeshRenderer mr, MaterialPropertyBlock mpb, Color col)
        {
            if (mr == null) return;
            mpb.SetColor(BaseColorId, col);
            mpb.SetColor(ColorId, col);
            mr.SetPropertyBlock(mpb);
        }

        private static MeshRenderer CreateVfxMeshObj(string name, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 localScale, Mesh mesh, Material mat)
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

        private void EnsureSharedVfxAssets()
        {
            if (_unitCubeMesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _unitCubeMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                DestroyImmediate(tmp);
            }

            if (_crescentSlashMesh == null)
                _crescentSlashMesh = BuildCrescentSlashMesh();

            if (_flameBladeMesh == null)
                _flameBladeMesh = BuildFlameBladeMesh();

            if (_flamePillarMesh == null)
                _flamePillarMesh = BuildFlamePillarMesh();

            if (_curvedTalonMesh == null)
                _curvedTalonMesh = BuildSusanooCurvedTalonMesh(10, 8);

            if (_odachiBladeMesh == null)
                _odachiBladeMesh = BuildSusanooOdachiBladeMesh(10);

            if (_ribArchMesh == null)
                _ribArchMesh = BuildSusanooRibArchMesh(10);

            if (_hollowRingMesh == null)
                _hollowRingMesh = BuildSusanooHollowRingMesh(0.84f, 40);

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (_sharedSlashAlphaMat == null)
                _sharedSlashAlphaMat = CreateSharedUnlitMat(unlit, false);
            if (_sharedSlashAddMat == null)
                _sharedSlashAddMat = CreateSharedUnlitMat(unlit, true);
        }

        private static Mesh BuildCrescentSlashMesh()
        {
            const int segs = 16;
            const float totalDeg = 135f;
            float halfRad = (totalDeg * 0.5f) * Mathf.Deg2Rad;

            var verts = new Vector3[(segs + 1) * 4];
            var tris = new int[segs * 24];

            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                float theta = Mathf.Lerp(-halfRad, halfRad, t);
                // Tránh Mathf.Sin(Mathf.PI) ra số âm nhỏ (-8.74e-8) khiến Mathf.Pow(..., 0.72f) thành NaN
                float sinVal = (i == 0 || i == segs) ? 0f : Mathf.Clamp01(Mathf.Sin(t * Mathf.PI));
                float taper = sinVal > 0.0001f ? Mathf.Pow(sinVal, 0.72f) : 0f;

                Vector3 radDir = new Vector3(Mathf.Sin(theta), 0f, Mathf.Cos(theta));
                float outerR = 1.0f;
                float width = 0.44f * taper;
                float halfY = 0.08f * taper;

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

            return CreateValidatedMesh("SusanooCrescentSlashMesh", verts, tris);
        }

        private static Mesh BuildFlameBladeMesh()
        {
            const int slices = 8;
            float[] zVals = { -1.35f, -0.95f, -0.50f, -0.10f, 0.28f, 0.65f, 1.05f, 1.45f, 1.75f };
            float[] wVals = { 0.06f, 0.42f, 0.74f, 0.96f, 1.00f, 0.84f, 0.56f, 0.24f, 0.00f };
            float[] hVals = { 0.14f, 0.78f, 1.45f, 1.25f, 1.78f, 1.32f, 1.50f, 0.72f, 0.04f };

            var verts = new Vector3[(slices + 1) * 4];
            var tris = new int[slices * 24];

            for (int i = 0; i <= slices; i++)
            {
                float z = zVals[i];
                float hw = wVals[i] * 0.5f;
                float h = hVals[i];
                float midY = h * 0.34f;

                int vi = i * 4;
                verts[vi + 0] = new Vector3(0f, h, z);
                verts[vi + 1] = new Vector3(hw, midY, z);
                verts[vi + 2] = new Vector3(0f, 0.02f, z);
                verts[vi + 3] = new Vector3(-hw, midY, z);
            }

            int ti = 0;
            for (int i = 0; i < slices; i++)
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

            return CreateValidatedMesh("SusanooFlameBladeMesh", verts, tris);
        }

        private static Mesh BuildFlamePillarMesh()
        {
            const int levels = 3;
            float[] yVals = { 0.00f, 0.24f, 0.62f, 1.00f };
            float[] rVals = { 0.36f, 0.48f, 0.26f, 0.00f };
            float[] twistDeg = { 0f, 16f, 34f, 52f };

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

            return CreateValidatedMesh("SusanooFlamePillarMesh", verts, tris);
        }

        private static Mesh CreateValidatedMesh(string meshName, Vector3[] verts, int[] tris)
        {
            int n = verts.Length;
            var uvs = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 v = verts[i];
                if (float.IsNaN(v.x) || float.IsInfinity(v.x) ||
                    float.IsNaN(v.y) || float.IsInfinity(v.y) ||
                    float.IsNaN(v.z) || float.IsInfinity(v.z))
                {
                    v = Vector3.zero;
                    verts[i] = v;
                }
                uvs[i] = new Vector2(v.x + v.z * 0.5f, v.y + v.z * 0.5f);
            }

            var mesh = new Mesh { name = meshName };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();

            // Bảo vệ Normal & Tangent tuyệt đối != 0 để không bao giờ gây NaN Bloom trong URP Lit + Normal Map!
            var norms = mesh.normals;
            if (norms == null || norms.Length != n) norms = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 nm = norms[i];
                if (float.IsNaN(nm.x) || float.IsNaN(nm.y) || float.IsNaN(nm.z) || nm.sqrMagnitude < 0.0001f)
                    norms[i] = Vector3.up;
                else
                    norms[i] = nm.normalized;
            }
            mesh.normals = norms;

            mesh.RecalculateTangents();
            var tangs = mesh.tangents;
            if (tangs == null || tangs.Length != n) tangs = new Vector4[n];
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
            return mesh;
        }

        private Material CreateSharedUnlitMat(Shader shader, bool additive)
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

        private void BuildSusanooMesh()
        {
            EnsureSharedVfxAssets();

            _susanooRoot = new GameObject("SusanooWarGod_2_0");
            _susanooRoot.transform.SetParent(transform, false);
            _susanooRoot.transform.localPosition = new Vector3(0f, 0.76f, -1.22f);
            _susanooRoot.transform.localRotation = Quaternion.identity;

            // Pivot thân trên để xoay mượt thân, vai và gáy khi vung kiếm
            var upperGo = new GameObject("UpperBodyPivot");
            upperGo.transform.SetParent(_susanooRoot.transform, false);
            upperGo.transform.localPosition = new Vector3(0f, 1.18f, 0f);
            _upperBodyPivot = upperGo.transform;

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? unlitShader;

            // Vật liệu PBR & Linh Thể Hắc Hỏa cao cấp (không bị phẳng/nhựa, có ánh kim và lõi lửa nhiều tầng!)
            Material auraCrimsonMat = CreateTransparentUnlitMat(unlitShader, new Color(0.92f, 0.12f, 0.10f, 0.46f));
            Material auraVioletMat = CreateSharedUnlitMat(unlitShader, true);
            auraVioletMat.SetColor(BaseColorId, new Color(0.95f, 0.24f, 0.16f, 0.68f));
            auraVioletMat.color = new Color(0.95f, 0.24f, 0.16f, 0.68f);

            Material obsidianArmorMat = CreateOpaqueEmissiveMat(urpLit, new Color(0.18f, 0.04f, 0.07f), new Color(0.65f, 0.08f, 0.12f) * 1.15f);
            ProceduralPbrTextures.ApplySmartPbr(obsidianArmorMat, PbrSurfaceKind.ForgedMetal, 0.82f, 0.78f, true, 0.8f, 2f);

            Material bloodPlateMat = CreateOpaqueEmissiveMat(urpLit, new Color(0.54f, 0.06f, 0.08f), new Color(1.0f, 0.16f, 0.10f) * 1.45f);
            ProceduralPbrTextures.ApplySmartPbr(bloodPlateMat, PbrSurfaceKind.DragonScale, 0.55f, 0.68f, true, 0.75f, 2.2f);

            Material goldTrimMat = CreateOpaqueEmissiveMat(urpLit, new Color(1.0f, 0.78f, 0.26f), new Color(1.35f, 0.82f, 0.18f));
            ProceduralPbrTextures.ApplySmartPbr(goldTrimMat, PbrSurfaceKind.ForgedMetal, 0.92f, 0.88f, true, 0.6f, 1.5f);

            Material ribBoneGlowMat = CreateOpaqueEmissiveMat(urpLit, new Color(1.0f, 0.36f, 0.12f), new Color(2.2f, 0.52f, 0.12f));
            Material eyeSolarMat = CreateOpaqueEmissiveMat(urpLit, new Color(1.0f, 0.96f, 0.35f), new Color(3.6f, 2.4f, 0.35f));
            Material bladeFireMat = CreateOpaqueEmissiveMat(urpLit, new Color(1.0f, 0.26f, 0.10f), new Color(2.6f, 0.48f, 0.12f));
            Material bladeCoreMat = CreateOpaqueEmissiveMat(urpLit, new Color(1.0f, 0.94f, 0.58f), new Color(3.6f, 2.1f, 0.45f));

            // 1. KHUNG XƯƠNG LINH THỂ & LÕI TRÁI TIM HẮC HỎA (Cột sống đốt + 8 Cung Xương Sườn uốn vòng 3D!)
            SpawnPart("AuraInnerCore", _upperBodyPivot, PrimitiveType.Capsule, auraCrimsonMat, new Vector3(0f, 0.68f, 0f), Quaternion.identity, new Vector3(1.95f, 1.48f, 1.28f));
            SpawnPart("AuraLowerMist", _upperBodyPivot, PrimitiveType.Cylinder, auraCrimsonMat, new Vector3(0f, -0.58f, 0f), Quaternion.identity, new Vector3(1.82f, 0.52f, 1.24f));

            // Cột sống 5 đốt phát sáng + gai lưng
            for (int i = 0; i < 5; i++)
            {
                float sy = -0.15f + i * 0.44f;
                SpawnPart($"Vertebra_{i}", _upperBodyPivot, PrimitiveType.Sphere, ribBoneGlowMat, new Vector3(0f, sy, -0.66f), Quaternion.identity, new Vector3(0.42f, 0.34f, 0.42f));
                SpawnMesh("SpineSpike_" + i, _upperBodyPivot, _curvedTalonMesh, goldTrimMat, new Vector3(0f, sy + 0.05f, -0.78f), Quaternion.Euler(-145f, 0f, 0f), new Vector3(0.22f, 0.22f, 0.82f));
            }

            // 4 cặp (8 thanh) Xương Sườn uốn cong 3D ôm trọn lồng ngực
            for (int r = 0; r < 4; r++)
            {
                float ry = -0.05f + r * 0.42f;
                float rScale = Mathf.Lerp(0.86f, 1.15f, r / 3f);
                SpawnMesh($"RibArch_L_{r}", _upperBodyPivot, _ribArchMesh, ribBoneGlowMat, new Vector3(0f, ry, 0f), Quaternion.Euler(6f - r * 3f, 0f, 0f), new Vector3(-1.32f * rScale, 0.22f, 0.86f * rScale));
                SpawnMesh($"RibArch_R_{r}", _upperBodyPivot, _ribArchMesh, ribBoneGlowMat, new Vector3(0f, ry, 0f), Quaternion.Euler(6f - r * 3f, 0f, 0f), new Vector3(1.32f * rScale, 0.22f, 0.86f * rScale));
            }

            // Lõi Trái Tim Chiến Thần xoay phát sáng trước ngực
            var sealRoot = new GameObject("SusanooChestSeal");
            sealRoot.transform.SetParent(_upperBodyPivot, false);
            sealRoot.transform.localPosition = new Vector3(0f, 1.08f, 0.82f);
            _chestSealTr = sealRoot.transform;
            SpawnPart("HeartDiamondA", _chestSealTr, PrimitiveType.Cube, bladeCoreMat, Vector3.zero, Quaternion.Euler(0f, 0f, 45f), new Vector3(0.52f, 0.52f, 0.16f));
            SpawnPart("HeartDiamondB", _chestSealTr, PrimitiveType.Cube, ribBoneGlowMat, new Vector3(0f, 0f, -0.03f), Quaternion.identity, new Vector3(0.62f, 0.62f, 0.12f));
            SpawnMesh("HeartRing", _chestSealTr, _hollowRingMesh, auraVioletMat, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), Vector3.one * 0.68f);

            // 2. GIÁP CHIẾN THẦN SAMURAI O-YOROI (Giáp ngực đa diện, Đai hông Kusazuri 5 vạt, Cổ giáp cao)
            SpawnPart("ChestArmorL", _upperBodyPivot, PrimitiveType.Cube, obsidianArmorMat, new Vector3(-0.62f, 1.16f, 0.48f), Quaternion.Euler(-8f, -16f, 8f), new Vector3(1.18f, 1.05f, 0.42f));
            SpawnPart("ChestArmorR", _upperBodyPivot, PrimitiveType.Cube, obsidianArmorMat, new Vector3(0.62f, 1.16f, 0.48f), Quaternion.Euler(-8f, 16f, -8f), new Vector3(1.18f, 1.05f, 0.42f));
            SpawnPart("ChestGoldTrimL", _upperBodyPivot, PrimitiveType.Cube, goldTrimMat, new Vector3(-0.64f, 1.66f, 0.52f), Quaternion.Euler(-8f, -16f, 12f), new Vector3(1.22f, 0.12f, 0.46f));
            SpawnPart("ChestGoldTrimR", _upperBodyPivot, PrimitiveType.Cube, goldTrimMat, new Vector3(0.64f, 1.66f, 0.52f), Quaternion.Euler(-8f, 16f, -12f), new Vector3(1.22f, 0.12f, 0.46f));
            SpawnPart("BackArmorPlate", _upperBodyPivot, PrimitiveType.Cube, obsidianArmorMat, new Vector3(0f, 1.16f, -0.44f), Quaternion.Euler(8f, 0f, 0f), new Vector3(2.10f, 1.32f, 0.46f));

            // Đai lưng Mặt Quỷ + 5 Vạt giáp hông Kusazuri xếp quạt
            SpawnPart("WarBelt", _upperBodyPivot, PrimitiveType.Cylinder, goldTrimMat, new Vector3(0f, -0.18f, 0.04f), Quaternion.identity, new Vector3(1.96f, 0.16f, 1.36f));
            for (int t = -2; t <= 2; t++)
            {
                float ang = t * 34f;
                Quaternion rot = Quaternion.Euler(0f, ang, 0f) * Quaternion.Euler(18f, 0f, 0f);
                Vector3 pos = Quaternion.Euler(0f, ang, 0f) * new Vector3(0f, -0.68f, 0.72f);
                SpawnPart($"Kusazuri_{t}", _upperBodyPivot, PrimitiveType.Cube, (t == 0 ? bloodPlateMat : obsidianArmorMat), pos, rot, new Vector3(0.68f, 0.88f, 0.14f));
                SpawnPart($"KusazuriTrim_{t}", _upperBodyPivot, PrimitiveType.Cube, goldTrimMat, pos + rot * new Vector3(0f, -0.42f, 0.02f), rot, new Vector3(0.72f, 0.10f, 0.16f));
            }

            // Cơ cầu vai & Cổ giáp Samurai cao uy nghi
            SpawnPart("Trap_L", _upperBodyPivot, PrimitiveType.Capsule, bloodPlateMat, new Vector3(-0.82f, 1.84f, -0.04f), Quaternion.Euler(0f, 0f, 64f), new Vector3(0.68f, 0.75f, 0.78f));
            SpawnPart("Trap_R", _upperBodyPivot, PrimitiveType.Capsule, bloodPlateMat, new Vector3(0.82f, 1.84f, -0.04f), Quaternion.Euler(0f, 0f, -64f), new Vector3(0.68f, 0.75f, 0.78f));
            SpawnPart("HighCollarBack", _upperBodyPivot, PrimitiveType.Cube, obsidianArmorMat, new Vector3(0f, 2.12f, -0.56f), Quaternion.Euler(-18f, 0f, 0f), new Vector3(1.65f, 0.78f, 0.24f));
            SpawnPart("HighCollarTrim", _upperBodyPivot, PrimitiveType.Cube, goldTrimMat, new Vector3(0f, 2.48f, -0.68f), Quaternion.Euler(-18f, 0f, 0f), new Vector3(1.72f, 0.12f, 0.26f));

            // 3. VÒNG HÀO QUANG CHAKRA & ĐÔI CÁNH HẮC HỎA 10 LƯỠI SAU LƯNG
            var haloGo = new GameObject("SusanooBackHalo");
            haloGo.transform.SetParent(_upperBodyPivot, false);
            haloGo.transform.localPosition = new Vector3(0f, 1.65f, -1.05f);
            haloGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _backHaloTr = haloGo.transform;
            SpawnMesh("HaloRingOuter", _backHaloTr, _hollowRingMesh, auraVioletMat, Vector3.zero, Quaternion.identity, Vector3.one * 2.85f);
            for (int k = 0; k < 8; k++)
            {
                float a = k * 45f;
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                SpawnMesh($"HaloSpike_{k}", _backHaloTr, _curvedTalonMesh, goldTrimMat, dir * 2.75f, Quaternion.LookRotation(dir, Vector3.up), new Vector3(0.24f, 0.24f, 0.92f));
            }

            _leftWingPivot = BuildSpectralFlameWing("LeftFlameWing", _upperBodyPivot, -1f, auraVioletMat, ribBoneGlowMat);
            _rightWingPivot = BuildSpectralFlameWing("RightFlameWing", _upperBodyPivot, 1f, auraVioletMat, ribBoneGlowMat);

            // 4. CỔ & ĐẦU QUỶ THẦN TENGU / SAMURAI KABUTO CỰC NGẦU
            var neckGo = new GameObject("NeckPivot");
            neckGo.transform.SetParent(_upperBodyPivot, false);
            neckGo.transform.localPosition = new Vector3(0f, 1.90f, 0.04f);
            _neckPivot = neckGo.transform;
            SpawnPart("NeckColumn", _neckPivot, PrimitiveType.Cylinder, bloodPlateMat, new Vector3(0f, 0.24f, 0f), Quaternion.identity, new Vector3(0.76f, 0.32f, 0.76f));

            var headPivotGo = new GameObject("HeadNeckPivot");
            headPivotGo.transform.SetParent(_neckPivot, false);
            headPivotGo.transform.localPosition = new Vector3(0f, 0.44f, 0.04f);
            _headPivot = headPivotGo.transform;

            // Hộp sọ giáp & Mũ trụ Samurai Kabuto vát cạnh
            SpawnPart("SkullCore", _headPivot, PrimitiveType.Sphere, bloodPlateMat, new Vector3(0f, 0.62f, 0.02f), Quaternion.identity, new Vector3(1.28f, 1.32f, 1.36f));
            SpawnPart("KabutoDome", _headPivot, PrimitiveType.Sphere, obsidianArmorMat, new Vector3(0f, 0.86f, -0.02f), Quaternion.identity, new Vector3(1.46f, 0.98f, 1.52f));
            SpawnPart("KabutoRidge", _headPivot, PrimitiveType.Cube, goldTrimMat, new Vector3(0f, 1.28f, 0.02f), Quaternion.Euler(-8f, 0f, 0f), new Vector3(0.18f, 0.28f, 1.48f));
            // Hai tấm che thái dương Kabuto (Fukigaeshi) + Vạt giáp gáy Shikoro
            SpawnPart("HelmSideL", _headPivot, PrimitiveType.Cube, obsidianArmorMat, new Vector3(-0.74f, 0.56f, -0.10f), Quaternion.Euler(8f, -18f, 22f), new Vector3(0.18f, 0.82f, 0.95f));
            SpawnPart("HelmSideR", _headPivot, PrimitiveType.Cube, obsidianArmorMat, new Vector3(0.74f, 0.56f, -0.10f), Quaternion.Euler(8f, 18f, -22f), new Vector3(0.18f, 0.82f, 0.95f));
            SpawnPart("HelmNeckGuard", _headPivot, PrimitiveType.Cube, obsidianArmorMat, new Vector3(0f, 0.36f, -0.68f), Quaternion.Euler(24f, 0f, 0f), new Vector3(1.42f, 0.68f, 0.16f));

            // Vương miện Trăng Khuyết Kuwagata vàng kim + 2 Sừng Quỷ cong vút dài sắc lẹm!
            SpawnPart("CrestCenterGem", _headPivot, PrimitiveType.Cube, eyeSolarMat, new Vector3(0f, 1.10f, 0.74f), Quaternion.Euler(0f, 0f, 45f), new Vector3(0.32f, 0.32f, 0.16f));
            SpawnMesh("GreatHorn_L", _headPivot, _curvedTalonMesh, goldTrimMat, new Vector3(-0.28f, 1.08f, 0.58f), Quaternion.Euler(-68f, -34f, -18f), new Vector3(0.46f, 0.52f, 2.15f));
            SpawnMesh("GreatHorn_R", _headPivot, _curvedTalonMesh, goldTrimMat, new Vector3(0.28f, 1.08f, 0.58f), Quaternion.Euler(-68f, 34f, 18f), new Vector3(0.46f, 0.52f, 2.15f));
            // 2 Sừng nanh bên gò má hướng ra trước
            SpawnMesh("CheekTusk_L", _headPivot, _curvedTalonMesh, ribBoneGlowMat, new Vector3(-0.56f, 0.30f, 0.36f), Quaternion.Euler(-16f, -22f, 35f), new Vector3(0.26f, 0.26f, 0.98f));
            SpawnMesh("CheekTusk_R", _headPivot, _curvedTalonMesh, ribBoneGlowMat, new Vector3(0.56f, 0.30f, 0.36f), Quaternion.Euler(-16f, 22f, -35f), new Vector3(0.26f, 0.26f, 0.98f));

            // Mặt nạ Quỷ Chiến Thần (Menpo): Chân mày giáp xếch dữ tợn + Mắt vàng rực + Mũi Tengu sắc + Hàm nanh vàng
            SpawnPart("FierceBrow_L", _headPivot, PrimitiveType.Cube, goldTrimMat, new Vector3(-0.32f, 0.80f, 0.68f), Quaternion.Euler(0f, -14f, -20f), new Vector3(0.44f, 0.11f, 0.16f));
            SpawnPart("FierceBrow_R", _headPivot, PrimitiveType.Cube, goldTrimMat, new Vector3(0.32f, 0.80f, 0.68f), Quaternion.Euler(0f, 14f, 20f), new Vector3(0.44f, 0.11f, 0.16f));
            SpawnPart("Eye_L", _headPivot, PrimitiveType.Cube, eyeSolarMat, new Vector3(-0.30f, 0.66f, 0.68f), Quaternion.Euler(0f, -14f, -14f), new Vector3(0.34f, 0.14f, 0.10f));
            SpawnPart("Eye_R", _headPivot, PrimitiveType.Cube, eyeSolarMat, new Vector3(0.30f, 0.66f, 0.68f), Quaternion.Euler(0f, 14f, 14f), new Vector3(0.34f, 0.14f, 0.10f));
            SpawnMesh("TenguNose", _headPivot, _curvedTalonMesh, obsidianArmorMat, new Vector3(0f, 0.52f, 0.66f), Quaternion.Euler(14f, 0f, 0f), new Vector3(0.24f, 0.28f, 0.62f));
            SpawnPart("JawGuard", _headPivot, PrimitiveType.Cube, obsidianArmorMat, new Vector3(0f, 0.14f, 0.56f), Quaternion.Euler(18f, 0f, 0f), new Vector3(0.76f, 0.28f, 0.48f));
            for (int f = -1; f <= 1; f += 2)
            {
                SpawnMesh($"UpperFang_{f}", _headPivot, _curvedTalonMesh, goldTrimMat, new Vector3(f * 0.22f, 0.34f, 0.68f), Quaternion.Euler(82f, 0f, 0f), new Vector3(0.14f, 0.14f, 0.36f));
                SpawnMesh($"LowerFang_{f}", _headPivot, _curvedTalonMesh, goldTrimMat, new Vector3(f * 0.28f, 0.16f, 0.66f), Quaternion.Euler(-76f, 0f, 0f), new Vector3(0.15f, 0.15f, 0.42f));
            }

            // Bờm tóc Hắc Hỏa 7 dải bay tung phía sau mũ trụ
            for (int m = -3; m <= 3; m++)
            {
                SpawnMesh($"FlameMane_{m}", _headPivot, _flameBladeMesh, (Mathf.Abs(m) % 2 == 0 ? ribBoneGlowMat : auraVioletMat),
                    new Vector3(m * 0.18f, 0.75f - Mathf.Abs(m) * 0.06f, -0.68f),
                    Quaternion.Euler(-28f - Mathf.Abs(m) * 5f, 180f + m * 12f, 0f),
                    new Vector3(0.38f, 0.52f, 1.15f));
            }

            // 5. HAI CÁNH TAY CƠ BẮP + BÀN TAY 5 NGÓN KHỚP ĐỐT MÓNG VUỐT + ĐẠI KIẾM HẮC HỎA ODACHI
            _leftClaviclePivot = CreateArticulatedArm("Left", -1f, obsidianArmorMat, bloodPlateMat, goldTrimMat, ribBoneGlowMat, bladeFireMat, bladeCoreMat, auraVioletMat,
                out _leftArmPivot, out _leftForearmPivot, out _leftBladeTip);
            _rightClaviclePivot = CreateArticulatedArm("Right", 1f, obsidianArmorMat, bloodPlateMat, goldTrimMat, ribBoneGlowMat, bladeFireMat, bladeCoreMat, auraVioletMat,
                out _rightArmPivot, out _rightForearmPivot, out _rightBladeTip);

            ResetRigPose();

            // Hạt lửa đỏ-cam-vàng bay xung quanh Susanoo
            CreateEmberAuraParticles(_susanooRoot.transform);
        }

        private Transform BuildSpectralFlameWing(string name, Transform parent, float sideDir, Material wingAddMat, Material coreMat)
        {
            var wingRoot = new GameObject(name);
            wingRoot.transform.SetParent(parent, false);
            wingRoot.transform.localPosition = new Vector3(sideDir * 0.85f, 1.48f, -0.68f);

            // 5 lưỡi kiếm cánh Hắc Hỏa xòe quạt hùng vĩ
            for (int i = 0; i < 5; i++)
            {
                float ratio = i / 4f;
                float roll = sideDir * Mathf.Lerp(58f, -24f, ratio);
                float yaw = sideDir * Mathf.Lerp(18f, 34f, ratio);
                float len = Mathf.Lerp(2.85f, 1.65f, ratio);
                Quaternion rot = Quaternion.Euler(0f, yaw, roll) * Quaternion.Euler(0f, sideDir * 90f, 0f);
                SpawnMesh($"WingPlume_{i}", wingRoot.transform, _odachiBladeMesh, wingAddMat,
                    new Vector3(sideDir * (0.25f + i * 0.12f), 0.35f - i * 0.24f, -0.1f),
                    rot, new Vector3(0.45f, 0.22f, len));
                if (i < 3)
                {
                    SpawnMesh($"WingCore_{i}", wingRoot.transform, _curvedTalonMesh, coreMat,
                        new Vector3(sideDir * (0.20f + i * 0.10f), 0.35f - i * 0.24f, -0.08f),
                        rot, new Vector3(0.20f, 0.20f, len * 0.68f));
                }
            }
            return wingRoot.transform;
        }

        private Transform CreateArticulatedArm(
            string sideName, float sideDir,
            Material armorMat, Material bodyMat, Material goldMat, Material glowMat, Material bladeMat, Material bladeCoreMat, Material auraAddMat,
            out Transform upperArmPivot, out Transform forearmPivot, out Transform bladeTip)
        {
            var clavicleGo = new GameObject(sideName + "ClaviclePivot");
            clavicleGo.transform.SetParent(_upperBodyPivot, false);
            clavicleGo.transform.localPosition = new Vector3(sideDir * 1.42f, 1.76f, -0.02f);

            // Giáp Vai Sode Samurai 3 tầng xếp lớp + viền vàng + 2 gai sừng vai cong vút!
            for (int tier = 0; tier < 3; tier++)
            {
                float ty = 0.26f - tier * 0.28f;
                float tx = sideDir * (0.32f + tier * 0.10f);
                float rotZ = sideDir * (14f + tier * 8f);
                Vector3 sc = new Vector3(1.16f - tier * 0.08f, 0.32f, 1.24f - tier * 0.06f);
                SpawnPart($"SodePlate_{tier}", clavicleGo.transform, PrimitiveType.Cube, armorMat, new Vector3(tx, ty, 0f), Quaternion.Euler(0f, 0f, rotZ), sc);
                SpawnPart($"SodeTrim_{tier}", clavicleGo.transform, PrimitiveType.Cube, goldMat, new Vector3(tx + sideDir * 0.04f, ty - 0.13f, 0f), Quaternion.Euler(0f, 0f, rotZ), new Vector3(sc.x + 0.06f, 0.07f, sc.z + 0.06f));
            }
            SpawnMesh("ShoulderHornTop", clavicleGo.transform, _curvedTalonMesh, goldMat, new Vector3(sideDir * 0.48f, 0.44f, 0f), Quaternion.Euler(-48f, sideDir * 78f, 0f), new Vector3(0.36f, 0.36f, 1.45f));
            SpawnMesh("ShoulderHornBack", clavicleGo.transform, _curvedTalonMesh, glowMat, new Vector3(sideDir * 0.44f, 0.24f, -0.46f), Quaternion.Euler(-28f, sideDir * 135f, 0f), new Vector3(0.28f, 0.28f, 1.15f));

            // Khớp Bắp Tay Trên cơ bắp
            var armGo = new GameObject(sideName + "ArmPivot");
            armGo.transform.SetParent(clavicleGo.transform, false);
            armGo.transform.localPosition = new Vector3(sideDir * 0.44f, -0.18f, 0.08f);
            upperArmPivot = armGo.transform;

            SpawnPart("UpperArmMuscle", upperArmPivot, PrimitiveType.Capsule, bodyMat, new Vector3(0f, -0.56f, 0f), Quaternion.identity, new Vector3(0.76f, 0.68f, 0.78f));
            SpawnPart("UpperArmBand", upperArmPivot, PrimitiveType.Cylinder, goldMat, new Vector3(0f, -0.56f, 0f), Quaternion.identity, new Vector3(0.84f, 0.08f, 0.86f));
            SpawnPart("ElbowSphere", upperArmPivot, PrimitiveType.Sphere, armorMat, new Vector3(0f, -1.10f, 0f), Quaternion.identity, new Vector3(0.84f, 0.78f, 0.86f));

            // Khớp Khuỷu / Cẳng Tay cơ bắp + Gai khuỷu cong ngược + Giáp cẳng tay Kote
            var foreGo = new GameObject(sideName + "ForearmPivot");
            foreGo.transform.SetParent(upperArmPivot, false);
            foreGo.transform.localPosition = new Vector3(0f, -1.12f, 0.04f);
            forearmPivot = foreGo.transform;

            SpawnPart("ForearmMuscle", forearmPivot, PrimitiveType.Capsule, bodyMat, new Vector3(0f, -0.50f, 0f), Quaternion.identity, new Vector3(0.72f, 0.62f, 0.74f));
            SpawnPart("KoteArmor", forearmPivot, PrimitiveType.Cube, armorMat, new Vector3(sideDir * 0.24f, -0.52f, -0.02f), Quaternion.identity, new Vector3(0.36f, 0.86f, 0.76f));
            SpawnPart("WristGoldCuff", forearmPivot, PrimitiveType.Cylinder, goldMat, new Vector3(0f, -0.88f, 0f), Quaternion.identity, new Vector3(0.82f, 0.10f, 0.84f));
            SpawnMesh("ElbowSpur", forearmPivot, _curvedTalonMesh, glowMat, new Vector3(0f, -0.08f, -0.34f), Quaternion.Euler(-142f, 0f, 0f), new Vector3(0.30f, 0.30f, 1.15f));

            // === BÀN TAY QUỶ THẦN 5 NGÓN ĐẦY ĐỦ ĐỐT KHỚP & MÓNG VUỐT SẮC NHỌN (NẮM CHẶT ĐẠI KIẾM!) ===
            var handRoot = new GameObject(sideName + "WarHand");
            handRoot.transform.SetParent(forearmPivot, false);
            handRoot.transform.localPosition = new Vector3(0f, -1.08f, 0.06f);

            SpawnPart("PalmCore", handRoot.transform, PrimitiveType.Cube, bodyMat, new Vector3(0f, -0.10f, 0.04f), Quaternion.identity, new Vector3(0.46f, 0.52f, 0.66f));
            SpawnPart("HandBackArmor", handRoot.transform, PrimitiveType.Cube, armorMat, new Vector3(sideDir * 0.20f, -0.08f, 0.02f), Quaternion.identity, new Vector3(0.18f, 0.46f, 0.58f));

            // 4 Ngón tay có khớp đốt vàng kim + gập ôm chuôi kiếm + móng vuốt cong phát sáng
            float[] fZ = { -0.22f, -0.07f, 0.08f, 0.23f };
            float[] fScale = { 0.86f, 1.02f, 1.0f, 0.88f };
            for (int f = 0; f < 4; f++)
            {
                float sc = fScale[f];
                var finger = new GameObject($"Finger_{f}");
                finger.transform.SetParent(handRoot.transform, false);
                finger.transform.localPosition = new Vector3(sideDir * 0.16f, -0.32f, fZ[f]);
                finger.transform.localRotation = Quaternion.Euler(0f, 0f, -sideDir * 58f);

                SpawnPart("Seg1", finger.transform, PrimitiveType.Capsule, bodyMat, new Vector3(0f, -0.14f * sc, 0f), Quaternion.identity, new Vector3(0.16f * sc, 0.16f * sc, 0.16f * sc));
                SpawnPart("Knuckle", finger.transform, PrimitiveType.Sphere, goldMat, new Vector3(0f, -0.02f, 0f), Quaternion.identity, Vector3.one * (0.19f * sc));

                var seg2 = new GameObject("Seg2");
                seg2.transform.SetParent(finger.transform, false);
                seg2.transform.localPosition = new Vector3(0f, -0.26f * sc, 0f);
                seg2.transform.localRotation = Quaternion.Euler(0f, 0f, -sideDir * 68f);
                SpawnPart("MidBone", seg2.transform, PrimitiveType.Capsule, bodyMat, new Vector3(0f, -0.11f * sc, 0f), Quaternion.identity, new Vector3(0.14f * sc, 0.13f * sc, 0.14f * sc));
                SpawnMesh("ClawTip", seg2.transform, _curvedTalonMesh, glowMat, new Vector3(0f, -0.22f * sc, 0f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.14f * sc, 0.14f * sc, 0.42f * sc));
            }

            // Ngón cái khóa chặt mặt đối diện của chuôi kiếm
            var thumb = new GameObject("Thumb");
            thumb.transform.SetParent(handRoot.transform, false);
            thumb.transform.localPosition = new Vector3(-sideDir * 0.18f, -0.16f, 0.24f);
            thumb.transform.localRotation = Quaternion.Euler(35f, sideDir * 24f, sideDir * 42f);
            SpawnPart("ThumbBone", thumb.transform, PrimitiveType.Capsule, bodyMat, new Vector3(0f, -0.14f, 0f), Quaternion.identity, new Vector3(0.18f, 0.16f, 0.18f));
            SpawnMesh("ThumbClaw", thumb.transform, _curvedTalonMesh, glowMat, new Vector3(0f, -0.28f, 0f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.15f, 0.15f, 0.40f));

            // === ĐẠI KIẾM HẮC HỎA ODACHI CONG VÁT KIM CƯƠNG ===
            var gripGo = new GameObject(sideName + "SwordGripPivot");
            gripGo.transform.SetParent(forearmPivot, false);
            gripGo.transform.localPosition = new Vector3(0f, -1.16f, 0.14f);
            gripGo.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);

            // Chuôi kiếm + đầu chuôi ngọc lửa + Chắn tay Tsuba nanh quỷ vàng
            SpawnPart("Hilt", gripGo.transform, PrimitiveType.Cylinder, armorMat, new Vector3(0f, 0f, -0.22f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.18f, 0.52f, 0.18f));
            SpawnPart("PommelGem", gripGo.transform, PrimitiveType.Sphere, bladeCoreMat, new Vector3(0f, 0f, -0.78f), Quaternion.identity, Vector3.one * 0.28f);
            SpawnPart("TsubaGuard", gripGo.transform, PrimitiveType.Cylinder, goldMat, new Vector3(0f, 0f, 0.34f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.88f, 0.08f, 0.56f));
            SpawnMesh("GuardFangUp", gripGo.transform, _curvedTalonMesh, glowMat, new Vector3(0f, 0.34f, 0.34f), Quaternion.Euler(-45f, 0f, 0f), new Vector3(0.20f, 0.20f, 0.65f));
            SpawnMesh("GuardFangDn", gripGo.transform, _curvedTalonMesh, glowMat, new Vector3(0f, -0.34f, 0.34f), Quaternion.Euler(45f, 180f, 0f), new Vector3(0.20f, 0.20f, 0.65f));

            // Lưỡi Đại Kiếm Odachi cong sắc lẹm 3 lớp (Vỏ lửa đỏ, Lõi vàng mặt trời, Hào quang lửa bao ngoài)
            SpawnMesh("OdachiOuterFlame", gripGo.transform, _odachiBladeMesh, auraAddMat, new Vector3(0f, 0f, 0.38f), Quaternion.identity, new Vector3(0.32f, 0.58f, 3.65f));
            SpawnMesh("OdachiBlade", gripGo.transform, _odachiBladeMesh, bladeMat, new Vector3(0f, 0f, 0.38f), Quaternion.identity, new Vector3(0.22f, 0.44f, 3.50f));
            SpawnMesh("OdachiCore", gripGo.transform, _odachiBladeMesh, bladeCoreMat, new Vector3(0f, 0.02f, 0.40f), Quaternion.identity, new Vector3(0.11f, 0.26f, 3.38f));

            var tipGo = new GameObject(sideName + "BladeTip");
            tipGo.transform.SetParent(gripGo.transform, false);
            tipGo.transform.localPosition = new Vector3(0f, 0.24f, 3.88f);
            bladeTip = tipGo.transform;

            return clavicleGo.transform;
        }

        private GameObject SpawnPart(string name, Transform parent, PrimitiveType type, Material mat, Vector3 localPos, Quaternion localRot, Vector3 localScale)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            return go;
        }

        private GameObject SpawnMesh(string name, Transform parent, Mesh mesh, Material mat, Vector3 localPos, Quaternion localRot, Vector3 localScale)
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
            return go;
        }

        private void CreateEmberAuraParticles(Transform parent)
        {
            var go = new GameObject("SusanooEmbersVFX");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 2.4f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.20f);
            main.maxParticles = 110;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.28f, 0.10f, 0.95f),
                new Color(1.0f, 0.76f, 0.22f, 0.95f));

            var emission = ps.emission;
            emission.rateOverTime = 42f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(4.8f, 5.0f, 3.4f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            vel.y = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            var mat = CreateTransparentUnlitMat(_particleShader, new Color(1.0f, 0.45f, 0.15f, 0.95f));
            psr.sharedMaterial = mat;
        }

        private Material CreateTransparentUnlitMat(Shader shader, Color color)
        {
            var mat = new Material(shader);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetColor(BaseColorId, color);
            mat.color = color;
            return mat;
        }

        private Material CreateOpaqueEmissiveMat(Shader shader, Color baseColor, Color emission)
        {
            var mat = new Material(shader);
            mat.SetColor(BaseColorId, baseColor);
            mat.color = baseColor;
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission);
            return mat;
        }

        private GameObject CreateBoxWithObj(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPos;
            box.transform.localScale = scale;
            Destroy(box.GetComponent<Collider>());
            var mr = box.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return box;
        }

        private void CreateBox(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            CreateBoxWithObj(name, parent, localPos, scale, mat);
        }

        #region Susanoo 2.0: Bổ Dọc Xé Đất (Hắc Hỏa) & Bát Xích Quỳnh Câu Ngọc (Yasaka Magatama)

        /// <summary>
        /// Đòn 3 của Tam Liên Chiến Thần Trảm [J]: Bổ dọc đại kiếm xé toạc mặt đất dài 18m + 5 cột Hắc Hỏa phun trào!
        /// </summary>
        public void PlayTectonicCleave(Vector3 aimDir, Action<float, float> onCameraShake = null, Action<float> onHitHeal = null)
        {
            if (!IsActive) return;
            EnsureSharedVfxAssets();
            Vector3 flatDir = new Vector3(aimDir.x, 0f, aimDir.z);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = new Vector3(transform.forward.x, 0f, transform.forward.z);
            flatDir = flatDir.sqrMagnitude > 0.001f ? flatDir.normalized : Vector3.forward;
            StartCoroutine(TectonicCleaveRoutine(flatDir, onCameraShake, onHitHeal));
        }

        private IEnumerator TectonicCleaveRoutine(Vector3 flatDir, Action<float, float> onCameraShake, Action<float> onHitHeal)
        {
            // Bổ cả 2 tay xuống mạnh mẽ
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-115f, 12f, 15f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-115f, -12f, -15f);
            yield return new WaitForSeconds(0.11f);
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(35f, -8f, -10f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(35f, 8f, 10f);

            onCameraShake?.Invoke(0.24f, 0.28f);

            var root = new GameObject("__SusanooTectonicCleave");
            _transientVfxRoots.Add(root);
            var mpb = new MaterialPropertyBlock();

            Vector3 startPos = transform.position + flatDir * 2.5f;
            var hitSet = new HashSet<ProceduralEnemy>();
            int pillarCount = 5;
            float spacing = 3.2f;

            for (int p = 0; p < pillarCount; p++)
            {
                Vector3 pos = startPos + flatDir * (p * spacing);
                if (Physics.Raycast(pos + Vector3.up * 8f, Vector3.down, out RaycastHit h, 24f))
                    pos.y = h.point.y;

                // Vết nứt nham thạch + Cột Hắc Hỏa phun trào
                var crackMr = CreateVfxMeshObj($"Crack_{p}", root.transform, pos + Vector3.up * 0.12f,
                    Quaternion.LookRotation(flatDir), new Vector3(2.1f, 0.15f, spacing * 1.15f), _unitCubeMesh, _sharedSlashAddMat);
                SetColorBlock(crackMr, mpb, new Color(1.0f, 0.24f, 0.06f, 0.92f));

                var outerMr = CreateVfxMeshObj($"DarkFlameOuter_{p}", root.transform, pos,
                    Quaternion.Euler(0f, p * 42f, 0f), new Vector3(2.4f, 6.2f + p * 0.45f, 2.4f), _flamePillarMesh, _sharedSlashAlphaMat);
                SetColorBlock(outerMr, mpb, new Color(0.26f, 0.04f, 0.34f, 0.92f));

                var coreMr = CreateVfxMeshObj($"DarkFlameCore_{p}", root.transform, pos + Vector3.up * 0.1f,
                    Quaternion.Euler(0f, -p * 36f, 0f), new Vector3(1.35f, 5.4f + p * 0.40f, 1.35f), _flamePillarMesh, _sharedSlashAddMat);
                SetColorBlock(coreMr, mpb, new Color(1.0f, 0.38f, 0.10f, 0.96f));

                // Gây sát thương chí mạng dọc vết nứt
                float cleaveMult = EnsureStats() != null ? _stats.BasicAttackMultiplier : 1f;
                var enemies = ProceduralEnemy.ActiveEnemies;
                for (int ei = enemies.Count - 1; ei >= 0; ei--)
                {
                    var e = enemies[ei];
                    if (e == null || e.IsDead || hitSet.Contains(e)) continue;
                    Vector3 d = e.transform.position - pos;
                    d.y = 0f;
                    float effR = 3.6f + (e.IsBoss ? e.HitRadius : 0f);
                    if (d.sqrMagnitude <= effR * effR)
                    {
                        hitSet.Add(e);
                        e.TakeDamage(135f * cleaveMult, false, true);
                        if (!e.IsDead) e.ApplyBurn(4.0f, 16f * cleaveMult);
                        onHitHeal?.Invoke(6f);
                    }
                }

                yield return new WaitForSeconds(0.055f);
            }

            yield return new WaitForSeconds(0.55f);
            _transientVfxRoots.Remove(root);
            if (root != null) Destroy(root);
        }

        /// <summary>
        /// Chiêu [K] nhấn nhanh trong trạng thái Susanoo: Bát Xích Quỳnh Câu Ngọc (Yasaka Magatama) —
        /// triệu hồi vòng 3 viên Câu Ngọc lửa xoay trước ngực rồi phóng liên hoàn bám mục tiêu nổ diện rộng!
        /// </summary>
        public void PlayYasakaMagatama(Vector3 aimDir, Action<float, float> onCameraShake = null, Action<float> onHitHeal = null)
        {
            if (!IsActive) return;
            EnsureSharedVfxAssets();
            Vector3 flatDir = new Vector3(aimDir.x, 0f, aimDir.z);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = new Vector3(transform.forward.x, 0f, transform.forward.z);
            flatDir = flatDir.sqrMagnitude > 0.001f ? flatDir.normalized : Vector3.forward;
            StartCoroutine(YasakaMagatamaRoutine(flatDir, onCameraShake, onHitHeal));
        }

        private IEnumerator YasakaMagatamaRoutine(Vector3 flatDir, Action<float, float> onCameraShake, Action<float> onHitHeal)
        {
            // Hiện vòng 3 viên Câu Ngọc xoay rực rỡ trước ngực Susanoo
            var ringRoot = new GameObject("__SusanooMagatamaRing");
            _transientVfxRoots.Add(ringRoot);
            var mpb = new MaterialPropertyBlock();

            Transform[] beads = new Transform[3];
            for (int i = 0; i < 3; i++)
            {
                float ang = i * 120f * Mathf.Deg2Rad;
                var b = new GameObject($"Magatama_{i}");
                b.transform.SetParent(ringRoot.transform, false);
                b.transform.localPosition = new Vector3(Mathf.Cos(ang) * 1.45f, Mathf.Sin(ang) * 1.45f, 0f);

                var outer = CreateVfxMeshObj("BeadOuter", b.transform, Vector3.zero, Quaternion.Euler(45f, 45f, 0f), new Vector3(0.95f, 0.95f, 0.95f), _unitCubeMesh, _sharedSlashAlphaMat);
                SetColorBlock(outer, mpb, new Color(1.0f, 0.24f, 0.08f, 0.95f));
                var core = CreateVfxMeshObj("BeadCore", b.transform, Vector3.zero, Quaternion.identity, new Vector3(0.58f, 0.58f, 0.58f), _unitCubeMesh, _sharedSlashAddMat);
                SetColorBlock(core, mpb, new Color(1.0f, 0.92f, 0.30f, 1.0f));
                beads[i] = b.transform;
            }

            float chargeT = 0f;
            while (chargeT < 0.22f && ringRoot != null)
            {
                chargeT += Time.deltaTime;
                ringRoot.transform.position = transform.position + flatDir * 2.2f + Vector3.up * 3.6f;
                ringRoot.transform.rotation = Quaternion.LookRotation(flatDir);
                ringRoot.transform.Rotate(0f, 0f, chargeT * 780f, Space.Self);
                yield return null;
            }

            // Phóng lần lượt 3 viên Câu Ngọc lao tới mục tiêu gần nhất theo hướng ngắm
            for (int i = 0; i < 3; i++)
            {
                Vector3 spawnPos = (beads[i] != null) ? beads[i].position : (transform.position + flatDir * 2.2f + Vector3.up * 3.4f);
                if (beads[i] != null) beads[i].gameObject.SetActive(false);

                Vector3 shotDir = Quaternion.Euler(0f, (i - 1) * 7f, 0f) * flatDir;
                StartCoroutine(MagatamaProjectileRoutine(spawnPos, shotDir, onCameraShake, onHitHeal));
                onCameraShake?.Invoke(0.08f, 0.10f);
                yield return new WaitForSeconds(0.09f);
            }

            _transientVfxRoots.Remove(ringRoot);
            if (ringRoot != null) Destroy(ringRoot);
        }

        private IEnumerator MagatamaProjectileRoutine(Vector3 startPos, Vector3 initialDir, Action<float, float> onCameraShake, Action<float> onHitHeal)
        {
            var projRoot = new GameObject("__MagatamaProjectile");
            _transientVfxRoots.Add(projRoot);
            projRoot.transform.position = startPos;
            var mpb = new MaterialPropertyBlock();

            var outer = CreateVfxMeshObj("Outer", projRoot.transform, Vector3.zero, Quaternion.Euler(45f, 45f, 0f), new Vector3(1.15f, 1.15f, 1.45f), _unitCubeMesh, _sharedSlashAlphaMat);
            SetColorBlock(outer, mpb, new Color(1.0f, 0.22f, 0.06f, 0.96f));
            var core = CreateVfxMeshObj("Core", projRoot.transform, Vector3.zero, Quaternion.identity, new Vector3(0.68f, 0.68f, 1.15f), _unitCubeMesh, _sharedSlashAddMat);
            SetColorBlock(core, mpb, new Color(1.0f, 0.92f, 0.34f, 1.0f));

            // Tự khóa mục tiêu Boss/quái gần nhất trong hướng bắn
            ProceduralEnemy target = null;
            float bestDist = 28f;
            var enemies = ProceduralEnemy.ActiveEnemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                Vector3 toE = e.transform.position - startPos;
                float d = toE.magnitude;
                if (d < bestDist && Vector3.Dot(initialDir, new Vector3(toE.x, 0f, toE.z).normalized) > 0.35f)
                {
                    bestDist = d;
                    target = e;
                }
            }

            Vector3 dir = initialDir;
            float elapsed = 0f;
            Vector3 explodePos = startPos;
            while (elapsed < 0.85f && projRoot != null)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                if (target != null && !target.IsDead)
                {
                    Vector3 aimPt = target.transform.position + Vector3.up * (target.IsBoss ? 2.6f : 1.2f);
                    Vector3 desired = (aimPt - projRoot.transform.position).normalized;
                    dir = Vector3.Slerp(dir, desired, 9f * dt).normalized;
                }

                projRoot.transform.position += dir * 32f * dt;
                projRoot.transform.Rotate(0f, 0f, 520f * dt, Space.Self);
                explodePos = projRoot.transform.position;

                // Kiểm tra chạm mục tiêu hoặc mặt đất
                bool hitNow = false;
                for (int i = enemies.Count - 1; i >= 0; i--)
                {
                    var e = enemies[i];
                    if (e == null || e.IsDead) continue;
                    Vector3 c = e.transform.position + Vector3.up * (e.IsBoss ? 2.4f : 1.1f);
                    float r = 1.6f + (e.IsBoss ? e.HitRadius : 0f);
                    if ((c - explodePos).sqrMagnitude <= r * r)
                    {
                        hitNow = true;
                        break;
                    }
                }
                if (hitNow || Physics.Raycast(explodePos, dir, 1.2f))
                    break;

                yield return null;
            }

            // Nổ bùng sóng lửa diện rộng (100% Chí Mạng)
            float magaMult = EnsureStats() != null ? _stats.Skill1DamageMultiplier : 1f;
            onCameraShake?.Invoke(0.14f, 0.16f);
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                Vector3 d = e.transform.position - explodePos;
                d.y = 0f;
                float effR = 4.5f + (e.IsBoss ? e.HitRadius : 0f);
                if (d.sqrMagnitude <= effR * effR)
                {
                    e.TakeDamage(105f * magaMult, false, true);
                    if (!e.IsDead) e.ApplyBurn(3.5f, 14f * magaMult);
                    onHitHeal?.Invoke(3f);
                }
            }

            var burst = CreateVfxMeshObj("MagatamaBurst", projRoot.transform, Vector3.zero, Quaternion.identity, Vector3.one * 2.2f, _unitCubeMesh, _sharedSlashAddMat);
            SetColorBlock(burst, mpb, new Color(1.0f, 0.42f, 0.10f, 0.92f));
            outer.gameObject.SetActive(false);
            core.gameObject.SetActive(false);

            float bt = 0f;
            while (bt < 0.22f && burst != null)
            {
                bt += Time.deltaTime;
                float br = bt / 0.22f;
                burst.transform.localScale = Vector3.one * Mathf.Lerp(2.2f, 7.2f, br);
                SetColorBlock(burst, mpb, new Color(1.0f, 0.36f, 0.08f, 0.90f * (1f - br)));
                yield return null;
            }

            _transientVfxRoots.Remove(projRoot);
            if (projRoot != null) Destroy(projRoot);
        }

        private static Mesh BuildSusanooCurvedTalonMesh(int lengthSteps, int radialSegments)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i <= lengthSteps; i++)
            {
                float u = i / (float)lengthSteps;
                float z = Mathf.Sin(u * Mathf.PI * 0.54f) * 1.0f;
                float y = -Mathf.Pow(u, 1.85f) * 0.58f;
                Vector3 center = new Vector3(0f, y, z);

                float taper = Mathf.Pow(1f - u, 0.85f);
                float rx = 0.34f * taper;
                float ry = 0.44f * taper;

                float dz = Mathf.Cos(u * Mathf.PI * 0.54f) * (Mathf.PI * 0.54f);
                float dy = -1.85f * Mathf.Pow(Mathf.Max(0.001f, u), 0.85f) * 0.58f;
                Vector3 tang = new Vector3(0f, dy, dz).normalized;
                Vector3 upDir = Vector3.Cross(tang, Vector3.right).normalized;

                for (int r = 0; r < radialSegments; r++)
                {
                    float ang = r * Mathf.PI * 2f / radialSegments;
                    verts.Add(center + Vector3.right * (Mathf.Cos(ang) * rx) + upDir * (Mathf.Sin(ang) * ry));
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
            return CreateValidatedMesh("SusanooCurvedTalonMesh", verts.ToArray(), tris.ToArray());
        }

        private static Mesh BuildSusanooOdachiBladeMesh(int slices)
        {
            // Lưỡi Đại Kiếm Odachi cong nhẹ hướng lên (+Y) dọc theo +Z (0..1.0), tiết diện kim cương sắc lẹm
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i <= slices; i++)
            {
                float u = i / (float)slices;
                float z = u;
                float curveY = Mathf.Pow(u, 2.1f) * 0.09f;
                float widthScale = u < 0.78f ? Mathf.Lerp(0.92f, 1.08f, u / 0.78f) : Mathf.Pow(1f - (u - 0.78f) / 0.22f, 0.75f);
                float hw = 0.50f * widthScale;
                float hh = 0.50f * widthScale;

                verts.Add(new Vector3(0f, curveY + hh, z));       // Sống kiếm trên
                verts.Add(new Vector3(hw, curveY, z));            // Cạnh phải
                verts.Add(new Vector3(0f, curveY - hh * 1.15f, z)); // Lưỡi sắc dưới
                verts.Add(new Vector3(-hw, curveY, z));           // Cạnh trái
            }
            for (int i = 0; i < slices; i++)
            {
                int a = i * 4;
                int b = (i + 1) * 4;
                for (int k = 0; k < 4; k++)
                {
                    int kn = (k + 1) & 3;
                    tris.Add(a + k); tris.Add(b + k); tris.Add(b + kn);
                    tris.Add(a + k); tris.Add(b + kn); tris.Add(a + kn);
                }
            }
            return CreateValidatedMesh("SusanooOdachiBladeMesh", verts.ToArray(), tris.ToArray());
        }

        private static Mesh BuildSusanooRibArchMesh(int steps)
        {
            // Cung xương sườn uốn cong từ cột sống (0,0,-0.6) vòng qua bên hông (1.0,0,0) tới trước ngực (0.35,0,0.65)
            var verts = new List<Vector3>();
            var tris = new List<int>();
            const int radSegs = 6;
            for (int i = 0; i <= steps; i++)
            {
                float u = i / (float)steps;
                float ang = Mathf.Lerp(-Mathf.PI * 0.5f, Mathf.PI * 0.38f, u);
                Vector3 center = new Vector3(Mathf.Cos(ang) * 1.0f, -Mathf.Sin(u * Mathf.PI) * 0.08f, Mathf.Sin(ang) * 0.75f);
                Vector3 tang = new Vector3(-Mathf.Sin(ang), 0f, Mathf.Cos(ang) * 0.75f).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, tang).normalized;
                float r = Mathf.Lerp(0.16f, 0.09f, u);
                for (int k = 0; k < radSegs; k++)
                {
                    float a = k * Mathf.PI * 2f / radSegs;
                    verts.Add(center + side * (Mathf.Cos(a) * r) + Vector3.up * (Mathf.Sin(a) * r * 0.85f));
                }
            }
            for (int i = 0; i < steps; i++)
            {
                int rowA = i * radSegs;
                int rowB = (i + 1) * radSegs;
                for (int k = 0; k < radSegs; k++)
                {
                    int kn = (k + 1) % radSegs;
                    tris.Add(rowA + k); tris.Add(rowB + k); tris.Add(rowA + kn);
                    tris.Add(rowA + kn); tris.Add(rowB + k); tris.Add(rowB + kn);
                }
            }
            return CreateValidatedMesh("SusanooRibArchMesh", verts.ToArray(), tris.ToArray());
        }

        private static Mesh BuildSusanooHollowRingMesh(float innerRatio, int segments)
        {
            var verts = new Vector3[(segments + 1) * 2];
            var tris = new int[segments * 6];
            for (int i = 0; i <= segments; i++)
            {
                float ang = (i / (float)segments) * Mathf.PI * 2f;
                float c = Mathf.Cos(ang);
                float s = Mathf.Sin(ang);
                verts[i * 2] = new Vector3(c * innerRatio, 0f, s * innerRatio);
                verts[i * 2 + 1] = new Vector3(c, 0f, s);
                if (i < segments)
                {
                    int b = i * 2;
                    int ti = i * 6;
                    tris[ti] = b; tris[ti + 1] = b + 1; tris[ti + 2] = b + 2;
                    tris[ti + 3] = b + 2; tris[ti + 4] = b + 1; tris[ti + 5] = b + 3;
                }
            }
            return CreateValidatedMesh("SusanooHollowRingMesh", verts, tris);
        }

        #endregion
    }
}
