using System;
using UnityEngine;
using Shaderwing.Procedural;

namespace Shaderwing
{
    /// <summary>
    /// Hệ thống Tủ Đồ & Tùy Chỉnh Ngoại Hình Nhân Vật 3D (Mũ, Băng Đô, Mặt, Áo Choàng/Cánh, Màu Đồ, Màu Tóc).
    /// Tự động lưu lựa chọn vào PlayerPrefs và hiển thị trực tiếp nhân vật 3D xoay 360° khi mở Tủ Đồ.
    /// </summary>
    public class CharacterWardrobe
    {
        public int HatIndex;          // 0..5
        public int HeadbandIndex;     // 0..4
        public int FaceIndex;         // 0..3
        public int BackIndex;         // 0..5
        public int OutfitColorIndex;  // 0..7
        public int HairColorIndex;    // 0..6

        public static readonly string[] HatNames =
        {
            "Không đội",
            "Nón Lá Kiếm Khách",
            "Vương Miện Hoàng Kim",
            "Mũ Giáp Chiến Thần",
            "Mũ Pháp Sư Hắc Ám",
            "Mặt Nạ Hồ Ly (Nghiêng)"
        };

        public static readonly string[] HatNamesEn =
        {
            "None",
            "Swordsman Conical Hat",
            "Golden Crown",
            "War God Helm",
            "Dark Mage Hat",
            "Fox Mask (Tilted)"
        };

        public static readonly string[] HeadbandNames =
        {
            "Không đeo",
            "Băng Đô Đỏ Chiến Binh",
            "Băng Đô Đen Vàng",
            "Băng Đô Băng Lam",
            "Băng Đô Trắng Kiếm Sĩ"
        };

        public static readonly string[] HeadbandNamesEn =
        {
            "None",
            "Crimson Warrior Band",
            "Black & Gold Band",
            "Frost Blue Band",
            "White Swordsman Band"
        };

        public static readonly string[] FaceNames =
        {
            "Mặc định",
            "Kính Râm Ngầu",
            "Kính Mắt Đỏ Chiến Thần",
            "Khăn Che Mặt Thích Khách"
        };

        public static readonly string[] FaceNamesEn =
        {
            "Default",
            "Cool Shades",
            "Crimson Visor",
            "Assassin Scarf"
        };

        public static readonly string[] BackNames =
        {
            "Mặc định Hệ",
            "Áo Choàng Đỏ Chiến Thần",
            "Áo Choàng Đen Viền Vàng",
            "Cánh Thiên Thần Trắng",
            "Cánh Ác Quỷ Hắc Ám",
            "Vòng Hào Quang Thần"
        };

        public static readonly string[] BackNamesEn =
        {
            "Class Default",
            "War God Crimson Cape",
            "Obsidian Gold Cape",
            "White Angel Wings",
            "Shadow Demon Wings",
            "Divine Halo Ring"
        };

        public static readonly string[] OutfitColorNames =
        {
            "Mặc định Hệ",
            "Đỏ Huyết Long",
            "Xanh Băng Giá",
            "Tím Hư Không",
            "Vàng Hoàng Gia",
            "Trắng Bạch Kim",
            "Đen Hắc Ám",
            "Xanh Ngọc Lục"
        };

        public static readonly string[] OutfitColorNamesEn =
        {
            "Class Default",
            "Blood Dragon Red",
            "Glacier Blue",
            "Void Purple",
            "Royal Gold",
            "Platinum White",
            "Obsidian Black",
            "Emerald Jade"
        };

        public static readonly string[] HairColorNames =
        {
            "Mặc định Hệ",
            "Đen Tuyền",
            "Bạch Kim",
            "Đỏ Rực",
            "Vàng Kim",
            "Xanh Lam",
            "Tím Huyền"
        };

        public static readonly string[] HairColorNamesEn =
        {
            "Class Default",
            "Jet Black",
            "Platinum Silver",
            "Blazing Red",
            "Golden",
            "Azure Blue",
            "Mystic Violet"
        };

