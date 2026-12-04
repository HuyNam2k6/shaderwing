using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Shaderwing.Procedural;

namespace Shaderwing
{
    /// <summary>
    /// Bộ điều khiển kỹ năng & VFX cho Hệ Kiếm Thánh 2.0 (Blade Master):
    /// - Tam Liên Kiếm Khí: vệt lưỡi liềm 3D cong xanh-tím + bước lướt + sóng kiếm khí bán nguyệt bay 15m.
    /// - Kiếm Thánh Giáng Lâm [L]: 6 thanh Phi Kiếm hộ thân 15s, tăng +25% tốc chạy, dư ảnh & tự phóng phi kiếm khi đánh.
    /// - Thứ Nguyên Trảm [Chém + K]: lướt biến ảnh 13m mở cầu không gian với 14 vết cắt rồi bùng nổ + gắn 2 Kiếm Ý.
    /// - Vạn Kiếm Quy Tông 2.0 [K]: mưa kiếm 2.2s giữ chân -> chốt Cự Kiếm Thánh 16m cắm xuống vỡ đất tự hồi 3s.
    /// </summary>
    public class BladeMasterController : MonoBehaviour
    {
        public bool IsDomainActive { get; private set; }
        public bool IsEquippedVisible { get; private set; }
        public Action<int> OnDomainAttackHitConfirmed;

        private PlayerStats _stats;
        private float _domainTimer;
        private float _autoFireTimer;
        private float _afterimageTimer;
        private int _domainActivationSeq;
        private Vector3 _prevWorldPos;

        private GameObject _domainRoot;
        private SpiritSwordAgent[] _spiritSwords;
        private MaterialPropertyBlock _domainMpb;

        // Hào quang Bạch Ngân (Kiếm Ý Ngân Hà) khi bật Kiếm Vực [L]
        private GameObject _silverAuraRoot;
        private Transform _silverShellTr;
        private MeshRenderer _silverShellMr;
        private Transform _silverCoreShellTr;
        private MeshRenderer _silverCoreShellMr;
        private Transform _silverFootRingOuter, _silverFootRingInner;
        private MeshRenderer _silverFootRingOuterMr, _silverFootRingInnerMr;
        private Transform[] _silverWisps;
        private MeshRenderer[] _silverWispMrs;
        private float[] _silverWispPhases;
        private Transform[] _silverMotes;
        private MeshRenderer[] _silverMoteMrs;
        private float[] _silverMotePhases;
        private Light _silverAuraLight;
        private bool _silverAuraLightActive;

        private readonly List<GameObject> _transientRoots = new List<GameObject>();
        private int _instanceLights;
        private int _instanceAfterimages;
        private int _instanceJudgementCuts;

        private class SpiritSwordAgent
        {
            public GameObject Root;
            public MeshRenderer BladeMr;
            public MeshRenderer CoreMr;
            public MeshRenderer GuardMr;
            public MeshRenderer HiltMr;
            public int SlotIndex;
            public Vector3 SlotLocalPos;
            public Quaternion SlotLocalRot;
            public bool IsFlying;
        }

        // Tài nguyên chia sẻ giữa mọi Kiếm Thánh để giữ FPS cao
        private static Mesh _crescentMesh;
        private static Mesh _fullRingMesh;
        private static Mesh _silverAuraShellMesh;
        private static Mesh _razorSlashMesh;
        private static Mesh _glassShardMesh;
        private static Mesh _unitCubeMesh;
        private static Mesh _unitSphereMesh;
        private static Material _sharedAlphaMat;
        private static Material _sharedAddMat;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private static int _activeSwordLights;
        private static int _activeAfterimages;
        private static int _activeJudgementCuts;
        private const int MaxActiveSwordLights = 4;
        private const int MaxActiveAfterimages = 14;
        private const int MaxActiveJudgementCuts = 6;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticBladeResources()
        {
            _crescentMesh = null;
            _fullRingMesh = null;
            _silverAuraShellMesh = null;
            _razorSlashMesh = null;
            _glassShardMesh = null;
            _unitCubeMesh = null;
            _unitSphereMesh = null;
            _sharedAlphaMat = null;
            _sharedAddMat = null;
            _activeSwordLights = 0;
            _activeAfterimages = 0;
            _activeJudgementCuts = 0;
        }

        private void Awake()
        {
            _prevWorldPos = transform.position;
            _stats = GetComponent<PlayerStats>();
        }

        private PlayerStats EnsureStats()
        {
            if (_stats == null) _stats = GetComponent<PlayerStats>();
            return _stats;
        }

        /// <summary>
        /// Bật/tắt 6 thanh Phi Kiếm xếp gọn sau lưng khi ở Hệ Kiếm Thánh.
        /// </summary>
        public void SetEquippedVisible(bool visible)
        {
            IsEquippedVisible = visible;
            if (visible)
            {
                EnsureSharedBladeAssets();
                if (_domainRoot == null)
                    BuildSpiritSwords();

                if (_domainRoot != null && !_domainRoot.activeSelf)
                    _domainRoot.SetActive(true);

                if (_spiritSwords != null)
                {
                    for (int i = 0; i < _spiritSwords.Length; i++)
                    {
                        var sw = _spiritSwords[i];
                        if (sw == null || sw.Root == null || sw.IsFlying) continue;
                        sw.Root.transform.localPosition = sw.SlotLocalPos;
                        sw.Root.transform.localRotation = sw.SlotLocalRot;
                        if (!sw.Root.activeSelf) sw.Root.SetActive(true);
                    }
                }
            }
            else
            {
                _domainActivationSeq++;
                IsDomainActive = false;
                _domainTimer = 0f;
                SetSilverAuraActive(false);
                if (_spiritSwords != null)
                {
                    for (int i = 0; i < _spiritSwords.Length; i++)
                    {
                        var sw = _spiritSwords[i];
                        if (sw == null || sw.Root == null) continue;
                        sw.IsFlying = false;
                        sw.Root.transform.localPosition = sw.SlotLocalPos;
                        sw.Root.transform.localRotation = sw.SlotLocalRot;
                    }
                }
                if (_domainRoot != null)
                    _domainRoot.SetActive(false);
            }
        }

        public void ActivateSwordDomain(float duration = 15f, Vector3? aimDir = null)
        {
            SetEquippedVisible(true);

            IsDomainActive = true;
            _domainTimer = duration;
            _autoFireTimer = 0.35f;
            _afterimageTimer = 0f;
            _prevWorldPos = transform.position;
            SetSilverAuraActive(true);

            StartCoroutine(RingBurstRoutine(transform.position + Vector3.up * 1.1f, new Color(0.90f, 0.96f, 1.0f), new Color(0.50f, 0.80f, 1.0f), 4.8f, 0.35f));

            Vector3 rawDir = (aimDir.HasValue && aimDir.Value.sqrMagnitude > 0.001f) ? aimDir.Value : transform.forward;
            Vector3 castDir = new Vector3(rawDir.x, 0f, rawDir.z);
            if (castDir.sqrMagnitude < 0.001f) castDir = new Vector3(transform.forward.x, 0f, transform.forward.z);
            castDir = castDir.sqrMagnitude > 0.001f ? castDir.normalized : Vector3.forward;
            StartCoroutine(SilverAwakeningVolleyRoutine(castDir));
        }

        public void DeactivateSwordDomain()
        {
            SetEquippedVisible(false);
        }

        private Vector3 GetTargetBackSlotLocalPos(SpiritSwordAgent sw)
        {
            Vector3 p = sw.SlotLocalPos;
            if (IsDomainActive)
                p.x *= 1.18f;
            return p;
        }

        private void Update()
        {
            if (IsDomainActive)
            {
                _domainTimer -= Time.deltaTime;
                if (_domainTimer <= 0f)
                    DeactivateSwordDomain();
            }

            if (!IsEquippedVisible && !IsDomainActive)
            {
                _prevWorldPos = transform.position;
                return;
            }

            float dt = Time.deltaTime;
            float time = Time.time;

            if (IsDomainActive && _silverAuraRoot != null && _silverAuraRoot.activeSelf)
                UpdateSilverAura(dt, time);

            if (_spiritSwords != null)
            {
                if (_domainMpb == null) _domainMpb = new MaterialPropertyBlock();
                float bladeAlpha = IsDomainActive ? 0.96f : 0.70f;
                float coreAlpha = IsDomainActive ? 0.98f : 0.86f;
                float guardAlpha = IsDomainActive ? 0.98f : 0.90f;

                for (int i = 0; i < _spiritSwords.Length; i++)
                {
                    var sw = _spiritSwords[i];
                    if (sw == null || sw.Root == null || sw.IsFlying) continue;

                    float bobAmp = IsDomainActive ? 0.08f : 0.04f;
                    float swayAmp = IsDomainActive ? 3.2f : 1.6f;
                    float bob = Mathf.Sin(time * 2.8f + i * 0.9f) * bobAmp;
                    float sway = Mathf.Cos(time * 2.2f + i * 1.1f) * swayAmp;

                    Vector3 targetSlot = GetTargetBackSlotLocalPos(sw) + new Vector3(0f, bob, 0f);
                    sw.Root.transform.localPosition = Vector3.Lerp(sw.Root.transform.localPosition, targetSlot, 14f * dt);
                    sw.Root.transform.localRotation = Quaternion.Slerp(sw.Root.transform.localRotation, sw.SlotLocalRot * Quaternion.Euler(sway, 0f, sway * 0.5f), 14f * dt);

                    bool redBlade = RedLootInventory.HasEquippedRedWeapon(HeroClass.KiemThanh);
                    Color bladeCol = redBlade
                        ? ((i % 2 == 0) ? new Color(0.98f, 0.12f, 0.08f, bladeAlpha) : new Color(0.86f, 0.06f, 0.14f, bladeAlpha))
                        : ((i % 2 == 0) ? new Color(0.28f, 0.82f, 1.0f, bladeAlpha) : new Color(0.68f, 0.28f, 1.0f, bladeAlpha));
                    Color coreCol = redBlade
                        ? new Color(1.0f, 0.80f, 0.20f, coreAlpha)
                        : new Color(0.88f, 0.98f, 1.0f, coreAlpha);
                    SetColorBlock(sw.BladeMr, _domainMpb, bladeCol);
                    SetColorBlock(sw.CoreMr, _domainMpb, coreCol);
                    SetColorBlock(sw.GuardMr, _domainMpb, new Color(1.0f, 0.84f, 0.26f, guardAlpha));
                    SetColorBlock(sw.HiltMr, _domainMpb, redBlade ? new Color(0.25f, 0.08f, 0.08f, guardAlpha) : new Color(0.85f, 0.68f, 0.22f, guardAlpha));
                }
            }

            if (IsDomainActive)
            {
                // Tự phóng 1 phi kiếm mỗi 1.4s tấn công quái trong tầm 10m
                _autoFireTimer -= dt;
                if (_autoFireTimer <= 0f)
                {
                    _autoFireTimer = 1.4f;
                    ProceduralEnemy nearest = FindNearestEnemy(transform.position, 10f);
                    if (nearest != null)
                    {
                        var idleSword = GetIdleSpiritSword();
                        if (idleSword != null)
                            StartCoroutine(FireSingleSpiritSwordRoutine(idleSword, nearest, transform.forward, 20f));
                    }
                }

                // Dư ảnh tốc độ dày & sắc nét khi đang bật Kiếm Vực (+120% tốc chạy!)
                _afterimageTimer -= dt;
                if (dt > 0.0001f && _afterimageTimer <= 0f)
                {
                    float distSq = (transform.position - _prevWorldPos).sqrMagnitude;
                    float minStep = 3.5f * dt;
                    if (distSq >= minStep * minStep)
                    {
                        _afterimageTimer = 0.09f;
                        SpawnAfterimage(transform.position, transform.rotation);
                    }
                }
            }

            _prevWorldPos = transform.position;
        }

        private void OnDestroy()
        {
            _domainActivationSeq++;
            _silverAuraLightActive = false;
            if (_instanceLights > 0)
            {
                _activeSwordLights = Mathf.Max(0, _activeSwordLights - _instanceLights);
                _instanceLights = 0;
            }
            if (_instanceAfterimages > 0)
            {
                _activeAfterimages = Mathf.Max(0, _activeAfterimages - _instanceAfterimages);
                _instanceAfterimages = 0;
            }
            if (_instanceJudgementCuts > 0)
            {
                _activeJudgementCuts = Mathf.Max(0, _activeJudgementCuts - _instanceJudgementCuts);
                _instanceJudgementCuts = 0;
            }

            for (int i = 0; i < _transientRoots.Count; i++)
            {
                if (_transientRoots[i] != null)
                    Destroy(_transientRoots[i]);
            }
            _transientRoots.Clear();
        }

        private void SetSilverAuraActive(bool active)
        {
            if (active)
            {
                EnsureSharedBladeAssets();
                if (_silverAuraRoot == null)
                    BuildSilverAura();
                if (_silverAuraRoot != null && !_silverAuraRoot.activeSelf)
                    _silverAuraRoot.SetActive(true);

                if (_silverAuraLight != null && !_silverAuraLightActive && _activeSwordLights < MaxActiveSwordLights)
                {
                    _silverAuraLight.enabled = true;
                    _silverAuraLightActive = true;
                    _activeSwordLights++;
                    _instanceLights++;
                }
            }
            else
            {
                if (_silverAuraLight != null && _silverAuraLightActive)
                {
                    _silverAuraLight.enabled = false;
                    _silverAuraLightActive = false;
                    _activeSwordLights = Mathf.Max(0, _activeSwordLights - 1);
                    _instanceLights = Mathf.Max(0, _instanceLights - 1);
                }
                if (_silverAuraRoot != null && _silverAuraRoot.activeSelf)
                    _silverAuraRoot.SetActive(false);
            }
        }

