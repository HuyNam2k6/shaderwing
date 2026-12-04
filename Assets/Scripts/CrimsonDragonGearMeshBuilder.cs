using System.Collections.Generic;
using UnityEngine;

namespace Shaderwing
{
    /// <summary>
    /// Bộ dựng Procedural 3D Mesh siêu chi tiết cho trang bị Đỏ Xích Diễm Long:
    /// - Long Giáp Xích Diễm (Áo giáp vảy rồng, cổ áo viền vàng, lõi lửa hình thoi, đai lưng ruby, 3 tà giáp, 2 cầu vai 3 tầng có Đầu Rồng 3D gầm rú).
    /// - Long Khố Xích Diễm (Giáp đùi vảy rồng nổi khối, viền vàng chữ V, giáp gối mũi giáo gắn ngọc lửa).
    /// - Long Ngoa Xích Diễm (Ủng chiến thần vảy rồng, cổ giày vàng chữ V, mũi giày móng vuốt rồng + cựa gót).
    /// - Huyết Long Quyền Giáp (Găng tay Hắc Thiết + Đầu Rồng nổi trên cẳng tay có trán ruby, mắt sáng, hàm lửa, sừng vàng + mu bàn tay vảy đỏ + 4 tinh thể khớp tay + 5 ngón móng vuốt rồng lửa).
    /// Tất cả mesh được cache tĩnh để giữ draw call thấp và đạt 60+ FPS mượt mà.
    /// </summary>
    public static class CrimsonDragonGearMeshBuilder
    {
        private struct MeshBucket
        {
            public List<Vector3> Verts;
            public List<int> Tris;

            public static MeshBucket Create() => new MeshBucket
            {
                Verts = new List<Vector3>(256),
                Tris = new List<int>(512)
            };

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                if (Verts.Count > 65000)
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(Verts);
                mesh.SetTriangles(Tris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                if (Application.isPlaying && Verts.Count > 0)
                    mesh.UploadMeshData(true); // Giải phóng ngay bộ đệm đỉnh trên CPU RAM!
                return mesh;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticGearMeshes()
        {
            _armorMeshesBuilt = false;
            _pantsMeshesBuilt = false;
            _bootsMeshesBuilt = false;
            _gauntletMeshesBuilt = false;
        }

        // ==================== CACHED MESHES ====================
        private static bool _armorMeshesBuilt;
        private static Mesh _armorRedMesh, _armorGoldMesh, _armorObsidianMesh, _armorFlameMesh, _armorIvoryMesh;
        private static Mesh _pauldronRedL, _pauldronGoldL, _pauldronObsidianL, _pauldronFlameL, _pauldronIvoryL;
        private static Mesh _pauldronRedR, _pauldronGoldR, _pauldronObsidianR, _pauldronFlameR, _pauldronIvoryR;

        private static bool _pantsMeshesBuilt;
        private static Mesh _pantsRedL, _pantsGoldL, _pantsObsidianL, _pantsFlameL;
        private static Mesh _pantsRedR, _pantsGoldR, _pantsObsidianR, _pantsFlameR;

        private static bool _bootsMeshesBuilt;
        private static Mesh _bootsRedL, _bootsGoldL, _bootsObsidianL, _bootsFlameL;
        private static Mesh _bootsRedR, _bootsGoldR, _bootsObsidianR, _bootsFlameR;

        private static bool _gauntletMeshesBuilt;
        private static Mesh _gauntletObsidianL, _gauntletRedL, _gauntletGoldL, _gauntletFlameL, _gauntletRubyL;
        private static Mesh _gauntletObsidianR, _gauntletRedR, _gauntletGoldR, _gauntletFlameR, _gauntletRubyR;

        // ==================== PUBLIC BUILDERS ====================

        public static void BuildCrimsonDragonArmor(
            Transform upperBody,
            Transform leftArm,
            Transform rightArm,
            Material redScaleMat,
            Material goldTrimMat,
            Material obsidianMat,
            Material flameCoreMat,
            Material ivoryTeethMat)
        {
            if (upperBody == null) return;
            EnsureArmorMeshes();

            var armorRoot = CreateChildRoot("CrimsonDragonArmor3D", upperBody);
            CreateMeshChild("ArmorScales", armorRoot, _armorRedMesh, redScaleMat);
            CreateMeshChild("ArmorGoldTrim", armorRoot, _armorGoldMesh, goldTrimMat);
            CreateMeshChild("ArmorUnderplate", armorRoot, _armorObsidianMesh, obsidianMat);
            CreateMeshChild("ArmorFlameCore", armorRoot, _armorFlameMesh, flameCoreMat);
            if (_armorIvoryMesh != null && _armorIvoryMesh.vertexCount > 0)
                CreateMeshChild("ArmorAccents", armorRoot, _armorIvoryMesh, ivoryTeethMat);

            if (leftArm != null)
            {
                var pL = CreateChildRoot("CrimsonDragonPauldron_L", leftArm);
                CreateMeshChild("PauldronScales_L", pL, _pauldronRedL, redScaleMat);
                CreateMeshChild("PauldronGold_L", pL, _pauldronGoldL, goldTrimMat);
                CreateMeshChild("PauldronObsidian_L", pL, _pauldronObsidianL, obsidianMat);
                CreateMeshChild("PauldronFlame_L", pL, _pauldronFlameL, flameCoreMat);
                CreateMeshChild("PauldronTeeth_L", pL, _pauldronIvoryL, ivoryTeethMat);
            }

            if (rightArm != null)
            {
                var pR = CreateChildRoot("CrimsonDragonPauldron_R", rightArm);
                CreateMeshChild("PauldronScales_R", pR, _pauldronRedR, redScaleMat);
                CreateMeshChild("PauldronGold_R", pR, _pauldronGoldR, goldTrimMat);
                CreateMeshChild("PauldronObsidian_R", pR, _pauldronObsidianR, obsidianMat);
                CreateMeshChild("PauldronFlame_R", pR, _pauldronFlameR, flameCoreMat);
                CreateMeshChild("PauldronTeeth_R", pR, _pauldronIvoryR, ivoryTeethMat);
            }
        }

        public static void BuildCrimsonDragonPants(
            Transform leftLeg,
            Transform rightLeg,
            Material redScaleMat,
            Material goldTrimMat,
            Material obsidianMat,
            Material flameCoreMat)
        {
            EnsurePantsMeshes();

            if (leftLeg != null)
            {
                var rootL = CreateChildRoot("CrimsonDragonPants_L", leftLeg);
                CreateMeshChild("PantsScales_L", rootL, _pantsRedL, redScaleMat);
                CreateMeshChild("PantsGold_L", rootL, _pantsGoldL, goldTrimMat);
                CreateMeshChild("PantsObsidian_L", rootL, _pantsObsidianL, obsidianMat);
                CreateMeshChild("PantsFlame_L", rootL, _pantsFlameL, flameCoreMat);
            }

            if (rightLeg != null)
            {
                var rootR = CreateChildRoot("CrimsonDragonPants_R", rightLeg);
                CreateMeshChild("PantsScales_R", rootR, _pantsRedR, redScaleMat);
                CreateMeshChild("PantsGold_R", rootR, _pantsGoldR, goldTrimMat);
                CreateMeshChild("PantsObsidian_R", rootR, _pantsObsidianR, obsidianMat);
                CreateMeshChild("PantsFlame_R", rootR, _pantsFlameR, flameCoreMat);
            }
        }

        public static void BuildCrimsonDragonBoots(
            Transform leftLeg,
            Transform rightLeg,
            Material redScaleMat,
            Material goldTrimMat,
            Material obsidianMat,
            Material flameCoreMat)
        {
            EnsureBootsMeshes();

            if (leftLeg != null)
            {
                var rootL = CreateChildRoot("CrimsonDragonBoots_L", leftLeg);
                CreateMeshChild("BootsScales_L", rootL, _bootsRedL, redScaleMat);
                CreateMeshChild("BootsGold_L", rootL, _bootsGoldL, goldTrimMat);
                CreateMeshChild("BootsObsidian_L", rootL, _bootsObsidianL, obsidianMat);
                CreateMeshChild("BootsFlame_L", rootL, _bootsFlameL, flameCoreMat);
            }

            if (rightLeg != null)
            {
                var rootR = CreateChildRoot("CrimsonDragonBoots_R", rightLeg);
                CreateMeshChild("BootsScales_R", rootR, _bootsRedR, redScaleMat);
                CreateMeshChild("BootsGold_R", rootR, _bootsGoldR, goldTrimMat);
                CreateMeshChild("BootsObsidian_R", rootR, _bootsObsidianR, obsidianMat);
                CreateMeshChild("BootsFlame_R", rootR, _bootsFlameR, flameCoreMat);
            }
        }

        public static void BuildCrimsonDragonGauntlets(
            Transform leftArm,
            Transform rightArm,
            Material obsidianMat,
            Material redScaleMat,
            Material goldTrimMat,
            Material flameCoreMat,
            Material rubyGemMat)
        {
            EnsureGauntletMeshes();

            if (leftArm != null)
            {
                var rootL = CreateChildRoot("CrimsonDragonGauntlet_L", leftArm);
                CreateMeshChild("GauntletObsidian_L", rootL, _gauntletObsidianL, obsidianMat);
                CreateMeshChild("GauntletScales_L", rootL, _gauntletRedL, redScaleMat);
                CreateMeshChild("GauntletGold_L", rootL, _gauntletGoldL, goldTrimMat);
                CreateMeshChild("GauntletFlame_L", rootL, _gauntletFlameL, flameCoreMat);
                CreateMeshChild("GauntletRuby_L", rootL, _gauntletRubyL, rubyGemMat);
            }

            if (rightArm != null)
            {
                var rootR = CreateChildRoot("CrimsonDragonGauntlet_R", rightArm);
                CreateMeshChild("GauntletObsidian_R", rootR, _gauntletObsidianR, obsidianMat);
                CreateMeshChild("GauntletScales_R", rootR, _gauntletRedR, redScaleMat);
                CreateMeshChild("GauntletGold_R", rootR, _gauntletGoldR, goldTrimMat);
                CreateMeshChild("GauntletFlame_R", rootR, _gauntletFlameR, flameCoreMat);
                CreateMeshChild("GauntletRuby_R", rootR, _gauntletRubyR, rubyGemMat);
            }
        }

        // ==================== 1. ÁO GIÁP RỒNG ĐỎ & CẦU VAI ĐẦU RỒNG ====================

        private static void EnsureArmorMeshes()
        {
            if (_armorMeshesBuilt && _armorRedMesh != null && _pauldronRedL != null) return;

            var red = MeshBucket.Create();
            var gold = MeshBucket.Create();
            var obs = MeshBucket.Create();
            var flame = MeshBucket.Create();
            var ivory = MeshBucket.Create();

            // 1A. Thân giáp nền (cuirass hình chữ V ngực nở eo thon, ôm sát Torso 0.66 x 0.76 x 0.36)
            AddTaperedBox(obs, new Vector3(0f, 0.34f, 0f), new Vector3(0.64f, 0.72f, 0.36f), new Vector3(0.72f, 0.72f, 0.40f));

            // 1B. Cổ áo giáp đứng viền vàng kim (High Gorget Collar như ảnh mẫu)
            int collarSegs = 14;
            for (int i = 0; i < collarSegs; i++)
            {
                float a0 = (i / (float)collarSegs) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)collarSegs) * Mathf.PI * 2f;
                float aMid = (a0 + a1) * 0.5f;
                Vector3 dir = new Vector3(Mathf.Sin(aMid), 0f, Mathf.Cos(aMid));
                float rx = 0.205f, rz = 0.175f;
                Vector3 c = new Vector3(dir.x * rx, 0.725f, dir.z * rz);
                Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
                // Thân cổ đỏ sẫm
                AddBox(red, c, new Vector3(0.095f, 0.115f, 0.036f), rot);
                // Viền vàng trên mép cổ
                AddBox(gold, c + Vector3.up * 0.056f, new Vector3(0.102f, 0.026f, 0.044f), rot);
                // Viền vàng dưới chân cổ
                AddBox(gold, c - Vector3.up * 0.052f, new Vector3(0.106f, 0.024f, 0.046f), rot);
            }
            // Mũi chữ V vàng phía trước cổ áo
            AddDiamondPlate(gold, new Vector3(0f, 0.65f, 0.198f), 0.11f, 0.09f, 0.032f, Quaternion.Euler(10f, 0f, 0f));