        public static string GetHatName(int i) => GameSettingsManager.IsEnglish ? HatNamesEn[Mathf.Clamp(i, 0, HatNamesEn.Length - 1)] : HatNames[Mathf.Clamp(i, 0, HatNames.Length - 1)];
        public static string GetHeadbandName(int i) => GameSettingsManager.IsEnglish ? HeadbandNamesEn[Mathf.Clamp(i, 0, HeadbandNamesEn.Length - 1)] : HeadbandNames[Mathf.Clamp(i, 0, HeadbandNames.Length - 1)];
        public static string GetFaceName(int i) => GameSettingsManager.IsEnglish ? FaceNamesEn[Mathf.Clamp(i, 0, FaceNamesEn.Length - 1)] : FaceNames[Mathf.Clamp(i, 0, FaceNames.Length - 1)];
        public static string GetBackName(int i) => GameSettingsManager.IsEnglish ? BackNamesEn[Mathf.Clamp(i, 0, BackNamesEn.Length - 1)] : BackNames[Mathf.Clamp(i, 0, BackNames.Length - 1)];
        public static string GetOutfitColorName(int i) => GameSettingsManager.IsEnglish ? OutfitColorNamesEn[Mathf.Clamp(i, 0, OutfitColorNamesEn.Length - 1)] : OutfitColorNames[Mathf.Clamp(i, 0, OutfitColorNames.Length - 1)];
        public static string GetHairColorName(int i) => GameSettingsManager.IsEnglish ? HairColorNamesEn[Mathf.Clamp(i, 0, HairColorNamesEn.Length - 1)] : HairColorNames[Mathf.Clamp(i, 0, HairColorNames.Length - 1)];

        private const string PrefPrefix = "Shaderwing_Wardrobe_";