        private void BuildSilverAura()
        {
            _silverAuraRoot = new GameObject("SilverSwordDomainAura");
            _silverAuraRoot.transform.SetParent(transform, false);
            _silverAuraRoot.transform.localPosition = Vector3.zero;

            // Lớp 0: Vầng hào quang mảnh tỏa nhẹ quanh thân (không bọc chói che người nhân vật)
            var coreShellMr = CreateVfxObj("SilverInnerBodyGlow", _silverAuraRoot.transform,
                new Vector3(0f, 0.12f, 0f), Quaternion.identity, new Vector3(0.96f, 1.92f, 0.96f),
                _silverAuraShellMesh, _sharedAddMat);
            _silverCoreShellTr = coreShellMr.transform;
            _silverCoreShellMr = coreShellMr;

            // Lớp 1: Kén khí Bạch Ngân mỏng dịu tỏa vòng ngoài quanh người
            var shellMr = CreateVfxObj("SilverMistShell", _silverAuraRoot.transform,
                new Vector3(0f, 0.10f, 0f), Quaternion.identity, new Vector3(1.24f, 2.06f, 1.24f),
                _silverAuraShellMesh, _sharedAddMat);
            _silverShellTr = shellMr.transform;
            _silverShellMr = shellMr;

            // Lớp 4: 2 Vòng ấn Bạch Ngân xoay ngược chiều dưới chân
            _silverFootRingOuterMr = CreateVfxObj("SilverFootRingOuter", _silverAuraRoot.transform,
                new Vector3(0f, 0.06f, 0f), Quaternion.identity, new Vector3(1.42f, 0.50f, 1.42f),
                _fullRingMesh, _sharedAddMat);
            _silverFootRingOuter = _silverFootRingOuterMr.transform;

            _silverFootRingInnerMr = CreateVfxObj("SilverFootRingInner", _silverAuraRoot.transform,
                new Vector3(0f, 0.08f, 0f), Quaternion.identity, new Vector3(0.96f, 0.44f, 0.96f),
                _fullRingMesh, _sharedAddMat);
            _silverFootRingInner = _silverFootRingInnerMr.transform;

            // Lớp 2: 8 dải lụa kiếm khí bạc-lam uốn xoắn quanh người (tách vòng ngoài cho thoáng)
            const int wispCount = 8;
            _silverWisps = new Transform[wispCount];
            _silverWispMrs = new MeshRenderer[wispCount];
            _silverWispPhases = new float[wispCount];
            for (int i = 0; i < wispCount; i++)
            {
                _silverWispPhases[i] = i / (float)wispCount;
                _silverWispMrs[i] = CreateVfxObj($"SilverWisp_{i}", _silverAuraRoot.transform,
                    Vector3.zero, Quaternion.identity, new Vector3(0.085f, 0.78f, 0.032f),
                    _unitCubeMesh, _sharedAddMat);
                _silverWisps[i] = _silverWispMrs[i].transform;
            }

            // Lớp 3: 16 hạt tinh quang ánh bạc bay dâng quanh người
            const int moteCount = 16;
            _silverMotes = new Transform[moteCount];
            _silverMoteMrs = new MeshRenderer[moteCount];
            _silverMotePhases = new float[moteCount];
            for (int i = 0; i < moteCount; i++)
            {
                _silverMotePhases[i] = (i * 0.29f) % 1f;
                _silverMoteMrs[i] = CreateVfxObj($"SilverMote_{i}", _silverAuraRoot.transform,
                    Vector3.zero, Quaternion.identity, Vector3.one * 0.075f,
                    _unitSphereMesh, _sharedAddMat);
                _silverMotes[i] = _silverMoteMrs[i].transform;
            }

            // Ánh sáng Bạch Ngân - Băng Lam dịu vừa phải tỏa quanh người (giảm 1 nửa để không chói gắt)
            var lightGo = new GameObject("SilverAuraLight");
            lightGo.transform.SetParent(_silverAuraRoot.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.20f, 0f);
            _silverAuraLight = lightGo.AddComponent<Light>();
            _silverAuraLight.type = LightType.Point;
            _silverAuraLight.color = new Color(0.55f, 0.88f, 1.0f);
            _silverAuraLight.range = 8.2f;
            _silverAuraLight.intensity = 6.2f;
            _silverAuraLight.shadows = LightShadows.None;
            _silverAuraLight.enabled = false;
        }

        private void UpdateSilverAura(float dt, float time)
        {
            if (_domainMpb == null) _domainMpb = new MaterialPropertyBlock();
            bool redBlade = RedLootInventory.HasEquippedRedWeapon(HeroClass.KiemThanh);

            Color cPrimary = redBlade ? new Color(0.98f, 0.14f, 0.08f) : new Color(0.42f, 0.86f, 1.0f);
            Color cSecondary = redBlade ? new Color(1.0f, 0.78f, 0.20f) : new Color(0.88f, 0.97f, 1.0f);
            Color cMid = redBlade ? new Color(1.0f, 0.42f, 0.12f) : new Color(0.72f, 0.94f, 1.0f);

            if (_silverAuraLight != null)
                _silverAuraLight.color = redBlade ? new Color(1.0f, 0.30f, 0.12f) : new Color(0.55f, 0.88f, 1.0f);

            float breath = 0.5f + 0.5f * Mathf.Sin(time * 6.5f);
            if (_silverCoreShellTr != null && _silverCoreShellMr != null)
            {
                float cScale = 0.96f + 0.04f * Mathf.Sin(time * 7.0f);
                _silverCoreShellTr.localScale = new Vector3(cScale, 1.92f, cScale);
                _silverCoreShellTr.Rotate(0f, -42f * dt, 0f, Space.Self);
                SetColorBlock(_silverCoreShellMr, _domainMpb, new Color(cPrimary.r, cPrimary.g, cPrimary.b, Mathf.Lerp(0.08f, 0.14f, breath)));
            }

            if (_silverShellTr != null && _silverShellMr != null)
            {
                float xz = 1.24f + 0.06f * Mathf.Sin(time * 4.8f);
                _silverShellTr.localScale = new Vector3(xz, 2.06f, xz);
                _silverShellTr.Rotate(0f, 34f * dt, 0f, Space.Self);
                SetColorBlock(_silverShellMr, _domainMpb, new Color(cMid.r, cMid.g, cMid.b, Mathf.Lerp(0.09f, 0.15f, breath)));
            }

            if (_silverFootRingOuter != null && _silverFootRingOuterMr != null)
            {
                _silverFootRingOuter.Rotate(0f, 82f * dt, 0f, Space.Self);
                float pulse = 0.44f + 0.12f * Mathf.Sin(time * 5.5f);
                SetColorBlock(_silverFootRingOuterMr, _domainMpb, new Color(cPrimary.r, cPrimary.g, cPrimary.b, pulse));
            }

            if (_silverFootRingInner != null && _silverFootRingInnerMr != null)
            {
                _silverFootRingInner.Rotate(0f, -110f * dt, 0f, Space.Self);
                float pulse = 0.46f + 0.12f * Mathf.Cos(time * 6.2f);
                SetColorBlock(_silverFootRingInnerMr, _domainMpb, new Color(cSecondary.r, cSecondary.g, cSecondary.b, pulse));
            }

            if (_silverWisps != null)
            {
                int wCount = _silverWisps.Length;
                for (int i = 0; i < wCount; i++)
                {
                    if (_silverWisps[i] == null) continue;
                    float cyc = (_silverWispPhases[i] + time * 0.78f) % 1f;
                    float ang = (i * (360f / wCount)) * Mathf.Deg2Rad + time * 2.3f + cyc * 2.1f;
                    float r = 0.82f + 0.24f * Mathf.Sin(cyc * Mathf.PI);
                    float y = Mathf.Lerp(0.15f, 2.20f, cyc);

                    _silverWisps[i].localPosition = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
                    _silverWisps[i].localRotation = Quaternion.Euler(14f, -ang * Mathf.Rad2Deg, 16f);

                    float fade = Mathf.Sin(cyc * Mathf.PI);
                    Color wc = (i % 2 == 0)
                        ? new Color(cSecondary.r, cSecondary.g, cSecondary.b, 0.48f * fade)
                        : new Color(cPrimary.r, cPrimary.g, cPrimary.b, 0.44f * fade);
                    SetColorBlock(_silverWispMrs[i], _domainMpb, wc);
                }
            }

            if (_silverMotes != null)
            {
                int mCount = _silverMotes.Length;
                for (int i = 0; i < mCount; i++)
                {
                    if (_silverMotes[i] == null) continue;
                    float cyc = (_silverMotePhases[i] + time * 0.92f) % 1f;
                    float ang = i * 1.37f + time * 1.25f;
                    float r = Mathf.Lerp(0.68f, 1.16f, cyc);
                    float y = Mathf.Lerp(0.10f, 2.45f, cyc);

                    _silverMotes[i].localPosition = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
                    float s = 0.075f * (0.70f + 0.55f * Mathf.Sin(cyc * Mathf.PI));
                    _silverMotes[i].localScale = Vector3.one * s;

                    float fade = Mathf.Sin(cyc * Mathf.PI);
                    Color mc = (i % 3 == 0)
                        ? new Color(cPrimary.r, cPrimary.g, cPrimary.b, 0.50f * fade)
                        : new Color(cSecondary.r, cSecondary.g, cSecondary.b, 0.54f * fade);
                    SetColorBlock(_silverMoteMrs[i], _domainMpb, mc);
                }
            }
        }

        private IEnumerator SilverAwakeningVolleyRoutine(Vector3 aimDir)
        {
            EnsureSharedBladeAssets();
            var root = new GameObject("SilverAwakeningVolley3");
            _transientRoots.Add(root);

            Vector3 origin = transform.position + Vector3.up * 1.25f;
            float[] fanAngles = { -10f, 0f, 10f };
            const int count = 3;
            var blades = new Transform[count];
            var dirs = new Vector3[count];
            var starts = new Vector3[count];
            var mpb = new MaterialPropertyBlock();
            var coreMrs = new MeshRenderer[count];
            var edgeMrs = new MeshRenderer[count];

            for (int i = 0; i < count; i++)
            {
                dirs[i] = Quaternion.AngleAxis(fanAngles[i], Vector3.up) * aimDir;
                starts[i] = origin + dirs[i] * 1.0f;
                var bGo = new GameObject($"SilverLance_{i}");
                bGo.transform.SetParent(root.transform, false);
                bGo.transform.position = starts[i];
                bGo.transform.rotation = Quaternion.LookRotation(dirs[i]);
                blades[i] = bGo.transform;

                edgeMrs[i] = CreateVfxObj("Edge", bGo.transform, Vector3.zero, Quaternion.identity,
                    new Vector3(0.24f, 0.09f, 2.15f), _unitCubeMesh, _sharedAlphaMat);
                coreMrs[i] = CreateVfxObj("Core", bGo.transform, Vector3.zero, Quaternion.identity,
                    new Vector3(0.11f, 0.12f, 2.35f), _unitCubeMesh, _sharedAddMat);
            }

            var hitEnemies = new HashSet<ProceduralEnemy>();
            const float range = 18f;
            const float dur = 0.34f;
            float t = 0f;

            while (t < dur && root != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                float ease = 1f - (1f - r) * (1f - r);
                float fade = r < 0.72f ? 1f : Mathf.Clamp01(1f - (r - 0.72f) / 0.28f);

                for (int i = 0; i < count; i++)
                {
                    if (blades[i] == null) continue;
                    Vector3 curPos = starts[i] + dirs[i] * (range * ease);
                    blades[i].position = curPos;

                    bool redBurst = RedLootInventory.HasEquippedRedWeapon(HeroClass.KiemThanh);
                    SetColorBlock(edgeMrs[i], mpb, redBurst ? new Color(0.98f, 0.14f, 0.08f, 0.88f * fade) : new Color(0.56f, 0.86f, 1.0f, 0.80f * fade));
                    SetColorBlock(coreMrs[i], mpb, redBurst ? new Color(1.0f, 0.84f, 0.22f, 0.98f * fade) : new Color(0.95f, 0.99f, 1.0f, 0.96f * fade));

                    var enemies = ProceduralEnemy.ActiveEnemies;
                    for (int ei = enemies.Count - 1; ei >= 0; ei--)
                    {
                        var e = enemies[ei];
                        if (e == null || e.IsDead || hitEnemies.Contains(e)) continue;
                        Vector3 diff = e.transform.position - curPos;
                        if (Mathf.Abs(diff.y) > 4.2f) continue;
                        diff.y = 0f;
                        if (diff.sqrMagnitude <= 2.1f * 2.1f)
                        {
                            hitEnemies.Add(e);
                            float s2Mult = EnsureStats() != null ? _stats.Skill2DamageMultiplier : 1f;
                            e.TakeDamage(55f * s2Mult);
                            if (!e.IsDead)
                                e.ApplySwordMark(4.2f, 10f * s2Mult, 1);
                        }
                    }
                }
                yield return null;
            }

            _transientRoots.Remove(root);
            if (root != null) Destroy(root);
        }

        /// <summary>
        /// Khi nhấn J đánh thường ở Hệ Kiếm Thánh, Phi Kiếm sau lưng tự tách ra bay chém theo nhịp đòn 1 / 2 / 3 rồi bay về lưng!
        /// </summary>
        public void LaunchAttackSpiritSword(int step, Vector3 origin, Vector3 forward)
        {
            if (!IsEquippedVisible && !IsDomainActive)
                SetEquippedVisible(true);
            if (_spiritSwords == null) return;

            if (step == 3)
            {
                var swL = GetIdleSpiritSwordPreferred(false);
                var swR = GetIdleSpiritSwordPreferred(true);
                if (swL != null) StartCoroutine(Spin360SpiritSwordRoutine(swL, 180f));
                if (swR != null && swR != swL) StartCoroutine(Spin360SpiritSwordRoutine(swR, 0f));
                return;
            }

            bool preferRight = (step == 1);
            var sw = GetIdleSpiritSwordPreferred(preferRight);
            if (sw != null)
                StartCoroutine(MeleeSlashSpiritSwordRoutine(sw, step, forward));
        }

