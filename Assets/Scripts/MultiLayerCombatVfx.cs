using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Rendering;
using Shaderwing.Procedural;

namespace Shaderwing
{
    /// <summary>
    /// Hệ thống VFX Chiến Đấu Đa Lớp (Multi-Layer Combat VFX) dùng chung cho Người Chơi &amp; Boss:
    /// - Chống tuyệt đối cảm giác đồ họa "nhựa": loại bỏ hoàn toàn khối cầu/hộp trơn đơn điệu,
    ///   thay bằng cấu trúc 6 lớp (Nền tối tương phản + Lõi tinh thể/tia chớp HDR kiểm soát +
    ///   Vòng xung kích/lưỡi trăng khuyết vát cạnh + Gai đá/kiếm khí PBR + Tia lửa mảnh vỡ chịu trọng lực &amp; lực cản + Khói bụi cuộn).
    /// - Zero-GC trong runtime: tái sử dụng Shared Mesh, Shared Material, Procedural Gradient Texture,
    ///   MaterialPropertyBlock và Object Pooling qua PoolManager.Instance.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MultiLayerCombatVfx : MonoBehaviour
    {
        public const string PoolKeyPlayerImpact = "MLV_PlayerSkillImpact";
        public const string PoolKeyBossBurst = "MLV_BossSkillBurst";
        public const string PoolKeyPooledFireball = "MLV_PooledFireball";
        public const string PoolKeyBossTelegraph = "MLV_BossTelegraphRing";
        public const string PoolKeySlashWave = "MLV_DirectionalSlashWave";

        private const int MaxActiveBurstLights = 2;
        private const int BurstSpikeCount = 6;
        private const int BurstSparkCount = 14;
        private const int BurstSmokeCount = 6;
        private const int BurstExtraCount = 4;
        private const int FireballTrailEmberCount = 6;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static MultiLayerCombatVfx _instance;
        private static bool _isQuitting;
        private static int _activeBurstLights;
        private static uint _rngState = 0x9E3779B9u;

        // Shared Procedural Textures (khử viền cứng & mảng màu bệt)
        private static Texture2D _wispyEnergyTex;
        private static Texture2D _softSmokeTex;

        // Shared Procedural Meshes (0 khối cầu/hộp trơn nhựa, 0 Collider)
        internal static Mesh FacetedCoreMesh;
        internal static Mesh CraggySmokeMesh;
        internal static Mesh CraggyMeteorMesh;
        internal static Mesh BeveledRingMesh;
        internal static Mesh CrescentSlashMesh;
        internal static Mesh TaperedShardMesh;
        internal static Mesh JaggedSpikeMesh;
        internal static Mesh DiamondBladeMesh;
        internal static Mesh ZigZagBoltMesh;
        internal static Mesh StarFlareMesh;
        internal static Mesh OctagramSealMesh;
        internal static Mesh HelixRibbonMesh;
        internal static Mesh FlatRadialDiscMesh;
        internal static Mesh BeveledPrismMesh;
        internal static Mesh TaperedLimbMesh;

        // Shared Materials (tái sử dụng toàn cục cùng MaterialPropertyBlock)
        internal static Material SharedWispyAddMat;
        internal static Material SharedCrispAddMat;
        internal static Material SharedDarkContrastAlphaMat;
        internal static Material SharedSoftSmokeAlphaMat;
        internal static Material SharedPbrRoughStoneMat;
        internal static Material SharedPbrForgedMetalMat;
        internal static Material SharedPbrDragonScaleMat;
        internal static Material SharedPbrWovenClothMat;

        private static readonly Func<GameObject> _playerImpactFactory = CreatePlayerImpactRigObject;
        private static readonly Func<GameObject> _bossBurstFactory = CreateBossBurstRigObject;
        private static readonly Func<GameObject> _fireballFactory = CreatePooledFireballObject;
        private static readonly Func<GameObject> _telegraphFactory = CreateTelegraphRingObject;
        private static readonly Func<GameObject> _slashWaveFactory = CreateSlashWaveObject;

        private readonly List<PooledCombatBurstRig> _activeBursts = new List<PooledCombatBurstRig>(32);
        private readonly List<PooledFireballRig> _activeFireballs = new List<PooledFireballRig>(32);
        private readonly List<PooledTelegraphRig> _activeTelegraphs = new List<PooledTelegraphRig>(16);
        private readonly List<PooledSlashWaveRig> _activeSlashWaves = new List<PooledSlashWaveRig>(16);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
            _isQuitting = false;
            _activeBurstLights = 0;
            _rngState = 0x9E3779B9u;

            _wispyEnergyTex = null;
            _softSmokeTex = null;

            FacetedCoreMesh = null;
            CraggySmokeMesh = null;
            CraggyMeteorMesh = null;
            BeveledRingMesh = null;
            CrescentSlashMesh = null;
            TaperedShardMesh = null;
            JaggedSpikeMesh = null;
            DiamondBladeMesh = null;
            ZigZagBoltMesh = null;
            StarFlareMesh = null;
            OctagramSealMesh = null;
            HelixRibbonMesh = null;
            FlatRadialDiscMesh = null;
            BeveledPrismMesh = null;
            TaperedLimbMesh = null;

            SharedWispyAddMat = null;
            SharedCrispAddMat = null;
            SharedDarkContrastAlphaMat = null;
            SharedSoftSmokeAlphaMat = null;
            SharedPbrRoughStoneMat = null;
            SharedPbrForgedMetalMat = null;
            SharedPbrDragonScaleMat = null;
            SharedPbrWovenClothMat = null;
        }

        public static MultiLayerCombatVfx EnsureInstance()
        {
            if (_isQuitting) return null;
            if (_instance != null) return _instance;

            _instance = FindAnyObjectByType<MultiLayerCombatVfx>();
            if (_instance == null)
            {
                var go = new GameObject("__MultiLayerCombatVfx");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<MultiLayerCombatVfx>();
            }
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            if (transform.parent == null)
                DontDestroyOnLoad(gameObject);
            EnsureSharedAssets();
        }

        private void OnApplicationQuit()
        {
            _isQuitting = true;
        }

        private void OnDestroy()
        {
            _activeBursts.Clear();
            _activeFireballs.Clear();
            _activeTelegraphs.Clear();
            _activeSlashWaves.Clear();
            _activeBurstLights = 0;
            if (_instance == this)
                _instance = null;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // 1. Cập nhật các vụ nổ kỹ năng Người Chơi & Boss (Zero-GC)
            for (int i = _activeBursts.Count - 1; i >= 0; i--)
            {
                PooledCombatBurstRig rig = _activeBursts[i];
                if (rig == null || !rig.gameObject.activeInHierarchy)
                {
                    RemoveSwap(_activeBursts, i);
                    continue;
                }

                if (!rig.Tick(dt))
                {
                    RemoveSwap(_activeBursts, i);
                    if (PoolManager.HasInstance)
                        PoolManager.Instance.Despawn(rig.PoolKey, rig.gameObject);
                    else
                        rig.gameObject.SetActive(false);
                }
            }

            // 2. Cập nhật chuyển động nội tại của Cầu Lửa Pooled (Zero-GC)
            for (int i = _activeFireballs.Count - 1; i >= 0; i--)
            {
                PooledFireballRig fb = _activeFireballs[i];
                if (fb == null || !fb.gameObject.activeInHierarchy)
                {
                    RemoveSwap(_activeFireballs, i);
                    continue;
                }
                fb.Tick(dt);
            }

            // 3. Cập nhật vòng cảnh báo Boss (Telegraph Ring)
            for (int i = _activeTelegraphs.Count - 1; i >= 0; i--)
            {
                PooledTelegraphRig tg = _activeTelegraphs[i];
                if (tg == null || !tg.gameObject.activeInHierarchy)
                {
                    RemoveSwap(_activeTelegraphs, i);
                    continue;
                }
                if (!tg.Tick(dt))
                {
                    RemoveSwap(_activeTelegraphs, i);
                    if (PoolManager.HasInstance)
                        PoolManager.Instance.Despawn(PoolKeyBossTelegraph, tg.gameObject);
                    else
                        tg.gameObject.SetActive(false);
                }
            }

            // 4. Cập nhật vệt chém sóng định hướng
            for (int i = _activeSlashWaves.Count - 1; i >= 0; i--)
            {
                PooledSlashWaveRig sw = _activeSlashWaves[i];
                if (sw == null || !sw.gameObject.activeInHierarchy)
                {
                    RemoveSwap(_activeSlashWaves, i);
                    continue;
                }
                if (!sw.Tick(dt))
                {
                    RemoveSwap(_activeSlashWaves, i);
                    if (PoolManager.HasInstance)
                        PoolManager.Instance.Despawn(PoolKeySlashWave, sw.gameObject);
                    else
                        sw.gameObject.SetActive(false);
                }
            }
        }

        private static void RemoveSwap<T>(List<T> list, int index)
        {
            int last = list.Count - 1;
            list[index] = list[last];
            list.RemoveAt(last);
        }

        #region Public Static Hook APIs (Cho MultiClassPlayerController & ProceduralEnemy)

        /// <summary>
        /// Tạo sẵn các đối tượng VFX trong PoolManager để triệt tiêu spike khung hình đầu tiên.
        /// </summary>
        public static void PrewarmAll(int playerImpactCount = 6, int bossBurstCount = 4, int fireballCount = 12)
        {
            if (_isQuitting) return;
            EnsureInstance();
            EnsureSharedAssets();
            PoolManager pm = PoolManager.Instance;
            if (pm == null) return;

            pm.Prewarm(PoolKeyPlayerImpact, _playerImpactFactory, playerImpactCount);
            pm.Prewarm(PoolKeyBossBurst, _bossBurstFactory, bossBurstCount);
            pm.Prewarm(PoolKeyPooledFireball, _fireballFactory, fireballCount);
            pm.Prewarm(PoolKeyBossTelegraph, _telegraphFactory, 4);
            pm.Prewarm(PoolKeySlashWave, _slashWaveFactory, 6);
        }

        /// <summary>
        /// Phát VFX va chạm / bùng nổ kỹ năng đa lớp cho Người Chơi theo từng Hệ (TuLa / KiemThanh / LongToc).
        /// </summary>
        public static void SpawnPlayerSkillImpact(
            HeroClass heroClass,
            Vector3 pos,
            Vector3 normalOrDir,
            float scale = 1f,
            bool isUltimate = false)
        {
            if (_isQuitting) return;
            MultiLayerCombatVfx mgr = EnsureInstance();
            if (mgr == null) return;
            EnsureSharedAssets();

            Vector3 dir = normalOrDir.sqrMagnitude > 0.0001f ? normalOrDir.normalized : Vector3.up;
            Quaternion rot = Quaternion.LookRotation(
                Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.96f ? Vector3.forward : Vector3.ProjectOnPlane(dir, Vector3.up).normalized,
                Vector3.up);

            GameObject go = PoolManager.Instance.Spawn(PoolKeyPlayerImpact, pos, rot, _playerImpactFactory);
            if (go == null || !go.TryGetComponent(out PooledCombatBurstRig rig)) return;

            float clampedScale = Mathf.Clamp(scale, 0.25f, 8.0f) * (isUltimate ? 1.45f : 1.0f);
            rig.ConfigurePlayerImpact(PoolKeyPlayerImpact, heroClass, dir, clampedScale, isUltimate);
            mgr.RegisterBurst(rig);
        }

        /// <summary>
        /// Phát VFX bùng nổ chiêu thức đa lớp cho Boss (hoặc quái tinh anh) theo từng EnemyType.
        /// </summary>
        public static void SpawnBossSkillBurst(EnemyType bossType, Vector3 pos, float radius = 4f)
        {
            if (_isQuitting) return;
            MultiLayerCombatVfx mgr = EnsureInstance();
            if (mgr == null) return;
            EnsureSharedAssets();

            GameObject go = PoolManager.Instance.Spawn(PoolKeyBossBurst, pos, Quaternion.identity, _bossBurstFactory);
            if (go == null || !go.TryGetComponent(out PooledCombatBurstRig rig)) return;

            float safeRadius = Mathf.Clamp(radius, 0.8f, 22f);
            rig.ConfigureBossBurst(PoolKeyBossBurst, bossType, safeRadius);
            mgr.RegisterBurst(rig);
        }

        /// <summary>
        /// Spawn Cầu Lửa / Đạn Năng Lượng đa lớp từ PoolManager (Lõi tinh thể nóng chảy + Vỏ đá nham thạch PBR xoay ngược +
        /// Vòng halo chấn động + Đuôi xoắn lửa + Hạt tàn lửa bay lùi có lực cản). Tự động trả về pool sau duration giây.
        /// </summary>
        public static GameObject SpawnPooledFireball(
            Vector3 origin,
            Vector3 dir,
            float scale,
            Color coreColor,
            Color rimColor,
            float duration = 1.5f)
        {
            return SpawnPooledFireball(origin, dir, scale, coreColor, rimColor, duration, 0f);
        }

