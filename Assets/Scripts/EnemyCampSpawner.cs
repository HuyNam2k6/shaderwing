using UnityEngine;

namespace Shaderwing
{
    /// <summary>
    /// Quản lý & sinh 3 bãi quái vật tách biệt ở 3 khu vực khác nhau trên bản đồ:
    /// - Bãi 1 (Phía Tây / Trái): Bãi Skeleton Đội Giáp
    /// - Bãi 2 (Phía Bắc / Gần Núi Tuyết): Bãi Quỷ 1 Sừng Bắn Sét
    /// - Bãi 3 (Phía Đông / Bên Phải): Bãi Bông Hoa Hình Người Cầm Súng Phun Lửa
    /// </summary>
    [ExecuteAlways]
    public class EnemyCampSpawner : MonoBehaviour
    {
        [Header("Số lượng quái mỗi bãi")]
        public int monstersPerCamp = 6;

        [Header("Tọa độ 3 bãi quái tách biệt trên bản đồ 512 × 512 m")]
        public Vector3 skeletonCampCenter = new Vector3(56f, 4f, -110f);          // Bãi quái cấp thấp (100x120m - Đất Đỏ/Cát Nam-Đông Nam)
        public Vector3 oneHornDemonCampCenter = new Vector3(92f, 8f, 116f);       // Khu quái mạnh / Boss (100x100m - Đấu trường Đông Bắc)
        public Vector3 flowerFlamethrowerCampCenter = new Vector3(-135f, 4f, -45f); // Rừng quái (120x120m - Rừng Xanh phía Tây)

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

            SpawnCamp(root.transform, "Camp_ArmoredSkeletons_LowLevel", EnemyType.ArmoredSkeleton, skeletonCampCenter, 16f);
            SpawnCamp(root.transform, "Camp_OneHornDemons_BossZone", EnemyType.OneHornDemon, oneHornDemonCampCenter, 16f);
            SpawnCamp(root.transform, "Camp_FlowerFlamethrowers_Forest", EnemyType.FlowerFlamethrower, flowerFlamethrowerCampCenter, 18f);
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
