using System.Collections.Generic;
using UnityEngine;

namespace Shaderwing
{
    public enum VoxelOutfitTheme
    {
        JadeWind = 0,          // 🟢 Thanh Ngọc Phong Vệ (Vải lanh ngà + vạt rêu + 5 ống trúc 1 bên vai + đai thừng bện)
        GlacierAstral = 1,     // 🔵 Băng Tinh Kiếm Sĩ (Áo dạ xám-xanh + cầu vai thép rèn cong 2 tầng + ngọc băng 8 mặt)
        StarlightPhantom = 2,  // 🟣 Tinh Vân U Ảnh (Áo choàng cổ cao cong + cầu vai đồng cổ + sao thêu + giáp ống chân thép)
        SolarPhoenix = 3,      // 🟠 Thái Dương Phượng Hoàng (Chiến bào vàng đất-đồng cổ + cầu vai lông vũ rèn 2 tầng + áo trong đỏ gạch)
        SakuraShogun = 4       // 🔴 Anh Đào Tu La Tướng (Giáp Samurai 4 tầng sắt đen + chỉ đỏ mảnh + mũ Kabuto vòm cong & trăng lưỡi liềm)
    }

    /// <summary>
    /// Bộ dựng Procedural 3D Mesh điêu khắc đa giác cao cấp cho 5 bộ trang phục phong cách Raw / Chân thực:
    /// - Thân giáp ngực nở – eo thon, cổ áo cong đa giác 10-12 đốt, ống viền/dây thừng cong 3D (TubeChain), ngọc 8 mặt vát cạnh (FacetedGem).
    /// - 100% mặt tam giác chuẩn chiều kim đồng hồ Unity (Normal hướng ra ngoài, nhận sáng & đổ bóng PBR thật).
    /// - Đế ủng chạm khít mặt đất y = -0.80f (với LegPivot ở 0.80f -> world y = 0.00f).
    /// </summary>
    public static class VoxelHeroOutfitMeshBuilder
    {
        private struct MeshBucket
        {
            public List<Vector3> Verts;
            public List<int> Tris;

