using System.Collections.Generic;
using UnityEngine;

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
    public class ProceduralSkyIslandMap : MonoBehaviour
    {
        [Header("Kích thước chuẩn 512 × 512 m")]
        public int gridHalfSize = 128;      // 128 * 2 = 256 ô -> 256 * 2m = 512m x 512m!
        public float cellSizeXZ = 2.0f;     // Mỗi ô ngang 2m -> bản đồ thật 512m x 512m, siêu nhẹ Mobile
        public float cellSizeY = 1.0f;      // Mỗi bậc cao 1m -> nhân vật bước cầu thang/đồi cực mượt

        [Header("Tùy chọn")]
        public bool generateColliderForRaycast = true;
        public bool applySunsetAtmosphere = true;

        private const string MapContainerName = "__GeneratedSkyIsland512";
        private const int MinY = -18;
        private const int MaxY = 52;
        private const int ChunkGridDiv = 4; // Chia 4x4 = 16 Chunk để tối ưu Frustum Culling & Collider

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
            GreenLeaf,
            GreenLeafDark,
            PineLeaf,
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

        private struct FloatingLantern
        {
            public Transform Transform;
            public Vector3 BasePos;
            public float Phase;
            public float Speed;
            public float Amp;
            public float SwayAmp;
        }

        private void OnEnable()
        {
            RebuildMap();
        }

        private void OnDisable()
        {
            CleanupGeneratedResources();
        }

        private void Update()
        {
            if (_floatingLanterns.Count == 0) return;
            float t = Application.isPlaying ? Time.time : Time.realtimeSinceStartup;
            for (int i = 0; i < _floatingLanterns.Count; i++)
            {
                var fl = _floatingLanterns[i];
                if (fl.Transform == null) continue;
                float bob = Mathf.Sin(t * fl.Speed + fl.Phase) * fl.Amp;
                float swayX = Mathf.Cos(t * fl.Speed * 0.6f + fl.Phase) * fl.SwayAmp;
                float swayZ = Mathf.Sin(t * fl.Speed * 0.5f + fl.Phase * 1.3f) * fl.SwayAmp;
                fl.Transform.localPosition = fl.BasePos + new Vector3(swayX, bob, swayZ);
                fl.Transform.localRotation = Quaternion.Euler(0f, (t * 8f + fl.Phase * 30f) % 360f, Mathf.Sin(t * fl.Speed + fl.Phase) * 3.5f);
            }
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

            // 1. Dựng toàn bộ đại lục 512x512m phân vùng rõ ràng theo bảng kích thước & 2 ảnh concept
            BuildWorld512Terrain();

            // 2. Dựng các công trình & kỳ quan lớn theo đúng tọa độ từng vùng
            BuildCentralSakuraZone80x80();
            BuildNorthWestSnowMountainsAndDragonCave();
            BuildNorthEastBossZoneAndStoneArch();
            BuildEastWindmillTowerAndSouthEastCave();
            BuildBridgesAndGazebos();
            BuildCliffWaterfalls();
            BuildBiomeForestsBouldersAndFlowers();

            // 3. Sinh Mesh chia 4x4 Chunk + Face-Culling + Đèn lồng bay + Mây + Mặt trời + SkyDome + VFX
            BuildChunkedMeshesAndAtmosphere();

            if (applySunsetAtmosphere)
                ApplySunsetAtmosphere();
        }

        private void CleanupGeneratedResources()
        {
            _floatingLanterns.Clear();
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i);
                if (child.name == MapContainerName || child.name.StartsWith("__Generated") || child.name.StartsWith("Map_"))
                {
#if UNITY_EDITOR
                    if (UnityEditor.Selection.activeTransform != null && UnityEditor.Selection.activeTransform.IsChildOf(child))
                        UnityEditor.Selection.activeTransform = transform;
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

                    float wx = cx * cellSizeXZ; // Mét thực (-256m .. +256m)
                    float wz = cz * cellSizeXZ;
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
                        for (int y = topY - 1; y >= MinY + 4; y--)
                            SetCell(cx, y, cz, BlockType.Stone);
                        continue;
                    }

                    _surfaceY[gx, gz] = topY;

                    // Đáy vách đá sâu xuống tầng mây (tạo viền đảo bay hùng vĩ)
                    int bottomY = -Mathf.RoundToInt(Mathf.Lerp(17f, 6f, distM / maxDist) + Mathf.PerlinNoise(wx * 0.05f, wz * 0.05f) * 5f);
                    bottomY = Mathf.Max(bottomY, MinY);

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

            // Cây xanh trên đảo nhỏ giữa Hồ Lớn (-12m, -78m => cx = -6, cz = -39)
            SpawnTreeAtCell(-6, 3, -39, BlockType.GreenLeaf, BlockType.GreenLeafDark, 3);
        }

        private void BuildCentralSakuraZone80x80()
        {
            // Khu trung tâm 80x80m: bán kính 20 ô (= 40m) sạch cây cối để làm Safe Zone / Spawn / Trade
            MarkBlocked(0, 0, 24);

            // Bục đá tròn 2 tầng ở tâm quảng trường (r = 5 ô = 10m)
            for (int x = -5; x <= 5; x++)
            {
                for (int z = -5; z <= 5; z++)
                {
                    int r2 = x * x + z * z;
                    if (r2 <= 25) SetCell(x, 1, z, BlockType.StoneLight);
                    if (r2 <= 10) SetCell(x, 2, z, r2 <= 5 ? BlockType.GrassLight : BlockType.Stone);
                }
            }

            // Đại thụ Anh Đào trung tâm cao vút & tán rộng rực rỡ
            for (int y = 3; y <= 15; y++)
                SetCell(0, y, 0, BlockType.WoodDark);

            // Rễ nhỏ & cành vươn đỡ tán
            SetCell(-1, 3, 0, BlockType.WoodDark);
            SetCell(1, 3, 0, BlockType.WoodDark);
            SetCell(0, 3, -1, BlockType.WoodDark);
            SetCell(0, 3, 1, BlockType.WoodDark);
            for (int i = 1; i <= 4; i++)
            {
                SetCell(-i, 12 + i / 2, 0, BlockType.WoodDark);
                SetCell(i, 12 + i / 2, 0, BlockType.WoodDark);
                SetCell(0, 12 + i / 2, i, BlockType.WoodDark);
                SetCell(0, 12 + i / 2, -i, BlockType.WoodDark);
            }

            // Tán Anh Đào khổng lồ (~36m ngang = ±9 ô)
            for (int x = -9; x <= 9; x++)
            {
                for (int y = 12; y <= 24; y++)
                {
                    for (int z = -9; z <= 9; z++)
                    {
                        float r2 = x * x + z * z;
                        float dy = y - 18.2f;
                        float d = r2 * 0.78f + dy * dy * 2.4f;
                        float jitter = Mathf.PerlinNoise(x * 0.35f + 7f, z * 0.35f + y * 0.25f) * 12f;

                        bool inMain = y >= 13 && d <= 56f + jitter;
                        bool inTip = y == 12 && r2 >= 26f && r2 <= 74f && Mathf.PerlinNoise(x * 0.45f, z * 0.45f) > 0.54f;

                        if (inMain || inTip)
                        {
                            bool light = (y >= 20) || ((x + y + z) % 3 == 0);
                            SetCell(x, y, z, light ? BlockType.SakuraLeafLight : BlockType.SakuraLeaf);
                        }
                    }
                }
            }

            // 12 trụ đèn lồng trang trí quanh chu vi Quảng trường 80x80m (bán kính 18 ô = 36m)
            for (int i = 0; i < 12; i++)
            {
                float ang = i * 30f * Mathf.Deg2Rad;
                int lx = Mathf.RoundToInt(Mathf.Cos(ang) * 18f);
                int lz = Mathf.RoundToInt(Mathf.Sin(ang) * 18f);
                SetCell(lx, 1, lz, BlockType.Stone);
                SetCell(lx, 2, lz, BlockType.WoodDark);
                SetCell(lx, 3, lz, BlockType.WoodDark);
                SetCell(lx, 4, lz, BlockType.LanternGlow);
            }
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

                    int baseY = Mathf.Max(GetSurfaceY(cx, cz), 2);
                    MarkBlocked(cx, cz, 0);

                    for (int y = baseY; y <= topH; y++)
                    {
                        // Khoét cổng Hang Boss Rồng khổng lồ (rộng 18m = 9 ô, cao 12m) ở chân núi tuyết
                        bool inCave = cx >= -54 && cx <= -44 && cz >= 46 && cz <= 68 &&
                                      y >= 7 && y <= 18 - Mathf.Abs(cx + 49);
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

            // Ánh lửa rực sáng & đèn đuốc trong Hang Boss Rồng
            for (int cx = -52; cx <= -46; cx += 2)
                SetCell(cx, 7, 62, BlockType.CaveFireGlow);
            SetCell(-55, 8, 46, BlockType.LanternGlow);
            SetCell(-43, 8, 46, BlockType.LanternGlow);

            // Thác nước lớn đổ từ dưới Hang Boss Rồng xuống đầu sông Tây
            for (int y = -1; y <= 12; y++)
            {
                for (int wx = -47; wx <= -44; wx++)
                    SetCell(wx, y, 44, y <= 0 ? BlockType.WaterFoam : BlockType.Water);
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

            // Điểm nhấn 2: Đấu trường Boss rộng phẳng có trụ tinh thể tím (cx = 46, cz = 58 => 92m, 116m)
            int bx = 46, bz = 58;
            MarkBlocked(bx, bz, 18);
            int by = Mathf.Max(GetSurfaceY(bx, bz), 5);
            for (int dx = -12; dx <= 12; dx++)
            {
                for (int dz = -12; dz <= 12; dz++)
                {
                    if (dx * dx + dz * dz <= 144)
                        SetCell(bx + dx, by, bz + dz, (dx * dx + dz * dz > 110) ? BlockType.CrystalPurple : BlockType.StoneLight);
                }
            }
            for (int i = 0; i < 6; i++)
            {
                float ang = i * 60f * Mathf.Deg2Rad;
                int px = bx + Mathf.RoundToInt(Mathf.Cos(ang) * 11f);
                int pz = bz + Mathf.RoundToInt(Mathf.Sin(ang) * 11f);
                for (int py = 1; py <= 5; py++)
                    SetCell(px, by + py, pz, py == 5 ? BlockType.LanternGlow : BlockType.StoneDark);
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

            // 3. Hang Đá Lửa phía Đông Nam (cx = 67, cz = -38 => 134m, -76m)
            int rx = 67, rz = -38;
            int ry = Mathf.Max(GetSurfaceY(rx, rz), 4);
            MarkBlocked(rx, rz, 12);
            for (int cx = rx - 10; cx <= rx + 10; cx++)
            {
                for (int cz = rz - 7; cz <= rz + 8; cz++)
                {
                    float d = Vector2.Distance(new Vector2(cx - rx, cz - rz), Vector2.zero);
                    int h = Mathf.RoundToInt(14f - d * 0.9f);
                    for (int y = ry - 2; y <= ry + h; y++)
                    {
                        bool inCave = Mathf.Abs(cx - rx) <= 3 && cz <= rz + 3 && y >= ry && y <= ry + 7 - Mathf.Abs(cx - rx);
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
            SetCell(rx - 4, ry + 1, rz - 6, BlockType.LanternGlow);
            SetCell(rx + 4, ry + 1, rz - 6, BlockType.LanternGlow);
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

            // 1. 60 mỏm đá rêu & đá đỏ tự nhiên rải rác trên 512x512m
            for (int i = 0; i < 65; i++)
            {
                int cx = rng.Next(-gridHalfSize + 18, gridHalfSize - 18);
                int cz = rng.Next(-gridHalfSize + 18, gridHalfSize - 18);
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
                MarkBlocked(cx, cz, r + 1);
            }

            // 2. 460+ cây xanh, cây thông tuyết & cây Anh Đào theo đúng từng Biome!
            for (int i = 0; i < 520; i++)
            {
                int cx = rng.Next(-gridHalfSize + 14, gridHalfSize - 14);
                int cz = rng.Next(-gridHalfSize + 14, gridHalfSize - 14);
                int gx = cx + gridHalfSize;
                int gz = cz + gridHalfSize;
                if (!_isInsideIsland[gx, gz] || _isBlockedForTree[gx, gz]) continue;
                int y = _surfaceY[gx, gz];
                if (y < 0 || y > 16) continue;

                BlockType surface = GetCell(gx, y - MinY, gz);
                if (surface == BlockType.Sand || surface == BlockType.RedMesa || surface == BlockType.RedMesaDark)
                    continue; // Giữ vùng Đất Đỏ & Sa Mạc Cát Vàng thoáng giống Ảnh 1!

                if (surface == BlockType.Snow)
                    SpawnPineTreeAtCell(cx, y + 1, cz, rng.Next(5, 8));
                else if (rng.NextDouble() < 0.22)
                    SpawnTreeAtCell(cx, y + 1, cz, BlockType.SakuraLeaf, BlockType.SakuraLeafLight, rng.Next(3, 6));
                else
                    SpawnTreeAtCell(cx, y + 1, cz, BlockType.GreenLeaf, BlockType.GreenLeafDark, rng.Next(3, 6));

                MarkBlocked(cx, cz, 3);
            }

            // 3. 260+ bụi hoa rải rác trên đồng cỏ
            for (int i = 0; i < 280; i++)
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

        private void SpawnTreeAtCell(int cx, int cy, int cz, BlockType leafMain, BlockType leafAlt, int trunkH)
        {
            for (int i = 0; i < trunkH; i++)
                SetCell(cx, cy + i, cz, BlockType.WoodDark);

            for (int lx = -2; lx <= 2; lx++)
                for (int ly = trunkH; ly <= trunkH + 2; ly++)
                    for (int lz = -2; lz <= 2; lz++)
                        if (Mathf.Abs(lx) + Mathf.Abs(lz) <= 3 && !(ly == trunkH + 2 && (Mathf.Abs(lx) == 2 || Mathf.Abs(lz) == 2)))
                            SetCell(cx + lx, cy + ly, cz + lz, ((lx + ly + lz) & 1) == 0 ? leafAlt : leafMain);
        }

        private void SpawnPineTreeAtCell(int cx, int cy, int cz, int height)
        {
            for (int i = 0; i < height; i++)
                SetCell(cx, cy + i, cz, BlockType.WoodDark);

            for (int ly = 2; ly <= height + 1; ly++)
            {
                int r = (ly < height - 1) ? 2 : (ly < height + 1 ? 1 : 0);
                for (int lx = -r; lx <= r; lx++)
                    for (int lz = -r; lz <= r; lz++)
                        if (Mathf.Abs(lx) + Mathf.Abs(lz) <= r + 1)
                            SetCell(cx + lx, cy + ly, cz + lz, BlockType.PineLeaf);
            }
        }

        private void BuildChunkedMeshesAndAtmosphere()
        {
            var container = new GameObject(MapContainerName);
            container.hideFlags = HideFlags.DontSave;
            container.transform.SetParent(transform, false);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            // Tạo sẵn Material dùng chung cho tất cả 16 Chunk (giảm Draw Call & tiết kiệm RAM cho Mobile)
            var sharedMats = new Dictionary<BlockType, Material>();
            foreach (BlockType bt in System.Enum.GetValues(typeof(BlockType)))
            {
                if (bt == BlockType.Air) continue;
                var m = GetMaterialForType(urpLit, bt);
                sharedMats[bt] = m;
                _createdMaterials.Add(m);
            }

            Vector3[] dirs = { Vector3.up, Vector3.down, Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
            int[,] offsets = { { 0, 1, 0 }, { 0, -1, 0 }, { 1, 0, 0 }, { -1, 0, 0 }, { 0, 0, 1 }, { 0, 0, -1 } };

            int chunkStepX = Mathf.CeilToInt((float)_sizeX / ChunkGridDiv);
            int chunkStepZ = Mathf.CeilToInt((float)_sizeZ / ChunkGridDiv);
            float hx = cellSizeXZ * 0.5f;
            float hy = cellSizeY * 0.5f;

            // Sinh Mesh chia thành 4x4 Chunk (mỗi Chunk 128m x 128m) -> Frustum Culling + Raycast Collider siêu nhanh!
            for (int cxIdx = 0; cxIdx < ChunkGridDiv; cxIdx++)
            {
                for (int czIdx = 0; czIdx < ChunkGridDiv; czIdx++)
                {
                    int xStart = cxIdx * chunkStepX;
                    int xEnd = Mathf.Min(xStart + chunkStepX, _sizeX);
                    int zStart = czIdx * chunkStepZ;
                    int zEnd = Mathf.Min(zStart + chunkStepZ, _sizeZ);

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
                                    BlockType nb = GetCell(gx + offsets[d, 0], gy + offsets[d, 1], gz + offsets[d, 2]);
                                    if (nb != BlockType.Air && !(nb == BlockType.Water && bt != BlockType.Water))
                                        continue;

                                    switch (d)
                                    {
                                        case 0:
                                            mb.AddQuad(new Vector3(wx - hx, wy + hy, wz - hx), new Vector3(wx - hx, wy + hy, wz + hx),
                                                       new Vector3(wx + hx, wy + hy, wz + hx), new Vector3(wx + hx, wy + hy, wz - hx), dirs[0]);
                                            break;
                                        case 1:
                                            mb.AddQuad(new Vector3(wx - hx, wy - hy, wz + hx), new Vector3(wx - hx, wy - hy, wz - hx),
                                                       new Vector3(wx + hx, wy - hy, wz - hx), new Vector3(wx + hx, wy - hy, wz + hx), dirs[1]);
                                            break;
                                        case 2:
                                            mb.AddQuad(new Vector3(wx + hx, wy - hy, wz - hx), new Vector3(wx + hx, wy + hy, wz - hx),
                                                       new Vector3(wx + hx, wy + hy, wz + hx), new Vector3(wx + hx, wy - hy, wz + hx), dirs[2]);
                                            break;
                                        case 3:
                                            mb.AddQuad(new Vector3(wx - hx, wy - hy, wz + hx), new Vector3(wx - hx, wy + hy, wz + hx),
                                                       new Vector3(wx - hx, wy + hy, wz - hx), new Vector3(wx - hx, wy - hy, wz - hx), dirs[3]);
                                            break;
                                        case 4:
                                            mb.AddQuad(new Vector3(wx + hx, wy - hy, wz + hx), new Vector3(wx + hx, wy + hy, wz + hx),
                                                       new Vector3(wx - hx, wy + hy, wz + hx), new Vector3(wx - hx, wy - hy, wz + hx), dirs[4]);
                                            break;
                                        case 5:
                                            mb.AddQuad(new Vector3(wx - hx, wy - hy, wz - hx), new Vector3(wx - hx, wy + hy, wz - hx),
                                                       new Vector3(wx + hx, wy + hy, wz - hx), new Vector3(wx + hx, wy - hy, wz - hx), dirs[5]);
                                            break;
                                    }
                                }
                            }
                        }
                    }

                    if (builders.Count == 0) continue;

                    var chunkGo = new GameObject($"Chunk_{cxIdx}_{czIdx}");
                    chunkGo.transform.SetParent(container.transform, false);

                    foreach (var kvp in builders)
                    {
                        if (kvp.Value.Verts.Count == 0) continue;
                        var mesh = new Mesh { name = $"Mesh_{cxIdx}_{czIdx}_{kvp.Key}" };
                        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                        mesh.SetVertices(kvp.Value.Verts);
                        mesh.SetNormals(kvp.Value.Normals);
                        mesh.SetTriangles(kvp.Value.Tris, 0);
                        _createdMeshes.Add(mesh);

                        var go = new GameObject($"Mat_{kvp.Key}");
                        go.transform.SetParent(chunkGo.transform, false);
                        go.AddComponent<MeshFilter>().sharedMesh = mesh;
                        go.AddComponent<MeshRenderer>().sharedMaterial = sharedMats[kvp.Key];

                        if (generateColliderForRaycast && kvp.Key != BlockType.Water && kvp.Key != BlockType.WaterFoam)
                            go.AddComponent<MeshCollider>().sharedMesh = mesh;
                    }
                }
            }

            // Biển mây, Mặt trời vuông, Cánh cối xay gió, Hoa & 36 Đèn lồng trời bay lơ lửng
            BuildOuterCloudsAndSun();
            FinalizeExtraProps(container.transform, sharedMats);
            CreateFloatingSkyLanterns(container.transform, sharedMats);

            // PointLight ánh lửa ấm trong Hang Boss Rồng, Hang Đông Nam & Đình Gỗ
            CreateWarmPointLight(container.transform, "DragonCaveLight", new Vector3(-98f, 12f, 118f), new Color(1f, 0.55f, 0.18f), 45f, 80f);
            CreateWarmPointLight(container.transform, "SouthEastCaveLight", new Vector3(134f, 9f, -72f), new Color(1f, 0.58f, 0.20f), 32f, 50f);
            CreateWarmPointLight(container.transform, "GazeboLight", new Vector3(72f, 6f, -92f), new Color(1f, 0.72f, 0.30f), 24f, 26f);

            // VFX cánh hoa Anh Đào rơi & Bầu trời hoàng hôn bao quanh 512x512m
            CreateSakuraPetalsVFX(container.transform);
            CreateSunsetSkyDome(container.transform);
        }

        private void BuildOuterCloudsAndSun()
        {
            // Biển mây Voxel rộng bên dưới đại lục 512x512m
            Vector3[] lowerClouds = {
                new Vector3(-220f, -24f, -150f), new Vector3(-80f, -25f, -240f),
                new Vector3(95f, -24f, -230f),   new Vector3(230f, -23f, -120f),
                new Vector3(-250f, -23f, 45f),   new Vector3(250f, -24f, 60f),
                new Vector3(0f, -26f, 260f),     new Vector3(-175f, -25f, 225f),
                new Vector3(175f, -25f, 220f),   new Vector3(-240f, -24f, 160f),
                new Vector3(240f, -24f, 160f)
            };
            foreach (var c in lowerClouds)
            {
                AddExtraWorldBox(BlockType.Cloud, c, Quaternion.identity, new Vector3(76f, 7f, 52f));
                AddExtraWorldBox(BlockType.CloudPink, c + new Vector3(14f, 4f, -6f), Quaternion.identity, new Vector3(48f, 5f, 36f));
            }

            // Mây hoàng hôn trên bầu trời
            Vector3[] skyClouds = {
                new Vector3(-220f, 85f, 250f), new Vector3(-60f, 98f, 290f),
                new Vector3(90f, 90f, 295f),   new Vector3(235f, 78f, 230f)
            };
            foreach (var c in skyClouds)
            {
                AddExtraWorldBox(BlockType.CloudPink, c, Quaternion.identity, new Vector3(68f, 6f, 22f));
                AddExtraWorldBox(BlockType.Cloud, c + new Vector3(-10f, 4f, 0f), Quaternion.identity, new Vector3(42f, 4.5f, 14f));
            }

            // Mặt trời vuông Voxel hoàng hôn rực sáng ở góc trên phải
            AddExtraWorldBox(BlockType.SunGlow, new Vector3(180f, 115f, 360f), Quaternion.identity, new Vector3(44f, 44f, 5f));
        }

        private void CreateFloatingSkyLanterns(Transform parent, Dictionary<BlockType, Material> sharedMats)
        {
            var group = new GameObject("FloatingSkyLanterns");
            group.transform.SetParent(parent, false);

            var glowMat = sharedMats[BlockType.LanternGlow];
            var rimMat = sharedMats[BlockType.WoodDark];

            System.Random rng = new System.Random(51200);
            int count = 36;
            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f + (float)(rng.NextDouble() * 0.25);
                float dist = 235f + (float)(rng.NextDouble() * 85f);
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
                topRim.AddComponent<MeshRenderer>().sharedMaterial = rimMat;

                var botRim = new GameObject("BotRim");
                botRim.transform.SetParent(lanternGo.transform, false);
                botRim.transform.localPosition = new Vector3(0f, -1.22f, 0f);
                botRim.transform.localScale = new Vector3(1.35f, 0.22f, 1.35f);
                botRim.AddComponent<MeshFilter>().sharedMesh = _unitCubeMesh;
                botRim.AddComponent<MeshRenderer>().sharedMaterial = rimMat;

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
                go.AddComponent<MeshRenderer>().sharedMaterial = sharedMats[kvp.Key];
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
        }

        private void CreateSunsetSkyDome(Transform parent)
        {
            var skyGo = new GameObject("SunsetSkyDome");
            skyGo.transform.SetParent(parent, false);

            int segs = 24, rings = 12;
            float radius = 820f;
            var verts = new List<Vector3>();
            var colors = new List<Color>();
            var tris = new List<int>();

            Color zenith = new Color(0.54f, 0.38f, 0.84f);
            Color midSky = new Color(0.98f, 0.50f, 0.62f);
            Color horizon = new Color(1.0f, 0.74f, 0.36f);
            Color below = new Color(0.28f, 0.68f, 0.94f); // Xanh đại dương / biển mây phía dưới giống Ảnh 1!

            for (int r = 0; r <= rings; r++)
            {
                float v = (float)r / rings;
                float phi = v * Mathf.PI;
                float y = Mathf.Cos(phi) * radius;
                float rad = Mathf.Sin(phi) * radius;

                Color c = v < 0.35f ? Color.Lerp(zenith, midSky, v / 0.35f)
                        : v < 0.53f ? Color.Lerp(midSky, horizon, (v - 0.35f) / 0.18f)
                        : Color.Lerp(horizon, below, (v - 0.53f) / 0.47f);

                for (int s = 0; s <= segs; s++)
                {
                    float theta = (float)s / segs * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(theta) * rad, y, Mathf.Sin(theta) * rad));
                    colors.Add(c);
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

            var mesh = new Mesh { name = "SunsetSkyDomeMesh" };
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            _createdMeshes.Add(mesh);

            skyGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = skyGo.AddComponent<MeshRenderer>();
            Shader skyShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                               ?? Shader.Find("Sprites/Default")
                               ?? Shader.Find("Universal Render Pipeline/Unlit");
            var skyMat = new Material(skyShader) { name = "Mat_SunsetSkyDome" };
            _createdMaterials.Add(skyMat);
            mr.sharedMaterial = skyMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private void CreateSakuraPetalsVFX(Transform parent)
        {
            var vfxGo = new GameObject("SakuraPetalsVFX");
            vfxGo.transform.SetParent(parent, false);
            vfxGo.transform.localPosition = new Vector3(0f, 19.5f, 0f);

            var ps = vfxGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6.0f, 10.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.48f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 0.055f;
            main.maxParticles = 380;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.48f, 0.74f, 1.0f),
                new Color(1.0f, 0.82f, 0.92f, 1.0f));

            var emission = ps.emission;
            emission.rateOverTime = 55f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 16.0f;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(0.35f, 0.85f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.9f, -0.4f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.25f);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.65f;
            noise.frequency = 0.45f;
            noise.scrollSpeed = 0.35f;

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-1.8f, 1.8f);
            rot.y = new ParticleSystem.MinMaxCurve(-2.2f, 2.2f);
            rot.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);

            var psr = vfxGo.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = _unitCubeMesh;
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

            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", 0.10f);

            switch (type)
            {
                case BlockType.Grass: mat.color = new Color(0.38f, 0.72f, 0.20f); break;
                case BlockType.GrassLight: mat.color = new Color(0.52f, 0.82f, 0.24f); break;
                case BlockType.GrassDark: mat.color = new Color(0.26f, 0.58f, 0.16f); break;
                case BlockType.DirtPath: mat.color = new Color(0.88f, 0.63f, 0.33f); break;
                case BlockType.DirtRim: mat.color = new Color(0.60f, 0.39f, 0.22f); break;
                case BlockType.RedMesa: mat.color = new Color(0.86f, 0.42f, 0.18f); break;
                case BlockType.RedMesaDark: mat.color = new Color(0.72f, 0.30f, 0.12f); break;
                case BlockType.Sand: mat.color = new Color(0.94f, 0.84f, 0.54f); break;
                case BlockType.Stone: mat.color = new Color(0.56f, 0.52f, 0.62f); break;
                case BlockType.StoneDark: mat.color = new Color(0.42f, 0.39f, 0.49f); break;
                case BlockType.StoneLight: mat.color = new Color(0.76f, 0.73f, 0.78f); break;
                case BlockType.Snow: mat.color = new Color(0.98f, 0.98f, 1.0f); break;
                case BlockType.CrystalPurple:
                    mat.color = new Color(0.66f, 0.26f, 0.92f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.45f, 0.12f, 0.75f));
                    break;
                case BlockType.Wood: mat.color = new Color(0.66f, 0.40f, 0.19f); break;
                case BlockType.WoodDark: mat.color = new Color(0.42f, 0.23f, 0.12f); break;
                case BlockType.RoofTile: mat.color = new Color(0.64f, 0.24f, 0.20f); break;
                case BlockType.SailWhite: mat.color = new Color(0.99f, 0.95f, 0.86f); break;
                case BlockType.Water:
                    mat.color = new Color(0.14f, 0.60f, 0.98f);
                    if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.90f);
                    break;
                case BlockType.WaterFoam:
                    mat.color = new Color(0.84f, 0.96f, 1.0f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.12f, 0.18f, 0.24f));
                    break;
                case BlockType.SakuraLeaf:
                    mat.color = new Color(1.0f, 0.44f, 0.70f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.16f, 0.04f, 0.09f));
                    break;
                case BlockType.SakuraLeafLight:
                    mat.color = new Color(1.0f, 0.68f, 0.84f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.20f, 0.09f, 0.14f));
                    break;
                case BlockType.GreenLeaf: mat.color = new Color(0.26f, 0.62f, 0.18f); break;
                case BlockType.GreenLeafDark: mat.color = new Color(0.16f, 0.46f, 0.14f); break;
                case BlockType.PineLeaf: mat.color = new Color(0.14f, 0.42f, 0.20f); break;
                case BlockType.Cloud: mat.color = new Color(1.0f, 0.92f, 0.94f); break;
                case BlockType.CloudPink: mat.color = new Color(1.0f, 0.70f, 0.68f); break;
                case BlockType.FlowerYellow:
                    mat.color = new Color(1.0f, 0.90f, 0.18f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.28f, 0.22f, 0.02f));
                    break;
                case BlockType.FlowerPink:
                    mat.color = new Color(1.0f, 0.42f, 0.72f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.25f, 0.06f, 0.15f));
                    break;
                case BlockType.FlowerWhite:
                    mat.color = new Color(1.0f, 0.99f, 0.96f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.15f, 0.15f, 0.15f));
                    break;
                case BlockType.LanternGlow:
                    mat.color = new Color(1.0f, 0.84f, 0.26f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(4.0f, 2.3f, 0.45f));
                    break;
                case BlockType.CaveFireGlow:
                    mat.color = new Color(1.0f, 0.52f, 0.10f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(4.4f, 1.6f, 0.25f));
                    break;
                case BlockType.SunGlow:
                    mat.color = new Color(1.0f, 0.96f, 0.78f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(4.8f, 3.3f, 1.5f));
                    break;
            }
            return mat;
        }

        private void ApplySunsetAtmosphere()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.98f, 0.72f, 0.74f);
            RenderSettings.fogStartDistance = 320f;
            RenderSettings.fogEndDistance = 760f;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.92f, 0.62f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(1.0f, 0.76f, 0.54f);
            RenderSettings.ambientGroundColor = new Color(0.50f, 0.38f, 0.48f);
        }
    }
}