            // 1C. Hệ thống VẢY RỒNG ĐỎ NỔI KHỐI 3D xếp lớp trên ngực, bụng và lưng!
            // Hàng vảy ngực trên (phồng ngực oai vệ)
            AddScaleRowsOnSurface(red, 4, 5, -0.25f, 0.25f, 0.34f, 0.60f, 0.205f, 1f, 0.105f, 0.115f, 0.036f, 0.015f);
            // Hàng vảy bụng dưới (xếp chevron hội tụ xuống eo)
            AddScaleRowsOnSurface(red, 3, 4, -0.18f, 0.18f, 0.10f, 0.31f, 0.195f, 1f, 0.098f, 0.108f, 0.032f, 0.012f);
            // Hàng vảy sau lưng (đồng bộ khi nhìn từ camera sau lưng!)
            AddScaleRowsOnSurface(red, 5, 5, -0.24f, 0.24f, 0.14f, 0.60f, -0.202f, -1f, 0.108f, 0.115f, 0.032f, 0.010f);
            // Vảy hai bên mạn sườn (trái & phải)
            for (int side = -1; side <= 1; side += 2)
            {
                for (int r = 0; r < 4; r++)
                {
                    float y = Mathf.Lerp(0.14f, 0.50f, r / 3f);
                    for (int c = 0; c < 3; c++)
                    {
                        float z = Mathf.Lerp(-0.11f, 0.11f, c / 2f) + ((r % 2 == 0) ? 0.02f : -0.02f);
                        Quaternion rot = Quaternion.Euler(0f, side * 90f, -side * 12f);
                        AddDiamondPlate(red, new Vector3(side * 0.342f, y, z), 0.11f, 0.12f, 0.028f, rot);
                    }
                }
            }

            // 1D. NGỌC LỬA TRÁI TIM RỒNG HÌNH THOI GIỮA NGỰC + KHUNG VÀNG 4 MŨI NHỌN (Điểm nhấn ảnh mẫu)
            Vector3 corePos = new Vector3(0f, 0.455f, 0.222f);
            // Khung vàng hình thoi lớn ôm ngọc
            AddDiamondPlate(gold, corePos - Vector3.forward * 0.008f, 0.195f, 0.275f, 0.036f, Quaternion.identity);
            // 4 mũi nhọn vàng chĩa ra 4 hướng (trên, dưới, trái, phải)
            AddConeSpike(gold, corePos + new Vector3(0f, 0.135f, 0.004f), Vector3.up, 0.075f, 0.030f, 4);
            AddConeSpike(gold, corePos + new Vector3(0f, -0.135f, 0.004f), Vector3.down, 0.075f, 0.030f, 4);
            AddConeSpike(gold, corePos + new Vector3(-0.095f, 0.01f, 0.004f), Vector3.left, 0.070f, 0.024f, 4);
            AddConeSpike(gold, corePos + new Vector3(0.095f, 0.01f, 0.004f), Vector3.right, 0.070f, 0.024f, 4);
            // Viên Ngọc Lửa phát sáng cam-vàng rực rỡ hình thoi đa giác
            AddFacetedGem(flame, corePos + Vector3.forward * 0.016f, 0.068f, 0.112f, 0.038f);