        /// <summary>
        /// Overload hỗ trợ tự bay với vận tốc autoFlightSpeed (nếu &gt; 0) hoặc để script gọi tự điều khiển vị trí (autoFlightSpeed = 0).
        /// </summary>
        public static GameObject SpawnPooledFireball(
            Vector3 origin,
            Vector3 dir,
            float scale,
            Color coreColor,
            Color rimColor,
            float duration,
            float autoFlightSpeed)
        {
            if (_isQuitting) return null;
            MultiLayerCombatVfx mgr = EnsureInstance();
            if (mgr == null) return null;
            EnsureSharedAssets();

            Vector3 forward = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;
            Quaternion rot = Quaternion.LookRotation(forward, Vector3.up);
            float safeScale = Mathf.Clamp(scale, 0.15f, 8.0f);

            GameObject go = PoolManager.Instance.Spawn(PoolKeyPooledFireball, origin, rot, _fireballFactory);
            if (go == null) return null;

            go.transform.localScale = new Vector3(safeScale, safeScale, safeScale);

            if (go.TryGetComponent(out PooledFireballRig fbRig))
            {
                fbRig.Configure(forward, safeScale, coreColor, rimColor, autoFlightSpeed);
                mgr.RegisterFireball(fbRig);
            }

            if (duration > 0f)
            {
                PoolManager.Instance.DespawnDelayed(PoolKeyPooledFireball, go, duration);
            }

            return go;
        }

        /// <summary>
        /// Thu hồi Cầu Lửa về PoolManager ngay lập tức khi trúng mục tiêu sớm (kèm tùy chọn nổ tung đa lớp tại chỗ).
        /// </summary>
        public static void DespawnPooledFireball(GameObject fireballObj, bool spawnImpactBurst = false)
        {
            if (fireballObj == null || _isQuitting) return;

            if (spawnImpactBurst && fireballObj.activeInHierarchy)
            {
                Vector3 hitPos = fireballObj.transform.position;
                Vector3 hitDir = -fireballObj.transform.forward;
                float sc = fireballObj.transform.localScale.x;
                SpawnPlayerSkillImpact(HeroClass.LongToc, hitPos, hitDir, Mathf.Clamp(sc, 0.5f, 2.5f), false);
            }

            if (PoolManager.HasInstance)
                PoolManager.Instance.Despawn(PoolKeyPooledFireball, fireballObj);
            else
                fireballObj.SetActive(false);
        }

        /// <summary>
        /// Phát vòng cảnh báo chiêu Boss (Telegraph) sắc nét có pháp trận &amp; viền nạp đầy (Zero-GC, Pooled).
        /// </summary>
        public static void SpawnBossTelegraphRing(Vector3 center, float radius, float duration, Color warningColor)
        {
            if (_isQuitting || duration <= 0.02f) return;
            MultiLayerCombatVfx mgr = EnsureInstance();
            if (mgr == null) return;
            EnsureSharedAssets();

            GameObject go = PoolManager.Instance.Spawn(PoolKeyBossTelegraph, center + Vector3.up * 0.08f, Quaternion.identity, _telegraphFactory);
            if (go == null || !go.TryGetComponent(out PooledTelegraphRig tg)) return;

            tg.Configure(Mathf.Max(0.8f, radius), duration, warningColor);
            mgr.RegisterTelegraph(tg);
        }

        /// <summary>
        /// Phát vệt chém sóng năng lượng định hướng 3 lớp + tia lửa cho đòn đánh cận chiến / kiếm khí (Zero-GC, Pooled).
        /// </summary>
        public static void SpawnDirectionalSlashWave(HeroClass heroClass, Vector3 origin, Quaternion rotation, float scale = 1f)
        {
            if (_isQuitting) return;
            MultiLayerCombatVfx mgr = EnsureInstance();
            if (mgr == null) return;
            EnsureSharedAssets();

            GameObject go = PoolManager.Instance.Spawn(PoolKeySlashWave, origin, rotation, _slashWaveFactory);
            if (go == null || !go.TryGetComponent(out PooledSlashWaveRig sw)) return;

            sw.Configure(heroClass, Mathf.Clamp(scale, 0.3f, 5f));
            mgr.RegisterSlashWave(sw);
        }

        #endregion

        #region Registration Helpers

        private void RegisterBurst(PooledCombatBurstRig rig)
        {
            if (!_activeBursts.Contains(rig))
                _activeBursts.Add(rig);
        }

        private void RegisterFireball(PooledFireballRig rig)
        {
            if (!_activeFireballs.Contains(rig))
                _activeFireballs.Add(rig);
        }

