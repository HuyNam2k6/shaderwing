using UnityEngine;
using Shaderwing.Procedural;

namespace Shaderwing
{
    /// <summary>
    /// Quản lý & sinh 7 bãi farm quái yếu tân thủ + 4 Boss trên Map 1 (Đảo Anh Đào).
    /// Tọa độ tự động nhân theo ProceduralSkyIslandMap.cellSizeXZ thực tế của Scene (2m hay 4m đều chuẩn 100%, tránh Quảng trường & 2 Hang NPC).
    /// </summary>
    [ExecuteAlways]
    public class EnemyCampSpawner : MonoBehaviour
    {
        private static Vector3 GridToWorld(float gx, float gy, float gz)
        {
            var map = ProceduralSkyIslandMap.ActiveInstance ?? FindAnyObjectByType<ProceduralSkyIslandMap>();
            float cellXZ = map != null ? map.cellSizeXZ : 4.0f;
            float cellY = map != null ? map.cellSizeY : 1.0f;
            Vector3 origin = map != null ? map.transform.position : Vector3.zero;
            return origin + new Vector3(gx * cellXZ, gy * cellY, gz * cellXZ);
        }

        private static float MapScaleFactor()
        {
            var map = ProceduralSkyIslandMap.ActiveInstance ?? FindAnyObjectByType<ProceduralSkyIslandMap>();
            return map != null ? Mathf.Max(0.5f, map.cellSizeXZ * 0.25f) : 1.0f;
        }

        // Tọa độ Đấu Trường Boss Rồng — chỉ áp dụng trên Map 1 (Đảo Anh Đào)
        public static Vector3 DragonBossArenaPos => GridToWorld(46f, 7f, 58f);

        public static Vector3[] AllBossArenaPositions => ProceduralSkyIslandMap.IsVolcanicMap2
            ? new[]
            {
                GridToWorld(-56f, 7f, -54f),  // 0: Cốt Vương Thiết Giáp (Cao Nguyên Núi Lửa — Tây Nam)
                GridToWorld(0f, 7f, 88f),     // 1: Lôi Đế Độc Giác (Đảo Chiến Trường Bắc)
                GridToWorld(0f, 7f, -86f)     // 2: Hỏa Hoa Nữ Hoàng (Đảo Chiến Trường Nam)
            }
            : new[]
            {
                GridToWorld(46f, 7f, 58f),     // 0: Xích Diễm Long Vương (Đấu Trường 8 Trụ Tinh Thể Tím — Đông Bắc)
                GridToWorld(28f, 4f, -55f),    // 1: Cốt Vương Thiết Giáp (Bãi Đất Đỏ — Nam/Đông Nam)
                GridToWorld(74f, 8f, 51f),     // 2: Lôi Đế Độc Giác (Cao Nguyên Đông Bắc)
                GridToWorld(-66f, 4f, -22f)    // 3: Hỏa Hoa Nữ Hoàng (Rừng Linh Mộc Phía Tây)
            };

        public static readonly string[] AllBossDisplayNamesVi =
        {
            "XÍCH DIỄM LONG VƯƠNG — BAN ĐÊM (5,000,000 HP)",
            "CỐT VƯƠNG THIẾT GIÁP (14,000 HP)",
            "LÔI ĐẾ ĐỘC GIÁC (18,000 HP)",
            "HỎA HOA NỮ HOÀNG (16,000 HP)"
        };

        public static readonly string[] AllBossDisplayNamesEn =
        {
            "CRIMSON DRAGON LORD — NIGHT ONLY (5,000,000 HP)",
            "IRONCLAD BONE KING (14,000 HP)",
            "THUNDER HORN EMPEROR (18,000 HP)",
            "INFERNO FLORA QUEEN (16,000 HP)"
        };

        public static readonly string[] Map2BossDisplayNamesVi =
        {
            "CỐT VƯƠNG THIẾT GIÁP (14,000 HP)",
            "LÔI ĐẾ ĐỘC GIÁC (18,000 HP)",
            "HỎA HOA NỮ HOÀNG (16,000 HP)"
        };