            // 1E. Hoa văn khung vàng chạm trổ chữ V trên ngực, bụng & sau lưng
            for (int side = -1; side <= 1; side += 2)
            {
                // Dải viền vàng cong từ vai xuống khung ngọc ngực
                Vector3[] chestTrim =
                {
                    new Vector3(side * 0.33f, 0.63f, 0.175f),
                    new Vector3(side * 0.24f, 0.56f, 0.212f),
                    new Vector3(side * 0.11f, 0.48f, 0.220f)
                };
                AddTubeChain(gold, chestTrim, new[] { 0.026f, 0.022f, 0.018f }, 5);

                // Dải viền vàng ôm dưới ngực chữ V
                Vector3[] underChestTrim =
                {
                    new Vector3(side * 0.34f, 0.42f, 0.165f),
                    new Vector3(side * 0.21f, 0.34f, 0.215f),
                    new Vector3(0f, 0.29f, 0.222f)
                };
                AddTubeChain(gold, underChestTrim, new[] { 0.024f, 0.022f, 0.020f }, 5);

                // 2 tầng thanh giáp bụng hình chữ V (Chevron belly ribs như ảnh mẫu)
                for (int tier = 0; tier < 2; tier++)
                {
                    float yOff = 0.22f - tier * 0.085f;
                    Vector3[] chev =
                    {
                        new Vector3(side * 0.26f, yOff + 0.055f, 0.195f),
                        new Vector3(side * 0.12f, yOff + 0.015f, 0.212f),
                        new Vector3(0f, yOff - 0.020f, 0.218f)
                    };
                    AddTubeChain(gold, chev, new[] { 0.016f, 0.017f, 0.018f }, 4);
                }

                // Viền vàng chữ V sau lưng
                Vector3[] backTrim =
                {
                    new Vector3(side * 0.32f, 0.62f, -0.178f),
                    new Vector3(side * 0.18f, 0.45f, -0.212f),
                    new Vector3(0f, 0.32f, -0.218f)
                };
                AddTubeChain(gold, backTrim, new[] { 0.024f, 0.020f, 0.020f }, 5);
            }
            // Huy hiệu rồng vàng sau lưng
            AddDiamondPlate(gold, new Vector3(0f, 0.46f, -0.215f), 0.15f, 0.21f, 0.028f, Quaternion.Euler(0f, 180f, 0f));
            AddFacetedGem(flame, new Vector3(0f, 0.46f, -0.228f), 0.045f, 0.075f, 0.024f);

            // 1F. THẮT LƯNG VÀNG KIM CHỮ V + RUBY GIỮA + 3 TÀ GIÁP HÔNG VẢY RỒNG VIỀN VÀNG
            // Đai lưng chạy vòng quanh eo
            AddBox(obs, new Vector3(0f, 0.04f, 0f), new Vector3(0.71f, 0.11f, 0.41f), Quaternion.identity);
            AddBox(gold, new Vector3(0f, 0.085f, 0f), new Vector3(0.725f, 0.028f, 0.425f), Quaternion.identity);
            AddBox(gold, new Vector3(0f, -0.005f, 0f), new Vector3(0.725f, 0.028f, 0.425f), Quaternion.identity);
            // Khóa thắt lưng sừng vàng + ruby đỏ chính giữa
            AddDiamondPlate(gold, new Vector3(0f, 0.035f, 0.222f), 0.16f, 0.14f, 0.036f, Quaternion.identity);
            AddFacetedGem(flame, new Vector3(0f, 0.035f, 0.238f), 0.042f, 0.062f, 0.026f);
            AddConeSpike(gold, new Vector3(-0.07f, 0.055f, 0.228f), new Vector3(-0.7f, 0.7f, 0.15f).normalized, 0.075f, 0.020f, 4);
            AddConeSpike(gold, new Vector3(0.07f, 0.055f, 0.228f), new Vector3(0.7f, 0.7f, 0.15f).normalized, 0.075f, 0.020f, 4);

            // Tà giáp giữa trước hình mũi nhọn vảy rồng viền vàng (rủ xuống y = -0.22)
            AddShieldPlateWithTrim(red, gold, new Vector3(0f, -0.105f, 0.215f), 0.22f, 0.24f, 0.032f, Quaternion.Euler(-8f, 0f, 0f));
            // Tà giáp sau lưng
            AddShieldPlateWithTrim(red, gold, new Vector3(0f, -0.110f, -0.215f), 0.34f, 0.25f, 0.030f, Quaternion.Euler(8f, 180f, 0f));
            // 2 tà giáp bên hông (trái & phải) ôm xuống đùi
            for (int side = -1; side <= 1; side += 2)
            {
                AddShieldPlateWithTrim(
                    red, gold,
                    new Vector3(side * 0.365f, -0.105f, 0.01f),
                    0.28f, 0.24f, 0.032f,
                    Quaternion.Euler(0f, side * 90f, -side * 12f));
            }

            _armorRedMesh = red.ToMesh("CrimsonArmor_Red");
            _armorGoldMesh = gold.ToMesh("CrimsonArmor_Gold");
            _armorObsidianMesh = obs.ToMesh("CrimsonArmor_Obsidian");
            _armorFlameMesh = flame.ToMesh("CrimsonArmor_Flame");
            _armorIvoryMesh = ivory.ToMesh("CrimsonArmor_Ivory");

            // 1G. CẦU VAI ĐẦU RỒNG 3D (Trái & Phải đối xứng)
            BuildDragonPauldronSide(-1, out _pauldronRedL, out _pauldronGoldL, out _pauldronObsidianL, out _pauldronFlameL, out _pauldronIvoryL);
            BuildDragonPauldronSide(1, out _pauldronRedR, out _pauldronGoldR, out _pauldronObsidianR, out _pauldronFlameR, out _pauldronIvoryR);

            _armorMeshesBuilt = true;
        }