        internal void UnregisterFireball(PooledFireballRig rig)
        {
            for (int i = _activeFireballs.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(_activeFireballs[i], rig))
                {
                    RemoveSwap(_activeFireballs, i);
                    return;
                }
            }
        }

        private void RegisterTelegraph(PooledTelegraphRig rig)
        {
            if (!_activeTelegraphs.Contains(rig))
                _activeTelegraphs.Add(rig);
        }

        private void RegisterSlashWave(PooledSlashWaveRig rig)
        {
            if (!_activeSlashWaves.Contains(rig))
                _activeSlashWaves.Add(rig);
        }

        #endregion

        #region Deterministic Zero-GC Fast RNG & Controlled HDR Helpers

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float NextFloat01()
        {
            uint x = _rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rngState = x == 0u ? 0x6D2B79F5u : x;
            return (x & 0x00FFFFFFu) * (1f / 16777216f);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float NextRange(float min, float max)
        {
            return min + (max - min) * NextFloat01();
        }

        /// <summary>
        /// Kẹp cường độ màu HDR ở ngưỡng kiểm soát (maxHdr &lt;= 1.75) để sáng sâu sang trọng trong Bloom mà KHÔNG cháy trắng lóa.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static Color ClampControlledHdr(Color c, float intensity, float alpha, float maxChannel = 1.68f)
        {
            float r = Mathf.Min(maxChannel, c.r * intensity);
            float g = Mathf.Min(maxChannel, c.g * intensity);
            float b = Mathf.Min(maxChannel, c.b * intensity);
            return new Color(r, g, b, Mathf.Clamp01(alpha));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void ApplyUnlitBlock(MeshRenderer mr, MaterialPropertyBlock mpb, Color hdrOrAlphaColor)
        {
            if (mr == null) return;
            mpb.Clear();
            mpb.SetColor(BaseColorId, hdrOrAlphaColor);
            mpb.SetColor(ColorId, hdrOrAlphaColor);
            mr.SetPropertyBlock(mpb);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void ApplyPbrBlock(MeshRenderer mr, MaterialPropertyBlock mpb, Color baseColor, Color emissionColor, float emissionIntensity)
        {
            if (mr == null) return;
            Color clampedEm = ClampControlledHdr(emissionColor, emissionIntensity, 1f, 1.75f);
            mpb.Clear();
            mpb.SetColor(BaseColorId, baseColor);
            mpb.SetColor(ColorId, baseColor);
            mpb.SetColor(EmissionColorId, clampedEm);
            mr.SetPropertyBlock(mpb);
        }

        internal static Transform CreateChildMesh(
            string name,
            Transform parent,
            Mesh mesh,
            Material sharedMat,
            Vector3 localPos,
            Quaternion localRot,
            Vector3 localScale,
            out MeshRenderer mr)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            mr = go.AddComponent<MeshRenderer>();
            PooledVfxHelper.ConfigureRendererForVfx(mr, sharedMat, castShadows: false);
            return go.transform;
        }

        #endregion

        #region Pooled Rig Factories & Components

        private static GameObject CreatePlayerImpactRigObject()
        {
            EnsureSharedAssets();
            var go = new GameObject("PooledPlayerSkillImpact");
            var rig = go.AddComponent<PooledCombatBurstRig>();
            rig.BuildHierarchy();
            go.AddComponent<PooledVfxInstance>();
            return go;
        }

        private static GameObject CreateBossBurstRigObject()
        {
            EnsureSharedAssets();
            var go = new GameObject("PooledBossSkillBurst");
            var rig = go.AddComponent<PooledCombatBurstRig>();
            rig.BuildHierarchy();
            go.AddComponent<PooledVfxInstance>();
            return go;
        }

        private static GameObject CreatePooledFireballObject()
        {
            EnsureSharedAssets();
            var go = new GameObject("PooledMultiLayerFireball");
            var rig = go.AddComponent<PooledFireballRig>();
            rig.BuildHierarchy();
            go.AddComponent<PooledVfxInstance>();
            return go;
        }

        private static GameObject CreateTelegraphRingObject()
        {
            EnsureSharedAssets();
            var go = new GameObject("PooledBossTelegraphRing");
            var rig = go.AddComponent<PooledTelegraphRig>();
            rig.BuildHierarchy();
            go.AddComponent<PooledVfxInstance>();
            return go;
        }

        private static GameObject CreateSlashWaveObject()
        {
            EnsureSharedAssets();
            var go = new GameObject("PooledDirectionalSlashWave");
            var rig = go.AddComponent<PooledSlashWaveRig>();
            rig.BuildHierarchy();
            go.AddComponent<PooledVfxInstance>();
            return go;
        }

        /// <summary>
        /// Rig đa lớp tái sử dụng cho cả SpawnPlayerSkillImpact &amp; SpawnBossSkillBurst (0 cấp phát bộ nhớ khi chạy).
        /// </summary>
        internal sealed class PooledCombatBurstRig : MonoBehaviour, IPoolable
        {
            public string PoolKey;

            private MaterialPropertyBlock _mpb;
            private Transform _darkContrastTr;
            private MeshRenderer _darkContrastMr;

            private Transform _coreCrystalTr;
            private MeshRenderer _coreCrystalMr;

            private Transform _starFlareTr;
            private MeshRenderer _starFlareMr;

            private Transform _ringPrimaryTr;
            private MeshRenderer _ringPrimaryMr;

            private Transform _ringSecondaryTr;
            private MeshRenderer _ringSecondaryMr;

            private Transform _sealOctaTr;
            private MeshRenderer _sealOctaMr;

            private Transform _helixVortexTr;
            private MeshRenderer _helixVortexMr;

            private readonly Transform[] _extrasTr = new Transform[BurstExtraCount];
            private readonly MeshFilter[] _extrasMf = new MeshFilter[BurstExtraCount];
            private readonly MeshRenderer[] _extrasMr = new MeshRenderer[BurstExtraCount];

            private readonly Transform[] _spikesTr = new Transform[BurstSpikeCount];
            private readonly MeshFilter[] _spikesMf = new MeshFilter[BurstSpikeCount];
            private readonly MeshRenderer[] _spikesMr = new MeshRenderer[BurstSpikeCount];
            private readonly Vector3[] _spikeBaseDirs = new Vector3[BurstSpikeCount];
            private readonly Vector3[] _spikeTargetScales = new Vector3[BurstSpikeCount];

            private readonly Transform[] _sparksTr = new Transform[BurstSparkCount];
            private readonly MeshRenderer[] _sparksMr = new MeshRenderer[BurstSparkCount];
            private readonly Vector3[] _sparkVels = new Vector3[BurstSparkCount];
            private readonly float[] _sparkBaseLen = new float[BurstSparkCount];

            private readonly Transform[] _smokesTr = new Transform[BurstSmokeCount];
            private readonly MeshRenderer[] _smokesMr = new MeshRenderer[BurstSmokeCount];
            private readonly Vector3[] _smokeVels = new Vector3[BurstSmokeCount];
            private readonly Vector3[] _smokeSpins = new Vector3[BurstSmokeCount];

            private Light _burstLight;
            private bool _holdingLightSlot;

            private float _elapsed;
            private float _duration;
            private float _radius;
            private bool _useSeal;
            private bool _useHelix;
            private bool _extrasSpinOutward;
            private int _activeSpikeCount;
            private int _activeExtraCount;
            private float _lightPeakIntensity;

            private Color _coreHdrCol;
            private Color _primaryCol;
            private Color _secondaryCol;
            private Color _darkContrastCol;
            private Color _smokeCol;
            private Color _spikeBaseCol;
            private Color _spikeEmissiveCol;

            public void BuildHierarchy()
            {
                _mpb = new MaterialPropertyBlock();

                _darkContrastTr = CreateChildMesh("DarkContrastCore", transform, FacetedCoreMesh, SharedDarkContrastAlphaMat,
                    Vector3.up * 0.25f, Quaternion.identity, Vector3.one * 0.5f, out _darkContrastMr);

                _coreCrystalTr = CreateChildMesh("PlasmaCrystalCore", transform, FacetedCoreMesh, SharedCrispAddMat,
                    Vector3.up * 0.30f, Quaternion.identity, Vector3.one * 0.4f, out _coreCrystalMr);

                _starFlareTr = CreateChildMesh("StarburstFlare", transform, StarFlareMesh, SharedCrispAddMat,
                    Vector3.up * 0.35f, Quaternion.identity, Vector3.one * 0.8f, out _starFlareMr);

                _ringPrimaryTr = CreateChildMesh("ShockRingPrimary", transform, BeveledRingMesh, SharedWispyAddMat,
                    Vector3.up * 0.14f, Quaternion.identity, Vector3.one, out _ringPrimaryMr);

                _ringSecondaryTr = CreateChildMesh("ShockRingSecondary", transform, BeveledRingMesh, SharedWispyAddMat,
                    Vector3.up * 0.32f, Quaternion.Euler(24f, 0f, -18f), Vector3.one, out _ringSecondaryMr);

                _sealOctaTr = CreateChildMesh("ArcaneSealOctagram", transform, OctagramSealMesh, SharedCrispAddMat,
                    Vector3.up * 0.10f, Quaternion.identity, Vector3.one, out _sealOctaMr);

                _helixVortexTr = CreateChildMesh("EnergyHelixVortex", transform, HelixRibbonMesh, SharedWispyAddMat,
                    Vector3.up * 0.08f, Quaternion.identity, Vector3.one, out _helixVortexMr);

                for (int i = 0; i < BurstExtraCount; i++)
                {
                    _extrasTr[i] = CreateChildMesh($"SignatureLayer_{i}", transform, CrescentSlashMesh, SharedWispyAddMat,
                        Vector3.zero, Quaternion.identity, Vector3.one, out _extrasMr[i]);
                    _extrasMf[i] = _extrasTr[i].GetComponent<MeshFilter>();
                }

                for (int i = 0; i < BurstSpikeCount; i++)
                {
                    _spikesTr[i] = CreateChildMesh($"PbrEruptSpike_{i}", transform, JaggedSpikeMesh, SharedPbrRoughStoneMat,
                        Vector3.zero, Quaternion.identity, Vector3.one * 0.1f, out _spikesMr[i]);
                    _spikesMf[i] = _spikesTr[i].GetComponent<MeshFilter>();
                }

                for (int i = 0; i < BurstSparkCount; i++)
                {
                    _sparksTr[i] = CreateChildMesh($"BallisticShard_{i}", transform, TaperedShardMesh, SharedCrispAddMat,
                        Vector3.zero, Quaternion.identity, new Vector3(0.12f, 0.12f, 0.65f), out _sparksMr[i]);
                }

                for (int i = 0; i < BurstSmokeCount; i++)
                {
                    _smokesTr[i] = CreateChildMesh($"CraggySmokePuff_{i}", transform, CraggySmokeMesh, SharedSoftSmokeAlphaMat,
                        Vector3.zero, Quaternion.identity, Vector3.one * 0.4f, out _smokesMr[i]);
                }

                var lightGo = new GameObject("ControlledBurstLight");
                lightGo.transform.SetParent(transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 1.4f, 0f);
                _burstLight = lightGo.AddComponent<Light>();
                _burstLight.type = LightType.Point;
                _burstLight.shadows = LightShadows.None;
                _burstLight.enabled = false;
            }

            public void ConfigurePlayerImpact(string poolKey, HeroClass heroClass, Vector3 impactDir, float scale, bool isUltimate)
            {
                PoolKey = poolKey;
                _elapsed = 0f;
                _duration = isUltimate ? 0.68f : 0.44f;
                _radius = Mathf.Max(1.2f, 2.35f * scale);
                _useSeal = isUltimate || heroClass == HeroClass.KiemThanh;
                _useHelix = heroClass == HeroClass.LongToc || isUltimate;
                _extrasSpinOutward = false;

                bool redWeapon = RedLootInventory.HasEquippedRedWeapon(heroClass);

                if (heroClass == HeroClass.KiemThanh)
                {
                    _coreHdrCol = redWeapon ? new Color(1.0f, 0.86f, 0.42f) : new Color(0.86f, 0.97f, 1.0f);
                    _primaryCol = redWeapon ? new Color(0.96f, 0.18f, 0.10f) : new Color(0.24f, 0.82f, 1.0f);
                    _secondaryCol = redWeapon ? new Color(1.0f, 0.76f, 0.20f) : new Color(0.32f, 0.52f, 0.98f);
                    _darkContrastCol = redWeapon ? new Color(0.12f, 0.02f, 0.03f, 0.76f) : new Color(0.03f, 0.08f, 0.16f, 0.72f);
                    _smokeCol = redWeapon ? new Color(0.16f, 0.06f, 0.06f, 0.52f) : new Color(0.58f, 0.74f, 0.86f, 0.44f);
                    _spikeBaseCol = redWeapon ? new Color(0.85f, 0.70f, 0.24f) : new Color(0.74f, 0.90f, 0.98f);
                    _spikeEmissiveCol = _primaryCol;

                    // 4 lưỡi kiếm khí chéo chữ X vát kim cương
                    _activeExtraCount = isUltimate ? 4 : 2;
                    for (int i = 0; i < BurstExtraCount; i++)
                    {
                        bool on = i < _activeExtraCount;
                        _extrasTr[i].gameObject.SetActive(on);
                        if (!on) continue;
                        _extrasMf[i].sharedMesh = (i < 2) ? CrescentSlashMesh : DiamondBladeMesh;
                        _extrasMr[i].sharedMaterial = SharedWispyAddMat;
                        _extrasTr[i].localPosition = new Vector3(0f, 0.45f * scale, 0f);
                        _extrasTr[i].localRotation = Quaternion.Euler(i * 42f - 28f, i * 90f, (i % 2 == 0) ? 38f : -38f);
                    }

                    SetupSpikes(isUltimate ? 6 : 4, DiamondBladeMesh, SharedPbrForgedMetalMat, scale * 0.85f, 1.8f);
                }
                else if (heroClass == HeroClass.LongToc)
                {
                    _coreHdrCol = new Color(1.0f, 0.90f, 0.48f);
                    _primaryCol = new Color(0.98f, 0.34f, 0.07f);
                    _secondaryCol = new Color(0.96f, 0.74f, 0.16f);
                    _darkContrastCol = new Color(0.10f, 0.03f, 0.02f, 0.82f);
                    _smokeCol = new Color(0.11f, 0.06f, 0.05f, 0.68f);
                    _spikeBaseCol = new Color(0.15f, 0.06f, 0.05f);
                    _spikeEmissiveCol = new Color(1.0f, 0.36f, 0.06f);

                    _activeExtraCount = 2;
                    for (int i = 0; i < BurstExtraCount; i++)
                    {
                        bool on = i < _activeExtraCount;
                        _extrasTr[i].gameObject.SetActive(on);
                        if (!on) continue;
                        _extrasMf[i].sharedMesh = CrescentSlashMesh;
                        _extrasMr[i].sharedMaterial = SharedWispyAddMat;
                        _extrasTr[i].localPosition = new Vector3(0f, 0.35f * scale, 0f);
                        _extrasTr[i].localRotation = Quaternion.Euler((i == 0) ? 18f : -18f, i * 180f, (i == 0) ? -24f : 24f);
                    }

                    SetupSpikes(isUltimate ? 6 : 5, JaggedSpikeMesh, SharedPbrRoughStoneMat, scale, 2.2f);
                }
                else // HeroClass.TuLa
                {
                    _coreHdrCol = new Color(1.0f, 0.84f, 0.38f);
                    _primaryCol = new Color(0.94f, 0.14f, 0.18f);
                    _secondaryCol = new Color(0.66f, 0.16f, 0.96f);
                    _darkContrastCol = new Color(0.06f, 0.01f, 0.08f, 0.84f);
                    _smokeCol = new Color(0.09f, 0.03f, 0.11f, 0.66f);
                    _spikeBaseCol = new Color(0.11f, 0.04f, 0.09f);
                    _spikeEmissiveCol = new Color(0.96f, 0.16f, 0.24f);

                    _activeExtraCount = isUltimate ? 4 : 2;
                    for (int i = 0; i < BurstExtraCount; i++)
                    {
                        bool on = i < _activeExtraCount;
                        _extrasTr[i].gameObject.SetActive(on);
                        if (!on) continue;
                        bool isBolt = i >= 2;
                        _extrasMf[i].sharedMesh = isBolt ? ZigZagBoltMesh : CrescentSlashMesh;
                        _extrasMr[i].sharedMaterial = isBolt ? SharedCrispAddMat : SharedWispyAddMat;
                        _extrasTr[i].localPosition = new Vector3(0f, 0.32f * scale, 0f);
                        _extrasTr[i].localRotation = isBolt
                            ? Quaternion.Euler(NextRange(-20f, 20f), i * 135f, NextRange(-22f, 22f))
                            : Quaternion.Euler(0f, i * 180f, (i == 0) ? -32f : 32f);
                    }

                    SetupSpikes(isUltimate ? 6 : 5, JaggedSpikeMesh, SharedPbrRoughStoneMat, scale, 2.35f);
                }

                _ringSecondaryTr.localRotation = Quaternion.Euler(36f, NextRange(0f, 180f), -28f);
                _sealOctaTr.gameObject.SetActive(_useSeal);
                _helixVortexTr.gameObject.SetActive(_useHelix);

                SetupSparksAndSmoke(impactDir, scale * (isUltimate ? 1.25f : 1.0f));
                ConfigureOptionalLight(isUltimate, _primaryCol, 14f * scale, Mathf.Max(8f, _radius * 2.8f));
                Tick(0.0001f);
            }

            public void ConfigureBossBurst(string poolKey, EnemyType bossType, float radius)
            {
                PoolKey = poolKey;
                _elapsed = 0f;
                _radius = radius;
                _duration = Mathf.Clamp(0.52f + radius * 0.035f, 0.52f, 0.86f);
                _useSeal = true;
                _extrasSpinOutward = false;

                float unitScale = Mathf.Clamp(radius / 3.6f, 0.45f, 4.5f);

                switch (bossType)
                {
                    case EnemyType.SkeletonLordBoss:
                    case EnemyType.ArmoredSkeleton:
                        _coreHdrCol = new Color(0.84f, 1.0f, 0.88f);
                        _primaryCol = new Color(0.18f, 0.94f, 0.52f);
                        _secondaryCol = new Color(0.86f, 0.88f, 0.78f);
                        _darkContrastCol = new Color(0.02f, 0.09f, 0.06f, 0.84f);
                        _smokeCol = new Color(0.08f, 0.18f, 0.13f, 0.62f);
                        _spikeBaseCol = new Color(0.84f, 0.85f, 0.76f);
                        _spikeEmissiveCol = new Color(0.20f, 0.90f, 0.50f);
                        _useHelix = false;

                        _activeExtraCount = 2;
                        for (int i = 0; i < BurstExtraCount; i++)
                        {
                            bool on = i < _activeExtraCount;
                            _extrasTr[i].gameObject.SetActive(on);
                            if (!on) continue;
                            _extrasMf[i].sharedMesh = CrescentSlashMesh;
                            _extrasMr[i].sharedMaterial = SharedWispyAddMat;
                            _extrasTr[i].localPosition = new Vector3(0f, 0.45f * unitScale, 0f);
                            _extrasTr[i].localRotation = Quaternion.Euler(0f, i * 180f, (i == 0) ? 14f : -14f);
                        }
                        SetupSpikes(BurstSpikeCount, JaggedSpikeMesh, SharedPbrRoughStoneMat, unitScale, 2.75f);
                        break;

                    case EnemyType.ThunderDemonBoss:
                    case EnemyType.OneHornDemon:
                        _coreHdrCol = new Color(0.86f, 0.97f, 1.0f);
                        _primaryCol = new Color(0.28f, 0.88f, 1.0f);
                        _secondaryCol = new Color(0.68f, 0.26f, 0.98f);
                        _darkContrastCol = new Color(0.04f, 0.02f, 0.12f, 0.84f);
                        _smokeCol = new Color(0.09f, 0.07f, 0.18f, 0.58f);
                        _spikeBaseCol = new Color(0.14f, 0.12f, 0.24f);
                        _spikeEmissiveCol = new Color(0.35f, 0.86f, 1.0f);
                        _useHelix = true;

                        // 4 cột sét ZigZag giật tung từ tâm nổ Boss Lôi Đế
                        _activeExtraCount = BurstExtraCount;
                        for (int i = 0; i < BurstExtraCount; i++)
                        {
                            _extrasTr[i].gameObject.SetActive(true);
                            _extrasMf[i].sharedMesh = ZigZagBoltMesh;
                            _extrasMr[i].sharedMaterial = SharedCrispAddMat;
                            float ang = i * 90f + 25f;
                            float rad = ang * Mathf.Deg2Rad;
                            _extrasTr[i].localPosition = new Vector3(Mathf.Cos(rad) * (radius * 0.22f), 0.12f, Mathf.Sin(rad) * (radius * 0.22f));
                            _extrasTr[i].localRotation = Quaternion.Euler(NextRange(-22f, 22f), ang, NextRange(-22f, 22f));
                        }
                        SetupSpikes(4, TaperedShardMesh, SharedPbrForgedMetalMat, unitScale * 0.9f, 2.3f);
                        break;

                    case EnemyType.InfernoFloraBoss:
                    case EnemyType.FlowerFlamethrower:
                        _coreHdrCol = new Color(1.0f, 0.90f, 0.42f);
                        _primaryCol = new Color(0.96f, 0.24f, 0.34f);
                        _secondaryCol = new Color(1.0f, 0.56f, 0.12f);
                        _darkContrastCol = new Color(0.11f, 0.03f, 0.04f, 0.80f);
                        _smokeCol = new Color(0.16f, 0.07f, 0.06f, 0.58f);
                        _spikeBaseCol = new Color(0.24f, 0.42f, 0.16f);
                        _spikeEmissiveCol = new Color(0.96f, 0.36f, 0.12f);
                        _useHelix = true;
                        _extrasSpinOutward = true;

                        // 4 cánh hoa lửa vát nhọn bung xoáy tỏa tròn
                        _activeExtraCount = BurstExtraCount;
                        for (int i = 0; i < BurstExtraCount; i++)
                        {
                            _extrasTr[i].gameObject.SetActive(true);
                            _extrasMf[i].sharedMesh = DiamondBladeMesh;
                            _extrasMr[i].sharedMaterial = SharedWispyAddMat;
                            float ang = i * 90f;
                            _extrasTr[i].localPosition = new Vector3(0f, 0.35f * unitScale, 0f);
                            _extrasTr[i].localRotation = Quaternion.Euler(78f, ang, 0f);
                        }
                        SetupSpikes(BurstSpikeCount, DiamondBladeMesh, SharedPbrWovenClothMat, unitScale * 0.95f, 2.1f);
                        break;

                    default: // AncientDragonBoss & fallback
                        _coreHdrCol = new Color(1.0f, 0.92f, 0.52f);
                        _primaryCol = new Color(0.98f, 0.28f, 0.06f);
                        _secondaryCol = new Color(0.98f, 0.76f, 0.16f);
                        _darkContrastCol = new Color(0.10f, 0.03f, 0.02f, 0.86f);
                        _smokeCol = new Color(0.10f, 0.05f, 0.04f, 0.72f);
                        _spikeBaseCol = new Color(0.14f, 0.05f, 0.04f);
                        _spikeEmissiveCol = new Color(1.0f, 0.32f, 0.05f);
                        _useHelix = true;

                        _activeExtraCount = 2;
                        for (int i = 0; i < BurstExtraCount; i++)
                        {
                            bool on = i < _activeExtraCount;
                            _extrasTr[i].gameObject.SetActive(on);
                            if (!on) continue;
                            _extrasMf[i].sharedMesh = CrescentSlashMesh;
                            _extrasMr[i].sharedMaterial = SharedWispyAddMat;
                            _extrasTr[i].localPosition = new Vector3(0f, 0.5f * unitScale, 0f);
                            _extrasTr[i].localRotation = Quaternion.Euler((i == 0) ? 22f : -22f, i * 180f, (i == 0) ? -18f : 18f);
                        }
                        SetupSpikes(BurstSpikeCount, JaggedSpikeMesh, SharedPbrDragonScaleMat, unitScale * 1.1f, 2.85f);
                        break;
                }

                _ringSecondaryTr.localRotation = Quaternion.Euler(32f, NextRange(0f, 180f), -26f);
                _sealOctaTr.gameObject.SetActive(_useSeal);
                _helixVortexTr.gameObject.SetActive(_useHelix);

                SetupSparksAndSmoke(Vector3.up, unitScale * 1.15f);
                ConfigureOptionalLight(true, _primaryCol, Mathf.Clamp(radius * 3.8f, 10f, 26f), Mathf.Clamp(radius * 3.2f, 10f, 34f));
                Tick(0.0001f);
            }

            private void SetupSpikes(int count, Mesh mesh, Material sharedPbrMat, float scale, float heightMul)
            {
                _activeSpikeCount = Mathf.Clamp(count, 0, BurstSpikeCount);
                for (int i = 0; i < BurstSpikeCount; i++)
                {
                    bool on = i < _activeSpikeCount;
                    _spikesTr[i].gameObject.SetActive(on);
                    if (!on) continue;

                    _spikesMf[i].sharedMesh = mesh;
                    _spikesMr[i].sharedMaterial = sharedPbrMat;

                    float ang = (i / (float)_activeSpikeCount) * Mathf.PI * 2f + NextRange(-0.18f, 0.18f);
                    Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    _spikeBaseDirs[i] = radial;

                    float w = NextRange(0.28f, 0.44f) * scale;
                    float h = NextRange(0.78f, 1.18f) * heightMul * scale;
                    _spikeTargetScales[i] = new Vector3(w, h, w);

                    _spikesTr[i].localPosition = radial * (_radius * 0.36f);
                    _spikesTr[i].localRotation = Quaternion.LookRotation(radial, Vector3.up) * Quaternion.Euler(-62f, 0f, 0f);
                }
            }

            private void SetupSparksAndSmoke(Vector3 biasDir, float scale)
            {
                Vector3 upBias = (biasDir + Vector3.up * 1.15f).normalized;
                for (int i = 0; i < BurstSparkCount; i++)
                {
                    _sparksTr[i].gameObject.SetActive(true);
                    float ang = (i / (float)BurstSparkCount) * Mathf.PI * 2f + NextRange(-0.24f, 0.24f);
                    float outR = NextRange(0.55f, 1.0f);
                    Vector3 dir = (new Vector3(Mathf.Cos(ang) * outR, NextRange(0.45f, 1.35f), Mathf.Sin(ang) * outR) + upBias * 0.45f).normalized;
                    float spd = NextRange(7.5f, 15.5f) * Mathf.Clamp(scale, 0.65f, 2.2f);

                    _sparkVels[i] = dir * spd;
                    _sparkBaseLen[i] = NextRange(0.55f, 1.15f) * Mathf.Clamp(scale, 0.6f, 1.8f);
                    _sparksTr[i].localPosition = dir * (0.22f * scale) + Vector3.up * 0.25f;
                    _sparksTr[i].localRotation = Quaternion.LookRotation(dir);
                }

                for (int i = 0; i < BurstSmokeCount; i++)
                {
                    _smokesTr[i].gameObject.SetActive(true);
                    float ang = (i / (float)BurstSmokeCount) * Mathf.PI * 2f + NextRange(-0.2f, 0.2f);
                    Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    _smokesTr[i].localPosition = radial * (_radius * 0.24f) + Vector3.up * (0.28f * scale);
                    _smokesTr[i].localRotation = Quaternion.Euler(NextRange(0f, 360f), NextRange(0f, 360f), NextRange(0f, 360f));
                    _smokeVels[i] = radial * (NextRange(2.4f, 4.8f) * Mathf.Clamp(scale, 0.6f, 1.8f)) + Vector3.up * NextRange(1.6f, 3.6f);
                    _smokeSpins[i] = new Vector3(NextRange(-80f, 80f), NextRange(-110f, 110f), NextRange(-80f, 80f));
                }
            }

            private void ConfigureOptionalLight(bool wantLight, Color col, float intensity, float range)
            {
                ReleaseLightSlot();
                if (wantLight && _burstLight != null && _activeBurstLights < MaxActiveBurstLights)
                {
                    _activeBurstLights++;
                    _holdingLightSlot = true;
                    _lightPeakIntensity = Mathf.Min(26f, intensity);
                    _burstLight.color = col;
                    _burstLight.range = range;
                    _burstLight.intensity = _lightPeakIntensity;
                    _burstLight.enabled = true;
                }
                else if (_burstLight != null)
                {
                    _burstLight.enabled = false;
                }
            }

            private void ReleaseLightSlot()
            {
                if (_holdingLightSlot)
                {
                    _holdingLightSlot = false;
                    _activeBurstLights = Mathf.Max(0, _activeBurstLights - 1);
                }
                if (_burstLight != null)
                    _burstLight.enabled = false;
            }

            public bool Tick(float dt)
            {
                _elapsed += dt;
                float u = Mathf.Clamp01(_elapsed / _duration);
                float easeOut = 1f - (1f - u) * (1f - u) * (1f - u);
                float fade = 1f - u * u;

                // 1. Nền tối tương phản giúp lõi năng lượng nổi khối sâu (không bị bệt trắng)
                float darkS = Mathf.Lerp(_radius * 0.18f, _radius * 0.64f, easeOut);
                _darkContrastTr.localScale = new Vector3(darkS, darkS * 0.42f, darkS);
                Color dc = _darkContrastCol;
                dc.a *= fade;
                ApplyUnlitBlock(_darkContrastMr, _mpb, dc);

                // 2. Lõi tinh thể & Tia chớp chữ thập HDR có kiểm soát
                float coreLife = Mathf.Clamp01(_elapsed / (_duration * 0.58f));
                if (coreLife < 1f)
                {
                    _coreCrystalTr.gameObject.SetActive(true);
                    _starFlareTr.gameObject.SetActive(true);
                    float corePop = coreLife < 0.22f
                        ? Mathf.Lerp(0.25f, 1.0f, coreLife / 0.22f)
                        : Mathf.Lerp(1.0f, 0.08f, (coreLife - 0.22f) / 0.78f);

                    float cSize = _radius * 0.42f * corePop;
                    _coreCrystalTr.localScale = new Vector3(cSize, cSize * 0.85f, cSize);
                    _coreCrystalTr.Rotate(180f * dt, 320f * dt, 140f * dt, Space.Self);
                    ApplyUnlitBlock(_coreCrystalMr, _mpb, ClampControlledHdr(_coreHdrCol, 1.48f, (1f - coreLife), 1.65f));

                    float fSize = _radius * 0.78f * corePop;
                    _starFlareTr.localScale = new Vector3(fSize, fSize * 0.65f, fSize);
                    _starFlareTr.Rotate(0f, -260f * dt, 0f, Space.Self);
                    ApplyUnlitBlock(_starFlareMr, _mpb, ClampControlledHdr(_coreHdrCol, 1.35f, (1f - coreLife * coreLife), 1.60f));
                }
                else
                {
                    _coreCrystalTr.gameObject.SetActive(false);
                    _starFlareTr.gameObject.SetActive(false);
                }

                // 3. Hai vòng sóng xung kích vát cạnh sắc nét
                float r1 = Mathf.Lerp(_radius * 0.20f, _radius * 1.12f, easeOut);
                _ringPrimaryTr.localScale = new Vector3(r1, Mathf.Lerp(1.15f, 0.20f, u), r1);
                _ringPrimaryTr.Rotate(0f, 190f * dt, 0f, Space.Self);
                ApplyUnlitBlock(_ringPrimaryMr, _mpb, ClampControlledHdr(_primaryCol, 1.32f, 0.94f * fade, 1.55f));

                float r2 = Mathf.Lerp(_radius * 0.16f, _radius * 0.92f, easeOut);
                _ringSecondaryTr.localScale = new Vector3(r2, Mathf.Lerp(0.95f, 0.18f, u), r2);
                _ringSecondaryTr.Rotate(0f, -240f * dt, 0f, Space.Self);
                ApplyUnlitBlock(_ringSecondaryMr, _mpb, ClampControlledHdr(_secondaryCol, 1.28f, 0.88f * fade, 1.52f));

                // 4. Pháp trận Bát Quái & Dải Xoắn Năng Lượng
                if (_useSeal)
                {
                    float sOcta = Mathf.Lerp(_radius * 0.22f, _radius * 0.96f, easeOut);
                    _sealOctaTr.localScale = Vector3.one * sOcta;
                    _sealOctaTr.Rotate(0f, -150f * dt, 0f, Space.Self);
                    ApplyUnlitBlock(_sealOctaMr, _mpb, ClampControlledHdr(_secondaryCol, 1.22f, 0.82f * fade, 1.48f));
                }

                if (_useHelix)
                {
                    float hxW = Mathf.Lerp(_radius * 0.22f, _radius * 0.62f, easeOut);
                    float hxH = Mathf.Lerp(_radius * 0.35f, _radius * 1.35f, easeOut) * (1f - u * 0.35f);
                    _helixVortexTr.localScale = new Vector3(hxW, hxH, hxW);
                    _helixVortexTr.Rotate(0f, 420f * dt, 0f, Space.Self);
                    ApplyUnlitBlock(_helixVortexMr, _mpb, ClampControlledHdr(_primaryCol, 1.25f, 0.84f * fade, 1.50f));
                }

                // 5. Lớp hình học đặc trưng theo Hệ / Boss (Crescent / Kiếm / Tia Sét / Cánh Hoa)
                for (int i = 0; i < _activeExtraCount; i++)
                {
                    Transform et = _extrasTr[i];
                    Mesh sharedM = _extrasMf[i].sharedMesh;
                    if (ReferenceEquals(sharedM, ZigZagBoltMesh))
                    {
                        float boltFade = Mathf.Clamp01(1f - _elapsed / (_duration * 0.65f));
                        float bW = Mathf.Lerp(0.55f, 0.10f, 1f - boltFade) * Mathf.Clamp(_radius * 0.25f, 0.6f, 1.8f);
                        et.localScale = new Vector3(bW, _radius * 1.45f, bW);
                        et.Rotate(0f, 380f * dt, 0f, Space.Self);
                        ApplyUnlitBlock(_extrasMr[i], _mpb, ClampControlledHdr((i & 1) == 0 ? _coreHdrCol : _primaryCol, 1.45f, boltFade, 1.65f));
                    }
                    else if (_extrasSpinOutward)
                    {
                        float ang = i * 90f + _elapsed * 320f;
                        float rad = ang * Mathf.Deg2Rad;
                        float dist = Mathf.Lerp(_radius * 0.15f, _radius * 0.95f, easeOut);
                        et.localPosition = new Vector3(Mathf.Cos(rad) * dist, 0.35f + u * 0.6f, Mathf.Sin(rad) * dist);
                        et.localRotation = Quaternion.Euler(75f, ang, 0f);
                        float pS = Mathf.Clamp(_radius * 0.26f, 0.45f, 1.6f) * (1f - u * 0.65f);
                        et.localScale = new Vector3(pS * 0.65f, pS * 2.1f, pS * 0.35f);
                        ApplyUnlitBlock(_extrasMr[i], _mpb, ClampControlledHdr((i & 1) == 0 ? _primaryCol : _secondaryCol, 1.32f, fade, 1.55f));
                    }
                    else
                    {
                        float sl = Mathf.Lerp(_radius * 0.35f, _radius * 1.05f, easeOut);
                        et.localScale = new Vector3(sl, Mathf.Lerp(1.1f, 0.22f, u), sl);
                        et.Rotate(0f, ((i & 1) == 0 ? 220f : -220f) * dt, 0f, Space.Self);
                        ApplyUnlitBlock(_extrasMr[i], _mpb, ClampControlledHdr((i & 1) == 0 ? _primaryCol : _coreHdrCol, 1.35f, 0.92f * fade, 1.58f));
                    }
                }

                // 6. Gai đá / Tinh thể PBR trồi gắt rồi lặn xuống
                float spikePop = u < 0.24f ? (1f - Mathf.Pow(1f - u / 0.24f, 3f)) : 1f;
                float spikeSink = u > 0.58f ? Mathf.Clamp01(1f - (u - 0.58f) / 0.42f) : 1f;
                for (int i = 0; i < _activeSpikeCount; i++)
                {
                    Vector3 ts = _spikeTargetScales[i];
                    float curH = ts.y * spikePop * spikeSink;
                    _spikesTr[i].localPosition = _spikeBaseDirs[i] * Mathf.Lerp(_radius * 0.24f, _radius * 0.62f, easeOut);
                    _spikesTr[i].localScale = new Vector3(ts.x * spikeSink, Mathf.Max(0.02f, curH), ts.z * spikeSink);
                    ApplyPbrBlock(_spikesMr[i], _mpb, _spikeBaseCol, _spikeEmissiveCol, 1.45f * fade);
                }

                // 7. Mảnh năng lượng & Tia lửa văng cầu vồng chịu trọng lực + lực cản không khí
                float drag = Mathf.Max(0.2f, 1f - 2.6f * dt);
                for (int i = 0; i < BurstSparkCount; i++)
                {
                    Vector3 v = _sparkVels[i];
                    v.y -= 23.5f * dt;
                    v.x *= drag;
                    v.z *= drag;
                    _sparkVels[i] = v;

                    Transform st = _sparksTr[i];
                    Vector3 nextLocal = st.localPosition + v * dt;
                    if (nextLocal.y < 0.04f)
                    {
                        nextLocal.y = 0.04f;
                        _sparkVels[i].y = Mathf.Abs(v.y) * 0.28f;
                    }
                    st.localPosition = nextLocal;
                    if (v.sqrMagnitude > 0.04f)
                        st.localRotation = Quaternion.LookRotation(v);

                    float shrink = 1f - u;
                    float len = _sparkBaseLen[i] * Mathf.Lerp(1.15f, 0.18f, u);
                    float thick = 0.13f * shrink * Mathf.Clamp(_radius * 0.35f, 0.7f, 1.6f);
                    st.localScale = new Vector3(thick, thick, len);

                    Color sc = (i % 3 == 0) ? _coreHdrCol : ((i % 3 == 1) ? _primaryCol : _secondaryCol);
                    ApplyUnlitBlock(_sparksMr[i], _mpb, ClampControlledHdr(sc, 1.38f, shrink, 1.60f));
                }

                // 8. Khói bụi đa diện cuộn nở và tiêu biến mượt
                float smokeDrag = Mathf.Lerp(1f, 0.22f, u);
                float smokeAlphaFactor = u < 0.18f ? (u / 0.18f) : Mathf.Pow(1f - (u - 0.18f) / 0.82f, 1.45f);
                for (int i = 0; i < BurstSmokeCount; i++)
                {
                    Transform sm = _smokesTr[i];
                    sm.localPosition += _smokeVels[i] * (dt * smokeDrag);
                    sm.Rotate(_smokeSpins[i] * dt, Space.Self);
                    float smScale = Mathf.Lerp(_radius * 0.18f, _radius * 0.56f, easeOut);
                    sm.localScale = new Vector3(smScale * 1.15f, smScale * 0.85f, smScale * 1.15f);

                    Color smc = _smokeCol;
                    smc.a *= smokeAlphaFactor;
                    ApplyUnlitBlock(_smokesMr[i], _mpb, smc);
                }

                if (_holdingLightSlot && _burstLight != null)
                {
                    _burstLight.intensity = _lightPeakIntensity * fade * fade;
                }

                if (_elapsed >= _duration)
                {
                    ReleaseLightSlot();
                    return false;
                }
                return true;
            }

            public void OnSpawned()
            {
                _elapsed = 0f;
            }

            public void OnDespawned()
            {
                ReleaseLightSlot();
            }

            private void OnDisable()
            {
                ReleaseLightSlot();
            }
        }

        /// <summary>
        /// Cầu Lửa Đa Lớp Pooled (Lõi tinh thể nóng chảy + Vỏ đá nham thạch PBR xoay ngược + Vòng chấn động + Đuôi xoắn lửa + 6 hạt tàn lửa kéo đuôi).
        /// </summary>
        internal sealed class PooledFireballRig : MonoBehaviour, IPoolable
        {
            private MaterialPropertyBlock _mpb;
            private Transform _coreCrystalTr;
            private MeshRenderer _coreCrystalMr;

            private Transform _slagShellTr;
            private MeshRenderer _slagShellMr;

            private Transform _coronaRingTr;
            private MeshRenderer _coronaRingMr;

            private Transform _tailHelixTr;
            private MeshRenderer _tailHelixMr;

            private readonly Transform[] _embersTr = new Transform[FireballTrailEmberCount];
            private readonly MeshRenderer[] _embersMr = new MeshRenderer[FireballTrailEmberCount];
            private readonly float[] _emberPhases = new float[FireballTrailEmberCount];
            private readonly Vector2[] _emberRadials = new Vector2[FireballTrailEmberCount];

            private Vector3 _flightDir;
            private float _autoFlightSpeed;
            private float _age;
            private Color _coreCol;
            private Color _rimCol;
            private Color _shellDarkBase;

            public void BuildHierarchy()
            {
                _mpb = new MaterialPropertyBlock();

                // 1. Lõi tinh thể năng lượng nóng chảy (không dùng Sphere trơn)
                _coreCrystalTr = CreateChildMesh("FireballCrystalCore", transform, FacetedCoreMesh, SharedCrispAddMat,
                    Vector3.zero, Quaternion.identity, Vector3.one * 0.56f, out _coreCrystalMr);

                // 2. Vỏ đá nham thạch gồ ghề PBR xoay ngược chiều tạo độ sâu vật chất
                _slagShellTr = CreateChildMesh("FireballMagmaCage", transform, CraggyMeteorMesh, SharedPbrRoughStoneMat,
                    Vector3.zero, Quaternion.identity, Vector3.one * 0.78f, out _slagShellMr);

                // 3. Vòng sóng nhiệt chấn động nghiêng quanh xích đạo cầu lửa
                _coronaRingTr = CreateChildMesh("FireballCoronaRing", transform, BeveledRingMesh, SharedWispyAddMat,
                    Vector3.zero, Quaternion.Euler(76f, 0f, 18f), new Vector3(1.12f, 0.55f, 1.12f), out _coronaRingMr);

                // 4. Đuôi lốc lửa xoắn ốc vươn về phía sau (-Z)
                _tailHelixTr = CreateChildMesh("FireballHelixWake", transform, HelixRibbonMesh, SharedWispyAddMat,
                    new Vector3(0f, 0f, -0.18f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0.68f, 2.25f, 0.68f), out _tailHelixMr);

                // 5. 6 hạt tàn lửa vát nhọn tách khỏi đầu cầu lửa bay dạt về sau
                for (int i = 0; i < FireballTrailEmberCount; i++)
                {
                    _embersTr[i] = CreateChildMesh($"TrailingEmber_{i}", transform, TaperedShardMesh, SharedCrispAddMat,
                        Vector3.zero, Quaternion.identity, new Vector3(0.11f, 0.11f, 0.48f), out _embersMr[i]);
                    _emberPhases[i] = i / (float)FireballTrailEmberCount;
                    float ang = i * (Mathf.PI * 2f / FireballTrailEmberCount);
                    _emberRadials[i] = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                }
            }

            public void Configure(Vector3 dir, float scale, Color coreColor, Color rimColor, float autoFlightSpeed)
            {
                _flightDir = dir;
                _autoFlightSpeed = autoFlightSpeed;
                _age = 0f;
                _coreCol = coreColor;
                _rimCol = rimColor;
                _shellDarkBase = new Color(
                    Mathf.Clamp01(rimColor.r * 0.22f + 0.04f),
                    Mathf.Clamp01(rimColor.g * 0.16f + 0.02f),
                    Mathf.Clamp01(rimColor.b * 0.16f + 0.02f),
                    1f);

                ApplyUnlitBlock(_coreCrystalMr, _mpb, ClampControlledHdr(_coreCol, 1.48f, 0.96f, 1.65f));
                ApplyPbrBlock(_slagShellMr, _mpb, _shellDarkBase, _rimCol, 1.42f);
                ApplyUnlitBlock(_coronaRingMr, _mpb, ClampControlledHdr(_rimCol, 1.28f, 0.88f, 1.55f));
                ApplyUnlitBlock(_tailHelixMr, _mpb, ClampControlledHdr(Color.Lerp(_rimCol, _coreCol, 0.35f), 1.22f, 0.82f, 1.50f));
            }

            public void Tick(float dt)
            {
                _age += dt;
                if (_autoFlightSpeed > 0.001f)
                {
                    transform.position += _flightDir * (_autoFlightSpeed * dt);
                }

                float pulse = 1f + Mathf.Sin(_age * 28f) * 0.09f;
                _coreCrystalTr.localScale = Vector3.one * (0.56f * pulse);
                _coreCrystalTr.Rotate(260f * dt, 380f * dt, 190f * dt, Space.Self);

                _slagShellTr.localScale = Vector3.one * (0.76f * (2f - pulse));
                _slagShellTr.Rotate(-190f * dt, -290f * dt, 140f * dt, Space.Self);

                _coronaRingTr.Rotate(0f, 420f * dt, 240f * dt, Space.Self);
                _tailHelixTr.Rotate(0f, 520f * dt, 0f, Space.Self);

                for (int i = 0; i < FireballTrailEmberCount; i++)
                {
                    float p = (_emberPhases[i] + _age * 3.1f) % 1f;
                    Vector2 rad = _emberRadials[i];
                    float spread = Mathf.Lerp(0.18f, 0.62f, p);
                    float dropY = -p * p * 0.28f; // chịu trọng lực võng nhẹ xuống ở cuối đuôi
                    Vector3 lp = new Vector3(rad.x * spread, rad.y * spread + dropY, -Mathf.Lerp(0.15f, 2.35f, p));
                    _embersTr[i].localPosition = lp;

                    float s = 1f - p;
                    _embersTr[i].localScale = new Vector3(0.11f * s, 0.11f * s, Mathf.Lerp(0.55f, 0.14f, p));
                    Color ec = Color.Lerp(_coreCol, _rimCol, p);
                    ApplyUnlitBlock(_embersMr[i], _mpb, ClampControlledHdr(ec, 1.32f, 0.92f * s, 1.55f));
                }
            }

            public void OnSpawned()
            {
                _age = 0f;
            }

            public void OnDespawned()
            {
                if (_instance != null)
                    _instance.UnregisterFireball(this);
            }

            private void OnDestroy()
            {
                if (_instance != null)
                    _instance.UnregisterFireball(this);
            }
        }

        /// <summary>
        /// Vòng cảnh báo kỹ năng Boss có pháp trận Bát Quái &amp; vành tiến trình nạp đầy (Zero-GC, Pooled).
        /// </summary>
        internal sealed class PooledTelegraphRig : MonoBehaviour, IPoolable
        {
            private MaterialPropertyBlock _mpb;
            private Transform _outerRingTr;
            private MeshRenderer _outerRingMr;
            private Transform _fillRingTr;
            private MeshRenderer _fillRingMr;
            private Transform _octaSealTr;
            private MeshRenderer _octaSealMr;
            private Transform _darkDiscTr;
            private MeshRenderer _darkDiscMr;

            private float _elapsed;
            private float _duration;
            private float _radius;
            private Color _warnCol;

            public void BuildHierarchy()
            {
                _mpb = new MaterialPropertyBlock();
                _darkDiscTr = CreateChildMesh("TelegraphBaseDisc", transform, FlatRadialDiscMesh, SharedDarkContrastAlphaMat,
                    Vector3.zero, Quaternion.identity, Vector3.one, out _darkDiscMr);
                _outerRingTr = CreateChildMesh("TelegraphOuterBorder", transform, BeveledRingMesh, SharedWispyAddMat,
                    Vector3.up * 0.03f, Quaternion.identity, Vector3.one, out _outerRingMr);
                _fillRingTr = CreateChildMesh("TelegraphChargeRing", transform, BeveledRingMesh, SharedCrispAddMat,
                    Vector3.up * 0.05f, Quaternion.identity, Vector3.one * 0.1f, out _fillRingMr);
                _octaSealTr = CreateChildMesh("TelegraphOctagram", transform, OctagramSealMesh, SharedCrispAddMat,
                    Vector3.up * 0.04f, Quaternion.identity, Vector3.one, out _octaSealMr);
            }

            public void Configure(float radius, float duration, Color warningColor)
            {
                _radius = radius;
                _duration = Mathf.Max(0.08f, duration);
                _elapsed = 0f;
                _warnCol = warningColor;

                _darkDiscTr.localScale = new Vector3(radius, 1f, radius);
                _outerRingTr.localScale = new Vector3(radius, 0.32f, radius);
                _octaSealTr.localScale = Vector3.one * (radius * 0.86f);
                Tick(0.0001f);
            }

            public bool Tick(float dt)
            {
                _elapsed += dt;
                float u = Mathf.Clamp01(_elapsed / _duration);
                float pulse = 0.82f + 0.18f * Mathf.Sin(_elapsed * 22f);

                float fillR = Mathf.Lerp(_radius * 0.08f, _radius * 0.98f, u);
                _fillRingTr.localScale = new Vector3(fillR, 0.28f, fillR);
                _octaSealTr.Rotate(0f, 85f * dt, 0f, Space.Self);

                ApplyUnlitBlock(_darkDiscMr, _mpb, new Color(0.05f, 0.02f, 0.03f, 0.42f));
                ApplyUnlitBlock(_outerRingMr, _mpb, ClampControlledHdr(_warnCol, 1.25f * pulse, 0.90f, 1.50f));
                ApplyUnlitBlock(_fillRingMr, _mpb, ClampControlledHdr(_warnCol, 1.38f, Mathf.Lerp(0.35f, 0.92f, u), 1.58f));
                ApplyUnlitBlock(_octaSealMr, _mpb, ClampControlledHdr(_warnCol, 1.15f, 0.58f * pulse, 1.45f));

                return _elapsed < _duration;
            }

            public void OnSpawned() => _elapsed = 0f;
            public void OnDespawned() { }
        }

        /// <summary>
        /// Vệt chém kiếm khí / quyền kình 3 lớp kèm tia lửa bay theo quán tính (Zero-GC, Pooled).
        /// </summary>
        internal sealed class PooledSlashWaveRig : MonoBehaviour, IPoolable
        {
            private const int SlashSparkCount = 6;
            private MaterialPropertyBlock _mpb;
            private Transform _shadowArcTr;
            private MeshRenderer _shadowArcMr;
            private Transform _outerArcTr;
            private MeshRenderer _outerArcMr;
            private Transform _coreArcTr;
            private MeshRenderer _coreArcMr;
            private readonly Transform[] _sparksTr = new Transform[SlashSparkCount];
            private readonly MeshRenderer[] _sparksMr = new MeshRenderer[SlashSparkCount];
            private readonly Vector3[] _sparkVels = new Vector3[SlashSparkCount];

            private float _elapsed;
            private float _duration;
            private float _scale;
            private Color _coreCol;
            private Color _outerCol;

            public void BuildHierarchy()
            {
                _mpb = new MaterialPropertyBlock();
                _shadowArcTr = CreateChildMesh("SlashShadowArc", transform, CrescentSlashMesh, SharedDarkContrastAlphaMat,
                    new Vector3(0f, -0.02f, -0.04f), Quaternion.identity, Vector3.one, out _shadowArcMr);
                _outerArcTr = CreateChildMesh("SlashOuterArc", transform, CrescentSlashMesh, SharedWispyAddMat,
                    Vector3.zero, Quaternion.identity, Vector3.one, out _outerArcMr);
                _coreArcTr = CreateChildMesh("SlashCoreArc", transform, CrescentSlashMesh, SharedCrispAddMat,
                    new Vector3(0f, 0.02f, 0.05f), Quaternion.identity, Vector3.one, out _coreArcMr);

                for (int i = 0; i < SlashSparkCount; i++)
                {
                    _sparksTr[i] = CreateChildMesh($"SlashSpark_{i}", transform, TaperedShardMesh, SharedCrispAddMat,
                        Vector3.zero, Quaternion.identity, new Vector3(0.09f, 0.09f, 0.45f), out _sparksMr[i]);
                }
            }

            public void Configure(HeroClass heroClass, float scale)
            {
                _elapsed = 0f;
                _duration = 0.26f;
                _scale = scale;

                bool redBlade = RedLootInventory.HasEquippedRedWeapon(heroClass);
                if (heroClass == HeroClass.KiemThanh)
                {
                    _coreCol = redBlade ? new Color(1.0f, 0.88f, 0.42f) : new Color(0.90f, 0.98f, 1.0f);
                    _outerCol = redBlade ? new Color(0.98f, 0.16f, 0.08f) : new Color(0.24f, 0.84f, 1.0f);
                }
                else if (heroClass == HeroClass.LongToc)
                {
                    _coreCol = new Color(1.0f, 0.92f, 0.48f);
                    _outerCol = new Color(1.0f, 0.34f, 0.06f);
                }
                else
                {
                    _coreCol = new Color(1.0f, 0.86f, 0.36f);
                    _outerCol = new Color(0.96f, 0.18f, 0.12f);
                }

                for (int i = 0; i < SlashSparkCount; i++)
                {
                    float ang = Mathf.Lerp(-62f, 62f, i / (float)(SlashSparkCount - 1)) * Mathf.Deg2Rad;
                    Vector3 localDir = new Vector3(Mathf.Sin(ang), NextRange(-0.18f, 0.28f), Mathf.Cos(ang)).normalized;
                    _sparksTr[i].localPosition = localDir * (1.15f * scale);
                    _sparksTr[i].localRotation = Quaternion.LookRotation(localDir);
                    _sparkVels[i] = localDir * (NextRange(5.5f, 10.5f) * scale);
                }
                Tick(0.0001f);
            }

            public bool Tick(float dt)
            {
                _elapsed += dt;
                float u = Mathf.Clamp01(_elapsed / _duration);
                float ease = 1f - (1f - u) * (1f - u);
                float fade = 1f - u * u;

                transform.position += transform.forward * (4.2f * _scale * dt);
                float s = Mathf.Lerp(1.35f, 2.65f, ease) * _scale;

                _shadowArcTr.localScale = new Vector3(s * 1.06f, Mathf.Lerp(1.1f, 0.45f, u), s * 1.06f);
                _outerArcTr.localScale = new Vector3(s, Mathf.Lerp(1.05f, 0.40f, u), s);
                _coreArcTr.localScale = new Vector3(s * 0.84f, Mathf.Lerp(0.85f, 0.30f, u), s * 0.84f);

                ApplyUnlitBlock(_shadowArcMr, _mpb, new Color(0.05f, 0.02f, 0.04f, 0.62f * fade));
                ApplyUnlitBlock(_outerArcMr, _mpb, ClampControlledHdr(_outerCol, 1.32f, 0.92f * fade, 1.55f));
                ApplyUnlitBlock(_coreArcMr, _mpb, ClampControlledHdr(_coreCol, 1.45f, 0.96f * fade, 1.62f));

                for (int i = 0; i < SlashSparkCount; i++)
                {
                    _sparkVels[i].y -= 14f * dt;
                    _sparksTr[i].localPosition += _sparkVels[i] * dt;
                    _sparksTr[i].localScale = new Vector3(0.08f * (1f - u), 0.08f * (1f - u), Mathf.Lerp(0.52f, 0.10f, u) * _scale);
                    ApplyUnlitBlock(_sparksMr[i], _mpb, ClampControlledHdr((i & 1) == 0 ? _coreCol : _outerCol, 1.35f, fade, 1.58f));
                }

                return _elapsed < _duration;
            }

            public void OnSpawned() => _elapsed = 0f;
            public void OnDespawned() { }
        }

        #endregion

        #region Shared Procedural Textures, PBR Materials & Non-Plastic Geometry Builders

        internal static void EnsureSharedAssets()
        {
            if (_wispyEnergyTex == null) _wispyEnergyTex = BuildWispyEnergyTexture(128, 128);
            if (_softSmokeTex == null) _softSmokeTex = BuildSoftSmokeTexture(96, 96);

            if (FacetedCoreMesh == null) FacetedCoreMesh = FinalizeMesh(BuildFacetedCoreMesh());
            if (CraggySmokeMesh == null) CraggySmokeMesh = FinalizeMesh(BuildCraggyDisplacedSphereMesh("MLV_CraggySmoke", 14, 10, 0.82f, 0.34f, 2.3f, 7.1f));
            if (CraggyMeteorMesh == null) CraggyMeteorMesh = FinalizeMesh(BuildCraggyDisplacedSphereMesh("MLV_CraggyMeteor", 16, 12, 0.76f, 0.44f, 2.8f, 3.7f));
            if (BeveledRingMesh == null) BeveledRingMesh = FinalizeMesh(BuildBeveledShockRingMesh(40, 0.62f, 0.82f, 1.0f, 0.075f));
            if (CrescentSlashMesh == null) CrescentSlashMesh = FinalizeMesh(BuildCrescentSlashMesh(22, 148f, 0.48f, 0.095f));
            if (TaperedShardMesh == null) TaperedShardMesh = FinalizeMesh(BuildTaperedShardMesh());
            if (JaggedSpikeMesh == null) JaggedSpikeMesh = FinalizeMesh(BuildJaggedSpikeMesh(6));
            if (DiamondBladeMesh == null) DiamondBladeMesh = FinalizeMesh(BuildDiamondBladeMesh());
            if (ZigZagBoltMesh == null) ZigZagBoltMesh = FinalizeMesh(BuildZigZagBoltMesh(10, 0.30f, 0.13f));
            if (StarFlareMesh == null) StarFlareMesh = FinalizeMesh(BuildStarFlareMesh());
            if (OctagramSealMesh == null) OctagramSealMesh = FinalizeMesh(BuildOctagramSealMesh(1.0f, 0.44f, 0.045f));
            if (HelixRibbonMesh == null) HelixRibbonMesh = FinalizeMesh(BuildHelixRibbonMesh(1.0f, 1.0f, 2.25f, 0.16f, 48));
            if (FlatRadialDiscMesh == null) FlatRadialDiscMesh = FinalizeMesh(BuildFlatRadialDiscMesh(32));
            if (BeveledPrismMesh == null) BeveledPrismMesh = FinalizeMesh(BuildBeveledPrismMesh(0.12f));
            if (TaperedLimbMesh == null) TaperedLimbMesh = FinalizeMesh(BuildTaperedLimbMesh(10, 0.82f));

            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (SharedWispyAddMat == null)
                SharedWispyAddMat = CreateSharedUnlitMat("MLV_SharedWispyAdd", unlitShader, additive: true, _wispyEnergyTex, 3115);
            if (SharedCrispAddMat == null)
                SharedCrispAddMat = CreateSharedUnlitMat("MLV_SharedCrispAdd", unlitShader, additive: true, null, 3125);
            if (SharedDarkContrastAlphaMat == null)
                SharedDarkContrastAlphaMat = CreateSharedUnlitMat("MLV_SharedDarkContrast", unlitShader, additive: false, _softSmokeTex, 3045);
            if (SharedSoftSmokeAlphaMat == null)
                SharedSoftSmokeAlphaMat = CreateSharedUnlitMat("MLV_SharedSoftSmoke", unlitShader, additive: false, _softSmokeTex, 3065);

            if (SharedPbrRoughStoneMat == null)
                SharedPbrRoughStoneMat = CreateSharedPbrVfxMat("MLV_SharedRoughStonePbr", PbrSurfaceKind.RoughStone, 0.12f, 0.18f, 2.2f);
            if (SharedPbrForgedMetalMat == null)
                SharedPbrForgedMetalMat = CreateSharedPbrVfxMat("MLV_SharedForgedMetalPbr", PbrSurfaceKind.ForgedMetal, 0.84f, 0.58f, 1.8f);
            if (SharedPbrDragonScaleMat == null)
                SharedPbrDragonScaleMat = CreateSharedPbrVfxMat("MLV_SharedDragonScalePbr", PbrSurfaceKind.DragonScale, 0.46f, 0.44f, 2.0f);
            if (SharedPbrWovenClothMat == null)
                SharedPbrWovenClothMat = CreateSharedPbrVfxMat("MLV_SharedWovenClothPbr", PbrSurfaceKind.WovenCloth, 0.05f, 0.14f, 2.0f);
        }

        private static Material CreateSharedUnlitMat(string name, Shader shader, bool additive, Texture2D tex, int renderQueue)
        {
            var mat = new Material(shader) { name = name };
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f);
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", (int)CullMode.Off);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = renderQueue;
            if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, Color.white);
            if (mat.HasProperty(ColorId)) mat.SetColor(ColorId, Color.white);
            if (tex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                mat.mainTexture = tex;
            }
            return mat;
        }

        private static Material CreateSharedPbrVfxMat(string name, PbrSurfaceKind kind, float metallic, float smoothness, float tiling)
        {
            Material mat = PooledVfxHelper.CreateSharedVfxMaterial(
                name,
                Color.white,
                new Color(0.08f, 0.08f, 0.08f, 1f),
                metallic,
                smoothness);
            ProceduralPbrTextures.ApplySmartPbr(mat, kind, metallic, smoothness, hasStrongEmission: false, bumpScale: 0.82f, tiling: tiling);
            if (mat.HasProperty(EmissionColorId))
                mat.EnableKeyword("_EMISSION");
            return mat;
        }

        private static Texture2D BuildWispyEnergyTexture(int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "MLV_WispyEnergyTex",
                filterMode = FilterMode.Bilinear,
                wrapModeU = TextureWrapMode.Repeat,
                wrapModeV = TextureWrapMode.Clamp
            };

            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = y / (float)(height - 1);
                float edgeEnv = Mathf.Sin(Mathf.Clamp01(v) * Mathf.PI);
                edgeEnv = Mathf.Pow(Mathf.Max(0f, edgeEnv), 1.35f);
                float spine = Mathf.Exp(-Mathf.Pow((v - 0.52f) * 4.4f, 2f));

                for (int x = 0; x < width; x++)
                {
                    float u = x / (float)width;
                    float ang = u * Mathf.PI * 2f;
                    float wisp1 = 0.5f + 0.5f * Mathf.Sin(ang * 6f + v * 5.2f);
                    float wisp2 = 0.5f + 0.5f * Mathf.Cos(ang * 13f - v * 8.4f);
                    float streak = Mathf.Lerp(0.68f, 1.0f, wisp1 * 0.62f + wisp2 * 0.38f);

                    float lum = Mathf.Clamp01(edgeEnv * streak * 0.82f + spine * 0.42f);
                    float alpha = Mathf.Clamp01(edgeEnv * streak);
                    byte cByte = (byte)Mathf.RoundToInt(lum * 255f);
                    byte aByte = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * width + x] = new Color32(cByte, cByte, cByte, aByte);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D BuildSoftSmokeTexture(int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "MLV_SoftSmokeTex",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float ny = (y / (float)(height - 1)) * 2f - 1f;
                for (int x = 0; x < width; x++)
                {
                    float nx = (x / (float)(width - 1)) * 2f - 1f;
                    float rSq = Mathf.Clamp01(nx * nx + ny * ny);
                    float radial = Mathf.Pow(1f - rSq, 1.55f);
                    float n1 = Mathf.PerlinNoise(nx * 2.4f + 4.1f, ny * 2.4f + 8.3f);
                    float n2 = Mathf.PerlinNoise(nx * 5.2f + 12.7f, ny * 5.2f + 2.9f);
                    float billow = Mathf.Clamp01(0.58f + n1 * 0.34f + n2 * 0.22f);
                    float shade = Mathf.Clamp01(0.74f + (n1 - 0.5f) * 0.32f);
                    byte rgb = (byte)Mathf.RoundToInt(shade * 255f);
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(radial * billow) * 255f);
                    pixels[y * width + x] = new Color32(rgb, rgb, rgb, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        internal static Mesh FinalizeMesh(Mesh mesh)
        {
            if (mesh == null) return null;
            Vector3[] verts = mesh.vertices;
            int n = verts.Length;
            for (int i = 0; i < n; i++)
            {
                Vector3 v = verts[i];
                if (float.IsNaN(v.x) || float.IsInfinity(v.x) ||
                    float.IsNaN(v.y) || float.IsInfinity(v.y) ||
                    float.IsNaN(v.z) || float.IsInfinity(v.z))
                {
                    verts[i] = Vector3.zero;
                }
            }
            mesh.vertices = verts;

            Vector2[] uvs = mesh.uv;
            if (uvs == null || uvs.Length != n)
            {
                uvs = new Vector2[n];
                for (int i = 0; i < n; i++)
                {
                    Vector3 v = verts[i];
                    uvs[i] = new Vector2(Mathf.Clamp01(v.x * 0.5f + 0.5f), Mathf.Clamp01(v.y * 0.5f + 0.5f));
                }
                mesh.uv = uvs;
            }

            mesh.RecalculateNormals();
            Vector3[] norms = mesh.normals;
            for (int i = 0; i < n; i++)
            {
                Vector3 nm = norms[i];
                norms[i] = (float.IsNaN(nm.x) || float.IsNaN(nm.y) || float.IsNaN(nm.z) || nm.sqrMagnitude < 0.0001f)
                    ? Vector3.up
                    : nm.normalized;
            }
            mesh.normals = norms;

            mesh.RecalculateTangents();
            Vector4[] tangs = mesh.tangents;
            if (tangs == null || tangs.Length != n) tangs = new Vector4[n];
            for (int i = 0; i < n; i++)
            {
                Vector4 tg = tangs[i];
                float lSq = tg.x * tg.x + tg.y * tg.y + tg.z * tg.z;
                if (float.IsNaN(lSq) || float.IsInfinity(lSq) || lSq < 0.0001f)
                {
                    Vector3 nm = norms[i];
                    Vector3 axis = Mathf.Abs(nm.y) < 0.9f ? Vector3.up : Vector3.right;
                    Vector3 ortho = Vector3.Cross(axis, nm).normalized;
                    tangs[i] = new Vector4(ortho.x, ortho.y, ortho.z, 1f);
                }
            }
            mesh.tangents = tangs;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildFacetedCoreMesh()
        {
            // Khối tinh thể 24 mặt vát sắc cạnh (thay thế hoàn toàn khối cầu trơn kiểu nhựa!)
            const int ringSegs = 8;
            var verts = new List<Vector3>(26);
            var uvs = new List<Vector2>(26);
            var tris = new List<int>(96);

            verts.Add(new Vector3(0f, 1.08f, 0f)); uvs.Add(new Vector2(0.5f, 0.5f));
            verts.Add(new Vector3(0f, -1.08f, 0f)); uvs.Add(new Vector2(0.5f, 0.5f));

            float[] ringY = { 0.42f, -0.42f };
            for (int r = 0; r < 2; r++)
            {
                float yawOff = r * (Mathf.PI / ringSegs);
                for (int i = 0; i < ringSegs; i++)
                {
                    float a = i * (Mathf.PI * 2f / ringSegs) + yawOff;
                    float rad = ((i & 1) == 0) ? 0.96f : 0.78f;
                    verts.Add(new Vector3(Mathf.Cos(a) * rad, ringY[r], Mathf.Sin(a) * rad));
                    uvs.Add(new Vector2(i / (float)ringSegs, r == 0 ? 0.35f : 0.65f));
                }
            }

            int upperStart = 2;
            int lowerStart = 2 + ringSegs;
            for (int i = 0; i < ringSegs; i++)
            {
                int next = (i + 1) % ringSegs;
                // Chóp trên
                tris.Add(0); tris.Add(upperStart + next); tris.Add(upperStart + i);
                // Đai giữa vát kim cương
                tris.Add(upperStart + i); tris.Add(upperStart + next); tris.Add(lowerStart + i);
                tris.Add(upperStart + next); tris.Add(lowerStart + next); tris.Add(lowerStart + i);
                // Chóp dưới
                tris.Add(1); tris.Add(lowerStart + i); tris.Add(lowerStart + next);
            }

            var mesh = new Mesh { name = "MLV_FacetedCore" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            return mesh;
        }

        private static Mesh BuildCraggyDisplacedSphereMesh(string name, int lonSegments, int latSegments, float baseR, float amp, float freq, float seed)
        {
            var mesh = new Mesh { name = name };
            var verts = new List<Vector3>((lonSegments + 1) * (latSegments + 1));
            var uvs = new List<Vector2>((lonSegments + 1) * (latSegments + 1));
            var tris = new List<int>(lonSegments * latSegments * 6);

            for (int y = 0; y <= latSegments; y++)
            {
                float v = y / (float)latSegments;
                float phi = v * Mathf.PI;
                for (int x = 0; x <= lonSegments; x++)
                {
                    float u = x / (float)lonSegments;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
                    float n1 = Mathf.PerlinNoise(dir.x * freq + seed, dir.z * freq + dir.y * (freq * 0.85f) + seed * 1.7f);
                    float n2 = Mathf.PerlinNoise(dir.y * (freq * 2.1f) + seed * 2.3f, dir.x * (freq * 2.1f) - dir.z * freq);
                    float r = baseR + (n1 * 0.72f + n2 * 0.28f) * amp;
                    verts.Add(dir * r);
                    // Radial UV để kết hợp hoàn hảo với _softSmokeTex
                    uvs.Add(new Vector2(0.5f + dir.x * 0.36f, 0.5f + dir.z * 0.36f));
                }
            }

            int stride = lonSegments + 1;
            for (int y = 0; y < latSegments; y++)
            {
                for (int x = 0; x < lonSegments; x++)
                {
                    int i0 = y * stride + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            return mesh;
        }

        private static Mesh BuildBeveledShockRingMesh(int segs, float innerR, float ridgeR, float outerR, float halfHeight)
        {
            var mesh = new Mesh { name = "MLV_BeveledShockRing" };
            var verts = new Vector3[(segs + 1) * 4];
            var uvs = new Vector2[verts.Length];
            var tris = new int[segs * 24];

            for (int i = 0; i <= segs; i++)
            {
                float u = i / (float)segs;
                float ang = (i == segs) ? 0f : u * Mathf.PI * 2f;
                Vector3 rad = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));

                int vi = i * 4;
                verts[vi + 0] = rad * outerR;
                verts[vi + 1] = rad * ridgeR + Vector3.up * halfHeight;
                verts[vi + 2] = rad * innerR;
                verts[vi + 3] = rad * ridgeR - Vector3.up * halfHeight;

                uvs[vi + 0] = new Vector2(u, 1.0f);
                uvs[vi + 1] = new Vector2(u, 0.52f);
                uvs[vi + 2] = new Vector2(u, 0.0f);
                uvs[vi + 3] = new Vector2(u, 0.48f);
            }

            int ti = 0;
            for (int i = 0; i < segs; i++)
            {
                int a = i * 4;
                int b = (i + 1) * 4;
                for (int k = 0; k < 4; k++)
                {
                    int kn = (k + 1) & 3;
                    tris[ti++] = a + k; tris[ti++] = b + k; tris[ti++] = b + kn;
                    tris[ti++] = a + k; tris[ti++] = b + kn; tris[ti++] = a + kn;
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            return mesh;
        }

        private static Mesh BuildCrescentSlashMesh(int segs, float arcDegrees, float maxBladeWidth, float maxHalfThick)
        {
            var mesh = new Mesh { name = "MLV_CrescentSlash" };
            float halfRad = (arcDegrees * 0.5f) * Mathf.Deg2Rad;
            var verts = new Vector3[(segs + 1) * 4];
            var uvs = new Vector2[verts.Length];
            var tris = new int[segs * 24];

            for (int i = 0; i <= segs; i++)
            {
                float u = i / (float)segs;
                float theta = Mathf.Lerp(-halfRad, halfRad, u);
                float env = (i == 0 || i == segs) ? 0f : Mathf.Pow(Mathf.Clamp01(Mathf.Sin(u * Mathf.PI)), 0.68f);

                Vector3 rad = new Vector3(Mathf.Sin(theta), 0f, Mathf.Cos(theta));
                float w = maxBladeWidth * env;
                float hy = maxHalfThick * env;

                int vi = i * 4;
                verts[vi + 0] = rad * 1.0f;
                verts[vi + 1] = rad * (1.0f - w * 0.34f) + Vector3.up * hy;
                verts[vi + 2] = rad * (1.0f - w);
                verts[vi + 3] = rad * (1.0f - w * 0.34f) - Vector3.up * hy;

                float edgeFade = Mathf.Sin(u * Mathf.PI);
                uvs[vi + 0] = new Vector2(u, 0.92f);
                uvs[vi + 1] = new Vector2(u, Mathf.Lerp(0.05f, 0.52f, edgeFade));
                uvs[vi + 2] = new Vector2(u, 0.04f);
                uvs[vi + 3] = new Vector2(u, Mathf.Lerp(0.05f, 0.48f, edgeFade));
            }

            int ti = 0;
            for (int i = 0; i < segs; i++)
            {
                int a = i * 4;
                int b = (i + 1) * 4;
                for (int k = 0; k < 4; k++)
                {
                    int kn = (k + 1) & 3;
                    tris[ti++] = a + k; tris[ti++] = b + k; tris[ti++] = b + kn;
                    tris[ti++] = a + k; tris[ti++] = b + kn; tris[ti++] = a + kn;
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            return mesh;
        }

        private static Mesh BuildTaperedShardMesh()
        {
            var mesh = new Mesh { name = "MLV_TaperedShard" };
            var verts = new Vector3[]
            {
                new Vector3(0f, 0f, 0.68f),     // Mũi nhọn trước
                new Vector3(-0.46f, 0f, 0.14f),
                new Vector3(0.46f, 0f, 0.14f),
                new Vector3(0f, 0.46f, 0.14f),
                new Vector3(0f, -0.46f, 0.14f),
                new Vector3(0f, 0f, -0.52f)     // Đuôi vuốt thon
            };
            var tris = new int[]
            {
                0, 1, 3,  0, 3, 2,  0, 2, 4,  0, 4, 1,
                5, 3, 1,  5, 2, 3,  5, 4, 2,  5, 1, 4
            };
            mesh.vertices = verts;
            mesh.triangles = tris;
            return mesh;
        }

        private static Mesh BuildJaggedSpikeMesh(int sides)
        {
            // Gai đá nham thạch / xương vát cạnh bất đối xứng đâm từ y=0 lên y=1
            var mesh = new Mesh { name = "MLV_JaggedSpike" };
            var verts = new List<Vector3>(sides * 2 + 2);
            var uvs = new List<Vector2>(sides * 2 + 2);
            var tris = new List<int>(sides * 12);

            for (int i = 0; i < sides; i++)
            {
                float a = i * (Mathf.PI * 2f / sides);
                float rBase = ((i & 1) == 0) ? 0.52f : 0.38f;
                verts.Add(new Vector3(Mathf.Cos(a) * rBase, 0f, Mathf.Sin(a) * rBase));
                uvs.Add(new Vector2(i / (float)sides, 0f));
            }
            for (int i = 0; i < sides; i++)
            {
                float a = i * (Mathf.PI * 2f / sides) + 0.22f;
                float rMid = ((i & 1) == 0) ? 0.30f : 0.22f;
                verts.Add(new Vector3(Mathf.Cos(a) * rMid + 0.04f, 0.56f, Mathf.Sin(a) * rMid));
                uvs.Add(new Vector2(i / (float)sides, 0.56f));
            }
            int apexIdx = verts.Count;
            verts.Add(new Vector3(0.05f, 1.0f, 0.02f));
            uvs.Add(new Vector2(0.5f, 1f));

            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                int b0 = i, b1 = next;
                int m0 = sides + i, m1 = sides + next;
                tris.Add(b0); tris.Add(m0); tris.Add(b1);
                tris.Add(b1); tris.Add(m0); tris.Add(m1);
                tris.Add(m0); tris.Add(apexIdx); tris.Add(m1);
            }

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            return mesh;
        }

        private static Mesh BuildDiamondBladeMesh()
        {
            var mesh = new Mesh { name = "MLV_DiamondBlade" };
            var verts = new Vector3[]
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(-0.5f, 0.22f, 0f),
                new Vector3(0.5f, 0.22f, 0f),
                new Vector3(0f, 0.22f, 0.5f),
                new Vector3(0f, 0.22f, -0.5f),
                new Vector3(-0.42f, 1.0f, 0f),
                new Vector3(0.42f, 1.0f, 0f),
                new Vector3(0f, 1.0f, 0.45f),
                new Vector3(0f, 1.0f, -0.45f)
            };
            var uvs = new Vector2[]
            {
                new Vector2(0.5f, 0.95f),
                new Vector2(0.15f, 0.52f), new Vector2(0.85f, 0.52f), new Vector2(0.5f, 0.52f), new Vector2(0.5f, 0.52f),
                new Vector2(0.18f, 0.18f), new Vector2(0.82f, 0.18f), new Vector2(0.5f, 0.48f), new Vector2(0.5f, 0.48f)
            };
            var tris = new int[]
            {
                0, 3, 1,  0, 2, 3,  0, 4, 2,  0, 1, 4,
                1, 3, 7,  1, 7, 5,
                3, 2, 6,  3, 6, 7,
                2, 4, 8,  2, 8, 6,
                4, 1, 5,  4, 5, 8,
                5, 7, 6,  5, 6, 8
            };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            return mesh;
        }

        private static Mesh BuildZigZagBoltMesh(int segments, float jitter, float width)
        {
            var mesh = new Mesh { name = "MLV_ZigZagBolt" };
            var verts = new Vector3[(segments + 1) * 4];
            var tris = new int[segments * 12];
            var rng = new System.Random(7331);

            for (int i = 0; i <= segments; i++)
            {
                float u = i / (float)segments;
                float jx = (i == 0 || i == segments) ? 0f : ((float)rng.NextDouble() * 2f - 1f) * jitter;
                float jz = (i == 0 || i == segments) ? 0f : ((float)rng.NextDouble() * 2f - 1f) * jitter;
                float w = width * Mathf.Lerp(1.15f, 0.35f, u);
                Vector3 c = new Vector3(jx, u, jz);
                verts[i * 4 + 0] = c + new Vector3(-w, 0f, 0f);
                verts[i * 4 + 1] = c + new Vector3(w, 0f, 0f);
                verts[i * 4 + 2] = c + new Vector3(0f, 0f, -w);
                verts[i * 4 + 3] = c + new Vector3(0f, 0f, w);

                if (i < segments)
                {
                    int b = i * 4;
                    int ti = i * 12;
                    tris[ti + 0] = b + 0; tris[ti + 1] = b + 4; tris[ti + 2] = b + 1;
                    tris[ti + 3] = b + 1; tris[ti + 4] = b + 4; tris[ti + 5] = b + 5;
                    tris[ti + 6] = b + 2; tris[ti + 7] = b + 6; tris[ti + 8] = b + 3;
                    tris[ti + 9] = b + 3; tris[ti + 10] = b + 6; tris[ti + 11] = b + 7;
                }
            }
            mesh.vertices = verts;
            mesh.triangles = tris;
            return mesh;
        }

        private static Mesh BuildStarFlareMesh()
        {
            // Sao chớp 3 trục giao nhau gồm các tia kim nhọn (thay thế khối cầu flash lóa)
            var verts = new List<Vector3>(18);
            var tris = new List<int>(72);

            void AddAxisSpike(Vector3 axis, Vector3 perpA, Vector3 perpB, float halfLen, float waist)
            {
                int baseIdx = verts.Count;
                verts.Add(axis * halfLen);
                verts.Add(perpA * waist);
                verts.Add(-perpA * waist);
                verts.Add(perpB * waist);
                verts.Add(-perpB * waist);
                verts.Add(-axis * halfLen);

                int[] localTris =
                {
                    0, 1, 3,  0, 3, 2,  0, 2, 4,  0, 4, 1,
                    5, 3, 1,  5, 2, 3,  5, 4, 2,  5, 1, 4
                };
                for (int i = 0; i < localTris.Length; i++)
                    tris.Add(baseIdx + localTris[i]);
            }

            AddAxisSpike(Vector3.right, Vector3.up, Vector3.forward, 1.0f, 0.14f);
            AddAxisSpike(Vector3.forward, Vector3.up, Vector3.right, 1.0f, 0.14f);
            AddAxisSpike(Vector3.up, Vector3.right, Vector3.forward, 0.85f, 0.12f);
            AddAxisSpike(new Vector3(0.707f, 0f, 0.707f), Vector3.up, new Vector3(-0.707f, 0f, 0.707f), 0.72f, 0.09f);
            AddAxisSpike(new Vector3(-0.707f, 0f, 0.707f), Vector3.up, new Vector3(0.707f, 0f, 0.707f), 0.72f, 0.09f);

            var mesh = new Mesh { name = "MLV_StarFlare" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            return mesh;
        }

        private static Mesh BuildOctagramSealMesh(float outerR, float innerR, float halfThick)
        {
            var mesh = new Mesh { name = "MLV_OctagramSeal" };
            var verts = new List<Vector3>(64);
            var tris = new List<int>(96);

            void AddQuadLine(Vector3 a, Vector3 b)
            {
                Vector3 dir = (b - a).normalized;
                Vector3 perp = new Vector3(-dir.z, 0f, dir.x) * halfThick;
                int idx = verts.Count;
                verts.Add(a - perp); verts.Add(a + perp);
                verts.Add(b + perp); verts.Add(b - perp);
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }

            for (int sq = 0; sq < 2; sq++)
            {
                float rot = sq * Mathf.PI * 0.25f;
                Vector3[] corners = new Vector3[4];
                for (int i = 0; i < 4; i++)
                {
                    float a = rot + i * Mathf.PI * 0.5f;
                    corners[i] = new Vector3(Mathf.Cos(a) * outerR, 0f, Mathf.Sin(a) * outerR);
                }
                for (int i = 0; i < 4; i++)
                    AddQuadLine(corners[i], corners[(i + 1) % 4]);
            }

            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f;
                AddQuadLine(
                    new Vector3(Mathf.Cos(a) * innerR, 0f, Mathf.Sin(a) * innerR),
                    new Vector3(Mathf.Cos(a) * outerR, 0f, Mathf.Sin(a) * outerR));
            }

            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            return mesh;
        }

        private static Mesh BuildHelixRibbonMesh(float radius, float height, float turns, float ribbonWidth, int steps)
        {
            var mesh = new Mesh { name = "MLV_HelixRibbon" };
            var verts = new Vector3[(steps + 1) * 2];
            var uvs = new Vector2[verts.Length];
            var tris = new int[steps * 6];
            for (int i = 0; i <= steps; i++)
            {
                float u = i / (float)steps;
                float ang = u * turns * Mathf.PI * 2f;
                float r = radius * Mathf.Lerp(1.0f, 0.52f, u);
                float w = ribbonWidth * Mathf.Sin(u * Mathf.PI);
                Vector3 p = new Vector3(Mathf.Cos(ang) * r, u * height, Mathf.Sin(ang) * r);
                verts[i * 2] = p + Vector3.up * w;
                verts[i * 2 + 1] = p - Vector3.up * w;
                uvs[i * 2] = new Vector2(u * 2f, 0.15f);
                uvs[i * 2 + 1] = new Vector2(u * 2f, 0.85f);
                if (i < steps)
                {
                    int b = i * 2;
                    int ti = i * 6;
                    tris[ti] = b; tris[ti + 1] = b + 2; tris[ti + 2] = b + 1;
                    tris[ti + 3] = b + 1; tris[ti + 4] = b + 2; tris[ti + 5] = b + 3;
                }
            }
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            return mesh;
        }

        private static Mesh BuildFlatRadialDiscMesh(int segs)
        {
            var mesh = new Mesh { name = "MLV_FlatRadialDisc" };
            var verts = new Vector3[segs + 1];
            var uvs = new Vector2[segs + 1];
            var tris = new int[segs * 3];

            verts[0] = Vector3.zero;
            uvs[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < segs; i++)
            {
                float a = i * (Mathf.PI * 2f / segs);
                float cx = Mathf.Cos(a);
                float cz = Mathf.Sin(a);
                verts[i + 1] = new Vector3(cx, 0f, cz);
                uvs[i + 1] = new Vector2(0.5f + cx * 0.49f, 0.5f + cz * 0.49f);

                int next = (i + 1) % segs;
                tris[i * 3 + 0] = 0;
                tris[i * 3 + 1] = next + 1;
                tris[i * 3 + 2] = i + 1;
            }
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            return mesh;
        }

        private static Mesh BuildBeveledPrismMesh(float bevel)
        {
            // Khối giáp/đá vát cạnh 8 góc (thay thế hoàn toàn PrimitiveType.Cube nhựa sắc gắt)
            float o = 0.5f;
            float b = o - bevel;
            var verts = new List<Vector3>(24);
            var tris = new List<int>(108);

            // Dựng 3 dải tiết diện vát cạnh từ y=-0.5 -> y=+0.5
            float[] ys = { -o, -b, b, o };
            float[] xzScale = { b, o, o, b };
            for (int r = 0; r < 4; r++)
            {
                float s = xzScale[r];
                float c = s * 0.86f;
                float y = ys[r];
                verts.Add(new Vector3(-c, y, -s));
                verts.Add(new Vector3(c, y, -s));
                verts.Add(new Vector3(s, y, -c));
                verts.Add(new Vector3(s, y, c));
                verts.Add(new Vector3(c, y, s));
                verts.Add(new Vector3(-c, y, s));
                verts.Add(new Vector3(-s, y, c));
                verts.Add(new Vector3(-s, y, -c));
            }

            for (int r = 0; r < 3; r++)
            {
                int rowA = r * 8;
                int rowB = (r + 1) * 8;
                for (int i = 0; i < 8; i++)
                {
                    int n = (i + 1) % 8;
                    tris.Add(rowA + i); tris.Add(rowB + i); tris.Add(rowB + n);
                    tris.Add(rowA + i); tris.Add(rowB + n); tris.Add(rowA + n);
                }
            }

            // Nắp đáy & nắp đỉnh
            int topStart = 24;
            for (int i = 1; i < 7; i++)
            {
                tris.Add(0); tris.Add(i); tris.Add(i + 1);
                tris.Add(topStart); tris.Add(topStart + i + 1); tris.Add(topStart + i);
            }

            var mesh = new Mesh { name = "MLV_BeveledPrism" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            return mesh;
        }

        private static Mesh BuildTaperedLimbMesh(int segs, float topTaper)
        {
            // Khối chi cơ bắp/cột vát đa diện thuôn từ y=-1 tới y=+1 (thay thế Capsule/Cylinder trơn)
            var mesh = new Mesh { name = "MLV_TaperedLimb" };
            float[] yRings = { -1.0f, -0.78f, 0.0f, 0.78f, 1.0f };
            float[] rRings = { 0.42f, 0.96f, 1.04f, 0.92f * topTaper, 0.40f * topTaper };

            var verts = new List<Vector3>(yRings.Length * segs);
            var tris = new List<int>((yRings.Length - 1) * segs * 6 + segs * 6);

            for (int ry = 0; ry < yRings.Length; ry++)
            {
                float y = yRings[ry];
                float rad = rRings[ry];
                for (int i = 0; i < segs; i++)
                {
                    float a = i * (Mathf.PI * 2f / segs);
                    verts.Add(new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad));
                }
            }

            for (int ry = 0; ry < yRings.Length - 1; ry++)
            {
                int rA = ry * segs;
                int rB = (ry + 1) * segs;
                for (int i = 0; i < segs; i++)
                {
                    int n = (i + 1) % segs;
                    tris.Add(rA + i); tris.Add(rB + i); tris.Add(rB + n);
                    tris.Add(rA + i); tris.Add(rB + n); tris.Add(rA + n);
                }
            }

            int topRow = (yRings.Length - 1) * segs;
            for (int i = 1; i < segs - 1; i++)
            {
                tris.Add(0); tris.Add(i); tris.Add(i + 1);
                tris.Add(topRow); tris.Add(topRow + i + 1); tris.Add(topRow + i);
            }

            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            return mesh;
        }

        #endregion
    }
}