        public void LaunchSkyTossSword(Vector3 skyTargetPos)
        {
            if (!IsEquippedVisible && !IsDomainActive)
                SetEquippedVisible(true);
            var sw = GetIdleSpiritSword();
            if (sw != null)
                StartCoroutine(SkyTossSpiritSwordRoutine(sw, skyTargetPos));
        }

        public void FireSpiritSwordsOnAttack(Vector3 origin, Vector3 forward, int attackSeqId = -1)
        {
            if (!IsDomainActive || _spiritSwords == null) return;

            float mult = EnsureStats() != null ? _stats.Skill2DamageMultiplier : 1f;
            int fired = 0;
            var enemies = ProceduralEnemy.ActiveEnemies;

            // Tìm quái gần nhân vật nhất (ưu tiên quái trước mặt, nhưng luôn khóa được quái quanh 20m để phi kiếm không bao giờ bay sai!)
            ProceduralEnemy firstTarget = null;
            float bestFirstScore = float.MaxValue;
            Vector3 flatFwd = new Vector3(forward.x, 0f, forward.z);
            if (flatFwd.sqrMagnitude > 0.001f) flatFwd.Normalize();
            else flatFwd = transform.forward;

            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                Vector3 diff = e.transform.position - transform.position;
                diff.y = 0f;
                float dist = diff.magnitude;
                if (dist > 20f + (e.IsBoss ? e.HitRadius : 0f) || dist < 0.01f) continue;
                float dot = Vector3.Dot(flatFwd, diff / dist);
                float score = dist * (dot >= 0.1f ? 0.78f : 1.15f);
                if (score < bestFirstScore)
                {
                    bestFirstScore = score;
                    firstTarget = e;
                }
            }