        private static void BuildDragonPauldronSide(
            int side,
            out Mesh redMesh,
            out Mesh goldMesh,
            out Mesh obsMesh,
            out Mesh flameMesh,
            out Mesh ivoryMesh)
        {
            var red = MeshBucket.Create();
            var gold = MeshBucket.Create();
            var obs = MeshBucket.Create();
            var flame = MeshBucket.Create();
            var ivory = MeshBucket.Create();

            float s = side; // -1 trái, +1 phải

            // 1. Tấm giáp vai nền (ôm khớp trên cánh tay)
            AddBox(obs, new Vector3(s * 0.02f, 0.04f, 0f), new Vector3(0.28f, 0.22f, 0.30f), Quaternion.identity);

            // 2. Tấm giáp vàng chạm khắc nối cổ-vai (phía trong vai giống ảnh mẫu)
            AddBox(gold, new Vector3(-s * 0.075f, 0.135f, 0f), new Vector3(0.11f, 0.14f, 0.33f), Quaternion.Euler(0f, 0f, s * 22f));
            AddDiamondPlate(red, new Vector3(-s * 0.070f, 0.145f, 0.168f), 0.10f, 0.12f, 0.022f, Quaternion.identity);
            AddDiamondPlate(red, new Vector3(-s * 0.070f, 0.145f, -0.168f), 0.10f, 0.12f, 0.022f, Quaternion.Euler(0f, 180f, 0f));

            // 3. 3 TẦNG CẦU VAI VẢY RỒNG VIỀN VÀNG XẾP LỚP (3-Tiered Layered Shoulder Plates)
            for (int tier = 0; tier < 3; tier++)
            {
                float y = 0.02f - tier * 0.088f;
                float x = s * (0.10f + tier * 0.032f);
                float w = 0.18f + tier * 0.015f;
                float d = 0.35f - tier * 0.025f;
                Quaternion rot = Quaternion.Euler(0f, 0f, -s * (26f + tier * 7f));

                // Thân tầng giáp đỏ
                AddBox(red, new Vector3(x, y, 0f), new Vector3(w, 0.072f, d), rot);
                // Viền vàng sáng bóng ở mép dưới tầng giáp
                AddBox(gold, new Vector3(x + s * 0.025f, y - 0.032f, 0f), new Vector3(w + 0.02f, 0.024f, d + 0.022f), rot);
                // Hàng vảy nổi trên mặt ngoài tầng giáp
                for (int k = -1; k <= 1; k++)
                {
                    AddDiamondPlate(
                        red,
                        new Vector3(x + s * 0.075f, y + 0.008f, k * 0.09f),
                        0.085f, 0.075f, 0.024f,
                        Quaternion.Euler(0f, s * 90f, -s * 24f));
                }
            }

            // 4. ĐẦU RỒNG XÍCH DIỄM 3D GẦM RÚ NGỒI TRÊN ĐỈNH CẦU VAI (hướng ra ngoài + hơi chếch trước)
            Quaternion headFacing = Quaternion.Euler(-8f, s * 78f, 0f);
            Vector3 headOrigin = new Vector3(s * 0.135f, 0.185f, 0.025f);

            // Hộp sọ rồng (đỏ thẫm nổi khối)
            AddBox(red, headOrigin, new Vector3(0.185f, 0.145f, 0.21f), headFacing);
            // Gờ sống mũi & chóp sọ hắc thiết
            AddBox(obs, headOrigin + headFacing * new Vector3(0f, 0.065f, 0.03f), new Vector3(0.11f, 0.045f, 0.18f), headFacing);
            // Mõm trên vươn dài ra ngoài (rộng ở gốc, thuôn nhọn ở chóp mũi)
            Vector3 snoutPos = headOrigin + headFacing * new Vector3(0f, 0.015f, 0.165f);
            AddTaperedBoxRotated(red, snoutPos, new Vector3(0.135f, 0.075f, 0.16f), new Vector3(0.085f, 0.055f, 0.16f), headFacing);
            // Gai mũi cong lên ở đầu mõm rồng
            AddConeSpike(gold, headOrigin + headFacing * new Vector3(0f, 0.042f, 0.235f), headFacing * new Vector3(0f, 0.85f, 0.52f).normalized, 0.065f, 0.020f, 4);

            // Hàm dưới mở rộng gầm rú (góc mở 26 độ)
            Quaternion jawRot = headFacing * Quaternion.Euler(26f, 0f, 0f);
            Vector3 jawPos = headOrigin + headFacing * new Vector3(0f, -0.068f, 0.125f);
            AddTaperedBoxRotated(red, jawPos, new Vector3(0.12f, 0.045f, 0.155f), new Vector3(0.075f, 0.038f, 0.155f), jawRot);

            // Khoang miệng ánh lửa rực bên trong hàm rồng
            AddBox(flame, headOrigin + headFacing * new Vector3(0f, -0.028f, 0.135f), new Vector3(0.082f, 0.042f, 0.11f), headFacing);

            // HÀNG RĂNG NANH NHỌN (hàm trên & hàm dưới)
            for (int sideTooth = -1; sideTooth <= 1; sideTooth += 2)
            {
                for (int t = 0; t < 3; t++)
                {
                    float zt = 0.11f + t * 0.048f;
                    float xt = sideTooth * (0.052f - t * 0.008f);
                    // Răng hàm trên chĩa xuống
                    AddConeSpike(ivory, headOrigin + headFacing * new Vector3(xt, -0.018f, zt), headFacing * Vector3.down, 0.038f, 0.011f, 4);
                    // Răng hàm dưới chĩa lên
                    AddConeSpike(ivory, headOrigin + headFacing * new Vector3(xt * 0.9f, -0.072f - t * 0.016f, zt - 0.01f), jawRot * Vector3.up, 0.032f, 0.010f, 4);
                }
            }

            // ĐÔI MẮT RỒNG PHÁT SÁNG VÀNG-CAM + GỜ LÔNG MÀY DỮ TỢN
            for (int eyeSide = -1; eyeSide <= 1; eyeSide += 2)
            {
                Vector3 eyePos = headOrigin + headFacing * new Vector3(eyeSide * 0.086f, 0.038f, 0.065f);
                AddFacetedGem(flame, eyePos, 0.022f, 0.024f, 0.042f);
                // Gờ mày sừng vàng/đỏ che mắt
                AddBox(gold, eyePos + headFacing * new Vector3(eyeSide * 0.006f, 0.026f, -0.005f), new Vector3(0.025f, 0.020f, 0.085f), headFacing * Quaternion.Euler(-14f, 0f, -eyeSide * 18f));
            }

            // 2 CẶP SỪNG RỒNG CONG VUỐT NGƯỢC LÊN TRỜI & RA SAU (giống hệt ảnh mẫu!)
            for (int hornSide = -1; hornSide <= 1; hornSide += 2)
            {
                // Cặp sừng chính dài cong sắc lẹm
                Vector3 h0 = headOrigin + headFacing * new Vector3(hornSide * 0.068f, 0.068f, -0.02f);
                Vector3 h1 = headOrigin + headFacing * new Vector3(hornSide * 0.095f, 0.165f, -0.10f);
                Vector3 h2 = headOrigin + headFacing * new Vector3(hornSide * 0.115f, 0.255f, -0.20f);
                AddTubeChain(obs, new[] { h0, h1, h2 }, new[] { 0.030f, 0.020f, 0.004f }, 5);
                // Viền sống sừng vàng kim
                AddTubeChain(gold, new[] { h0 + Vector3.up * 0.01f, h1 + Vector3.up * 0.008f, h2 }, new[] { 0.014f, 0.010f, 0.003f }, 4);

                // Cặp sừng phụ ngắn bên thái dương
                Vector3 s0 = headOrigin + headFacing * new Vector3(hornSide * 0.085f, 0.015f, -0.03f);
                Vector3 s1 = headOrigin + headFacing * new Vector3(hornSide * 0.125f, 0.075f, -0.13f);
                AddTubeChain(red, new[] { s0, s1 }, new[] { 0.022f, 0.004f }, 4);
            }

            // 3 gai bờm gáy rồng chạy từ đỉnh đầu về sau cổ
            for (int m = 0; m < 3; m++)
            {
                Vector3 mp = headOrigin + headFacing * new Vector3(0f, 0.075f - m * 0.012f, -0.04f - m * 0.055f);
                AddConeSpike(gold, mp, headFacing * new Vector3(0f, 0.8f, -0.6f).normalized, 0.065f - m * 0.01f, 0.018f, 4);
            }

            redMesh = red.ToMesh($"CrimsonPauldron_Red_{(side < 0 ? "L" : "R")}");
            goldMesh = gold.ToMesh($"CrimsonPauldron_Gold_{(side < 0 ? "L" : "R")}");
            obsMesh = obs.ToMesh($"CrimsonPauldron_Obs_{(side < 0 ? "L" : "R")}");
            flameMesh = flame.ToMesh($"CrimsonPauldron_Flame_{(side < 0 ? "L" : "R")}");
            ivoryMesh = ivory.ToMesh($"CrimsonPauldron_Ivory_{(side < 0 ? "L" : "R")}");
        }

        // ==================== 2. QUẦN CHIẾN THẦN VẢY RỒNG (ĐỒNG BỘ ÁO GIÁP) ====================

        private static void EnsurePantsMeshes()
        {
            if (_pantsMeshesBuilt && _pantsRedL != null) return;
            BuildDragonPantsSide(-1, out _pantsRedL, out _pantsGoldL, out _pantsObsidianL, out _pantsFlameL);
            BuildDragonPantsSide(1, out _pantsRedR, out _pantsGoldR, out _pantsObsidianR, out _pantsFlameR);
            _pantsMeshesBuilt = true;
        }

        private static void BuildDragonPantsSide(int side, out Mesh redMesh, out Mesh goldMesh, out Mesh obsMesh, out Mesh flameMesh)
        {
            var red = MeshBucket.Create();
            var gold = MeshBucket.Create();
            var obs = MeshBucket.Create();
            var flame = MeshBucket.Create();

            float s = side;

            // Tấm giáp đùi vảy rồng bọc quanh đùi (y = -0.05 đến -0.37)
            AddBox(obs, new Vector3(0f, -0.21f, 0f), new Vector3(0.285f, 0.34f, 0.305f), Quaternion.identity);

            // Vảy rồng nổi mặt trước đùi (3 hàng x 3 cột)
            AddScaleRowsOnSurface(red, 3, 3, -0.085f, 0.085f, -0.33f, -0.10f, 0.158f, 1f, 0.082f, 0.090f, 0.026f, 0.008f);
            // Vảy rồng nổi mặt sau đùi
            AddScaleRowsOnSurface(red, 3, 3, -0.085f, 0.085f, -0.33f, -0.10f, -0.158f, -1f, 0.082f, 0.090f, 0.024f, 0.006f);
            // Vảy rồng mặt ngoài đùi
            for (int r = 0; r < 3; r++)
            {
                float y = Mathf.Lerp(-0.32f, -0.10f, r / 2f);
                for (int c = 0; c < 2; c++)
                {
                    float z = (c == 0 ? -0.055f : 0.055f);
                    AddDiamondPlate(red, new Vector3(s * 0.152f, y, z), 0.095f, 0.105f, 0.026f, Quaternion.Euler(0f, s * 90f, 0f));
                }
            }

            // Viền vàng kim ôm bắp đùi trên & dưới
            AddBox(gold, new Vector3(0f, -0.06f, 0f), new Vector3(0.305f, 0.028f, 0.322f), Quaternion.identity);
            AddBox(gold, new Vector3(0f, -0.355f, 0f), new Vector3(0.300f, 0.026f, 0.318f), Quaternion.identity);
            // Nẹp vàng chạy dọc mặt ngoài đùi
            AddBox(gold, new Vector3(s * 0.154f, -0.21f, 0f), new Vector3(0.024f, 0.31f, 0.048f), Quaternion.identity);

            // GIÁP ĐẦU GỐI MŨI GIÁO VIỀN VÀNG + NGỌC LỬA (y = -0.40, z = +0.168)
            Vector3 kneePos = new Vector3(0f, -0.40f, 0.166f);
            AddDiamondPlate(gold, kneePos, 0.175f, 0.195f, 0.036f, Quaternion.Euler(-6f, 0f, 0f));
            AddDiamondPlate(red, kneePos + Vector3.forward * 0.012f, 0.130f, 0.148f, 0.030f, Quaternion.Euler(-6f, 0f, 0f));
            AddFacetedGem(flame, kneePos + Vector3.forward * 0.026f, 0.032f, 0.048f, 0.022f);
            // Gai nhỏ hai bên khớp gối
            AddConeSpike(gold, new Vector3(s * 0.155f, -0.40f, 0.04f), new Vector3(s * 0.85f, 0.35f, 0.25f).normalized, 0.065f, 0.020f, 4);

            redMesh = red.ToMesh($"CrimsonPants_Red_{(side < 0 ? "L" : "R")}");
            goldMesh = gold.ToMesh($"CrimsonPants_Gold_{(side < 0 ? "L" : "R")}");
            obsMesh = obs.ToMesh($"CrimsonPants_Obs_{(side < 0 ? "L" : "R")}");
            flameMesh = flame.ToMesh($"CrimsonPants_Flame_{(side < 0 ? "L" : "R")}");
        }

