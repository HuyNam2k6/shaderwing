using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Shaderwing.Procedural
{
    /// <summary>
    /// Bản đồ Đại Lục Voxel Hoàng Hôn quy mô CHUẨN 512 × 512 m (256x256 ô × 2m/ô, bước cao 1m) với Chunking 4x4 + Face-Culling:
    /// - Toàn bộ map: 512 × 512 m (-256m..+256m)
    /// - Khu trung tâm (Quảng trường Hoa Anh Đào): 80 × 80 m quanh (0, 0)
    /// - Khu vực Hồ & Sông + 6 Cầu gỗ: 80 × 100 m phía Nam trung tâm & các nhánh sông
    /// - Rừng quái (Rừng xanh rậm phía Tây — Bông Hoa Phun Lửa): 120 × 120 m
    /// - Bãi quái cấp thấp (Đất đỏ Terracotta & Cát vàng phía Nam/Đông Nam — Skeleton Đội Giáp): 100 × 120 m
    /// - Khu núi / hang (Dãy núi tuyết 4 đỉnh + Hang Boss Rồng phía Bắc/Tây Bắc): 100 × 100 m
    /// - Khu quái mạnh / Boss (Vòm Đá Khổng Lồ, Cao nguyên Tím/Tuyết, Cối Xay Gió & Tháp Canh — Quỷ 1 Sừng): 100 × 100 m
    /// </summary>
    [ExecuteAlways]
    public partial class ProceduralSkyIslandMap : MonoBehaviour
    {
        [Header("Kích thước siêu lớn 896 × 896 m (tối ưu 64 Chunk Mobile, Rồng bay cực thoáng)")]
        public int gridHalfSize = 128;      // 128 * 2 = 256 ô -> 256 * 3.5m = 896m x 896m (gấp > 3 lần diện tích cũ!)
        public float cellSizeXZ = 3.5f;     // Mỗi ô ngang 3.5m -> đại lục 896m x 896m siêu rộng mà vẫn giữ nguyên 64 Chunk nhẹ Mobile
        public float cellSizeY = 1.0f;      // Mỗi bậc cao 1m -> nhân vật bước cầu thang/đồi cực mượt

        [Header("Chủ đề Bản Đồ (0 = Map 1: Đảo Anh Đào, 1 = Map 2: Xích Viêm Cốc)")]
        public int mapThemeId = 0;
        public static bool IsVolcanicMap2 => ActiveInstance != null && ActiveInstance.mapThemeId == 1;

        [Header("Tùy chọn")]
        public bool generateColliderForRaycast = true;
        public bool applySunsetAtmosphere = true;

        [Header("Chu Kỳ Trời Sáng - Tối (Ngày / Hoàng Hôn / Đêm Trăng Sao)")]
        public bool enableDayNightCycle = true;
        [Range(0f, 1f)] public float timeOfDay = 0.56f; // 0.00=Bình Minh, 0.25=Trưa Nắng, 0.56=Hoàng Hôn, 0.84=Đêm Trăng Sao
        public float fullDayDurationSeconds = 900f;     // 1 ngày đêm đầy đủ 15 phút (~4.5 phút Ban Đêm cho Boss Rồng, bấm [T] đổi nhanh!)

        public const float NightStartTime = 0.68f;
        public const float NightEndTime = 0.98f;
        public const float BossWarningLeadSeconds = 60f;

        public bool IsNightTime
        {
            get
            {
                float t = Mathf.Repeat(timeOfDay, 1f);
                return t >= NightStartTime && t < NightEndTime;
            }
        }

        public static bool IsCurrentlyNight => ActiveInstance != null && ActiveInstance.IsNightTime;

        /// <summary>
        /// Số giây còn lại cho tới khi Ban Đêm bắt đầu (World Boss Xích Diễm Long Vương xuất hiện).
        /// Trả về 0 nếu đang là Ban Đêm, hoặc -1 nếu chu kỳ ngày đêm đang tắt.
        /// </summary>
        public float SecondsUntilNightBoss
        {
            get
            {
                // World Boss Rồng chỉ xuất hiện ở Map 1 (mapThemeId == 0)
                if (mapThemeId != 0) return -1f;
                if (!enableDayNightCycle || fullDayDurationSeconds <= 5f) return -1f;
                if (IsNightTime) return 0f;
                float t = Mathf.Repeat(timeOfDay, 1f);
                float dtNorm = t < NightStartTime ? (NightStartTime - t) : (1f - t + NightStartTime);
                return Mathf.Max(0f, dtNorm * fullDayDurationSeconds);
            }
        }

        public static float CurrentSecondsUntilNightBoss => ActiveInstance != null ? ActiveInstance.SecondsUntilNightBoss : -1f;

        private bool _bossWarningSentThisCycle;

        [Header("Custom Realism Shader")]
        public Shader customVoxelShader;

        private const string MapContainerName = "__GeneratedSkyIsland512";
        private const int MinY = -26;
        private const int MaxY = 52;
        private const int ChunkGridDiv = 8; // Chia 8x8 = 64 Chunk (64m x 64m) -> Frustum Culling & Đục hố siêu mượt!

        private enum BlockType : byte
        {
            Air = 0,
            Grass,
            GrassLight,
            GrassDark,
            DirtPath,
            DirtRim,
            RedMesa,
            RedMesaDark,
            Sand,
            Stone,
            StoneDark,
            StoneLight,
            Snow,
            CrystalPurple,
            Wood,
            WoodDark,
            RoofTile,
            SailWhite,
            Water,
            WaterFoam,
            SakuraLeaf,
            SakuraLeafLight,
            SakuraLeafDeep,
            GreenLeaf,
            GreenLeafDark,
            PineLeaf,
            VineGreen,
            LanternGlow,
            CaveFireGlow,
            Cloud,
            CloudPink,
            SunGlow,
            FlowerYellow,
            FlowerPink,
            FlowerWhite
        }

        private class MeshBuilder
        {
            public readonly List<Vector3> Verts = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<int> Tris = new List<int>();

            public void AddQuad(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Vector3 normal)
            {
                int idx = Verts.Count;
                Verts.Add(v0); Verts.Add(v1); Verts.Add(v2); Verts.Add(v3);
                Normals.Add(normal); Normals.Add(normal); Normals.Add(normal); Normals.Add(normal);
                Tris.Add(idx); Tris.Add(idx + 1); Tris.Add(idx + 2);
                Tris.Add(idx); Tris.Add(idx + 2); Tris.Add(idx + 3);
            }
        }

        public static ProceduralSkyIslandMap ActiveInstance { get; private set; }

        private BlockType[,,] _voxels;
        private int _sizeX, _sizeY, _sizeZ;
        private int[,] _surfaceY;
        private bool[,] _isBlockedForTree;
        private bool[,] _isInsideIsland;

        private readonly List<Mesh> _createdMeshes = new List<Mesh>();
        private readonly List<Material> _createdMaterials = new List<Material>();
        private readonly List<CombineInstance> _extraProps = new List<CombineInstance>();
        private readonly List<BlockType> _extraPropTypes = new List<BlockType>();
        private readonly List<FloatingLantern> _floatingLanterns = new List<FloatingLantern>();
        private Mesh _unitCubeMesh;

        private Transform _containerTransform;
        private Transform _debrisContainer;
        private VolumeProfile _runtimePostProfile;
        private ColorAdjustments _postColorAdj;
        private SplitToning _postSplitToning;
        private Dictionary<BlockType, Material> _sharedMats;
        private Light _mainDirLight;
        private readonly List<Light> _warmSceneLights = new List<Light>();
        private readonly List<float> _warmSceneBaseIntensities = new List<float>();

        // Hệ thống Thiên Thể & Bầu Trời Động (Mặt Trời, Mặt Trăng, 180 Ngôi Sao, SkyDome Vertex Color)
        private Mesh _skyDomeMesh;
        private Color[] _skyDomeColors;
        private const int SkyDomeSegs = 24;
        private const int SkyDomeRings = 12;
        private Transform _celestialPivot;
        private Transform _sunVisualTr;
        private Transform _moonVisualTr;
        private Material _sunCoreMat;
        private Material _sunHaloMat;
        private Material _moonCoreMat;
        private Material _starFieldMat;
        private Transform _starFieldTr;
        private float _lastAppliedTimeOfDay = -1f;
        private float _dayNightUpdateTimer = 0f;
        private Camera _cachedMainCamera;
        private GameObject[,] _chunkObjects;
        private List<Mesh>[,] _chunkMeshes;
        private int _chunkStepX, _chunkStepZ;
        private readonly List<Vector3> _colTerrainVerts = new List<Vector3>(8192);
        private readonly List<int> _colTerrainTris = new List<int>(12288);
        private readonly List<Vector3> _colWoodRoofVerts = new List<Vector3>(2048);
        private readonly List<int> _colWoodRoofTris = new List<int>(3072);

        private struct PendingCraterRestore
        {
            public BlockType OriginalBlock;
            public float RestoreAtTime;
        }

        private readonly Dictionary<Vector3Int, PendingCraterRestore> _activeCraterCells = new Dictionary<Vector3Int, PendingCraterRestore>();
        private readonly List<Vector3Int> _expiredKeysBuffer = new List<Vector3Int>();
        private readonly HashSet<Vector2Int> _pendingChunkRebuilds = new HashSet<Vector2Int>();
        private readonly List<Vector2Int> _chunkRebuildWorkList = new List<Vector2Int>();
        private readonly Stack<GameObject> _debrisPool = new Stack<GameObject>();
        private int _activeDebrisCount;

        private const int MaxChunkRebuildsPerFrame = 4;
        private const int MaxActiveCraterDebris = 72;
        private const int MaxActiveCraterCellsCap = 650;

        private struct FloatingLantern
        {
            public Transform Transform;
            public Vector3 BasePos;
            public float Phase;
            public float Speed;
            public float Amp;
            public float SwayAmp;
        }

        private float _magentaSweepTimer = 0f;
        private int _magentaSweepPasses = 0;

#if UNITY_EDITOR
        private static void SafeReleaseEditorSelectionUnder(Transform rootToDestroy)
        {
            if (rootToDestroy == null) return;
            bool needClear = false;
            var activeTr = UnityEditor.Selection.activeTransform;
            if (activeTr != null && (activeTr == rootToDestroy || activeTr.IsChildOf(rootToDestroy)))
                needClear = true;

            if (!needClear)
            {
                var objs = UnityEditor.Selection.objects;
                if (objs != null)
                {
                    for (int i = 0; i < objs.Length; i++)
                    {
                        if (objs[i] == null) { needClear = true; break; }
                        Transform tr = (objs[i] as GameObject)?.transform ?? (objs[i] as Component)?.transform;
                        if (tr != null && (tr == rootToDestroy || tr.IsChildOf(rootToDestroy)))
                        {
                            needClear = true;
                            break;
                        }
                    }
                }
            }

            if (needClear)
            {
                UnityEditor.Selection.objects = System.Array.Empty<UnityEngine.Object>();
                UnityEditor.Selection.activeObject = null;
            }
        }
#endif

        private void OnEnable()
        {
            ActiveInstance = this;
            RebuildMap();
            _magentaSweepTimer = 0.25f;
            _magentaSweepPasses = 1; // Chỉ quét dọn 1 lần lúc dựng Map, không quét FindObjectsByType<Renderer>() giữa trận gây khựng khung hình!
            SweepStrayMagentaObjects(true);
        }

        private void Start()
        {
            // Đã dọn dẹp ngay trong OnEnable()
        }

        private void SweepStrayMagentaObjects(bool cleanupOrphanDrops)
        {
            // 1. Dọn sạch vật phẩm rơi cũ (Drop_*) còn sót lại trong scene khi khởi động / Edit Mode
            if (cleanupOrphanDrops)
            {
                var allDrops = Object.FindObjectsByType<WorldLootDrop>();
                for (int i = 0; i < allDrops.Length; i++)
                {
                    if (allDrops[i] == null) continue;
                    var go = allDrops[i].gameObject;
#if UNITY_EDITOR
                    if (UnityEditor.Selection.activeTransform != null && UnityEditor.Selection.activeTransform.IsChildOf(go.transform))
                        UnityEditor.Selection.activeTransform = transform;
#endif
                    if (Application.isPlaying) Destroy(go);
                    else DestroyImmediate(go);
                }
            }

            // 2. Quét toàn bộ Renderer trong scene: bắt & xóa/sửa mọi vật thể bị lỗi shader tím Magenta (#FF00FF)!
            Shader safeUrpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit");
            var renderers = Object.FindObjectsByType<Renderer>();
            var toDestroy = new HashSet<GameObject>();

            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                var go = r.gameObject;
                if (go == null) continue;

                // Kiểm tra vật thể lạc tên Drop_* (kể cả khi mất script WorldLootDrop)
                Transform rootTr = go.transform.root;
                if (cleanupOrphanDrops && rootTr != null && rootTr.name.StartsWith("Drop_"))
                {
                    toDestroy.Add(rootTr.gameObject);
                    continue;
                }

                // Bỏ qua TextMesh chữ nổi
                if (go.GetComponent<TextMesh>() != null) continue;

                bool hasBrokenShader = false;
                string badShaderName = "null";
                var mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0)
                {
                    hasBrokenShader = true;
                }
                else
                {
                    for (int m = 0; m < mats.Length; m++)
                    {
                        var mat = mats[m];
                        if (mat == null || mat.shader == null)
                        {
                            hasBrokenShader = true;
                            badShaderName = "null";
                            break;
                        }
                        string sn = mat.shader.name ?? "";
                        if (!mat.shader.isSupported
                            || sn == "Hidden/InternalErrorShader"
                            || sn == "Standard"
                            || sn == "Standard (Specular setup)"
                            || sn.StartsWith("Legacy Shaders/")
                            || sn.StartsWith("Particles/")
                            || sn.StartsWith("Mobile/"))
                        {
                            hasBrokenShader = true;
                            badShaderName = sn;
                            break;
                        }

                        // Kiểm tra màu hồng tím Magenta thuần (#FF00FF) bất thường (không động vào CrystalPurple hay SakuraLeaf)
                        if (mat.HasProperty("_BaseColor") || mat.HasProperty("_Color"))
                        {
                            Color c = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : mat.color;
                            if (c.r > 0.90f && c.g < 0.08f && c.b > 0.90f)
                            {
                                hasBrokenShader = true;
                                badShaderName = $"PureMagentaColor({sn})";
                                break;
                            }
                        }
                    }
                }

                if (!hasBrokenShader) continue;

                bool belongsToCore = rootTr == transform
                                  || (rootTr != null && (rootTr.CompareTag("Player")
                                      || rootTr.name == "EnemyCampManager"
                                      || rootTr.name == "Main Camera"));

                Debug.LogWarning($"[Shaderwing] Phát hiện vật thể lỗi tím Magenta: '{go.name}' (root='{(rootTr != null ? rootTr.name : "null")}', pos={go.transform.position}, shader={badShaderName}) -> Đã xử lý xóa/sửa!");

                if (!belongsToCore)
                {
                    toDestroy.Add(rootTr != null ? rootTr.gameObject : go);
                }
                else if (safeUrpLit != null)
                {
                    var fixedMat = new Material(safeUrpLit);
                    fixedMat.SetColor("_BaseColor", new Color(0.9f, 0.85f, 0.78f));
                    fixedMat.color = new Color(0.9f, 0.85f, 0.78f);
                    r.sharedMaterial = fixedMat;
                }
                else
                {
                    r.enabled = false;
                }
            }

            foreach (var badGo in toDestroy)
            {
                if (badGo == null) continue;
#if UNITY_EDITOR
                if (UnityEditor.Selection.activeTransform != null && UnityEditor.Selection.activeTransform.IsChildOf(badGo.transform))
                    UnityEditor.Selection.activeTransform = transform;
#endif
                if (Application.isPlaying) Destroy(badGo);
                else DestroyImmediate(badGo);
            }
        }

        private void OnDisable()
        {
            if (ActiveInstance == this) ActiveInstance = null;
            CleanupGeneratedResources();
        }

        private void Update()
        {
            if (Application.isPlaying)
            {
                if (_magentaSweepPasses < 1)
                {
                    _magentaSweepTimer -= Time.deltaTime;
                    if (_magentaSweepTimer <= 0f)
                    {
                        _magentaSweepTimer = 1.5f;
                        _magentaSweepPasses++;
                        SweepStrayMagentaObjects(false);
                    }
                }

                if (_activeCraterCells.Count > 0)
                    ProcessExpiredCraterRestores();
                if (_pendingChunkRebuilds.Count > 0)
                    FlushPendingChunkRebuilds();

                if (enableDayNightCycle && fullDayDurationSeconds > 5f)
                {
                    timeOfDay = (timeOfDay + Time.deltaTime / fullDayDurationSeconds) % 1f;
                    UpdateNightBossCountdownAlert();
                }
            }

            if (applySunsetAtmosphere)
            {
                if (Mathf.Abs(timeOfDay - _lastAppliedTimeOfDay) > 0.004f)
                {
                    _dayNightUpdateTimer = 0.14f;
                    ApplyDayNightState(timeOfDay);
                }
                else if (enableDayNightCycle && Application.isPlaying)
                {
                    _dayNightUpdateTimer -= Time.deltaTime;
                    if (_dayNightUpdateTimer <= 0f)
                    {
                        _dayNightUpdateTimer = 0.14f;
                        ApplyDayNightState(timeOfDay);
                    }
                }
            }

            if (_floatingLanterns.Count == 0) return;
            float t = Application.isPlaying ? Time.time : Time.realtimeSinceStartup;
            if (_cachedMainCamera == null) _cachedMainCamera = Camera.main;
            Vector3 camPos = _cachedMainCamera != null ? _cachedMainCamera.transform.position : Vector3.zero;
            bool hasCam = _cachedMainCamera != null && Application.isPlaying;

            for (int i = 0; i < _floatingLanterns.Count; i++)
            {
                var fl = _floatingLanterns[i];
                if (fl.Transform == null) continue;
                if (hasCam && (fl.BasePos - camPos).sqrMagnitude > 32400f) continue; // > 180m: giữ nguyên vị trí, tiết kiệm Transform dirtying
                float bob = Mathf.Sin(t * fl.Speed + fl.Phase) * fl.Amp;
                float swayX = Mathf.Cos(t * fl.Speed * 0.6f + fl.Phase) * fl.SwayAmp;
                float swayZ = Mathf.Sin(t * fl.Speed * 0.5f + fl.Phase * 1.3f) * fl.SwayAmp;
                fl.Transform.localPosition = fl.BasePos + new Vector3(swayX, bob, swayZ);
                fl.Transform.localRotation = Quaternion.Euler(0f, (t * 8f + fl.Phase * 30f) % 360f, Mathf.Sin(t * fl.Speed + fl.Phase) * 3.5f);
            }
        }

        private void LateUpdate()
        {
            if (Application.isPlaying && _pendingChunkRebuilds.Count > 0)
                FlushPendingChunkRebuilds();
        }

        [ContextMenu("Rebuild 512x512 Map")]
        public void RebuildMap()
        {
            CleanupGeneratedResources();
            InitUnitCube();

            _sizeX = gridHalfSize * 2 + 1;
            _sizeZ = gridHalfSize * 2 + 1;
            _sizeY = MaxY - MinY + 1;
            _voxels = new BlockType[_sizeX, _sizeY, _sizeZ];
            _surfaceY = new int[_sizeX, _sizeZ];
            _isBlockedForTree = new bool[_sizeX, _sizeZ];
            _isInsideIsland = new bool[_sizeX, _sizeZ];
            _extraProps.Clear();
            _extraPropTypes.Clear();

            if (mapThemeId == 1)
            {
                // MAP 2: XÍCH VIÊM CỔ THÀNH (Volcanic Obsidian Citadel — Địa hình & Kiến trúc hoàn toàn riêng biệt!)
                BuildVolcanicCitadelMap2();
            }
            else
            {
                // MAP 1: ĐẢO ANH ĐÀO — Dựng đại lục 512x512m phân vùng rõ ràng theo bảng kích thước & 2 ảnh concept
                BuildWorld512Terrain();

                // 2. Dựng các công trình & kỳ quan lớn theo đúng tọa độ từng vùng
                BuildCentralSakuraZone80x80();
                BuildNorthWestSnowMountainsAndDragonCave();
                BuildNorthEastBossZoneAndStoneArch();
                BuildEastWindmillTowerAndSouthEastCave();
                BuildBridgesAndGazebos();
                BuildCliffWaterfalls();
                BuildBiomeForestsBouldersAndFlowers();
            }

            // 3. Sinh Mesh chia 8x8 Chunk + Face-Culling + Đèn lồng bay + Mây + Mặt trời + SkyDome + VFX
            BuildChunkedMeshesAndAtmosphere();

            if (applySunsetAtmosphere)
                ApplySunsetAtmosphere();
        }

        private void CleanupGeneratedResources()
        {
            StopAllCoroutines();
            _activeCraterCells.Clear();
            _expiredKeysBuffer.Clear();
            _pendingChunkRebuilds.Clear();
            _chunkRebuildWorkList.Clear();
            _debrisPool.Clear();
            _activeDebrisCount = 0;
            _floatingLanterns.Clear();
            _warmSceneLights.Clear();
            _warmSceneBaseIntensities.Clear();
            _containerTransform = null;
            _debrisContainer = null;
            _sharedMats = null;
            _postColorAdj = null;
            _postSplitToning = null;
            _skyDomeMesh = null;
            _skyDomeColors = null;
            _celestialPivot = null;
            _sunVisualTr = null;
            _moonVisualTr = null;
            _sunCoreMat = null;
            _sunHaloMat = null;
            _moonCoreMat = null;
            _starFieldMat = null;
            _starFieldTr = null;
            _cachedMainCamera = null;
            _lastAppliedTimeOfDay = -1f;
            _dayNightUpdateTimer = 0f;

            if (_runtimePostProfile != null)
            {
                if (Application.isPlaying) Destroy(_runtimePostProfile);
                else DestroyImmediate(_runtimePostProfile);
                _runtimePostProfile = null;
            }

            _voxels = null;
            _surfaceY = null;
            _isBlockedForTree = null;
            _isInsideIsland = null;
            _colTerrainVerts.Clear();
            _colTerrainTris.Clear();
            _colWoodRoofVerts.Clear();
            _colWoodRoofTris.Clear();

            if (_chunkMeshes != null)
            {
                for (int x = 0; x < ChunkGridDiv; x++)
                {
                    for (int z = 0; z < ChunkGridDiv; z++)
                    {
                        var list = _chunkMeshes[x, z];
                        if (list == null) continue;
                        for (int m = 0; m < list.Count; m++)
                        {
                            if (list[m] == null) continue;
                            if (Application.isPlaying) Destroy(list[m]);
                            else DestroyImmediate(list[m]);
                        }
                        list.Clear();
                    }
                }
                _chunkMeshes = null;
            }
            _chunkObjects = null;

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i);
                if (child.name == MapContainerName || child.name.StartsWith("__Generated") || child.name.StartsWith("Map_"))
                {
#if UNITY_EDITOR
                    SafeReleaseEditorSelectionUnder(child);
#endif
                    if (Application.isPlaying) Destroy(child.gameObject);
                    else DestroyImmediate(child.gameObject);
                }
            }

            foreach (var m in _createdMeshes)
            {
                if (m == null) continue;
                if (Application.isPlaying) Destroy(m);
                else DestroyImmediate(m);
            }
            _createdMeshes.Clear();

            foreach (var mat in _createdMaterials)
            {
                if (mat == null) continue;
                if (Application.isPlaying) Destroy(mat);
                else DestroyImmediate(mat);
            }
            _createdMaterials.Clear();

            if (_runtimePostProfile != null)
            {
                if (Application.isPlaying) Destroy(_runtimePostProfile);
                else DestroyImmediate(_runtimePostProfile);
                _runtimePostProfile = null;
            }
        }

        private void InitUnitCube()
        {
            var temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _unitCubeMesh = temp.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) Destroy(temp);
            else DestroyImmediate(temp);
        }

        private void SetCell(int cx, int cy, int cz, BlockType type)
        {
            int gx = cx + gridHalfSize;
            int gy = cy - MinY;
            int gz = cz + gridHalfSize;
            if (gx < 0 || gx >= _sizeX || gy < 0 || gy >= _sizeY || gz < 0 || gz >= _sizeZ) return;
            _voxels[gx, gy, gz] = type;
        }

        private BlockType GetCell(int gx, int gy, int gz)
        {
            if (gx < 0 || gx >= _sizeX || gy < 0 || gy >= _sizeY || gz < 0 || gz >= _sizeZ) return BlockType.Air;
            return _voxels[gx, gy, gz];
        }

        private int GetSurfaceY(int cx, int cz)
        {
            int gx = Mathf.Clamp(cx + gridHalfSize, 0, _sizeX - 1);
            int gz = Mathf.Clamp(cz + gridHalfSize, 0, _sizeZ - 1);
            return _surfaceY[gx, gz];
        }

        private void MarkBlocked(int cx, int cz, int radius = 2)
        {
            for (int dx = -radius; dx <= radius; dx++)
                for (int dz = -radius; dz <= radius; dz++)
                {
                    int gx = cx + dx + gridHalfSize;
                    int gz = cz + dz + gridHalfSize;
                    if (gx >= 0 && gx < _sizeX && gz >= 0 && gz < _sizeZ)
                        _isBlockedForTree[gx, gz] = true;
                }
        }

        private void AddExtraWorldBox(BlockType type, Vector3 worldPos, Quaternion rot, Vector3 worldScale)
        {
            _extraProps.Add(new CombineInstance
            {
                mesh = _unitCubeMesh,
                transform = Matrix4x4.TRS(worldPos, rot, worldScale)
            });
            _extraPropTypes.Add(type);
        }

        private void BuildWorld512Terrain()
        {
            // Quy đổi: 1 ô (cx, cz) = 2m x 2m trong thế giới thực -> cx, cz chạy từ -128 đến +128 (= -256m..+256m = 512x512m!)
            for (int cx = -gridHalfSize; cx <= gridHalfSize; cx++)
            {
                for (int cz = -gridHalfSize; cz <= gridHalfSize; cz++)
                {
                    int gx = cx + gridHalfSize;
                    int gz = cz + gridHalfSize;
                    _surfaceY[gx, gz] = MinY - 1;

                    // Hệ quy chiếu hình học chuẩn [-256..+256] theo chỉ số ô cx, cz để khi tăng cellSizeXZ (3.5m -> 896x896m),
                    // toàn bộ đảo, sông hồ, cầu gỗ, hang NPC và Đấu Trường Rồng tự phóng to đồng bộ 100%!
                    float wx = cx * 2.0f;
                    float wz = cz * 2.0f;
                    float distM = Mathf.Sqrt(wx * wx + wz * wz);

                    // Tạo hình dáng đại lục tự nhiên nhiều vịnh & bán đảo giống Ảnh 1 (trải rộng gần hết khung 512x512m)
                    float edgeNoise = Mathf.PerlinNoise(wx * 0.014f + 10f, wz * 0.014f + 10f) * 46f
                                    + Mathf.PerlinNoise(wx * 0.035f + 4f, wz * 0.035f + 4f) * 18f;
                    float maxDist = 205f + edgeNoise;
                    if (distM > maxDist) continue;

                    _isInsideIsland[gx, gz] = true;

                    // === 1. KHU TRUNG TÂM (80 x 80 m -> bán kính 40m quanh 0, 0) ===
                    float centerDistM = Mathf.Sqrt(wx * wx + wz * wz);
                    bool isCenterPlaza = centerDistM <= 40f;
                    bool isCenterRingRoad = centerDistM > 40f && centerDistM <= 48f;

                    // === 2. KHU VỰC HỒ & SÔNG (80 x 100 m quanh X:-50..+30, Z:-120..-42 + 2 nhánh sông lớn) ===
                    float lakeDistM = Vector2.Distance(new Vector2((wx + 12f) * 0.85f, wz + 78f), Vector2.zero);
                    bool isMainLake = lakeDistM < 34f && lakeDistM > 9f;
                    bool isLakeIslet = lakeDistM <= 9f;

                    // Nhánh sông Tây chảy từ thác núi tuyết (-96m, +84m) xuống Hồ Lớn rồi đổ ra rìa Tây Nam
                    float westRiverX = -68f - Mathf.Sin((wz + 20f) * 0.028f) * 18f;
                    bool isWestRiver = wz >= -76f && wz <= 92f && Mathf.Abs(wx - westRiverX) < 10f;
                    float swOutX = -46f - (-wz - 78f) * 0.42f;
                    bool isSWOutlet = wz < -78f && Mathf.Abs(wx - swOutX) < 8f;

                    // Nhánh sông Đông chảy từ Hồ Lớn sang rìa Đông
                    float eastRiverZ = -54f + Mathf.Sin((wx - 20f) * 0.025f) * 16f + (wx - 20f) * 0.36f;
                    bool isEastRiver = wx > 16f && wx < 195f && Mathf.Abs(wz - eastRiverZ) < 8.5f;

                    // Hồ nhỏ trên cao nguyên Cối Xay Gió (Đông Bắc)
                    float highPondDist = Vector2.Distance(new Vector2(wx - 156f, wz - 84f), Vector2.zero);
                    bool isHighPond = highPondDist < 16f;

                    bool isWater = (isMainLake || isWestRiver || isSWOutlet || isEastRiver) && !isCenterPlaza;

                    // === 3. HỆ THỐNG ĐƯỜNG MÒN RỘNG NỐI TẤT CẢ 6 KHU VỰC ===
                    bool isSouthRoad = !isWater && wz < -36f && Mathf.Abs(wx - 14f - Mathf.Sin(wz * 0.022f) * 10f) < 6.5f;
                    bool isWestForestRoad = !isWater && wx < -36f && wx > -205f && Mathf.Abs(wz + 12f - Mathf.Sin(wx * 0.024f) * 16f) < 6.0f;
                    bool isEastRoad = !isWater && wx > 36f && wx < 200f && Mathf.Abs(wz + 18f + Mathf.Cos(wx * 0.024f) * 14f) < 6.0f;
                    bool isNorthRoad = !isWater && wz > 36f && wz < 170f && Mathf.Abs(wx - 12f - Mathf.Sin(wz * 0.026f) * 12f) < 6.5f;
                    bool isSERoad = !isWater && wx > 10f && wx < 170f && wz < -30f && Mathf.Abs((wx - 25f) * 0.8f + (wz + 45f)) < 7.0f;
                    bool isPath = isCenterRingRoad || isSouthRoad || isWestForestRoad || isEastRoad || isNorthRoad || isSERoad;

                    if (isWater || isHighPond || isCenterPlaza || isPath)
                        _isBlockedForTree[gx, gz] = true;

                    // === 4. PHÂN BIOME THEO ĐÚNG ẢNH 1 + BẢNG KÍCH THƯỚC ===
                    // - Bắc & Tây Bắc (Khu Núi / Hang 100x100m): Tuyết trắng & Đá xám
                    // - Bắc-Đông Bắc (Khu Quái Mạnh / Boss 100x100m): Cao nguyên tuyết/tím pha rừng thông
                    // - Tây & Tây Nam (Rừng Quái 120x120m): Rừng xanh mướt
                    // - Nam & Đông Nam (Bãi Quái Cấp Thấp 100x120m): Đất đỏ cam Terracotta (giữa-Nam) + Cát vàng sa mạc (Đông Nam) giống Ảnh 1!
                    float biomeNoise = (Mathf.PerlinNoise(wx * 0.018f + 7f, wz * 0.018f + 7f) - 0.5f) * 34f;
                    bool isSnowBiome = (wz + biomeNoise > 78f) && (wx < 45f || wx > 110f);
                    bool isRedMesaBiome = !isCenterPlaza && (wz + biomeNoise < -42f) && (wx + biomeNoise > -55f) && (wx + biomeNoise < 75f);
                    bool isSandDesertBiome = !isCenterPlaza && (wz + biomeNoise < -18f) && (wx + biomeNoise >= 75f);
                    bool isPurpleBossTint = (wx > 45f && wx < 135f && wz > 75f && wz < 155f && Mathf.PerlinNoise(wx * 0.05f, wz * 0.05f) > 0.62f);

                    // Độ cao địa hình mượt mà dễ đi lại (nâng bậc rõ ở núi tuyết, cao nguyên đất đỏ & cao nguyên Đông)
                    int topY;
                    if (isWater)
                    {
                        topY = -1;
                    }
                    else if (isLakeIslet)
                    {
                        topY = lakeDistM < 5f ? 2 : 1;
                    }
                    else if (isCenterPlaza || isCenterRingRoad)
                    {
                        topY = 0;
                    }
                    else
                    {
                        float h = 0f;
                        if (distM > 52f && !isPath)
                            h += Mathf.PerlinNoise(wx * 0.014f + 5f, wz * 0.014f + 5f) * 2.2f;

                        // Cao nguyên phía Bắc dẫn lên Khu Núi Tuyết & Khu Boss
                        if (wz > 60f) h += Mathf.Clamp01((wz - 60f) / 70f) * 7.0f;
                        // Cao nguyên Đông (Cối Xay Gió & Tháp Canh)
                        if (wx > 115f && wz > 0f) h += Mathf.Clamp01((wx - 115f) / 30f) * 6.0f;
                        // Bậc đất đỏ Terracotta phía Nam
                        if (isRedMesaBiome && !isPath)
                            h += Mathf.PerlinNoise(wx * 0.03f, wz * 0.03f) * 3.2f;
                        // Đồi đá chứa Hang Lửa phía Đông Nam
                        float seHillDist = Vector2.Distance(new Vector2(wx - 134f, wz + 76f), Vector2.zero);
                        if (seHillDist < 34f) h += Mathf.Lerp(7.5f, 0f, seHillDist / 34f);

                        topY = Mathf.RoundToInt(h);
                    }

                    if (isHighPond)
                    {
                        topY = Mathf.Max(topY, 6);
                        _surfaceY[gx, gz] = topY;
                        SetCell(cx, topY, cz, BlockType.Water);
                        for (int y = topY - 1; y >= MinY + 2; y--)
                            SetCell(cx, y, cz, BlockType.Stone);
                        continue;
                    }

                    _surfaceY[gx, gz] = topY;

                    // Đáy vách đá dày 14-26m xuống tầng mây (chống đục thủng xuống hư không kể cả vùng rìa đảo)
                    int bottomY = -Mathf.RoundToInt(Mathf.Lerp(24f, 14f, distM / maxDist) + Mathf.PerlinNoise(wx * 0.05f, wz * 0.05f) * 3f);
                    bottomY = Mathf.Clamp(bottomY, MinY, -14);

                    if (isWater)
                    {
                        SetCell(cx, -1, cz, BlockType.Water);
                        for (int y = -2; y >= bottomY; y--)
                            SetCell(cx, y, cz, y == -2 ? BlockType.StoneDark : BlockType.Stone);
                    }
                    else
                    {
                        BlockType topBlock;
                        if (isCenterPlaza)
                            topBlock = (centerDistM < 36f) ? BlockType.StoneLight : BlockType.Stone;
                        else if (isPath)
                            topBlock = BlockType.DirtPath;
                        else if (isPurpleBossTint)
                            topBlock = BlockType.CrystalPurple;
                        else if (isSnowBiome)
                            topBlock = BlockType.Snow;
                        else if (isRedMesaBiome)
                            topBlock = (Mathf.PerlinNoise(wx * 0.06f, wz * 0.06f) > 0.52f) ? BlockType.RedMesa : BlockType.RedMesaDark;
                        else if (isSandDesertBiome || distM > maxDist - 12f)
                            topBlock = BlockType.Sand;
                        else
                        {
                            float gn = Mathf.PerlinNoise(wx * 0.08f + 1f, wz * 0.08f + 1f);
                            topBlock = gn > 0.62f ? BlockType.GrassLight : (gn < 0.34f ? BlockType.GrassDark : BlockType.Grass);
                        }

                        SetCell(cx, topY, cz, topBlock);

                        for (int y = topY - 1; y >= bottomY; y--)
                        {
                            BlockType bt = (y >= topY - 2)
                                ? (isRedMesaBiome ? BlockType.RedMesaDark : BlockType.DirtRim)
                                : (((cx + y + cz) & 3) == 0 ? BlockType.StoneDark : BlockType.Stone);
                            SetCell(cx, y, cz, bt);
                        }
                    }
                }
            }

            // Cây xanh cao trên đảo nhỏ giữa Hồ Lớn (-12m, -78m => cx = -6, cz = -39)
            SpawnTreeAtCell(-6, 3, -39, BlockType.GreenLeaf, BlockType.GreenLeafDark, 6);
        }

        private float GetWorldGroundTopY(float wx, float wz)
        {
            float stepXZ = Mathf.Max(0.1f, cellSizeXZ);
            int cx = Mathf.RoundToInt(wx / stepXZ);
            int cz = Mathf.RoundToInt(wz / stepXZ);
            int gx = Mathf.Clamp(cx + gridHalfSize, 0, _sizeX - 1);
            int gz = Mathf.Clamp(cz + gridHalfSize, 0, _sizeZ - 1);

            for (int gy = _sizeY - 1; gy >= 0; gy--)
            {
                BlockType bt = _voxels[gx, gy, gz];
                if (bt == BlockType.Air || bt == BlockType.Water || bt == BlockType.WaterFoam ||
                    bt == BlockType.SakuraLeaf || bt == BlockType.SakuraLeafLight || bt == BlockType.SakuraLeafDeep ||
                    bt == BlockType.GreenLeaf || bt == BlockType.GreenLeafDark || bt == BlockType.PineLeaf ||
                    bt == BlockType.VineGreen || bt == BlockType.Cloud || bt == BlockType.CloudPink ||
                    bt == BlockType.FlowerPink || bt == BlockType.FlowerYellow || bt == BlockType.FlowerWhite)
                    continue;

                int cy = gy + MinY;
                return (cy + 0.5f) * cellSizeY;
            }

            return (_surfaceY[gx, gz] + 0.5f) * cellSizeY;
        }

        private void GetFootprintGroundRangeY(float wx, float wz, float halfExtent, out float minY, out float maxY)
        {
            float yC = GetWorldGroundTopY(wx, wz);
            float y1 = GetWorldGroundTopY(wx - halfExtent, wz - halfExtent);
            float y2 = GetWorldGroundTopY(wx + halfExtent, wz - halfExtent);
            float y3 = GetWorldGroundTopY(wx - halfExtent, wz + halfExtent);
            float y4 = GetWorldGroundTopY(wx + halfExtent, wz + halfExtent);
            minY = Mathf.Min(yC, Mathf.Min(Mathf.Min(y1, y2), Mathf.Min(y3, y4)));
            maxY = Mathf.Max(yC, Mathf.Max(Mathf.Max(y1, y2), Mathf.Max(y3, y4)));
        }

        private void BuildToriiGate(Vector3 baseCenter, float yawDeg)
        {
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 leftWorldXZ = baseCenter + rot * new Vector3(-4.2f, 0f, 0f);
            Vector3 rightWorldXZ = baseCenter + rot * new Vector3(4.2f, 0f, 0f);

            GetFootprintGroundRangeY(leftWorldXZ.x, leftWorldXZ.z, 0.72f, out float leftMinGroundY, out float leftMaxGroundY);
            GetFootprintGroundRangeY(rightWorldXZ.x, rightWorldXZ.z, 0.72f, out float rightMinGroundY, out float rightMaxGroundY);

            float gateBaseY = Mathf.Max(leftMaxGroundY, rightMaxGroundY);
            Vector3 groundedCenter = new Vector3(baseCenter.x, gateBaseY, baseCenter.z);
            Vector3 P(float lx, float ly, float lz) => groundedCenter + rot * new Vector3(lx, ly, lz);

            // Chân đế đá đen 2 bên (tự kéo sâu xuống bám sát mặt đất thật tại từng chân cột, không bao giờ hở chân)
            const float baseTopOffset = 1.4f;
            const float groundEmbed = 0.15f;
            float leftBaseTopY = gateBaseY + baseTopOffset;
            float leftBaseBottomY = leftMinGroundY - groundEmbed;
            float leftBaseH = Mathf.Max(baseTopOffset, leftBaseTopY - leftBaseBottomY);
            AddExtraWorldBox(BlockType.StoneDark,
                new Vector3(leftWorldXZ.x, (leftBaseTopY + leftBaseBottomY) * 0.5f, leftWorldXZ.z),
                rot, new Vector3(1.5f, leftBaseH, 1.5f));

            float rightBaseTopY = gateBaseY + baseTopOffset;
            float rightBaseBottomY = rightMinGroundY - groundEmbed;
            float rightBaseH = Mathf.Max(baseTopOffset, rightBaseTopY - rightBaseBottomY);
            AddExtraWorldBox(BlockType.StoneDark,
                new Vector3(rightWorldXZ.x, (rightBaseTopY + rightBaseBottomY) * 0.5f, rightWorldXZ.z),
                rot, new Vector3(1.5f, rightBaseH, 1.5f));

            // 2 trụ gỗ đỏ son cao 10.5m
            AddExtraWorldBox(BlockType.RedMesa, P(-4.2f, 5.8f, 0f), rot, new Vector3(1.05f, 9.8f, 1.05f));
            AddExtraWorldBox(BlockType.RedMesa, P(4.2f, 5.8f, 0f), rot, new Vector3(1.05f, 9.8f, 1.05f));
            // Xà ngang dưới (Nuki) đỏ son
            AddExtraWorldBox(BlockType.RedMesa, P(0f, 8.6f, 0f), rot, new Vector3(11.4f, 0.85f, 0.85f));
            // Thanh chống giữa (Gakuzuka)
            AddExtraWorldBox(BlockType.StoneDark, P(0f, 9.6f, 0f), rot, new Vector3(1.1f, 1.4f, 0.9f));
            // Xà mái trên (Kasagi) đen-đỏ cong nhẹ 2 đầu
            AddExtraWorldBox(BlockType.RedMesa, P(0f, 10.4f, 0f), rot, new Vector3(12.6f, 0.95f, 1.35f));
            AddExtraWorldBox(BlockType.StoneDark, P(0f, 11.05f, 0f), rot, new Vector3(13.8f, 0.65f, 1.55f));
            // 2 Đèn lồng phát sáng treo cạnh 2 trụ cổng Torii
            AddExtraWorldBox(BlockType.LanternGlow, P(-5.4f, 7.3f, 0f), rot, new Vector3(0.75f, 1.05f, 0.75f));
            AddExtraWorldBox(BlockType.LanternGlow, P(5.4f, 7.3f, 0f), rot, new Vector3(0.75f, 1.05f, 0.75f));
        }

        private void BuildCentralSakuraZone80x80()
        {
            // Khu trung tâm mở rộng (Quảng trường Thần Thụ Anh Đào + 4 Cổng Torii Đỏ-Vàng chuẩn ảnh concept!)
            MarkBlocked(0, 0, 24);

            // 0. Lát Quảng trường Đá Tròn giật cấp đồng tâm (bán kính 13 ô = 52m) + 4 Cổng Torii Đỏ-Vàng ở 4 hướng chính
            int plazaY = Mathf.Max(GetSurfaceY(0, 0), 2);
            for (int px = -14; px <= 14; px++)
            {
                for (int pz = -14; pz <= 14; pz++)
                {
                    float r = Mathf.Sqrt(px * px + pz * pz);
                    if (r > 13.6f) continue;
                    BlockType tile = (r > 12.2f || (r > 7.4f && r < 8.6f))
                        ? BlockType.StoneDark
                        : (((px + pz) & 1) == 0 ? BlockType.StoneLight : BlockType.Stone);
                    SetCell(px, plazaY, pz, tile);
                    for (int cy = plazaY + 1; cy <= plazaY + 3; cy++)
                        SetCell(px, cy, pz, BlockType.Air);
                }
            }

            // 4 Cổng Torii Đỏ-Vàng đặt tại 4 hướng (Bắc, Nam, Đông, Tây) khớp theo bán kính thực của Quảng trường Đá Tròn
            float toriiDist = Mathf.Max(34f, 12.2f * cellSizeXZ);
            float toriiBaseY = plazaY + 0.5f;
            BuildToriiGate(new Vector3(0f, toriiBaseY, toriiDist), 0f);
            BuildToriiGate(new Vector3(0f, toriiBaseY, -toriiDist), 180f);
            BuildToriiGate(new Vector3(toriiDist, toriiBaseY, 0f), 90f);
            BuildToriiGate(new Vector3(-toriiDist, toriiBaseY, 0f), 270f);

            System.Random rng = new System.Random(8888);

            // 1. Bệ Đá Tròn Giật Cấp (r <= 8.6m) + 2 Vòng Cổ Ngữ Phát Sáng Xanh-Vàng ôm lấy bộ rễ Đại Thụ (chuẩn ảnh concept!)
            for (int x = -9; x <= 9; x++)
            {
                for (int z = -9; z <= 9; z++)
                {
                    float d = Mathf.Sqrt(x * x + z * z);
                    if (d > 8.6f) continue;

                    int stepH = d < 4.4f ? 3 : (d < 6.8f ? 2 : 1);
                    for (int y = 1; y <= stepH; y++)
                    {
                        bool isRim = (y == stepH) && (Mathf.Abs(d - 4.2f) < 0.75f || Mathf.Abs(d - 6.6f) < 0.75f || d > 7.9f);
                        BlockType bt = isRim
                            ? BlockType.StoneLight
                            : (((x + y + z) & 1) == 0 ? BlockType.StoneDark : BlockType.Stone);
                        AddExtraWorldBox(bt, new Vector3(x, y, z), Quaternion.identity, Vector3.one);
                    }
                }
            }

            // Vòng cổ ngữ phát sáng xanh ngọc + điểm vàng khảm sát mặt Quảng trường (r = 10.6m & r = 17.5m)
            for (int i = 0; i < 48; i++)
            {
                float a = (i / 48f) * Mathf.PI * 2f;
                float rIn = 10.6f;
                BlockType runeMat = (i % 6 == 0) ? BlockType.LanternGlow : BlockType.WaterFoam;
                AddExtraWorldBox(runeMat, new Vector3(Mathf.Cos(a) * rIn, 0.56f, Mathf.Sin(a) * rIn),
                    Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f), new Vector3(0.55f, 0.08f, 1.32f));
            }
            for (int i = 0; i < 64; i++)
            {
                float a = (i / 64f) * Mathf.PI * 2f;
                float rOut = 17.5f;
                BlockType runeMat = (i % 8 == 0) ? BlockType.LanternGlow : BlockType.WaterFoam;
                AddExtraWorldBox(runeMat, new Vector3(Mathf.Cos(a) * rOut, 0.56f, Mathf.Sin(a) * rOut),
                    Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f), new Vector3(0.50f, 0.08f, 1.60f));
            }

            // 4 trụ đèn đá cổ tại 4 góc chéo quanh bệ rễ Đại Thụ
            float[] pedestalDegs = { 45f, 135f, 225f, 315f };
            for (int i = 0; i < pedestalDegs.Length; i++)
            {
                float radAngle = pedestalDegs[i] * Mathf.Deg2Rad;
                AddGroundSakuraLantern(new Vector3(Mathf.Cos(radAngle) * 8.1f, 1.5f, Mathf.Sin(radAngle) * 8.1f));
            }

            // 2. Thảm cánh hoa Anh Đào rụng (120 cụm) + 34 bụi hoa/rêu quanh quảng trường (r = 8.2..24.5m)
            for (int i = 0; i < 120; i++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2f);
                float r = 8.2f + (float)(rng.NextDouble() * 16.3f);
                float px = Mathf.Cos(ang) * r;
                float pz = Mathf.Sin(ang) * r;
                float s = 0.52f + (float)(rng.NextDouble() * 1.05f);
                BlockType petalType = i % 5 == 0 ? BlockType.SakuraLeafDeep : (i % 2 == 0 ? BlockType.SakuraLeafLight : BlockType.SakuraLeaf);
                AddExtraWorldBox(petalType, new Vector3(px, 0.54f, pz),
                    Quaternion.Euler(0f, (float)(rng.NextDouble() * 90f), 0f), new Vector3(s, 0.08f, s));
            }

            for (int i = 0; i < 34; i++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2f);
                float r = 8.6f + (float)(rng.NextDouble() * 15.8f);
                float fx = Mathf.Cos(ang) * r;
                float fz = Mathf.Sin(ang) * r;
                int k = i % 4;
                if (k == 3)
                {
                    AddExtraWorldBox(BlockType.GrassLight, new Vector3(fx, 0.68f, fz),
                        Quaternion.identity, new Vector3(0.60f, 0.36f, 0.60f));
                }
                else
                {
                    BlockType ft = k == 0 ? BlockType.FlowerPink : (k == 1 ? BlockType.FlowerYellow : BlockType.FlowerWhite);
                    AddExtraWorldBox(ft, new Vector3(fx, 0.76f, fz),
                        Quaternion.identity, new Vector3(0.46f, 0.52f, 0.46f));
                }
            }

            // 3. Thân Cổ Thụ Xoắn Cuộn Đồ Sộ (y = 3..15m) + 3 Đại Trụ Nhánh Chữ Y (y = 11..24m) + 8 Rễ Bạnh To Bản (8.6..11.2m)
            Vector3 TrunkCenterAtY(float wy)
            {
                float t = Mathf.Clamp01((wy - 3f) / 13.0f);
                float cx = Mathf.Sin(t * Mathf.PI * 1.15f) * 2.15f;
                float cz = Mathf.Cos(t * Mathf.PI * 0.85f) * 1.25f - 0.80f;
                return new Vector3(cx, wy, cz);
            }

            for (int y = 3; y <= 15; y++)
            {
                Vector3 cPos = TrunkCenterAtY(y);
                float t = (y - 3f) / 12f;
                float rad = Mathf.Lerp(3.85f, 2.35f, t);
                int rInt = Mathf.CeilToInt(rad);

                for (int dx = -rInt; dx <= rInt; dx++)
                {
                    for (int dz = -rInt; dz <= rInt; dz++)
                    {
                        float dSq = dx * dx + dz * dz;
                        if (dSq > rad * rad + 0.55f) continue;
                        if (y > 4 && y < 14 && dSq < (rad - 1.4f) * (rad - 1.4f)) continue;
                        // Tạo rãnh vỏ gỗ xoắn tự nhiên dọc thân cổ thụ
                        float swirlAng = Mathf.Atan2(dz, dx) + y * 0.24f;
                        BlockType bark = (Mathf.Sin(swirlAng * 3f) > 0f) ? BlockType.WoodDark : BlockType.Wood;
                        if (y <= 6 && dSq >= (rad - 0.85f) * (rad - 0.85f) && rng.NextDouble() < 0.14)
                            bark = BlockType.GreenLeaf;

                        AddExtraWorldBox(bark, new Vector3(cPos.x + dx, y, cPos.z + dz), Quaternion.identity, Vector3.one);
                    }
                }
            }

            // 8 Rễ bạnh cổ thụ to bản uốn vòm ôm lấy bệ đá tròn (r = 8.6..11.2m)
            Vector3 rootStartCenter = TrunkCenterAtY(7.6f);
            for (int i = 0; i < 8; i++)
            {
                float jitter = (float)(rng.NextDouble() * 10.0 - 5.0);
                float ang = (i * 45f + 10f + jitter) * Mathf.Deg2Rad;
                float rEnd = 8.6f + (float)(rng.NextDouble() * 2.6f);
                Vector3 rStart = new Vector3(rootStartCenter.x + Mathf.Cos(ang) * 2.4f, 7.6f, rootStartCenter.z + Mathf.Sin(ang) * 2.4f);
                Vector3 rEndPos = new Vector3(Mathf.Cos(ang) * rEnd, 1.1f, Mathf.Sin(ang) * rEnd);

                int rSteps = 12;
                for (int s = 0; s <= rSteps; s++)
                {
                    float r = s / (float)rSteps;
                    Vector3 p = Vector3.Lerp(rStart, rEndPos, r);
                    p.y += Mathf.Sin(r * Mathf.PI) * 1.45f;
                    float thick = Mathf.Lerp(1.95f, 0.90f, r);
                    BlockType rootMat = (s % 4 == 0 && rng.NextDouble() < 0.22) ? BlockType.GreenLeaf : ((s & 1) == 0 ? BlockType.WoodDark : BlockType.Wood);
                    AddExtraWorldBox(rootMat, p, Quaternion.identity, Vector3.one * thick);
                }
            }

            // 4. Hệ Khung Cành Cổ Thụ Phân 3 Tầng Rõ Rệt — Tán Xòe Cực Đại (~64–68m đường kính!)
            var vineAnchors = new List<Vector3>();
            var lanternAnchors = new List<Vector3>();

            // 3 Đại Trụ Nhánh Chữ Y uốn cong từ lưng chừng thân (y = 11m) vươn lên đỡ tầng 2 & tầng 3
            Vector3 ySplitBase = TrunkCenterAtY(11.5f);
            Vector3[] majorForkTips = new Vector3[3];
            for (int i = 0; i < 3; i++)
            {
                float ang = (i * 120f + 22f) * Mathf.Deg2Rad;
                majorForkTips[i] = new Vector3(Mathf.Cos(ang) * 6.8f, 22.8f + (i % 2) * 1.4f, Mathf.Sin(ang) * 6.8f);
                AddGnarledBranch(ySplitBase, majorForkTips[i], 1.6f, 2.05f, 1.18f, 14, i * 1.6f, vineAnchors, lanternAnchors, false, false);
            }

            // TẦNG 1 (SIÊU RỘNG — 8 Đại Cành ngang vươn 23..28.5m mỗi phía, y = 14.2..16.8m -> đường kính ~64–68m!)
            for (int i = 0; i < 8; i++)
            {
                float deg = i * 45f + 12f + (float)(rng.NextDouble() * 6.0 - 3.0);
                float ang = deg * Mathf.Deg2Rad;
                float startY = 11.8f + (i % 2) * 1.0f;
                Vector3 cStart = TrunkCenterAtY(startY) + new Vector3(Mathf.Cos(ang) * 1.8f, 0f, Mathf.Sin(ang) * 1.8f);
                float reach = 23.5f + (float)(rng.NextDouble() * 5.0f);
                float tipY = 14.5f + (float)(rng.NextDouble() * 2.2f);
                Vector3 cEnd = new Vector3(Mathf.Cos(ang) * reach, tipY, Mathf.Sin(ang) * reach);

                float phase = i * 1.15f;
                AddGnarledBranch(cStart, cEnd, 2.6f, 1.72f, 0.78f, 18, phase, vineAnchors, lanternAnchors, true, true);

                // 2 nhánh phụ tỏa rộng đỡ vành ngoài tầng 1
                float[] forkRatios = { 0.45f, 0.70f };
                float[] forkSign = { -1f, 1f };
                for (int f = 0; f < 2; f++)
                {
                    Vector3 fStart = EvalBranchPoint(cStart, cEnd, 2.6f, phase, forkRatios[f]);
                    float fAng = ang + forkSign[f] * (36f * Mathf.Deg2Rad);
                    float fLen = 7.8f + (float)(rng.NextDouble() * 2.6f);
                    Vector3 fEnd = fStart + new Vector3(Mathf.Cos(fAng) * fLen, 1.2f, Mathf.Sin(fAng) * fLen);
                    AddGnarledBranch(fStart, fEnd, 0.9f, 1.02f, 0.54f, 9, phase + f * 1.4f, vineAnchors, lanternAnchors, true, true);
                }
            }

            // TẦNG 2 (TÁCH LỚP RÕ — 6 Đại Cành vươn 15.5..19.5m, y = 22.8..24.8m — cách tầng 1 ~7m lộ khung cành tuyệt đẹp!)
            for (int i = 0; i < 6; i++)
            {
                float deg = i * 60f + 35f + (float)(rng.NextDouble() * 6.0 - 3.0);
                float ang = deg * Mathf.Deg2Rad;
                Vector3 cStart = Vector3.Lerp(ySplitBase, majorForkTips[i % 3], 0.72f);
                float reach = 15.5f + (float)(rng.NextDouble() * 4.0f);
                float tipY = 22.8f + (float)(rng.NextDouble() * 2.0f);
                Vector3 cEnd = new Vector3(Mathf.Cos(ang) * reach, tipY, Mathf.Sin(ang) * reach);

                float phase = i * 1.35f + 2.2f;
                AddGnarledBranch(cStart, cEnd, 2.0f, 1.32f, 0.64f, 14, phase, vineAnchors, lanternAnchors, true, true);
            }

            // TẦNG 3 (VƯƠNG MIỆN ĐỈNH — 4 Cành ngọn vươn 6.5..9.5m, y = 29.8..32.0m — cách tầng 2 ~6m!)
            for (int i = 0; i < 4; i++)
            {
                float ang = (i * 90f + 20f) * Mathf.Deg2Rad;
                Vector3 cStart = majorForkTips[i % 3];
                Vector3 crownTip = new Vector3(Mathf.Cos(ang) * 8.2f, 30.2f + (i % 2) * 1.4f, Mathf.Sin(ang) * 8.2f);
                AddGnarledBranch(cStart, crownTip, 1.1f, 1.10f, 0.58f, 10, 0.7f + i, vineAnchors, lanternAnchors, false, false);
            }

            // 5. Tán Hoa Anh Đào Dạng Mây Dẹt 3 Tầng Phân Lớp Rõ Rệt (đường kính ~64–68m, chuẩn ảnh concept!)
            // Lưu trữ Vector4(cx, cy, cz, radiusXZ) — dùng tỉ lệ dẹt flatScaleY = 0.27f để mỗi tầng là một đĩa mây hoa rộng thanh thoát!
            var canopyClusters = new List<Vector4>();

            // Tầng 1 — Vành Mây Hoa Cực Đại (18 cụm dẹt, r = 15..27m, y = 16.4..17.8m -> phủ rộng ~66m!)
            for (int i = 0; i < 18; i++)
            {
                float ang = (i * (360f / 18f) + 6f) * Mathf.Deg2Rad;
                float r = (i % 2 == 0) ? 24.5f + (i % 3) * 1.4f : 16.5f + (i % 3) * 1.3f;
                float cy = 16.5f + (i % 3) * 0.55f;
                float rad = (i % 2 == 0) ? 6.8f + (i % 3) * 0.5f : 6.2f + (i % 2) * 0.6f;
                canopyClusters.Add(new Vector4(Mathf.Cos(ang) * r, cy, Mathf.Sin(ang) * r, rad));
            }

            // Tầng 2 — Tầng Mây Hoa Trung Tâm (12 cụm dẹt, r = 9.5..17.5m, y = 24.4..25.6m — tách biệt rõ với tầng 1!)
            for (int i = 0; i < 12; i++)
            {
                float ang = (i * 30f + 15f) * Mathf.Deg2Rad;
                float r = (i % 2 == 0) ? 15.8f + (i % 3) * 1.1f : 10.2f + (i % 2) * 1.2f;
                float cy = 24.4f + (i % 3) * 0.50f;
                float rad = 5.8f + (i % 2) * 0.8f;
                canopyClusters.Add(new Vector4(Mathf.Cos(ang) * r, cy, Mathf.Sin(ang) * r, rad));
            }

            // Tầng 3 — Vương Miện Đỉnh (6 cụm dẹt, r = 0..8.8m, y = 31.4..32.8m — nổi bật vươn cao thanh thoát!)
            canopyClusters.Add(new Vector4(0.0f, 32.8f, 0.0f, 7.4f));
            for (int i = 0; i < 5; i++)
            {
                float ang = (i * 72f + 18f) * Mathf.Deg2Rad;
                float r = 6.8f + (i % 2) * 1.4f;
                canopyClusters.Add(new Vector4(Mathf.Cos(ang) * r, 31.3f + (i % 2) * 0.6f, Mathf.Sin(ang) * r, 5.6f + (i % 2) * 0.6f));
            }

            const float step = 1.62f;
            const float flatScaleY = 0.27f; // Tỉ lệ mây dẹt phân tầng rõ rệt (chuẩn ảnh concept, không còn cục tròn phồng!)
            var placedBlossoms = new HashSet<Vector3Int>();
            foreach (var c in canopyClusters)
            {
                int rSteps = Mathf.CeilToInt(c.w / step);
                int ySteps = Mathf.Max(1, Mathf.CeilToInt((c.w * flatScaleY) / step));
                for (int ix = -rSteps; ix <= rSteps; ix++)
                {
                    for (int iy = -ySteps; iy <= ySteps; iy++)
                    {
                        for (int iz = -rSteps; iz <= rSteps; iz++)
                        {
                            float lx = ix * step;
                            float ly = iy * step;
                            float lz = iz * step;
                            float halfH = Mathf.Max(1.1f, c.w * flatScaleY);
                            float norm = (lx * lx + lz * lz) / (c.w * c.w) + (ly * ly) / (halfH * halfH);
                            float n = Mathf.PerlinNoise((c.x + lx) * 0.22f + 3f, (c.z + lz) * 0.22f + (c.y + ly) * 0.24f);
                            if (norm > 0.66f + n * 0.44f) continue;

                            Vector3 worldP = new Vector3(c.x + lx, c.y + ly, c.z + lz);
                            Vector3Int key = new Vector3Int(Mathf.RoundToInt(worldP.x / step), Mathf.RoundToInt(worldP.y / step), Mathf.RoundToInt(worldP.z / step));
                            if (!placedBlossoms.Add(key)) continue;

                            BlockType blossomMat;
                            double roll = rng.NextDouble();
                            bool isUnderside = (iy <= -ySteps) || (ly < -halfH * 0.28f);
                            bool isSunlit = (iy >= ySteps) || (ly > halfH * 0.22f) || (worldP.y >= 31.8f);

                            if (isUnderside)
                                blossomMat = roll < 0.72 ? BlockType.SakuraLeafDeep : BlockType.SakuraLeaf;
                            else if (isSunlit)
                                blossomMat = roll < 0.78 ? BlockType.SakuraLeafLight : BlockType.SakuraLeaf;
                            else
                                blossomMat = roll < 0.56 ? BlockType.SakuraLeaf : (roll < 0.84 ? BlockType.SakuraLeafLight : BlockType.SakuraLeafDeep);

                            AddExtraWorldBox(blossomMat, worldP, Quaternion.identity, new Vector3(step * 1.04f, step * 0.88f, step * 1.04f));

                            // Rìa ngoài thêm cụm hoa mảnh bồng bềnh tự nhiên
                            if (norm > 0.66f && rng.NextDouble() < 0.16)
                            {
                                float tuftScale = 0.78f + (float)(rng.NextDouble() * 0.30f);
                                Vector3 tuftOffset = new Vector3(
                                    (float)(rng.NextDouble() - 0.5) * 0.9f,
                                    (float)(rng.NextDouble() - 0.5) * 0.4f,
                                    (float)(rng.NextDouble() - 0.5) * 0.9f);
                                AddExtraWorldBox(isSunlit ? BlockType.SakuraLeafLight : blossomMat,
                                    worldP + tuftOffset, Quaternion.identity, Vector3.one * tuftScale);
                            }
                        }
                    }
                }
            }

            // 6. Đã gỡ bỏ hoàn toàn các dải dây hoa & dây rêu rủ nham nhở dưới gầm tán để không gian dưới Cây Đại Thụ sạch thoáng, nổi bật khung cành & đèn lồng!

            // 7. 28 Đèn Lồng Vàng Ấm Treo Lộ Rõ Dưới Các Vòm Cành Tầng 1 & Tầng 2
            int lanternsPlaced = 0;
            for (int i = 0; i < lanternAnchors.Count && lanternsPlaced < 28; i++)
            {
                float drop = 2.8f + ((lanternsPlaced * 5 + rng.Next(3)) % 7) * 0.52f;
                AddHangingSakuraLantern(lanternAnchors[i], drop);
                lanternsPlaced++;
            }

            // 8. Hàng rào gỗ mộc kèm đèn lồng ở 4 góc chéo tiền cảnh (r = 22.5m, chừa thông thoáng 4 trục đường N/S/E/W)
            float[,] fenceArcs = { { 34f, 56f }, { 124f, 146f }, { 214f, 236f }, { 304f, 326f } };
            for (int q = 0; q < 4; q++)
            {
                float startDeg = fenceArcs[q, 0];
                float endDeg = fenceArcs[q, 1];
                int posts = 5;
                Vector3 prevPost = Vector3.zero;
                for (int p = 0; p < posts; p++)
                {
                    float deg = Mathf.Lerp(startDeg, endDeg, p / (float)(posts - 1));
                    float rad = deg * Mathf.Deg2Rad;
                    Vector3 postFloor = new Vector3(Mathf.Cos(rad) * 22.5f, 0.5f, Mathf.Sin(rad) * 22.5f);
                    AddExtraWorldBox(BlockType.WoodDark, postFloor + new Vector3(0f, 0.75f, 0f),
                        Quaternion.identity, new Vector3(0.42f, 1.50f, 0.42f));

                    if (p == 0 || p == posts - 1)
                    {
                        AddExtraWorldBox(BlockType.LanternGlow, postFloor + new Vector3(0f, 1.84f, 0f),
                            Quaternion.identity, new Vector3(0.62f, 0.68f, 0.62f));
                        AddExtraWorldBox(BlockType.WoodDark, postFloor + new Vector3(0f, 2.25f, 0f),
                            Quaternion.identity, new Vector3(0.80f, 0.14f, 0.80f));
                    }

                    if (p > 0)
                    {
                        Vector3 diff = postFloor - prevPost;
                        Vector3 mid = (prevPost + postFloor) * 0.5f;
                        Quaternion railRot = Quaternion.LookRotation(diff.normalized, Vector3.up);
                        float railLen = diff.magnitude + 0.25f;
                        AddExtraWorldBox(BlockType.Wood, mid + new Vector3(0f, 0.55f, 0f), railRot, new Vector3(0.20f, 0.20f, railLen));
                        AddExtraWorldBox(BlockType.Wood, mid + new Vector3(0f, 1.12f, 0f), railRot, new Vector3(0.20f, 0.20f, railLen));
                    }
                    prevPost = postFloor;
                }
            }

            // 9. 8 trụ đèn lồng quanh chu vi Quảng trường (bỏ 4 hướng chính Đông/Tây/Nam/Bắc i % 3 == 0 để không chắn giữa lối vào 4 cổng Torii!)
            for (int i = 0; i < 12; i++)
            {
                if (i % 3 == 0) continue;
                float ang = i * 30f * Mathf.Deg2Rad;
                int lx = Mathf.RoundToInt(Mathf.Cos(ang) * 18f);
                int lz = Mathf.RoundToInt(Mathf.Sin(ang) * 18f);
                int groundY = GetSurfaceY(lx, lz);
                int baseY = Mathf.Max(groundY, 0);
                for (int fy = groundY + 1; fy <= baseY + 1; fy++)
                    SetCell(lx, fy, lz, BlockType.Stone);
                SetCell(lx, baseY + 2, lz, BlockType.WoodDark);
                SetCell(lx, baseY + 3, lz, BlockType.WoodDark);
                SetCell(lx, baseY + 4, lz, BlockType.LanternGlow);
            }
        }

        private Vector3 EvalBranchPoint(Vector3 start, Vector3 end, float arch, float wigglePhase, float r)
        {
            Vector3 dirXZ = new Vector3(end.x - start.x, 0f, end.z - start.z);
            if (dirXZ.sqrMagnitude < 0.001f) dirXZ = Vector3.right;
            dirXZ.Normalize();
            Vector3 perpXZ = new Vector3(-dirXZ.z, 0f, dirXZ.x);

            Vector3 p = Vector3.Lerp(start, end, r);
            p.y += Mathf.Sin(r * Mathf.PI) * arch;
            p += perpXZ * (Mathf.Sin(r * Mathf.PI * 2.0f + wigglePhase) * 0.75f * Mathf.Sin(r * Mathf.PI));
            return p;
        }

        private void AddGnarledBranch(Vector3 start, Vector3 end, float arch, float startThick, float endThick, int steps,
            float wigglePhase, List<Vector3> vineAnchors, List<Vector3> lanternAnchors, bool recordLanterns, bool recordVines)
        {
            for (int s = 0; s <= steps; s++)
            {
                float r = s / (float)steps;
                Vector3 p = EvalBranchPoint(start, end, arch, wigglePhase, r);
                float thick = Mathf.Lerp(startThick, endThick, r);
                AddExtraWorldBox((s & 1) == 0 ? BlockType.WoodDark : BlockType.Wood, p, Quaternion.identity, Vector3.one * thick);

                if (recordVines && r >= 0.35f && (s & 1) == 0)
                    vineAnchors.Add(p + Vector3.down * (thick * 0.45f));
            }

            if (recordLanterns)
            {
                float tInner = Mathf.Lerp(startThick, endThick, 0.52f);
                float tOuter = Mathf.Lerp(startThick, endThick, 0.84f);
                lanternAnchors.Add(EvalBranchPoint(start, end, arch, wigglePhase, 0.52f) + Vector3.down * (tInner * 0.5f));
                lanternAnchors.Add(EvalBranchPoint(start, end, arch, wigglePhase, 0.84f) + Vector3.down * (tOuter * 0.5f));
            }
        }

        private void AddWeepingSakuraVine(Vector3 topPos, float rawLength, System.Random rng)
        {
            float minY = (topPos.x * topPos.x + topPos.z * topPos.z < 72f) ? 6.2f : 5.5f;
            float length = Mathf.Clamp(rawLength, 2.2f, Mathf.Max(2.2f, topPos.y - minY));
            float stepY = 0.62f;
            int count = Mathf.Max(4, Mathf.RoundToInt(length / stepY));
            float phase = (float)(rng.NextDouble() * Mathf.PI * 2f);

            for (int k = 0; k <= count; k++)
            {
                float u = k / (float)count;
                float swayX = Mathf.Sin(u * 4.5f + phase) * 0.16f;
                float swayZ = Mathf.Cos(u * 4.0f + phase) * 0.16f;
                Vector3 pos = new Vector3(topPos.x + swayX, topPos.y - k * stepY, topPos.z + swayZ);

                float size;
                BlockType bt;
                if (u < 0.25f)
                {
                    size = 0.78f + (float)(rng.NextDouble() * 0.24f);
                    bt = rng.NextDouble() < 0.45 ? BlockType.SakuraLeafDeep : BlockType.SakuraLeaf;
                    if (rng.NextDouble() < 0.45)
                    {
                        Vector3 side = new Vector3((rng.Next(2) == 0 ? 1f : -1f) * 0.40f, -0.15f, (rng.Next(2) == 0 ? 1f : -1f) * 0.40f);
                        AddExtraWorldBox(rng.Next(2) == 0 ? BlockType.SakuraLeaf : BlockType.SakuraLeafLight,
                            pos + side, Quaternion.identity, Vector3.one * (size * 0.68f));
                    }
                }
                else if (u < 0.75f)
                {
                    size = Mathf.Lerp(0.68f, 0.48f, (u - 0.25f) / 0.50f);
                    int r = rng.Next(10);
                    bt = r < 5 ? BlockType.SakuraLeaf : (r < 8 ? BlockType.SakuraLeafLight : BlockType.SakuraLeafDeep);
                }
                else
                {
                    size = Mathf.Lerp(0.44f, 0.30f, (u - 0.75f) / 0.25f);
                    bt = k == count ? BlockType.SakuraLeafLight : (rng.Next(3) == 0 ? BlockType.SakuraLeafDeep : BlockType.SakuraLeaf);
                }

                AddExtraWorldBox(bt, pos, Quaternion.identity, new Vector3(size, stepY * 1.12f, size));
            }
        }

        private void AddHangingGreenVine(Vector3 topPos, float rawLength, System.Random rng)
        {
            float minY = (topPos.x * topPos.x + topPos.z * topPos.z < 72f) ? 6.4f : 5.8f;
            float length = Mathf.Clamp(rawLength, 2.0f, Mathf.Max(2.0f, topPos.y - minY));
            float stepY = 0.60f;
            int count = Mathf.Max(4, Mathf.RoundToInt(length / stepY));
            float phase = (float)(rng.NextDouble() * Mathf.PI * 2f);

            for (int k = 0; k <= count; k++)
            {
                float u = k / (float)count;
                float swayX = Mathf.Sin(u * 5.2f + phase) * 0.14f;
                float swayZ = Mathf.Cos(u * 4.8f + phase) * 0.14f;
                float w = Mathf.Lerp(0.34f, 0.22f, u);
                Vector3 pos = new Vector3(topPos.x + swayX, topPos.y - k * stepY, topPos.z + swayZ);

                AddExtraWorldBox(BlockType.VineGreen, pos, Quaternion.identity, new Vector3(w, stepY * 1.10f, w));
                if (k % 3 == 1 && k < count)
                {
                    Vector3 budOffset = new Vector3(swayX >= 0f ? 0.18f : -0.18f, 0f, swayZ >= 0f ? 0.18f : -0.18f);
                    AddExtraWorldBox(BlockType.VineGreen, pos + budOffset, Quaternion.identity, Vector3.one * 0.40f);
                }
            }
        }

        private void AddGroundSakuraLantern(Vector3 baseTopPos)
        {
            AddExtraWorldBox(BlockType.StoneDark, baseTopPos + new Vector3(0f, -0.45f, 0f), Quaternion.identity, new Vector3(0.92f, 0.90f, 0.92f));
            AddExtraWorldBox(BlockType.StoneDark, baseTopPos + new Vector3(0f, 0.50f, 0f), Quaternion.identity, new Vector3(0.90f, 1.00f, 0.90f));
            AddExtraWorldBox(BlockType.WoodDark, baseTopPos + new Vector3(0f, 1.50f, 0f), Quaternion.identity, new Vector3(0.55f, 1.00f, 0.55f));
            AddExtraWorldBox(BlockType.LanternGlow, baseTopPos + new Vector3(0f, 2.36f, 0f), Quaternion.identity, new Vector3(0.68f, 0.72f, 0.68f));
            AddExtraWorldBox(BlockType.WoodDark, baseTopPos + new Vector3(0f, 2.80f, 0f), Quaternion.identity, new Vector3(0.88f, 0.16f, 0.88f));
        }

        private void AddHangingSakuraLantern(Vector3 topAnchor, float rawChainLength)
        {
            float maxChain = Mathf.Max(1.2f, topAnchor.y - 6.40f);
            float chainLength = Mathf.Clamp(rawChainLength, 1.2f, maxChain);

            AddExtraWorldBox(BlockType.WoodDark, topAnchor + Vector3.down * (chainLength * 0.5f), Quaternion.identity, new Vector3(0.14f, chainLength, 0.14f));
            Vector3 lanternPos = topAnchor + Vector3.down * (chainLength + 0.60f);
            AddExtraWorldBox(BlockType.WoodDark, lanternPos + Vector3.up * 0.58f, Quaternion.identity, new Vector3(0.92f, 0.16f, 0.92f));
            AddExtraWorldBox(BlockType.LanternGlow, lanternPos, Quaternion.identity, new Vector3(0.72f, 1.05f, 0.72f));
            AddExtraWorldBox(BlockType.WoodDark, lanternPos + Vector3.down * 0.58f, Quaternion.identity, new Vector3(0.84f, 0.16f, 0.84f));
            AddExtraWorldBox(BlockType.WoodDark, lanternPos + Vector3.down * 0.78f, Quaternion.identity, new Vector3(0.20f, 0.28f, 0.20f));
        }

        private void BuildNorthWestSnowMountainsAndDragonCave()
        {
            // Khu Núi & Hang Tuyết 100 x 100 m phía Bắc - Tây Bắc (ô cx: -85..-10, cz: +45..+112 => -170m..-20m, +90m..+224m)
            Vector3[] peaks = {
                new Vector3(-56, 48, 82),
                new Vector3(-34, 42, 88),
                new Vector3(-74, 38, 70),
                new Vector3(-20, 32, 76),
                new Vector3(-48, 36, 98)
            };

            for (int cx = -90; cx <= -8; cx++)
            {
                for (int cz = 42; cz <= 112; cz++)
                {
                    if (!_isInsideIsland[Mathf.Clamp(cx + gridHalfSize, 0, _sizeX - 1), Mathf.Clamp(cz + gridHalfSize, 0, _sizeZ - 1)])
                        continue;

                    float maxH = 0f;
                    foreach (var p in peaks)
                    {
                        float d = Vector2.Distance(new Vector2(cx, cz), new Vector2(p.x, p.z));
                        float h = p.y - d * 1.15f + Mathf.PerlinNoise(cx * 0.14f, cz * 0.14f) * 8.0f;
                        if (h > maxH) maxH = h;
                    }

                    int topH = Mathf.Min(Mathf.RoundToInt(maxH), MaxY);
                    if (topH <= 6) continue;

                    // Đảm bảo nóc đá phía trên Hang Boss Rồng đủ cao và dày khi nâng vòm hang lên cao hơn
                    bool overDragonCave = cx >= -56 && cx <= -42 && cz >= 45 && cz <= 70;
                    if (overDragonCave)
                        topH = Mathf.Min(Mathf.Max(topH, 30), MaxY);

                    int baseY = Mathf.Max(GetSurfaceY(cx, cz), 2);
                    MarkBlocked(cx, cz, 0);

                    for (int y = baseY; y <= topH; y++)
                    {
                        // Khoét cổng Hang Boss Rồng khổng lồ (rộng 20m, vòm cong cao 18m: y=7..25) ở chân núi tuyết
                        int caveDx = Mathf.Abs(cx + 49);
                        int caveArchTop = 25 - Mathf.RoundToInt(caveDx * caveDx * 0.28f);
                        bool inCave = caveDx <= 5 && cz >= 46 && cz <= 68 &&
                                      y >= 7 && y <= caveArchTop;
                        if (inCave)
                        {
                            SetCell(cx, y, cz, BlockType.Air);
                            continue;
                        }

                        BlockType bt;
                        if (y >= 24 || (y >= 18 && Mathf.PerlinNoise(cx * 0.25f, cz * 0.25f) > 0.40f))
                            bt = BlockType.Snow;
                        else if (y == topH && y < 16)
                            bt = BlockType.Grass;
                        else
                            bt = (((cx + y) & 3) == 0) ? BlockType.StoneDark : BlockType.Stone;

                        SetCell(cx, y, cz, bt);
                    }
                }
            }

            // Ánh sáng xanh băng & đèn đuốc trong Hang Núi Tuyết (Hang Sư Phụ Võ Đạo) + Bậc thang đá rộng dẫn lên cửa hang!
            for (int cx = -52; cx <= -46; cx += 2)
                SetCell(cx, 7, 62, BlockType.LanternGlow);
            for (int cx = -54; cx <= -44; cx++)
            {
                int dx = Mathf.Abs(cx + 49);
                int archY = 23 - Mathf.RoundToInt(dx * dx * 0.28f);
                if (archY >= 8)
                    SetCell(cx, archY, 46, BlockType.WaterFoam); // Viền băng tuyết phát sáng nhẹ quanh vòm cổng hang
            }
            SetCell(-55, 11, 46, BlockType.LanternGlow);
            SetCell(-43, 11, 46, BlockType.LanternGlow);

            // Bậc thang đá rộng dẫn êm từ chân núi lên thẳng nền Hang Núi Tuyết (cz = 38..46, y = 3..7)
            for (int cz = 38; cz <= 46; cz++)
            {
                int stepY = Mathf.Clamp(3 + (cz - 38) / 2, 3, 7);
                for (int cx = -53; cx <= -45; cx++)
                {
                    MarkBlocked(cx, cz, 0);
                    for (int y = 2; y <= stepY; y++)
                        SetCell(cx, y, cz, (cx == -53 || cx == -45) ? BlockType.StoneDark : BlockType.StoneLight);
                    for (int y = stepY + 1; y <= stepY + 6; y++)
                        SetCell(cx, y, cz, BlockType.Air);
                }
                if ((cz & 1) == 0)
                {
                    SetCell(-53, stepY + 1, cz, BlockType.LanternGlow);
                    SetCell(-45, stepY + 1, cz, BlockType.LanternGlow);
                }
            }
        }

        private void BuildNorthEastBossZoneAndStoneArch()
        {
            // Khu Quái Mạnh / Boss 100 x 100 m (quanh X:+40..+160m, Z:+80..+190m => cx:+20..+80, cz:+40..+95)
            // Điểm nhấn 1: Núi Vòm Đá Khổng Lồ có lỗ tròn xuyên tâm + Thác nước đổ qua vòm (cx = 28, cz = 84 => 56m, 168m)
            int ax = 28, az = 84;
            for (int cx = ax - 18; cx <= ax + 18; cx++)
            {
                for (int cz = az - 7; cz <= az + 7; cz++)
                {
                    float dx = cx - ax;
                    float dz = cz - az;
                    int maxH = Mathf.RoundToInt(38f - Mathf.Abs(dx) * 1.45f - Mathf.Abs(dz) * 2.2f + Mathf.PerlinNoise(cx * 0.18f, cz * 0.18f) * 4.5f);
                    if (maxH <= 6) continue;

                    MarkBlocked(cx, cz, 0);
                    for (int y = 5; y <= maxH; y++)
                    {
                        float holeDist = Mathf.Sqrt(dx * dx * 1.3f + (y - 21f) * (y - 21f));
                        if (holeDist < 7.8f)
                        {
                            SetCell(cx, y, cz, BlockType.Air);
                            continue;
                        }

                        BlockType bt = (y == maxH) ? BlockType.Grass :
                                       (((cx + y + cz) & 3) == 0 ? BlockType.StoneDark : BlockType.Stone);
                        SetCell(cx, y, cz, bt);
                    }
                }
            }

            // Thác nước đổ xuyên qua giữa Vòm Đá
            for (int y = 3; y <= 21; y++)
            {
                for (int wx = ax - 2; wx <= ax + 2; wx++)
                    SetCell(wx, y, az - 2, y <= 5 ? BlockType.WaterFoam : BlockType.Water);
            }

            // Điểm nhấn 2: Đấu trường Hắc Long siêu rộng (bán kính 24 ô ~ 96m, đường kính ~192m) để Boss Rồng 1:1 thoải mái đáp đất, đi bộ & tung hết mọi animation!
            int bx = 46, bz = 58;
            MarkBlocked(bx, bz, 30);
            int by = Mathf.Max(GetSurfaceY(bx, bz), 6);
            for (int dx = -24; dx <= 24; dx++)
            {
                for (int dz = -24; dz <= 24; dz++)
                {
                    float r = Mathf.Sqrt(dx * dx + dz * dz);
                    if (r > 24.2f) continue;
                    // Nền đá nâng cao vững chắc
                    for (int y = by - 3; y < by; y++)
                        SetCell(bx + dx, y, bz + dz, BlockType.StoneDark);

                    BlockType floorBt = r > 22.6f
                        ? BlockType.StoneDark
                        : ((r > 16.4f && r < 17.6f) || (r > 8.2f && r < 9.1f))
                            ? BlockType.CrystalPurple
                            : (((dx + dz) & 1) == 0 ? BlockType.StoneLight : BlockType.Stone);
                    SetCell(bx + dx, by, bz + dz, floorBt);
                    for (int cy = by + 1; cy <= by + 24; cy++)
                        SetCell(bx + dx, cy, bz + dz, BlockType.Air);
                }
            }

            // Bậc thang đá rộng phía Tây Nam dẫn lên Đấu trường Hắc Long
            for (int step = 0; step < 6; step++)
            {
                int sy = by - step;
                int sz = bz - 24 - step;
                for (int sx = bx - 5; sx <= bx + 5; sx++)
                {
                    SetCell(sx, sy, sz, (sx == bx - 5 || sx == bx + 5) ? BlockType.StoneDark : BlockType.StoneLight);
                    for (int cy = sy + 1; cy <= sy + 10; cy++)
                        SetCell(sx, cy, sz, BlockType.Air);
                }
            }

            // 8 Trụ Tinh Thể Tím phát sáng khổng lồ xếp đều sát rìa ngoài Đấu trường (r = 22.5 ô) để không cản cánh Rồng
            for (int i = 0; i < 8; i++)
            {
                float ang = (i * 45f + 22.5f) * Mathf.Deg2Rad;
                int px = bx + Mathf.RoundToInt(Mathf.Cos(ang) * 22.5f);
                int pz = bz + Mathf.RoundToInt(Mathf.Sin(ang) * 22.5f);
                for (int py = 1; py <= 11; py++)
                {
                    BlockType pBt = py <= 2 ? BlockType.StoneDark : (py == 11 ? BlockType.LanternGlow : BlockType.CrystalPurple);
                    SetCell(px, by + py, pz, pBt);
                }
            }

            // Cổng Vòm Đá Cổ khổng lồ ở rìa Đông Bắc của Đấu trường
            int gateX = bx + 16, gateZ = bz + 16;
            for (int gy = 1; gy <= 14; gy++)
            {
                SetCell(gateX - 4, by + gy, gateZ, BlockType.StoneDark);
                SetCell(gateX + 4, by + gy, gateZ, BlockType.StoneDark);
            }
            for (int gx = gateX - 5; gx <= gateX + 5; gx++)
            {
                SetCell(gx, by + 14, gateZ, BlockType.StoneLight);
                SetCell(gx, by + 15, gateZ, BlockType.StoneDark);
            }
        }

        private void BuildEastWindmillTowerAndSouthEastCave()
        {
            // 1. Cối xay gió trên cao nguyên Đông (cx = 82, cz = 22 => 164m, 44m)
            int mx = 82, mz = 22;
            int my = Mathf.Max(GetSurfaceY(mx, mz), 5) + 1;
            MarkBlocked(mx, mz, 7);
            for (int y = 0; y < 14; y++)
            {
                int r = (y < 6) ? 2 : 1;
                for (int dx = -r; dx <= r; dx++)
                    for (int dz = -r; dz <= r; dz++)
                        if (Mathf.Abs(dx) + Mathf.Abs(dz) <= r + 1)
                            SetCell(mx + dx, my + y, mz + dz, y < 5 ? BlockType.Stone : (y % 2 == 0 ? BlockType.Wood : BlockType.WoodDark));
            }
            SetCell(mx, my + 14, mz, BlockType.RoofTile);

            Vector3 hubWorld = new Vector3(mx * cellSizeXZ - 5.2f, my + 10.5f, mz * cellSizeXZ);
            for (int i = 0; i < 4; i++)
            {
                Quaternion rot = Quaternion.Euler(0, 0, i * 90f + 22f);
                AddExtraWorldBox(BlockType.SailWhite, hubWorld + rot * new Vector3(0, 5.5f, 0), rot, new Vector3(0.75f, 9.5f, 2.2f));
            }

            // 2. Tháp canh đá cổ trên đỉnh núi xa Đông Bắc (cx = 92, cz = 60 => 184m, 120m)
            int tx = 92, tz = 60;
            int ty = Mathf.Max(GetSurfaceY(tx, tz), 6) + 1;
            MarkBlocked(tx, tz, 8);
            for (int y = 0; y < 20; y++)
            {
                for (int dx = -2; dx <= 2; dx++)
                    for (int dz = -2; dz <= 2; dz++)
                        if (Mathf.Abs(dx) == 2 || Mathf.Abs(dz) == 2 || y == 19)
                            SetCell(tx + dx, ty + y, tz + dz, y >= 18 ? BlockType.StoneLight : BlockType.Stone);
            }
            SetCell(tx, ty + 20, tz, BlockType.LanternGlow);

            // 3. Hang Đá Lửa phía Đông Nam (cx = 67, cz = -38 => 134m, -76m) — vòm hang cao 13m hùng vĩ
            int rx = 67, rz = -38;
            int ry = Mathf.Max(GetSurfaceY(rx, rz), 4);
            MarkBlocked(rx, rz, 12);
            for (int cx = rx - 11; cx <= rx + 11; cx++)
            {
                for (int cz = rz - 8; cz <= rz + 9; cz++)
                {
                    float d = Vector2.Distance(new Vector2(cx - rx, cz - rz), Vector2.zero);
                    int h = Mathf.RoundToInt(21f - d * 0.95f);
                    if (h <= 0) continue;
                    int caveDx = Mathf.Abs(cx - rx);
                    int caveArchTop = ry + 13 - Mathf.RoundToInt(caveDx * caveDx * 0.45f);
                    for (int y = ry - 2; y <= ry + h; y++)
                    {
                        bool inCave = caveDx <= 4 && cz <= rz + 4 && y >= ry && y <= caveArchTop;
                        if (inCave)
                        {
                            SetCell(cx, y, cz, BlockType.Air);
                            continue;
                        }
                        SetCell(cx, y, cz, y == ry + h ? BlockType.RedMesa : (((cx + y) & 3) == 0 ? BlockType.StoneDark : BlockType.Stone));
                    }
                }
            }
            SetCell(rx, ry + 1, rz + 2, BlockType.CaveFireGlow);
            SetCell(rx - 2, ry + 1, rz, BlockType.CaveFireGlow);
            SetCell(rx + 2, ry + 1, rz, BlockType.CaveFireGlow);
            SetCell(rx - 5, ry + 3, rz - 6, BlockType.LanternGlow);
            SetCell(rx + 5, ry + 3, rz - 6, BlockType.LanternGlow);

            // Vùng Đá Hắc Diện + Khe Dung Nham rực lửa trải dài phía trước Hang Thợ Rèn (chuẩn ảnh concept góc Đông Nam!)
            for (int cx = rx - 16; cx <= rx + 14; cx++)
            {
                for (int cz = rz - 18; cz <= rz - 5; cz++)
                {
                    float dist = Vector2.Distance(new Vector2(cx - rx, cz - (rz - 10)), Vector2.zero);
                    if (dist > 16f) continue;
                    int sy = GetSurfaceY(cx, cz);
                    if (sy < 1) continue;
                    float crack = Mathf.PerlinNoise(cx * 0.24f + 7.3f, cz * 0.24f + 3.1f);
                    BlockType lavaBt = (crack > 0.64f && dist < 13.5f) ? BlockType.CaveFireGlow : BlockType.StoneDark;
                    SetCell(cx, sy, cz, lavaBt);
                }
            }
        }

        private void BuildBridgesAndGazebos()
        {
            // 6 cây cầu gỗ rộng (10m ngang = 5 ô) nối liền các khu vực qua hồ và sông
            BuildVoxelBridge(7, -88, -74, true);      // 1. Cầu lối vào Nam
            BuildVoxelBridge(-32, -44, -30, true);    // 2. Cầu qua Hồ bên trái
            BuildVoxelBridge(12, -46, -32, true);     // 3. Cầu qua Hồ bên phải
            BuildVoxelBridge(48, -28, -14, true);     // 4. Cầu nhánh sông Đông
            BuildVoxelBridge(-34, -4, 10, false);     // 5. Cầu bắc ngang sông Tây
            BuildVoxelBridge(-44, 18, 32, true);      // 6. Cầu dẫn lên Núi Tuyết

            // 3 Đình gỗ mái ngói đèn lồng (Safe Zone & Trạm nghỉ)
            BuildGazebo(36, -46);   // Đình khu Nam-Đông Nam
            BuildGazebo(24, 4);     // Đình cạnh Quảng trường
            BuildGazebo(-64, -18);  // Chòi gỗ trong Rừng Quái phía Tây
        }

        private void BuildVoxelBridge(int cx, int startC, int endC, bool alongZ)
        {
            for (int c = startC; c <= endC; c++)
            {
                int mid = (startC + endC) / 2;
                int distMid = Mathf.Abs(c - mid);
                int halfLen = (endC - startC) / 2;
                int archY = (distMid <= halfLen / 2) ? 2 : 1;

                for (int w = -2; w <= 2; w++)
                {
                    int x = alongZ ? cx + w : c;
                    int z = alongZ ? c : cx + w;
                    SetCell(x, archY, z, BlockType.Wood);
                    MarkBlocked(x, z, 2);
                }
                if (c == startC || c == endC)
                {
                    int lx = alongZ ? cx - 2 : c;
                    int lz = alongZ ? c : cx - 2;
                    int rx = alongZ ? cx + 2 : c;
                    int rz = alongZ ? c : cx + 2;
                    SetCell(lx, archY + 1, lz, BlockType.WoodDark);
                    SetCell(lx, archY + 2, lz, BlockType.LanternGlow);
                    SetCell(rx, archY + 1, rz, BlockType.WoodDark);
                    SetCell(rx, archY + 2, rz, BlockType.LanternGlow);
                }
                else if (c % 2 == 0)
                {
                    SetCell(alongZ ? cx - 2 : c, archY + 1, alongZ ? c : cx - 2, BlockType.WoodDark);
                    SetCell(alongZ ? cx + 2 : c, archY + 1, alongZ ? c : cx + 2, BlockType.WoodDark);
                }
            }
        }

        private void BuildGazebo(int gx, int gz)
        {
            int by = Mathf.Max(GetSurfaceY(gx, gz), 0) + 1;
            MarkBlocked(gx, gz, 5);
            for (int x = -2; x <= 2; x++)
                for (int z = -2; z <= 2; z++)
                    SetCell(gx + x, by, gz + z, BlockType.Wood);

            for (int y = 1; y <= 3; y++)
            {
                SetCell(gx - 2, by + y, gz - 2, BlockType.WoodDark);
                SetCell(gx + 2, by + y, gz - 2, BlockType.WoodDark);
                SetCell(gx - 2, by + y, gz + 2, BlockType.WoodDark);
                SetCell(gx + 2, by + y, gz + 2, BlockType.WoodDark);
            }
            for (int x = -3; x <= 3; x++)
                for (int z = -3; z <= 3; z++)
                    if (Mathf.Abs(x) + Mathf.Abs(z) <= 5)
                        SetCell(gx + x, by + 4, gz + z, BlockType.RoofTile);
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                    SetCell(gx + x, by + 5, gz + z, BlockType.RoofTile);

            SetCell(gx, by + 3, gz, BlockType.LanternGlow);
        }

        private void BuildCliffWaterfalls()
        {
            SpawnEdgeWaterfall(-48, -96, 0, -1, 3, 0);
            SpawnEdgeWaterfall(94, 8, 1, 0, 3, 4);
            SpawnEdgeWaterfall(-96, 20, -1, 0, 3, 4);
        }

        private void SpawnEdgeWaterfall(int startX, int startZ, int stepX, int stepZ, int width, int topY)
        {
            int x = startX, z = startZ;
            for (int s = 0; s < 35; s++)
            {
                int gx = x + gridHalfSize;
                int gz = z + gridHalfSize;
                if (gx <= 2 || gx >= _sizeX - 3 || gz <= 2 || gz >= _sizeZ - 3 || !_isInsideIsland[gx, gz])
                    break;
                x += stepX;
                z += stepZ;
            }

            for (int y = MinY; y <= topY; y++)
            {
                for (int w = -width / 2; w <= width / 2; w++)
                {
                    int wx = x + (stepZ != 0 ? w : 0);
                    int wz = z + (stepX != 0 ? w : 0);
                    SetCell(wx, y, wz, y <= MinY + 3 ? BlockType.WaterFoam : BlockType.Water);
                }
            }
        }

        private void BuildBiomeForestsBouldersAndFlowers()
        {
            System.Random rng = new System.Random(512512);

            // 0. Rút gọn còn 10 cây Hoa Anh Đào điểm nhấn cảnh quan ở rìa xa, chừa trống hoàn toàn hành lang bay Đông Bắc & Đấu Trường Rồng!
            Vector2[] scenicSakuraCoords = {
                new Vector2(-58f,  36f), new Vector2( -62f, -48f),
                new Vector2(-54f, -94f), new Vector2(  42f, -98f),
                new Vector2(-118f, 46f), new Vector2(-136f, -18f),
                new Vector2( -96f, -78f), new Vector2( 148f, -104f),
                new Vector2( -22f, -138f), new Vector2( -14f, 108f)
            };
            for (int i = 0; i < scenicSakuraCoords.Length; i++)
                TrySpawnTallVoxelSakuraAtWorld(scenicSakuraCoords[i].x, scenicSakuraCoords[i].y, rng.Next(5, 8));

            // 1. Giảm mỏm đá còn 36 điểm rải thưa để mặt đảo rộng thoáng, dễ lướt né đòn & không vướng tầm nhìn
            for (int i = 0; i < 36; i++)
            {
                int cx = rng.Next(-gridHalfSize + 18, gridHalfSize - 18);
                int cz = rng.Next(-gridHalfSize + 18, gridHalfSize - 18);
                // Chừa trống quanh Quảng trường trung tâm và Đấu trường Rồng (46, 58)
                if (cx * cx + cz * cz < 28 * 28) continue;
                int dbx = cx - 46, dbz = cz - 58;
                if (dbx * dbx + dbz * dbz < 36 * 36) continue;

                int gx = cx + gridHalfSize;
                int gz = cz + gridHalfSize;
                if (!_isInsideIsland[gx, gz] || _isBlockedForTree[gx, gz]) continue;
                int y = _surfaceY[gx, gz];
                if (y < 0 || y > 12) continue;

                BlockType surface = GetCell(gx, y - MinY, gz);
                BlockType rockType = (surface == BlockType.RedMesa || surface == BlockType.RedMesaDark) ? BlockType.RedMesaDark : BlockType.Stone;
                int r = rng.Next(1, 3);
                for (int dx = -r; dx <= r; dx++)
                    for (int dz = -r; dz <= r; dz++)
                        if (dx * dx + dz * dz <= r * r + 1)
                            for (int by = 1; by <= rng.Next(2, 4); by++)
                                SetCell(cx + dx, y + by, cz + dz, rockType);
                MarkBlocked(cx, cz, r + 2);
            }

            // 2. Giảm mạnh ~72% số cây (từ 185 -> 52 lượt, cách nhau tối thiểu 11 ô = ~38.5m, chiều cao vừa tầm 5..8m)
            //    và khóa vùng trống rộng quanh Đấu Trường Rồng + hành lang bay để Boss Rồng sải cánh không bao giờ vướng cây!
            for (int i = 0; i < 52; i++)
            {
                int cx = rng.Next(-gridHalfSize + 16, gridHalfSize - 16);
                int cz = rng.Next(-gridHalfSize + 16, gridHalfSize - 16);
                if (cx * cx + cz * cz < 32 * 32) continue; // Quảng trường trung tâm cực thoáng
                int dArenaX = cx - 46, dArenaZ = cz - 58;
                if (dArenaX * dArenaX + dArenaZ * dArenaZ < 40 * 40) continue; // Bầu trời quanh Đấu Trường Rồng trống trải 100%

                int gx = cx + gridHalfSize;
                int gz = cz + gridHalfSize;
                if (!_isInsideIsland[gx, gz] || _isBlockedForTree[gx, gz]) continue;
                int y = _surfaceY[gx, gz];
                if (y < 0 || y > 14) continue;

                BlockType surface = GetCell(gx, y - MinY, gz);
                if (surface == BlockType.Sand || surface == BlockType.RedMesa || surface == BlockType.RedMesaDark)
                    continue;

                if (surface == BlockType.Snow)
                {
                    SpawnPineTreeAtCell(cx, y + 1, cz, rng.Next(6, 9));
                    MarkBlocked(cx, cz, 11);
                }
                else if ((surface == BlockType.Grass || surface == BlockType.GrassLight || surface == BlockType.GrassDark) &&
                         rng.NextDouble() < 0.28)
                {
                    SpawnTallVoxelSakuraTree(cx, y + 1, cz, rng.Next(5, 8));
                    MarkBlocked(cx, cz, 12);
                }
                else
                {
                    SpawnTreeAtCell(cx, y + 1, cz, BlockType.GreenLeaf, BlockType.GreenLeafDark, rng.Next(5, 8));
                    MarkBlocked(cx, cz, 11);
                }
            }

            // 3. Bụi hoa thấp sát mặt cỏ (không cản đường bay hay va chạm, giữ đồng cỏ sinh động)
            for (int i = 0; i < 180; i++)
            {
                int cx = rng.Next(-gridHalfSize + 16, gridHalfSize - 16);
                int cz = rng.Next(-gridHalfSize + 16, gridHalfSize - 16);
                int gx = cx + gridHalfSize;
                int gz = cz + gridHalfSize;
                if (!_isInsideIsland[gx, gz]) continue;
                int y = _surfaceY[gx, gz];
                if (y < 0 || y > 10) continue;
                BlockType surf = GetCell(gx, y - MinY, gz);
                if (surf != BlockType.Grass && surf != BlockType.GrassLight && surf != BlockType.GrassDark) continue;

                BlockType ft = (i % 3 == 0) ? BlockType.FlowerYellow :
                               (i % 3 == 1) ? BlockType.FlowerPink : BlockType.FlowerWhite;
                AddExtraWorldBox(ft, new Vector3(cx * cellSizeXZ, y * cellSizeY + 0.7f, cz * cellSizeXZ), Quaternion.identity, new Vector3(0.65f, 0.55f, 0.65f));
            }
        }

        private bool TrySpawnTallVoxelSakuraAtWorld(float refWx, float refWz, int trunkH)
        {
            // Quy đổi từ hệ tọa độ thiết kế chuẩn (2m/ô) sang chỉ số ô lưới thực tế để khớp mọi mức cellSizeXZ
            int cx = Mathf.RoundToInt(refWx / 2.0f);
            int cz = Mathf.RoundToInt(refWz / 2.0f);
            int gx = cx + gridHalfSize;
            int gz = cz + gridHalfSize;
            if (gx < 10 || gx >= _sizeX - 10 || gz < 10 || gz >= _sizeZ - 10) return false;
            if (!_isInsideIsland[gx, gz] || _isBlockedForTree[gx, gz]) return false;

            int y = _surfaceY[gx, gz];
            if (y < 0 || y > 16) return false;

            BlockType surface = GetCell(gx, y - MinY, gz);
            if (surface != BlockType.Grass && surface != BlockType.GrassLight && surface != BlockType.GrassDark)
                return false;

            SpawnTallVoxelSakuraTree(cx, y + 1, cz, trunkH);
            MarkBlocked(cx, cz, 9);
            return true;
        }

        private void SpawnTallVoxelSakuraTree(int cx, int cy, int cz, int trunkH)
        {
            for (int i = 0; i < trunkH; i++)
                SetCell(cx, cy + i, cz, BlockType.WoodDark);

            // Cành nhánh ngắn ở phần ngọn thân
            int branchY = cy + trunkH - 1;
            SetCell(cx + 1, branchY, cz, BlockType.Wood);
            SetCell(cx - 1, branchY, cz + 1, BlockType.Wood);
            SetCell(cx, branchY, cz - 1, BlockType.Wood);

            // Tán 2 tầng rộng (3 màu hoa anh đào) hoàn toàn bằng Voxel gọn nhẹ
            for (int ly = trunkH; ly <= trunkH + 1; ly++)
            {
                for (int dx = -3; dx <= 3; dx++)
                {
                    for (int dz = -3; dz <= 3; dz++)
                    {
                        if (dx * dx + dz * dz > 9 || (Mathf.Abs(dx) == 3 && Mathf.Abs(dz) == 3)) continue;
                        BlockType bt = (ly == trunkH)
                            ? (((dx + dz) & 1) == 0 ? BlockType.SakuraLeafDeep : BlockType.SakuraLeaf)
                            : (((dx + ly + dz) & 1) == 0 ? BlockType.SakuraLeafLight : BlockType.SakuraLeaf);
                        SetCell(cx + dx, cy + ly, cz + dz, bt);
                    }
                }
            }

            // Chỏm tán trên
            for (int dx = -2; dx <= 2; dx++)
                for (int dz = -2; dz <= 2; dz++)
                    if (dx * dx + dz * dz <= 5)
                        SetCell(cx + dx, cy + trunkH + 2, cz + dz, ((dx + dz) & 1) == 0 ? BlockType.SakuraLeafLight : BlockType.SakuraLeaf);

            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                    if (Mathf.Abs(dx) + Mathf.Abs(dz) <= 1)
                        SetCell(cx + dx, cy + trunkH + 3, cz + dz, BlockType.SakuraLeafLight);

            // 4 đầu cành rủ nhẹ quanh mép dưới tán
            SetCell(cx + 2, branchY, cz, BlockType.SakuraLeaf);
            SetCell(cx - 2, branchY, cz, BlockType.SakuraLeaf);
            SetCell(cx, branchY, cz + 2, BlockType.SakuraLeaf);
            SetCell(cx, branchY, cz - 2, BlockType.SakuraLeaf);
        }

        private void SpawnTreeAtCell(int cx, int cy, int cz, BlockType leafMain, BlockType leafAlt, int trunkH)
        {
            for (int i = 0; i < trunkH; i++)
                SetCell(cx, cy + i, cz, BlockType.WoodDark);

            // Tán tròn 4 tầng cao ráo thoáng mắt
            for (int ly = trunkH; ly <= trunkH + 3; ly++)
            {
                int limit = (ly == trunkH + 3) ? 1 : 2;
                for (int lx = -limit; lx <= limit; lx++)
                {
                    for (int lz = -limit; lz <= limit; lz++)
                    {
                        if (ly <= trunkH + 1 && Mathf.Abs(lx) + Mathf.Abs(lz) <= 3)
                            SetCell(cx + lx, cy + ly, cz + lz, ((lx + ly + lz) & 1) == 0 ? leafAlt : leafMain);
                        else if (ly == trunkH + 2 && Mathf.Abs(lx) + Mathf.Abs(lz) <= 3 && !(Mathf.Abs(lx) == 2 && Mathf.Abs(lz) == 2))
                            SetCell(cx + lx, cy + ly, cz + lz, ((lx + ly + lz) & 1) == 0 ? leafAlt : leafMain);
                        else if (ly == trunkH + 3 && Mathf.Abs(lx) + Mathf.Abs(lz) <= 1)
                            SetCell(cx + lx, cy + ly, cz + lz, leafAlt);
                    }
                }
            }
        }

        private void SpawnPineTreeAtCell(int cx, int cy, int cz, int height)
        {
            for (int i = 0; i < height; i++)
                SetCell(cx, cy + i, cz, BlockType.WoodDark);

            for (int ly = 3; ly <= height + 2; ly++)
            {
                float prog = (ly - 3f) / Mathf.Max(1f, (height + 2) - 3f);
                int r = (ly == height + 2) ? 0 : (prog < 0.45f ? 2 : (prog < 0.82f ? 1 : 0));
                for (int lx = -r; lx <= r; lx++)
                    for (int lz = -r; lz <= r; lz++)
                        if (Mathf.Abs(lx) + Mathf.Abs(lz) <= r + 1)
                            SetCell(cx + lx, cy + ly, cz + lz, BlockType.PineLeaf);
            }
        }

        private static readonly Vector3[] ChunkFaceDirs =
        {
            Vector3.up, Vector3.down, Vector3.right, Vector3.left, Vector3.forward, Vector3.back
        };

        private static readonly int[,] ChunkFaceOffsets =
        {
            { 0, 1, 0 }, { 0, -1, 0 }, { 1, 0, 0 }, { -1, 0, 0 }, { 0, 0, 1 }, { 0, 0, -1 }
        };

        private void BuildChunkedMeshesAndAtmosphere()
        {
            var container = new GameObject(MapContainerName);
            container.hideFlags = HideFlags.DontSave;
            container.transform.SetParent(transform, false);
            _containerTransform = container.transform;

            var debrisGo = new GameObject("__CraterDebris");
            debrisGo.hideFlags = HideFlags.DontSave;
            debrisGo.transform.SetParent(_containerTransform, false);
            _debrisContainer = debrisGo.transform;

            Shader mapShader = customVoxelShader != null
                ? customVoxelShader
                : (Shader.Find("Shaderwing/VoxelWorldLit") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));

            // Tạo sẵn Material dùng chung cho tất cả 16 Chunk (giảm Draw Call & tiết kiệm RAM cho Mobile)
            _sharedMats = new Dictionary<BlockType, Material>();
            foreach (BlockType bt in System.Enum.GetValues(typeof(BlockType)))
            {
                if (bt == BlockType.Air) continue;
                var m = GetMaterialForType(mapShader, bt);
                _sharedMats[bt] = m;
                _createdMaterials.Add(m);
            }

            _chunkStepX = Mathf.CeilToInt((float)_sizeX / ChunkGridDiv);
            _chunkStepZ = Mathf.CeilToInt((float)_sizeZ / ChunkGridDiv);
            _chunkObjects = new GameObject[ChunkGridDiv, ChunkGridDiv];
            _chunkMeshes = new List<Mesh>[ChunkGridDiv, ChunkGridDiv];

            // Sinh Mesh chia thành 8x8 Chunk (mỗi Chunk 64m x 64m) -> Frustum Culling + Raycast Collider + Đục hố cục bộ siêu nhanh!
            for (int cxIdx = 0; cxIdx < ChunkGridDiv; cxIdx++)
                for (int czIdx = 0; czIdx < ChunkGridDiv; czIdx++)
                    RebuildSingleChunk(cxIdx, czIdx, false);
            if (Application.isPlaying)
                Physics.SyncTransforms();

            // Biển mây, Mặt trời vuông, Cánh cối xay gió, Hoa & 36 Đèn lồng trời bay lơ lửng
            BuildOuterCloudsAndSun();
            FinalizeExtraProps(container.transform, _sharedMats);
            CreateFloatingSkyLanterns(container.transform, _sharedMats);

            // PointLight ánh sáng theo quy mô đại lục 1,024 x 1,024 m (Quảng trường Anh Đào, Hang Núi Tuyết xanh băng, Hang Lò Rèn đỏ lửa, Đấu trường Tinh Thể Tím)
            float sc = cellSizeXZ * 0.5f;
            CreateWarmPointLight(container.transform, "SakuraCanopyLight_Center", new Vector3(0f, 12.2f, 0f), new Color(1f, 0.80f, 0.36f), 46f, 95f);
            CreateWarmPointLight(container.transform, "SakuraCanopyLight_West", new Vector3(-12f * sc, 11.8f, 4f * sc), new Color(1f, 0.76f, 0.36f), 36f, 62f);
            CreateWarmPointLight(container.transform, "SakuraCanopyLight_East", new Vector3(12f * sc, 11.8f, -4f * sc), new Color(1f, 0.78f, 0.36f), 36f, 62f);
            CreateWarmPointLight(container.transform, "SnowCaveLight", new Vector3(-98f * sc, 16f, 112f * sc), new Color(0.45f, 0.85f, 1.0f), 65f, 110f);
            CreateWarmPointLight(container.transform, "SouthEastCaveLight", new Vector3(134f * sc, 9f, -76f * sc), new Color(1f, 0.45f, 0.14f), 55f, 85f);
            CreateWarmPointLight(container.transform, "DragonArenaCrystalLight", new Vector3(92f * sc, 14f, 116f * sc), new Color(0.76f, 0.36f, 1.0f), 65f, 120f);
            CreateWarmPointLight(container.transform, "GazeboLight", new Vector3(72f * sc, 6f, -92f * sc), new Color(1f, 0.72f, 0.30f), 28f, 36f);

            // VFX cánh hoa Anh Đào rơi & Bầu trời hoàng hôn bao quanh 512x512m
            CreateSakuraPetalsVFX(container.transform);
            CreateSunsetSkyDome(container.transform);
        }

        private void RebuildSingleChunk(int cxIdx, int czIdx, bool syncTransforms = true)
        {
            if (_containerTransform == null || _voxels == null || _sharedMats == null) return;
            if (cxIdx < 0 || cxIdx >= ChunkGridDiv || czIdx < 0 || czIdx >= ChunkGridDiv) return;

            if (_chunkObjects[cxIdx, czIdx] != null)
            {
                var oldGo = _chunkObjects[cxIdx, czIdx];
                oldGo.SetActive(false);
#if UNITY_EDITOR
                SafeReleaseEditorSelectionUnder(oldGo.transform);
#endif
                if (Application.isPlaying) Destroy(oldGo);
                else DestroyImmediate(oldGo);
                _chunkObjects[cxIdx, czIdx] = null;
            }

            if (_chunkMeshes[cxIdx, czIdx] != null)
            {
                var oldList = _chunkMeshes[cxIdx, czIdx];
                for (int i = 0; i < oldList.Count; i++)
                {
                    if (oldList[i] == null) continue;
                    if (Application.isPlaying) Destroy(oldList[i]);
                    else DestroyImmediate(oldList[i]);
                }
                oldList.Clear();
            }
            else
            {
                _chunkMeshes[cxIdx, czIdx] = new List<Mesh>();
            }

            int xStart = cxIdx * _chunkStepX;
            int xEnd = Mathf.Min(xStart + _chunkStepX, _sizeX);
            int zStart = czIdx * _chunkStepZ;
            int zEnd = Mathf.Min(zStart + _chunkStepZ, _sizeZ);
            float hx = cellSizeXZ * 0.5f;
            float hy = cellSizeY * 0.5f;

            var builders = new Dictionary<BlockType, MeshBuilder>();

            for (int gx = xStart; gx < xEnd; gx++)
            {
                for (int gy = 0; gy < _sizeY; gy++)
                {
                    for (int gz = zStart; gz < zEnd; gz++)
                    {
                        BlockType bt = _voxels[gx, gy, gz];
                        if (bt == BlockType.Air) continue;

                        if (!builders.TryGetValue(bt, out var mb))
                        {
                            mb = new MeshBuilder();
                            builders[bt] = mb;
                        }

                        float wx = (gx - gridHalfSize) * cellSizeXZ;
                        float wy = (gy + MinY) * cellSizeY;
                        float wz = (gz - gridHalfSize) * cellSizeXZ;

                        for (int d = 0; d < 6; d++)
                        {
                            BlockType nb = GetCell(gx + ChunkFaceOffsets[d, 0], gy + ChunkFaceOffsets[d, 1], gz + ChunkFaceOffsets[d, 2]);
                            if (nb != BlockType.Air && !(nb == BlockType.Water && bt != BlockType.Water))
                                continue;

                            switch (d)
                            {
                                case 0:
                                    mb.AddQuad(new Vector3(wx - hx, wy + hy, wz - hx), new Vector3(wx - hx, wy + hy, wz + hx),
                                               new Vector3(wx + hx, wy + hy, wz + hx), new Vector3(wx + hx, wy + hy, wz - hx), ChunkFaceDirs[0]);
                                    break;
                                case 1:
                                    mb.AddQuad(new Vector3(wx - hx, wy - hy, wz + hx), new Vector3(wx - hx, wy - hy, wz - hx),
                                               new Vector3(wx + hx, wy - hy, wz - hx), new Vector3(wx + hx, wy - hy, wz + hx), ChunkFaceDirs[1]);
                                    break;
                                case 2:
                                    mb.AddQuad(new Vector3(wx + hx, wy - hy, wz - hx), new Vector3(wx + hx, wy + hy, wz - hx),
                                               new Vector3(wx + hx, wy + hy, wz + hx), new Vector3(wx + hx, wy - hy, wz + hx), ChunkFaceDirs[2]);
                                    break;
                                case 3:
                                    mb.AddQuad(new Vector3(wx - hx, wy - hy, wz + hx), new Vector3(wx - hx, wy + hy, wz + hx),
                                               new Vector3(wx - hx, wy + hy, wz - hx), new Vector3(wx - hx, wy - hy, wz - hx), ChunkFaceDirs[3]);
                                    break;
                                case 4:
                                    mb.AddQuad(new Vector3(wx + hx, wy - hy, wz + hx), new Vector3(wx + hx, wy + hy, wz + hx),
                                               new Vector3(wx - hx, wy + hy, wz + hx), new Vector3(wx - hx, wy - hy, wz + hx), ChunkFaceDirs[4]);
                                    break;
                                case 5:
                                    mb.AddQuad(new Vector3(wx - hx, wy - hy, wz - hx), new Vector3(wx - hx, wy + hy, wz - hx),
                                               new Vector3(wx + hx, wy + hy, wz - hx), new Vector3(wx + hx, wy - hy, wz - hx), ChunkFaceDirs[5]);
                                    break;
                            }
                        }
                    }
                }
            }

            if (builders.Count == 0)
            {
                if (syncTransforms && Application.isPlaying) Physics.SyncTransforms();
                return;
            }

            var chunkGo = new GameObject($"Chunk_{cxIdx}_{czIdx}");
            chunkGo.transform.SetParent(_containerTransform, false);
            _chunkObjects[cxIdx, czIdx] = chunkGo;

            var meshList = _chunkMeshes[cxIdx, czIdx];
            _colTerrainVerts.Clear();
            _colTerrainTris.Clear();
            _colWoodRoofVerts.Clear();
            _colWoodRoofTris.Clear();

            foreach (var kvp in builders)
            {
                if (kvp.Value.Verts.Count == 0) continue;
                BlockType bt = kvp.Key;

                // Gom toàn bộ khối rắn trong Chunk thành tối đa 2 MeshCollider hợp nhất (giảm >90% số lượng MeshCollider PhysX!)
                if (generateColliderForRaycast && IsSolidColliderBlock(bt))
                {
                    bool isWoodOrRoof = bt == BlockType.Wood || bt == BlockType.WoodDark || bt == BlockType.RoofTile;
                    List<Vector3> dstV = isWoodOrRoof ? _colWoodRoofVerts : _colTerrainVerts;
                    List<int> dstT = isWoodOrRoof ? _colWoodRoofTris : _colTerrainTris;
                    int baseIdx = dstV.Count;
                    dstV.AddRange(kvp.Value.Verts);
                    var srcT = kvp.Value.Tris;
                    for (int ti = 0; ti < srcT.Count; ti++)
                        dstT.Add(baseIdx + srcT[ti]);
                }

                var mesh = new Mesh { name = $"Mesh_{cxIdx}_{czIdx}_{bt}" };
                if (kvp.Value.Verts.Count > 65000)
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(kvp.Value.Verts);
                mesh.SetNormals(kvp.Value.Normals);
                mesh.SetTriangles(kvp.Value.Tris, 0);
                if (Application.isPlaying)
                    mesh.UploadMeshData(true); // Giải phóng ngay 100% bản sao mảng đỉnh trên CPU RAM sau khi đẩy lên GPU!
                meshList.Add(mesh);

                var go = new GameObject($"Mat_{bt}");
                go.transform.SetParent(chunkGo.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _sharedMats[bt];
                if (!ShouldBlockCastShadows(bt))
                    mr.shadowCastingMode = ShadowCastingMode.Off;
            }

            if (generateColliderForRaycast)
            {
                if (_colTerrainVerts.Count > 0)
                {
                    var colMesh = new Mesh { name = $"ColTerrain_{cxIdx}_{czIdx}" };
                    if (_colTerrainVerts.Count > 65000)
                        colMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                    colMesh.SetVertices(_colTerrainVerts);
                    colMesh.SetTriangles(_colTerrainTris, 0);
                    meshList.Add(colMesh);

                    var colGo = new GameObject("Collider_Terrain");
                    colGo.transform.SetParent(chunkGo.transform, false);
                    colGo.AddComponent<MeshCollider>().sharedMesh = colMesh;
                }

                if (_colWoodRoofVerts.Count > 0)
                {
                    var colMesh = new Mesh { name = $"ColWoodRoof_{cxIdx}_{czIdx}" };
                    if (_colWoodRoofVerts.Count > 65000)
                        colMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                    colMesh.SetVertices(_colWoodRoofVerts);
                    colMesh.SetTriangles(_colWoodRoofTris, 0);
                    meshList.Add(colMesh);

                    var colGo = new GameObject("Collider_WoodRoof");
                    colGo.transform.SetParent(chunkGo.transform, false);
                    colGo.AddComponent<MeshCollider>().sharedMesh = colMesh;
                }
            }

            if (syncTransforms && Application.isPlaying)
                Physics.SyncTransforms();
        }

        private static bool ShouldBlockCastShadows(BlockType bt)
        {
            return bt != BlockType.Water
                && bt != BlockType.WaterFoam
                && bt != BlockType.Cloud
                && bt != BlockType.CloudPink
                && bt != BlockType.SunGlow
                && bt != BlockType.LanternGlow
                && bt != BlockType.CaveFireGlow
                && bt != BlockType.FlowerYellow
                && bt != BlockType.FlowerPink
                && bt != BlockType.FlowerWhite;
        }

        private static bool IsSolidColliderBlock(BlockType bt)
        {
            return bt != BlockType.Air
                && bt != BlockType.Water
                && bt != BlockType.WaterFoam
                && bt != BlockType.SakuraLeaf
                && bt != BlockType.SakuraLeafLight
                && bt != BlockType.SakuraLeafDeep
                && bt != BlockType.GreenLeaf
                && bt != BlockType.GreenLeafDark
                && bt != BlockType.PineLeaf
                && bt != BlockType.VineGreen
                && bt != BlockType.FlowerYellow
                && bt != BlockType.FlowerPink
                && bt != BlockType.FlowerWhite
                && bt != BlockType.Cloud
                && bt != BlockType.CloudPink
                && bt != BlockType.SunGlow;
        }

        /// <summary>
        /// Trả về cao độ mặt đất thật (không tính cây cối, tán lá, công trình trang trí) tại tọa độ thế giới (x, z).
        /// </summary>
        public bool TryGetTerrainSurfaceY(Vector3 worldPos, out float surfaceY)
        {
            surfaceY = worldPos.y;
            if (_surfaceY == null) return false;
            Vector3 local = worldPos - transform.position;
            int cx = Mathf.RoundToInt(local.x / Mathf.Max(0.1f, cellSizeXZ));
            int cz = Mathf.RoundToInt(local.z / Mathf.Max(0.1f, cellSizeXZ));
            int ix = cx + gridHalfSize;
            int iz = cz + gridHalfSize;
            if (ix < 0 || ix >= _sizeX || iz < 0 || iz >= _sizeZ) return false;
            surfaceY = transform.position.y + (_surfaceY[ix, iz] + 1) * cellSizeY;
            return true;
        }

        private void MarkDirtyChunksForCell(int gx, int gz, HashSet<Vector2Int> dirtyChunks)
        {
            int cxIdx = Mathf.Clamp(gx / _chunkStepX, 0, ChunkGridDiv - 1);
            int czIdx = Mathf.Clamp(gz / _chunkStepZ, 0, ChunkGridDiv - 1);
            dirtyChunks.Add(new Vector2Int(cxIdx, czIdx));

            int xStart = cxIdx * _chunkStepX;
            int xEnd = Mathf.Min(xStart + _chunkStepX, _sizeX);
            int zStart = czIdx * _chunkStepZ;
            int zEnd = Mathf.Min(zStart + _chunkStepZ, _sizeZ);

            if (gx == xStart && cxIdx > 0) dirtyChunks.Add(new Vector2Int(cxIdx - 1, czIdx));
            if (gx == xEnd - 1 && cxIdx < ChunkGridDiv - 1) dirtyChunks.Add(new Vector2Int(cxIdx + 1, czIdx));
            if (gz == zStart && czIdx > 0) dirtyChunks.Add(new Vector2Int(cxIdx, czIdx - 1));
            if (gz == zEnd - 1 && czIdx < ChunkGridDiv - 1) dirtyChunks.Add(new Vector2Int(cxIdx, czIdx + 1));
        }

        private bool HasSolidBedrockBelow(int gx, int gy, int gz, int requiredLayers)
        {
            for (int k = 1; k <= requiredLayers; k++)
            {
                int checkGy = gy - k;
                if (checkGy < 0) return false;
                BlockType b = _voxels[gx, checkGy, gz];
                if (b == BlockType.Air || b == BlockType.Water || b == BlockType.WaterFoam)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Kiểm tra xem nhân vật có đang lún chân trong khối rắn hoặc lọt xuống dưới tầng đá đáy đảo hay không.
        /// Nếu có, trả về safeY để đẩy lên mặt thoáng gần nhất (không kéo lên nóc hang khi đứng trong hang tự nhiên).
        /// </summary>
        public bool TryGetSafeFloorY(float wx, float currentY, float wz, out float safeY)
        {
            safeY = currentY;
            if (_voxels == null) return false;

            int cx = Mathf.RoundToInt(wx / cellSizeXZ);
            int cz = Mathf.RoundToInt(wz / cellSizeXZ);
            int gx = cx + gridHalfSize;
            int gz = cz + gridHalfSize;
            if (gx < 0 || gx >= _sizeX || gz < 0 || gz >= _sizeZ || !_isInsideIsland[gx, gz])
                return false;

            // Đo tại cao độ cổ chân/ống đồng (+0.28m) để tránh kích hoạt nhầm khi đứng bình thường trên đỉnh khối (top face +0.5f)
            int checkGy = Mathf.RoundToInt((currentY + 0.28f) / cellSizeY) - MinY;
            BlockType curBlock = (checkGy >= 0 && checkGy < _sizeY) ? _voxels[gx, checkGy, gz] : BlockType.Air;
            bool isSolidAtFeet = curBlock != BlockType.Air && curBlock != BlockType.Water && curBlock != BlockType.WaterFoam;

            if (isSolidAtFeet)
            {
                for (int gy = Mathf.Max(0, checkGy + 1); gy < _sizeY - 2; gy++)
                {
                    if (_voxels[gx, gy, gz] == BlockType.Air && _voxels[gx, gy + 1, gz] == BlockType.Air)
                    {
                        safeY = (gy - 1 + MinY) * cellSizeY + cellSizeY * 0.5f;
                        return true;
                    }
                }
                safeY = _surfaceY[gx, gz] * cellSizeY + cellSizeY * 0.5f;
                return true;
            }

            // Chỉ cứu hộ khi không còn bất kỳ khối đá rắn nào ở phía dưới chân (lọt dưới đáy đảo bay)
            bool hasSolidBelow = false;
            int checkLimit = Mathf.Min(checkGy, _sizeY - 1);
            for (int gy = 0; gy <= checkLimit; gy++)
            {
                BlockType b = _voxels[gx, gy, gz];
                if (b != BlockType.Air && b != BlockType.Water && b != BlockType.WaterFoam)
                {
                    hasSolidBelow = true;
                    break;
                }
            }

            if (!hasSolidBelow)
            {
                int startUp = Mathf.Max(0, checkGy + 1);
                for (int gy = startUp; gy < _sizeY - 2; gy++)
                {
                    BlockType b = _voxels[gx, gy, gz];
                    if (b != BlockType.Air && b != BlockType.Water && b != BlockType.WaterFoam)
                    {
                        for (int airGy = gy + 1; airGy < _sizeY - 2; airGy++)
                        {
                            if (_voxels[gx, airGy, gz] == BlockType.Air && _voxels[gx, airGy + 1, gz] == BlockType.Air)
                            {
                                safeY = (airGy - 1 + MinY) * cellSizeY + cellSizeY * 0.5f;
                                return true;
                            }
                        }
                        safeY = _surfaceY[gx, gz] * cellSizeY + cellSizeY * 0.5f;
                        return true;
                    }
                }
            }

            return false;
        }

        private void FlushPendingChunkRebuilds()
        {
            if (_pendingChunkRebuilds.Count == 0) return;

            _chunkRebuildWorkList.Clear();
            foreach (var c in _pendingChunkRebuilds)
                _chunkRebuildWorkList.Add(c);

            if (_chunkRebuildWorkList.Count > MaxChunkRebuildsPerFrame && Camera.main != null)
            {
                Vector3 camPos = Camera.main.transform.position;
                _chunkRebuildWorkList.Sort((a, b) =>
                {
                    float ax = ((a.x + 0.5f) * _chunkStepX - gridHalfSize) * cellSizeXZ - camPos.x;
                    float az = ((a.y + 0.5f) * _chunkStepZ - gridHalfSize) * cellSizeXZ - camPos.z;
                    float bx = ((b.x + 0.5f) * _chunkStepX - gridHalfSize) * cellSizeXZ - camPos.x;
                    float bz = ((b.y + 0.5f) * _chunkStepZ - gridHalfSize) * cellSizeXZ - camPos.z;
                    return (ax * ax + az * az).CompareTo(bx * bx + bz * bz);
                });
            }

            int count = Mathf.Min(MaxChunkRebuildsPerFrame, _chunkRebuildWorkList.Count);
            for (int i = 0; i < count; i++)
            {
                Vector2Int c = _chunkRebuildWorkList[i];
                RebuildSingleChunk(c.x, c.y, false);
                _pendingChunkRebuilds.Remove(c);
            }

            if (Application.isPlaying)
                Physics.SyncTransforms();
        }

        private GameObject AcquireDebrisPiece(Material mat)
        {
            if (_debrisContainer == null || _unitCubeMesh == null) return null;

            GameObject go = null;
            while (_debrisPool.Count > 0 && go == null)
                go = _debrisPool.Pop();

            if (go == null)
            {
                go = new GameObject("CraterDebrisPiece");
                go.hideFlags = HideFlags.DontSave;
                go.transform.SetParent(_debrisContainer, false);
                go.AddComponent<MeshFilter>().sharedMesh = _unitCubeMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.sharedMaterial = mat;
            }
            else
            {
                var mr = go.GetComponent<MeshRenderer>();
                if (mr != null) mr.sharedMaterial = mat;
                go.SetActive(true);
            }

            _activeDebrisCount++;
            return go;
        }

        private void ReleaseDebrisPiece(GameObject go)
        {
            if (go == null) return;
            _activeDebrisCount = Mathf.Max(0, _activeDebrisCount - 1);
            go.SetActive(false);
            if (_debrisPool.Count < MaxActiveCraterDebris * 2)
                _debrisPool.Push(go);
            else
                Destroy(go);
        }

        /// <summary>
        /// Tạo hố nổ phá vỡ địa hình thực tế (mất đất/đá thành hố sụt, văng mảnh vỡ đất đá tung tóe)
        /// rồi tự động bay ngược và khôi phục nguyên trạng bản đồ sau restoreDelay giây (mặc định 3.0s).
        /// Tự gom lệnh rebuild theo frame & giới hạn mảnh vỡ toàn cục nên không bao giờ giật/sập game dù spam chiêu liên tục.
        /// </summary>
        public void CreateTemporaryCrater(Vector3 worldCenter, float worldRadius, float restoreDelay = 3.0f, bool allowSkipUnderHeavyLoad = false)
        {
            if (!Application.isPlaying || _voxels == null || _sharedMats == null || _unitCubeMesh == null) return;
            if (allowSkipUnderHeavyLoad && _activeCraterCells.Count > 260) return;
            if (_activeCraterCells.Count >= MaxActiveCraterCellsCap) return;

            int centerGx = Mathf.RoundToInt(worldCenter.x / cellSizeXZ) + gridHalfSize;
            int centerGz = Mathf.RoundToInt(worldCenter.z / cellSizeXZ) + gridHalfSize;
            int centerGy = Mathf.RoundToInt(worldCenter.y / cellSizeY) - MinY;

            int radCellsXZ = Mathf.Clamp(Mathf.CeilToInt(worldRadius / cellSizeXZ), 1, 6);
            int maxDepthY = Mathf.Clamp(Mathf.RoundToInt(worldRadius * 0.42f), 2, 4);

            var brokenBlocks = new List<(Vector3 origin, BlockType bt, bool isTop)>();
            float restoreAt = Time.time + restoreDelay;

            for (int dx = -radCellsXZ; dx <= radCellsXZ; dx++)
            {
                for (int dz = -radCellsXZ; dz <= radCellsXZ; dz++)
                {
                    int gx = centerGx + dx;
                    int gz = centerGz + dz;
                    if (gx < 1 || gx >= _sizeX - 1 || gz < 1 || gz >= _sizeZ - 1) continue;
                    if (!_isInsideIsland[gx, gz]) continue;

                    float wx = (gx - gridHalfSize) * cellSizeXZ;
                    float wz = (gz - gridHalfSize) * cellSizeXZ;
                    float distXZ = Vector2.Distance(new Vector2(wx, wz), new Vector2(worldCenter.x, worldCenter.z));

                    // Nhiễu viền hố tự nhiên dạng răng cưa
                    float edgeNoise = (Mathf.PerlinNoise(wx * 0.24f + 7.3f, wz * 0.24f + 7.3f) - 0.5f) * 2.4f;
                    float effectiveR = Mathf.Max(cellSizeXZ * 0.75f, worldRadius + edgeNoise);
                    if (distXZ > effectiveR) continue;

                    float ratio = Mathf.Clamp01(distXZ / effectiveR);
                    int localDepth = Mathf.Max(1, Mathf.RoundToInt(maxDepthY * (1f - ratio * ratio * 0.85f)));

                    // Chốt đáy an toàn 2 lớp: không bao giờ đào sâu hơn 4m so với mặt địa hình gốc và luôn giữ >= 4m đá đáy liền bên dưới
                    int origSurfaceGy = _surfaceY[gx, gz] - MinY;
                    int hardFloorGy = Mathf.Max(6, origSurfaceGy - 4);

                    // Tìm lớp bề mặt gần độ cao vụ nổ nhất
                    int searchTop = Mathf.Clamp(centerGy + 3, hardFloorGy, _sizeY - 1);
                    int searchBot = Mathf.Clamp(centerGy - 3, hardFloorGy, _sizeY - 1);
                    int topGy = -1;
                    for (int gy = searchTop; gy >= searchBot; gy--)
                    {
                        BlockType cur = _voxels[gx, gy, gz];
                        if (cur != BlockType.Air && cur != BlockType.Water && cur != BlockType.WaterFoam)
                        {
                            topGy = gy;
                            break;
                        }
                    }
                    if (topGy < hardFloorGy) continue;

                    int bottomGy = Mathf.Max(hardFloorGy, topGy - localDepth + 1);
                    for (int gy = topGy; gy >= bottomGy; gy--)
                    {
                        BlockType bt = _voxels[gx, gy, gz];
                        if (bt == BlockType.Air || bt == BlockType.Water || bt == BlockType.WaterFoam ||
                            bt == BlockType.LanternGlow || bt == BlockType.CaveFireGlow)
                            continue;

                        // Kiểm tra bắt buộc phải có ít nhất 4 lớp đá rắn nguyên vẹn ngay bên dưới mới cho phép vỡ
                        if (!HasSolidBedrockBelow(gx, gy, gz, 4))
                            break;

                        var key = new Vector3Int(gx, gy, gz);
                        if (_activeCraterCells.TryGetValue(key, out var existing))
                        {
                            existing.RestoreAtTime = Mathf.Max(existing.RestoreAtTime, restoreAt);
                            _activeCraterCells[key] = existing;
                        }
                        else
                        {
                            if (_activeCraterCells.Count >= MaxActiveCraterCellsCap) break;
                            _activeCraterCells[key] = new PendingCraterRestore
                            {
                                OriginalBlock = bt,
                                RestoreAtTime = restoreAt
                            };
                        }

                        _voxels[gx, gy, gz] = BlockType.Air;
                        MarkDirtyChunksForCell(gx, gz, _pendingChunkRebuilds);

                        float wy = (gy + MinY) * cellSizeY;
                        brokenBlocks.Add((new Vector3(wx, wy, wz), bt, gy == topGy));
                    }
                }
            }

            if (brokenBlocks.Count == 0) return;

            bool withinCamView = Camera.main == null || (Camera.main.transform.position - worldCenter).sqrMagnitude <= 90f * 90f;
            if (withinCamView && _activeDebrisCount < MaxActiveCraterDebris)
                StartCoroutine(CraterDebrisRoutine(worldCenter, brokenBlocks, restoreDelay));
        }

        private void ProcessExpiredCraterRestores()
        {
            float now = Time.time;
            _expiredKeysBuffer.Clear();

            foreach (var kvp in _activeCraterCells)
            {
                if (now >= kvp.Value.RestoreAtTime)
                    _expiredKeysBuffer.Add(kvp.Key);
            }

            if (_expiredKeysBuffer.Count == 0) return;

            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;

            for (int i = 0; i < _expiredKeysBuffer.Count; i++)
            {
                Vector3Int key = _expiredKeysBuffer[i];
                if (_activeCraterCells.TryGetValue(key, out var restore))
                {
                    _voxels[key.x, key.y, key.z] = restore.OriginalBlock;
                    _activeCraterCells.Remove(key);
                    MarkDirtyChunksForCell(key.x, key.z, _pendingChunkRebuilds);

                    float wx = (key.x - gridHalfSize) * cellSizeXZ;
                    float wz = (key.z - gridHalfSize) * cellSizeXZ;
                    if (wx < minX) minX = wx;
                    if (wx > maxX) maxX = wx;
                    if (wz < minZ) minZ = wz;
                    if (wz > maxZ) maxZ = wz;
                }
            }

            FlushPendingChunkRebuilds();
            LiftActorsOutOfRestoredCrater(minX - 2.5f, maxX + 2.5f, minZ - 2.5f, maxZ + 2.5f);
        }

        private void LiftActorsOutOfRestoredCrater(float minX, float maxX, float minZ, float maxZ)
        {
            var players = MultiClassPlayerController.ActivePlayers;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                if (p == null) continue;
                Vector3 pos = p.transform.position;
                if (pos.x < minX || pos.x > maxX || pos.z < minZ || pos.z > maxZ) continue;

                if (TryGetSafeFloorY(pos.x, pos.y, pos.z, out float safeY) && safeY > pos.y + 0.02f)
                    p.transform.position = new Vector3(pos.x, safeY, pos.z);
                else if (Physics.Raycast(pos + Vector3.up * 4.5f, Vector3.down, out RaycastHit hit, 8f) && hit.point.y > pos.y + 0.05f)
                    p.transform.position = new Vector3(pos.x, hit.point.y, pos.z);
            }

            var enemies = ProceduralEnemy.ActiveEnemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e == null) continue;
                Vector3 pos = e.transform.position;
                if (pos.x < minX || pos.x > maxX || pos.z < minZ || pos.z > maxZ) continue;

                if (TryGetSafeFloorY(pos.x, pos.y, pos.z, out float safeY) && safeY > pos.y + 0.02f)
                    e.transform.position = new Vector3(pos.x, safeY, pos.z);
                else if (Physics.Raycast(pos + Vector3.up * 4.5f, Vector3.down, out RaycastHit hit, 8f) && hit.point.y > pos.y + 0.05f)
                    e.transform.position = new Vector3(pos.x, hit.point.y, pos.z);
            }
        }

        private struct CraterDebrisPiece
        {
            public Transform Tr;
            public Vector3 OriginPos;
            public Vector3 BaseScale;
            public Vector3 Velocity;
            public Vector3 RotSpeed;
            public float FloorY;
            public Vector3 ReturnStartPos;
            public Quaternion ReturnStartRot;
            public bool Settled;
        }

        private IEnumerator CraterDebrisRoutine(Vector3 center, List<(Vector3 origin, BlockType bt, bool isTop)> brokenBlocks, float restoreDelay)
        {
            if (_debrisContainer == null || _sharedMats == null || _unitCubeMesh == null) yield break;

            int maxDebris = Mathf.Min(28, MaxActiveCraterDebris - _activeDebrisCount);
            if (maxDebris <= 0) yield break;

            // Chọn các tảng đất đá đại diện trong phạm vi ngân sách toàn cục (ưu tiên lớp cỏ/đất mặt trên)
            var selected = new List<(Vector3 origin, BlockType bt)>();
            for (int i = 0; i < brokenBlocks.Count; i++)
                if (brokenBlocks[i].isTop) selected.Add((brokenBlocks[i].origin, brokenBlocks[i].bt));
            for (int i = 0; i < brokenBlocks.Count && selected.Count < 42; i++)
                if (!brokenBlocks[i].isTop) selected.Add((brokenBlocks[i].origin, brokenBlocks[i].bt));

            while (selected.Count > maxDebris)
            {
                int rm = Random.Range(0, selected.Count);
                selected.RemoveAt(rm);
            }

            var pieces = new List<CraterDebrisPiece>(selected.Count);
            for (int i = 0; i < selected.Count; i++)
            {
                var item = selected[i];
                if (!_sharedMats.TryGetValue(item.bt, out var mat)) continue;

                var go = AcquireDebrisPiece(mat);
                if (go == null) break;
                go.transform.position = item.origin + Vector3.up * 0.25f;
                go.transform.rotation = Quaternion.identity;

                Vector3 sc = new Vector3(
                    cellSizeXZ * Random.Range(0.42f, 0.72f),
                    cellSizeY * Random.Range(0.58f, 0.95f),
                    cellSizeXZ * Random.Range(0.42f, 0.72f));
                go.transform.localScale = sc;

                Vector3 outDir = item.origin - center;
                outDir.y = 0f;
                if (outDir.sqrMagnitude < 0.05f)
                {
                    float a = Random.Range(0f, Mathf.PI * 2f);
                    outDir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                }
                outDir.Normalize();

                Vector3 vel = outDir * Random.Range(5.5f, 13.5f) + Vector3.up * Random.Range(8.0f, 16.5f);
                Vector3 rotSpd = new Vector3(Random.Range(-360f, 360f), Random.Range(-360f, 360f), Random.Range(-360f, 360f));

                pieces.Add(new CraterDebrisPiece
                {
                    Tr = go.transform,
                    OriginPos = item.origin,
                    BaseScale = sc,
                    Velocity = vel,
                    RotSpeed = rotSpd,
                    FloorY = center.y + 0.12f,
                    Settled = false
                });
            }

            // Bụi đất bốc lên khi đất vỡ (giới hạn trong ngân sách debris toàn cục)
            int dustCount = Mathf.Min(8, Mathf.Max(0, MaxActiveCraterDebris - _activeDebrisCount));
            var dustList = new List<(Transform tr, Vector3 vel, float baseScale)>(dustCount);
            Material dustMat = _sharedMats.TryGetValue(BlockType.StoneLight, out var sm) ? sm : _sharedMats[BlockType.Stone];
            for (int i = 0; i < dustCount; i++)
            {
                var dGo = AcquireDebrisPiece(dustMat);
                if (dGo == null) break;
                float a = (i / (float)Mathf.Max(1, dustCount)) * Mathf.PI * 2f + Random.Range(-0.2f, 0.2f);
                float r = Random.Range(0.6f, 3.2f);
                dGo.transform.position = center + new Vector3(Mathf.Cos(a) * r, 0.5f, Mathf.Sin(a) * r);
                dGo.transform.rotation = Quaternion.identity;
                float ds = Random.Range(0.55f, 1.15f);
                dGo.transform.localScale = Vector3.one * ds;

                Vector3 dVel = new Vector3(Mathf.Cos(a) * Random.Range(3.0f, 6.5f), Random.Range(3.5f, 7.5f), Mathf.Sin(a) * Random.Range(3.0f, 6.5f));
                dustList.Add((dGo.transform, dVel, ds));
            }

            float returnDur = Mathf.Min(0.62f, restoreDelay * 0.35f);
            float scatterDur = Mathf.Max(0.4f, restoreDelay - returnDur);
            float elapsed = 0f;
            bool capturedReturnStarts = false;

            while (elapsed < restoreDelay)
            {
                float dt = Time.deltaTime;
                elapsed += dt;

                // Cập nhật bụi đất tan biến trong 0.85s đầu
                if (dustList.Count > 0)
                {
                    float du = Mathf.Clamp01(elapsed / 0.85f);
                    for (int i = 0; i < dustList.Count; i++)
                    {
                        var d = dustList[i];
                        if (d.tr == null) continue;
                        if (du >= 1f)
                        {
                            ReleaseDebrisPiece(d.tr.gameObject);
                        }
                        else
                        {
                            d.tr.position += d.vel * (1f - du * 0.7f) * dt;
                            d.tr.Rotate(120f * dt, 90f * dt, 0f);
                            d.tr.localScale = Vector3.one * (d.baseScale * (1f - du));
                        }
                    }
                    if (du >= 1f) dustList.Clear();
                }

                if (elapsed < scatterDur)
                {
                    // Pha 1 & 2: Mảnh đất đá văng lên, rơi chịu trọng lực, nảy trên mặt đất rồi nằm quanh miệng hố
                    bool tremor = elapsed > scatterDur - 0.35f;
                    for (int i = 0; i < pieces.Count; i++)
                    {
                        var p = pieces[i];
                        if (p.Tr == null) continue;

                        if (!p.Settled)
                        {
                            p.Velocity.y -= 28.0f * dt;
                            Vector3 nextPos = p.Tr.position + p.Velocity * dt;
                            float halfH = p.BaseScale.y * 0.5f;

                            if (nextPos.y <= p.FloorY + halfH && p.Velocity.y < 0f)
                            {
                                // Đo mặt đất thực 1 lần khi chạm để mảnh vỡ nằm chuẩn kể cả trên đồi dốc
                                if (Physics.Raycast(nextPos + Vector3.up * 4f, Vector3.down, out RaycastHit gHit, 10f))
                                    p.FloorY = gHit.point.y;

                                nextPos.y = p.FloorY + halfH;
                                p.Velocity.y = -p.Velocity.y * 0.30f;
                                p.Velocity.x *= 0.62f;
                                p.Velocity.z *= 0.62f;
                                p.RotSpeed *= 0.60f;

                                if (Mathf.Abs(p.Velocity.y) < 1.3f && (p.Velocity.x * p.Velocity.x + p.Velocity.z * p.Velocity.z) < 0.8f)
                                    p.Settled = true;
                            }

                            p.Tr.position = nextPos;
                            p.Tr.Rotate(p.RotSpeed * dt, Space.World);
                        }
                        else if (tremor)
                        {
                            // Rung nhẹ ngay trước lúc bay ngược tái tạo
                            p.Tr.position += new Vector3(Random.Range(-0.04f, 0.04f), 0.15f * dt, Random.Range(-0.04f, 0.04f));
                        }

                        pieces[i] = p;
                    }
                }
                else
                {
                    // Pha 3: Hút ngược toàn bộ mảnh đất đá về khớp lại hố nổ trước khi địa hình phục hồi ở giây thứ 3!
                    if (!capturedReturnStarts)
                    {
                        capturedReturnStarts = true;
                        for (int i = 0; i < pieces.Count; i++)
                        {
                            var p = pieces[i];
                            if (p.Tr == null) continue;
                            p.ReturnStartPos = p.Tr.position;
                            p.ReturnStartRot = p.Tr.rotation;
                            pieces[i] = p;
                        }
                    }

                    float u = Mathf.Clamp01((elapsed - scatterDur) / returnDur);
                    float smooth = u * u * (3f - 2f * u);
                    float arcLift = Mathf.Sin(u * Mathf.PI) * 1.35f;

                    for (int i = 0; i < pieces.Count; i++)
                    {
                        var p = pieces[i];
                        if (p.Tr == null) continue;
                        Vector3 pos = Vector3.Lerp(p.ReturnStartPos, p.OriginPos, smooth);
                        pos.y += arcLift;
                        p.Tr.position = pos;
                        p.Tr.rotation = Quaternion.Slerp(p.ReturnStartRot, Quaternion.identity, smooth);
                        p.Tr.localScale = Vector3.Lerp(p.BaseScale, new Vector3(cellSizeXZ * 0.92f, cellSizeY * 0.92f, cellSizeXZ * 0.92f), smooth);
                    }
                }

                yield return null;
            }

            // Trả toàn bộ mảnh vỡ & bụi đất về Pool đúng lúc địa hình khôi phục
            for (int i = 0; i < pieces.Count; i++)
                if (pieces[i].Tr != null) ReleaseDebrisPiece(pieces[i].Tr.gameObject);
            for (int i = 0; i < dustList.Count; i++)
                if (dustList[i].tr != null) ReleaseDebrisPiece(dustList[i].tr.gameObject);
        }

        private void BuildOuterCloudsAndSun()
        {
            float mapScale = Mathf.Max(1f, cellSizeXZ / 2.0f);
            // Biển mây Voxel rộng bao quanh bên dưới đại lục lớn
            Vector3[] lowerClouds = {
                new Vector3(-220f, -32f, -150f), new Vector3(-80f, -33f, -240f),
                new Vector3(95f, -32f, -230f),   new Vector3(230f, -31f, -120f),
                new Vector3(-250f, -31f, 45f),   new Vector3(250f, -32f, 60f),
                new Vector3(0f, -34f, 260f),     new Vector3(-175f, -33f, 225f),
                new Vector3(175f, -33f, 220f),   new Vector3(-240f, -32f, 160f),
                new Vector3(240f, -32f, 160f)
            };
            foreach (var raw in lowerClouds)
            {
                Vector3 c = new Vector3(raw.x * mapScale, raw.y, raw.z * mapScale);
                AddExtraWorldBox(BlockType.Cloud, c, Quaternion.identity, new Vector3(76f * mapScale, 7f, 52f * mapScale));
                AddExtraWorldBox(BlockType.CloudPink, c + new Vector3(14f * mapScale, 4f, -6f * mapScale), Quaternion.identity, new Vector3(48f * mapScale, 5f, 36f * mapScale));
            }

            // Mây hoàng hôn trên bầu trời xa
            Vector3[] skyClouds = {
                new Vector3(-220f, 95f, 250f), new Vector3(-60f, 108f, 290f),
                new Vector3(90f, 100f, 295f),  new Vector3(235f, 88f, 230f)
            };
            foreach (var raw in skyClouds)
            {
                Vector3 c = new Vector3(raw.x * mapScale, raw.y, raw.z * mapScale);
                AddExtraWorldBox(BlockType.CloudPink, c, Quaternion.identity, new Vector3(68f * mapScale, 6f, 22f * mapScale));
                AddExtraWorldBox(BlockType.Cloud, c + new Vector3(-10f * mapScale, 4f, 0f), Quaternion.identity, new Vector3(42f * mapScale, 4.5f, 14f * mapScale));
            }

            // (Mặt Trời & Mặt Trăng chuyển động quỹ đạo thực được dựng trong CreateSunsetSkyDome)
        }

        private void CreateFloatingSkyLanterns(Transform parent, Dictionary<BlockType, Material> sharedMats)
        {
            var group = new GameObject("FloatingSkyLanterns");
            group.transform.SetParent(parent, false);

            var glowMat = sharedMats[BlockType.LanternGlow];
            var rimMat = sharedMats[BlockType.WoodDark];

            float mapScale = Mathf.Max(1f, cellSizeXZ / 2.0f);
            System.Random rng = new System.Random(51200);
            int count = 24;
            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f + (float)(rng.NextDouble() * 0.25);
                float dist = (235f + (float)(rng.NextDouble() * 85f)) * mapScale;
                float y = 18f + (float)(rng.NextDouble() * 58f);
                Vector3 pos = new Vector3(Mathf.Cos(angle) * dist, y, Mathf.Sin(angle) * dist);
                float scale = 1.6f + (float)(rng.NextDouble() * 1.4f);

                var lanternGo = new GameObject($"SkyLantern_{i}");
                lanternGo.transform.SetParent(group.transform, false);
                lanternGo.transform.localPosition = pos;
                lanternGo.transform.localScale = Vector3.one * scale;

                var body = new GameObject("Body");
                body.transform.SetParent(lanternGo.transform, false);
                body.transform.localScale = new Vector3(1.6f, 2.3f, 1.6f);
                body.AddComponent<MeshFilter>().sharedMesh = _unitCubeMesh;
                var bmr = body.AddComponent<MeshRenderer>();
                bmr.sharedMaterial = glowMat;
                bmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                var topRim = new GameObject("TopRim");
                topRim.transform.SetParent(lanternGo.transform, false);
                topRim.transform.localPosition = new Vector3(0f, 1.22f, 0f);
                topRim.transform.localScale = new Vector3(1.8f, 0.22f, 1.8f);
                topRim.AddComponent<MeshFilter>().sharedMesh = _unitCubeMesh;
                var topMr = topRim.AddComponent<MeshRenderer>();
                topMr.sharedMaterial = rimMat;
                topMr.shadowCastingMode = ShadowCastingMode.Off;
                topMr.receiveShadows = false;

                var botRim = new GameObject("BotRim");
                botRim.transform.SetParent(lanternGo.transform, false);
                botRim.transform.localPosition = new Vector3(0f, -1.22f, 0f);
                botRim.transform.localScale = new Vector3(1.35f, 0.22f, 1.35f);
                botRim.AddComponent<MeshFilter>().sharedMesh = _unitCubeMesh;
                var botMr = botRim.AddComponent<MeshRenderer>();
                botMr.sharedMaterial = rimMat;
                botMr.shadowCastingMode = ShadowCastingMode.Off;
                botMr.receiveShadows = false;

                _floatingLanterns.Add(new FloatingLantern
                {
                    Transform = lanternGo.transform,
                    BasePos = pos,
                    Phase = (float)(rng.NextDouble() * Mathf.PI * 2f),
                    Speed = 0.7f + (float)(rng.NextDouble() * 0.6f),
                    Amp = 1.8f + (float)(rng.NextDouble() * 2.2f),
                    SwayAmp = 0.9f + (float)(rng.NextDouble() * 1.2f)
                });
            }
        }

        private void FinalizeExtraProps(Transform parent, Dictionary<BlockType, Material> sharedMats)
        {
            var grouped = new Dictionary<BlockType, List<CombineInstance>>();
            for (int i = 0; i < _extraProps.Count; i++)
            {
                var t = _extraPropTypes[i];
                if (!grouped.TryGetValue(t, out var list))
                {
                    list = new List<CombineInstance>();
                    grouped[t] = list;
                }
                list.Add(_extraProps[i]);
            }

            foreach (var kvp in grouped)
            {
                var mesh = new Mesh { name = $"Props_{kvp.Key}" };
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.CombineMeshes(kvp.Value.ToArray(), true, true);
                _createdMeshes.Add(mesh);

                var go = new GameObject($"Props_{kvp.Key}");
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = sharedMats[kvp.Key];

                bool isWalkableOrSolidProp = IsSolidColliderBlock(kvp.Key);

                if (!isWalkableOrSolidProp)
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                if (kvp.Key == BlockType.Cloud || kvp.Key == BlockType.CloudPink || kvp.Key == BlockType.SunGlow)
                    mr.receiveShadows = false;

                if (generateColliderForRaycast && isWalkableOrSolidProp)
                    go.AddComponent<MeshCollider>().sharedMesh = mesh;
                else if (Application.isPlaying)
                    mesh.UploadMeshData(true); // Giải phóng bản sao CPU cho mây, hoa cỏ, mặt trời trang trí
            }
        }

        private void CreateWarmPointLight(Transform parent, string name, Vector3 pos, Color color, float range, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            _warmSceneLights.Add(l);
            _warmSceneBaseIntensities.Add(intensity);
        }

        private void CreateSunsetSkyDome(Transform parent)
        {
            var skyGo = new GameObject("SunsetSkyDome");
            skyGo.transform.SetParent(parent, false);

            int segs = SkyDomeSegs, rings = SkyDomeRings;
            float radius = Mathf.Max(1050f, gridHalfSize * cellSizeXZ * 2.15f);
            var verts = new List<Vector3>((rings + 1) * (segs + 1));
            var colors = new Color[(rings + 1) * (segs + 1)];
            var tris = new List<int>(rings * segs * 6);

            int idx = 0;
            for (int r = 0; r <= rings; r++)
            {
                float v = (float)r / rings;
                float phi = v * Mathf.PI;
                float y = Mathf.Cos(phi) * radius;
                float rad = Mathf.Sin(phi) * radius;

                for (int s = 0; s <= segs; s++)
                {
                    float theta = (float)s / segs * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(theta) * rad, y, Mathf.Sin(theta) * rad));
                    colors[idx++] = Color.white;
                }
            }

            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int i0 = r * (segs + 1) + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + (segs + 1);
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }

            _skyDomeColors = colors;
            _skyDomeMesh = new Mesh { name = "DynamicDayNightSkyDomeMesh" };
            _skyDomeMesh.MarkDynamic();
            _skyDomeMesh.SetVertices(verts);
            _skyDomeMesh.SetColors(_skyDomeColors);
            _skyDomeMesh.SetTriangles(tris, 0);
            _createdMeshes.Add(_skyDomeMesh);

            skyGo.AddComponent<MeshFilter>().sharedMesh = _skyDomeMesh;
            var mr = skyGo.AddComponent<MeshRenderer>();
            Shader skyShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                               ?? Shader.Find("Sprites/Default")
                               ?? Shader.Find("Universal Render Pipeline/Unlit");
            var skyMat = new Material(skyShader) { name = "Mat_DynamicSkyDome" };
            _createdMaterials.Add(skyMat);
            mr.sharedMaterial = skyMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            // Hệ Thiên Thể (Mặt Trời + Mặt Trăng Bạc + Vòm 180 Ngôi Sao Lấp Lánh)
            CreateCelestialBodiesAndStars(parent);
        }

        private void CreateCelestialBodiesAndStars(Transform parent)
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");

            var pivotGo = new GameObject("CelestialOrbitPivot");
            pivotGo.transform.SetParent(parent, false);
            _celestialPivot = pivotGo.transform;

            // 1. MẶT TRỜI (Lõi phát sáng chói + Quầng sáng rộng) bay theo quỹ đạo vòng cung trên vòm trời
            var sunRoot = new GameObject("DynamicSun");
            sunRoot.transform.SetParent(_celestialPivot, false);
            _sunVisualTr = sunRoot.transform;

            var sunCore = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sunCore.name = "SunCore";
            if (Application.isPlaying) Destroy(sunCore.GetComponent<Collider>());
            else DestroyImmediate(sunCore.GetComponent<Collider>());
            sunCore.transform.SetParent(sunRoot.transform, false);
            sunCore.transform.localScale = Vector3.one * 44f;
            _sunCoreMat = new Material(unlit) { name = "Mat_DynamicSunCore" };
            _createdMaterials.Add(_sunCoreMat);
            var sunCoreMr = sunCore.GetComponent<MeshRenderer>();
            sunCoreMr.sharedMaterial = _sunCoreMat;
            sunCoreMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sunCoreMr.receiveShadows = false;

            var sunHalo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sunHalo.name = "SunHalo";
            if (Application.isPlaying) Destroy(sunHalo.GetComponent<Collider>());
            else DestroyImmediate(sunHalo.GetComponent<Collider>());
            sunHalo.transform.SetParent(sunRoot.transform, false);
            sunHalo.transform.localScale = Vector3.one * 86f;
            _sunHaloMat = CreateTransparentSkyMat(unlit, new Color(1.0f, 0.78f, 0.35f, 0.28f), true);
            _createdMaterials.Add(_sunHaloMat);
            var sunHaloMr = sunHalo.GetComponent<MeshRenderer>();
            sunHaloMr.sharedMaterial = _sunHaloMat;
            sunHaloMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sunHaloMr.receiveShadows = false;

            // 2. MẶT TRĂNG BẠC (Đối diện 180° với Mặt Trời — tỏa ánh xanh bạc huyền ảo vào ban đêm!)
            var moonRoot = new GameObject("DynamicMoon");
            moonRoot.transform.SetParent(_celestialPivot, false);
            _moonVisualTr = moonRoot.transform;

            var moonCore = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            moonCore.name = "MoonCore";
            if (Application.isPlaying) Destroy(moonCore.GetComponent<Collider>());
            else DestroyImmediate(moonCore.GetComponent<Collider>());
            moonCore.transform.SetParent(moonRoot.transform, false);
            moonCore.transform.localScale = Vector3.one * 34f;
            _moonCoreMat = new Material(unlit) { name = "Mat_DynamicMoonCore" };
            _moonCoreMat.SetColor("_BaseColor", new Color(1.85f, 2.05f, 2.45f, 1f));
            _moonCoreMat.color = new Color(1.85f, 2.05f, 2.45f, 1f);
            _createdMaterials.Add(_moonCoreMat);
            var moonCoreMr = moonCore.GetComponent<MeshRenderer>();
            moonCoreMr.sharedMaterial = _moonCoreMat;
            moonCoreMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            moonCoreMr.receiveShadows = false;

            var moonHalo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            moonHalo.name = "MoonHalo";
            if (Application.isPlaying) Destroy(moonHalo.GetComponent<Collider>());
            else DestroyImmediate(moonHalo.GetComponent<Collider>());
            moonHalo.transform.SetParent(moonRoot.transform, false);
            moonHalo.transform.localScale = Vector3.one * 74f;
            var moonHaloMat = CreateTransparentSkyMat(unlit, new Color(0.45f, 0.68f, 1.0f, 0.24f), true);
            _createdMaterials.Add(moonHaloMat);
            var moonHaloMr = moonHalo.GetComponent<MeshRenderer>();
            moonHaloMr.sharedMaterial = moonHaloMat;
            moonHaloMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            moonHaloMr.receiveShadows = false;

            // 3. VÒM 180 NGÔI SAO LẤP LÁNH (1 Mesh gộp duy nhất = 1 Draw Call siêu nhẹ!)
            var starsGo = new GameObject("NightStarField");
            starsGo.transform.SetParent(parent, false);
            _starFieldTr = starsGo.transform;

            const int starCount = 180;
            var sVerts = new List<Vector3>(starCount * 4);
            var sTris = new List<int>(starCount * 6);
            System.Random rng = new System.Random(20261125);
            for (int i = 0; i < starCount; i++)
            {
                float az = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float elev = Mathf.Lerp(0.14f, Mathf.PI * 0.48f, (float)rng.NextDouble());
                float dist = Mathf.Max(960f, gridHalfSize * cellSizeXZ * 1.95f);
                Vector3 dir = new Vector3(
                    Mathf.Cos(elev) * Mathf.Cos(az),
                    Mathf.Sin(elev),
                    Mathf.Cos(elev) * Mathf.Sin(az));
                Vector3 center = dir * dist;

                Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
                if (right.sqrMagnitude < 0.001f) right = Vector3.right;
                Vector3 up = Vector3.Cross(dir, right).normalized;

                float sz = (i % 7 == 0) ? 4.4f : (i % 3 == 0 ? 2.8f : 1.8f);
                int b = sVerts.Count;
                sVerts.Add(center - right * sz);
                sVerts.Add(center + up * sz);
                sVerts.Add(center + right * sz);
                sVerts.Add(center - up * sz);
                sTris.Add(b); sTris.Add(b + 1); sTris.Add(b + 2);
                sTris.Add(b); sTris.Add(b + 2); sTris.Add(b + 3);
            }

            var starMesh = new Mesh { name = "NightStarFieldMesh" };
            starMesh.SetVertices(sVerts);
            starMesh.SetTriangles(sTris, 0);
            starMesh.RecalculateBounds();
            if (Application.isPlaying) starMesh.UploadMeshData(true);
            _createdMeshes.Add(starMesh);

            starsGo.AddComponent<MeshFilter>().sharedMesh = starMesh;
            _starFieldMat = CreateTransparentSkyMat(unlit, new Color(1.5f, 1.75f, 2.2f, 0f), true);
            _createdMaterials.Add(_starFieldMat);
            var starMr = starsGo.AddComponent<MeshRenderer>();
            starMr.sharedMaterial = _starFieldMat;
            starMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            starMr.receiveShadows = false;
        }

        private static Material CreateTransparentSkyMat(Shader shader, Color col, bool additive)
        {
            var mat = new Material(shader);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            mat.color = col;
            return mat;
        }

        private Mesh CreateUnitQuadMesh()
        {
            var mesh = new Mesh { name = "SakuraPetalQuadMesh" };
            mesh.SetVertices(new List<Vector3>
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f)
            });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 }, 0);
            mesh.RecalculateBounds();
            _createdMeshes.Add(mesh);
            return mesh;
        }

        private void CreateSakuraPetalsVFX(Transform parent)
        {
            var vfxGo = new GameObject("SakuraPetalsVFX");
            vfxGo.transform.SetParent(parent, false);
            vfxGo.transform.localPosition = new Vector3(0f, 18.0f, 0f);

            var ps = vfxGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5.5f, 8.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.26f, 0.44f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 0.055f;
            main.maxParticles = 76;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.48f, 0.74f, 1.0f),
                new Color(1.0f, 0.82f, 0.92f, 1.0f));

            var emission = ps.emission;
            emission.rateOverTime = 11f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 15.0f;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(0.35f, 0.85f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.9f, -0.4f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.25f);

            var noise = ps.noise;
            noise.enabled = false;

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-1.8f, 1.8f);
            rot.y = new ParticleSystem.MinMaxCurve(-2.2f, 2.2f);
            rot.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);

            var psr = vfxGo.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = CreateUnitQuadMesh();
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            psr.receiveShadows = false;
            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                                    ?? Shader.Find("Universal Render Pipeline/Unlit")
                                    ?? Shader.Find("Sprites/Default");
            var petalMat = new Material(particleShader) { name = "Mat_SakuraPetal" };
            petalMat.color = new Color(1.0f, 0.72f, 0.85f, 1f);
            _createdMaterials.Add(petalMat);
            psr.sharedMaterial = petalMat;

            ps.Play();
        }

        private Material GetMaterialForType(Shader shader, BlockType type)
        {
            var mat = new Material(shader) { name = $"Mat_{type}" };

            // Mặc định chất liệu lì thực tế (hết bóng nhựa!), chỉ nước & tinh thể mới có phản xạ bóng cao
            SetPropIfPresent(mat, "_Smoothness", 0.06f);
            SetPropIfPresent(mat, "_GridScale", cellSizeXZ);
            SetPropIfPresent(mat, "_GrainStrength", 0.16f);
            SetPropIfPresent(mat, "_GrainScale", 2.4f);
            SetPropIfPresent(mat, "_BumpStrength", 0.48f);
            SetPropIfPresent(mat, "_EdgeDarken", 0.14f);
            SetPropIfPresent(mat, "_RimStrength", 0.05f);
            SetPropIfPresent(mat, "_MaterialStyle", 0.0f);
            SetPropIfPresent(mat, "_IsWater", 0.0f);
            if (mat.HasProperty("_EmissionColor"))
                mat.SetColor("_EmissionColor", Color.black);

            Color baseCol = Color.white;
            switch (type)
            {
                case BlockType.Grass:
                    baseCol = new Color(0.32f, 0.56f, 0.21f);
                    SetPropIfPresent(mat, "_MaterialStyle", 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.05f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.18f);
                    SetPropIfPresent(mat, "_GrainScale", 2.6f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.45f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.11f);
                    SetPropIfPresent(mat, "_RimStrength", 0.08f);
                    break;
                case BlockType.GrassLight:
                    baseCol = new Color(0.45f, 0.65f, 0.25f);
                    SetPropIfPresent(mat, "_MaterialStyle", 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.05f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.18f);
                    SetPropIfPresent(mat, "_GrainScale", 2.6f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.42f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.10f);
                    SetPropIfPresent(mat, "_RimStrength", 0.09f);
                    break;
                case BlockType.GrassDark:
                    baseCol = new Color(0.22f, 0.44f, 0.17f);
                    SetPropIfPresent(mat, "_MaterialStyle", 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.04f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.19f);
                    SetPropIfPresent(mat, "_GrainScale", 2.8f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.48f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.12f);
                    break;
                case BlockType.DirtPath:
                    baseCol = new Color(0.68f, 0.50f, 0.31f);
                    SetPropIfPresent(mat, "_MaterialStyle", 0.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.05f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.20f);
                    SetPropIfPresent(mat, "_GrainScale", 3.1f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.58f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.11f);
                    break;
                case BlockType.DirtRim:
                    baseCol = new Color(0.46f, 0.31f, 0.19f);
                    SetPropIfPresent(mat, "_MaterialStyle", 0.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.04f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.22f);
                    SetPropIfPresent(mat, "_GrainScale", 3.0f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.65f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.14f);
                    break;
                case BlockType.RedMesa:
                    baseCol = new Color(0.71f, 0.35f, 0.19f);
                    SetPropIfPresent(mat, "_MaterialStyle", 0.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.06f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.23f);
                    SetPropIfPresent(mat, "_GrainScale", 2.2f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.72f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.17f);
                    break;
                case BlockType.RedMesaDark:
                    baseCol = new Color(0.54f, 0.24f, 0.14f);
                    SetPropIfPresent(mat, "_MaterialStyle", 0.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.05f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.24f);
                    SetPropIfPresent(mat, "_GrainScale", 2.2f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.75f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.18f);
                    break;
                case BlockType.Sand:
                    baseCol = new Color(0.79f, 0.69f, 0.47f);
                    SetPropIfPresent(mat, "_MaterialStyle", 3.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.07f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.16f);
                    SetPropIfPresent(mat, "_GrainScale", 3.6f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.34f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.08f);
                    break;
                case BlockType.Stone:
                    baseCol = new Color(0.46f, 0.44f, 0.50f);
                    SetPropIfPresent(mat, "_MaterialStyle", 0.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.09f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.22f);
                    SetPropIfPresent(mat, "_GrainScale", 2.3f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.74f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.18f);
                    break;
                case BlockType.StoneDark:
                    baseCol = new Color(0.32f, 0.31f, 0.38f);
                    SetPropIfPresent(mat, "_MaterialStyle", 0.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.08f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.24f);
                    SetPropIfPresent(mat, "_GrainScale", 2.3f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.78f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.19f);
                    break;
                case BlockType.StoneLight:
                    baseCol = new Color(0.64f, 0.62f, 0.66f);
                    SetPropIfPresent(mat, "_MaterialStyle", 0.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.10f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.20f);
                    SetPropIfPresent(mat, "_GrainScale", 2.4f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.65f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.16f);
                    break;
                case BlockType.Snow:
                    baseCol = new Color(0.88f, 0.91f, 0.96f);
                    SetPropIfPresent(mat, "_MaterialStyle", 3.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.16f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.09f);
                    SetPropIfPresent(mat, "_GrainScale", 2.8f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.28f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.07f);
                    break;
                case BlockType.CrystalPurple:
                    baseCol = new Color(0.56f, 0.22f, 0.84f);
                    SetPropIfPresent(mat, "_MaterialStyle", 3.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.78f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.35f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.45f, 0.12f, 0.75f));
                    break;
                case BlockType.Wood:
                    baseCol = new Color(0.50f, 0.31f, 0.17f);
                    SetPropIfPresent(mat, "_MaterialStyle", 2.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.07f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.22f);
                    SetPropIfPresent(mat, "_GrainScale", 3.2f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.70f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.16f);
                    break;
                case BlockType.WoodDark:
                    baseCol = new Color(0.32f, 0.19f, 0.11f);
                    SetPropIfPresent(mat, "_MaterialStyle", 2.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.06f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.23f);
                    SetPropIfPresent(mat, "_GrainScale", 3.2f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.74f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.17f);
                    break;
                case BlockType.RoofTile:
                    baseCol = new Color(0.54f, 0.22f, 0.18f);
                    SetPropIfPresent(mat, "_MaterialStyle", 0.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.12f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.55f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.18f);
                    break;
                case BlockType.SailWhite:
                    baseCol = new Color(0.88f, 0.84f, 0.76f);
                    SetPropIfPresent(mat, "_MaterialStyle", 4.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.04f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.15f);
                    break;
                case BlockType.Water:
                    baseCol = new Color(0.11f, 0.46f, 0.72f);
                    SetPropIfPresent(mat, "_IsWater", 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.90f);
                    SetPropIfPresent(mat, "_WaterWaveSpeed", 1.85f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.0f);
                    SetPropIfPresent(mat, "_RimStrength", 0.0f);
                    break;
                case BlockType.WaterFoam:
                    baseCol = new Color(0.80f, 0.90f, 0.95f);
                    SetPropIfPresent(mat, "_MaterialStyle", 4.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.10f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.08f, 0.12f, 0.16f));
                    break;
                case BlockType.SakuraLeaf:
                    baseCol = new Color(0.88f, 0.46f, 0.66f);
                    SetPropIfPresent(mat, "_MaterialStyle", 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.04f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.14f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.36f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.08f);
                    SetPropIfPresent(mat, "_RimStrength", 0.22f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.10f, 0.03f, 0.06f));
                    break;
                case BlockType.SakuraLeafLight:
                    baseCol = new Color(0.94f, 0.70f, 0.80f);
                    SetPropIfPresent(mat, "_MaterialStyle", 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.04f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.12f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.30f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.06f);
                    SetPropIfPresent(mat, "_RimStrength", 0.26f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.14f, 0.06f, 0.09f));
                    break;
                case BlockType.SakuraLeafDeep:
                    baseCol = new Color(0.72f, 0.24f, 0.48f);
                    SetPropIfPresent(mat, "_MaterialStyle", 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.04f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.15f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.38f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.09f);
                    SetPropIfPresent(mat, "_RimStrength", 0.18f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.06f, 0.01f, 0.04f));
                    break;
                case BlockType.GreenLeaf:
                    baseCol = new Color(0.24f, 0.49f, 0.19f);
                    SetPropIfPresent(mat, "_MaterialStyle", 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.04f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.18f);
                    SetPropIfPresent(mat, "_GrainScale", 2.9f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.46f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.12f);
                    SetPropIfPresent(mat, "_RimStrength", 0.12f);
                    break;
                case BlockType.GreenLeafDark:
                    baseCol = new Color(0.15f, 0.36f, 0.15f);
                    SetPropIfPresent(mat, "_MaterialStyle", 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.04f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.18f);
                    SetPropIfPresent(mat, "_GrainScale", 2.9f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.48f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.12f);
                    SetPropIfPresent(mat, "_RimStrength", 0.10f);
                    break;
                case BlockType.PineLeaf:
                    baseCol = new Color(0.14f, 0.34f, 0.20f);
                    SetPropIfPresent(mat, "_MaterialStyle", 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.04f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.18f);
                    SetPropIfPresent(mat, "_GrainScale", 3.0f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.48f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.12f);
                    break;
                case BlockType.VineGreen:
                    baseCol = new Color(0.24f, 0.46f, 0.19f);
                    SetPropIfPresent(mat, "_MaterialStyle", 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.04f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.15f);
                    SetPropIfPresent(mat, "_GrainScale", 3.2f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.35f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.08f);
                    SetPropIfPresent(mat, "_RimStrength", 0.14f);
                    break;
                case BlockType.Cloud:
                    baseCol = new Color(0.95f, 0.89f, 0.90f);
                    SetPropIfPresent(mat, "_MaterialStyle", 4.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.0f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.0f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.0f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.0f);
                    SetPropIfPresent(mat, "_RimStrength", 0.0f);
                    break;
                case BlockType.CloudPink:
                    baseCol = new Color(0.92f, 0.68f, 0.66f);
                    SetPropIfPresent(mat, "_MaterialStyle", 4.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.0f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.0f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.0f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.0f);
                    SetPropIfPresent(mat, "_RimStrength", 0.0f);
                    break;
                case BlockType.FlowerYellow:
                    baseCol = new Color(0.94f, 0.80f, 0.22f);
                    SetPropIfPresent(mat, "_MaterialStyle", 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.05f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.16f, 0.12f, 0.02f));
                    break;
                case BlockType.FlowerPink:
                    baseCol = new Color(0.92f, 0.42f, 0.66f);
                    SetPropIfPresent(mat, "_MaterialStyle", 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.05f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.14f, 0.04f, 0.08f));
                    break;
                case BlockType.FlowerWhite:
                    baseCol = new Color(0.93f, 0.92f, 0.88f);
                    SetPropIfPresent(mat, "_MaterialStyle", 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.05f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.08f, 0.08f, 0.08f));
                    break;
                case BlockType.LanternGlow:
                    baseCol = new Color(1.0f, 0.92f, 0.44f);
                    SetPropIfPresent(mat, "_MaterialStyle", 4.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.0f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.0f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.0f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.0f);
                    SetPropIfPresent(mat, "_RimStrength", 0.0f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(6.2f, 3.8f, 0.95f));
                    break;
                case BlockType.CaveFireGlow:
                    baseCol = new Color(1.0f, 0.52f, 0.10f);
                    SetPropIfPresent(mat, "_MaterialStyle", 4.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.0f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.0f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.0f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.0f);
                    SetPropIfPresent(mat, "_RimStrength", 0.0f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(3.6f, 1.35f, 0.22f));
                    break;
                case BlockType.SunGlow:
                    baseCol = new Color(1.0f, 0.95f, 0.78f);
                    SetPropIfPresent(mat, "_MaterialStyle", 4.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.0f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.0f);
                    SetPropIfPresent(mat, "_BumpStrength", 0.0f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.0f);
                    SetPropIfPresent(mat, "_RimStrength", 0.0f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(4.2f, 2.8f, 1.25f));
                    break;
            }

            if (mapThemeId == 1)
                ApplyVolcanicThemeOverrides(type, mat, ref baseCol);

            mat.color = baseCol;
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", baseCol);
            return mat;
        }

        private void ApplyVolcanicThemeOverrides(BlockType type, Material mat, ref Color baseCol)
        {
            switch (type)
            {
                case BlockType.Grass:
                    baseCol = new Color(0.24f, 0.19f, 0.21f);
                    break;
                case BlockType.GrassLight:
                    baseCol = new Color(0.34f, 0.23f, 0.21f);
                    break;
                case BlockType.GrassDark:
                    baseCol = new Color(0.16f, 0.13f, 0.17f);
                    break;
                case BlockType.DirtPath:
                case BlockType.DirtRim:
                    baseCol = new Color(0.36f, 0.19f, 0.14f);
                    break;
                case BlockType.Sand:
                    // Màu xương rồng cổ đại ngà vàng cho Đấu Trường Bộ Xương Rồng Tây Bắc
                    baseCol = new Color(0.92f, 0.86f, 0.74f);
                    break;
                case BlockType.RedMesa:
                    baseCol = new Color(0.66f, 0.22f, 0.14f);
                    break;
                case BlockType.RedMesaDark:
                    baseCol = new Color(0.33f, 0.12f, 0.10f);
                    break;
                case BlockType.Stone:
                case BlockType.StoneLight:
                    baseCol = new Color(0.29f, 0.25f, 0.31f);
                    break;
                case BlockType.StoneDark:
                    baseCol = new Color(0.13f, 0.11f, 0.16f);
                    break;
                case BlockType.Snow:
                    // Mặt băng tuyết ánh xanh lam cho Đảo Pha Lê Băng Xanh (Cổng Map 3)
                    baseCol = new Color(0.76f, 0.92f, 1.0f);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", new Color(0.14f, 0.34f, 0.48f));
                    }
                    break;
                case BlockType.CrystalPurple:
                    // Cụm tinh thể pha lê băng xanh phát sáng quanh Cổng Map 3
                    baseCol = new Color(0.22f, 0.90f, 1.0f);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", new Color(0.28f, 1.35f, 1.65f));
                    }
                    break;
                case BlockType.Water:
                    baseCol = new Color(1.0f, 0.34f, 0.06f);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", new Color(1.45f, 0.38f, 0.05f));
                    }
                    break;
                case BlockType.WaterFoam:
                    baseCol = new Color(1.0f, 0.72f, 0.18f);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", new Color(1.8f, 0.85f, 0.18f));
                    }
                    break;
                case BlockType.SakuraLeaf:
                case BlockType.SakuraLeafLight:
                case BlockType.SakuraLeafDeep:
                    baseCol = type == BlockType.SakuraLeafLight
                        ? new Color(1.0f, 0.54f, 0.14f)
                        : (type == BlockType.SakuraLeaf ? new Color(0.88f, 0.26f, 0.08f) : new Color(0.55f, 0.11f, 0.07f));
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", baseCol * 0.45f);
                    }
                    break;
                case BlockType.GreenLeaf:
                case BlockType.GreenLeafDark:
                case BlockType.PineLeaf:
                case BlockType.VineGreen:
                    baseCol = new Color(0.42f, 0.14f, 0.09f);
                    break;
                case BlockType.FlowerPink:
                case BlockType.FlowerYellow:
                case BlockType.FlowerWhite:
                    baseCol = new Color(1.0f, 0.48f, 0.12f);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", new Color(1.1f, 0.36f, 0.06f));
                    }
                    break;
                case BlockType.Cloud:
                case BlockType.CloudPink:
                    baseCol = new Color(0.28f, 0.16f, 0.18f);
                    break;
            }
        }

        private void SetPropIfPresent(Material mat, string prop, float value)
        {
            if (mat.HasProperty(prop))
                mat.SetFloat(prop, value);
        }

        private void ApplySunsetAtmosphere()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;

            // Tìm ánh nắng chính (Directional Light)
            _mainDirLight = null;
            var lights = FindObjectsByType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                var l = lights[i];
                if (l != null && l.type == LightType.Directional)
                {
                    _mainDirLight = l;
                    _mainDirLight.shadows = LightShadows.Soft;
                    _mainDirLight.shadowStrength = 0.78f;
                    _mainDirLight.shadowBias = 0.04f;
                    _mainDirLight.shadowNormalBias = 0.35f;
                    break;
                }
            }

            // Gắn Global Cinematic Post-Processing Volume (ACES + Color Grading + Split Toning Nóng/Lạnh)
            if (_containerTransform != null)
            {
                var volGo = new GameObject("__CinematicPostVolume");
                volGo.hideFlags = HideFlags.DontSave;
                volGo.transform.SetParent(_containerTransform, false);

                var vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.priority = 10f;

                _runtimePostProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                _runtimePostProfile.hideFlags = HideFlags.DontSave;

                var tm = _runtimePostProfile.Add<Tonemapping>(true);
                tm.mode.Override(TonemappingMode.ACES);

                _postColorAdj = _runtimePostProfile.Add<ColorAdjustments>(true);
                _postColorAdj.postExposure.Override(0.06f);
                _postColorAdj.contrast.Override(12f);
                _postColorAdj.saturation.Override(-7f);

                _postSplitToning = _runtimePostProfile.Add<SplitToning>(true);
                _postSplitToning.shadows.Override(new Color(0.42f, 0.45f, 0.58f, 1f));
                _postSplitToning.highlights.Override(new Color(0.62f, 0.54f, 0.45f, 1f));
                _postSplitToning.balance.Override(-10f);

                var bloom = _runtimePostProfile.Add<Bloom>(true);
                bloom.threshold.Override(1.18f);
                bloom.intensity.Override(0.50f);
                bloom.scatter.Override(0.58f);
                bloom.highQualityFiltering.Override(true);

                var vig = _runtimePostProfile.Add<Vignette>(true);
                vig.intensity.Override(0.22f);
                vig.smoothness.Override(0.42f);

                vol.sharedProfile = _runtimePostProfile;
            }

            _lastAppliedTimeOfDay = -1f;
            ApplyDayNightState(timeOfDay);
        }

        private struct TimeKeyColor
        {
            public float Time;
            public Color Zenith, MidSky, Horizon, Below;
            public Color Fog, AmbSky, AmbEq, AmbGround;
            public Color LightColor;
            public float LightIntensity;
            public Color CloudMain, CloudAccent;
            public float NightFactor;
        }

        private static readonly TimeKeyColor[] DayNightKeys =
        {
            // 0.00 — BÌNH MINH (06:00)
            new TimeKeyColor
            {
                Time = 0.00f,
                Zenith = new Color(0.22f, 0.36f, 0.68f),
                MidSky = new Color(0.84f, 0.56f, 0.64f),
                Horizon = new Color(1.00f, 0.78f, 0.52f),
                Below = new Color(0.34f, 0.54f, 0.76f),
                Fog = new Color(0.86f, 0.70f, 0.68f),
                AmbSky = new Color(0.56f, 0.56f, 0.72f),
                AmbEq = new Color(0.84f, 0.66f, 0.56f),
                AmbGround = new Color(0.24f, 0.20f, 0.26f),
                LightColor = new Color(1.00f, 0.86f, 0.68f),
                LightIntensity = 1.25f,
                CloudMain = new Color(0.98f, 0.91f, 0.88f),
                CloudAccent = new Color(0.96f, 0.74f, 0.72f),
                NightFactor = 0.18f
            },
            // 0.25 — BAN NGÀY NẮNG TRONG (12:00)
            new TimeKeyColor
            {
                Time = 0.25f,
                Zenith = new Color(0.16f, 0.46f, 0.90f),
                MidSky = new Color(0.42f, 0.72f, 0.98f),
                Horizon = new Color(0.76f, 0.90f, 1.00f),
                Below = new Color(0.30f, 0.64f, 0.90f),
                Fog = new Color(0.74f, 0.86f, 0.96f),
                AmbSky = new Color(0.56f, 0.74f, 0.96f),
                AmbEq = new Color(0.72f, 0.80f, 0.86f),
                AmbGround = new Color(0.26f, 0.28f, 0.26f),
                LightColor = new Color(1.00f, 0.97f, 0.90f),
                LightIntensity = 1.60f,
                CloudMain = new Color(0.98f, 0.99f, 1.00f),
                CloudAccent = new Color(0.86f, 0.92f, 0.98f),
                NightFactor = 0.00f
            },
            // 0.56 — HOÀNG HÔN RỰC RỠ (17:45)
            new TimeKeyColor
            {
                Time = 0.56f,
                Zenith = new Color(0.42f, 0.28f, 0.68f),
                MidSky = new Color(0.92f, 0.44f, 0.54f),
                Horizon = new Color(1.00f, 0.68f, 0.34f),
                Below = new Color(0.26f, 0.52f, 0.76f),
                Fog = new Color(0.78f, 0.56f, 0.60f),
                AmbSky = new Color(0.56f, 0.44f, 0.62f),
                AmbEq = new Color(0.78f, 0.54f, 0.44f),
                AmbGround = new Color(0.20f, 0.16f, 0.24f),
                LightColor = new Color(1.00f, 0.84f, 0.66f),
                LightIntensity = 1.42f,
                CloudMain = new Color(0.95f, 0.87f, 0.86f),
                CloudAccent = new Color(0.92f, 0.64f, 0.62f),
                NightFactor = 0.22f
            },
            // 0.72 — CHẬP TỐI DỊU MÁT (19:30)
            new TimeKeyColor
            {
                Time = 0.72f,
                Zenith = new Color(0.06f, 0.08f, 0.24f),
                MidSky = new Color(0.18f, 0.14f, 0.36f),
                Horizon = new Color(0.42f, 0.24f, 0.40f),
                Below = new Color(0.06f, 0.10f, 0.22f),
                Fog = new Color(0.18f, 0.16f, 0.30f),
                AmbSky = new Color(0.22f, 0.24f, 0.44f),
                AmbEq = new Color(0.28f, 0.22f, 0.36f),
                AmbGround = new Color(0.10f, 0.10f, 0.16f),
                LightColor = new Color(0.68f, 0.76f, 1.00f),
                LightIntensity = 0.68f,
                CloudMain = new Color(0.32f, 0.30f, 0.44f),
                CloudAccent = new Color(0.44f, 0.28f, 0.42f),
                NightFactor = 0.78f
            },
            // 0.86 — ĐÊM HUYỀN ẢO TRĂNG SAO (00:00)
            new TimeKeyColor
            {
                Time = 0.86f,
                Zenith = new Color(0.02f, 0.04f, 0.12f),
                MidSky = new Color(0.05f, 0.09f, 0.22f),
                Horizon = new Color(0.10f, 0.16f, 0.32f),
                Below = new Color(0.02f, 0.05f, 0.14f),
                Fog = new Color(0.08f, 0.12f, 0.24f),
                AmbSky = new Color(0.16f, 0.24f, 0.42f),
                AmbEq = new Color(0.15f, 0.20f, 0.34f),
                AmbGround = new Color(0.08f, 0.10f, 0.16f),
                LightColor = new Color(0.62f, 0.78f, 1.00f),
                LightIntensity = 0.62f,
                CloudMain = new Color(0.22f, 0.28f, 0.44f),
                CloudAccent = new Color(0.18f, 0.22f, 0.36f),
                NightFactor = 1.00f
            }
        };

        /// <summary>
        /// Chuyển nhanh sang thời khắc tiếp theo (Hoàng Hôn -> Đêm Trăng Sao -> Bình Minh -> Trưa Nắng) khi bấm phím [T] hoặc nút HUD.
        /// </summary>
        public string CycleTimeOfDayPreset()
        {
            float t = Mathf.Repeat(timeOfDay, 1f);
            string label;
            if (t < 0.14f || t >= 0.98f)
            {
                timeOfDay = 0.25f;
                label = GameSettingsManager.L("BAN NGÀY NẮNG TRONG (12:00)", "SUNNY NOON (12:00)");
            }
            else if (t < 0.46f)
            {
                // Đặt Hoàng Hôn ngay trước Ban Đêm đúng 60 giây để kích hoạt thông báo & đếm ngược Boss 01:00!
                float leadNorm = Mathf.Clamp(BossWarningLeadSeconds / Mathf.Max(60f, fullDayDurationSeconds), 0.01f, 0.14f);
                timeOfDay = Mathf.Clamp(NightStartTime - leadNorm + 0.0002f, 0.50f, NightStartTime - 0.002f);
                _bossWarningSentThisCycle = false;
                label = GameSettingsManager.L("HOÀNG HÔN RỰC RỠ (17:59)", "GOLDEN SUNSET (17:59)");
            }
            else if (t < 0.68f)
            {
                timeOfDay = 0.70f; // Bắt đầu từ ĐẦU ĐÊM (>= 0.68) để lần bấm kế tiếp nhảy ngay sang Bình Minh, không bị kẹt!
                _bossWarningSentThisCycle = false;
                label = GameSettingsManager.L("ĐÊM TRĂNG SAO (00:00)", "STARRY NIGHT (00:00)");
            }
            else
            {
                timeOfDay = 0.01f;
                _bossWarningSentThisCycle = false;
                label = GameSettingsManager.L("BÌNH MINH SƯƠNG SỚM (06:00)", "MISTY DAWN (06:00)");
            }

            _lastAppliedTimeOfDay = -1f;
            ApplyDayNightState(timeOfDay);
            if (Application.isPlaying) UpdateNightBossCountdownAlert();
            return label;
        }

        private void UpdateNightBossCountdownAlert()
        {
            if (mapThemeId != 0 || IsNightTime)
            {
                _bossWarningSentThisCycle = false;
                return;
            }

            float secsLeft = SecondsUntilNightBoss;
            if (secsLeft < 0f || secsLeft > BossWarningLeadSeconds + 2f)
            {
                _bossWarningSentThisCycle = false;
                return;
            }

            if (secsLeft > 0f && secsLeft <= BossWarningLeadSeconds && !_bossWarningSentThisCycle)
            {
                _bossWarningSentThisCycle = true;
                ProceduralEnemy.TriggerNightBossWarning(secsLeft);
            }
        }

        public string GetTimeOfDayShortLabel()
        {
            float t = Mathf.Repeat(timeOfDay, 1f);
            if (t < 0.14f || t >= 0.98f) return GameSettingsManager.L("BÌNH MINH", "DAWN");
            if (t < 0.46f) return GameSettingsManager.L("BAN NGÀY", "DAY");
            if (t < 0.68f) return GameSettingsManager.L("HOÀNG HÔN", "SUNSET");
            return GameSettingsManager.L("BAN ĐÊM", "NIGHT");
        }

        private void ApplyDayNightState(float t)
        {
            t = Mathf.Repeat(t, 1f);
            _lastAppliedTimeOfDay = t;

            // Tìm cặp key thời gian bao quanh t (có wrap-around 0.86 -> 1.00/0.00 mượt tuyệt đối!)
            int count = DayNightKeys.Length;
            int idxA = count - 1;
            int idxB = 0;
            for (int i = 0; i < count; i++)
            {
                if (t >= DayNightKeys[i].Time)
                {
                    idxA = i;
                    idxB = (i + 1) % count;
                }
            }

            TimeKeyColor a = DayNightKeys[idxA];
            TimeKeyColor b = DayNightKeys[idxB];
            float span = (idxB > idxA) ? (b.Time - a.Time) : ((1f - a.Time) + b.Time);
            float dist = (t >= a.Time) ? (t - a.Time) : ((1f - a.Time) + t);
            float f = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(dist / Mathf.Max(0.001f, span)));

            Color zenith = Color.Lerp(a.Zenith, b.Zenith, f);
            Color midSky = Color.Lerp(a.MidSky, b.MidSky, f);
            Color horizon = Color.Lerp(a.Horizon, b.Horizon, f);
            Color below = Color.Lerp(a.Below, b.Below, f);
            Color fogCol = Color.Lerp(a.Fog, b.Fog, f);
            Color ambSky = Color.Lerp(a.AmbSky, b.AmbSky, f);
            Color ambEq = Color.Lerp(a.AmbEq, b.AmbEq, f);
            Color ambGnd = Color.Lerp(a.AmbGround, b.AmbGround, f);
            Color lightCol = Color.Lerp(a.LightColor, b.LightColor, f);
            float lightInt = Mathf.Lerp(a.LightIntensity, b.LightIntensity, f);
            Color cloudMain = Color.Lerp(a.CloudMain, b.CloudMain, f);
            Color cloudAcc = Color.Lerp(a.CloudAccent, b.CloudAccent, f);
            float nightFactor = Mathf.Lerp(a.NightFactor, b.NightFactor, f);

            // Chủ đề Map 2 (Xích Viêm Cổ Thành): Sáng rõ, sắc nét, nắng vàng hổ phách rực rỡ tôn khối đá & dung nham (không mù mờ!)
            if (mapThemeId == 1)
            {
                zenith = new Color(0.32f, 0.16f, 0.24f);
                midSky = new Color(0.76f, 0.36f, 0.24f);
                horizon = new Color(1.00f, 0.66f, 0.34f);
                below = new Color(0.52f, 0.20f, 0.12f);
                fogCol = new Color(0.84f, 0.46f, 0.28f);
                ambSky = new Color(0.82f, 0.58f, 0.48f);
                ambEq = new Color(1.02f, 0.70f, 0.50f);
                ambGnd = new Color(0.54f, 0.32f, 0.24f);
                lightCol = new Color(1.00f, 0.88f, 0.68f);
                lightInt = Mathf.Max(2.15f, lightInt * 1.75f);
                cloudMain = new Color(0.78f, 0.48f, 0.40f);
                cloudAcc = new Color(1.00f, 0.62f, 0.32f);
                nightFactor = 0.05f;
            }

            // 1. Cập nhật SkyDome Gradient (0 GC)
            if (_skyDomeMesh != null && _skyDomeColors != null)
            {
                int k = 0;
                for (int r = 0; r <= SkyDomeRings; r++)
                {
                    float v = (float)r / SkyDomeRings;
                    Color rowCol = v < 0.35f ? Color.Lerp(zenith, midSky, v / 0.35f)
                                 : v < 0.53f ? Color.Lerp(midSky, horizon, (v - 0.35f) / 0.18f)
                                 : Color.Lerp(horizon, below, (v - 0.53f) / 0.47f);
                    for (int s = 0; s <= SkyDomeSegs; s++)
                        _skyDomeColors[k++] = rowCol;
                }
                _skyDomeMesh.colors = _skyDomeColors;
            }

            // 2. Di chuyển Mặt Trời & Mặt Trăng theo quỹ đạo vòng cung 360° (0.00 mọc Đông -> 0.25 đỉnh Trưa -> 0.62 lặn Tây -> 0.86 trăng lên đỉnh Đêm!)
            float orbitAngleDeg = (t / 0.62f) * 180f;
            if (t > 0.62f)
                orbitAngleDeg = 180f + ((t - 0.62f) / 0.38f) * 180f;
            float radOrbit = orbitAngleDeg * Mathf.Deg2Rad;
            Vector3 sunDir = new Vector3(
                Mathf.Cos(radOrbit) * 0.85f,
                Mathf.Sin(radOrbit),
                0.52f).normalized;
            Vector3 moonDir = new Vector3(-sunDir.x, -sunDir.y, 0.45f).normalized;

            float celestialDist = Mathf.Max(860f, gridHalfSize * cellSizeXZ * 1.75f);
            if (_sunVisualTr != null)
            {
                _sunVisualTr.localPosition = sunDir * celestialDist;
                bool sunVisible = sunDir.y > -0.14f;
                _sunVisualTr.gameObject.SetActive(sunVisible);
                if (sunVisible && _sunCoreMat != null)
                {
                    Color sunHdr = Color.Lerp(new Color(4.6f, 2.4f, 0.85f, 1f), new Color(4.2f, 3.8f, 2.6f, 1f), Mathf.Clamp01(sunDir.y * 1.4f));
                    if (_sunCoreMat.HasProperty("_BaseColor")) _sunCoreMat.SetColor("_BaseColor", sunHdr);
                    _sunCoreMat.color = sunHdr;
                }
                if (sunVisible && _sunHaloMat != null)
                {
                    Color haloCol = Color.Lerp(new Color(1.0f, 0.48f, 0.16f, 0.32f), new Color(1.0f, 0.88f, 0.56f, 0.24f), Mathf.Clamp01(sunDir.y * 1.4f));
                    if (_sunHaloMat.HasProperty("_BaseColor")) _sunHaloMat.SetColor("_BaseColor", haloCol);
                    _sunHaloMat.color = haloCol;
                }
            }

            if (_moonVisualTr != null)
            {
                _moonVisualTr.localPosition = moonDir * celestialDist;
                _moonVisualTr.gameObject.SetActive(moonDir.y > -0.12f);
            }

            // 3. Vòm 180 ngôi sao lấp lánh bừng sáng vào ban đêm
            if (_starFieldMat != null)
            {
                float twinkle = 0.85f + 0.15f * Mathf.Sin((Application.isPlaying ? Time.time : 0f) * 3.2f);
                float starAlpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((nightFactor - 0.30f) / 0.55f)) * twinkle;
                Color starCol = new Color(1.55f, 1.80f, 2.35f, starAlpha);
                if (_starFieldMat.HasProperty("_BaseColor")) _starFieldMat.SetColor("_BaseColor", starCol);
                _starFieldMat.color = starCol;
                if (_starFieldTr != null)
                {
                    _starFieldTr.gameObject.SetActive(starAlpha > 0.02f);
                    _starFieldTr.localRotation = Quaternion.Euler(0f, t * 45f, 0f);
                }
            }

            // 4. Ánh sáng Directional Light chiếu từ Mặt Trời (ngày) hoặc Mặt Trăng (đêm) để bóng đổ xoay thật cực đẹp!
            if (_mainDirLight != null)
            {
                Vector3 activeCelestialDir = (nightFactor > 0.55f) ? moonDir : sunDir;
                activeCelestialDir.y = Mathf.Max(0.24f, activeCelestialDir.y); // Luôn giữ góc cao >= 14° để bóng đổ sắc đẹp không bị lỗi góc thấp
                _mainDirLight.transform.rotation = Quaternion.LookRotation(-activeCelestialDir.normalized, Vector3.up);
                _mainDirLight.color = lightCol;
                _mainDirLight.intensity = lightInt;
                _mainDirLight.shadowStrength = Mathf.Lerp(0.80f, 0.52f, nightFactor);
            }

            // 5. Đồng bộ Fog, Ambient Trilight & Camera Far Clip / Background (Map 2 đẩy sương mù ra thật xa để nhìn trong vắt toàn cảnh!)
            float fogScale = Mathf.Max(1f, cellSizeXZ / 2.2f);
            RenderSettings.fogColor = fogCol;
            if (mapThemeId == 1)
            {
                RenderSettings.fogStartDistance = 480f * fogScale;
                RenderSettings.fogEndDistance = 1650f * fogScale;
            }
            else
            {
                RenderSettings.fogStartDistance = Mathf.Lerp(175f, 115f, nightFactor) * fogScale;
                RenderSettings.fogEndDistance = Mathf.Lerp(580f, 430f, nightFactor) * fogScale;
            }
            RenderSettings.ambientSkyColor = ambSky;
            RenderSettings.ambientEquatorColor = ambEq;
            RenderSettings.ambientGroundColor = ambGnd;
            if (_cachedMainCamera == null)
                _cachedMainCamera = Camera.main;
            if (_cachedMainCamera != null)
            {
                if (_cachedMainCamera.farClipPlane < 2400f) _cachedMainCamera.farClipPlane = 2400f;
                _cachedMainCamera.clearFlags = CameraClearFlags.SolidColor;
                _cachedMainCamera.backgroundColor = zenith;
            }

            // 6. Đồng bộ Đèn Lồng, Tinh Thể Tím, Mây & Đèn Ấm Quảng Trường (Ban đêm sáng lung linh rực rỡ!)
            if (_sharedMats != null)
            {
                if (_sharedMats.TryGetValue(BlockType.LanternGlow, out Material lanternMat) && lanternMat != null)
                {
                    float lanternMul = Mathf.Lerp(1.05f, 3.20f, nightFactor);
                    lanternMat.SetColor("_EmissionColor", new Color(6.2f, 3.8f, 0.95f) * lanternMul);
                }
                if (_sharedMats.TryGetValue(BlockType.CrystalPurple, out Material crystalMat) && crystalMat != null)
                {
                    float crystalMul = Mathf.Lerp(0.80f, 2.10f, nightFactor);
                    crystalMat.SetColor("_EmissionColor", new Color(0.48f, 0.14f, 0.85f) * crystalMul);
                }
                if (_sharedMats.TryGetValue(BlockType.Cloud, out Material cMat) && cMat != null)
                {
                    cMat.color = cloudMain;
                    if (cMat.HasProperty("_BaseColor")) cMat.SetColor("_BaseColor", cloudMain);
                }
                if (_sharedMats.TryGetValue(BlockType.CloudPink, out Material cpMat) && cpMat != null)
                {
                    cpMat.color = cloudAcc;
                    if (cpMat.HasProperty("_BaseColor")) cpMat.SetColor("_BaseColor", cloudAcc);
                }
            }

            float warmLightMul = Mathf.Lerp(0.55f, 2.25f, nightFactor);
            for (int i = 0; i < _warmSceneLights.Count; i++)
            {
                if (_warmSceneLights[i] != null)
                    _warmSceneLights[i].intensity = _warmSceneBaseIntensities[i] * warmLightMul;
            }

            // 7. Đồng bộ Color Grading Post-Processing giữa Ngày và Đêm
            if (_postColorAdj != null)
            {
                _postColorAdj.postExposure.Override(Mathf.Lerp(0.06f, 0.22f, nightFactor));
                _postColorAdj.contrast.Override(Mathf.Lerp(12f, 15f, nightFactor));
            }
            if (_postSplitToning != null)
            {
                _postSplitToning.shadows.Override(Color.Lerp(new Color(0.42f, 0.45f, 0.58f, 1f), new Color(0.28f, 0.38f, 0.64f, 1f), nightFactor));
                _postSplitToning.highlights.Override(Color.Lerp(new Color(0.62f, 0.54f, 0.45f, 1f), new Color(0.48f, 0.56f, 0.72f, 1f), nightFactor));
            }
        }
    }
}
