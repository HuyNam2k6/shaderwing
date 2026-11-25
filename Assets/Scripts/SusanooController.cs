using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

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
        private float _activeTimer;

        private Coroutine _comboCo;
        private Coroutine _leftSwingCo;
        private Coroutine _rightSwingCo;
        private Coroutine _longFlameSlashCo;
        private int _bodyControlSeq;

        private readonly List<GameObject> _transientVfxRoots = new List<GameObject>();
        private int _instanceActiveWaves;
        private int _instanceActiveLights;

        // Tài nguyên VFX dùng chung giữa mọi Susanoo để tối ưu FPS & bộ nhớ
        private static Mesh _crescentSlashMesh;
        private static Mesh _flameBladeMesh;
        private static Mesh _flamePillarMesh;
        private static Mesh _unitCubeMesh;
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
            _sharedSlashAlphaMat = null;
            _sharedSlashAddMat = null;
            _particleShader = null;
            _activeFlameWaves = 0;
            _activeSlashLights = 0;
            IsAnySusanooActive = false;
        }

        public void Activate(float duration = 15f)
        {
            if (_susanooRoot == null)
                BuildSusanooMesh();

            StopArmAndBodyCoroutines();
            ResetRigPose();

            _susanooRoot.SetActive(true);
            IsActive = true;
            IsAnySusanooActive = true;
            _activeTimer = duration;
        }

        private void OnDisable()
        {
            if (IsActive)
            {
                IsActive = false;
                IsAnySusanooActive = false;
            }
        }

        private void Update()
        {
            if (!IsActive) return;

            _activeTimer -= Time.deltaTime;
            if (_activeTimer <= 0f)
            {
                StopArmAndBodyCoroutines();
                ResetRigPose();
                IsActive = false;
                IsAnySusanooActive = false;
                if (_susanooRoot != null) _susanooRoot.SetActive(false);
                return;
            }

            float t = Time.time;
            if (_susanooRoot != null)
            {
                // Thân Susanoo bay lơ lửng nhấp nhô lên xuống rõ ràng, uy nghi
                float bob = Mathf.Sin(t * 2.4f) * 0.32f;
                _susanooRoot.transform.localPosition = new Vector3(0f, 0.72f + bob, -1.15f);
            }

            // Nhịp thở tự nhiên ở tư thế thủ chiến đấu khi không trong hoạt ảnh chém
            float breath = Mathf.Sin(t * 2.4f);
            float dt = Time.deltaTime;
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
                            e.TakeDamage(110f, false, true);
                            if (!e.IsDead)
                            {
                                e.ApplyBurn(4.5f, 18f);
                                e.ApplyStun(1.25f);
                            }
                        }
                    }
                    onAreaDamage?.Invoke(headPos, 3.2f, 110f);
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
                            e.TakeDamage(28f);
                            e.ApplyBurn(4.0f, 18f);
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

            _susanooRoot = new GameObject("SusanooDemon");
            _susanooRoot.transform.SetParent(transform, false);
            _susanooRoot.transform.localPosition = new Vector3(0f, 0.72f, -1.15f);
            _susanooRoot.transform.localRotation = Quaternion.identity;

            // Pivot thân trên để xoay mượt thân, vai và gáy khi vung kiếm
            var upperGo = new GameObject("UpperBodyPivot");
            upperGo.transform.SetParent(_susanooRoot.transform, false);
            upperGo.transform.localPosition = new Vector3(0f, 1.15f, 0f);
            _upperBodyPivot = upperGo.transform;

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? unlitShader;

            // Màu Susanoo đậm đà, rực lửa rõ nét nhưng vẫn giữ độ trong suốt bán linh thể
            Material auraRedMat = CreateTransparentUnlitMat(unlitShader, new Color(0.92f, 0.12f, 0.08f, 0.54f));
            Material darkCrimsonMat = CreateTransparentUnlitMat(unlitShader, new Color(0.46f, 0.04f, 0.06f, 0.68f));
            Material ribGlowMat = CreateTransparentUnlitMat(unlitShader, new Color(1.0f, 0.34f, 0.14f, 0.80f));

            Material hornGoldMat = CreateOpaqueEmissiveMat(urpLit, new Color(1.0f, 0.84f, 0.44f), new Color(1.1f, 0.75f, 0.20f));
            Material eyeYellowMat = CreateOpaqueEmissiveMat(urpLit, new Color(1.0f, 0.95f, 0.28f), new Color(2.8f, 2.1f, 0.25f));
            Material bladeFireMat = CreateOpaqueEmissiveMat(urpLit, new Color(1.0f, 0.68f, 0.24f), new Color(2.5f, 0.95f, 0.18f));
            Material bladeCoreMat = CreateOpaqueEmissiveMat(urpLit, new Color(1.0f, 0.92f, 0.58f), new Color(3.2f, 1.85f, 0.42f));
            Material guardRedMat = CreateOpaqueEmissiveMat(urpLit, new Color(0.68f, 0.12f, 0.12f), new Color(0.8f, 0.12f, 0.08f));

            // Thân trên: Eo -> Ngực -> Lưng -> Cơ cầu vai -> Giáp gáy liền mạch
            CreateBox("WaistCore", _upperBodyPivot, new Vector3(0f, -0.35f, 0f), new Vector3(1.55f, 0.72f, 1.05f), auraRedMat);
            CreateBox("Torso", _upperBodyPivot, new Vector3(0f, 0.78f, 0f), new Vector3(2.24f, 2.05f, 1.32f), auraRedMat);
            CreateBox("ChestPlate", _upperBodyPivot, new Vector3(0f, 1.18f, 0.16f), new Vector3(2.34f, 1.05f, 1.24f), darkCrimsonMat);
            var chestCore = CreateBoxWithObj("ChestCore", _upperBodyPivot, new Vector3(0f, 1.24f, 0.74f), new Vector3(0.58f, 0.62f, 0.18f), ribGlowMat);
            chestCore.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            CreateBox("BackPlate", _upperBodyPivot, new Vector3(0f, 1.16f, -0.26f), new Vector3(2.08f, 1.22f, 1.08f), darkCrimsonMat);

            for (int i = 0; i < 3; i++)
            {
                float sy = 0.75f + i * 0.43f;
                var spine = CreateBoxWithObj($"SpineRidge_{i}", _upperBodyPivot, new Vector3(0f, sy, -0.78f), new Vector3(0.34f, 0.36f, 0.24f), ribGlowMat);
                spine.transform.localRotation = Quaternion.Euler(12f, 0f, 0f);
            }

            // Cơ cầu vai (Trapezius) nối liền cổ với khớp vai
            var trapL = CreateBoxWithObj("Trap_L", _upperBodyPivot, new Vector3(-0.82f, 1.86f, -0.06f), new Vector3(1.18f, 0.56f, 0.94f), auraRedMat);
            trapL.transform.localRotation = Quaternion.Euler(6f, 0f, 22f);
            var trapR = CreateBoxWithObj("Trap_R", _upperBodyPivot, new Vector3(0.82f, 1.86f, -0.06f), new Vector3(1.18f, 0.56f, 0.94f), auraRedMat);
            trapR.transform.localRotation = Quaternion.Euler(6f, 0f, -22f);

            // Giáp cổ/gáy phía sau cổ tạo dáng Samurai uy nghiêm
            var napeCollar = CreateBoxWithObj("NapeCollar", _upperBodyPivot, new Vector3(0f, 1.98f, -0.58f), new Vector3(1.46f, 0.62f, 0.36f), darkCrimsonMat);
            napeCollar.transform.localRotation = Quaternion.Euler(-14f, 0f, 0f);
            var napeTrim = CreateBoxWithObj("NapeCollarTrim", _upperBodyPivot, new Vector3(0f, 2.04f, -0.72f), new Vector3(1.18f, 0.44f, 0.14f), ribGlowMat);
            napeTrim.transform.localRotation = Quaternion.Euler(-14f, 0f, 0f);

            // 6 thanh xương sườn phát sáng 2 bên hông dưới ngực
            for (int i = 0; i < 3; i++)
            {
                float ry = -0.15f + i * 0.44f;
                var ribL = CreateBoxWithObj($"Rib_L_{i}", _upperBodyPivot, new Vector3(-1.24f, ry, 0.12f), new Vector3(0.55f, 0.24f, 0.36f), ribGlowMat);
                ribL.transform.localRotation = Quaternion.Euler(0f, 0f, 12f);
                var ribR = CreateBoxWithObj($"Rib_R_{i}", _upperBodyPivot, new Vector3(1.24f, ry, 0.12f), new Vector3(0.55f, 0.24f, 0.36f), ribGlowMat);
                ribR.transform.localRotation = Quaternion.Euler(0f, 0f, -12f);
            }

            // Pivot Cổ riêng (_neckPivot) -> Pivot Đầu (_headPivot) tách khỏi khối vai để xoay bù trừ tự nhiên
            var neckGo = new GameObject("NeckPivot");
            neckGo.transform.SetParent(_upperBodyPivot, false);
            neckGo.transform.localPosition = new Vector3(0f, 1.88f, 0.02f);
            _neckPivot = neckGo.transform;

            CreateBox("NeckCore", _neckPivot, new Vector3(0f, 0.24f, 0f), new Vector3(0.76f, 0.60f, 0.72f), auraRedMat);
            var neckBack = CreateBoxWithObj("NeckBackRidge", _neckPivot, new Vector3(0f, 0.22f, -0.34f), new Vector3(0.42f, 0.52f, 0.22f), darkCrimsonMat);
            neckBack.transform.localRotation = Quaternion.Euler(-8f, 0f, 0f);

            var headPivotGo = new GameObject("HeadNeckPivot");
            headPivotGo.transform.SetParent(_neckPivot, false);
            headPivotGo.transform.localPosition = new Vector3(0f, 0.44f, 0.04f);
            _headPivot = headPivotGo.transform;

            CreateBox("Head", _headPivot, new Vector3(0f, 0.58f, 0f), new Vector3(1.32f, 1.24f, 1.28f), auraRedMat);
            CreateBox("Brow_L", _headPivot, new Vector3(-0.33f, 0.85f, 0.65f), new Vector3(0.36f, 0.12f, 0.12f), darkCrimsonMat);
            CreateBox("Brow_R", _headPivot, new Vector3(0.33f, 0.85f, 0.65f), new Vector3(0.36f, 0.12f, 0.12f), darkCrimsonMat);
            CreateBox("Eye_L", _headPivot, new Vector3(-0.33f, 0.65f, 0.65f), new Vector3(0.28f, 0.18f, 0.08f), eyeYellowMat);
            CreateBox("Eye_R", _headPivot, new Vector3(0.33f, 0.65f, 0.65f), new Vector3(0.28f, 0.18f, 0.08f), eyeYellowMat);
            CreateBox("Fang_L", _headPivot, new Vector3(-0.24f, 0.15f, 0.65f), new Vector3(0.14f, 0.22f, 0.12f), hornGoldMat);
            CreateBox("Fang_R", _headPivot, new Vector3(0.24f, 0.15f, 0.65f), new Vector3(0.14f, 0.22f, 0.12f), hornGoldMat);

            // 2 Sừng vàng 2 đốt gắn vào đầu
            CreateBox("HornBase_L", _headPivot, new Vector3(-0.55f, 1.44f, 0f), new Vector3(0.28f, 0.65f, 0.28f), hornGoldMat);
            CreateBox("HornTip_L", _headPivot, new Vector3(-0.68f, 1.94f, 0f), new Vector3(0.22f, 0.65f, 0.22f), hornGoldMat);
            CreateBox("HornBase_R", _headPivot, new Vector3(0.55f, 1.44f, 0f), new Vector3(0.28f, 0.65f, 0.28f), hornGoldMat);
            CreateBox("HornTip_R", _headPivot, new Vector3(0.68f, 1.94f, 0f), new Vector3(0.22f, 0.65f, 0.22f), hornGoldMat);

            // Hệ khớp Vai -> Bắp tay -> Khuỷu/Cẳng tay -> Song kiếm lửa
            _leftClaviclePivot = CreateArticulatedArm("Left", -1f, darkCrimsonMat, auraRedMat, ribGlowMat, guardRedMat, bladeFireMat, bladeCoreMat,
                out _leftArmPivot, out _leftForearmPivot, out _leftBladeTip);
            _rightClaviclePivot = CreateArticulatedArm("Right", 1f, darkCrimsonMat, auraRedMat, ribGlowMat, guardRedMat, bladeFireMat, bladeCoreMat,
                out _rightArmPivot, out _rightForearmPivot, out _rightBladeTip);

            ResetRigPose();

            // Hạt lửa đỏ-cam bay xung quanh Susanoo
            CreateEmberAuraParticles(_susanooRoot.transform);
        }

        private Transform CreateArticulatedArm(
            string sideName, float sideDir,
            Material armorMat, Material bodyMat, Material glowMat, Material guardMat, Material bladeMat, Material bladeCoreMat,
            out Transform upperArmPivot, out Transform forearmPivot, out Transform bladeTip)
        {
            var clavicleGo = new GameObject(sideName + "ClaviclePivot");
            clavicleGo.transform.SetParent(_upperBodyPivot, false);
            clavicleGo.transform.localPosition = new Vector3(sideDir * 1.38f, 1.72f, -0.02f);

            // Giáp vai 2 tầng + lõi vai + bả vai sau gắn vào khớp vai (clavicle)
            var shoulderMain = CreateBoxWithObj("Shoulder", clavicleGo.transform, new Vector3(sideDir * 0.36f, 0.06f, -0.02f), new Vector3(1.16f, 0.92f, 1.20f), armorMat);
            shoulderMain.transform.localRotation = Quaternion.Euler(0f, 0f, sideDir * 8f);
            var shoulderCrest = CreateBoxWithObj("ShoulderCrest", clavicleGo.transform, new Vector3(sideDir * 0.44f, 0.44f, -0.04f), new Vector3(1.05f, 0.34f, 1.08f), armorMat);
            shoulderCrest.transform.localRotation = Quaternion.Euler(0f, 0f, sideDir * 14f);
            CreateBox("ShoulderCore", clavicleGo.transform, new Vector3(sideDir * 0.42f, 0.60f, -0.04f), new Vector3(0.44f, 0.30f, 0.46f), glowMat);
            CreateBox("Scapula", clavicleGo.transform, new Vector3(-sideDir * 0.08f, -0.08f, -0.34f), new Vector3(0.74f, 0.72f, 0.48f), bodyMat);

            // Khớp bắp tay trên
            var armGo = new GameObject(sideName + "ArmPivot");
            armGo.transform.SetParent(clavicleGo.transform, false);
            armGo.transform.localPosition = new Vector3(sideDir * 0.42f, -0.18f, 0.10f);
            upperArmPivot = armGo.transform;

            CreateBox("UpperArm", upperArmPivot, new Vector3(0f, -0.56f, 0f), new Vector3(0.62f, 1.12f, 0.62f), bodyMat);

            // Khớp khuỷu/cẳng tay -> Nắm đấm & Kiếm lửa
            var foreGo = new GameObject(sideName + "ForearmPivot");
            foreGo.transform.SetParent(upperArmPivot, false);
            foreGo.transform.localPosition = new Vector3(0f, -1.12f, 0.04f);
            forearmPivot = foreGo.transform;

            CreateBox("Forearm", forearmPivot, new Vector3(0f, -0.46f, 0f), new Vector3(0.56f, 0.96f, 0.56f), bodyMat);
            CreateBox("Bracer", forearmPivot, new Vector3(0f, -0.52f, -0.02f), new Vector3(0.68f, 0.56f, 0.68f), armorMat);
            CreateBox("Fist", forearmPivot, new Vector3(0f, -0.96f, 0.08f), new Vector3(0.78f, 0.62f, 0.78f), glowMat);

            var gripGo = new GameObject(sideName + "SwordGripPivot");
            gripGo.transform.SetParent(forearmPivot, false);
            gripGo.transform.localPosition = new Vector3(0f, -0.96f, 0.22f);
            gripGo.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);

            CreateBox("Hilt", gripGo.transform, new Vector3(0f, 0f, -0.18f), new Vector3(0.18f, 0.20f, 0.75f), guardMat);
            CreateBox("Guard", gripGo.transform, new Vector3(0f, 0f, 0.24f), new Vector3(0.78f, 0.26f, 0.22f), guardMat);
            CreateBox("Blade", gripGo.transform, new Vector3(0f, 0f, 1.72f), new Vector3(0.22f, 0.26f, 2.95f), bladeMat);
            CreateBox("BladeCore", gripGo.transform, new Vector3(0f, 0f, 1.80f), new Vector3(0.09f, 0.13f, 3.05f), bladeCoreMat);

            var tipGo = new GameObject(sideName + "BladeTip");
            tipGo.transform.SetParent(gripGo.transform, false);
            tipGo.transform.localPosition = new Vector3(0f, 0f, 3.22f);
            bladeTip = tipGo.transform;

            return clavicleGo.transform;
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
                        e.TakeDamage(62f, false, true);
                        if (!e.IsDead) e.ApplyBurn(4.0f, 16f);
                        onHitHeal?.Invoke(4f);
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
                    e.TakeDamage(52f, false, true);
                    if (!e.IsDead) e.ApplyBurn(3.5f, 14f);
                    onHitHeal?.Invoke(2f);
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

        #endregion
    }
}