        // ==================== 3. GIÀY CHIẾN THẦN RỒNG LỬA ====================

        private static void EnsureBootsMeshes()
        {
            if (_bootsMeshesBuilt && _bootsRedL != null) return;
            BuildDragonBootsSide(-1, out _bootsRedL, out _bootsGoldL, out _bootsObsidianL, out _bootsFlameL);
            BuildDragonBootsSide(1, out _bootsRedR, out _bootsGoldR, out _bootsObsidianR, out _bootsFlameR);
            _bootsMeshesBuilt = true;
        }

        private static void BuildDragonBootsSide(int side, out Mesh redMesh, out Mesh goldMesh, out Mesh obsMesh, out Mesh flameMesh)
        {
            var red = MeshBucket.Create();
            var gold = MeshBucket.Create();
            var obs = MeshBucket.Create();
            var flame = MeshBucket.Create();

            float s = side;

            // Cổ giày cao bọc ống chân (y = -0.49 đến -0.64)
            AddTaperedBox(red, new Vector3(0f, -0.57f, 0.01f), new Vector3(0.285f, 0.16f, 0.305f), new Vector3(0.315f, 0.16f, 0.330f));
            // Viền cổ giày vàng kim sáng rực + mũi chữ V phía trước
            AddBox(gold, new Vector3(0f, -0.495f, 0.01f), new Vector3(0.328f, 0.034f, 0.345f), Quaternion.identity);
            AddDiamondPlate(gold, new Vector3(0f, -0.505f, 0.178f), 0.14f, 0.11f, 0.028f, Quaternion.identity);
            AddFacetedGem(flame, new Vector3(0f, -0.510f, 0.192f), 0.024f, 0.036f, 0.016f);

            // Thân giày chiến thần & Đế hắc thiết (y = -0.65 đến -0.80)
            AddBox(red, new Vector3(0f, -0.715f, 0.035f), new Vector3(0.30f, 0.145f, 0.37f), Quaternion.identity);
            AddBox(obs, new Vector3(0f, -0.790f, 0.040f), new Vector3(0.315f, 0.048f, 0.395f), Quaternion.identity);
            // Tấm giáp mu bàn chân hắc thiết viền vàng
            AddBox(obs, new Vector3(0f, -0.665f, 0.165f), new Vector3(0.22f, 0.08f, 0.14f), Quaternion.Euler(26f, 0f, 0f));
            AddBox(gold, new Vector3(0f, -0.635f, 0.175f), new Vector3(0.24f, 0.025f, 0.12f), Quaternion.Euler(26f, 0f, 0f));

            // 3 Móng vuốt rồng lửa ở mũi giày hướng về trước
            for (int c = -1; c <= 1; c++)
            {
                float x = c * 0.088f;
                float len = (c == 0) ? 0.115f : 0.088f;
                Vector3 clawBase = new Vector3(x, -0.765f, 0.215f);
                AddConeSpike(obs, clawBase, new Vector3(c * 0.12f, -0.05f, 1f).normalized, len * 0.55f, 0.026f, 4);
                AddConeSpike(flame, clawBase + new Vector3(c * 0.008f, -0.004f, len * 0.45f), new Vector3(c * 0.14f, 0.08f, 1f).normalized, len * 0.65f, 0.020f, 4);
            }

            // Cựa rồng vàng phía sau gót chân & cánh nhỏ bên mắt cá
            AddConeSpike(gold, new Vector3(0f, -0.74f, -0.155f), new Vector3(0f, 0.18f, -1f).normalized, 0.095f, 0.024f, 4);
            AddConeSpike(gold, new Vector3(s * 0.155f, -0.56f, -0.04f), new Vector3(s * 0.65f, 0.55f, -0.52f).normalized, 0.105f, 0.022f, 4);

            redMesh = red.ToMesh($"CrimsonBoots_Red_{(side < 0 ? "L" : "R")}");
            goldMesh = gold.ToMesh($"CrimsonBoots_Gold_{(side < 0 ? "L" : "R")}");
            obsMesh = obs.ToMesh($"CrimsonBoots_Obs_{(side < 0 ? "L" : "R")}");
            flameMesh = flame.ToMesh($"CrimsonBoots_Flame_{(side < 0 ? "L" : "R")}");
        }

        // ==================== 4. HUYẾT LONG QUYỀN GIÁP (GĂNG TAY ĐỎ GIỐNG HỆT ẢNH MẪU) ====================

        private static void EnsureGauntletMeshes()
        {
            if (_gauntletMeshesBuilt && _gauntletObsidianL != null) return;
            BuildDragonGauntletSide(-1, out _gauntletObsidianL, out _gauntletRedL, out _gauntletGoldL, out _gauntletFlameL, out _gauntletRubyL);
            BuildDragonGauntletSide(1, out _gauntletObsidianR, out _gauntletRedR, out _gauntletGoldR, out _gauntletFlameR, out _gauntletRubyR);
            _gauntletMeshesBuilt = true;
        }