            public static MeshBucket Create() => new MeshBucket
            {
                Verts = new List<Vector3>(512),
                Tris = new List<int>(1024)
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
        private static void ResetStaticOutfitMeshes()
        {
            _armorCache.Clear();
            _sleeveLCache.Clear();
            _sleeveRCache.Clear();
            _shogunHelmetBase = null;
            _shogunHelmetRed = null;
            _shogunHelmetGold = null;
            _pantsBuilt = false;
            _bootsBuilt = false;
        }

        // ==================== CACHED MESHES ====================
        private static readonly Dictionary<int, Mesh[]> _armorCache = new Dictionary<int, Mesh[]>();
        private static readonly Dictionary<int, Mesh[]> _sleeveLCache = new Dictionary<int, Mesh[]>();
        private static readonly Dictionary<int, Mesh[]> _sleeveRCache = new Dictionary<int, Mesh[]>();
        private static Mesh _shogunHelmetBase, _shogunHelmetRed, _shogunHelmetGold;
        private static bool _pantsBuilt, _bootsBuilt;
        private static Mesh _pantsMainL, _pantsTrimL, _pantsKneeL;
        private static Mesh _pantsMainR, _pantsTrimR, _pantsKneeR;
        private static Mesh _bootMainL, _bootTrimL, _bootSoleL;
        private static Mesh _bootMainR, _bootTrimR, _bootSoleR;

        // ==================== PUBLIC BUILDERS ====================

        public static void BuildVoxelOutfitArmor(
            Transform upperBody,
            Transform leftArm,
            Transform rightArm,
            Transform headPivot,
            VoxelOutfitTheme theme,
            Material mainMat,
            Material secondaryMat,
            Material trimMat,
            Material beltMat,
            Material glowMat)
        {
            if (upperBody == null) return;
            EnsureArmorThemeMeshes(theme);

            int key = (int)theme;
            Mesh[] bodyMeshes = _armorCache[key];
            var root = CreateChildRoot($"VoxelOutfitArmor_{theme}", upperBody);
            CreateMeshChild("ArmorMain", root, bodyMeshes[0], mainMat);
            CreateMeshChild("ArmorSecondary", root, bodyMeshes[1], secondaryMat);
            CreateMeshChild("ArmorTrim", root, bodyMeshes[2], trimMat);
            CreateMeshChild("ArmorBelt", root, bodyMeshes[3], beltMat);
            CreateMeshChild("ArmorGlow", root, bodyMeshes[4], glowMat);

            if (leftArm != null && _sleeveLCache.TryGetValue(key, out Mesh[] sL))
            {
                var slRoot = CreateChildRoot($"VoxelSleeveL_{theme}", leftArm);
                CreateMeshChild("SleeveMain_L", slRoot, sL[0], mainMat);
                CreateMeshChild("SleeveSec_L", slRoot, sL[1], secondaryMat);
                CreateMeshChild("SleeveTrim_L", slRoot, sL[2], trimMat);
                CreateMeshChild("SleeveGlow_L", slRoot, sL[3], glowMat);
            }

            if (rightArm != null && _sleeveRCache.TryGetValue(key, out Mesh[] sR))
            {
                var srRoot = CreateChildRoot($"VoxelSleeveR_{theme}", rightArm);
                CreateMeshChild("SleeveMain_R", srRoot, sR[0], mainMat);
                CreateMeshChild("SleeveSec_R", srRoot, sR[1], secondaryMat);
                CreateMeshChild("SleeveTrim_R", srRoot, sR[2], trimMat);
                CreateMeshChild("SleeveGlow_R", srRoot, sR[3], glowMat);
            }

            if (theme == VoxelOutfitTheme.SakuraShogun && headPivot != null)
            {
                EnsureShogunHelmet();
                var helmRoot = CreateChildRoot("SakuraShogunHelmet3D", headPivot);
                CreateMeshChild("HelmetBase", helmRoot, _shogunHelmetBase, mainMat);
                CreateMeshChild("HelmetRed", helmRoot, _shogunHelmetRed, secondaryMat);
                CreateMeshChild("HelmetCrescent", helmRoot, _shogunHelmetGold, trimMat);
            }
        }

        public static void BuildVoxelOutfitPants(
            Transform leftLeg,
            Transform rightLeg,
            Material mainMat,
            Material trimMat,
            Material kneeMat)
        {
            EnsurePantsMeshes();
            if (leftLeg != null)
            {
                var rL = CreateChildRoot("VoxelPants_L", leftLeg);
                CreateMeshChild("PantsMain_L", rL, _pantsMainL, mainMat);
                CreateMeshChild("PantsTrim_L", rL, _pantsTrimL, trimMat);
                CreateMeshChild("PantsKnee_L", rL, _pantsKneeL, kneeMat);
            }
            if (rightLeg != null)
            {
                var rR = CreateChildRoot("VoxelPants_R", rightLeg);
                CreateMeshChild("PantsMain_R", rR, _pantsMainR, mainMat);
                CreateMeshChild("PantsTrim_R", rR, _pantsTrimR, trimMat);
                CreateMeshChild("PantsKnee_R", rR, _pantsKneeR, kneeMat);
            }
        }

        public static void BuildVoxelOutfitBoots(
            Transform leftLeg,
            Transform rightLeg,
            Material mainMat,
            Material trimMat,
            Material soleMat)
        {
            EnsureBootsMeshes();
            if (leftLeg != null)
            {
                var rL = CreateChildRoot("VoxelBoots_L", leftLeg);
                CreateMeshChild("BootMain_L", rL, _bootMainL, mainMat);
                CreateMeshChild("BootTrim_L", rL, _bootTrimL, trimMat);
                CreateMeshChild("BootSole_L", rL, _bootSoleL, soleMat);
            }
            if (rightLeg != null)
            {
                var rR = CreateChildRoot("VoxelBoots_R", rightLeg);
                CreateMeshChild("BootMain_R", rR, _bootMainR, mainMat);
                CreateMeshChild("BootTrim_R", rR, _bootTrimR, trimMat);
                CreateMeshChild("BootSole_R", rR, _bootSoleR, soleMat);
            }
        }

        // ==================== 1. ĐIÊU KHẮC 5 BỘ ÁO ĐA GIÁC CHÂN THỰC ====================

        private static void EnsureArmorThemeMeshes(VoxelOutfitTheme theme)
        {
            int key = (int)theme;
            if (_armorCache.ContainsKey(key)) return;

            var main = MeshBucket.Create();
            var sec = MeshBucket.Create();
            var trim = MeshBucket.Create();
            var belt = MeshBucket.Create();
            var glow = MeshBucket.Create();

            // Thân áo/giáp điêu khắc ngực nở – eo thon (bao kín hoàn toàn Torso gốc)
            AddTaperedBox(main, new Vector3(0f, 0.37f, 0f), new Vector3(0.68f, 0.74f, 0.42f), new Vector3(0.75f, 0.74f, 0.45f));

            if (theme == VoxelOutfitTheme.JadeWind)
            {
                // 🟢 Thanh Ngọc Phong Vệ: Đạo bào vải lanh ngà + vạt chéo rêu cổ ôm ngực + đai dây thừng gai bện 3 vòng nổi!
                AddCurvedCollar(sec, 0.73f, 0.24f, 0.20f, 0.08f, 0.032f, 10, true);
                // Dải khăn/vạt vải rêu chéo từ vai trái xuống eo phải (nổi khối mềm nhiều lớp)
                Vector3[] sashFront =
                {
                    new Vector3(0.24f, 0.70f, 0.22f),
                    new Vector3(0.08f, 0.50f, 0.242f),
                    new Vector3(-0.10f, 0.32f, 0.238f),
                    new Vector3(-0.26f, 0.18f, 0.215f)
                };
                AddTubeChain(sec, sashFront, new[] { 0.095f, 0.105f, 0.105f, 0.090f }, 6);
                // Đai dây thừng gai bện 3 vòng ống cong ôm quanh eo + nút thắt & 2 đầu dây rủ
                for (int ring = 0; ring < 2; ring++)
                {
                    float y = 0.145f + ring * 0.055f;
                    AddCurvedRing(belt, y, 0.39f, 0.255f, 0.032f, 14);
                }
                AddFacetedGem(belt, new Vector3(0.11f, 0.17f, 0.265f), 0.075f, 0.065f, 0.050f);
                AddTubeChain(belt, new[] { new Vector3(0.11f, 0.16f, 0.268f), new Vector3(0.07f, 0.03f, 0.268f), new Vector3(0.05f, -0.10f, 0.255f) }, new[] { 0.028f, 0.026f, 0.032f }, 6);
                AddTubeChain(belt, new[] { new Vector3(0.13f, 0.16f, 0.265f), new Vector3(0.18f, 0.02f, 0.258f), new Vector3(0.21f, -0.14f, 0.242f) }, new[] { 0.028f, 0.026f, 0.032f }, 6);
                // Tà vải rêu giữa + 2 tà lanh ngà mở chữ A
                AddTaperedBox(sec, new Vector3(0f, -0.09f, 0.205f), new Vector3(0.24f, 0.40f, 0.055f), new Vector3(0.32f, 0.40f, 0.055f), Quaternion.Euler(-5f, 0f, 0f));
                AddSculptedCoatTails(main, trim, 0.42f);
            }
            else if (theme == VoxelOutfitTheme.GlacierAstral)
            {
                // 🔵 Băng Tinh Kiếm Sĩ: Áo dạ xanh-xám cổ đứng cong + viền ống bạc rèn + viên ngọc băng 8 mặt tinh tế
                AddCurvedCollar(main, 0.75f, 0.26f, 0.22f, 0.14f, 0.038f, 12, true);
                AddCurvedCollar(trim, 0.82f, 0.265f, 0.225f, 0.032f, 0.044f, 12, true);
                // Nẹp dọc giữa ngực + khung bạc + 1 viên ngọc băng 8 mặt vát cạnh nhỏ tinh tế
                AddBox(trim, new Vector3(0f, 0.43f, 0.232f), new Vector3(0.042f, 0.56f, 0.028f), Quaternion.identity);
                AddFacetedGem(trim, new Vector3(0f, 0.56f, 0.244f), 0.072f, 0.105f, 0.032f);
                AddFacetedGem(glow, new Vector3(0f, 0.56f, 0.258f), 0.044f, 0.068f, 0.028f);
                // Đai da tối + khóa bạc rèn
                AddBox(belt, new Vector3(0f, 0.16f, 0f), new Vector3(0.75f, 0.095f, 0.47f), Quaternion.identity);
                AddFacetedGem(trim, new Vector3(0f, 0.16f, 0.246f), 0.07f, 0.06f, 0.032f);
                AddSculptedCoatTails(main, trim, 0.48f);
            }
            else if (theme == VoxelOutfitTheme.StarlightPhantom)
            {
                // 🟣 Tinh Vân U Ảnh: Áo choàng cổ cao cong 12 đốt lót tím mận + vạt đắp chéo viền mận + sao thêu 4 cánh nhỏ
                AddCurvedCollar(main, 0.77f, 0.27f, 0.23f, 0.18f, 0.038f, 12, true);
                AddCurvedCollar(sec, 0.855f, 0.275f, 0.235f, 0.032f, 0.044f, 12, true);
                // Dải ve áo đắp chéo tím mận chạy từ cổ phải xuống tà trái
                AddTubeChain(sec, new[]
                {
                    new Vector3(0.18f, 0.70f, 0.232f),
                    new Vector3(0.02f, 0.48f, 0.242f),
                    new Vector3(-0.08f, 0.20f, 0.238f),
                    new Vector3(-0.18f, -0.22f, 0.215f)
                }, new[] { 0.032f, 0.035f, 0.035f, 0.032f }, 6);
                // Ngôi sao 4 cánh tinh tế + 2 nút đồng nhỏ
                AddBox(glow, new Vector3(-0.13f, 0.52f, 0.246f), new Vector3(0.026f, 0.14f, 0.020f), Quaternion.identity);
                AddBox(glow, new Vector3(-0.13f, 0.52f, 0.246f), new Vector3(0.10f, 0.026f, 0.020f), Quaternion.identity);
                AddFacetedGem(trim, new Vector3(0.02f, 0.44f, 0.248f), 0.026f, 0.026f, 0.022f);
                AddFacetedGem(trim, new Vector3(-0.02f, 0.30f, 0.248f), 0.026f, 0.026f, 0.022f);
                AddSculptedCoatTails(main, sec, 0.50f);
            }
            else if (theme == VoxelOutfitTheme.SolarPhoenix)
            {
                // 🟠 Thái Dương Phượng Hoàng: Áo choàng vàng đất-đồng cổ mở vạt lộ áo trong đỏ gạch + dây nối 2 cầu vai
                AddCurvedCollar(main, 0.74f, 0.26f, 0.22f, 0.11f, 0.036f, 12, true);
                // Áo trong đỏ gạch nổi rõ ở khe giữa ngực & bụng
                AddBox(sec, new Vector3(0f, 0.42f, 0.218f), new Vector3(0.32f, 0.62f, 0.045f), Quaternion.identity);
                // Ve áo trong màu vàng đất đắp chéo
                AddTubeChain(main, new[] { new Vector3(-0.14f, 0.68f, 0.242f), new Vector3(0.06f, 0.46f, 0.246f), new Vector3(0.14f, 0.24f, 0.242f) }, new[] { 0.028f, 0.030f, 0.028f }, 5);
                // Dây da nối 2 nút đồng giữa 2 cầu vai trước ngực (chi tiết cực chất từ ảnh!)
                AddTubeChain(trim, new[] { new Vector3(-0.24f, 0.64f, 0.245f), new Vector3(0f, 0.58f, 0.258f), new Vector3(0.24f, 0.64f, 0.245f) }, new[] { 0.026f, 0.030f, 0.026f }, 6);
                AddFacetedGem(trim, new Vector3(-0.24f, 0.64f, 0.252f), 0.055f, 0.055f, 0.032f);
                AddFacetedGem(trim, new Vector3(0.24f, 0.64f, 0.252f), 0.055f, 0.055f, 0.032f);
                // Đai vải kem thắt ngang eo + tà áo đỏ gạch giữa + 2 tà choàng vàng đất viền đồng
                AddBox(belt, new Vector3(0f, 0.16f, 0f), new Vector3(0.75f, 0.11f, 0.47f), Quaternion.identity);
                AddBox(sec, new Vector3(0f, -0.08f, 0.195f), new Vector3(0.30f, 0.36f, 0.05f), Quaternion.identity);
                AddSculptedCoatTails(main, trim, 0.48f);
            }
            else
            {
                // 🔴 Anh Đào Tu La Tướng: Giáp Samurai 4 tấm sắt ngang xếp lớp + 1 đường chỉ đỏ mảnh sắc nét + tà Kusazuri 3 tầng!
                AddCurvedCollar(main, 0.74f, 0.25f, 0.21f, 0.09f, 0.038f, 12, false);
                for (int row = 0; row < 4; row++)
                {
                    float y = 0.61f - row * 0.115f;
                    float w = 0.68f - row * 0.02f;
                    AddTaperedBox(main, new Vector3(0f, y, 0.218f), new Vector3(w, 0.098f, 0.062f), new Vector3(w - 0.02f, 0.098f, 0.055f));
                    AddTaperedBox(main, new Vector3(0f, y, -0.218f), new Vector3(w, 0.098f, 0.055f), new Vector3(w - 0.02f, 0.098f, 0.050f));
                }
                // Đường chỉ đỏ mảnh phát sáng sắc lẹm ngang ngực (đúng chuẩn ảnh Raw!)
                AddBox(glow, new Vector3(0f, 0.56f, 0.255f), new Vector3(0.46f, 0.028f, 0.022f), Quaternion.identity);
                // 2 dây nối vai màu đỏ thẫm
                AddBox(sec, new Vector3(-0.18f, 0.69f, 0.235f), new Vector3(0.065f, 0.12f, 0.035f), Quaternion.identity);
                AddBox(sec, new Vector3(0.18f, 0.69f, 0.235f), new Vector3(0.065f, 0.12f, 0.035f), Quaternion.identity);
                // Đai vải đỏ đô quấn 2 lớp
                AddCurvedRing(belt, 0.175f, 0.39f, 0.255f, 0.036f, 14);
                AddCurvedRing(belt, 0.125f, 0.39f, 0.255f, 0.032f, 14);
                // Tà giáp Kusazuri 3 tầng xếp lớp (trước + 2 bên hông + sau)
                for (int row = 0; row < 3; row++)
                {
                    float y = -0.01f - row * 0.108f;
                    AddBox(main, new Vector3(0f, y, 0.222f + row * 0.008f), new Vector3(0.32f + row * 0.028f, 0.088f, 0.052f), Quaternion.identity);
                    AddBox(sec, new Vector3(0f, y - 0.044f, 0.232f + row * 0.008f), new Vector3(0.34f + row * 0.028f, 0.020f, 0.054f), Quaternion.identity);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        AddBox(main, new Vector3(s * (0.37f + row * 0.018f), y, 0f), new Vector3(0.062f, 0.088f, 0.36f), Quaternion.Euler(0f, 0f, -s * 11f));
                        AddBox(sec, new Vector3(s * (0.38f + row * 0.018f), y - 0.044f, 0f), new Vector3(0.066f, 0.020f, 0.37f), Quaternion.Euler(0f, 0f, -s * 11f));
                    }
                }
            }

            _armorCache[key] = new[]
            {
                main.ToMesh($"VoxelArmorMain_{theme}"),
                sec.ToMesh($"VoxelArmorSec_{theme}"),
                trim.ToMesh($"VoxelArmorTrim_{theme}"),
                belt.ToMesh($"VoxelArmorBelt_{theme}"),
                glow.ToMesh($"VoxelArmorGlow_{theme}")
            };

            _sleeveLCache[key] = BuildThemeSleeve(theme, -1f);
            _sleeveRCache[key] = BuildThemeSleeve(theme, 1f);
        }

