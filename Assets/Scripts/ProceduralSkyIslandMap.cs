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

        [Header("Custom Realism Shader")]
        public Shader customVoxelShader;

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
            // Khu trung tâm 80x80m: bán kính 24 ô sạch cây thường để tôn vinh Cây Thần Hoa Anh Đào Cổ Thụ cân đối ~30m
            MarkBlocked(0, 0, 24);

            System.Random rng = new System.Random(8888);

            // 1. Gò đá rêu bậc thang gọn gàng (r <= 7.8m, cao y=1..3m — chừa rất thoáng điểm spawn (0, 3, -18))
            float MoundDistance(float mx, float mz) =>
                Mathf.Sqrt(mx * mx + mz * mz) + (Mathf.PerlinNoise(mx * 0.32f + 4.1f, mz * 0.32f + 4.1f) - 0.5f) * 2.1f;

            int MoundStepHeight(float d) =>
                d < 3.4f ? 3 : (d < 5.6f ? 2 : 1);

            for (int x = -9; x <= 9; x++)
            {
                for (int z = -9; z <= 9; z++)
                {
                    float d = MoundDistance(x, z);
                    if (d > 7.8f) continue;

                    int stepH = MoundStepHeight(d);
                    int yMin = d < 3.0f ? 2 : 1;
                    for (int y = yMin; y <= stepH; y++)
                    {
                        BlockType bt;
                        if (y == stepH && d < 7.2f && Mathf.PerlinNoise(x * 0.42f + 11f, z * 0.42f + 11f) > 0.38f)
                        {
                            bt = (y == 3) ? BlockType.GrassLight : (((x + z) & 1) == 0 ? BlockType.Grass : BlockType.GreenLeaf);
                        }
                        else if (y == stepH && rng.NextDouble() < 0.14)
                        {
                            bt = BlockType.GreenLeaf;
                        }
                        else
                        {
                            int mod = Mathf.Abs(x + y + z) % 3;
                            bt = mod == 0 ? BlockType.StoneLight : (mod == 1 ? BlockType.Stone : BlockType.StoneDark);
                        }
                        AddExtraWorldBox(bt, new Vector3(x, y, z), Quaternion.identity, Vector3.one);
                    }

                    // Hoa & bụi cỏ xanh mọc quanh bậc đá cổ thụ
                    if (d >= 2.6f && d <= 7.4f && rng.NextDouble() < 0.34)
                    {
                        int rKind = rng.Next(4);
                        if (rKind == 3)
                        {
                            AddExtraWorldBox(BlockType.GrassLight, new Vector3(x, stepH + 0.68f, z),
                                Quaternion.identity, new Vector3(0.55f, 0.38f, 0.55f));
                        }
                        else
                        {
                            BlockType ft = rKind == 0 ? BlockType.FlowerPink : (rKind == 1 ? BlockType.FlowerYellow : BlockType.FlowerWhite);
                            AddExtraWorldBox(ft, new Vector3(x, stepH + 0.68f, z),
                                Quaternion.identity, new Vector3(0.45f, 0.55f, 0.45f));
                        }
                    }
                }
            }

            // 4 trụ đèn đá trên các bậc gò đá quanh gốc Đại thụ
            float[] pedestalRadii = { 7.0f, 5.2f, 7.0f, 5.2f };
            float[] pedestalDegs = { 35f, 125f, 215f, 305f };
            for (int i = 0; i < pedestalRadii.Length; i++)
            {
                float radAngle = pedestalDegs[i] * Mathf.Deg2Rad;
                float lx = Mathf.Cos(radAngle) * pedestalRadii[i];
                float lz = Mathf.Sin(radAngle) * pedestalRadii[i];
                float ld = MoundDistance(Mathf.Round(lx), Mathf.Round(lz));
                float baseTopY = (ld <= 7.8f ? MoundStepHeight(ld) : 0) + 0.5f;
                AddGroundSakuraLantern(new Vector3(lx, baseTopY, lz));
            }

            // 2. Thảm cánh hoa Anh Đào rụng (110 cụm) + 32 bụi hoa/rêu quanh quảng trường (r = 7.8..24m)
            for (int i = 0; i < 110; i++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2f);
                float r = 7.8f + (float)(rng.NextDouble() * 16.2f);
                float px = Mathf.Cos(ang) * r;
                float pz = Mathf.Sin(ang) * r;
                float s = 0.50f + (float)(rng.NextDouble() * 1.05f);
                BlockType petalType = i % 5 == 0 ? BlockType.SakuraLeafDeep : (i % 2 == 0 ? BlockType.SakuraLeafLight : BlockType.SakuraLeaf);
                AddExtraWorldBox(petalType, new Vector3(px, 0.54f, pz),
                    Quaternion.Euler(0f, (float)(rng.NextDouble() * 90f), 0f), new Vector3(s, 0.08f, s));
            }

            for (int i = 0; i < 32; i++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2f);
                float r = 8.4f + (float)(rng.NextDouble() * 15.6f);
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

            // 3. Thân cây cổ thụ thanh thoát hơn (y = 3..12.5m) + 6 Rễ bạnh ôm gò đá
            Vector3 TrunkCenterAtY(float wy)
            {
                float t = Mathf.Clamp01((wy - 3f) / 9.5f);
                float cx = Mathf.Sin(t * Mathf.PI * 0.8f) * 1.1f;
                float cz = Mathf.Cos(t * Mathf.PI * 0.6f) * 0.6f - 0.4f;
                return new Vector3(cx, wy, cz);
            }

            for (int y = 3; y <= 12; y++)
            {
                Vector3 cPos = TrunkCenterAtY(y);
                float rad = y <= 5 ? 2.3f : (y <= 8 ? 1.8f : 1.45f);
                int rInt = Mathf.CeilToInt(rad);

                for (int dx = -rInt; dx <= rInt; dx++)
                {
                    for (int dz = -rInt; dz <= rInt; dz++)
                    {
                        float dSq = dx * dx + dz * dz;
                        if (dSq > rad * rad + 0.45f) continue;
                        BlockType bark = (((dx + y + dz) & 1) == 0) ? BlockType.WoodDark : BlockType.Wood;
                        if (y <= 6 && dSq >= (rad - 0.8f) * (rad - 0.8f) && rng.NextDouble() < 0.16)
                            bark = BlockType.GreenLeaf;

                        AddExtraWorldBox(bark, new Vector3(cPos.x + dx, y, cPos.z + dz), Quaternion.identity, Vector3.one);
                    }
                }
            }

            // 6 Rễ bạnh tỏa từ thân xuống gò đá (r = 5.4..6.8m)
            Vector3 rootStartCenter = TrunkCenterAtY(5.6f);
            for (int i = 0; i < 6; i++)
            {
                float jitter = (float)(rng.NextDouble() * 14.0 - 7.0);
                float ang = (i * 60f + 15f + jitter) * Mathf.Deg2Rad;
                float rEnd = 5.4f + (float)(rng.NextDouble() * 1.4f);
                Vector3 rStart = new Vector3(rootStartCenter.x + Mathf.Cos(ang) * 1.4f, 5.6f, rootStartCenter.z + Mathf.Sin(ang) * 1.4f);
                Vector3 rEndPos = new Vector3(Mathf.Cos(ang) * rEnd, 1.6f, Mathf.Sin(ang) * rEnd);

                int rSteps = 8;
                for (int s = 0; s <= rSteps; s++)
                {
                    float r = s / (float)rSteps;
                    Vector3 p = Vector3.Lerp(rStart, rEndPos, r);
                    p.y += Mathf.Sin(r * Mathf.PI) * 0.7f;
                    float thick = Mathf.Lerp(1.35f, 0.72f, r);
                    BlockType rootMat = (s % 3 == 0 && rng.NextDouble() < 0.25) ? BlockType.GreenLeaf : ((s & 1) == 0 ? BlockType.WoodDark : BlockType.Wood);
                    AddExtraWorldBox(rootMat, p, Quaternion.identity, Vector3.one * thick);
                }
            }

            // 4. 8 Cành Chính + 8 Cành Thứ Cấp + 1 Cành Ngọn (vươn 10.5..14.5m gọn đẹp, thoáng dáng)
            var vineAnchors = new List<Vector3>();
            var lanternAnchors = new List<Vector3>();

            // 4 Cành tầng thấp vươn rộng (y = 9.5..10.5 -> r = 11.5..14.5m, y = 12.8..15.0m)
            for (int i = 0; i < 4; i++)
            {
                float deg = i * 90f + 18f + (float)(rng.NextDouble() * 10.0 - 5.0);
                float ang = deg * Mathf.Deg2Rad;
                float startY = 9.5f + (i % 2) * 0.8f;
                Vector3 cStart = TrunkCenterAtY(startY) + new Vector3(Mathf.Cos(ang) * 1.0f, 0f, Mathf.Sin(ang) * 1.0f);
                float reach = 11.5f + (float)(rng.NextDouble() * 3.0f);
                float tipY = 12.8f + (float)(rng.NextDouble() * 2.2f);
                Vector3 cEnd = new Vector3(Mathf.Cos(ang) * reach, tipY, Mathf.Sin(ang) * reach);

                float phase = i * 1.3f;
                AddGnarledBranch(cStart, cEnd, 1.6f, 1.25f, 0.65f, 13, phase, vineAnchors, lanternAnchors, true, true);

                // 2 cành thứ cấp rẽ trái/phải từ mỗi cành tầng thấp
                float[] forkRatios = { 0.52f, 0.68f };
                float[] forkSign = { -1f, 1f };
                for (int f = 0; f < 2; f++)
                {
                    float fr = forkRatios[f];
                    Vector3 fStart = EvalBranchPoint(cStart, cEnd, 1.6f, phase, fr);
                    float fAng = ang + forkSign[f] * (32f * Mathf.Deg2Rad);
                    float fLen = 4.5f + (float)(rng.NextDouble() * 1.5f);
                    Vector3 fEnd = fStart + new Vector3(Mathf.Cos(fAng) * fLen, 1.4f, Mathf.Sin(fAng) * fLen);
                    AddGnarledBranch(fStart, fEnd, 0.7f, 0.80f, 0.46f, 7, phase + f * 1.5f, vineAnchors, lanternAnchors, false, true);
                }
            }

            // 4 Cành tầng cao vươn vòm (y = 11.2..12.0 -> r = 8.5..11.5m, y = 15.8..18.2m)
            for (int i = 0; i < 4; i++)
            {
                float deg = i * 90f + 63f + (float)(rng.NextDouble() * 10.0 - 5.0);
                float ang = deg * Mathf.Deg2Rad;
                float startY = 11.2f + (i % 2) * 0.6f;
                Vector3 cStart = TrunkCenterAtY(startY) + new Vector3(Mathf.Cos(ang) * 0.8f, 0f, Mathf.Sin(ang) * 0.8f);
                float reach = 8.5f + (float)(rng.NextDouble() * 3.0f);
                float tipY = 15.8f + (float)(rng.NextDouble() * 2.4f);
                Vector3 cEnd = new Vector3(Mathf.Cos(ang) * reach, tipY, Mathf.Sin(ang) * reach);

                float phase = i * 1.4f + 2.0f;
                AddGnarledBranch(cStart, cEnd, 1.7f, 1.10f, 0.58f, 11, phase, vineAnchors, lanternAnchors, true, true);
            }

            // 1 Cành ngọn trung tâm vươn đỡ đỉnh tán
            AddGnarledBranch(TrunkCenterAtY(12.0f), new Vector3(0.3f, 18.8f, 0.2f), 0.6f, 1.0f, 0.55f, 9, 0.8f,
                vineAnchors, lanternAnchors, false, false);

            // 5. Tán Hoa Anh Đào 3 Tông Màu tách cụm thanh thoát (~20 cụm tán, đường kính 28-32m, đỉnh y~23.5m)
            var canopyClusters = new List<Vector4>();
            // 4 Cụm đỉnh vòm tách lớp nhẹ
            canopyClusters.Add(new Vector4(0.0f, 21.0f, 0.0f, 5.4f));
            for (int i = 0; i < 3; i++)
            {
                float ang = (i * 120f + 20f) * Mathf.Deg2Rad;
                float r = 4.0f + (i % 2) * 0.8f;
                canopyClusters.Add(new Vector4(Mathf.Cos(ang) * r, 19.6f + (i % 2) * 0.7f, Mathf.Sin(ang) * r, 4.4f + (i % 2) * 0.5f));
            }
            // 8 Cụm tầng giữa
            for (int i = 0; i < 8; i++)
            {
                float ang = (i * 45f + 12f) * Mathf.Deg2Rad;
                float r = 6.8f + (i % 3) * 1.4f;
                float cy = 16.6f + (i % 3) * 0.9f;
                float rad = 3.9f + (i % 2) * 0.8f;
                canopyClusters.Add(new Vector4(Mathf.Cos(ang) * r, cy, Mathf.Sin(ang) * r, rad));
            }
            // 8 Cụm vành ngoài tạo vòm tán ~30-32m thoáng mắt
            for (int i = 0; i < 8; i++)
            {
                float ang = (i * 45f + 34f) * Mathf.Deg2Rad;
                float r = 10.6f + (i % 3) * 1.4f;
                float cy = 14.2f + (i % 3) * 0.8f;
                float rad = 3.3f + (i % 2) * 0.8f;
                canopyClusters.Add(new Vector4(Mathf.Cos(ang) * r, cy, Mathf.Sin(ang) * r, rad));
            }

            float step = 1.25f;
            var placedBlossoms = new HashSet<Vector3Int>();
            foreach (var c in canopyClusters)
            {
                int rSteps = Mathf.CeilToInt(c.w / step);
                int ySteps = Mathf.CeilToInt((c.w * 0.54f) / step);
                for (int ix = -rSteps; ix <= rSteps; ix++)
                {
                    for (int iy = -ySteps; iy <= ySteps; iy++)
                    {
                        for (int iz = -rSteps; iz <= rSteps; iz++)
                        {
                            float lx = ix * step;
                            float ly = iy * step;
                            float lz = iz * step;
                            float norm = (lx * lx + lz * lz) / (c.w * c.w) + (ly * ly) / ((c.w * 0.54f) * (c.w * 0.54f));
                            float n = Mathf.PerlinNoise((c.x + lx) * 0.28f + 3f, (c.z + lz) * 0.28f + (c.y + ly) * 0.25f);
                            if (norm > 0.68f + n * 0.42f) continue;

                            if (norm < 0.28f && iy > -ySteps + 1 && iy < ySteps - 1) continue;

                            Vector3 worldP = new Vector3(c.x + lx, c.y + ly, c.z + lz);
                            Vector3Int key = new Vector3Int(Mathf.RoundToInt(worldP.x / step), Mathf.RoundToInt(worldP.y / step), Mathf.RoundToInt(worldP.z / step));
                            if (!placedBlossoms.Add(key)) continue;

                            BlockType blossomMat;
                            double roll = rng.NextDouble();
                            bool isUnderside = (iy <= -ySteps + 1) || (worldP.y < c.y - c.w * 0.16f);
                            bool isSunlit = (worldP.y >= 18.8f) || (iy >= ySteps - 1) ||
                                            (norm > 0.58f && (worldP.x * 0.55f + worldP.z * 0.85f) > 5.0f);

                            if (isUnderside)
                                blossomMat = roll < 0.65 ? BlockType.SakuraLeafDeep : BlockType.SakuraLeaf;
                            else if (isSunlit)
                                blossomMat = roll < 0.75 ? BlockType.SakuraLeafLight : BlockType.SakuraLeaf;
                            else
                                blossomMat = roll < 0.55 ? BlockType.SakuraLeaf : (roll < 0.80 ? BlockType.SakuraLeafLight : BlockType.SakuraLeafDeep);

                            AddExtraWorldBox(blossomMat, worldP, Quaternion.identity, Vector3.one * (step * 1.02f));

                            if (norm > 0.62f && rng.NextDouble() < 0.22)
                            {
                                float tuftScale = 0.65f + (float)(rng.NextDouble() * 0.25f);
                                Vector3 tuftOffset = new Vector3(
                                    (float)(rng.NextDouble() - 0.5) * 0.7f,
                                    (float)(rng.NextDouble() - 0.5) * 0.5f,
                                    (float)(rng.NextDouble() - 0.5) * 0.7f);
                                AddExtraWorldBox(isSunlit ? BlockType.SakuraLeafLight : blossomMat,
                                    worldP + tuftOffset, Quaternion.identity, Vector3.one * tuftScale);
                            }
                        }
                    }
                }
            }

            // 6. Dây Hoa Anh Đào Rủ Liễu thanh mảnh (~42 dải) & Dây Rêu Xanh Mảnh (~24 dải)
            int branchPinkVines = 0;
            int branchGreenVines = 0;
            for (int i = 0; i < vineAnchors.Count; i++)
            {
                Vector3 anc = vineAnchors[i];
                if (i % 3 != 2 && branchPinkVines < 18 && rng.NextDouble() < 0.72)
                {
                    AddWeepingSakuraVine(anc, 3.2f + (float)(rng.NextDouble() * 4.0f), rng);
                    branchPinkVines++;
                }
                else if (branchGreenVines < 10 && rng.NextDouble() < 0.55)
                {
                    AddHangingGreenVine(anc + new Vector3((float)(rng.NextDouble() - 0.5) * 0.6f, 0f, (float)(rng.NextDouble() - 0.5) * 0.6f),
                        3.2f + (float)(rng.NextDouble() * 4.0f), rng);
                    branchGreenVines++;
                }
            }

            for (int i = 0; i < 24; i++)
            {
                float ang = (i / 24f) * Mathf.PI * 2f + (float)(rng.NextDouble() * 0.12);
                float r = 6.0f + (float)(rng.NextDouble() * 8.5f);
                float topY = 13.5f + (float)(rng.NextDouble() * 2.7f);
                float len = 2.8f + (float)(rng.NextDouble() * 4.0f);
                AddWeepingSakuraVine(new Vector3(Mathf.Cos(ang) * r, topY, Mathf.Sin(ang) * r), len, rng);
            }

            for (int i = 0; i < 14; i++)
            {
                float ang = (i / 14f) * Mathf.PI * 2f + (float)(rng.NextDouble() * 0.18);
                float r = 6.0f + (float)(rng.NextDouble() * 8.2f);
                float topY = 13.5f + (float)(rng.NextDouble() * 2.6f);
                float len = 2.8f + (float)(rng.NextDouble() * 3.8f);
                AddHangingGreenVine(new Vector3(Mathf.Cos(ang) * r, topY, Mathf.Sin(ang) * r), len, rng);
            }

            // 7. 12 Đèn Lồng Vàng Ấm Treo Xích Mảnh Dưới Các Cành Chính (8 từ 4 cành thấp + 4 từ 4 cành cao)
            int lanternsPlaced = 0;
            for (int i = 0; i < lanternAnchors.Count && lanternsPlaced < 12; i++)
            {
                if (i >= 8 && (i % 2) == 1) continue;
                float drop = 2.0f + ((lanternsPlaced * 5 + rng.Next(3)) % 7) * 0.42f;
                AddHangingSakuraLantern(lanternAnchors[i], drop);
                lanternsPlaced++;
            }

            // 8. Hàng rào gỗ mộc kèm đèn lồng ở 4 góc chéo tiền cảnh (r = 22m, chừa thông thoáng 4 trục đường N/S/E/W)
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
                    Vector3 postFloor = new Vector3(Mathf.Cos(rad) * 22.0f, 0.5f, Mathf.Sin(rad) * 22.0f);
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

            // 9. 12 trụ đèn lồng quanh chu vi Quảng trường 80x80m (bán kính 18 ô = 36m)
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

            // 0. Đặt ~26 cây Hoa Anh Đào rủ liễu tinh xảo tại các điểm cảnh quan quanh quảng trường, bờ hồ, đồi Đông Nam & rừng Tây/Bắc
            Vector3[] plazaLakeSakuras = {
                new Vector3(-44f, 0.96f,  34f), new Vector3( 46f, 0.92f,  32f),
                new Vector3(-56f, 1.02f,  -6f), new Vector3( 56f, 0.95f,  -8f),
                new Vector3(-48f, 1.05f, -44f), new Vector3( 42f, 0.98f, -46f),
                new Vector3(-54f, 0.94f, -92f), new Vector3( 38f, 0.96f, -96f)
            };
            for (int i = 0; i < plazaLakeSakuras.Length; i++)
                TrySpawnScenicSakuraAtWorld(plazaLakeSakuras[i].x, plazaLakeSakuras[i].z, plazaLakeSakuras[i].y, 6100 + i, true, true);

            Vector3[] southEastCliffSakuras = {
                new Vector3( 62f, 1.00f,  -74f), new Vector3( 92f, 0.95f, -104f),
                new Vector3(148f, 0.92f, -108f), new Vector3(166f, 0.88f,  -86f),
                new Vector3(-22f, 0.90f, -138f), new Vector3( 44f, 0.88f, -148f)
            };
            for (int i = 0; i < southEastCliffSakuras.Length; i++)
                TrySpawnScenicSakuraAtWorld(southEastCliffSakuras[i].x, southEastCliffSakuras[i].z, southEastCliffSakuras[i].y, 6200 + i, (i % 2 == 0), (i < 2));

            Vector3[] westForestSakuras = {
                new Vector3( -92f, 0.96f,  14f), new Vector3(-118f, 0.92f,  46f),
                new Vector3(-136f, 0.88f, -18f), new Vector3( -96f, 0.94f, -78f)
            };
            for (int i = 0; i < westForestSakuras.Length; i++)
                TrySpawnScenicSakuraAtWorld(westForestSakuras[i].x, westForestSakuras[i].z, westForestSakuras[i].y, 6300 + i, (i % 2 == 0), false);

            Vector3[] northMeadowSakuras = {
                new Vector3(-18f, 0.95f,  56f), new Vector3( 26f, 0.98f,  62f),
                new Vector3(-52f, 0.90f,  64f), new Vector3( 68f, 0.92f,  48f),
                new Vector3(112f, 0.90f,  38f), new Vector3(144f, 0.88f,  24f),
                new Vector3( 42f, 0.94f, 106f), new Vector3( 96f, 0.90f,  82f),
                new Vector3( -8f, 0.88f, 104f)
            };
            for (int i = 0; i < northMeadowSakuras.Length; i++)
                TrySpawnScenicSakuraAtWorld(northMeadowSakuras[i].x, northMeadowSakuras[i].z, northMeadowSakuras[i].y, 6400 + i, (i % 2 == 0), false);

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

            // 2. 460+ cây xanh, cây thông tuyết & ~24 cây Hoa Anh Đào rủ liễu phân bố toàn bản đồ!
            int scatteredSakuraCount = 0;
            const int maxScatteredSakura = 24;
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
                {
                    SpawnPineTreeAtCell(cx, y + 1, cz, rng.Next(5, 8));
                    MarkBlocked(cx, cz, 3);
                }
                else if (scatteredSakuraCount < maxScatteredSakura &&
                         (surface == BlockType.Grass || surface == BlockType.GrassLight || surface == BlockType.GrassDark) &&
                         rng.NextDouble() < 0.14)
                {
                    float sScale = 0.70f + (float)(rng.NextDouble() * 0.24f);
                    SpawnDetailedSakuraTree(
                        new Vector3(cx * cellSizeXZ, y * cellSizeY + 0.5f, cz * cellSizeXZ),
                        sScale, 7000 + i, (scatteredSakuraCount % 4 == 0), false);
                    scatteredSakuraCount++;
                    MarkBlocked(cx, cz, 5);
                }
                else
                {
                    SpawnTreeAtCell(cx, y + 1, cz, BlockType.GreenLeaf, BlockType.GreenLeafDark, rng.Next(3, 6));
                    MarkBlocked(cx, cz, 3);
                }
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

        private bool TrySpawnScenicSakuraAtWorld(float wx, float wz, float scale, int seed, bool withLanterns, bool withMound)
        {
            int cx = Mathf.RoundToInt(wx / cellSizeXZ);
            int cz = Mathf.RoundToInt(wz / cellSizeXZ);
            int gx = cx + gridHalfSize;
            int gz = cz + gridHalfSize;
            if (gx < 10 || gx >= _sizeX - 10 || gz < 10 || gz >= _sizeZ - 10) return false;
            if (!_isInsideIsland[gx, gz] || _isBlockedForTree[gx, gz]) return false;

            int y = _surfaceY[gx, gz];
            if (y < 0 || y > 18) return false;

            BlockType surface = GetCell(gx, y - MinY, gz);
            if (surface != BlockType.Grass && surface != BlockType.GrassLight && surface != BlockType.GrassDark)
                return false;

            SpawnDetailedSakuraTree(new Vector3(cx * cellSizeXZ, y * cellSizeY + 0.5f, cz * cellSizeXZ),
                scale, seed, withLanterns, withMound);
            MarkBlocked(cx, cz, 4);
            return true;
        }

        private void SpawnDetailedSakuraTree(Vector3 baseWorldPos, float scale, int seed, bool withHangingLanterns, bool withMossyMound)
        {
            System.Random rng = new System.Random(seed);

            // Đế gỗ chôn âm xuống nền để không bị hở chân trên địa hình dốc
            AddExtraWorldBox(BlockType.WoodDark, baseWorldPos + Vector3.down * 0.6f,
                Quaternion.identity, new Vector3(1.35f * scale, 1.4f, 1.35f * scale));

            // Bồn đá rêu nhỏ quanh gốc (tùy chọn cho cây cảnh quan lớn)
            if (withMossyMound)
            {
                for (int i = 0; i < 7; i++)
                {
                    float ang = (i / 7f) * Mathf.PI * 2f + (float)(rng.NextDouble() * 0.4);
                    float r = (1.6f + (float)(rng.NextDouble() * 0.7f)) * scale;
                    BlockType bt = (i % 3 == 0) ? BlockType.GreenLeaf : (i % 2 == 0 ? BlockType.StoneLight : BlockType.StoneDark);
                    AddExtraWorldBox(bt, baseWorldPos + new Vector3(Mathf.Cos(ang) * r, 0.25f, Mathf.Sin(ang) * r),
                        Quaternion.identity, new Vector3(0.95f * scale, 0.90f, 0.95f * scale));
                }
            }

            // 4 rễ nổi ngắn bám mặt đất
            for (int i = 0; i < 4; i++)
            {
                float rAng = (i * 90f + (float)(rng.NextDouble() * 35.0 - 17.5)) * Mathf.Deg2Rad;
                AddExtraWorldBox(BlockType.WoodDark,
                    baseWorldPos + new Vector3(Mathf.Cos(rAng) * 0.95f * scale, 0.65f * scale, Mathf.Sin(rAng) * 0.95f * scale),
                    Quaternion.identity, Vector3.one * (0.78f * scale));
                AddExtraWorldBox(BlockType.Wood,
                    baseWorldPos + new Vector3(Mathf.Cos(rAng) * 1.60f * scale, 0.22f * scale, Mathf.Sin(rAng) * 1.60f * scale),
                    Quaternion.identity, Vector3.one * (0.62f * scale));
            }

            // Thân uốn cong mềm mại
            float leanAng = (float)(rng.NextDouble() * Mathf.PI * 2f);
            Vector3 leanDir = new Vector3(Mathf.Cos(leanAng), 0f, Mathf.Sin(leanAng));
            float trunkH = (5.2f + (float)(rng.NextDouble() * 1.6f)) * scale;
            int tSteps = 6;
            for (int s = 0; s <= tSteps; s++)
            {
                float r = s / (float)tSteps;
                Vector3 p = baseWorldPos + leanDir * (Mathf.Sin(r * Mathf.PI * 0.85f) * 0.75f * scale) + Vector3.up * (r * trunkH);
                float thick = Mathf.Lerp(1.15f, 0.72f, r) * scale;
                AddExtraWorldBox((s & 1) == 0 ? BlockType.WoodDark : BlockType.Wood, p, Quaternion.identity, Vector3.one * thick);
            }
            Vector3 trunkTop = baseWorldPos + leanDir * (Mathf.Sin(Mathf.PI * 0.85f) * 0.75f * scale) + Vector3.up * trunkH;

            // 5 cành chính tỏa tròn 360 độ
            var branchTips = new List<Vector3>();
            var vineAnchors = new List<Vector3>();
            var lanternAnchors = new List<Vector3>();

            float baseRot = (float)(rng.NextDouble() * Mathf.PI * 2f);
            for (int b = 0; b < 5; b++)
            {
                float ang = baseRot + b * (72f * Mathf.Deg2Rad) + (float)(rng.NextDouble() * 0.28 - 0.14);
                float reach = (4.2f + (float)(rng.NextDouble() * 2.0f)) * scale;
                float tipY = (6.4f + (float)(rng.NextDouble() * 2.2f)) * scale;
                Vector3 bStart = Vector3.Lerp(baseWorldPos + Vector3.up * (trunkH * 0.78f), trunkTop, (b & 1) == 0 ? 0.55f : 1.0f);
                Vector3 bEnd = baseWorldPos + new Vector3(Mathf.Cos(ang) * reach, tipY, Mathf.Sin(ang) * reach);

                for (int s = 1; s <= 4; s++)
                {
                    float r = s / 4f;
                    Vector3 p = Vector3.Lerp(bStart, bEnd, r);
                    p.y += Mathf.Sin(r * Mathf.PI) * 0.65f * scale;
                    float thick = Mathf.Lerp(0.78f, 0.42f, r) * scale;
                    AddExtraWorldBox((s & 1) == 0 ? BlockType.WoodDark : BlockType.Wood, p, Quaternion.identity, Vector3.one * thick);

                    if (s == 2 || s == 4)
                        vineAnchors.Add(p + Vector3.down * (thick * 0.45f));
                    if (withHangingLanterns && (b == 0 || b == 2 || b == 4) && s == 3)
                        lanternAnchors.Add(p + Vector3.down * (thick * 0.48f));
                }
                branchTips.Add(bEnd);
            }

            // 8 cụm tán hoa Anh Đào 3 tông màu thoáng đẹp (1 đỉnh + 5 đầu cành + 2 tầng giữa)
            var clusters = new List<Vector4>();
            Vector3 crownCenter = trunkTop + Vector3.up * (2.55f * scale);
            clusters.Add(new Vector4(crownCenter.x, crownCenter.y, crownCenter.z, 3.2f * scale));
            for (int b = 0; b < branchTips.Count; b++)
            {
                Vector3 tip = branchTips[b];
                float rad = (2.35f + (float)(rng.NextDouble() * 0.85f)) * scale;
                clusters.Add(new Vector4(tip.x, tip.y + 0.9f * scale, tip.z, rad));
                if (b == 1 || b == 3)
                {
                    Vector3 mid = Vector3.Lerp(crownCenter, tip, 0.52f);
                    clusters.Add(new Vector4(mid.x, mid.y + 0.4f * scale, mid.z, 2.55f * scale));
                }
            }

            float step = 1.40f * scale;
            var placed = new HashSet<Vector3Int>();
            float sunlitYCut = baseWorldPos.y + 7.9f * scale;
            foreach (var c in clusters)
            {
                int rSteps = Mathf.CeilToInt(c.w / step);
                int ySteps = Mathf.CeilToInt((c.w * 0.56f) / step);
                for (int ix = -rSteps; ix <= rSteps; ix++)
                {
                    for (int iy = -ySteps; iy <= ySteps; iy++)
                    {
                        for (int iz = -rSteps; iz <= rSteps; iz++)
                        {
                            float lx = ix * step;
                            float ly = iy * step;
                            float lz = iz * step;
                            float norm = (lx * lx + lz * lz) / (c.w * c.w) + (ly * ly) / ((c.w * 0.56f) * (c.w * 0.56f));
                            float n = Mathf.PerlinNoise((c.x + lx) * 0.32f + 2f, (c.z + lz) * 0.32f + (c.y + ly) * 0.25f);
                            if (norm > 0.72f + n * 0.40f) continue;
                            if (norm < 0.25f && iy > -ySteps + 1 && iy < ySteps - 1) continue;

                            Vector3 worldP = new Vector3(c.x + lx, c.y + ly, c.z + lz);
                            Vector3Int key = new Vector3Int(Mathf.RoundToInt(worldP.x / step), Mathf.RoundToInt(worldP.y / step), Mathf.RoundToInt(worldP.z / step));
                            if (!placed.Add(key)) continue;

                            BlockType matType;
                            double roll = rng.NextDouble();
                            if (iy <= -ySteps + 1 || worldP.y < c.y - c.w * 0.14f)
                                matType = roll < 0.60 ? BlockType.SakuraLeafDeep : BlockType.SakuraLeaf;
                            else if (worldP.y >= sunlitYCut || iy >= ySteps - 1)
                                matType = roll < 0.75 ? BlockType.SakuraLeafLight : BlockType.SakuraLeaf;
                            else
                                matType = roll < 0.55 ? BlockType.SakuraLeaf : (roll < 0.80 ? BlockType.SakuraLeafLight : BlockType.SakuraLeafDeep);

                            AddExtraWorldBox(matType, worldP, Quaternion.identity, Vector3.one * (step * 1.04f));
                        }
                    }
                }
            }

            // 10-12 dải hoa rủ mảnh + 4-5 dây rêu xanh (luôn giữ cao hơn mặt đất >= 3.0m để nhân vật đi qua thoải mái)
            float minStrandY = baseWorldPos.y + 3.0f;
            int pinkCount = Mathf.Min(11, vineAnchors.Count + 2);
            for (int i = 0; i < pinkCount; i++)
            {
                Vector3 topP;
                if (i < vineAnchors.Count)
                {
                    topP = vineAnchors[i];
                }
                else
                {
                    Vector3 tip = branchTips[i % branchTips.Count];
                    topP = tip + Vector3.down * (0.25f * scale);
                }

                float maxLen = Mathf.Max(0.8f, topP.y - minStrandY);
                float len = Mathf.Min((1.8f + (float)(rng.NextDouble() * 1.9f)) * scale, maxLen);
                int segs = Mathf.Max(3, Mathf.RoundToInt(len / 0.62f));
                for (int k = 0; k <= segs; k++)
                {
                    float u = k / (float)segs;
                    float w = Mathf.Lerp(0.52f, 0.28f, u);
                    BlockType bt = (k == segs) ? BlockType.SakuraLeafLight : ((k & 1) == 0 ? BlockType.SakuraLeaf : BlockType.SakuraLeafDeep);
                    AddExtraWorldBox(bt, topP + Vector3.down * (k * 0.62f), Quaternion.identity, new Vector3(w, 0.68f, w));
                }
            }

            int greenCount = Mathf.Min(5, vineAnchors.Count);
            for (int i = 0; i < greenCount; i++)
            {
                Vector3 topP = vineAnchors[(i * 2) % vineAnchors.Count] + new Vector3(0.32f, 0f, -0.28f);
                float maxLen = Mathf.Max(0.8f, topP.y - minStrandY);
                float len = Mathf.Min((1.6f + (float)(rng.NextDouble() * 1.5f)) * scale, maxLen);
                int segs = Mathf.Max(2, Mathf.RoundToInt(len / 0.60f));
                for (int k = 0; k <= segs; k++)
                {
                    float w = Mathf.Lerp(0.28f, 0.20f, k / (float)segs);
                    AddExtraWorldBox(BlockType.VineGreen, topP + Vector3.down * (k * 0.60f), Quaternion.identity, new Vector3(w, 0.65f, w));
                }
            }

            // 2-3 đèn lồng vàng nhỏ treo xích
            for (int i = 0; i < lanternAnchors.Count && i < 3; i++)
            {
                Vector3 anchor = lanternAnchors[i];
                float maxDrop = Mathf.Max(0.75f, anchor.y - (baseWorldPos.y + 3.55f));
                float drop = Mathf.Clamp((1.35f + i * 0.40f) * scale, 0.75f, maxDrop);
                AddExtraWorldBox(BlockType.WoodDark, anchor + Vector3.down * (drop * 0.5f), Quaternion.identity, new Vector3(0.11f, drop, 0.11f));
                Vector3 lPos = anchor + Vector3.down * (drop + 0.42f);
                AddExtraWorldBox(BlockType.WoodDark, lPos + Vector3.up * 0.40f, Quaternion.identity, new Vector3(0.68f, 0.12f, 0.68f));
                AddExtraWorldBox(BlockType.LanternGlow, lPos, Quaternion.identity, new Vector3(0.52f, 0.74f, 0.52f));
                AddExtraWorldBox(BlockType.WoodDark, lPos + Vector3.down * 0.40f, Quaternion.identity, new Vector3(0.62f, 0.12f, 0.62f));
            }

            // 8 cánh hoa rụng quanh gốc cây
            for (int i = 0; i < 8; i++)
            {
                float pAng = (float)(rng.NextDouble() * Mathf.PI * 2f);
                float pDist = (2.0f + (float)(rng.NextDouble() * 4.2f)) * scale;
                float pSize = 0.45f + (float)(rng.NextDouble() * 0.40f);
                AddExtraWorldBox((i & 1) == 0 ? BlockType.SakuraLeafLight : BlockType.SakuraLeaf,
                    baseWorldPos + new Vector3(Mathf.Cos(pAng) * pDist, 0.04f, Mathf.Sin(pAng) * pDist),
                    Quaternion.Euler(0f, (float)(rng.NextDouble() * 90f), 0f), new Vector3(pSize, 0.08f, pSize));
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

            Shader mapShader = customVoxelShader != null
                ? customVoxelShader
                : (Shader.Find("Shaderwing/VoxelWorldLit") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));

            // Tạo sẵn Material dùng chung cho tất cả 16 Chunk (giảm Draw Call & tiết kiệm RAM cho Mobile)
            var sharedMats = new Dictionary<BlockType, Material>();
            foreach (BlockType bt in System.Enum.GetValues(typeof(BlockType)))
            {
                if (bt == BlockType.Air) continue;
                var m = GetMaterialForType(mapShader, bt);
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

            // PointLight ánh lửa ấm trong Hang Boss Rồng, Hang Đông Nam, Đình Gỗ & 3 đèn vàng dưới tán Đại thụ Anh Đào
            CreateWarmPointLight(container.transform, "SakuraCanopyLight_Center", new Vector3(0f, 11.8f, 0f), new Color(1f, 0.74f, 0.30f), 30f, 45f);
            CreateWarmPointLight(container.transform, "SakuraCanopyLight_West", new Vector3(-9f, 11.5f, 3f), new Color(1f, 0.70f, 0.34f), 22f, 22f);
            CreateWarmPointLight(container.transform, "SakuraCanopyLight_East", new Vector3(9f, 11.5f, -3f), new Color(1f, 0.72f, 0.32f), 22f, 22f);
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

                bool isWalkableOrSolidProp = kvp.Key != BlockType.Cloud &&
                                             kvp.Key != BlockType.CloudPink &&
                                             kvp.Key != BlockType.SunGlow &&
                                             kvp.Key != BlockType.FlowerYellow &&
                                             kvp.Key != BlockType.FlowerPink &&
                                             kvp.Key != BlockType.FlowerWhite &&
                                             kvp.Key != BlockType.SakuraLeaf &&
                                             kvp.Key != BlockType.SakuraLeafLight &&
                                             kvp.Key != BlockType.SakuraLeafDeep &&
                                             kvp.Key != BlockType.VineGreen &&
                                             kvp.Key != BlockType.Water &&
                                             kvp.Key != BlockType.WaterFoam;

                if (generateColliderForRaycast && isWalkableOrSolidProp)
                    go.AddComponent<MeshCollider>().sharedMesh = mesh;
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
            vfxGo.transform.localPosition = new Vector3(0f, 18.0f, 0f);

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
            main.maxParticles = 400;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.48f, 0.74f, 1.0f),
                new Color(1.0f, 0.82f, 0.92f, 1.0f));

            var emission = ps.emission;
            emission.rateOverTime = 58f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 15.0f;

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
                mat.SetFloat("_Smoothness", 0.14f);
            if (mat.HasProperty("_GridScale"))
                mat.SetFloat("_GridScale", cellSizeXZ);
            if (mat.HasProperty("_GrainStrength"))
                mat.SetFloat("_GrainStrength", 0.10f);
            if (mat.HasProperty("_GrainScale"))
                mat.SetFloat("_GrainScale", 3.5f);
            if (mat.HasProperty("_EdgeDarken"))
                mat.SetFloat("_EdgeDarken", 0.10f);
            if (mat.HasProperty("_RimStrength"))
                mat.SetFloat("_RimStrength", 0.22f);
            if (mat.HasProperty("_IsWater"))
                mat.SetFloat("_IsWater", 0.0f);
            if (mat.HasProperty("_EmissionColor"))
                mat.SetColor("_EmissionColor", Color.black);

            Color baseCol = Color.white;
            switch (type)
            {
                case BlockType.Grass:
                    baseCol = new Color(0.38f, 0.72f, 0.20f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.12f);
                    SetPropIfPresent(mat, "_GrainScale", 3.6f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.09f);
                    break;
                case BlockType.GrassLight:
                    baseCol = new Color(0.52f, 0.82f, 0.24f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.12f);
                    SetPropIfPresent(mat, "_GrainScale", 3.6f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.09f);
                    break;
                case BlockType.GrassDark:
                    baseCol = new Color(0.26f, 0.58f, 0.16f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.12f);
                    SetPropIfPresent(mat, "_GrainScale", 3.6f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.09f);
                    break;
                case BlockType.DirtPath:
                    baseCol = new Color(0.88f, 0.63f, 0.33f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.13f);
                    SetPropIfPresent(mat, "_GrainScale", 4.0f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.08f);
                    break;
                case BlockType.DirtRim:
                    baseCol = new Color(0.60f, 0.39f, 0.22f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.13f);
                    SetPropIfPresent(mat, "_GrainScale", 4.0f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.08f);
                    break;
                case BlockType.RedMesa:
                    baseCol = new Color(0.86f, 0.42f, 0.18f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.16f);
                    SetPropIfPresent(mat, "_GrainScale", 2.8f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.14f);
                    break;
                case BlockType.RedMesaDark:
                    baseCol = new Color(0.72f, 0.30f, 0.12f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.16f);
                    SetPropIfPresent(mat, "_GrainScale", 2.8f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.14f);
                    break;
                case BlockType.Sand:
                    baseCol = new Color(0.94f, 0.84f, 0.54f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.13f);
                    SetPropIfPresent(mat, "_GrainScale", 4.0f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.08f);
                    break;
                case BlockType.Stone:
                    baseCol = new Color(0.56f, 0.52f, 0.62f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.16f);
                    SetPropIfPresent(mat, "_GrainScale", 2.8f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.14f);
                    break;
                case BlockType.StoneDark:
                    baseCol = new Color(0.42f, 0.39f, 0.49f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.16f);
                    SetPropIfPresent(mat, "_GrainScale", 2.8f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.14f);
                    break;
                case BlockType.StoneLight:
                    baseCol = new Color(0.76f, 0.73f, 0.78f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.16f);
                    SetPropIfPresent(mat, "_GrainScale", 2.8f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.14f);
                    break;
                case BlockType.Snow:
                    baseCol = new Color(0.98f, 0.98f, 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.35f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.06f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.06f);
                    break;
                case BlockType.CrystalPurple:
                    baseCol = new Color(0.66f, 0.26f, 0.92f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.45f, 0.12f, 0.75f));
                    break;
                case BlockType.Wood:
                    baseCol = new Color(0.66f, 0.40f, 0.19f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.14f);
                    SetPropIfPresent(mat, "_GrainScale", 4.2f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.13f);
                    break;
                case BlockType.WoodDark:
                    baseCol = new Color(0.42f, 0.23f, 0.12f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.14f);
                    SetPropIfPresent(mat, "_GrainScale", 4.2f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.13f);
                    break;
                case BlockType.RoofTile:
                    baseCol = new Color(0.64f, 0.24f, 0.20f);
                    break;
                case BlockType.SailWhite:
                    baseCol = new Color(0.99f, 0.95f, 0.86f);
                    break;
                case BlockType.Water:
                    baseCol = new Color(0.14f, 0.60f, 0.98f);
                    SetPropIfPresent(mat, "_IsWater", 1.0f);
                    SetPropIfPresent(mat, "_Smoothness", 0.92f);
                    SetPropIfPresent(mat, "_WaterWaveSpeed", 1.9f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.0f);
                    break;
                case BlockType.WaterFoam:
                    baseCol = new Color(0.84f, 0.96f, 1.0f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.12f, 0.18f, 0.24f));
                    break;
                case BlockType.SakuraLeaf:
                    baseCol = new Color(0.98f, 0.48f, 0.73f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.08f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.06f);
                    SetPropIfPresent(mat, "_RimStrength", 0.38f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.18f, 0.05f, 0.11f));
                    break;
                case BlockType.SakuraLeafLight:
                    baseCol = new Color(1.0f, 0.76f, 0.88f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.07f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.05f);
                    SetPropIfPresent(mat, "_RimStrength", 0.46f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.30f, 0.14f, 0.18f));
                    break;
                case BlockType.SakuraLeafDeep:
                    baseCol = new Color(0.84f, 0.24f, 0.54f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.09f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.07f);
                    SetPropIfPresent(mat, "_RimStrength", 0.30f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.11f, 0.02f, 0.06f));
                    break;
                case BlockType.GreenLeaf:
                    baseCol = new Color(0.26f, 0.62f, 0.18f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.12f);
                    SetPropIfPresent(mat, "_GrainScale", 3.6f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.09f);
                    break;
                case BlockType.GreenLeafDark:
                    baseCol = new Color(0.16f, 0.46f, 0.14f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.12f);
                    SetPropIfPresent(mat, "_GrainScale", 3.6f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.09f);
                    break;
                case BlockType.PineLeaf:
                    baseCol = new Color(0.14f, 0.42f, 0.20f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.12f);
                    SetPropIfPresent(mat, "_GrainScale", 3.6f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.09f);
                    break;
                case BlockType.VineGreen:
                    baseCol = new Color(0.28f, 0.56f, 0.20f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.10f);
                    SetPropIfPresent(mat, "_GrainScale", 3.8f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.06f);
                    SetPropIfPresent(mat, "_RimStrength", 0.26f);
                    break;
                case BlockType.Cloud:
                    baseCol = new Color(1.0f, 0.92f, 0.94f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.0f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.0f);
                    SetPropIfPresent(mat, "_RimStrength", 0.0f);
                    break;
                case BlockType.CloudPink:
                    baseCol = new Color(1.0f, 0.70f, 0.68f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.0f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.0f);
                    SetPropIfPresent(mat, "_RimStrength", 0.0f);
                    break;
                case BlockType.FlowerYellow:
                    baseCol = new Color(1.0f, 0.90f, 0.18f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.28f, 0.22f, 0.02f));
                    break;
                case BlockType.FlowerPink:
                    baseCol = new Color(1.0f, 0.42f, 0.72f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.25f, 0.06f, 0.15f));
                    break;
                case BlockType.FlowerWhite:
                    baseCol = new Color(1.0f, 0.99f, 0.96f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(0.15f, 0.15f, 0.15f));
                    break;
                case BlockType.LanternGlow:
                    baseCol = new Color(1.0f, 0.84f, 0.26f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.0f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.0f);
                    SetPropIfPresent(mat, "_RimStrength", 0.0f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(4.0f, 2.3f, 0.45f));
                    break;
                case BlockType.CaveFireGlow:
                    baseCol = new Color(1.0f, 0.52f, 0.10f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.0f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.0f);
                    SetPropIfPresent(mat, "_RimStrength", 0.0f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(4.4f, 1.6f, 0.25f));
                    break;
                case BlockType.SunGlow:
                    baseCol = new Color(1.0f, 0.96f, 0.78f);
                    SetPropIfPresent(mat, "_GrainStrength", 0.0f);
                    SetPropIfPresent(mat, "_EdgeDarken", 0.0f);
                    SetPropIfPresent(mat, "_RimStrength", 0.0f);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(4.8f, 3.3f, 1.5f));
                    break;
            }

            mat.color = baseCol;
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", baseCol);
            return mat;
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