        public static readonly string[] Map2BossDisplayNamesEn =
        {
            "IRONCLAD BONE KING (14,000 HP)",
            "THUNDER HORN EMPEROR (18,000 HP)",
            "INFERNO FLORA QUEEN (16,000 HP)"
        };

        public static string[] AllBossDisplayNames => ProceduralSkyIslandMap.IsVolcanicMap2
            ? (GameSettingsManager.IsEnglish ? Map2BossDisplayNamesEn : Map2BossDisplayNamesVi)
            : (GameSettingsManager.IsEnglish ? AllBossDisplayNamesEn : AllBossDisplayNamesVi);

        [Header("Số lượng quái mỗi bãi chính (Map 1 Tân Thủ)")]
        public int monstersPerCamp = 6;

        private const string ContainerName = "__EnemyCamps";

        private void OnEnable()
        {
            RebuildCamps();
        }

        [ContextMenu("Rebuild Enemy Camps")]
        public void RebuildCamps()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i);
                if (c.name == ContainerName)
                {
#if UNITY_EDITOR
                    if (UnityEditor.Selection.activeTransform != null && UnityEditor.Selection.activeTransform.IsChildOf(c))
                    {
                        UnityEditor.Selection.objects = System.Array.Empty<UnityEngine.Object>();
                        UnityEditor.Selection.activeObject = null;
                    }
#endif
                    if (Application.isPlaying) Destroy(c.gameObject);
                    else DestroyImmediate(c.gameObject);
                }
            }

            var root = new GameObject(ContainerName);
            root.hideFlags = HideFlags.DontSave;
            root.transform.SetParent(transform, false);

            float spreadScale = MapScaleFactor();
            int mainCount = Mathf.Max(4, monstersPerCamp);
            int subCount = Mathf.Max(4, monstersPerCamp - 1);

            bool isMap2 = ProceduralSkyIslandMap.IsVolcanicMap2;
            if (isMap2)
            {
                // === 9 BÃI FARM QUÁI RỘNG RÃI TRÊN MAP 2 (XÍCH VIÊM CỔ THÀNH) ===
                SpawnCamp(root.transform, "Map2_Camp1_VolcanoCenter", EnemyType.OneHornDemon, GridToWorld(-56f, 7f, -54f), 15f * spreadScale, mainCount + 1);
                SpawnCamp(root.transform, "Map2_Camp2_VolcanoWest", EnemyType.FlowerFlamethrower, GridToWorld(-78f, 7f, -44f), 13f * spreadScale, mainCount);
                SpawnCamp(root.transform, "Map2_Camp3_VolcanoSouth", EnemyType.ArmoredSkeleton, GridToWorld(-48f, 6f, -76f), 13f * spreadScale, mainCount);
                SpawnCamp(root.transform, "Map2_Camp4_NorthOutpost", EnemyType.OneHornDemon, GridToWorld(0f, 7f, 86f), 15f * spreadScale, mainCount + 1);
                SpawnCamp(root.transform, "Map2_Camp5_SouthOutpost", EnemyType.FlowerFlamethrower, GridToWorld(0f, 7f, -84f), 15f * spreadScale, mainCount + 1);
                SpawnCamp(root.transform, "Map2_Camp6_SE_Approach", EnemyType.ArmoredSkeleton, GridToWorld(52f, 7f, -46f), 12f * spreadScale, mainCount);
                SpawnCamp(root.transform, "Map2_Camp7_NE_FrostEdge", EnemyType.OneHornDemon, GridToWorld(52f, 7f, 48f), 12f * spreadScale, mainCount);
                SpawnCamp(root.transform, "Map2_Camp8_CitadelWestFlank", EnemyType.ArmoredSkeleton, GridToWorld(-24f, 6f, -4f), 10f * spreadScale, subCount);
                SpawnCamp(root.transform, "Map2_Camp9_CitadelEastFlank", EnemyType.FlowerFlamethrower, GridToWorld(24f, 6f, -4f), 10f * spreadScale, subCount);

                // === 3 BOSS MAP 2 (World Boss Rồng chỉ xuất hiện ở Map 1) ===
                SpawnBoss(root.transform, "Boss_SkeletonLord", EnemyType.SkeletonLordBoss, GridToWorld(-56f, 7f, -54f), 45f);
                SpawnBoss(root.transform, "Boss_ThunderDemon", EnemyType.ThunderDemonBoss, GridToWorld(0f, 7f, 88f), 180f);
                SpawnBoss(root.transform, "Boss_InfernoFlora", EnemyType.InfernoFloraBoss, GridToWorld(0f, 7f, -86f), 0f);
                return;
            }

            // === 7 BÃI FARM QUÁI YẾU MAP 1 (ĐẢO ANH ĐÀO — PHÂN BỔ ĐỀU 4 HƯỚNG, TRÁNH QUẢNG TRƯỜNG & 2 HANG NPC) ===
            Vector3 campSouthRed = GridToWorld(28f, 4f, -55f);
            Vector3 campSePath = GridToWorld(38f, 4f, -30f);
            Vector3 campSwMeadow = GridToWorld(-38f, 4f, -42f);
            Vector3 campWestForest = GridToWorld(-66f, 4f, -22f);
            Vector3 campNwValley = GridToWorld(-54f, 4f, 14f);
            Vector3 campEastField = GridToWorld(58f, 5f, 16f);
            Vector3 campNeHighland = GridToWorld(74f, 8f, 51f);
            Vector3 dragonArena = DragonBossArenaPos;

            SpawnCamp(root.transform, "Camp1_Skeletons_SouthRed", EnemyType.ArmoredSkeleton, campSouthRed, 16f * spreadScale, mainCount);
            SpawnCamp(root.transform, "Camp2_Skeletons_SouthEast", EnemyType.ArmoredSkeleton, campSePath, 14f * spreadScale, subCount);
            SpawnCamp(root.transform, "Camp3_Skeletons_SouthWestMeadow", EnemyType.ArmoredSkeleton, campSwMeadow, 15f * spreadScale, mainCount);
            SpawnCamp(root.transform, "Camp4_Flowers_WestForest", EnemyType.FlowerFlamethrower, campWestForest, 17f * spreadScale, mainCount);
            SpawnCamp(root.transform, "Camp5_Flowers_NorthWestValley", EnemyType.FlowerFlamethrower, campNwValley, 14f * spreadScale, subCount);
            SpawnCamp(root.transform, "Camp6_Demons_EastField", EnemyType.OneHornDemon, campEastField, 15f * spreadScale, subCount);
            SpawnCamp(root.transform, "Camp7_Demons_NorthEastHighland", EnemyType.OneHornDemon, campNeHighland, 16f * spreadScale, mainCount);

            // === 4 BOSS MAP 1 ===
            SpawnBoss(root.transform, "WorldBoss_AncientDragon", EnemyType.AncientDragonBoss, dragonArena, 225f);
            SpawnBoss(root.transform, "Boss_SkeletonLord", EnemyType.SkeletonLordBoss, campSouthRed, 0f);
            SpawnBoss(root.transform, "Boss_ThunderDemon", EnemyType.ThunderDemonBoss, campNeHighland, 225f);
            SpawnBoss(root.transform, "Boss_InfernoFlora", EnemyType.InfernoFloraBoss, campWestForest, 90f);
        }

        private void SpawnBoss(Transform parent, string bossName, EnemyType type, Vector3 pos, float yawDeg)
        {
            var bossGo = new GameObject(bossName);
            bossGo.transform.SetParent(parent, false);
            bossGo.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            var boss = bossGo.AddComponent<ProceduralEnemy>();
            boss.Initialize(type, pos);
        }

        private void SpawnCamp(Transform parent, string campName, EnemyType type, Vector3 center, float spreadRadius, int count)
        {
            var campGo = new GameObject(campName);
            campGo.transform.SetParent(parent, false);
            campGo.transform.position = center;

            for (int i = 0; i < count; i++)
            {
                float ang = i * (360f / Mathf.Max(1, count)) * Mathf.Deg2Rad;
                Vector3 pos = center + new Vector3(Mathf.Cos(ang) * spreadRadius, 0f, Mathf.Sin(ang) * spreadRadius);

                var mobGo = new GameObject($"{type}_{i + 1}");
                mobGo.transform.SetParent(campGo.transform, false);
                var enemy = mobGo.AddComponent<ProceduralEnemy>();
                enemy.Initialize(type, pos);
            }
        }
    }
}
