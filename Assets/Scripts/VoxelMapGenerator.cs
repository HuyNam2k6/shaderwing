using UnityEngine;

namespace Shaderwing
{
    /// <summary>
    /// Generates a procedural 3D Voxel terrain with grass, dirt, and blocky trees.
    /// </summary>
    public class VoxelMapGenerator : MonoBehaviour
    {
        [Header("Map Settings")]
        public int mapSize = 32;
        public float noiseScale = 0.1f;
        public int maxHeight = 6;
        public int treeCount = 8;

        public int[,] HeightMap { get; private set; }

        private Material grassMat;
        private Material dirtMat;
        private Material trunkMat;
        private Material leavesMat;

        public void Generate()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            grassMat = new Material(urpLit) { color = new Color(0.26f, 0.68f, 0.24f) };
            dirtMat = new Material(urpLit) { color = new Color(0.45f, 0.30f, 0.17f) };
            trunkMat = new Material(urpLit) { color = new Color(0.35f, 0.21f, 0.10f) };
            leavesMat = new Material(urpLit) { color = new Color(0.14f, 0.48f, 0.15f) };

            GameObject mapHolder = new GameObject("VoxelMap");
            mapHolder.transform.parent = transform;
            HeightMap = new int[mapSize, mapSize];

            float seed = Random.Range(0f, 1000f);
            for (int x = 0; x < mapSize; x++)
            {
                for (int z = 0; z < mapSize; z++)
                {
                    float n = Mathf.PerlinNoise((x + seed) * noiseScale, (z + seed) * noiseScale);
                    int h = Mathf.Max(1, Mathf.RoundToInt(n * maxHeight));
                    HeightMap[x, z] = h;

                    // Spawn top 2 layers for performance
                    int startY = Mathf.Max(0, h - 2);
                    for (int y = startY; y < h; y++)
                    {
                        Material mat = (y == h - 1) ? grassMat : dirtMat;
                        SpawnBlock(new Vector3(x, y, z), mat, mapHolder.transform);
                    }
                }
            }

            // Spawn blocky trees
            for (int i = 0; i < treeCount; i++)
            {
                int tx = Random.Range(3, mapSize - 3);
                int tz = Random.Range(3, mapSize - 3);
                int ty = HeightMap[tx, tz];

                for (int y = 0; y < 3; y++)
                    SpawnBlock(new Vector3(tx, ty + y, tz), trunkMat, mapHolder.transform);

                for (int lx = -1; lx <= 1; lx++)
                    for (int lz = -1; lz <= 1; lz++)
                        SpawnBlock(new Vector3(tx + lx, ty + 3, tz + lz), leavesMat, mapHolder.transform);

                SpawnBlock(new Vector3(tx, ty + 4, tz), leavesMat, mapHolder.transform);
            }
        }

        public float GetGroundY(float worldX, float worldZ)
        {
            if (HeightMap == null) return 0f;
            int gx = Mathf.Clamp(Mathf.RoundToInt(worldX), 0, mapSize - 1);
            int gz = Mathf.Clamp(Mathf.RoundToInt(worldZ), 0, mapSize - 1);
            return HeightMap[gx, gz] - 0.5f;
        }

        private void SpawnBlock(Vector3 pos, Material mat, Transform parent)
        {
            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.transform.position = pos;
            block.transform.parent = parent;
            block.GetComponent<Renderer>().material = mat;
        }
    }
}
