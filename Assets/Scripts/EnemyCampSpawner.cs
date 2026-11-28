using UnityEngine;

namespace Shaderwing
{
    /// <summary>
    /// Quản lý & sinh 3 bãi quái vật tách biệt + 4 Boss hoành tráng trên bản đồ 512 × 512 m:
    /// - Đấu Trường Tinh Thể Tím (Đông Bắc): World Boss Xích Diễm Long Vương (25,000 HP)
    /// - Bãi 1 (Nam / Đông Nam): 6 Skeleton Đội Giáp + Boss Cốt Vương Thiết Giáp (14,000 HP)
    /// - Bãi 2 (Cao nguyên Đông Bắc): 6 Quỷ 1 Sừng + Boss Lôi Đế Độc Giác (18,000 HP)
    /// - Bãi 3 (Rừng Xanh phía Tây): 6 Bông Hoa Phun Lửa + Boss Hỏa Hoa Nữ Hoàng (16,000 HP)
    /// </summary>
    [ExecuteAlways]
    public class EnemyCampSpawner : MonoBehaviour
    {
        // Đặt World Boss Xích Diễm Long Vương ngay khu quảng trường phẳng cạnh Cây Anh Đào Cổ Thụ (cách gốc cây ~34m, mặt hướng về gốc Anh Đào)
        public static readonly Vector3 DragonBossArenaPos = new Vector3(26f, 2f, 22f);

        public static readonly Vector3[] AllBossArenaPositions =
        {
            new Vector3(26f, 2f, 22f),     // 0: Xích Diễm Long Vương (Ngay gần Cây Anh Đào Cổ Thụ)
            new Vector3(56f, 4f, -110f),   // 1: Cốt Vương Thiết Giáp (Bãi Đất Đỏ)
            new Vector3(148f, 8f, 102f),   // 2: Lôi Đế Độc Giác (Cao Nguyên Đông Bắc)
            new Vector3(-135f, 4f, -45f)   // 3: Hỏa Hoa Nữ Hoàng (Rừng Xanh Phía Tây)
        };

        public static readonly string[] AllBossDisplayNamesVi =
        {
            "XÍCH DIỄM LONG VƯƠNG — BAN ĐÊM (1,000,000 HP)",
            "CỐT VƯƠNG THIẾT GIÁP (14,000 HP)",
            "LÔI ĐẾ ĐỘC GIÁC (18,000 HP)",
            "HỎA HOA NỮ HOÀNG (16,000 HP)"
        };

        public static readonly string[] AllBossDisplayNamesEn =
        {
            "CRIMSON DRAGON LORD — NIGHT ONLY (1,000,000 HP)",
            "IRONCLAD BONE KING (14,000 HP)",
            "THUNDER HORN EMPEROR (18,000 HP)",
            "INFERNO FLORA QUEEN (16,000 HP)"
        };

        public static string[] AllBossDisplayNames => GameSettingsManager.IsEnglish ? AllBossDisplayNamesEn : AllBossDisplayNamesVi;

        [Header("Số lượng quái mỗi bãi")]
        public int monstersPerCamp = 6;

        [Header("Tọa độ 3 bãi quái & Đấu trường Boss trên bản đồ 512 × 512 m")]
        public Vector3 skeletonCampCenter = new Vector3(56f, 4f, -110f);             // Bãi quái cấp thấp + Boss Cốt Vương
        public Vector3 oneHornDemonCampCenter = new Vector3(148f, 8f, 102f);         // Cao nguyên Quỷ 1 Sừng + Boss Lôi Đế
        public Vector3 flowerFlamethrowerCampCenter = new Vector3(-135f, 4f, -45f);  // Rừng Xanh + Boss Hỏa Hoa Nữ Hoàng
        public Vector3 dragonBossArenaCenter = new Vector3(26f, 2f, 22f);            // Quảng trường cạnh Cây Anh Đào — World Boss Rồng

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
                        UnityEditor.Selection.activeTransform = transform;
#endif
                    if (Application.isPlaying) Destroy(c.gameObject);
                    else DestroyImmediate(c.gameObject);
                }
            }

            var root = new GameObject(ContainerName);
            root.hideFlags = HideFlags.DontSave;
            root.transform.SetParent(transform, false);

            SpawnCamp(root.transform, "Camp_ArmoredSkeletons_LowLevel", EnemyType.ArmoredSkeleton, skeletonCampCenter, 17f);
            SpawnCamp(root.transform, "Camp_OneHornDemons_Highland", EnemyType.OneHornDemon, oneHornDemonCampCenter, 17f);
            SpawnCamp(root.transform, "Camp_FlowerFlamethrowers_Forest", EnemyType.FlowerFlamethrower, flowerFlamethrowerCampCenter, 18f);

            // Tự đồng bộ nếu scene cũ vẫn đang lưu tọa độ đấu trường xa cũ (92, 8, 116) -> dời về ngay gần Cây Anh Đào!
            if ((dragonBossArenaCenter - new Vector3(92f, 8f, 116f)).sqrMagnitude < 4f)
                dragonBossArenaCenter = DragonBossArenaPos;

            // 1. World Boss ngay gần Cây Anh Đào Cổ Thụ: Xích Diễm Long Vương (quay mặt về gốc Anh Đào)
            SpawnBoss(root.transform, "WorldBoss_AncientDragon", EnemyType.AncientDragonBoss, dragonBossArenaCenter, 225f);

            // 2. Boss Bãi Đất Đỏ: Cốt Vương Thiết Giáp
            SpawnBoss(root.transform, "Boss_SkeletonLord", EnemyType.SkeletonLordBoss, skeletonCampCenter, 0f);

            // 3. Boss Cao Nguyên Đông Bắc: Lôi Đế Độc Giác
            SpawnBoss(root.transform, "Boss_ThunderDemon", EnemyType.ThunderDemonBoss, oneHornDemonCampCenter, 225f);

            // 4. Boss Rừng Xanh Phía Tây: Hỏa Hoa Nữ Hoàng
            SpawnBoss(root.transform, "Boss_InfernoFlora", EnemyType.InfernoFloraBoss, flowerFlamethrowerCampCenter, 90f);
        }

        private void SpawnBoss(Transform parent, string bossName, EnemyType type, Vector3 pos, float yawDeg)
        {
            var bossGo = new GameObject(bossName);
            bossGo.transform.SetParent(parent, false);
            bossGo.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            var boss = bossGo.AddComponent<ProceduralEnemy>();
            boss.Initialize(type, pos);
        }

        private void SpawnCamp(Transform parent, string campName, EnemyType type, Vector3 center, float spreadRadius)
        {
            var campGo = new GameObject(campName);
            campGo.transform.SetParent(parent, false);
            campGo.transform.position = center;

            for (int i = 0; i < monstersPerCamp; i++)
            {
                float ang = i * (360f / Mathf.Max(1, monstersPerCamp)) * Mathf.Deg2Rad;
                Vector3 pos = center + new Vector3(Mathf.Cos(ang) * spreadRadius, 0f, Mathf.Sin(ang) * spreadRadius);

                var mobGo = new GameObject($"{type}_{i + 1}");
                mobGo.transform.SetParent(campGo.transform, false);
                var enemy = mobGo.AddComponent<ProceduralEnemy>();
                enemy.Initialize(type, pos);
            }
        }
    }
}