        private static void AddSculptedCoatTails(MeshBucket main, MeshBucket trim, float tailLen)
        {
            // Tà sau dài ôm lưng xòe nhẹ
            AddTaperedBox(main, new Vector3(0f, 0.04f - tailLen * 0.35f, -0.205f), new Vector3(0.84f, tailLen, 0.085f), new Vector3(0.72f, tailLen, 0.085f));
            AddBox(trim, new Vector3(0f, 0.04f - tailLen * 0.82f, -0.218f), new Vector3(0.85f, 0.042f, 0.095f), Quaternion.identity);
            // 2 vạt trước mở chữ A + đường viền ống chạy dọc mép vạt
            for (int side = -1; side <= 1; side += 2)
            {
                AddTaperedBox(main, new Vector3(side * 0.25f, -0.06f, 0.165f), new Vector3(0.32f, tailLen, 0.075f), new Vector3(0.24f, tailLen, 0.070f), Quaternion.Euler(-5f, side * 8f, -side * 7f));
                AddTubeChain(trim, new[]
                {
                    new Vector3(side * 0.12f, 0.14f, 0.215f),
                    new Vector3(side * 0.13f, -0.06f, 0.210f),
                    new Vector3(side * 0.15f, -0.06f - tailLen * 0.46f, 0.205f)
                }, new[] { 0.022f, 0.022f, 0.022f }, 5);
                AddBox(trim, new Vector3(side * 0.27f, -0.06f - tailLen * 0.46f, 0.188f), new Vector3(0.33f, 0.042f, 0.072f), Quaternion.Euler(-5f, side * 8f, -side * 7f));
            }
        }