        private static void BuildDragonGauntletSide(
            int side,
            out Mesh obsMesh,
            out Mesh redMesh,
            out Mesh goldMesh,
            out Mesh flameMesh,
            out Mesh rubyMesh)
        {
            var obs = MeshBucket.Create();
            var red = MeshBucket.Create();
            var gold = MeshBucket.Create();
            var flame = MeshBucket.Create();
            var ruby = MeshBucket.Create();

            float s = side; // -1 tay trái, +1 tay phải

            // Hệ tọa độ trên ArmPivot:
            // Khuỷu tay ở y ~ -0.22, Cổ tay ở y ~ -0.46, Nắm đấm ở y ~ -0.58, Móng vuốt ở y ~ -0.76
            // Mặt mu tay (back of hand & outer forearm) hướng ra ngoài theo trục X = side (+1 phải, -1 trái) và hơi nghiêng về trước (+Z).

            // 4A. GIẤP CẲNG TAY HẮC THIẾT (OBSIDIAN BRACER) bọc từ y = -0.18 đến y = -0.48
            // Lõi vảy rồng đỏ nóng chảy bên trong (lộ ra ở 2 khe hông cẳng tay giống ảnh mẫu!)
            AddTaperedBox(red, new Vector3(0f, -0.34f, 0f), new Vector3(0.275f, 0.28f, 0.275f), new Vector3(0.310f, 0.28f, 0.310f));
            // Vảy rồng nổi hai bên cạnh trước & sau cẳng tay
            for (int r = 0; r < 3; r++)
            {
                float y = -0.24f - r * 0.085f;
                AddDiamondPlate(red, new Vector3(0f, y, 0.148f), 0.105f, 0.090f, 0.024f, Quaternion.identity);
                AddDiamondPlate(red, new Vector3(0f, y, -0.148f), 0.105f, 0.090f, 0.024f, Quaternion.Euler(0f, 180f, 0f));
            }

            // Vành giáp Hắc Thiết dày ôm cổ tay & đầu trên khuỷu tay (vát nhọn chữ V hướng lên khuỷu)
            AddBox(obs, new Vector3(0f, -0.455f, 0f), new Vector3(0.320f, 0.068f, 0.315f), Quaternion.identity);
            AddBox(obs, new Vector3(s * 0.03f, -0.205f, 0f), new Vector3(0.325f, 0.072f, 0.325f), Quaternion.Euler(0f, 0f, -s * 12f));
            // Tấm khiên Hắc Thiết mặt ngoài cẳng tay (nền đặt Đầu Rồng)
            AddBox(obs, new Vector3(s * 0.145f, -0.335f, 0f), new Vector3(0.065f, 0.295f, 0.255f), Quaternion.identity);
            // Mũi khiên Hắc Thiết vút nhọn lên phía khuỷu tay (giống đỉnh găng bên phải trong ảnh!)
            AddConeSpike(obs, new Vector3(s * 0.155f, -0.195f, 0f), new Vector3(s * 0.15f, 1f, 0f).normalized, 0.115f, 0.095f, 4);
            // Tấm ốp Hắc Thiết mặt trong cẳng tay
            AddBox(obs, new Vector3(-s * 0.135f, -0.34f, 0f), new Vector3(0.048f, 0.24f, 0.22f), Quaternion.identity);

            // 4B. ĐẦU RỒNG HẮC THIẾT KHẮC NỔI TRÊN CẲNG TAY (tâm x = side * 0.185, y = -0.32, mõm hướng xuống cổ tay -Y!)
            Quaternion drRot = Quaternion.LookRotation(new Vector3(s, 0f, 0.14f).normalized, Vector3.up);
            Vector3 drOrigin = new Vector3(s * 0.178f, -0.325f, 0.015f);

            // Mảng lửa dung nham cam-vàng rực cháy làm nền cho hàm rồng bên dưới
            AddDiamondPlate(flame, drOrigin + drRot * new Vector3(0f, -0.055f, 0.008f), 0.145f, 0.125f, 0.026f, drRot);

            // Sọ Đầu Rồng Hắc Thiết (nhiều góc vát sắc cạnh hướng xuống cổ tay)
            AddBox(obs, drOrigin + drRot * new Vector3(0f, 0.025f, 0.022f), new Vector3(0.138f, 0.095f, 0.055f), drRot);
            // Mõm rồng thuôn nhọn hướng xuống (-Y)
            AddTaperedBoxRotated(obs, drOrigin + drRot * new Vector3(0f, -0.045f, 0.028f), new Vector3(0.065f, 0.088f, 0.046f), new Vector3(0.120f, 0.088f, 0.052f), drRot);
            // Gờ sống mũi rồng nổi lên
            AddBox(obs, drOrigin + drRot * new Vector3(0f, -0.020f, 0.048f), new Vector3(0.036f, 0.110f, 0.026f), drRot);

            // Viên Đá RUBY ĐỎ hình thoi khảm nổi ngay giữa trán đầu rồng (đúng ảnh mẫu!)
            AddFacetedGem(ruby, drOrigin + drRot * new Vector3(0f, 0.062f, 0.054f), 0.024f, 0.036f, 0.020f);

            // Đôi mắt rồng phát sáng cam-đỏ sắc lẹm hai bên sống mũi
            for (int e = -1; e <= 1; e += 2)
            {
                AddFacetedGem(flame, drOrigin + drRot * new Vector3(e * 0.042f, 0.016f, 0.048f), 0.022f, 0.014f, 0.018f);
                // Gờ mày Hắc Thiết xếch lên dữ tợn
                AddBox(obs, drOrigin + drRot * new Vector3(e * 0.046f, 0.034f, 0.044f), new Vector3(0.052f, 0.018f, 0.024f), drRot * Quaternion.Euler(0f, 0f, e * 24f));
            }

            // CẶP SỪNG VÀNG-CAM RỰC LỬA CONG HƯỚNG LÊN KHUỶU TAY (đặc trưng nhất của đôi găng trong ảnh!)
            for (int h = -1; h <= 1; h += 2)
            {
                // Sừng chính cong chữ U hướng lên
                Vector3 p0 = drOrigin + drRot * new Vector3(h * 0.052f, 0.058f, 0.024f);
                Vector3 p1 = drOrigin + drRot * new Vector3(h * 0.095f, 0.125f, 0.036f);
                Vector3 p2 = drOrigin + drRot * new Vector3(h * 0.078f, 0.205f, 0.022f);
                AddTubeChain(gold, new[] { p0, p1, p2 }, new[] { 0.026f, 0.020f, 0.005f }, 5);
                // Mũi lửa ở chóp sừng
                AddConeSpike(flame, p1, (p2 - p1).normalized, 0.090f, 0.016f, 4);
            }
            // Mũi sừng giữa đỉnh đầu rồng
            AddConeSpike(gold, drOrigin + drRot * new Vector3(0f, 0.088f, 0.030f), drRot * new Vector3(0f, 0.92f, 0.38f).normalized, 0.095f, 0.024f, 4);

            // 4C. MU BÀN TAY VẢY RỒNG ĐỎ RỰC + VIỀN CHỮ V HẮC THIẾT (y = -0.47 đến -0.64)
            // Khối bàn tay nền Hắc Thiết to khỏe uy lực
            AddBox(obs, new Vector3(s * 0.02f, -0.56f, 0.02f), new Vector3(0.35f, 0.20f, 0.34f), Quaternion.identity);

            // 3 hàng VẢY RỒNG ĐỎ PHÁT SÁNG xếp lớp kín mu bàn tay (mặt ngoài X = side * 0.19)
            for (int row = 0; row < 3; row++)
            {
                float y = -0.49f - row * 0.048f;
                int cols = (row == 1) ? 3 : 2;
                for (int c = 0; c < cols; c++)
                {
                    float z = (cols == 3) ? (c - 1) * 0.092f : (c == 0 ? -0.056f : 0.056f);
                    AddDiamondPlate(red, new Vector3(s * 0.192f, y, z + 0.015f), 0.088f, 0.086f, 0.032f, Quaternion.Euler(0f, s * 90f, 0f));
                }
            }
            // Vành giáp Hắc Thiết dày ôm khớp nắm đấm (ngăn giữa mu bàn tay và các ngón tay)
            AddBox(obs, new Vector3(s * 0.180f, -0.645f, 0.02f), new Vector3(0.068f, 0.065f, 0.355f), Quaternion.identity);

            // 4D. 4 TINH THỂ NGỌC LỬA CAM-VÀNG NẠM NỔI TRÊN KHỚP NẮM ĐẤM (Fiery Knuckle Gems chuẩn ảnh mẫu!)
            for (int k = 0; k < 4; k++)
            {
                float kz = Mathf.Lerp(-0.120f, 0.150f, k / 3f);
                Vector3 kPos = new Vector3(s * 0.215f, -0.645f, kz);
                // Khung đen bọc tinh thể
                AddDiamondPlate(obs, kPos - new Vector3(s * 0.014f, 0f, 0f), 0.078f, 0.102f, 0.032f, Quaternion.Euler(0f, s * 90f, 0f));
                // Tinh thể lửa vàng-cam nhô ra sắc cạnh rực sáng
                AddFacetedGem(flame, kPos + new Vector3(s * 0.018f, 0f, 0f), 0.030f, 0.048f, 0.034f);
            }

            // 4E. 4 NGÓN TAY GIÁP HẮC THIẾT + 4 MÓNG VUỐT RỒNG LỬA TO KHỎE, DÀI & CONG LƯỠI LIỀM SẮC LẸM!
            for (int f = 0; f < 4; f++)
            {
                float fz = Mathf.Lerp(-0.125f, 0.155f, f / 3f);
                float fingerLenScale = (f == 1 || f == 2) ? 1.12f : 0.96f;
                // Xòe rõ ra ngoài (+s) và vươn về phía trước (+Z) để thấy cực rõ 4 lưỡi vuốt từ mọi góc camera!
                Vector3 f0 = new Vector3(s * 0.165f, -0.665f, fz);
                Vector3 f1 = new Vector3(s * 0.155f, -0.745f * fingerLenScale, fz + 0.026f);
                Vector3 f2 = new Vector3(s * 0.115f, -0.820f * fingerLenScale, fz + 0.052f);
                Vector3 clawMid = new Vector3(s * 0.055f, -0.905f * fingerLenScale, fz + 0.072f);
                Vector3 clawTip = new Vector3(-s * 0.020f, -0.975f * fingerLenScale, fz + 0.088f);

                // Đốt ngón tay giáp Hắc Thiết dày khỏe
                AddTubeChain(obs, new[] { f0, f1, f2 }, new[] { 0.046f, 0.040f, 0.034f }, 5);
                // Vảy đỏ dung nham rực sáng dọc đốt ngón tay
                AddDiamondPlate(red, (f0 + f1) * 0.5f + new Vector3(s * 0.034f, 0f, 0.006f), 0.048f, 0.068f, 0.026f, Quaternion.Euler(0f, s * 90f, 0f));
                // Thân móng vuốt đỏ dung nham + mũi vuốt lửa cam-vàng cong sắc lẹm!
                AddTubeChain(red, new[] { f2, clawMid }, new[] { 0.036f, 0.026f }, 5);
                AddTubeChain(flame, new[] { f2 + new Vector3(s * 0.008f, -0.01f, 0.006f), clawMid, clawTip }, new[] { 0.030f, 0.022f, 0.004f }, 5);
            }

            // 4F. NGÓN CÁI GIÁP HẮC THIẾT + MÓNG VUỐT LỬA TO KHỎE PHÍA TRƯỚC
            Vector3 t0 = new Vector3(-s * 0.02f, -0.575f, 0.165f);
            Vector3 t1 = new Vector3(-s * 0.05f, -0.665f, 0.235f);
            Vector3 tMid = new Vector3(s * 0.005f, -0.745f, 0.275f);
            Vector3 tTip = new Vector3(s * 0.045f, -0.825f, 0.285f);
            AddTubeChain(obs, new[] { t0, t1 }, new[] { 0.052f, 0.040f }, 5);
            AddConeSpike(gold, t0 + new Vector3(s * 0.015f, 0.018f, 0.038f), new Vector3(0f, 0.35f, 0.94f).normalized, 0.068f, 0.022f, 4);
            AddTubeChain(red, new[] { t1, tMid }, new[] { 0.038f, 0.026f }, 5);
            AddTubeChain(flame, new[] { t1, tMid, tTip }, new[] { 0.032f, 0.022f, 0.004f }, 5);

            obsMesh = obs.ToMesh($"CrimsonGauntlet_Obs_{(side < 0 ? "L" : "R")}");
            redMesh = red.ToMesh($"CrimsonGauntlet_Red_{(side < 0 ? "L" : "R")}");
            goldMesh = gold.ToMesh($"CrimsonGauntlet_Gold_{(side < 0 ? "L" : "R")}");
            flameMesh = flame.ToMesh($"CrimsonGauntlet_Flame_{(side < 0 ? "L" : "R")}");
            rubyMesh = ruby.ToMesh($"CrimsonGauntlet_Ruby_{(side < 0 ? "L" : "R")}");
        }