            ProceduralEnemy secondTarget = null;
            float bestSecond = 20f * 20f;
            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e == null || e.IsDead || e == firstTarget) continue;
                Vector3 diff = e.transform.position - transform.position;
                diff.y = 0f;
                if (diff.sqrMagnitude < bestSecond)
                {
                    bestSecond = diff.sqrMagnitude;
                    secondTarget = e;
                }
            }

            // Nếu tìm thấy quái gần -> xoay mặt nhân vật & hướng phóng về đúng mục tiêu!
            Vector3 fireFwd = flatFwd;
            if (firstTarget != null)
            {
                Vector3 toFirst = firstTarget.transform.position - transform.position;
                toFirst.y = 0f;
                if (toFirst.sqrMagnitude > 0.01f)
                    fireFwd = toFirst.normalized;
            }

            for (int s = 0; s < _spiritSwords.Length && fired < 2; s++)
            {
                var sw = _spiritSwords[s];
                if (sw == null || sw.IsFlying) continue;
                ProceduralEnemy target = fired == 0 ? firstTarget : (secondTarget ?? firstTarget);
                StartCoroutine(FireSingleSpiritSwordRoutine(sw, target, fireFwd, 22f * mult, attackSeqId));
                fired++;
            }
        }

        private SpiritSwordAgent GetIdleSpiritSwordPreferred(bool preferRight)
        {
            if (_spiritSwords == null) return null;
            int start = preferRight ? 3 : 0;
            for (int k = 0; k < _spiritSwords.Length; k++)
            {
                int idx = (start + k) % _spiritSwords.Length;
                if (_spiritSwords[idx] != null && !_spiritSwords[idx].IsFlying)
                    return _spiritSwords[idx];
            }
            return null;
        }

        private SpiritSwordAgent GetIdleSpiritSword()
        {
            return GetIdleSpiritSwordPreferred(true);
        }

        private IEnumerator MeleeSlashSpiritSwordRoutine(SpiritSwordAgent sw, int step, Vector3 forward)
        {
            if (sw == null || sw.Root == null) yield break;
            int mySeq = _domainActivationSeq;
            sw.IsFlying = true;

            Vector3 flatFwd = new Vector3(forward.x, 0f, forward.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = transform.forward;
            flatFwd.Normalize();
            Vector3 flatRight = Vector3.Cross(Vector3.up, flatFwd).normalized;

            // Nếu có quái phía trước trong 7.5m thì vươn cung kiếm tới sát quái
            float reach = 3.2f;
            ProceduralEnemy frontTarget = FindNearestEnemy(transform.position + flatFwd * 3.0f, 5.5f);
            if (frontTarget != null)
            {
                Vector3 toEnemy = frontTarget.transform.position - transform.position;
                toEnemy.y = 0f;
                if (Vector3.Dot(flatFwd, toEnemy.normalized) > 0.25f)
                    reach = Mathf.Clamp(toEnemy.magnitude, 2.5f, 5.6f);
            }

            Vector3 startPos = sw.Root.transform.position;
            float sideSign = step == 1 ? 1f : -1f; // Step 1: từ phải -> trái; Step 2: từ trái -> phải
            float slashDur = 0.25f;
            float t = 0f;
            Vector3 prevArcPos = startPos;

            while (t < slashDur && (IsEquippedVisible || IsDomainActive) && mySeq == _domainActivationSeq && sw.Root != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / slashDur);
                float ease = 1f - Mathf.Pow(Mathf.Max(0f, 1f - r), 2.5f);

                float angDeg = Mathf.Lerp(sideSign * 72f, -sideSign * 76f, ease);
                float angRad = angDeg * Mathf.Deg2Rad;
                float curDist = Mathf.Lerp(1.8f, reach, Mathf.Sin(ease * Mathf.PI * 0.5f));
                float arcY = Mathf.Lerp(0.75f, -0.35f, ease);

                Vector3 pivotCenter = transform.position + Vector3.up * 1.25f;
                Vector3 arcPos = pivotCenter + (flatFwd * Mathf.Cos(angRad) + flatRight * Mathf.Sin(angRad)) * curDist + Vector3.up * arcY;

                float entryBlend = Mathf.Clamp01(r / 0.22f);
                Vector3 worldPos = Vector3.Lerp(startPos, arcPos, entryBlend);
                Vector3 tangent = worldPos - prevArcPos;
                if (tangent.sqrMagnitude > 0.0004f)
                    sw.Root.transform.rotation = Quaternion.LookRotation(tangent.normalized, Vector3.up);
                else
                    sw.Root.transform.rotation = Quaternion.LookRotation((arcPos - pivotCenter).normalized, Vector3.up);

                sw.Root.transform.position = worldPos;
                prevArcPos = worldPos;
                yield return null;
            }

            // Bay vòng về khe sau lưng
            float backDur = 0.18f;
            float b = 0f;
            Vector3 fromPos = sw.Root != null ? sw.Root.transform.position : transform.position;
            Quaternion fromRot = sw.Root != null ? sw.Root.transform.rotation : Quaternion.identity;

            while (b < backDur && (IsEquippedVisible || IsDomainActive) && mySeq == _domainActivationSeq && sw.Root != null)
            {
                b += Time.deltaTime;
                float r = Mathf.Clamp01(b / backDur);
                Vector3 slotWorld = transform.TransformPoint(GetTargetBackSlotLocalPos(sw));
                Quaternion slotWorldRot = transform.rotation * sw.SlotLocalRot;
                sw.Root.transform.position = Vector3.Lerp(fromPos, slotWorld, r);
                sw.Root.transform.rotation = Quaternion.Slerp(fromRot, slotWorldRot, r);
                yield return null;
            }

            if (mySeq == _domainActivationSeq)
            {
                if (sw.Root != null)
                {
                    sw.Root.transform.localPosition = GetTargetBackSlotLocalPos(sw);
                    sw.Root.transform.localRotation = sw.SlotLocalRot;
                }
                sw.IsFlying = false;
            }
        }

        private IEnumerator Spin360SpiritSwordRoutine(SpiritSwordAgent sw, float startAngleDeg)
        {
            if (sw == null || sw.Root == null) yield break;
            int mySeq = _domainActivationSeq;
            sw.IsFlying = true;

            Vector3 startPos = sw.Root.transform.position;
            const float orbitDur = 0.28f;
            const float orbitRadius = 3.2f;
            float t = 0f;

            while (t < orbitDur && (IsEquippedVisible || IsDomainActive) && mySeq == _domainActivationSeq && sw.Root != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / orbitDur);
                float angRad = (startAngleDeg + r * 360f) * Mathf.Deg2Rad;
                Vector3 center = transform.position + Vector3.up * 1.15f;
                Vector3 orbitOffset = new Vector3(Mathf.Cos(angRad) * orbitRadius, 0f, Mathf.Sin(angRad) * orbitRadius);
                Vector3 orbitPos = center + orbitOffset;
                Vector3 tangent = new Vector3(-Mathf.Sin(angRad), 0f, Mathf.Cos(angRad));

                float blend = Mathf.Clamp01(r / 0.18f);
                sw.Root.transform.position = Vector3.Lerp(startPos, orbitPos, blend);
                sw.Root.transform.rotation = Quaternion.LookRotation(tangent, Vector3.up);
                yield return null;
            }

            float backDur = 0.18f;
            float b = 0f;
            Vector3 fromPos = sw.Root != null ? sw.Root.transform.position : transform.position;
            Quaternion fromRot = sw.Root != null ? sw.Root.transform.rotation : Quaternion.identity;

            while (b < backDur && (IsEquippedVisible || IsDomainActive) && mySeq == _domainActivationSeq && sw.Root != null)
            {
                b += Time.deltaTime;
                float r = Mathf.Clamp01(b / backDur);
                Vector3 slotWorld = transform.TransformPoint(GetTargetBackSlotLocalPos(sw));
                Quaternion slotWorldRot = transform.rotation * sw.SlotLocalRot;
                sw.Root.transform.position = Vector3.Lerp(fromPos, slotWorld, r);
                sw.Root.transform.rotation = Quaternion.Slerp(fromRot, slotWorldRot, r);
                yield return null;
            }

            if (mySeq == _domainActivationSeq)
            {
                if (sw.Root != null)
                {
                    sw.Root.transform.localPosition = GetTargetBackSlotLocalPos(sw);
                    sw.Root.transform.localRotation = sw.SlotLocalRot;
                }
                sw.IsFlying = false;
            }
        }

        private IEnumerator SkyTossSpiritSwordRoutine(SpiritSwordAgent sw, Vector3 skyTargetPos)
        {
            if (sw == null || sw.Root == null) yield break;
            int mySeq = _domainActivationSeq;
            sw.IsFlying = true;

            Vector3 startPos = sw.Root.transform.position;
            const float upDur = 0.24f;
            float t = 0f;
            while (t < upDur && (IsEquippedVisible || IsDomainActive) && mySeq == _domainActivationSeq && sw.Root != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / upDur);
                float ease = 1f - (1f - r) * (1f - r);
                sw.Root.transform.position = Vector3.Lerp(startPos, skyTargetPos, ease);
                sw.Root.transform.Rotate(880f * Time.deltaTime, 340f * Time.deltaTime, 0f);
                yield return null;
            }

            yield return new WaitForSeconds(0.06f);

            const float backDur = 0.20f;
            float b = 0f;
            Vector3 fromPos = sw.Root != null ? sw.Root.transform.position : skyTargetPos;
            while (b < backDur && (IsEquippedVisible || IsDomainActive) && mySeq == _domainActivationSeq && sw.Root != null)
            {
                b += Time.deltaTime;
                float r = Mathf.Clamp01(b / backDur);
                Vector3 slotWorld = transform.TransformPoint(GetTargetBackSlotLocalPos(sw));
                sw.Root.transform.position = Vector3.Lerp(fromPos, slotWorld, r);
                sw.Root.transform.rotation = Quaternion.Slerp(sw.Root.transform.rotation, transform.rotation * sw.SlotLocalRot, r);
                yield return null;
            }

            if (mySeq == _domainActivationSeq)
            {
                if (sw.Root != null)
                {
                    sw.Root.transform.localPosition = GetTargetBackSlotLocalPos(sw);
                    sw.Root.transform.localRotation = sw.SlotLocalRot;
                }
                sw.IsFlying = false;
            }
        }

        private IEnumerator FireSingleSpiritSwordRoutine(SpiritSwordAgent sw, ProceduralEnemy target, Vector3 fallbackForward, float dmg, int attackSeqId = -1)
        {
            if (sw == null || sw.Root == null) yield break;
            int mySeq = _domainActivationSeq;
            sw.IsFlying = true;
            float mult = attackSeqId >= 0 ? 1f : (EnsureStats() != null ? _stats.Skill2DamageMultiplier : 1f);
            float finalDmg = dmg * mult;

            Vector3 startPos = sw.Root.transform.position;
            Vector3 flatFwd = new Vector3(fallbackForward.x, 0f, fallbackForward.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = transform.forward;
            flatFwd.Normalize();

            Vector3 fallbackEnd = transform.position + flatFwd * 15f + Vector3.up * 1.3f;
            Vector3 arcSide = transform.right * (sw.SlotIndex < 3 ? -1.4f : 1.4f) + Vector3.up * 0.9f;

            float outDur = 0.24f;
            float t = 0f;
            Vector3 hitPoint = fallbackEnd;
            var hitByLine = new HashSet<ProceduralEnemy>();

            while (t < outDur && (IsEquippedVisible || IsDomainActive) && mySeq == _domainActivationSeq && sw.Root != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / outDur);
                float ease = 1f - Mathf.Pow(Mathf.Max(0f, 1f - r), 2f);

                if (target != null && !target.IsDead)
                    hitPoint = target.transform.position + Vector3.up * (target.IsBoss ? 2.4f : 1.25f);

                Vector3 bezier = Vector3.Lerp(startPos, hitPoint, ease) + arcSide * Mathf.Sin(r * Mathf.PI);
                Vector3 nextDir = (hitPoint - bezier);
                if (nextDir.sqrMagnitude > 0.001f)
                    sw.Root.transform.rotation = Quaternion.LookRotation(nextDir.normalized);
                sw.Root.transform.position = bezier;

                // Nếu bay thẳng không có target khóa thì cắt qua quái trên đường
                if (target == null)
                {
                    var enemies = ProceduralEnemy.ActiveEnemies;
                    for (int ei = enemies.Count - 1; ei >= 0; ei--)
                    {
                        var e = enemies[ei];
                        if (e == null || e.IsDead || hitByLine.Contains(e)) continue;
                        Vector3 diff = e.transform.position - bezier;
                        diff.y = 0f;
                        float effR = 1.8f + (e.IsBoss ? e.HitRadius : 0f);
                        if (diff.sqrMagnitude <= effR * effR)
                        {
                            hitByLine.Add(e);
                            e.TakeDamage(finalDmg);
                            if (attackSeqId >= 0 && IsDomainActive)
                                OnDomainAttackHitConfirmed?.Invoke(attackSeqId);
                        }
                    }
                }

                yield return null;
            }

            if ((IsEquippedVisible || IsDomainActive) && mySeq == _domainActivationSeq && target != null && !target.IsDead)
            {
                target.TakeDamage(finalDmg);
                if (attackSeqId >= 0 && IsDomainActive)
                    OnDomainAttackHitConfirmed?.Invoke(attackSeqId);
            }

            // Bay vòng về vị trí sau lưng nhân vật
            float backDur = 0.22f;
            float b = 0f;
            Vector3 fromPos = sw.Root != null ? sw.Root.transform.position : hitPoint;
            while (b < backDur && (IsEquippedVisible || IsDomainActive) && mySeq == _domainActivationSeq && sw.Root != null)
            {
                b += Time.deltaTime;
                float r = Mathf.Clamp01(b / backDur);
                Vector3 slotWorld = transform.TransformPoint(GetTargetBackSlotLocalPos(sw));
                sw.Root.transform.position = Vector3.Lerp(fromPos, slotWorld, r);
                Quaternion worldIdleRot = transform.rotation * sw.SlotLocalRot;
                sw.Root.transform.rotation = Quaternion.Slerp(sw.Root.transform.rotation, worldIdleRot, r);
                yield return null;
            }

            if (mySeq == _domainActivationSeq)
            {
                if (sw.Root != null)
                {
                    sw.Root.transform.localPosition = GetTargetBackSlotLocalPos(sw);
                    sw.Root.transform.localRotation = sw.SlotLocalRot;
                }
                sw.IsFlying = false;
            }
        }

        private ProceduralEnemy FindNearestEnemy(Vector3 origin, float maxRadius)
        {
            var enemies = ProceduralEnemy.ActiveEnemies;
            float bestSq = maxRadius * maxRadius;
            ProceduralEnemy best = null;
            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                Vector3 diff = e.transform.position - origin;
                diff.y = 0f;
                float sq = diff.sqrMagnitude;
                if (sq < bestSq)
                {
                    bestSq = sq;
                    best = e;
                }
            }
            return best;
        }

        public void SpawnSwordCrescentSlash(int step, Vector3 origin, Quaternion rot)
        {
            EnsureSharedBladeAssets();
            bool isRedBlade = RedLootInventory.HasEquippedRedWeapon(HeroClass.KiemThanh);

            if (step == 3)
            {
                Vector3 ringPos = origin + Vector3.up * 1.15f;
                Color ringOuter = isRedBlade ? new Color(0.98f, 0.10f, 0.08f) : new Color(0.72f, 0.24f, 1.0f);
                Color ringCore = isRedBlade ? new Color(1.0f, 0.82f, 0.20f) : new Color(1.0f, 0.86f, 0.38f);
                StartCoroutine(RingBurstRoutine(ringPos, ringOuter, ringCore, isRedBlade ? 5.2f : 4.6f, 0.36f));
                LaunchMoonBladeWave(ringPos, rot * Vector3.forward);
                return;
            }

            bool isStep1 = (step == 1);
            float roll = isStep1 ? -36f : 36f;
            float yawStart = isStep1 ? 40f : -40f;
            float yawEnd = isStep1 ? -44f : 44f;

            Color outerCol, coreCol;
            if (isRedBlade)
            {
                outerCol = isStep1 ? new Color(0.96f, 0.08f, 0.06f, 0.94f) : new Color(0.86f, 0.04f, 0.14f, 0.94f);
                coreCol = isStep1 ? new Color(1.0f, 0.80f, 0.18f, 0.98f) : new Color(1.0f, 0.52f, 0.12f, 0.98f);
            }
            else
            {
                outerCol = isStep1 ? new Color(0.22f, 0.78f, 1.0f, 0.90f) : new Color(0.48f, 0.36f, 1.0f, 0.90f);
                coreCol = isStep1 ? new Color(0.75f, 0.96f, 1.0f, 0.95f) : new Color(0.65f, 0.85f, 1.0f, 0.95f);
            }

            if (!isStep1)
                SpawnAfterimage(transform.position, transform.rotation);

            StartCoroutine(DirectionalBladeArcRoutine(origin + Vector3.up * 1.25f, rot, roll, yawStart, yawEnd, outerCol, coreCol));
            if (isRedBlade)
            {
                // Huyết Long Kiếm chém ra thêm lưỡi lửa chéo thứ 2 + vòng xung kích nhiệt đỏ cực sắc!
                StartCoroutine(DirectionalBladeArcRoutine(
                    origin + Vector3.up * 1.28f, rot, roll + (isStep1 ? 18f : -18f),
                    yawStart * 1.08f, yawEnd * 1.08f,
                    new Color(0.20f, 0.02f, 0.03f, 0.88f),
                    new Color(1.0f, 0.24f, 0.08f, 0.96f)));
                StartCoroutine(RingBurstRoutine(origin + (rot * Vector3.forward) * 1.8f + Vector3.up * 1.15f,
                    new Color(0.96f, 0.12f, 0.08f), new Color(1.0f, 0.78f, 0.20f), 2.4f, 0.22f));
            }
        }

        private IEnumerator DirectionalBladeArcRoutine(Vector3 center, Quaternion baseRot, float roll, float yawStart, float yawEnd, Color outerCol, Color coreCol)
        {
            float dur = 0.28f;
            var root = new GameObject("BladeCrescentSlashVFX");
            root.transform.position = center + (baseRot * Vector3.forward) * 0.65f;
            root.transform.rotation = baseRot * Quaternion.Euler(0f, yawStart, roll);
            _transientRoots.Add(root);

            var outerMr = CreateVfxObj("Outer", root.transform, Vector3.zero, Quaternion.identity, new Vector3(2.8f, 2.2f, 2.8f), _crescentMesh, _sharedAlphaMat);
            var coreMr = CreateVfxObj("Core", root.transform, new Vector3(0f, 0f, 0.08f), Quaternion.identity, new Vector3(2.55f, 1.2f, 2.55f), _crescentMesh, _sharedAddMat);
            var mpb = new MaterialPropertyBlock();

            Vector3 fwd = baseRot * Vector3.forward;
            Vector3 startPos = root.transform.position;
            float t = 0f;

            while (t < dur && root != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                float ease = 1f - Mathf.Pow(Mathf.Max(0f, 1f - r), 2.5f);

                root.transform.position = startPos + fwd * (0.95f * ease);
                root.transform.rotation = baseRot * Quaternion.Euler(0f, Mathf.Lerp(yawStart, yawEnd, ease), roll);
                float scaleMul = Mathf.Lerp(0.85f, 1.22f, ease);
                root.transform.localScale = new Vector3(scaleMul, Mathf.Lerp(1.0f, 0.65f, r), scaleMul);

                SetColorBlock(outerMr, mpb, new Color(outerCol.r, outerCol.g, outerCol.b, (1f - r * r) * outerCol.a));
                SetColorBlock(coreMr, mpb, new Color(coreCol.r, coreCol.g, coreCol.b, (1f - r) * coreCol.a));
                yield return null;
            }

            _transientRoots.Remove(root);
            if (root != null) Destroy(root);
        }

        private IEnumerator RingBurstRoutine(Vector3 center, Color outerCol, Color coreCol, float maxRadius, float dur)
        {
            EnsureSharedBladeAssets();

            var root = new GameObject("BladeRingBurstVFX");
            root.transform.position = center;
            _transientRoots.Add(root);

            var outerMr = CreateVfxObj("RingOuter", root.transform, Vector3.zero, Quaternion.identity, Vector3.one, _fullRingMesh, _sharedAlphaMat);
            var coreMr = CreateVfxObj("RingCore", root.transform, new Vector3(0f, 0.05f, 0f), Quaternion.identity, new Vector3(0.92f, 0.6f, 0.92f), _fullRingMesh, _sharedAddMat);
            var mpb = new MaterialPropertyBlock();

            float t = 0f;
            while (t < dur && root != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                float ease = 1f - Mathf.Pow(Mathf.Max(0f, 1f - r), 2.2f);
                float curR = Mathf.Lerp(1.2f, maxRadius, ease);

                root.transform.localScale = new Vector3(curR, Mathf.Lerp(1.2f, 0.4f, r), curR);
                root.transform.Rotate(0f, 240f * Time.deltaTime, 0f);

                SetColorBlock(outerMr, mpb, new Color(outerCol.r, outerCol.g, outerCol.b, (1f - r) * 0.92f));
                SetColorBlock(coreMr, mpb, new Color(coreCol.r, coreCol.g, coreCol.b, (1f - r) * 0.95f));
                yield return null;
            }

            _transientRoots.Remove(root);
            if (root != null) Destroy(root);
        }

        public void LaunchMoonBladeWave(Vector3 origin, Vector3 forward)
        {
            EnsureSharedBladeAssets();
            Vector3 flatFwd = new Vector3(forward.x, 0f, forward.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = transform.forward;
            flatFwd.Normalize();

            StartCoroutine(MoonBladeWaveRoutine(origin, flatFwd));
        }

        private IEnumerator MoonBladeWaveRoutine(Vector3 origin, Vector3 flatFwd)
        {
            var root = new GameObject("MoonBladeWave");
            root.transform.position = origin;
            root.transform.rotation = Quaternion.LookRotation(flatFwd) * Quaternion.Euler(0f, 0f, 14f);
            _transientRoots.Add(root);

            bool isRedBlade = RedLootInventory.HasEquippedRedWeapon(HeroClass.KiemThanh);
            float scaleMul = isRedBlade ? 1.18f : 1.0f;
            var outerMr = CreateVfxObj("WaveOuter", root.transform, Vector3.zero, Quaternion.identity, new Vector3(2.8f, 2.0f, 2.5f) * scaleMul, _crescentMesh, _sharedAlphaMat);
            var coreMr = CreateVfxObj("WaveCore", root.transform, new Vector3(0f, 0f, 0.1f), Quaternion.identity, new Vector3(2.4f, 1.3f, 2.2f) * scaleMul, _crescentMesh, _sharedAddMat);
            var mpb = new MaterialPropertyBlock();

            var hitEnemies = new HashSet<ProceduralEnemy>();
            const float totalDist = 15f;
            const float speed = 30f;
            const float dur = totalDist / speed; // 0.50s

            float t = 0f;
            while (t < dur && root != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                Vector3 curPos = origin + flatFwd * (speed * t);
                root.transform.position = curPos;

                float fade = r < 0.72f ? 1f : Mathf.Clamp01(1f - (r - 0.72f) / 0.28f);
                if (isRedBlade)
                {
                    SetColorBlock(outerMr, mpb, new Color(0.98f, 0.10f, 0.08f, 0.94f * fade));
                    SetColorBlock(coreMr, mpb, new Color(1.0f, 0.84f, 0.20f, 0.98f * fade));
                }
                else
                {
                    SetColorBlock(outerMr, mpb, new Color(0.56f, 0.26f, 1.0f, 0.90f * fade));
                    SetColorBlock(coreMr, mpb, new Color(0.55f, 0.96f, 1.0f, 0.96f * fade));
                }

                var enemies = ProceduralEnemy.ActiveEnemies;
                for (int ei = enemies.Count - 1; ei >= 0; ei--)
                {
                    var e = enemies[ei];
                    if (e == null || e.IsDead || hitEnemies.Contains(e)) continue;
                    Vector3 diff = e.transform.position - curPos;
                    diff.y = 0f;
                    if (diff.sqrMagnitude <= 2.3f * 2.3f)
                    {
                        hitEnemies.Add(e);
                        float atkMult = EnsureStats() != null ? _stats.BasicAttackMultiplier : 1f;
                        e.TakeDamage(45f * atkMult);
                        if (!e.IsDead) e.ApplySwordMark(4.0f, 9f * atkMult, 1);
                        if (IsDomainActive)
                            OnDomainAttackHitConfirmed?.Invoke(-1);
                    }
                }

                yield return null;
            }

            _transientRoots.Remove(root);
            if (root != null) Destroy(root);
        }

        public void ExecuteJudgementCut(Vector3 dashStart, Vector3 dashEnd, Vector3 forward, Action<float, float> onCameraShake, float extraDamageMul = 1f)
        {
            EnsureSharedBladeAssets();
            StartCoroutine(JudgementCutRoutine(dashStart, dashEnd, forward, onCameraShake, extraDamageMul));
        }

        private IEnumerator JudgementCutRoutine(Vector3 dashStart, Vector3 dashEnd, Vector3 forward, Action<float, float> onCameraShake, float extraDamageMul = 1f)
        {
            // 1. Dư ảnh tốc độ & tia kiếm rạch không gian sắc lẹm nối dashStart -> dashEnd
            for (int i = 0; i < 4; i++)
            {
                float ratio = i / 3f;
                Vector3 p = Vector3.Lerp(dashStart, dashEnd, ratio);
                SpawnAfterimage(p, Quaternion.LookRotation(forward));
            }
            StartCoroutine(DashStreakRoutine(dashStart + Vector3.up * 1.15f, dashEnd + Vector3.up * 1.15f));

            // 2. Chọn mục tiêu chính dọc đường lướt & tự động canh kích thước vòng Nguyên Tử Trảm vừa khít theo kích cỡ mục tiêu!
            Vector3 cutCenter = Vector3.Lerp(dashStart, dashEnd, 0.7f) + Vector3.up * 1.45f;
            ProceduralEnemy primaryTarget = null;
            float bestEffDist = 11.0f;
            var enemies = ProceduralEnemy.ActiveEnemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                float dist = Mathf.Sqrt(DistanceSqPointToSegmentXZ(e.transform.position, dashStart, dashEnd));
                float effDist = dist - e.HitRadius;
                if (effDist < bestEffDist)
                {
                    bestEffDist = effDist;
                    primaryTarget = e;
                }
            }

            float radius;
            float vfxScaleMul;
            if (primaryTarget != null && primaryTarget.enemyType == EnemyType.AncientDragonBoss)
            {
                // Boss Rồng khổng lồ 1:1 -> tạo lồng & vệt chém Nguyên Tử Trảm cực đại ôm trọn toàn thân con Rồng!
                cutCenter = primaryTarget.GetDragonIntroLookPoint();
                radius = IsDomainActive ? 17.5f : 15.0f;
                vfxScaleMul = 2.35f;
            }
            else if (primaryTarget != null && primaryTarget.IsBoss)
            {
                // Boss nhỏ (Cốt Vương, Lôi Đế, Hỏa Hoa Nữ Hoàng) -> vệt chém & vòng cắt vừa vặn ôm thân Boss nhỏ
                cutCenter = primaryTarget.transform.position + Vector3.up * 2.6f;
                radius = IsDomainActive ? 6.4f : 5.4f;
                vfxScaleMul = 1.0f;
            }
            else
            {
                if (primaryTarget != null)
                    cutCenter = primaryTarget.transform.position + Vector3.up * 1.35f;
                radius = IsDomainActive ? 4.8f : 4.0f;
                vfxScaleMul = 0.85f;
            }

            float totalDmg = (IsDomainActive ? 205f : 155f) * Mathf.Max(1f, extraDamageMul);

            // Khóa CHOÁNG ngay lập tức toàn bộ quái/Boss trong vùng Thứ Nguyên Trảm để đứng yên nhận trọn chuỗi chém!
            ApplyJudgementStunInRadius(cutCenter, radius, 1.25f);

            if (_activeJudgementCuts >= MaxActiveJudgementCuts)
            {
                DamageAndSwordMarkInRadius(cutCenter, radius, totalDmg, 3, true, 0.85f, true);
                onCameraShake?.Invoke(0.32f, 0.48f);
                yield break;
            }

            _activeJudgementCuts++;
            _instanceJudgementCuts++;

            var cutRoot = new GameObject("JudgementCutSphereRoot");
            cutRoot.transform.position = cutCenter;
            _transientRoots.Add(cutRoot);

            // Tính vị trí mặt đất ngay dưới lồng để vẽ Vòng Ấn Khóa Không Gian dưới chân mục tiêu
            Vector3 groundLocalPos = new Vector3(0f, -1.25f, 0f);
            if (Physics.Raycast(cutCenter + Vector3.up * 2f, Vector3.down, out RaycastHit gHit, 25f))
                groundLocalPos = new Vector3(0f, (gHit.point.y - cutCenter.y) + 0.10f, 0f);

            // LỚP 1: Lõi không gian Tím Đen Hắc Diện (tạo độ tương phản sâu giúp 22 lưỡi chém sắc như dao cạo!)
            var voidCoreMr = CreateVfxObj("VoidCoreSphere", cutRoot.transform, Vector3.zero, Quaternion.identity,
                Vector3.one * 0.5f, _unitSphereMesh, _sharedAlphaMat);
            // Viền vỏ hào quang Xanh Lam cực mảnh bao ngoài cầu không gian
            var outerRimSphereMr = CreateVfxObj("OuterPrismSphere", cutRoot.transform, Vector3.zero, Quaternion.identity,
                Vector3.one * 0.55f, _unitSphereMesh, _sharedAddMat);

            // LỚP 2: 3 Vòng Cắt Thứ Nguyên 3 trục (Xanh Lam Băng / Tím Điện / Trắng Bạc) xoay ngược chiều cực nhanh
            var cageRings = new MeshRenderer[3];
            Quaternion[] cageInitRots =
            {
                Quaternion.Euler(16f, 0f, -18f),
                Quaternion.Euler(-48f, 35f, 24f),
                Quaternion.Euler(68f, -40f, 12f)
            };
            for (int c = 0; c < 3; c++)
                cageRings[c] = CreateVfxObj($"SpaceCageRing_{c}", cutRoot.transform, Vector3.zero, cageInitRots[c],
                    Vector3.one * 0.5f, _fullRingMesh, _sharedAddMat);

            // LỚP 3: Vòng Ấn Khóa Chân trên mặt đất báo hiệu vùng đang bị Choáng Đứng Yên
            var groundLockOuter = CreateVfxObj("GroundLockOuter", cutRoot.transform, groundLocalPos, Quaternion.identity,
                new Vector3(radius * 0.96f, 0.28f, radius * 0.96f), _fullRingMesh, _sharedAddMat);
            var groundLockInner = CreateVfxObj("GroundLockInner", cutRoot.transform, groundLocalPos + Vector3.up * 0.03f, Quaternion.Euler(0f, 45f, 0f),
                new Vector3(radius * 0.62f, 0.22f, radius * 0.62f), _fullRingMesh, _sharedAddMat);

            // LỚP 4: 3 Vệt Chém Trăng Khuyết quét xoay điên cuồng bên trong quả cầu không gian
            var arcMrs = new MeshRenderer[3];
            for (int a = 0; a < 3; a++)
            {
                arcMrs[a] = CreateVfxObj($"InternalArc_{a}", cutRoot.transform, Vector3.zero,
                    Quaternion.Euler(a * 55f - 40f, a * 120f, a * 35f),
                    Vector3.one * (radius * 0.82f), _crescentMesh, _sharedAddMat);
            }

            // LỚP 5: 22 Lưỡi Cắt Thứ Nguyên 2 đầu nhọn chữ thập 3D (_razorSlashMesh) — mỗi nhát có Viền Màu + Lõi Dao Trắng Bạc sắc nét!
            const int cutCount = 22;
            var slashOuterMrs = new MeshRenderer[cutCount];
            var slashCoreMrs = new MeshRenderer[cutCount];
            var slashOrigScales = new Vector3[cutCount];
            var slashSpawnTimes = new float[cutCount];
            var slashUseCyan = new bool[cutCount];

            for (int i = 0; i < cutCount; i++)
            {
                Vector3 randOffset = UnityEngine.Random.insideUnitSphere * (radius * 0.52f);
                Quaternion randRot = Quaternion.Euler(
                    UnityEngine.Random.Range(-78f, 78f),
                    UnityEngine.Random.Range(0f, 360f),
                    UnityEngine.Random.Range(-78f, 78f));
                float len = UnityEngine.Random.Range(radius * 1.65f, radius * 2.55f);
                float thick = UnityEngine.Random.Range(0.24f, 0.42f) * vfxScaleMul;
                Vector3 sc = new Vector3(len, thick, thick);

                var outerMr = CreateVfxObj($"SpaceCutOuter_{i}", cutRoot.transform, randOffset, randRot, sc, _razorSlashMesh, _sharedAddMat);
                var coreMr = CreateVfxObj($"SpaceCutCore_{i}", outerMr.transform, Vector3.zero, Quaternion.identity,
                    new Vector3(0.96f, 0.36f, 0.36f), _razorSlashMesh, _sharedAddMat);
                outerMr.gameObject.SetActive(false);

                slashOuterMrs[i] = outerMr;
                slashCoreMrs[i] = coreMr;
                slashOrigScales[i] = sc;
                slashSpawnTimes[i] = 0.02f + (i / (float)cutCount) * 0.54f;
                slashUseCyan[i] = (i % 3 != 2);
            }

            // LỚP 6: 16 Mảnh Kính Không Gian Vỡ Vụn (_glassShardMesh) + Vòng Sóng Xung Kích lúc kết liễu (t = 0.72s)
            const int shardCount = 16;
            var shardMrs = new MeshRenderer[shardCount];
            var shardDirs = new Vector3[shardCount];
            var shardRots = new Vector3[shardCount];
            var shardScales = new float[shardCount];
            for (int s = 0; s < shardCount; s++)
            {
                Vector3 dir = UnityEngine.Random.onUnitSphere;
                dir.y = Mathf.Clamp(dir.y, -0.35f, 0.85f);
                if (dir.sqrMagnitude < 0.01f) dir = Vector3.up;
                dir.Normalize();

                var smr = CreateVfxObj($"GlassShard_{s}", cutRoot.transform, dir * (radius * 0.35f),
                    UnityEngine.Random.rotation, Vector3.one * 0.5f, _glassShardMesh,
                    (s % 3 == 0) ? _sharedAlphaMat : _sharedAddMat);
                smr.gameObject.SetActive(false);
                shardMrs[s] = smr;
                shardDirs[s] = dir;
                shardRots[s] = new Vector3(
                    UnityEngine.Random.Range(-520f, 520f),
                    UnityEngine.Random.Range(-520f, 520f),
                    UnityEngine.Random.Range(-520f, 520f));
                shardScales[s] = UnityEngine.Random.Range(0.55f, 1.20f) * vfxScaleMul;
            }
            var shatterShockMr = CreateVfxObj("ShatterShockRing", cutRoot.transform, Vector3.zero,
                Quaternion.Euler(10f, 0f, -8f), Vector3.one * 0.4f, _fullRingMesh, _sharedAddMat);
            shatterShockMr.gameObject.SetActive(false);

            bool redBladeCut = RedLootInventory.HasEquippedRedWeapon(HeroClass.KiemThanh);
            Light cutLight = null;
            bool countedLight = false;
            if (_activeSwordLights < MaxActiveSwordLights)
            {
                cutLight = cutRoot.AddComponent<Light>();
                cutLight.type = LightType.Point;
                cutLight.color = redBladeCut ? new Color(1.0f, 0.22f, 0.10f) : new Color(0.32f, 0.82f, 1.0f);
                cutLight.range = Mathf.Max(17f, radius * 2.4f);
                cutLight.intensity = 24f;
                cutLight.shadows = LightShadows.None;
                _activeSwordLights++;
                _instanceLights++;
                countedLight = true;
            }

            var mpb = new MaterialPropertyBlock();
            const float detonateTime = 0.72f;
            const float dur = 1.08f;
            float[] tickTimes = { 0.14f, 0.28f, 0.42f, 0.56f };
            int nextTickIdx = 0;
            float tickDmg = totalDmg * 0.15f;
            float finisherDmg = totalDmg * 0.60f;

            float elapsed = 0f;
            bool detonated = false;

            while (elapsed < dur && cutRoot != null)
            {
                elapsed += Time.deltaTime;

                // Phồng sắc gọn trong 0.16s đầu -> nén nhẹ trước khi nổ vỡ lúc 0.72s -> vỡ tung 0.72s..1.08s
                float swell = elapsed < 0.16f ? (1f - Mathf.Pow(1f - elapsed / 0.16f, 3f)) : 1.0f;
                float preDetonateTense = (!detonated && elapsed > 0.58f)
                    ? Mathf.Lerp(1.0f, 0.88f, (elapsed - 0.58f) / (detonateTime - 0.58f))
                    : 1.0f;
                float postR = detonated ? Mathf.Clamp01((elapsed - detonateTime) / (dur - detonateTime)) : 0f;
                float endFade = 1f - postR;

                // 4 Nhịp chém liên hoàn trong quá trình giữ địch CHOÁNG ĐỨNG YÊN trong lồng!
                while (nextTickIdx < tickTimes.Length && elapsed >= tickTimes[nextTickIdx])
                {
                    nextTickIdx++;
                    DamageAndSwordMarkInRadius(cutCenter, radius, tickDmg, 0, false, 0.75f, true);
                    onCameraShake?.Invoke(0.06f, 0.11f);
                }

                // Khoảnh khắc Kết Liễu: NỔ VỠ THỨ NGUYÊN (100% Chí Mạng đỏ rực + khắc 2 tầng Kiếm Ấn + 0.75s Choáng!)
                if (!detonated && elapsed >= detonateTime)
                {
                    detonated = true;
                    onCameraShake?.Invoke(0.38f, 0.64f);
                    DamageAndSwordMarkInRadius(cutCenter, radius + 0.6f, finisherDmg, 2, true, 0.75f, true);

                    for (int s = 0; s < shardCount; s++)
                    {
                        if (shardMrs[s] != null) shardMrs[s].gameObject.SetActive(true);
                    }
                    if (shatterShockMr != null) shatterShockMr.gameObject.SetActive(true);
                }

                // Cập nhật Lõi Không Gian Tím Đen & Vỏ Hào Quang
                if (voidCoreMr != null)
                {
                    float coreScale = radius * 1.72f * swell * preDetonateTense * (detonated ? Mathf.Lerp(1.12f, 0.15f, postR) : 1f);
                    voidCoreMr.transform.localScale = Vector3.one * coreScale;
                    float alpha = detonated ? (0.48f * endFade * endFade) : (0.46f * swell);
                    SetColorBlock(voidCoreMr, mpb, new Color(0.05f, 0.02f, 0.15f, alpha));
                }
                if (outerRimSphereMr != null)
                {
                    float rimScale = radius * 1.84f * swell * preDetonateTense * (detonated ? Mathf.Lerp(1.28f, 1.65f, postR) : 1f);
                    outerRimSphereMr.transform.localScale = Vector3.one * rimScale;
                    float rimAlpha = detonated ? (0.28f * endFade * endFade) : 0.14f;
                    SetColorBlock(outerRimSphereMr, mpb, redBladeCut ? new Color(1.0f, 0.18f, 0.08f, rimAlpha) : new Color(0.20f, 0.72f, 1.0f, rimAlpha));
                }

                // 3 Vòng Cắt 3 trục xoay nhanh sắc nét
                for (int c = 0; c < 3; c++)
                {
                    if (cageRings[c] == null) continue;
                    float spin = (c == 0 ? 460f : (c == 1 ? -540f : 620f)) * Time.deltaTime;
                    cageRings[c].transform.Rotate(0f, spin, (c - 1) * 120f * Time.deltaTime, Space.Self);
                    float cs = radius * (0.98f + c * 0.06f) * swell * preDetonateTense * (detonated ? Mathf.Lerp(1.22f, 1.55f, postR) : 1f);
                    cageRings[c].transform.localScale = new Vector3(cs, 0.35f, cs);

                    Color ringCol = redBladeCut
                        ? (c == 0 ? new Color(1.0f, 0.14f, 0.08f, 0.92f * endFade)
                          : c == 1 ? new Color(1.0f, 0.72f, 0.16f, 0.88f * endFade)
                                   : new Color(1.0f, 0.40f, 0.14f, 0.85f * endFade))
                        : (c == 0 ? new Color(0.18f, 0.92f, 1.0f, 0.92f * endFade)
                          : c == 1 ? new Color(0.68f, 0.26f, 1.0f, 0.88f * endFade)
                                   : new Color(0.88f, 0.96f, 1.0f, 0.85f * endFade));
                    SetColorBlock(cageRings[c], mpb, ringCol);
                }

                // Vòng Ấn Khóa Chân mặt đất xoay tít
                if (groundLockOuter != null)
                {
                    groundLockOuter.transform.Rotate(0f, 240f * Time.deltaTime, 0f, Space.Self);
                    float gs = radius * 0.98f * swell * (detonated ? (1f + postR * 0.25f) : 1f);
                    groundLockOuter.transform.localScale = new Vector3(gs, 0.28f, gs);
                    SetColorBlock(groundLockOuter, mpb, redBladeCut ? new Color(1.0f, 0.16f, 0.08f, 0.84f * endFade) : new Color(0.22f, 0.88f, 1.0f, 0.82f * endFade));
                }
                if (groundLockInner != null)
                {
                    groundLockInner.transform.Rotate(0f, -340f * Time.deltaTime, 0f, Space.Self);
                    float gs = radius * 0.64f * swell * preDetonateTense;
                    groundLockInner.transform.localScale = new Vector3(gs, 0.22f, gs);
                    SetColorBlock(groundLockInner, mpb, redBladeCut ? new Color(1.0f, 0.76f, 0.18f, 0.88f * endFade) : new Color(0.72f, 0.28f, 1.0f, 0.86f * endFade));
                }

                // 3 Vệt Chém Trăng Khuyết quét xoay cực nhanh trong lồng
                for (int a = 0; a < 3; a++)
                {
                    if (arcMrs[a] == null) continue;
                    arcMrs[a].transform.Rotate(0f, (a % 2 == 0 ? 920f : -980f) * Time.deltaTime, 180f * Time.deltaTime, Space.Self);
                    float asScale = radius * (0.76f + a * 0.10f) * swell * preDetonateTense;
                    arcMrs[a].transform.localScale = Vector3.one * asScale;
                    Color arcCol = redBladeCut
                        ? ((a == 1)
                            ? new Color(1.0f, 0.78f, 0.18f, (detonated ? 0.95f : 0.76f) * endFade)
                            : new Color(0.98f, 0.12f, 0.08f, (detonated ? 0.95f : 0.80f) * endFade))
                        : ((a == 1)
                            ? new Color(0.72f, 0.34f, 1.0f, (detonated ? 0.95f : 0.72f) * endFade)
                            : new Color(0.28f, 0.95f, 1.0f, (detonated ? 0.95f : 0.78f) * endFade));
                    SetColorBlock(arcMrs[a], mpb, arcCol);
                }

                // 22 Lưỡi Cắt Thứ Nguyên 2 đầu nhọn sắc như dao cạo (Viền Xanh/Tím + Lõi Dao Trắng Bạc!)
                for (int i = 0; i < cutCount; i++)
                {
                    var outerMr = slashOuterMrs[i];
                    if (outerMr == null) continue;
                    if (elapsed < slashSpawnTimes[i]) continue;

                    if (!outerMr.gameObject.activeSelf)
                        outerMr.gameObject.SetActive(true);

                    float age = elapsed - slashSpawnTimes[i];
                    float snapIn = Mathf.Clamp01(age / 0.06f);
                    float snapEase = 1f - (1f - snapIn) * (1f - snapIn);
                    Vector3 origS = slashOrigScales[i];

                    if (!detonated)
                    {
                        float flash = Mathf.Clamp01(1f - age / 0.20f);
                        float lenScale = origS.x * Mathf.Lerp(0.15f, 1.0f, snapEase);
                        float thickScale = origS.y * (0.85f + flash * 0.95f);
                        outerMr.transform.localScale = new Vector3(lenScale, thickScale, thickScale);

                        Color edgeCol = slashUseCyan[i]
                            ? new Color(0.16f, 0.92f, 1.0f, 0.96f)
                            : new Color(0.66f, 0.26f, 1.0f, 0.96f);
                        SetColorBlock(outerMr, mpb, edgeCol);
                        if (slashCoreMrs[i] != null)
                            SetColorBlock(slashCoreMrs[i], mpb, new Color(0.96f, 0.99f, 1.0f, 0.98f));
                    }
                    else
                    {
                        // Nổ vỡ: tất cả đường rạch lóe Trắng Bạc cực sắc rồi kéo mảnh đứt phăng!
                        float burstLen = origS.x * Mathf.Lerp(1.38f, 1.75f, postR);
                        float burstThick = origS.y * Mathf.Lerp(1.65f, 0.02f, postR);
                        outerMr.transform.localScale = new Vector3(burstLen, burstThick, burstThick);

                        Color burstEdge = Color.Lerp(new Color(0.28f, 0.95f, 1.0f, 1f), new Color(0.55f, 0.22f, 1.0f, 0f), postR);
                        SetColorBlock(outerMr, mpb, burstEdge);
                        if (slashCoreMrs[i] != null)
                            SetColorBlock(slashCoreMrs[i], mpb, new Color(1.0f, 1.0f, 1.0f, endFade));
                    }
                }

                // 16 Mảnh Kính Không Gian vỡ tung xoay tít + Sóng Xung Kích lúc kết liễu
                if (detonated)
                {
                    float burstEase = 1f - (1f - postR) * (1f - postR);
                    for (int s = 0; s < shardCount; s++)
                    {
                        var smr = shardMrs[s];
                        if (smr == null) continue;
                        smr.transform.localPosition = shardDirs[s] * Mathf.Lerp(radius * 0.35f, radius * 1.95f, burstEase);
                        smr.transform.Rotate(shardRots[s] * Time.deltaTime, Space.Self);
                        smr.transform.localScale = Vector3.one * (shardScales[s] * Mathf.Lerp(1.0f, 0.12f, postR));

                        Color shCol = (s % 3 == 0) ? new Color(0.08f, 0.04f, 0.22f, 0.90f * endFade)
                                    : (s % 3 == 1) ? new Color(0.24f, 0.94f, 1.0f, 0.96f * endFade)
                                                   : new Color(0.88f, 0.96f, 1.0f, 0.95f * endFade);
                        SetColorBlock(smr, mpb, shCol);
                    }

                    if (shatterShockMr != null)
                    {
                        float sw = Mathf.Lerp(radius * 0.65f, radius * 2.15f, burstEase);
                        shatterShockMr.transform.localScale = new Vector3(sw, 0.35f * endFade, sw);
                        SetColorBlock(shatterShockMr, mpb, new Color(0.45f, 0.96f, 1.0f, 0.95f * endFade));
                    }
                }

                if (cutLight != null)
                    cutLight.intensity = detonated ? 38f * endFade : 22f;

                yield return null;
            }

            if (countedLight)
            {
                _activeSwordLights = Mathf.Max(0, _activeSwordLights - 1);
                _instanceLights = Mathf.Max(0, _instanceLights - 1);
            }
            _transientRoots.Remove(cutRoot);
            if (cutRoot != null) Destroy(cutRoot);

            _activeJudgementCuts = Mathf.Max(0, _activeJudgementCuts - 1);
            _instanceJudgementCuts = Mathf.Max(0, _instanceJudgementCuts - 1);
        }

        private IEnumerator DashStreakRoutine(Vector3 a, Vector3 b)
        {
            Vector3 diff = b - a;
            float dist = diff.magnitude;
            if (dist < 0.2f) yield break;

            var go = new GameObject("JudgementDashStreak");
            go.transform.position = (a + b) * 0.5f;
            go.transform.rotation = Quaternion.LookRotation(diff.normalized) * Quaternion.Euler(0f, 90f, 0f);
            _transientRoots.Add(go);

            // Tia lướt chém 2 lớp sắc nhọn 2 đầu (Viền Xanh Lam + Lõi Trắng Bạc)
            var outerMr = CreateVfxObj("BeamOuter", go.transform, Vector3.zero, Quaternion.identity,
                new Vector3(dist * 1.12f, 0.42f, 0.42f), _razorSlashMesh, _sharedAddMat);
            var coreMr = CreateVfxObj("BeamCore", outerMr.transform, Vector3.zero, Quaternion.identity,
                new Vector3(0.96f, 0.36f, 0.36f), _razorSlashMesh, _sharedAddMat);
            var mpb = new MaterialPropertyBlock();

            float dur = 0.36f;
            float t = 0f;
            while (t < dur && go != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                float thick = Mathf.Lerp(0.46f, 0.03f, r);
                outerMr.transform.localScale = new Vector3(dist * 1.12f, thick, thick);
                bool redDash = RedLootInventory.HasEquippedRedWeapon(HeroClass.KiemThanh);
                SetColorBlock(outerMr, mpb, redDash ? new Color(0.98f, 0.14f, 0.08f, (1f - r) * 0.96f) : new Color(0.22f, 0.90f, 1.0f, (1f - r) * 0.95f));
                SetColorBlock(coreMr, mpb, redDash ? new Color(1.0f, 0.84f, 0.22f, (1f - r)) : new Color(0.96f, 0.99f, 1.0f, (1f - r)));
                yield return null;
            }

            _transientRoots.Remove(go);
            if (go != null) Destroy(go);
        }

        public GameObject BuildSwordTargetZone(Vector3 pos, float radius = 6.2f)
        {
            EnsureSharedBladeAssets();

            var root = new GameObject("VanKiemTargetZone");
            root.transform.position = pos + Vector3.up * 0.14f;
            root.transform.localScale = new Vector3(radius, 1f, radius);

            var mpb = new MaterialPropertyBlock();
            var ringMr = CreateVfxObj("TargetOuterRing", root.transform, Vector3.zero, Quaternion.identity, new Vector3(1.0f, 0.35f, 1.0f), _fullRingMesh, _sharedAddMat);
            SetColorBlock(ringMr, mpb, new Color(0.38f, 0.85f, 1.0f, 0.86f));

            var fillMr = CreateVfxObj("TargetInnerDisc", root.transform, new Vector3(0f, 0.02f, 0f), Quaternion.Euler(0f, 45f, 0f), new Vector3(1.18f, 0.04f, 1.18f), _unitCubeMesh, _sharedAlphaMat);
            SetColorBlock(fillMr, mpb, new Color(0.55f, 0.22f, 1.0f, 0.30f));

            for (int k = 0; k < 2; k++)
            {
                float rotY = k * 45f;
                for (int s = 0; s < 4; s++)
                {
                    float ang = (s * 90f + rotY) * Mathf.Deg2Rad;
                    Vector3 barPos = new Vector3(Mathf.Cos(ang) * 0.62f, 0.05f, Mathf.Sin(ang) * 0.62f);
                    var barMr = CreateVfxObj($"TargetBar_{k}_{s}", root.transform, barPos, Quaternion.Euler(0f, s * 90f + rotY, 0f),
                        new Vector3(1.24f, 0.04f, 0.045f), _unitCubeMesh, _sharedAddMat);
                    SetColorBlock(barMr, mpb, new Color(1.0f, 0.84f, 0.28f, 0.90f));
                }
            }

            return root;
        }

        public void LaunchVanKiemQuyTong2(Vector3 targetGround, Action<float, float> onCameraShake)
        {
            EnsureSharedBladeAssets();
            ProceduralSfxManager.PlayBladeDomainOpen();
            StartCoroutine(VanKiemAndGiantSwordRoutine(targetGround, onCameraShake));
        }

        private IEnumerator VanKiemAndGiantSwordRoutine(Vector3 targetGround, Action<float, float> onCameraShake)
        {
            if (Physics.Raycast(targetGround + Vector3.up * 15f, Vector3.down, out RaycastHit gHit, 40f))
                targetGround = gHit.point;

            Vector3 sealPos = targetGround + Vector3.up * 9.0f;
            var sealRoot = BuildVanKiemSeal(sealPos, out bool hasSealLight);
            _transientRoots.Add(sealRoot);
            sealRoot.transform.localScale = Vector3.one * 0.15f;

            const float rainDur = 2.2f;
            float elapsed = 0f;
            float spawnTimer = 0f;

            while (elapsed < rainDur && sealRoot != null)
            {
                elapsed += Time.deltaTime;
                spawnTimer += Time.deltaTime;

                float bung = elapsed < 0.25f ? Mathf.Lerp(0.15f, 1f, elapsed / 0.25f) : 1f;
                sealRoot.transform.localScale = Vector3.one * bung;
                sealRoot.transform.Rotate(0f, 95f * Time.deltaTime, 0f);

                if (spawnTimer >= 0.085f)
                {
                    spawnTimer = 0f;
                    Vector2 rnd = UnityEngine.Random.insideUnitCircle * 5.8f;
                    Vector3 spawnPos = sealPos + new Vector3(rnd.x, -0.35f, rnd.y);
                    Vector3 landPos = targetGround + new Vector3(rnd.x, 0.15f, rnd.y);
                    if (Physics.Raycast(landPos + Vector3.up * 8f, Vector3.down, out RaycastHit lHit, 20f))
                        landPos = lHit.point;
                    StartCoroutine(DropVanKiemRainSwordRoutine(spawnPos, landPos));
                }

                yield return null;
            }

            // Pha tụ sáng trên ấn (0.22s) rồi giáng CỰ KIẾM THÁNH 16M!
            var beaconGo = new GameObject("GiantSwordBeacon");
            beaconGo.transform.position = sealPos;
            _transientRoots.Add(beaconGo);
            var beaconMr = CreateVfxObj("BeaconCore", beaconGo.transform, Vector3.zero, Quaternion.identity, new Vector3(0.4f, 18f, 0.4f), _unitCubeMesh, _sharedAddMat);
            var mpb = new MaterialPropertyBlock();

            bool redBladeVk = RedLootInventory.HasEquippedRedWeapon(HeroClass.KiemThanh);
            float chargeT = 0f;
            while (chargeT < 0.22f)
            {
                chargeT += Time.deltaTime;
                float r = Mathf.Clamp01(chargeT / 0.22f);
                if (sealRoot != null) sealRoot.transform.Rotate(0f, 220f * Time.deltaTime, 0f);
                if (beaconMr != null)
                {
                    float w = Mathf.Lerp(0.3f, 2.2f, r);
                    beaconMr.transform.localScale = new Vector3(w, 18f, w);
                    Color bCol = redBladeVk ? new Color(1.0f, 0.22f, 0.08f, Mathf.Sin(r * Mathf.PI) * 0.95f)
                                            : new Color(0.55f, 0.92f, 1.0f, Mathf.Sin(r * Mathf.PI) * 0.95f);
                    SetColorBlock(beaconMr, mpb, bCol);
                }
                yield return null;
            }
            _transientRoots.Remove(beaconGo);
            if (beaconGo != null) Destroy(beaconGo);

            // Tạo Cự Kiếm Thánh dài 16m lao từ độ cao 32m cắm thẳng xuống targetGround trong 0.24s!
            Vector3 skyStart = targetGround + Vector3.up * 32f;
            var giantSword = BuildGiantHolySword(skyStart, out MeshRenderer[] giantMrs, out Color[] giantBaseCols);
            _transientRoots.Add(giantSword);

            const float dropDur = 0.24f;
            float dt = 0f;
            while (dt < dropDur && giantSword != null)
            {
                dt += Time.deltaTime;
                float r = Mathf.Clamp01(dt / dropDur);
                float ease = r * r;
                giantSword.transform.position = Vector3.Lerp(skyStart, targetGround + Vector3.up * 6.5f, ease);
                yield return null;
            }

            // Chạm đất: Nổ sóng kiếm khí 11m + Rung camera + Vỡ đất tự hồi 3s + 285 DAME CHÍ MẠNG + 3 Kiếm Ý!
            if (giantSword != null)
                giantSword.transform.position = targetGround + Vector3.up * 6.5f;

            onCameraShake?.Invoke(0.48f, 0.92f);
            StartCoroutine(RingBurstRoutine(targetGround + Vector3.up * 0.45f,
                redBladeVk ? new Color(0.98f, 0.12f, 0.08f) : new Color(0.42f, 0.88f, 1.0f),
                new Color(1.0f, 0.84f, 0.32f), 11.0f, 0.52f));
            StartCoroutine(SpawnGiantSwordImpactShards(targetGround + Vector3.up * 0.3f));

            if (ProceduralSkyIslandMap.ActiveInstance != null)
                ProceduralSkyIslandMap.ActiveInstance.CreateTemporaryCrater(targetGround, 5.8f, 3.0f);

            DamageAndSwordMarkInRadius(targetGround, 8.5f, 165f, 2, true, 0.85f);

            // Thu ấn phía trên trong lúc Cự Kiếm cắm sáng rực
            float holdT = 0f;
            const float holdDur = 1.1f;
            while (holdT < holdDur)
            {
                holdT += Time.deltaTime;
                float r = Mathf.Clamp01(holdT / holdDur);

                if (sealRoot != null)
                {
                    float sFade = r < 0.35f ? Mathf.Lerp(1f, 0.01f, r / 0.35f) : 0f;
                    if (sFade <= 0.02f) sealRoot.SetActive(false);
                    else
                    {
                        sealRoot.transform.localScale = Vector3.one * sFade;
                        sealRoot.transform.Rotate(0f, 180f * Time.deltaTime, 0f);
                    }
                }

                if (giantSword != null && r > 0.65f)
                {
                    float gFade = Mathf.Clamp01(1f - (r - 0.65f) / 0.35f);
                    giantSword.transform.localScale = new Vector3(gFade, 1f, gFade);
                    for (int m = 0; m < giantMrs.Length; m++)
                    {
                        Color bc = giantBaseCols[m];
                        SetColorBlock(giantMrs[m], mpb, new Color(bc.r, bc.g, bc.b, bc.a * gFade));
                    }
                }
                yield return null;
            }

            if (hasSealLight)
            {
                _activeSwordLights = Mathf.Max(0, _activeSwordLights - 1);
                _instanceLights = Mathf.Max(0, _instanceLights - 1);
            }
            _transientRoots.Remove(sealRoot);
            if (sealRoot != null) Destroy(sealRoot);
            _transientRoots.Remove(giantSword);
            if (giantSword != null) Destroy(giantSword);
        }

        private GameObject BuildVanKiemSeal(Vector3 pos, out bool countedLight)
        {
            bool redBlade = RedLootInventory.HasEquippedRedWeapon(HeroClass.KiemThanh);
            var root = new GameObject("VanKiem2Seal");
            root.transform.position = pos;
            var mpb = new MaterialPropertyBlock();

            var ringMr = CreateVfxObj("SealRing", root.transform, Vector3.zero, Quaternion.identity, new Vector3(6.2f, 0.6f, 6.2f), _fullRingMesh, _sharedAddMat);
            SetColorBlock(ringMr, mpb, redBlade ? new Color(0.98f, 0.12f, 0.08f, 0.94f) : new Color(0.68f, 0.28f, 1.0f, 0.90f));

            for (int k = 0; k < 2; k++)
            {
                float rotY = k * 45f;
                for (int s = 0; s < 4; s++)
                {
                    float ang = (s * 90f + rotY) * Mathf.Deg2Rad;
                    Vector3 p = new Vector3(Mathf.Cos(ang) * 3.6f, 0.05f, Mathf.Sin(ang) * 3.6f);
                    var barMr = CreateVfxObj($"SealBar_{k}_{s}", root.transform, p, Quaternion.Euler(0f, s * 90f + rotY, 0f),
                        new Vector3(7.2f, 0.14f, 0.22f), _unitCubeMesh, _sharedAddMat);
                    SetColorBlock(barMr, mpb, new Color(1.0f, 0.84f, 0.28f, 0.95f));
                }
            }

            var coreMr = CreateVfxObj("SealCore", root.transform, Vector3.zero, Quaternion.Euler(0f, 45f, 0f), new Vector3(1.8f, 0.18f, 1.8f), _unitCubeMesh, _sharedAddMat);
            SetColorBlock(coreMr, mpb, redBlade ? new Color(1.0f, 0.42f, 0.10f, 0.96f) : new Color(0.45f, 0.92f, 1.0f, 0.95f));

            countedLight = false;
            if (_activeSwordLights < MaxActiveSwordLights)
            {
                var light = root.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = redBlade ? new Color(1.0f, 0.22f, 0.08f) : new Color(0.65f, 0.45f, 1.0f);
                light.range = 18f;
                light.intensity = 22f;
                light.shadows = LightShadows.None;
                _activeSwordLights++;
                _instanceLights++;
                countedLight = true;
            }

            return root;
        }

        private IEnumerator DropVanKiemRainSwordRoutine(Vector3 startPos, Vector3 landPos)
        {
            bool redBlade = RedLootInventory.HasEquippedRedWeapon(HeroClass.KiemThanh);
            var sword = new GameObject("VanKiemRainSword");
            sword.transform.position = startPos;

            Color bladeCol = redBlade
                ? (UnityEngine.Random.value > 0.35f ? new Color(0.98f, 0.12f, 0.08f, 0.96f) : new Color(1.0f, 0.68f, 0.16f, 0.96f))
                : (UnityEngine.Random.value > 0.4f ? new Color(0.68f, 0.28f, 1.0f, 0.94f) : new Color(0.32f, 0.86f, 1.0f, 0.94f));
            var mpb = new MaterialPropertyBlock();

            var bladeMr = CreateVfxObj("Blade", sword.transform, Vector3.zero, Quaternion.identity, new Vector3(0.20f, 2.7f, 0.20f), _unitCubeMesh, _sharedAddMat);
            var guardMr = CreateVfxObj("Guard", sword.transform, new Vector3(0f, 1.15f, 0f), Quaternion.identity, new Vector3(0.75f, 0.16f, 0.22f), _unitCubeMesh, _sharedAddMat);
            SetColorBlock(bladeMr, mpb, bladeCol);
            SetColorBlock(guardMr, mpb, new Color(1.0f, 0.84f, 0.28f, 0.96f));

            const float dropDur = 0.28f;
            float t = 0f;
            while (t < dropDur && sword != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dropDur);
                sword.transform.position = Vector3.Lerp(startPos, landPos + Vector3.up * 1.05f, r * r);
                yield return null;
            }

            DamageAndSwordMarkInRadius(landPos, 3.0f, 10f, 0);

            yield return new WaitForSeconds(0.32f);
            if (sword != null) Destroy(sword);
        }

        private GameObject BuildGiantHolySword(Vector3 pos, out MeshRenderer[] renderers, out Color[] baseColors)
        {
            var root = new GameObject("GiantHolySword16m");
            root.transform.position = pos;

            var mpb = new MaterialPropertyBlock();
            var outerBlade = CreateVfxObj("GiantBladeOuter", root.transform, Vector3.zero, Quaternion.identity, new Vector3(1.55f, 16.0f, 0.65f), _unitCubeMesh, _sharedAlphaMat);
            var coreBlade = CreateVfxObj("GiantBladeCore", root.transform, Vector3.zero, Quaternion.identity, new Vector3(0.72f, 15.6f, 0.92f), _unitCubeMesh, _sharedAddMat);
            var tip = CreateVfxObj("GiantBladeTip", root.transform, new Vector3(0f, -8.3f, 0f), Quaternion.Euler(0f, 0f, 45f), new Vector3(1.1f, 1.1f, 0.62f), _unitCubeMesh, _sharedAddMat);
            var guard = CreateVfxObj("GiantGuard", root.transform, new Vector3(0f, 6.2f, 0f), Quaternion.identity, new Vector3(5.4f, 0.68f, 1.25f), _unitCubeMesh, _sharedAddMat);
            var hilt = CreateVfxObj("GiantHilt", root.transform, new Vector3(0f, 8.2f, 0f), Quaternion.identity, new Vector3(0.68f, 3.6f, 0.68f), _unitCubeMesh, _sharedAlphaMat);
            var pommel = CreateVfxObj("GiantPommel", root.transform, new Vector3(0f, 10.2f, 0f), Quaternion.Euler(0f, 45f, 45f), new Vector3(1.05f, 1.05f, 1.05f), _unitCubeMesh, _sharedAddMat);

            baseColors = new Color[]
            {
                new Color(0.52f, 0.22f, 0.96f, 0.88f),
                new Color(0.55f, 0.95f, 1.0f, 0.98f),
                new Color(0.75f, 0.98f, 1.0f, 0.98f),
                new Color(1.0f, 0.82f, 0.24f, 0.98f),
                new Color(0.32f, 0.16f, 0.58f, 0.92f),
                new Color(1.0f, 0.90f, 0.35f, 0.98f)
            };
            renderers = new MeshRenderer[] { outerBlade, coreBlade, tip, guard, hilt, pommel };

            for (int i = 0; i < renderers.Length; i++)
                SetColorBlock(renderers[i], mpb, baseColors[i]);

            return root;
        }

        private IEnumerator SpawnGiantSwordImpactShards(Vector3 center)
        {
            var root = new GameObject("GiantSwordImpactShards");
            root.transform.position = center;
            _transientRoots.Add(root);

            const int shardCount = 10;
            var dirs = new Vector3[shardCount];
            var mrs = new MeshRenderer[shardCount];
            var mpb = new MaterialPropertyBlock();

            for (int i = 0; i < shardCount; i++)
            {
                float ang = i * (360f / shardCount) * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(ang), UnityEngine.Random.Range(0.45f, 1.15f), Mathf.Sin(ang)).normalized;
                dirs[i] = dir * UnityEngine.Random.Range(12f, 20f);
                var mr = CreateVfxObj($"Shard_{i}", root.transform, Vector3.zero, Quaternion.LookRotation(dir), new Vector3(0.22f, 0.22f, 1.6f), _unitCubeMesh, _sharedAddMat);
                mrs[i] = mr;
            }

            float dur = 0.42f;
            float t = 0f;
            while (t < dur && root != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                for (int i = 0; i < shardCount; i++)
                {
                    if (mrs[i] == null) continue;
                    mrs[i].transform.position += dirs[i] * Time.deltaTime;
                    mrs[i].transform.localScale = new Vector3(0.22f * (1f - r), 0.22f * (1f - r), Mathf.Lerp(1.6f, 0.25f, r));
                    SetColorBlock(mrs[i], mpb, Color.Lerp(new Color(0.55f, 0.94f, 1.0f, 1f), new Color(0.68f, 0.26f, 1.0f, 0f), r));
                }
                yield return null;
            }

            _transientRoots.Remove(root);
            if (root != null) Destroy(root);
        }

        public void SpawnAfterimage(Vector3 pos, Quaternion rot)
        {
            if (_activeAfterimages >= MaxActiveAfterimages) return;
            EnsureSharedBladeAssets();
            StartCoroutine(AfterimageRoutine(pos, rot));
        }

        private IEnumerator AfterimageRoutine(Vector3 pos, Quaternion rot)
        {
            _activeAfterimages++;
            _instanceAfterimages++;

            var root = new GameObject("BladeAfterimage");
            root.transform.position = pos;
            root.transform.rotation = rot;
            _transientRoots.Add(root);

            var torsoMr = CreateVfxObj("GhostTorso", root.transform, new Vector3(0f, 1.12f, 0f), Quaternion.identity, new Vector3(0.52f, 0.72f, 0.28f), _unitCubeMesh, _sharedAddMat);
            var headMr = CreateVfxObj("GhostHead", root.transform, new Vector3(0f, 1.72f, 0f), Quaternion.identity, new Vector3(0.46f, 0.46f, 0.46f), _unitCubeMesh, _sharedAddMat);
            var wristLMr = CreateVfxObj("GhostWristL", root.transform, new Vector3(-0.46f, 1.02f, 0.14f), Quaternion.identity, new Vector3(0.16f, 0.16f, 0.16f), _unitCubeMesh, _sharedAddMat);
            var wristRMr = CreateVfxObj("GhostWristR", root.transform, new Vector3(0.46f, 1.02f, 0.14f), Quaternion.identity, new Vector3(0.16f, 0.16f, 0.16f), _unitCubeMesh, _sharedAddMat);

            var mpb = new MaterialPropertyBlock();
            const float dur = 0.28f;
            float t = 0f;
            bool silverTint = IsDomainActive;
            Color startCol = silverTint ? new Color(0.90f, 0.96f, 1.0f, 0.50f) : new Color(0.32f, 0.85f, 1.0f, 0.48f);
            Color endCol = silverTint ? new Color(0.55f, 0.84f, 1.0f, 0f) : new Color(0.62f, 0.22f, 1.0f, 0f);
            Color wristStart = silverTint ? new Color(0.95f, 0.99f, 1.0f, 0.65f) : new Color(0.72f, 0.96f, 1.0f, 0.60f);

            while (t < dur && root != null)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                Color col = Color.Lerp(startCol, endCol, r);
                SetColorBlock(torsoMr, mpb, col);
                SetColorBlock(headMr, mpb, col);
                SetColorBlock(wristLMr, mpb, new Color(wristStart.r, wristStart.g, wristStart.b, wristStart.a * (1f - r)));
                SetColorBlock(wristRMr, mpb, new Color(wristStart.r, wristStart.g, wristStart.b, wristStart.a * (1f - r)));
                yield return null;
            }

            _transientRoots.Remove(root);
            if (root != null) Destroy(root);
            _activeAfterimages = Mathf.Max(0, _activeAfterimages - 1);
            _instanceAfterimages = Mathf.Max(0, _instanceAfterimages - 1);
        }

        private void BuildSpiritSwords()
        {
            _domainRoot = new GameObject("SpiritSwordsDomain6");
            _domainRoot.transform.SetParent(transform, false);
            _domainRoot.SetActive(IsEquippedVisible || IsDomainActive);

            const int count = 6;
            _spiritSwords = new SpiritSwordAgent[count];

            for (int i = 0; i < count; i++)
            {
                int tier = i % 3;
                float side = (i < 3) ? -1f : 1f;

                // Xếp 6 thanh gọn ngay sau lưng (3 trái, 3 phải), chuôi ngang vai <= 1.61m thấp hơn đầu, mũi chéo ra ngoài
                Vector3 slotPos = new Vector3(
                    side * (0.24f + tier * 0.22f),
                    1.08f - tier * 0.03f,
                    -0.42f - tier * 0.04f);

                float spreadDeg = 18f + tier * 16f;
                float spreadRad = spreadDeg * Mathf.Deg2Rad;
                Vector3 restDir = new Vector3(side * Mathf.Sin(spreadRad), -Mathf.Cos(spreadRad), -0.10f).normalized;
                Quaternion slotRot = Quaternion.LookRotation(restDir, Vector3.back);

                var swGo = new GameObject($"SpiritSword_{i}");
                swGo.transform.SetParent(_domainRoot.transform, false);
                swGo.transform.localPosition = slotPos;
                swGo.transform.localRotation = slotRot;

                var bladeMr = CreateVfxObj("Blade", swGo.transform, new Vector3(0f, 0f, 0.16f), Quaternion.identity, new Vector3(0.085f, 0.048f, 0.92f), _unitCubeMesh, _sharedAddMat);
                var coreMr = CreateVfxObj("BladeCore", swGo.transform, new Vector3(0f, 0f, 0.18f), Quaternion.identity, new Vector3(0.038f, 0.056f, 0.96f), _unitCubeMesh, _sharedAddMat);
                var guardMr = CreateVfxObj("Guard", swGo.transform, new Vector3(0f, 0f, -0.30f), Quaternion.identity, new Vector3(0.26f, 0.08f, 0.06f), _unitCubeMesh, _sharedAddMat);
                var hiltMr = CreateVfxObj("Hilt", swGo.transform, new Vector3(0f, 0f, -0.44f), Quaternion.identity, new Vector3(0.065f, 0.065f, 0.24f), _unitCubeMesh, _sharedAddMat);

                _spiritSwords[i] = new SpiritSwordAgent
                {
                    Root = swGo,
                    BladeMr = bladeMr,
                    CoreMr = coreMr,
                    GuardMr = guardMr,
                    HiltMr = hiltMr,
                    SlotIndex = i,
                    SlotLocalPos = slotPos,
                    SlotLocalRot = slotRot,
                    IsFlying = false
                };
            }
        }

        private static void ApplyJudgementStunInRadius(Vector3 center, float radius, float stunDuration)
        {
            if (stunDuration <= 0f) return;
            var enemies = ProceduralEnemy.ActiveEnemies;
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                Vector3 diff = e.transform.position - center;
                diff.y = 0f;
                float effR = radius + (e.IsBoss ? e.HitRadius : 0f);
                if (diff.sqrMagnitude <= effR * effR)
                    e.ApplyStun(stunDuration);
            }
        }

        private void DamageAndSwordMarkInRadius(Vector3 center, float radius, float dmg, int markStacks, bool forceCrit = false, float stunDuration = 0f, bool useSkill4Mult = false)
        {
            float mult = EnsureStats() != null
                ? (useSkill4Mult ? _stats.Skill4DamageMultiplier : _stats.Skill1DamageMultiplier)
                : 1f;
            float scaledDmg = dmg * mult;
            float scaledBleed = 10f * mult;
            var enemies = ProceduralEnemy.ActiveEnemies;
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                Vector3 diff = e.transform.position - center;
                diff.y = 0f;
                float effR = radius + (e.IsBoss ? e.HitRadius : 0f);
                if (diff.sqrMagnitude <= effR * effR)
                {
                    e.TakeDamage(scaledDmg, false, forceCrit);
                    if (!e.IsDead)
                    {
                        if (markStacks > 0)
                            e.ApplySwordMark(4.2f, scaledBleed, markStacks);
                        if (stunDuration > 0f)
                            e.ApplyStun(stunDuration);
                    }
                }
            }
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

        private static void SetColorBlock(Renderer r, MaterialPropertyBlock mpb, Color col)
        {
            if (r == null) return;
            mpb.SetColor(BaseColorId, col);
            mpb.SetColor(ColorId, col);
            r.SetPropertyBlock(mpb);
        }

        private static MeshRenderer CreateVfxObj(string name, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 localScale, Mesh mesh, Material mat)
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

        private static void EnsureSharedBladeAssets()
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

            if (_crescentMesh == null)
                _crescentMesh = BuildCrescentSlashMesh();

            if (_fullRingMesh == null)
                _fullRingMesh = BuildFullRingMesh();

            if (_silverAuraShellMesh == null)
                _silverAuraShellMesh = BuildSilverAuraShellMesh();

            if (_razorSlashMesh == null)
                _razorSlashMesh = BuildRazorSlashMesh();

            if (_glassShardMesh == null)
                _glassShardMesh = BuildGlassShardMesh();

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (_sharedAlphaMat == null)
                _sharedAlphaMat = CreateSharedUnlitMat(unlit, false);
            if (_sharedAddMat == null)
                _sharedAddMat = CreateSharedUnlitMat(unlit, true);
        }

        private static Mesh BuildCrescentSlashMesh()
        {
            const int segs = 16;
            const float totalDeg = 140f;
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
                float outerR = 1.0f;
                float width = 0.44f * taper;
                float halfY = 0.085f * taper;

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

            return CreateValidatedMesh("BladeCrescentMesh", verts, tris);
        }

        private static Mesh BuildFullRingMesh()
        {
            const int segs = 28;
            var verts = new Vector3[(segs + 1) * 4];
            var tris = new int[segs * 24];

            for (int i = 0; i <= segs; i++)
            {
                float theta = (i == segs) ? 0f : (i / (float)segs) * Mathf.PI * 2f;
                Vector3 radDir = new Vector3(Mathf.Sin(theta), 0f, Mathf.Cos(theta));
                const float outerR = 1.0f;
                const float innerR = 0.62f;
                const float midR = 0.84f;
                const float halfY = 0.09f;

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

            return CreateValidatedMesh("BladeFullRingMesh", verts, tris);
        }

        private static Mesh BuildSilverAuraShellMesh()
        {
            const int segs = 16;
            const int levels = 5;
            float[] yHeights = { 0.00f, 0.25f, 0.56f, 0.82f, 1.00f };
            float[] radii = { 0.36f, 0.54f, 0.58f, 0.48f, 0.28f };

            var verts = new Vector3[(segs + 1) * levels];
            var tris = new int[(levels - 1) * segs * 6];

            for (int l = 0; l < levels; l++)
            {
                float y = yHeights[l];
                float r = radii[l];
                int row = l * (segs + 1);
                for (int i = 0; i <= segs; i++)
                {
                    float theta = (i == segs) ? 0f : (i / (float)segs) * Mathf.PI * 2f;
                    verts[row + i] = new Vector3(Mathf.Sin(theta) * r, y, Mathf.Cos(theta) * r);
                }
            }

            int ti = 0;
            for (int l = 0; l < levels - 1; l++)
            {
                int rowA = l * (segs + 1);
                int rowB = (l + 1) * (segs + 1);
                for (int i = 0; i < segs; i++)
                {
                    tris[ti++] = rowA + i;
                    tris[ti++] = rowB + i;
                    tris[ti++] = rowB + i + 1;

                    tris[ti++] = rowA + i;
                    tris[ti++] = rowB + i + 1;
                    tris[ti++] = rowA + i + 1;
                }
            }

            return CreateValidatedMesh("SilverAuraShellMesh", verts, tris);
        }

        /// <summary>
        /// Lưỡi cắt Thứ Nguyên 2 đầu vuốt nhọn chữ thập 3D (Cross-Blade Diamond Ribbon):
        /// Nhìn từ bất kỳ góc camera nào cũng sắc lẹm như dao cạo, không còn cục hộp vuông cùn!
        /// </summary>
        private static Mesh BuildRazorSlashMesh()
        {
            var verts = new Vector3[]
            {
                // Mặt phẳng đứng XY
                new Vector3(-0.5f,  0.0f,  0.0f),
                new Vector3(-0.22f, 0.36f, 0.0f),
                new Vector3( 0.0f,  0.50f, 0.0f),
                new Vector3( 0.22f, 0.36f, 0.0f),
                new Vector3( 0.5f,  0.0f,  0.0f),
                new Vector3( 0.22f,-0.36f, 0.0f),
                new Vector3( 0.0f, -0.50f, 0.0f),
                new Vector3(-0.22f,-0.36f, 0.0f),

                // Mặt phẳng ngang XZ vuông góc 90 độ
                new Vector3(-0.5f,  0.0f,  0.0f),
                new Vector3(-0.22f, 0.0f,  0.36f),
                new Vector3( 0.0f,  0.0f,  0.50f),
                new Vector3( 0.22f, 0.0f,  0.36f),
                new Vector3( 0.5f,  0.0f,  0.0f),
                new Vector3( 0.22f, 0.0f, -0.36f),
                new Vector3( 0.0f,  0.0f, -0.50f),
                new Vector3(-0.22f, 0.0f, -0.36f)
            };

            var tris = new int[]
            {
                // XY blade
                0, 1, 7,   1, 2, 6,   1, 6, 7,   2, 3, 5,   2, 5, 6,   3, 4, 5,
                // XZ blade
                8, 9, 15,  9, 10, 14, 9, 14, 15, 10, 11, 13, 10, 13, 14, 11, 12, 13
            };
            return CreateValidatedMesh("RazorSlashCrossMesh", verts, tris);
        }

        /// <summary>
        /// Mảnh gương không gian vỡ vụn 3D sắc nhọn cho khoảnh khắc bùng vỡ Thứ Nguyên Trảm.
        /// </summary>
        private static Mesh BuildGlassShardMesh()
        {
            var verts = new Vector3[]
            {
                new Vector3( 0.0f,   0.75f,  0.0f),
                new Vector3(-0.34f,  0.10f,  0.06f),
                new Vector3( 0.26f, -0.05f,  0.06f),
                new Vector3(-0.08f, -0.62f,  0.0f),
                new Vector3( 0.0f,   0.08f, -0.10f)
            };
            var tris = new int[]
            {
                0, 1, 2,  1, 3, 2,
                0, 2, 4,  2, 3, 4,  3, 1, 4,  1, 0, 4
            };
            return CreateValidatedMesh("DimensionGlassShardMesh", verts, tris);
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
    }
}