        public void Load()
        {
            HatIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefPrefix + "Hat", 0), 0, HatNames.Length - 1);
            HeadbandIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefPrefix + "Headband", 0), 0, HeadbandNames.Length - 1);
            FaceIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefPrefix + "Face", 0), 0, FaceNames.Length - 1);
            BackIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefPrefix + "Back", 0), 0, BackNames.Length - 1);
            OutfitColorIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefPrefix + "OutfitCol", 0), 0, OutfitColorNames.Length - 1);
            HairColorIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefPrefix + "HairCol", 0), 0, HairColorNames.Length - 1);
        }

        public void Save()
        {
            PlayerPrefs.SetInt(PrefPrefix + "Hat", HatIndex);
            PlayerPrefs.SetInt(PrefPrefix + "Headband", HeadbandIndex);
            PlayerPrefs.SetInt(PrefPrefix + "Face", FaceIndex);
            PlayerPrefs.SetInt(PrefPrefix + "Back", BackIndex);
            PlayerPrefs.SetInt(PrefPrefix + "OutfitCol", OutfitColorIndex);
            PlayerPrefs.SetInt(PrefPrefix + "HairCol", HairColorIndex);
            PlayerPrefs.Save();
        }

        public void ResetToDefault()
        {
            HatIndex = 0;
            HeadbandIndex = 0;
            FaceIndex = 0;
            BackIndex = 0;
            OutfitColorIndex = 0;
            HairColorIndex = 0;
            Save();
        }

        public void ApplyColorOverrides(ref Color armorColor, ref Color accentColor, ref Color hairColor)
        {
            switch (OutfitColorIndex)
            {
                case 1: armorColor = new Color(0.68f, 0.12f, 0.10f); accentColor = new Color(0.95f, 0.72f, 0.20f); break;
                case 2: armorColor = new Color(0.16f, 0.44f, 0.76f); accentColor = new Color(0.65f, 0.92f, 1.00f); break;
                case 3: armorColor = new Color(0.28f, 0.12f, 0.48f); accentColor = new Color(0.76f, 0.36f, 1.00f); break;
                case 4: armorColor = new Color(0.84f, 0.66f, 0.18f); accentColor = new Color(0.96f, 0.94f, 0.88f); break;
                case 5: armorColor = new Color(0.90f, 0.92f, 0.96f); accentColor = new Color(0.26f, 0.48f, 0.86f); break;
                case 6: armorColor = new Color(0.11f, 0.11f, 0.14f); accentColor = new Color(0.82f, 0.16f, 0.14f); break;
                case 7: armorColor = new Color(0.14f, 0.52f, 0.34f); accentColor = new Color(0.88f, 0.78f, 0.28f); break;
            }

            switch (HairColorIndex)
            {
                case 1: hairColor = new Color(0.08f, 0.08f, 0.10f); break;
                case 2: hairColor = new Color(0.92f, 0.94f, 0.98f); break;
                case 3: hairColor = new Color(0.78f, 0.14f, 0.12f); break;
                case 4: hairColor = new Color(0.94f, 0.76f, 0.20f); break;
                case 5: hairColor = new Color(0.16f, 0.46f, 0.92f); break;
                case 6: hairColor = new Color(0.46f, 0.20f, 0.78f); break;
            }
        }

        public void BuildAccessories(
            Transform headRoot,
            Transform upperBodyPivot,
            Shader urpLit,
            Func<string, Transform, Vector3, Vector3, Material, GameObject> makePart,
            Func<Shader, Color, Color?, float, float, PbrSurfaceKind, Material> makeMat)
        {
            if (headRoot != null)
            {
                BuildHeadband(headRoot, urpLit, makePart, makeMat);
                BuildHat(headRoot, urpLit, makePart, makeMat);
                BuildFaceAccessory(headRoot, urpLit, makePart, makeMat);
            }
            if (upperBodyPivot != null)
            {
                BuildBackAccessory(upperBodyPivot, urpLit, makePart, makeMat);
            }
        }

        private void BuildHeadband(
            Transform headRoot,
            Shader urpLit,
            Func<string, Transform, Vector3, Vector3, Material, GameObject> makePart,
            Func<Shader, Color, Color?, float, float, PbrSurfaceKind, Material> makeMat)
        {
            if (HeadbandIndex <= 0) return;

            Color bandCol;
            Color? bandEm = null;
            Color plateCol = new Color(0.78f, 0.82f, 0.88f);
            switch (HeadbandIndex)
            {
                case 1: bandCol = new Color(0.78f, 0.10f, 0.10f); break; // Đỏ Ninja
                case 2: bandCol = new Color(0.10f, 0.10f, 0.13f); plateCol = new Color(0.94f, 0.76f, 0.22f); break; // Đen Vàng
                case 3: bandCol = new Color(0.12f, 0.68f, 0.96f); bandEm = new Color(0.12f, 0.55f, 0.85f); break; // Băng Lam
                default: bandCol = new Color(0.94f, 0.95f, 0.98f); plateCol = new Color(0.76f, 0.84f, 0.96f); break; // Trắng Kiếm Sĩ
            }

            Material bandMat = makeMat(urpLit, bandCol, bandEm, 0.05f, 0.14f, PbrSurfaceKind.WovenCloth);
            Material plateMat = makeMat(urpLit, plateCol, null, 0.85f, 0.65f, PbrSurfaceKind.ForgedMetal);

            // Dải băng đô ôm quanh trán (4 cạnh khớp sát đầu 0.48)
            float bandY = 0.165f;
            makePart("Headband_Front", headRoot, new Vector3(0f, bandY, 0.258f), new Vector3(0.535f, 0.088f, 0.036f), bandMat);
            makePart("Headband_Back", headRoot, new Vector3(0f, bandY, -0.255f), new Vector3(0.535f, 0.088f, 0.042f), bandMat);
            makePart("Headband_Left", headRoot, new Vector3(-0.262f, bandY, 0f), new Vector3(0.038f, 0.088f, 0.535f), bandMat);
            makePart("Headband_Right", headRoot, new Vector3(0.262f, bandY, 0f), new Vector3(0.038f, 0.088f, 0.535f), bandMat);

            // Tấm kim loại khắc biểu tượng phía trước trán (cho Băng Đô Ninja & Đen Vàng)
            if (HeadbandIndex == 1 || HeadbandIndex == 2)
            {
                makePart("Headband_Plate", headRoot, new Vector3(0f, bandY, 0.278f), new Vector3(0.25f, 0.072f, 0.022f), plateMat);
            }

            // Nút thắt + 2 dải dây rủ bay nhẹ sau gáy
            makePart("Headband_Knot", headRoot, new Vector3(0f, bandY, -0.285f), new Vector3(0.10f, 0.08f, 0.06f), bandMat);
            var tailL = makePart("Headband_TailL", headRoot, new Vector3(-0.07f, bandY - 0.16f, -0.34f), new Vector3(0.058f, 0.34f, 0.022f), bandMat);
            tailL.transform.localRotation = Quaternion.Euler(22f, 0f, -14f);
            var tailR = makePart("Headband_TailR", headRoot, new Vector3(0.07f, bandY - 0.14f, -0.33f), new Vector3(0.058f, 0.30f, 0.022f), bandMat);
            tailR.transform.localRotation = Quaternion.Euler(18f, 0f, 16f);
        }

        private void BuildHat(
            Transform headRoot,
            Shader urpLit,
            Func<string, Transform, Vector3, Vector3, Material, GameObject> makePart,
            Func<Shader, Color, Color?, float, float, PbrSurfaceKind, Material> makeMat)
        {
            if (HatIndex <= 0) return;

            var hatRoot = new GameObject("WardrobeHatRoot").transform;
            hatRoot.SetParent(headRoot, false);
            hatRoot.localPosition = new Vector3(0f, 0.29f, 0f);

            switch (HatIndex)
            {
                case 1: // Nón Lá Kiếm Khách (Samurai Ronin)
                {
                    Material strawMat = makeMat(urpLit, new Color(0.84f, 0.70f, 0.40f), null, 0.02f, 0.12f, PbrSurfaceKind.OrganicBark);
                    Material rimMat = makeMat(urpLit, new Color(0.45f, 0.26f, 0.12f), null, 0.04f, 0.14f, PbrSurfaceKind.OrganicBark);
                    Material cordMat = makeMat(urpLit, new Color(0.82f, 0.14f, 0.12f), null, 0.05f, 0.15f, PbrSurfaceKind.WovenCloth);

                    makePart("RoninBrimBase", hatRoot, new Vector3(0f, 0.02f, 0f), new Vector3(1.16f, 0.05f, 1.16f), rimMat);
                    makePart("RoninTier1", hatRoot, new Vector3(0f, 0.07f, 0f), new Vector3(0.96f, 0.06f, 0.96f), strawMat);
                    makePart("RoninTier2", hatRoot, new Vector3(0f, 0.13f, 0f), new Vector3(0.68f, 0.07f, 0.68f), strawMat);
                    makePart("RoninTier3", hatRoot, new Vector3(0f, 0.19f, 0f), new Vector3(0.40f, 0.07f, 0.40f), strawMat);
                    makePart("RoninTop", hatRoot, new Vector3(0f, 0.25f, 0f), new Vector3(0.18f, 0.07f, 0.18f), rimMat);
                    makePart("RoninBand", hatRoot, new Vector3(0f, 0.10f, 0f), new Vector3(0.74f, 0.035f, 0.74f), cordMat);
                    break;
                }
                case 2: // Vương Miện Hoàng Kim
                {
                    Material goldMat = makeMat(urpLit, new Color(0.96f, 0.78f, 0.18f), new Color(0.22f, 0.14f, 0.02f), 0.88f, 0.68f, PbrSurfaceKind.ForgedMetal);
                    Material rubyMat = makeMat(urpLit, new Color(1.0f, 0.12f, 0.16f), new Color(1.4f, 0.12f, 0.16f), 0.1f, 0.7f, PbrSurfaceKind.Auto);

                    makePart("CrownBaseF", hatRoot, new Vector3(0f, 0.05f, 0.24f), new Vector3(0.52f, 0.10f, 0.05f), goldMat);
                    makePart("CrownBaseB", hatRoot, new Vector3(0f, 0.05f, -0.24f), new Vector3(0.52f, 0.10f, 0.05f), goldMat);
                    makePart("CrownBaseL", hatRoot, new Vector3(-0.24f, 0.05f, 0f), new Vector3(0.05f, 0.10f, 0.52f), goldMat);
                    makePart("CrownBaseR", hatRoot, new Vector3(0.24f, 0.05f, 0f), new Vector3(0.05f, 0.10f, 0.52f), goldMat);

                    // 5 đỉnh vương miện + ngọc đỏ trung tâm
                    makePart("CrownPeakC", hatRoot, new Vector3(0f, 0.17f, 0.24f), new Vector3(0.10f, 0.18f, 0.05f), goldMat);
                    makePart("CrownPeakFL", hatRoot, new Vector3(-0.18f, 0.14f, 0.22f), new Vector3(0.08f, 0.12f, 0.05f), goldMat);
                    makePart("CrownPeakFR", hatRoot, new Vector3(0.18f, 0.14f, 0.22f), new Vector3(0.08f, 0.12f, 0.05f), goldMat);
                    makePart("CrownPeakBL", hatRoot, new Vector3(-0.22f, 0.13f, -0.16f), new Vector3(0.07f, 0.10f, 0.07f), goldMat);
                    makePart("CrownPeakBR", hatRoot, new Vector3(0.22f, 0.13f, -0.16f), new Vector3(0.07f, 0.10f, 0.07f), goldMat);
                    makePart("CrownGem", hatRoot, new Vector3(0f, 0.07f, 0.27f), new Vector3(0.08f, 0.08f, 0.03f), rubyMat);
                    break;
                }
                case 3: // Mũ Giáp Chiến Thần (có sừng & mào đỏ)
                {
                    Material steelMat = makeMat(urpLit, new Color(0.28f, 0.30f, 0.36f), null, 0.85f, 0.62f, PbrSurfaceKind.ForgedMetal);
                    Material goldMat = makeMat(urpLit, new Color(0.94f, 0.74f, 0.22f), null, 0.86f, 0.64f, PbrSurfaceKind.ForgedMetal);
                    Material plumeMat = makeMat(urpLit, new Color(0.86f, 0.10f, 0.12f), new Color(0.22f, 0.02f, 0.02f), 0.05f, 0.14f, PbrSurfaceKind.WovenCloth);

                    makePart("HelmDome", hatRoot, new Vector3(0f, 0.06f, -0.01f), new Vector3(0.56f, 0.18f, 0.56f), steelMat);
                    makePart("HelmVisorRim", hatRoot, new Vector3(0f, -0.02f, 0.27f), new Vector3(0.54f, 0.07f, 0.06f), goldMat);
                    makePart("HelmCheekL", hatRoot, new Vector3(-0.27f, -0.14f, 0.04f), new Vector3(0.06f, 0.26f, 0.28f), steelMat);
                    makePart("HelmCheekR", hatRoot, new Vector3(0.27f, -0.14f, 0.04f), new Vector3(0.06f, 0.26f, 0.28f), steelMat);
                    makePart("HelmCrest", hatRoot, new Vector3(0f, 0.21f, -0.04f), new Vector3(0.09f, 0.18f, 0.52f), plumeMat);
                    var hL = makePart("HelmHornL", hatRoot, new Vector3(-0.34f, 0.16f, 0.04f), new Vector3(0.08f, 0.28f, 0.08f), goldMat);
                    hL.transform.localRotation = Quaternion.Euler(10f, 0f, 34f);
                    var hR = makePart("HelmHornR", hatRoot, new Vector3(0.34f, 0.16f, 0.04f), new Vector3(0.08f, 0.28f, 0.08f), goldMat);
                    hR.transform.localRotation = Quaternion.Euler(10f, 0f, -34f);
                    break;
                }
                case 4: // Mũ Pháp Sư Hắc Ám (chóp nhọn viền vàng tím)
                {
                    Material darkCloth = makeMat(urpLit, new Color(0.14f, 0.08f, 0.24f), null, 0.04f, 0.12f, PbrSurfaceKind.WovenCloth);
                    Material goldBand = makeMat(urpLit, new Color(0.95f, 0.76f, 0.20f), new Color(0.22f, 0.15f, 0.03f), 0.82f, 0.60f, PbrSurfaceKind.ForgedMetal);

                    makePart("WizBrim", hatRoot, new Vector3(0f, 0.02f, 0f), new Vector3(0.98f, 0.05f, 0.98f), darkCloth);
                    makePart("WizBand", hatRoot, new Vector3(0f, 0.08f, 0f), new Vector3(0.56f, 0.07f, 0.56f), goldBand);
                    makePart("WizCone1", hatRoot, new Vector3(0f, 0.19f, -0.02f), new Vector3(0.46f, 0.18f, 0.46f), darkCloth);
                    var c2 = makePart("WizCone2", hatRoot, new Vector3(0f, 0.35f, -0.08f), new Vector3(0.30f, 0.20f, 0.30f), darkCloth);
                    c2.transform.localRotation = Quaternion.Euler(-16f, 0f, 0f);
                    var c3 = makePart("WizTip", hatRoot, new Vector3(0f, 0.49f, -0.17f), new Vector3(0.14f, 0.18f, 0.14f), darkCloth);
                    c3.transform.localRotation = Quaternion.Euler(-34f, 0f, 0f);
                    break;
                }
                case 5: // Mặt Nạ Hồ Ly đeo nghiêng trên đầu (phong cách Anime/Nhật Bản)
                {
                    Material whiteMask = makeMat(urpLit, new Color(0.96f, 0.94f, 0.90f), null, 0.05f, 0.22f, PbrSurfaceKind.RoughStone);
                    Material redMark = makeMat(urpLit, new Color(0.92f, 0.12f, 0.12f), new Color(0.25f, 0.02f, 0.02f), 0.05f, 0.20f, PbrSurfaceKind.WovenCloth);

                    var maskPivot = new GameObject("FoxMaskPivot").transform;
                    maskPivot.SetParent(hatRoot, false);
                    maskPivot.localPosition = new Vector3(0.18f, 0.05f, 0.18f);
                    maskPivot.localRotation = Quaternion.Euler(-22f, 32f, -18f);

                    makePart("FoxBase", maskPivot, Vector3.zero, new Vector3(0.30f, 0.30f, 0.06f), whiteMask);
                    makePart("FoxEarL", maskPivot, new Vector3(-0.10f, 0.20f, 0f), new Vector3(0.08f, 0.14f, 0.05f), whiteMask);
                    makePart("FoxEarR", maskPivot, new Vector3(0.10f, 0.20f, 0f), new Vector3(0.08f, 0.14f, 0.05f), whiteMask);
                    makePart("FoxEyeL", maskPivot, new Vector3(-0.07f, 0.02f, 0.035f), new Vector3(0.08f, 0.035f, 0.015f), redMark);
                    makePart("FoxEyeR", maskPivot, new Vector3(0.07f, 0.02f, 0.035f), new Vector3(0.08f, 0.035f, 0.015f), redMark);
                    makePart("FoxForehead", maskPivot, new Vector3(0f, 0.09f, 0.035f), new Vector3(0.06f, 0.06f, 0.015f), redMark);
                    break;
                }
            }
        }

        private void BuildFaceAccessory(
            Transform headRoot,
            Shader urpLit,
            Func<string, Transform, Vector3, Vector3, Material, GameObject> makePart,
            Func<Shader, Color, Color?, float, float, PbrSurfaceKind, Material> makeMat)
        {
            if (FaceIndex <= 0) return;

            switch (FaceIndex)
            {
                case 1: // Kính Râm Ngầu
                case 2: // Kính Mắt Đỏ Anime
                {
                    Material frameMat = makeMat(urpLit, new Color(0.10f, 0.10f, 0.12f), null, 0.78f, 0.62f, PbrSurfaceKind.ForgedMetal);
                    Material lensMat = (FaceIndex == 1)
                        ? makeMat(urpLit, new Color(0.04f, 0.05f, 0.08f), null, 0.45f, 0.85f, PbrSurfaceKind.Auto)
                        : makeMat(urpLit, new Color(0.95f, 0.10f, 0.14f), new Color(1.6f, 0.14f, 0.18f), 0.2f, 0.75f, PbrSurfaceKind.Auto);

                    float y = 0.042f;
                    makePart("GlassesBridge", headRoot, new Vector3(0f, y + 0.01f, 0.268f), new Vector3(0.10f, 0.024f, 0.024f), frameMat);
                    makePart("GlassesLensL", headRoot, new Vector3(-0.115f, y, 0.268f), new Vector3(0.16f, 0.095f, 0.026f), lensMat);
                    makePart("GlassesLensR", headRoot, new Vector3(0.115f, y, 0.268f), new Vector3(0.16f, 0.095f, 0.026f), lensMat);
                    makePart("GlassesArmL", headRoot, new Vector3(-0.252f, y + 0.01f, 0.06f), new Vector3(0.024f, 0.024f, 0.42f), frameMat);
                    makePart("GlassesArmR", headRoot, new Vector3(0.252f, y + 0.01f, 0.06f), new Vector3(0.024f, 0.024f, 0.42f), frameMat);
                    break;
                }
                case 3: // Khăn Che Mặt Ninja
                {
                    Material maskMat = makeMat(urpLit, new Color(0.10f, 0.11f, 0.15f), null, 0.04f, 0.12f, PbrSurfaceKind.WovenCloth);
                    makePart("NinjaMaskFront", headRoot, new Vector3(0f, -0.105f, 0.256f), new Vector3(0.51f, 0.22f, 0.045f), maskMat);
                    makePart("NinjaMaskL", headRoot, new Vector3(-0.252f, -0.105f, 0.04f), new Vector3(0.036f, 0.20f, 0.44f), maskMat);
                    makePart("NinjaMaskR", headRoot, new Vector3(0.252f, -0.105f, 0.04f), new Vector3(0.036f, 0.20f, 0.44f), maskMat);
                    break;
                }
            }
        }

        private void BuildBackAccessory(
            Transform upperBodyPivot,
            Shader urpLit,
            Func<string, Transform, Vector3, Vector3, Material, GameObject> makePart,
            Func<Shader, Color, Color?, float, float, PbrSurfaceKind, Material> makeMat)
        {
            if (BackIndex <= 0) return;

            var backRoot = new GameObject("WardrobeBackRoot").transform;
            backRoot.SetParent(upperBodyPivot, false);
            backRoot.localPosition = new Vector3(0f, 0.34f, -0.26f);

            switch (BackIndex)
            {
                case 1: // Áo Choàng Đỏ Chiến Thần
                case 2: // Áo Choàng Đen Viền Vàng
                {
                    Color capeCol = (BackIndex == 1) ? new Color(0.76f, 0.09f, 0.09f) : new Color(0.10f, 0.10f, 0.14f);
                    Color trimCol = (BackIndex == 1) ? new Color(0.95f, 0.76f, 0.20f) : new Color(0.96f, 0.78f, 0.22f);
                    Material capeMat = makeMat(urpLit, capeCol, null, 0.04f, 0.12f, PbrSurfaceKind.WovenCloth);
                    Material trimMat = makeMat(urpLit, trimCol, null, 0.82f, 0.62f, PbrSurfaceKind.ForgedMetal);

                    var cape = makePart("WardrobeCapeMain", backRoot, new Vector3(0f, -0.18f, -0.06f), new Vector3(0.74f, 1.18f, 0.055f), capeMat);
                    cape.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
                    makePart("WardrobeCapeCollar", backRoot, new Vector3(0f, 0.36f, 0.02f), new Vector3(0.78f, 0.12f, 0.18f), trimMat);
                    var hem = makePart("WardrobeCapeHem", backRoot, new Vector3(0f, -0.74f, -0.14f), new Vector3(0.76f, 0.08f, 0.065f), trimMat);
                    hem.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
                    break;
                }
                case 3: // Cánh Thiên Thần Trắng
                case 4: // Cánh Ác Quỷ Hắc Ám
                {
                    bool angel = (BackIndex == 3);
                    Material wingMain = angel
                        ? makeMat(urpLit, new Color(0.96f, 0.97f, 1.0f), new Color(0.32f, 0.38f, 0.50f), 0.05f, 0.20f, PbrSurfaceKind.WovenCloth)
                        : makeMat(urpLit, new Color(0.14f, 0.06f, 0.18f), new Color(0.24f, 0.04f, 0.30f), 0.20f, 0.32f, PbrSurfaceKind.DragonScale);
                    Material wingEdge = angel
                        ? makeMat(urpLit, new Color(1.0f, 0.88f, 0.42f), new Color(0.55f, 0.40f, 0.10f), 0.75f, 0.60f, PbrSurfaceKind.ForgedMetal)
                        : makeMat(urpLit, new Color(0.88f, 0.12f, 0.18f), new Color(1.2f, 0.12f, 0.18f), 0.35f, 0.45f, PbrSurfaceKind.Auto);

                    for (int side = -1; side <= 1; side += 2)
                    {
                        var wPivot = new GameObject(side < 0 ? "WingL" : "WingR").transform;
                        wPivot.SetParent(backRoot, false);
                        wPivot.localPosition = new Vector3(side * 0.18f, 0.18f, -0.05f);
                        wPivot.localRotation = Quaternion.Euler(6f, side * -26f, side * -12f);

                        makePart("WingUpper", wPivot, new Vector3(side * 0.55f, 0.18f, 0f), new Vector3(1.10f, 0.22f, 0.07f), wingEdge);
                        makePart("WingMid", wPivot, new Vector3(side * 0.62f, -0.04f, 0f), new Vector3(1.20f, 0.30f, 0.06f), wingMain);
                        makePart("WingLower", wPivot, new Vector3(side * 0.44f, -0.30f, 0f), new Vector3(0.84f, 0.26f, 0.05f), wingMain);
                    }
                    break;
                }
                case 5: // Vòng Hào Quang Thần Thánh sau lưng
                {
                    Material haloMat = makeMat(urpLit, new Color(1.0f, 0.86f, 0.24f), new Color(2.4f, 1.65f, 0.24f), 0.8f, 0.7f, PbrSurfaceKind.Auto);
                    var haloRoot = new GameObject("BackDivineHalo").transform;
                    haloRoot.SetParent(backRoot, false);
                    haloRoot.localPosition = new Vector3(0f, 0.22f, -0.14f);
                    const int segs = 12;
                    for (int i = 0; i < segs; i++)
                    {
                        float ang = (i / (float)segs) * Mathf.PI * 2f;
                        var seg = makePart($"HaloSeg_{i}", haloRoot, new Vector3(Mathf.Cos(ang) * 0.72f, Mathf.Sin(ang) * 0.72f, 0f),
                            new Vector3(0.10f, 0.36f, 0.06f), haloMat);
                        seg.transform.localRotation = Quaternion.Euler(0f, 0f, ang * Mathf.Rad2Deg);
                    }
                    break;
                }
            }
        }
    }
}