        // ==================== GEOMETRY HELPERS ====================

        private static Transform CreateChildRoot(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static void CreateMeshChild(string name, Transform parent, Mesh mesh, Material mat)
        {
            if (mesh == null || mesh.vertexCount == 0 || mat == null) return;
            var go = new GameObject(name);
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            bool isMicroDetail = name.Contains("Gold") || name.Contains("Flame") || name.Contains("Ruby") || name.Contains("Teeth") || name.Contains("Accents");
            mr.shadowCastingMode = isMicroDetail ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = !isMicroDetail;
        }

        private static void AddScaleRowsOnSurface(
            MeshBucket b,
            int rows,
            int cols,
            float minX,
            float maxX,
            float minY,
            float maxY,
            float zSurface,
            float zDir,
            float scaleW,
            float scaleH,
            float scaleDepth,
            float curveZ)
        {
            Quaternion baseRot = zDir >= 0f ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
            for (int r = 0; r < rows; r++)
            {
                float ry = rows > 1 ? r / (float)(rows - 1) : 0.5f;
                float y = Mathf.Lerp(minY, maxY, ry);
                int rowCols = (r % 2 == 1 && cols > 2) ? cols - 1 : cols;
                float inset = (rowCols < cols) ? (maxX - minX) / (cols * 2f) : 0f;

                for (int c = 0; c < rowCols; c++)
                {
                    float rx = rowCols > 1 ? c / (float)(rowCols - 1) : 0.5f;
                    float x = Mathf.Lerp(minX + inset, maxX - inset, rx);
                    float distCenter = Mathf.Abs(rx - 0.5f) * 2f;
                    float z = zSurface + zDir * ((1f - distCenter * distCenter) * curveZ);
                    Quaternion tilt = baseRot * Quaternion.Euler(8f, 0f, 0f);
                    AddDiamondPlate(b, new Vector3(x, y, z), scaleW, scaleH, scaleDepth, tilt);
                }
            }
        }

        private static void AddShieldPlateWithTrim(
            MeshBucket redBucket,
            MeshBucket goldBucket,
            Vector3 center,
            float width,
            float height,
            float thickness,
            Quaternion rot)
        {
            // Khung viền vàng hình khiên mũi nhọn dưới
            AddShieldShape(goldBucket, center, width, height, thickness, rot);
            // Ruột vảy rồng đỏ nổi lên mặt trước khiên
            AddShieldShape(redBucket, center + rot * new Vector3(0f, 0.008f, thickness * 0.25f), width * 0.80f, height * 0.80f, thickness * 0.85f, rot);
            // 3 vảy nhỏ nổi 3D trên mặt khiên
            AddDiamondPlate(redBucket, center + rot * new Vector3(0f, 0.02f, thickness * 0.52f), width * 0.34f, height * 0.34f, thickness * 0.45f, rot);
        }

        private static void AddShieldShape(MeshBucket b, Vector3 center, float w, float h, float d, Quaternion rot)
        {
            float hw = w * 0.5f;
            float hh = h * 0.5f;
            float hd = d * 0.5f;

            // 5 đỉnh mặt trước (ngũ giác khiên chiến binh: đỉnh trên phẳng, 2 vai, mũi nhọn đáy)
            Vector3[] front =
            {
                new Vector3(-hw, hh, hd),
                new Vector3(hw, hh, hd),
                new Vector3(hw * 0.82f, -hh * 0.18f, hd),
                new Vector3(0f, -hh, hd * 0.85f),
                new Vector3(-hw * 0.82f, -hh * 0.18f, hd)
            };
            Vector3[] back =
            {
                new Vector3(-hw, hh, -hd),
                new Vector3(hw, hh, -hd),
                new Vector3(hw * 0.82f, -hh * 0.18f, -hd),
                new Vector3(0f, -hh, -hd * 0.85f),
                new Vector3(-hw * 0.82f, -hh * 0.18f, -hd)
            };

            int fStart = b.Verts.Count;
            for (int i = 0; i < 5; i++) b.Verts.Add(center + rot * front[i]);
            int bStart = b.Verts.Count;
            for (int i = 0; i < 5; i++) b.Verts.Add(center + rot * back[i]);

            // Mặt trước (pháp tuyến hướng +Z)
            b.Tris.Add(fStart + 0); b.Tris.Add(fStart + 2); b.Tris.Add(fStart + 1);
            b.Tris.Add(fStart + 0); b.Tris.Add(fStart + 3); b.Tris.Add(fStart + 2);
            b.Tris.Add(fStart + 0); b.Tris.Add(fStart + 4); b.Tris.Add(fStart + 3);

            // Mặt sau (pháp tuyến hướng -Z)
            b.Tris.Add(bStart + 0); b.Tris.Add(bStart + 1); b.Tris.Add(bStart + 2);
            b.Tris.Add(bStart + 0); b.Tris.Add(bStart + 2); b.Tris.Add(bStart + 3);
            b.Tris.Add(bStart + 0); b.Tris.Add(bStart + 3); b.Tris.Add(bStart + 4);

            // 5 mặt viền xung quanh (pháp tuyến hướng ra ngoài)
            for (int i = 0; i < 5; i++)
            {
                int next = (i + 1) % 5;
                AddQuad(b,
                    center + rot * front[i],
                    center + rot * front[next],
                    center + rot * back[next],
                    center + rot * back[i]);
            }
        }

        private static void AddDiamondPlate(MeshBucket b, Vector3 center, float w, float h, float d, Quaternion rot)
        {
            // Khối vảy rồng hình thoi nổi 3D (có chóp nhô ra ở mặt trước +Z để bắt sáng kim loại cực đẹp!)
            float hw = w * 0.5f;
            float hh = h * 0.5f;
            float hd = d * 0.5f;

            Vector3 top = center + rot * new Vector3(0f, hh, -hd * 0.25f);
            Vector3 right = center + rot * new Vector3(hw, 0f, -hd * 0.25f);
            Vector3 bottom = center + rot * new Vector3(0f, -hh, -hd * 0.25f);
            Vector3 left = center + rot * new Vector3(-hw, 0f, -hd * 0.25f);
            Vector3 apexF = center + rot * new Vector3(0f, 0f, hd);
            Vector3 apexB = center + rot * new Vector3(0f, 0f, -hd);

            // 4 mặt trước nổi khối (pháp tuyến hướng ra ngoài +Z)
            AddTri(b, apexF, right, top);
            AddTri(b, apexF, bottom, right);
            AddTri(b, apexF, left, bottom);
            AddTri(b, apexF, top, left);

            // 4 mặt sau khép kín (pháp tuyến hướng ra ngoài -Z)
            AddTri(b, apexB, top, right);
            AddTri(b, apexB, right, bottom);
            AddTri(b, apexB, bottom, left);
            AddTri(b, apexB, left, top);
        }

        private static void AddFacetedGem(MeshBucket b, Vector3 center, float rx, float ry, float rz)
        {
            Vector3 top = center + new Vector3(0f, ry, 0f);
            Vector3 bot = center + new Vector3(0f, -ry, 0f);
            Vector3 r = center + new Vector3(rx, 0f, 0f);
            Vector3 l = center + new Vector3(-rx, 0f, 0f);
            Vector3 f = center + new Vector3(0f, 0f, rz);
            Vector3 bk = center + new Vector3(0f, 0f, -rz);

            // Nửa trên (pháp tuyến hướng ra ngoài)
            AddTri(b, top, f, r);
            AddTri(b, top, r, bk);
            AddTri(b, top, bk, l);
            AddTri(b, top, l, f);

            // Nửa dưới
            AddTri(b, bot, r, f);
            AddTri(b, bot, bk, r);
            AddTri(b, bot, l, bk);
            AddTri(b, bot, f, l);
        }

        private static void AddBox(MeshBucket b, Vector3 center, Vector3 size, Quaternion rot)
        {
            AddTaperedBoxRotated(b, center, size, size, rot);
        }

        private static void AddTaperedBox(MeshBucket b, Vector3 center, Vector3 bottomSize, Vector3 topSize)
        {
            AddTaperedBoxRotated(b, center, bottomSize, topSize, Quaternion.identity);
        }

        private static void AddTaperedBoxRotated(MeshBucket b, Vector3 center, Vector3 bottomSize, Vector3 topSize, Quaternion rot)
        {
            float bx = bottomSize.x * 0.5f, bz = bottomSize.z * 0.5f;
            float tx = topSize.x * 0.5f, tz = topSize.z * 0.5f;
            float hy = bottomSize.y * 0.5f;

            Vector3 b0 = center + rot * new Vector3(-bx, -hy, -bz);
            Vector3 b1 = center + rot * new Vector3(bx, -hy, -bz);
            Vector3 b2 = center + rot * new Vector3(bx, -hy, bz);
            Vector3 b3 = center + rot * new Vector3(-bx, -hy, bz);

            Vector3 t0 = center + rot * new Vector3(-tx, hy, -tz);
            Vector3 t1 = center + rot * new Vector3(tx, hy, -tz);
            Vector3 t2 = center + rot * new Vector3(tx, hy, tz);
            Vector3 t3 = center + rot * new Vector3(-tx, hy, tz);

            // Mặt trên (+Y)
            AddQuad(b, t0, t3, t2, t1);
            // Mặt dưới (-Y)
            AddQuad(b, b0, b1, b2, b3);
            // Mặt trước (+Z)
            AddQuad(b, b3, b2, t2, t3);
            // Mặt sau (-Z)
            AddQuad(b, b1, b0, t0, t1);
            // Mặt phải (+X)
            AddQuad(b, b2, b1, t1, t2);
            // Mặt trái (-X)
            AddQuad(b, b0, b3, t3, t0);
        }

        private static void AddConeSpike(MeshBucket b, Vector3 baseCenter, Vector3 dir, float length, float baseRadius, int sides)
        {
            Vector3 fwd = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.up;
            Vector3 refUp = Mathf.Abs(Vector3.Dot(fwd, Vector3.up)) > 0.9f ? Vector3.forward : Vector3.up;
            Vector3 right = Vector3.Cross(refUp, fwd).normalized;
            Vector3 up = Vector3.Cross(fwd, right).normalized;

            Vector3 tip = baseCenter + fwd * length;
            Vector3[] ring = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float ang = (i / (float)sides) * Mathf.PI * 2f;
                ring[i] = baseCenter + (right * Mathf.Cos(ang) + up * Mathf.Sin(ang)) * baseRadius;
            }

            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                AddTri(b, tip, ring[i], ring[next]);
                AddTri(b, baseCenter, ring[next], ring[i]);
            }
        }