        private static Mesh[] BuildThemeSleeve(VoxelOutfitTheme theme, float side)
        {
            var main = MeshBucket.Create();
            var sec = MeshBucket.Create();
            var trim = MeshBucket.Create();
            var glow = MeshBucket.Create();

            // Tay áo vừa vặn sắc nét
            MeshBucket sleeveCol = (theme == VoxelOutfitTheme.SolarPhoenix) ? sec : main;
            AddTaperedBox(sleeveCol, new Vector3(0f, -0.30f, 0f), new Vector3(0.30f, 0.56f, 0.30f), new Vector3(0.28f, 0.56f, 0.28f));

            if (theme == VoxelOutfitTheme.JadeWind)
            {
                // Băng quấn vải rêu cổ tay (3 vòng) + Cầu vai 5 ống tre trụ tròn buộc 2 đai da ở 1 bên vai!
                for (int r = 0; r < 3; r++)
                    AddBox(sec, new Vector3(0f, -0.45f - r * 0.055f, 0f), new Vector3(0.325f, 0.044f, 0.325f), Quaternion.Euler(0f, 0f, side * 5f));

                if (side < 0f)
                {
                    // 5 ống tre trụ dọc xếp ôm cong trên vai trái
                    for (int i = 0; i < 5; i++)
                    {
                        float z = -0.13f + i * 0.065f;
                        AddTubeChain(sec, new[]
                        {
                            new Vector3(-0.04f, 0.14f, z),
                            new Vector3(-0.16f, -0.02f, z),
                            new Vector3(-0.20f, -0.20f, z)
                        }, new[] { 0.030f, 0.032f, 0.030f }, 6);
                    }
                    // 2 đai da nâu buộc ngang giữ 5 ống tre
                    AddBox(trim, new Vector3(-0.14f, 0.04f, 0f), new Vector3(0.10f, 0.045f, 0.36f), Quaternion.Euler(0f, 0f, 24f));
                    AddBox(trim, new Vector3(-0.19f, -0.14f, 0f), new Vector3(0.09f, 0.045f, 0.35f), Quaternion.Euler(0f, 0f, 16f));
                }
            }
            else if (theme == VoxelOutfitTheme.GlacierAstral)
            {
                // Cầu vai thép rèn vòm cong 2 tầng bo viền + bao tay thép
                AddBox(trim, new Vector3(0f, -0.54f, 0f), new Vector3(0.34f, 0.12f, 0.34f), Quaternion.identity);
                AddTaperedBox(trim, new Vector3(side * 0.05f, 0.04f, 0f), new Vector3(0.38f, 0.14f, 0.38f), new Vector3(0.28f, 0.14f, 0.30f), Quaternion.Euler(0f, 0f, -side * 14f));
                AddTaperedBox(trim, new Vector3(side * 0.09f, -0.08f, 0f), new Vector3(0.34f, 0.10f, 0.34f), new Vector3(0.38f, 0.10f, 0.38f), Quaternion.Euler(0f, 0f, -side * 10f));
            }
            else if (theme == VoxelOutfitTheme.StarlightPhantom)
            {
                // Cổ tay viền đồng cổ + cầu vai đồng 2 tầng uốn cong vát cánh
                AddBox(trim, new Vector3(0f, -0.55f, 0f), new Vector3(0.33f, 0.07f, 0.33f), Quaternion.identity);
                AddTaperedBox(trim, new Vector3(side * 0.06f, 0.05f, 0f), new Vector3(0.38f, 0.08f, 0.35f), new Vector3(0.26f, 0.08f, 0.28f), Quaternion.Euler(0f, 0f, -side * 18f));
                AddTaperedBox(trim, new Vector3(side * 0.12f, 0.12f, 0f), new Vector3(0.30f, 0.06f, 0.28f), new Vector3(0.14f, 0.06f, 0.18f), Quaternion.Euler(0f, 0f, -side * 28f));
            }
            else if (theme == VoxelOutfitTheme.SolarPhoenix)
            {
                // Vòng giáp cổ tay đồng cổ + Mũ vai đồng ôm tròn + 2 tầng lông vũ đồng rèn vát nhọn xếp quạt!
                AddBox(trim, new Vector3(0f, -0.51f, 0f), new Vector3(0.34f, 0.16f, 0.34f), Quaternion.identity);
                AddTaperedBox(trim, new Vector3(side * 0.05f, 0.05f, 0f), new Vector3(0.39f, 0.13f, 0.38f), new Vector3(0.28f, 0.13f, 0.30f), Quaternion.Euler(0f, 0f, -side * 16f));
                // 2 tầng 4 phiến lông vũ đồng vát nhọn rủ xuống ôm bắp tay (đúng hệt ảnh Raw!)
                for (int tier = 0; tier < 2; tier++)
                {
                    float y = -0.05f - tier * 0.095f;
                    float xOff = side * (0.16f + tier * 0.025f);
                    for (int f = 0; f < 4; f++)
                    {
                        float z = -0.12f + f * 0.08f;
                        AddFeatherPlate(trim, new Vector3(xOff, y, z), 0.11f, 0.085f, 0.032f, Quaternion.Euler(0f, side * 90f, -side * (24f + tier * 10f)));
                    }
                }
            }
            else
            {
                // Anh Đào Tu La Tướng: Cầu vai Sode Samurai 4 tầng sắt đen viền đỏ + giáp cẳng tay sắt
                AddBox(main, new Vector3(0f, -0.52f, 0f), new Vector3(0.33f, 0.16f, 0.33f), Quaternion.identity);
                AddBox(sec, new Vector3(0f, -0.44f, 0f), new Vector3(0.345f, 0.03f, 0.345f), Quaternion.identity);
                for (int i = 0; i < 4; i++)
                {
                    float y = 0.07f - i * 0.078f;
                    AddBox(main, new Vector3(side * (0.07f + i * 0.015f), y, 0f), new Vector3(0.34f, 0.064f, 0.36f), Quaternion.Euler(0f, 0f, -side * 16f));
                    AddBox(sec, new Vector3(side * (0.08f + i * 0.015f), y - 0.032f, 0f), new Vector3(0.355f, 0.018f, 0.37f), Quaternion.Euler(0f, 0f, -side * 16f));
                }
            }

            return new[]
            {
                main.ToMesh($"VoxelSleeveMain_{theme}_{side}"),
                sec.ToMesh($"VoxelSleeveSec_{theme}_{side}"),
                trim.ToMesh($"VoxelSleeveTrim_{theme}_{side}"),
                glow.ToMesh($"VoxelSleeveGlow_{theme}_{side}")
            };
        }

        // ==================== 2. MŨ SHOGUN KABUTO VÒM CONG & TRĂNG LƯỠI LIỀM MƯỢT ====================

        private static void EnsureShogunHelmet()
        {
            if (_shogunHelmetBase != null) return;
            var b = MeshBucket.Create();
            var r = MeshBucket.Create();
            var g = MeshBucket.Create();

            // Vòm mũ Kabuto 2 tầng bo tròn đa giác ôm đỉnh đầu (HeadRoot ở y = 0.24, đỉnh đầu ở 0.48)
            AddCurvedCollar(b, 0.46f, 0.285f, 0.285f, 0.11f, 0.055f, 12, false);
            AddTaperedBox(b, new Vector3(0f, 0.54f, 0f), new Vector3(0.50f, 0.10f, 0.50f), new Vector3(0.30f, 0.10f, 0.30f));
            // Vành che trán + vành che gáy & 2 bên tai xếp 2 tầng
            AddBox(b, new Vector3(0f, 0.42f, 0.285f), new Vector3(0.54f, 0.045f, 0.09f), Quaternion.Euler(18f, 0f, 0f));
            for (int tier = 0; tier < 2; tier++)
            {
                float y = 0.36f - tier * 0.085f;
                float outOff = tier * 0.025f;
                AddBox(b, new Vector3(0f, y, -0.28f - outOff), new Vector3(0.58f + outOff * 2f, 0.075f, 0.055f), Quaternion.Euler(-16f, 0f, 0f));
                AddBox(r, new Vector3(0f, y - 0.036f, -0.285f - outOff), new Vector3(0.59f + outOff * 2f, 0.018f, 0.058f), Quaternion.Euler(-16f, 0f, 0f));
                AddBox(b, new Vector3(-0.295f - outOff, y, -0.02f), new Vector3(0.055f, 0.075f, 0.44f), Quaternion.Euler(0f, 0f, 18f));
                AddBox(b, new Vector3(0.295f + outOff, y, -0.02f), new Vector3(0.055f, 0.075f, 0.44f), Quaternion.Euler(0f, 0f, -18f));
            }

            // Trăng lưỡi liềm đồng cổ uốn cong mượt bằng AddTubeChain (9 điểm mượt mà!)
            Vector3[] crescent = new Vector3[9];
            float[] cRad = new float[9];
            for (int i = 0; i < 9; i++)
            {
                float t = (i / 8f) * 2f - 1f; // -1 .. +1
                float ang = t * 1.18f;
                float rx = 0.21f, ry = 0.19f;
                crescent[i] = new Vector3(Mathf.Sin(ang) * rx, 0.65f - Mathf.Cos(ang) * ry, 0.30f);
                cRad[i] = Mathf.Lerp(0.014f, 0.034f, 1f - Mathf.Abs(t));
            }
            AddTubeChain(g, crescent, cRad, 6);

            _shogunHelmetBase = b.ToMesh("ShogunHelmet_Base");
            _shogunHelmetRed = r.ToMesh("ShogunHelmet_Red");
            _shogunHelmetGold = g.ToMesh("ShogunHelmet_Crescent");
        }