        private static void AddTubeChain(MeshBucket b, Vector3[] pts, float[] radii, int sides)
        {
            if (pts == null || pts.Length < 2) return;
            int ringStart = b.Verts.Count;

            for (int i = 0; i < pts.Length; i++)
            {
                Vector3 fwd;
                if (i == 0) fwd = (pts[1] - pts[0]).normalized;
                else if (i == pts.Length - 1) fwd = (pts[i] - pts[i - 1]).normalized;
                else fwd = (pts[i + 1] - pts[i - 1]).normalized;
                if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.up;

                Vector3 refUp = Mathf.Abs(Vector3.Dot(fwd, Vector3.up)) > 0.9f ? Vector3.forward : Vector3.up;
                Vector3 right = Vector3.Cross(refUp, fwd).normalized;
                Vector3 up = Vector3.Cross(fwd, right).normalized;
                float r = radii[Mathf.Min(i, radii.Length - 1)];

                for (int s = 0; s < sides; s++)
                {
                    float ang = (s / (float)sides) * Mathf.PI * 2f;
                    b.Verts.Add(pts[i] + (right * Mathf.Cos(ang) + up * Mathf.Sin(ang)) * r);
                }
            }

            for (int i = 0; i < pts.Length - 1; i++)
            {
                int r0 = ringStart + i * sides;
                int r1 = ringStart + (i + 1) * sides;
                for (int s = 0; s < sides; s++)
                {
                    int sn = (s + 1) % sides;
                    b.Tris.Add(r0 + s); b.Tris.Add(r1 + sn); b.Tris.Add(r1 + s);
                    b.Tris.Add(r0 + s); b.Tris.Add(r0 + sn); b.Tris.Add(r1 + sn);
                }
            }

            // Nắp đầu & đuôi
            int startCap = b.Verts.Count;
            b.Verts.Add(pts[0]);
            for (int s = 0; s < sides; s++)
            {
                int sn = (s + 1) % sides;
                b.Tris.Add(startCap); b.Tris.Add(ringStart + sn); b.Tris.Add(ringStart + s);
            }

            int endCap = b.Verts.Count;
            int lastRing = ringStart + (pts.Length - 1) * sides;
            b.Verts.Add(pts[pts.Length - 1]);
            for (int s = 0; s < sides; s++)
            {
                int sn = (s + 1) % sides;
                b.Tris.Add(endCap); b.Tris.Add(lastRing + s); b.Tris.Add(lastRing + sn);
            }
        }

        private static void AddTri(MeshBucket b, Vector3 a, Vector3 c0, Vector3 c1)
        {
            int idx = b.Verts.Count;
            b.Verts.Add(a);
            b.Verts.Add(c0);
            b.Verts.Add(c1);
            b.Tris.Add(idx);
            b.Tris.Add(idx + 1);
            b.Tris.Add(idx + 2);
        }

        private static void AddQuad(MeshBucket b, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3)
        {
            int idx = b.Verts.Count;
            b.Verts.Add(v0);
            b.Verts.Add(v1);
            b.Verts.Add(v2);
            b.Verts.Add(v3);
            b.Tris.Add(idx + 0); b.Tris.Add(idx + 1); b.Tris.Add(idx + 2);
            b.Tris.Add(idx + 0); b.Tris.Add(idx + 2); b.Tris.Add(idx + 3);
        }
    }
}