        // ==================== 3. QUẦN & ỦNG ĐA GIÁC CHẠM KHÍT MẶT ĐẤT ====================

        private static void EnsurePantsMeshes()
        {
            if (_pantsBuilt && _pantsMainL != null) return;
            BuildPantsLeg(out _pantsMainL, out _pantsTrimL, out _pantsKneeL, -1f);
            BuildPantsLeg(out _pantsMainR, out _pantsTrimR, out _pantsKneeR, 1f);
            _pantsBuilt = true;
        }

        private static void BuildPantsLeg(out Mesh mainM, out Mesh trimM, out Mesh kneeM, float side)
        {
            var m = MeshBucket.Create();
            var t = MeshBucket.Create();
            var k = MeshBucket.Create();
            AddTaperedBox(m, new Vector3(0f, -0.24f, 0f), new Vector3(0.33f, 0.48f, 0.33f), new Vector3(0.28f, 0.48f, 0.28f));
            // Nẹp bên đùi + giáp gối hình mũi giáo vát cạnh
            AddBox(t, new Vector3(side * 0.165f, -0.24f, 0f), new Vector3(0.032f, 0.44f, 0.11f), Quaternion.identity);
            AddFacetedGem(k, new Vector3(0f, -0.43f, 0.168f), 0.085f, 0.105f, 0.035f);
            mainM = m.ToMesh(side < 0 ? "VoxelPantsMain_L" : "VoxelPantsMain_R");
            trimM = t.ToMesh(side < 0 ? "VoxelPantsTrim_L" : "VoxelPantsTrim_R");
            kneeM = k.ToMesh(side < 0 ? "VoxelPantsKnee_L" : "VoxelPantsKnee_R");
        }

        private static void EnsureBootsMeshes()
        {
            if (_bootsBuilt && _bootMainL != null) return;
            BuildBootLeg(out _bootMainL, out _bootTrimL, out _bootSoleL, -1f);
            BuildBootLeg(out _bootMainR, out _bootTrimR, out _bootSoleR, 1f);
            _bootsBuilt = true;
        }

        private static void BuildBootLeg(out Mesh mainM, out Mesh trimM, out Mesh soleM, float side)
        {
            var m = MeshBucket.Create();
            var t = MeshBucket.Create();
            var s = MeshBucket.Create();

            // Ống ủng thon gọn + tấm giáp ống chân phía trước + 2 dây đai
            AddTaperedBox(m, new Vector3(0f, -0.58f, 0f), new Vector3(0.27f, 0.28f, 0.28f), new Vector3(0.30f, 0.28f, 0.31f));
            AddTaperedBox(t, new Vector3(0f, -0.57f, 0.155f), new Vector3(0.18f, 0.25f, 0.045f), new Vector3(0.22f, 0.25f, 0.048f));
            AddBox(t, new Vector3(0f, -0.45f, 0f), new Vector3(0.325f, 0.055f, 0.335f), Quaternion.identity);
            AddBox(t, new Vector3(0f, -0.64f, 0f), new Vector3(0.305f, 0.035f, 0.315f), Quaternion.identity);
            // Mũi ủng vát khí động học bọc thép/da
            AddTaperedBox(m, new Vector3(0f, -0.70f, 0.08f), new Vector3(0.28f, 0.13f, 0.40f), new Vector3(0.25f, 0.13f, 0.36f));
            AddTaperedBox(t, new Vector3(0f, -0.70f, 0.25f), new Vector3(0.25f, 0.095f, 0.10f), new Vector3(0.20f, 0.095f, 0.07f));
            // Đế ủng chạm khít mặt đất y = -0.800f (world y = 0.00f!)
            AddBox(s, new Vector3(0f, -0.768f, 0.08f), new Vector3(0.30f, 0.064f, 0.43f), Quaternion.identity);

            mainM = m.ToMesh(side < 0 ? "VoxelBootMain_L" : "VoxelBootMain_R");
            trimM = t.ToMesh(side < 0 ? "VoxelBootTrim_L" : "VoxelBootTrim_R");
            soleM = s.ToMesh(side < 0 ? "VoxelBootSole_L" : "VoxelBootSole_R");
        }

        // ==================== ADVANCED GEOMETRY HELPERS (100% OUTWARD WINDING) ====================

        private static void AddCurvedCollar(MeshBucket b, float yCenter, float rx, float rz, float height, float thick, int segs, bool openFront)
        {
            for (int i = 0; i < segs; i++)
            {
                float aMid = ((i + 0.5f) / segs) * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Sin(aMid), 0f, Mathf.Cos(aMid));
                if (openFront && dir.z > 0.68f) continue;
                Vector3 pos = new Vector3(dir.x * rx, yCenter, dir.z * rz);
                float segW = (2f * Mathf.PI * Mathf.Max(rx, rz) / segs) * 1.15f;
                AddBox(b, pos, new Vector3(segW, height, thick), Quaternion.LookRotation(dir, Vector3.up));
            }
        }

        private static void AddCurvedRing(MeshBucket b, float yCenter, float rx, float rz, float radius, int segs)
        {
            Vector3[] pts = new Vector3[segs + 1];
            float[] rads = new float[segs + 1];
            for (int i = 0; i <= segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                pts[i] = new Vector3(Mathf.Sin(a) * rx, yCenter, Mathf.Cos(a) * rz);
                rads[i] = radius;
            }
            AddTubeChain(b, pts, rads, 6);
        }

        private static void AddFacetedGem(MeshBucket b, Vector3 c, float rx, float ry, float rz)
        {
            Vector3 top = c + Vector3.up * ry;
            Vector3 bot = c + Vector3.down * ry;
            Vector3 lft = c + Vector3.left * rx;
            Vector3 rgt = c + Vector3.right * rx;
            Vector3 frt = c + Vector3.forward * rz;
            Vector3 bck = c + Vector3.back * rz;

            // 8 mặt tam giác hướng ra ngoài (CW nhìn từ ngoài vào)
            AddTri(b, top, rgt, frt);
            AddTri(b, top, frt, lft);
            AddTri(b, top, lft, bck);
            AddTri(b, top, bck, rgt);
            AddTri(b, bot, frt, rgt);
            AddTri(b, bot, lft, frt);
            AddTri(b, bot, bck, lft);
            AddTri(b, bot, rgt, bck);
        }

        private static void AddFeatherPlate(MeshBucket b, Vector3 center, float lenY, float widthX, float thickZ, Quaternion rot)
        {
            AddTaperedBox(b, center, new Vector3(widthX * 0.25f, lenY, thickZ * 0.6f), new Vector3(widthX, lenY, thickZ), rot);
        }

        private static void AddTubeChain(MeshBucket b, Vector3[] pts, float[] radii, int sides)
        {
            if (pts == null || pts.Length < 2) return;
            int baseIdx = b.Verts.Count;
            for (int i = 0; i < pts.Length; i++)
            {
                Vector3 fwd = i == 0 ? (pts[1] - pts[0]).normalized
                            : (i == pts.Length - 1 ? (pts[i] - pts[i - 1]).normalized : (pts[i + 1] - pts[i - 1]).normalized);
                if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.up;
                Vector3 refUp = Mathf.Abs(Vector3.Dot(fwd, Vector3.up)) > 0.9f ? Vector3.forward : Vector3.up;
                Vector3 right = Vector3.Cross(refUp, fwd).normalized;
                Vector3 up = Vector3.Cross(fwd, right).normalized;
                float r = radii[Mathf.Min(i, radii.Length - 1)];

                for (int s = 0; s < sides; s++)
                {
                    float a = (s / (float)sides) * Mathf.PI * 2f;
                    b.Verts.Add(pts[i] + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * r);
                }
            }

            for (int i = 0; i < pts.Length - 1; i++)
            {
                int r0 = baseIdx + i * sides;
                int r1 = baseIdx + (i + 1) * sides;
                for (int s = 0; s < sides; s++)
                {
                    int sn = (s + 1) % sides;
                    b.Tris.Add(r0 + s); b.Tris.Add(r0 + sn); b.Tris.Add(r1 + sn);
                    b.Tris.Add(r0 + s); b.Tris.Add(r1 + sn); b.Tris.Add(r1 + s);
                }
            }
        }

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
            bool isMicroDetail = name.Contains("Trim") || name.Contains("Glow") || name.Contains("Belt");
            mr.shadowCastingMode = isMicroDetail ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = !isMicroDetail;
        }

        private static void AddBox(MeshBucket b, Vector3 center, Vector3 size, Quaternion rot)
        {
            AddTaperedBox(b, center, size, size, rot);
        }

        private static void AddTaperedBox(MeshBucket b, Vector3 center, Vector3 bottomSize, Vector3 topSize, Quaternion? rotation = null)
        {
            Quaternion rot = rotation ?? Quaternion.identity;
            float bx = bottomSize.x * 0.5f, by = bottomSize.y * 0.5f, bz = bottomSize.z * 0.5f;
            float tx = topSize.x * 0.5f, tz = topSize.z * 0.5f;

            Vector3[] p =
            {
                center + rot * new Vector3(-bx, -by, -bz), // 0
                center + rot * new Vector3( bx, -by, -bz), // 1
                center + rot * new Vector3( bx, -by,  bz), // 2
                center + rot * new Vector3(-bx, -by,  bz), // 3
                center + rot * new Vector3(-tx,  by, -tz), // 4
                center + rot * new Vector3( tx,  by, -tz), // 5
                center + rot * new Vector3( tx,  by,  tz), // 6
                center + rot * new Vector3(-tx,  by,  tz)  // 7
            };

            AddQuad(b, p[3], p[2], p[6], p[7]); // Front (+Z)
            AddQuad(b, p[1], p[0], p[4], p[5]); // Back (-Z)
            AddQuad(b, p[0], p[3], p[7], p[4]); // Left (-X)
            AddQuad(b, p[2], p[1], p[5], p[6]); // Right (+X)
            AddQuad(b, p[7], p[6], p[5], p[4]); // Top (+Y)
            AddQuad(b, p[0], p[1], p[2], p[3]); // Bottom (-Y)
        }

        private static void AddQuad(MeshBucket b, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3)
        {
            int idx = b.Verts.Count;
            b.Verts.Add(v0);
            b.Verts.Add(v1);
            b.Verts.Add(v2);
            b.Verts.Add(v3);
            b.Tris.Add(idx);
            b.Tris.Add(idx + 1);
            b.Tris.Add(idx + 2);
            b.Tris.Add(idx);
            b.Tris.Add(idx + 2);
            b.Tris.Add(idx + 3);
        }

        private static void AddTri(MeshBucket b, Vector3 v0, Vector3 v1, Vector3 v2)
        {
            int idx = b.Verts.Count;
            b.Verts.Add(v0);
            b.Verts.Add(v1);
            b.Verts.Add(v2);
            b.Tris.Add(idx);
            b.Tris.Add(idx + 1);
            b.Tris.Add(idx + 2);
        }
    }
}
