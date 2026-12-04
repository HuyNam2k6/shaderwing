using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shaderwing
{
    public enum RedItemKind
    {
        CrimsonDragonBlade = 0,     // Vũ khí Đỏ — Hệ Kiếm Thánh
        CrimsonDragonGauntlets = 1, // Vũ khí Đỏ — Hệ Tu La
        CrimsonDragonOrb = 2,       // Vũ khí Đỏ — Hệ Long Tộc
        CrimsonDragonArmor = 3,     // Giáp Đỏ — Chung 3 hệ
        CrimsonDragonWings = 4,     // Cánh Đỏ — Chung 3 hệ
        RedDiamond = 5,             // Kim Cương Đỏ Đột Phá (xếp chồng x1, x2, x3...)
        CrimsonDragonPants = 6,     // Quần Đỏ — Chung 3 hệ
        CrimsonDragonBoots = 7      // Giày Đỏ — Chung 3 hệ
    }

    public enum GearRarity
    {
        Red = 0,    // Mặc định = 0 để tương thích 100% file save Đồ Đỏ cũ! (Thần Thoại — 100%)
        Green = 1,  // Phẩm Xanh Lá (Thanh Phong — 22%)
        Blue = 2,   // Phẩm Xanh Dương (Băng Lam — 42%)
        Purple = 3, // Phẩm Tím (Tử Hư — 62%)
        Orange = 4  // Phẩm Cam (Hoàng Kim — 80%)
    }

    public enum RedEquipSlot
    {
        None = 0,
        Weapon = 1,
        Armor = 2,
        Wings = 3,
        Pants = 4,
        Boots = 5
    }

    [Serializable]
    public class RedItemInstance
    {
        public string uid;
        public RedItemKind kind;
        public GearRarity rarity;  // Red (0), Green (1), Blue (2), Purple (3), Orange (4)
        public int styleVariant;   // 0 = Kiểu dáng 1, 1 = Kiểu dáng 2 (10 bộ trang phục khác biệt theo 5 bậc màu!)
        public int stars;          // 0..5 (Đột phá sao bằng Kim Cương Đỏ)
        public int enhanceLevel;   // 0..15 (Cường hóa bằng Xu Vàng — tương thích ngược 100% JSON save cũ!)
        public bool isTradeable = true;

        // Chỉ số Random cao/thấp cho từng món Đồ Đỏ (auto cao vượt trội đồ thường!)
        public int rolledAtk;
        public int rolledArmor;
        public int rolledHp;
        public int rolledEnergy;
        public int rolledCritChancePct;
        public int rolledCritDamagePct;
    }

    /// <summary>
    /// Cấu trúc gói Giao Dịch (Trade Offer) sẵn sàng cho cả Chợ Offline hiện tại lẫn Multiplayer 1-1 sau này.
    /// </summary>
    [Serializable]
    public class TradeOfferData
    {
        public string sellerId;
        public string buyerId;
        public string itemUid;
        public int goldPrice;
        public int redDiamondPrice;
        public bool sellerLocked;
        public bool buyerLocked;
    }

    /// <summary>
    /// Quản lý Kho Đồ Đỏ (hỗ trợ sở hữu nhiều món trùng / đồ hệ khác để Trao Đổi & Bán),
    /// Kim Cương Đỏ xếp chồng (x1, x2, x3...), Đột Phá Cảnh Giới & Đột Phá Sao Trang Bị.
    /// </summary>
    public static class RedLootInventory
    {
        public const int MaxItemStars = 5;
        public const int MaxEnhanceLevel = 15;
        public const int MaxBreakthroughRealm = 10;
        public const int MaxInventoryCapacity = 120;

        private static readonly int[] EnhanceBaseGoldCosts =
        {
            400, 650, 1000, 1500, 2300,
            3500, 5200, 7600, 11000, 15500,
            22000, 31000, 43000, 58000, 78000
        };

        private static readonly float[] EnhanceSuccessRates =
        {
            1.00f, 1.00f, 0.95f, 0.90f, 0.85f, // +1..+5: 100% -> 85%
            0.76f, 0.68f, 0.60f, 0.52f, 0.45f, // +6..+10: 76% -> 45%
            0.38f, 0.32f, 0.27f, 0.23f, 0.20f  // +11..+15: 38% -> 20%
        };

        private const string PrefInventoryJson = "Shaderwing_RedLootInv_v1";
        private const string PrefStarterVoxelGreen = "Shaderwing_StarterVoxelGreen_v1";

        [Serializable]
        private class SavePayload
        {
            public int redDiamondCount;
            public int breakthroughRealm;
            public string equippedBladeUid;
            public string equippedGauntletsUid;
            public string equippedOrbUid;
            public string equippedArmorUid;
            public string equippedWingsUid;
            public string equippedPantsUid;
            public string equippedBootsUid;
            public List<RedItemInstance> items = new List<RedItemInstance>();
        }

        private static bool _loaded;
        private static SavePayload _data = new SavePayload();
        private static readonly Dictionary<string, Texture2D> _iconCache = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Texture2D> _rarityIconCache = new Dictionary<string, Texture2D>();

        private static bool _sfxResolved;
        private static Action _sfxEnhanceSuccess;
        private static Action _sfxEnhanceFail;
        private static Action _sfxUiClick;

        public static int ChangeVersion { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _loaded = false;
            _data = new SavePayload();
            _iconCache.Clear();
            _rarityIconCache.Clear();
            _sfxResolved = false;
            _sfxEnhanceSuccess = null;
            _sfxEnhanceFail = null;
            _sfxUiClick = null;
            ChangeVersion = 0;
        }

        private static void EnsureSfxDelegates()
        {
            if (_sfxResolved) return;
            _sfxResolved = true;
            try
            {
                var t = typeof(ProceduralSfxManager);
                var mOk = t.GetMethod("PlayEnhanceSuccess", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (mOk != null) _sfxEnhanceSuccess = (Action)Delegate.CreateDelegate(typeof(Action), mOk, false);
                var mFail = t.GetMethod("PlayEnhanceFail", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (mFail != null) _sfxEnhanceFail = (Action)Delegate.CreateDelegate(typeof(Action), mFail, false);
                var mClick = t.GetMethod("PlayUiClick", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (mClick != null) _sfxUiClick = (Action)Delegate.CreateDelegate(typeof(Action), mClick, false);
            }
            catch { }
        }

        public static void PlayEnhanceSuccessSfx()
        {
            EnsureSfxDelegates();
            if (_sfxEnhanceSuccess != null) _sfxEnhanceSuccess();
            else ProceduralSfxManager.PlayRedLootDrop();
        }

        public static void PlayEnhanceFailSfx()
        {
            EnsureSfxDelegates();
            if (_sfxEnhanceFail != null) _sfxEnhanceFail();
            else ProceduralSfxManager.PlayPunchImpact(false);
        }

        public static void PlayUiClickSfx()
        {
            EnsureSfxDelegates();
            if (_sfxUiClick != null) _sfxUiClick();
            else ProceduralSfxManager.PlayCritHit();
        }

        public static int RedDiamondCount { get { EnsureLoaded(); return _data.redDiamondCount; } }
        public static int BreakthroughRealm { get { EnsureLoaded(); return _data.breakthroughRealm; } }
        public static List<RedItemInstance> Items { get { EnsureLoaded(); return _data.items; } }

        // Hệ số nhân tổng sức mạnh từ Đột Phá Cảnh Giới (mỗi bậc +22% Công, +18% HP/Giáp mượt mà)
        public static float RealmAttackMultiplier { get { EnsureLoaded(); return 1f + _data.breakthroughRealm * 0.22f; } }
        public static float RealmHpArmorMultiplier { get { EnsureLoaded(); return 1f + _data.breakthroughRealm * 0.18f; } }

        public static readonly string[] RealmNamesVi =
        {
            "Phàm Nhân", "Luyện Khí", "Trúc Cơ", "Kim Đan", "Nguyên Anh",
            "Hóa Thần", "Luyện Hư", "Hợp Thể", "Đại Thừa", "Võ Thánh", "Long Thần"
        };

        public static readonly string[] RealmNamesEn =
        {
            "Mortal", "Qi Refining", "Foundation", "Golden Core", "Nascent Soul",
            "Soul Formation", "Void Refining", "Body Integration", "Mahayana", "Martial Saint", "Dragon Sovereign"
        };

        public static string GetRealmName(int realm)
        {
            int idx = Mathf.Clamp(realm, 0, RealmNamesVi.Length - 1);
            return GameSettingsManager.L(RealmNamesVi[idx], RealmNamesEn[idx]);
        }

        public static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            string json = PlayerPrefs.GetString(PrefInventoryJson, "");
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    var parsed = JsonUtility.FromJson<SavePayload>(json);
                    if (parsed != null)
                    {
                        _data = parsed;
                        if (_data.items == null) _data.items = new List<RedItemInstance>();
                    }
                }
                catch
                {
                    _data = new SavePayload();
                }
            }

            // Tự động roll chỉ số random chuẩn cho những món Đồ Đỏ cũ chưa có chỉ số random & chuẩn hóa cấp sao/cường hóa
            bool anyMigrated = false;
            for (int i = 0; i < _data.items.Count; i++)
            {
                var cur = _data.items[i];
                if (cur == null) continue;
                int clampedStars = Mathf.Clamp(cur.stars, 0, MaxItemStars);
                int clampedEnh = Mathf.Clamp(cur.enhanceLevel, 0, MaxEnhanceLevel);
                if (clampedStars != cur.stars || clampedEnh != cur.enhanceLevel)
                {
                    cur.stars = clampedStars;
                    cur.enhanceLevel = clampedEnh;
                    anyMigrated = true;
                }
                if (RollStatsIfMissing(cur))
                    anyMigrated = true;
            }
            if (anyMigrated) Save();

            // Khôi phục Bộ Giáp Rồng Đỏ gốc & cấp sẵn 5 Bộ Trang Phục Voxel Mới vào kho đồ (chạy 1 lần)
            RestoreDragonSetAndGrantVoxelOutfitsOnce();
            ChangeVersion++;
        }

        private static void RestoreDragonSetAndGrantVoxelOutfitsOnce()
        {
            if (PlayerPrefs.GetInt(PrefStarterVoxelGreen, 0) == 1) return;
            PlayerPrefs.SetInt(PrefStarterVoxelGreen, 1);

            // Tân thủ khởi đầu: tặng duy nhất 1 Bộ Trang Phục Voxel Xanh Lá (Áo + Quần + Giày) nếu kho trống
            // để người chơi trải nghiệm Tủ Đồ Voxel mà không phá hỏng mạch cày đồ Xanh -> Tím -> Cam -> Đỏ!
            if (_data.items.Count == 0)
            {
                AddEquipmentInternalNoSave(RedItemKind.CrimsonDragonArmor, GearRarity.Green, 1);
                AddEquipmentInternalNoSave(RedItemKind.CrimsonDragonPants, GearRarity.Green, 1);
                AddEquipmentInternalNoSave(RedItemKind.CrimsonDragonBoots, GearRarity.Green, 1);
                Save();
            }
            else
            {
                PlayerPrefs.Save();
            }
        }

        private static RedItemInstance AddEquipmentInternalNoSave(RedItemKind kind, GearRarity rarity, int styleVariant)
        {
            var inst = new RedItemInstance
            {
                uid = Guid.NewGuid().ToString("N").Substring(0, 10),
                kind = kind,
                rarity = rarity,
                styleVariant = Mathf.Clamp(styleVariant, 0, 1),
                stars = 0,
                isTradeable = true
            };
            RollStatsIfMissing(inst);
            _data.items.Add(inst);
            return inst;
        }

        private static bool RollStatsIfMissing(RedItemInstance item)
        {
            if (item == null) return false;
            switch (item.kind)
            {
                case RedItemKind.CrimsonDragonBlade:
                case RedItemKind.CrimsonDragonGauntlets:
                case RedItemKind.CrimsonDragonOrb:
                    if (item.rolledAtk < 360 || item.rolledAtk > 480)
                    {
                        item.rolledAtk = UnityEngine.Random.Range(360, 481);
                        item.rolledCritChancePct = UnityEngine.Random.Range(8, 13);
                        item.rolledArmor = 0;
                        item.rolledHp = 0;
                        item.rolledEnergy = 0;
                        item.rolledCritDamagePct = 0;
                        return true;
                    }
                    return false;

                case RedItemKind.CrimsonDragonArmor:
                    if (item.rolledArmor < 320 || item.rolledArmor > 440)
                    {
                        item.rolledArmor = UnityEngine.Random.Range(320, 441);
                        item.rolledAtk = 0;
                        item.rolledHp = 0;
                        item.rolledEnergy = 0;
                        item.rolledCritChancePct = 0;
                        item.rolledCritDamagePct = 0;
                        return true;
                    }
                    return false;

                case RedItemKind.CrimsonDragonPants:
                    if (item.rolledHp < 1600 || item.rolledHp > 2200)
                    {
                        item.rolledHp = UnityEngine.Random.Range(1600, 2201);
                        item.rolledAtk = 0;
                        item.rolledArmor = 0;
                        item.rolledEnergy = 0;
                        item.rolledCritChancePct = 0;
                        item.rolledCritDamagePct = 0;
                        return true;
                    }
                    return false;

                case RedItemKind.CrimsonDragonBoots:
                    if (item.rolledEnergy < 280 || item.rolledEnergy > 400)
                    {
                        item.rolledEnergy = UnityEngine.Random.Range(280, 401);
                        item.rolledAtk = 0;
                        item.rolledArmor = 0;
                        item.rolledHp = 0;
                        item.rolledCritChancePct = 0;
                        item.rolledCritDamagePct = 0;
                        return true;
                    }
                    return false;

                case RedItemKind.CrimsonDragonWings:
                    if (item.rolledCritChancePct < 10 || item.rolledCritChancePct > 18 || item.rolledCritDamagePct < 40 || item.rolledCritDamagePct > 65)
                    {
                        item.rolledCritChancePct = UnityEngine.Random.Range(10, 19);
                        item.rolledCritDamagePct = UnityEngine.Random.Range(40, 66);
                        item.rolledAtk = 0;
                        item.rolledArmor = 0;
                        item.rolledHp = 0;
                        item.rolledEnergy = 0;
                        return true;
                    }
                    return false;

                default:
                    return false;
            }
        }

        public static void Save()
        {
            EnsureLoaded();
            ChangeVersion++;
            try
            {
                PlayerPrefs.SetString(PrefInventoryJson, JsonUtility.ToJson(_data));
                PlayerPrefs.Save();
            }
            catch { }
        }

        public static Texture2D GetIcon(RedItemKind kind)
        {
            return GetIcon(kind, GearRarity.Red, 0);
        }

        /// <summary>
        /// Trả về Icon trang bị chuẩn theo 10 bộ trang phục trong ảnh mẫu (Resources/LootIcons/Outfits/)
        /// cho Áo / Quần / Giày, hoặc chuyển tông màu Hue-Shift sắc nét cho Vũ Khí / Cánh.
        /// </summary>
        public static Texture2D GetIcon(RedItemKind kind, GearRarity rarity, int styleVariant = 0)
        {
            // Với 5 bộ trang phục Voxel mới (styleVariant == 1): nạp thẳng 15 icon 512x512 trong suốt từ bản Preview!
            if (styleVariant == 1)
            {
                string slotTag = kind == RedItemKind.CrimsonDragonArmor ? "armor"
                               : (kind == RedItemKind.CrimsonDragonPants ? "pants"
                               : (kind == RedItemKind.CrimsonDragonBoots ? "boots" : null));
                if (slotTag != null)
                {
                    string rarTag = rarity switch
                    {
                        GearRarity.Green => "green",
                        GearRarity.Blue => "blue",
                        GearRarity.Purple => "purple",
                        GearRarity.Orange => "orange",
                        _ => "red"
                    };
                    Texture2D voxelTex = LoadCachedIcon($"VoxelOutfits/voxel_{rarTag}_{slotTag}");
                    if (voxelTex != null) return voxelTex;
                }
            }

            string resName;
            switch (kind)
            {
                case RedItemKind.CrimsonDragonBlade: resName = "crimson_dragon_blade"; break;
                case RedItemKind.CrimsonDragonGauntlets: resName = "crimson_dragon_gauntlets"; break;
                case RedItemKind.CrimsonDragonOrb: resName = "crimson_dragon_staff"; break;
                case RedItemKind.CrimsonDragonArmor: resName = "crimson_dragon_armor"; break;
                case RedItemKind.CrimsonDragonWings: resName = "crimson_dragon_wings"; break;
                case RedItemKind.CrimsonDragonPants: resName = "crimson_dragon_pants"; break;
                case RedItemKind.CrimsonDragonBoots: resName = "crimson_dragon_boots"; break;
                default: resName = "crimson_dragon_orb"; break;
            }
            Texture2D baseTex = LoadCachedIcon(resName);
            if (baseTex == null || rarity == GearRarity.Red || kind == RedItemKind.RedDiamond)
                return baseTex;

            string key = resName + "_" + (int)rarity;
            if (_rarityIconCache.TryGetValue(key, out Texture2D cached) && cached != null)
                return cached;

            Texture2D recolored = BuildRarityRecoloredIcon(baseTex, rarity);
            _rarityIconCache[key] = recolored != null ? recolored : baseTex;
            return _rarityIconCache[key];
        }

        private static Texture2D BuildRarityRecoloredIcon(Texture2D src, GearRarity rarity)
        {
            if (src == null) return null;
            int w = src.width;
            int h = src.height;
            if (w <= 0 || h <= 0) return src;

            // Đọc an toàn qua RenderTexture tạm (không phụ thuộc cờ isReadable của Asset)
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture prev = RenderTexture.active;
            Texture2D dst = null;
            try
            {
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                dst = new Texture2D(w, h, TextureFormat.RGBA32, false);
                dst.hideFlags = HideFlags.DontSave;
                dst.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                dst.wrapMode = TextureWrapMode.Clamp;
                dst.filterMode = FilterMode.Bilinear;

                Color32[] pixels = dst.GetPixels32();
                float targetHue;
                float satMul;
                float valMul;
                switch (rarity)
                {
                    case GearRarity.Green:  targetHue = 0.36f; satMul = 1.05f; valMul = 1.06f; break; // Xanh ngọc lục
                    case GearRarity.Blue:   targetHue = 0.56f; satMul = 1.12f; valMul = 1.10f; break; // Xanh băng lam
                    case GearRarity.Purple: targetHue = 0.77f; satMul = 1.15f; valMul = 1.08f; break; // Tím tử hư
                    case GearRarity.Orange: targetHue = 0.105f; satMul = 1.18f; valMul = 1.15f; break; // Hoàng kim cam rực
                    default:                targetHue = 0.0f;  satMul = 1.0f;  valMul = 1.0f;  break;
                }

                for (int i = 0; i < pixels.Length; i++)
                {
                    Color32 c32 = pixels[i];
                    if (c32.a < 8) continue;

                    Color c = c32;
                    Color.RGBToHSV(c, out float hh, out float ss, out float vv);

                    // Chỉ chuyển sắc tố vùng màu đỏ/cam/vàng rực (giữ nguyên phần kim loại tối/trắng bạc sang trọng)
                    if (ss > 0.18f)
                    {
                        bool isWarm = (hh < 0.17f || hh > 0.86f);
                        if (isWarm)
                        {
                            float newH = targetHue;
                            // Với bậc Cam Hoàng Kim, đẩy vùng vàng sáng lên vàng kim rực rỡ
                            if (rarity == GearRarity.Orange && hh > 0.08f && hh < 0.17f)
                                newH = Mathf.Lerp(0.11f, 0.145f, (hh - 0.08f) / 0.09f);
                            // Với bậc Xanh Dương/Tím, giữ ánh kim vàng nhẹ thành ánh bạc/băng tinh tế
                            else if (rarity == GearRarity.Blue && hh > 0.09f && hh < 0.17f)
                                newH = 0.53f;
                            else if (rarity == GearRarity.Green && hh > 0.09f && hh < 0.17f)
                                newH = 0.14f; // Giữ viền vàng đồng cho bộ Xanh Lá giống ảnh mẫu!
                            else if (rarity == GearRarity.Purple && hh > 0.09f && hh < 0.17f)
                                newH = 0.125f; // Giữ viền vàng kim cho bộ Tím giống ảnh mẫu!

                            Color nc = Color.HSVToRGB(newH, Mathf.Clamp01(ss * satMul), Mathf.Clamp01(vv * valMul));
                            pixels[i] = new Color32(
                                (byte)Mathf.RoundToInt(nc.r * 255f),
                                (byte)Mathf.RoundToInt(nc.g * 255f),
                                (byte)Mathf.RoundToInt(nc.b * 255f),
                                c32.a);
                        }
                    }
                }

                dst.SetPixels32(pixels);
                dst.Apply(false, false);
            }
            catch
            {
                if (dst != null) UnityEngine.Object.Destroy(dst);
                dst = null;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
            return dst;
        }

        public static Texture2D GetGoldCoinIcon() => LoadCachedIcon("dragon_gold_coin");
        public static Texture2D GetBlueDiamondIcon() => LoadCachedIcon("blue_diamond");

        private static Texture2D LoadCachedIcon(string fileNameNoExt)
        {
            if (_iconCache.TryGetValue(fileNameNoExt, out Texture2D tex) && tex != null)
                return tex;
            tex = Resources.Load<Texture2D>("LootIcons/" + fileNameNoExt);
            _iconCache[fileNameNoExt] = tex;
            return tex;
        }

        public static RedEquipSlot GetSlot(RedItemKind kind)
        {
            switch (kind)
            {
                case RedItemKind.CrimsonDragonBlade:
                case RedItemKind.CrimsonDragonGauntlets:
                case RedItemKind.CrimsonDragonOrb:
                    return RedEquipSlot.Weapon;
                case RedItemKind.CrimsonDragonArmor:
                    return RedEquipSlot.Armor;
                case RedItemKind.CrimsonDragonWings:
                    return RedEquipSlot.Wings;
                case RedItemKind.CrimsonDragonPants:
                    return RedEquipSlot.Pants;
                case RedItemKind.CrimsonDragonBoots:
                    return RedEquipSlot.Boots;
                default:
                    return RedEquipSlot.None;
            }
        }

        public static string GetItemName(RedItemKind kind)
        {
            return GetItemName(kind, GearRarity.Red, 0);
        }

        public static string GetItemName(RedItemKind kind, GearRarity rarity, int styleVariant = 0)
        {
            if (kind == RedItemKind.RedDiamond)
                return GameSettingsManager.L("Xích Long Pháp Châu", "Crimson Dragon Orb");

            // === 5 BỘ TRANG PHỤC VOXEL MỚI (styleVariant == 1) ===
            if (styleVariant == 1)
            {
                if (rarity == GearRarity.Green)
                {
                    switch (kind)
                    {
                        case RedItemKind.CrimsonDragonArmor: return GameSettingsManager.L("Giáp Thanh Ngọc Phong Vệ", "Jade Wind Sentinel Armor");
                        case RedItemKind.CrimsonDragonPants: return GameSettingsManager.L("Quần Thanh Ngọc Phong Vệ", "Jade Wind Sentinel Greaves");
                        case RedItemKind.CrimsonDragonBoots: return GameSettingsManager.L("Ủng Thanh Ngọc Phong Vệ", "Jade Wind Sentinel Boots");
                    }
                }
                else if (rarity == GearRarity.Blue)
                {
                    switch (kind)
                    {
                        case RedItemKind.CrimsonDragonArmor: return GameSettingsManager.L("Áo Băng Tinh Kiếm Sĩ", "Glacier Astral Blade Coat");
                        case RedItemKind.CrimsonDragonPants: return GameSettingsManager.L("Quần Băng Tinh Kiếm Sĩ", "Glacier Astral Greaves");
                        case RedItemKind.CrimsonDragonBoots: return GameSettingsManager.L("Ủng Băng Tinh Kiếm Sĩ", "Glacier Astral Boots");
                    }
                }
                else if (rarity == GearRarity.Purple)
                {
                    switch (kind)
                    {
                        case RedItemKind.CrimsonDragonArmor: return GameSettingsManager.L("Áo Tinh Vân U Ảnh", "Starlight Phantom Coat");
                        case RedItemKind.CrimsonDragonPants: return GameSettingsManager.L("Quần Tinh Vân U Ảnh", "Starlight Phantom Greaves");
                        case RedItemKind.CrimsonDragonBoots: return GameSettingsManager.L("Ủng Tinh Vân U Ảnh", "Starlight Phantom Boots");
                    }
                }
                else if (rarity == GearRarity.Orange)
                {
                    switch (kind)
                    {
                        case RedItemKind.CrimsonDragonArmor: return GameSettingsManager.L("Chiến Bào Thái Dương Phượng", "Solar Phoenix Sovereign Armor");
                        case RedItemKind.CrimsonDragonPants: return GameSettingsManager.L("Quần Thái Dương Phượng", "Solar Phoenix Greaves");
                        case RedItemKind.CrimsonDragonBoots: return GameSettingsManager.L("Ủng Thái Dương Phượng", "Solar Phoenix Boots");
                    }
                }
                else
                {
                    switch (kind)
                    {
                        case RedItemKind.CrimsonDragonArmor: return GameSettingsManager.L("Giáp Anh Đào Tu La Tướng", "Sakura Ashura Shogun Armor");
                        case RedItemKind.CrimsonDragonPants: return GameSettingsManager.L("Quần Anh Đào Tu La Tướng", "Sakura Ashura Greaves");
                        case RedItemKind.CrimsonDragonBoots: return GameSettingsManager.L("Ủng Anh Đào Tu La Tướng", "Sakura Ashura Boots");
                    }
                }
            }

            // === BỘ GIÁP RỒNG GỐC (styleVariant == 0) ===
            switch (kind)
            {
                case RedItemKind.CrimsonDragonBlade: return GameSettingsManager.L("Huyết Long Kiếm", "Crimson Dragonblade");
                case RedItemKind.CrimsonDragonGauntlets: return GameSettingsManager.L("Huyết Long Quyền Giáp", "Crimson Dragon Gauntlets");
                case RedItemKind.CrimsonDragonOrb: return GameSettingsManager.L("Long Hỏa Pháp Trượng", "Dragonfire Staff");
                case RedItemKind.CrimsonDragonArmor: return GameSettingsManager.L("Long Giáp Xích Diễm", "Crimson Dragonscale Armor");
                case RedItemKind.CrimsonDragonWings: return GameSettingsManager.L("Cánh Xích Diễm Long", "Crimson Dragon Wings");
                case RedItemKind.CrimsonDragonPants: return GameSettingsManager.L("Long Khố Xích Diễm", "Crimson Dragon Greaves");
                case RedItemKind.CrimsonDragonBoots: return GameSettingsManager.L("Long Ngoa Xích Diễm", "Crimson Dragon Boots");
                default: return GameSettingsManager.L("Xích Long Pháp Châu", "Crimson Dragon Orb");
            }
        }

        public static string GetClassRequirementTag(RedItemKind kind)
        {
            switch (kind)
            {
                case RedItemKind.CrimsonDragonBlade: return GameSettingsManager.L("Hệ Kiếm Thánh", "Blade Saint");
                case RedItemKind.CrimsonDragonGauntlets: return GameSettingsManager.L("Hệ Tu La", "Asura");
                case RedItemKind.CrimsonDragonOrb: return GameSettingsManager.L("Hệ Long Tộc", "Dragonkin");
                case RedItemKind.CrimsonDragonArmor: return GameSettingsManager.L("320–440 Giáp", "320–440 DEF");
                case RedItemKind.CrimsonDragonPants: return "1.6K–2.2K HP";
                case RedItemKind.CrimsonDragonBoots: return GameSettingsManager.L("280–400 NN", "280–400 EN");
                case RedItemKind.CrimsonDragonWings: return GameSettingsManager.L("10–18% CM", "10–18% CRIT");
                default:
                    return GameSettingsManager.L("Đột Phá", "Breakthrough");
            }
        }

        public static string GetItemShortTag(RedItemInstance item)
        {
            if (item == null) return "";
            GetItemStatBonus(item, out float atk, out float armor, out float hp, out float energy, out float cc, out _);
            switch (item.kind)
            {
                case RedItemKind.CrimsonDragonBlade: return GameSettingsManager.L("Hệ Kiếm Thánh", "Blade Saint");
                case RedItemKind.CrimsonDragonGauntlets: return GameSettingsManager.L("Hệ Tu La", "Asura");
                case RedItemKind.CrimsonDragonOrb: return GameSettingsManager.L("Hệ Long Tộc", "Dragonkin");
                case RedItemKind.CrimsonDragonArmor: return $"+{Mathf.RoundToInt(armor):N0} {GameSettingsManager.L("Giáp", "DEF")}";
                case RedItemKind.CrimsonDragonPants: return $"+{Mathf.RoundToInt(hp):N0} HP";
                case RedItemKind.CrimsonDragonBoots: return $"+{Mathf.RoundToInt(energy):N0} {GameSettingsManager.L("NN", "EN")}";
                case RedItemKind.CrimsonDragonWings: return $"+{Mathf.RoundToInt(cc * 100f)}% {GameSettingsManager.L("CM", "CRIT")}";
                default: return GetClassRequirementTag(item.kind);
            }
        }

        public static bool CanClassEquip(RedItemKind kind, HeroClass heroClass)
        {
            switch (kind)
            {
                case RedItemKind.CrimsonDragonBlade: return heroClass == HeroClass.KiemThanh;
                case RedItemKind.CrimsonDragonGauntlets: return heroClass == HeroClass.TuLa;
                case RedItemKind.CrimsonDragonOrb: return heroClass == HeroClass.LongToc;
                case RedItemKind.CrimsonDragonArmor:
                case RedItemKind.CrimsonDragonWings:
                case RedItemKind.CrimsonDragonPants:
                case RedItemKind.CrimsonDragonBoots:
                    return true;
                default:
                    return false;
            }
        }

        public static void AddRedDiamonds(int amount)
        {
            EnsureLoaded();
            if (amount <= 0) return;
            _data.redDiamondCount += amount;
            Save();
        }

        public static Color GetRarityColor(GearRarity rarity)
        {
            return rarity switch
            {
                GearRarity.Green => new Color(0.24f, 0.90f, 0.42f),
                GearRarity.Blue => new Color(0.28f, 0.72f, 1.0f),
                GearRarity.Purple => new Color(0.76f, 0.36f, 1.0f),
                GearRarity.Orange => new Color(1.0f, 0.64f, 0.14f),
                _ => new Color(1.0f, 0.28f, 0.22f)
            };
        }

        public static string GetRarityTag(GearRarity rarity)
        {
            return rarity switch
            {
                GearRarity.Green => GameSettingsManager.L("Xanh Lá", "Green"),
                GearRarity.Blue => GameSettingsManager.L("Xanh Dương", "Blue"),
                GearRarity.Purple => GameSettingsManager.L("Tím", "Purple"),
                GearRarity.Orange => GameSettingsManager.L("Cam", "Orange"),
                _ => GameSettingsManager.L("Đồ Đỏ", "Crimson")
            };
        }

        public static float GetRarityStatScale(GearRarity rarity)
        {
            return rarity switch
            {
                GearRarity.Green => 0.12f,   // Xanh Lá: 12% của Đỏ (~45-58 Công/Giáp, ~200-265 HP)
                GearRarity.Blue => 0.24f,    // Xanh Dương: 24% của Đỏ (~85-115 Công/Giáp, ~385-530 HP)
                GearRarity.Purple => 0.42f,  // Tím: 42% của Đỏ (~150-200 Công/Giáp, ~670-925 HP)
                GearRarity.Orange => 0.68f,  // Cam: 68% của Đỏ (~245-325 Công/Giáp, ~1.1k-1.5k HP)
                _ => 1.0f                    // Đỏ: 100% sức mạnh Thần Thoại (~360-480 Công/Giáp, ~1.6k-2.2k HP)
            };
        }

        public static float GetRarityCritScale(GearRarity rarity)
        {
            return rarity switch
            {
                GearRarity.Green => 0.25f,
                GearRarity.Blue => 0.40f,
                GearRarity.Purple => 0.58f,
                GearRarity.Orange => 0.78f,
                _ => 1.0f
            };
        }

        public static float GetBootsBaseSpeedBonus(GearRarity rarity)
        {
            return rarity switch
            {
                GearRarity.Green => 0.08f,
                GearRarity.Blue => 0.11f,
                GearRarity.Purple => 0.14f,
                GearRarity.Orange => 0.16f,
                _ => 0.18f
            };
        }

        public static string GetItemDisplayName(RedItemInstance item)
        {
            if (item == null) return "";
            string baseName = GetItemName(item.kind, item.rarity, item.styleVariant);
            int enh = Mathf.Clamp(item.enhanceLevel, 0, MaxEnhanceLevel);
            return enh > 0 ? $"{baseName} +{enh}" : baseName;
        }

        public static RedItemInstance AddEquipment(RedItemKind kind, GearRarity rarity = GearRarity.Red, int styleVariant = -1)
        {
            EnsureLoaded();
            if (kind == RedItemKind.RedDiamond)
            {
                AddRedDiamonds(1);
                return null;
            }

            int chosenVariant = (styleVariant == 0 || styleVariant == 1) ? styleVariant : UnityEngine.Random.Range(0, 2);
            var inst = AddEquipmentInternalNoSave(kind, rarity, chosenVariant);
            Save();
            return inst;
        }

        public static bool IsEquipped(string uid)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(uid)) return false;
            return _data.equippedBladeUid == uid
                || _data.equippedGauntletsUid == uid
                || _data.equippedOrbUid == uid
                || _data.equippedArmorUid == uid
                || _data.equippedWingsUid == uid
                || _data.equippedPantsUid == uid
                || _data.equippedBootsUid == uid;
        }

        public static RedItemInstance FindByUid(string uid)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(uid)) return null;
            for (int i = 0; i < _data.items.Count; i++)
            {
                if (_data.items[i].uid == uid) return _data.items[i];
            }
            return null;
        }

        public static RedItemInstance GetEquippedWeaponForClass(HeroClass heroClass)
        {
            EnsureLoaded();
            switch (heroClass)
            {
                case HeroClass.KiemThanh: return FindByUid(_data.equippedBladeUid);
                case HeroClass.TuLa: return FindByUid(_data.equippedGauntletsUid);
                case HeroClass.LongToc: return FindByUid(_data.equippedOrbUid);
                default: return null;
            }
        }

        public static RedItemInstance GetEquippedArmor()
        {
            EnsureLoaded();
            return FindByUid(_data.equippedArmorUid);
        }

        public static RedItemInstance GetEquippedWings()
        {
            EnsureLoaded();
            return FindByUid(_data.equippedWingsUid);
        }

        public static RedItemInstance GetEquippedPants()
        {
            EnsureLoaded();
            return FindByUid(_data.equippedPantsUid);
        }

        public static RedItemInstance GetEquippedBoots()
        {
            EnsureLoaded();
            return FindByUid(_data.equippedBootsUid);
        }

        public static bool HasEquippedRedWeapon(HeroClass heroClass) => GetEquippedWeaponForClass(heroClass) != null;
        public static bool HasEquippedRedWings() => GetEquippedWings() != null;
        public static bool HasEquippedRedArmor() => GetEquippedArmor() != null;
        public static bool HasEquippedRedPants() => GetEquippedPants() != null;
        public static bool HasEquippedRedBoots() => GetEquippedBoots() != null;

        public static float EquippedBootsSpeedBonus
        {
            get
            {
                var boots = GetEquippedBoots();
                if (boots == null) return 0.05f; // Giày thường khởi đầu: +5% Tốc chạy
                int enhTier = Mathf.Clamp(boots.enhanceLevel, 0, MaxEnhanceLevel) / 5;
                return GetBootsBaseSpeedBonus(boots.rarity)
                    + Mathf.Clamp(boots.stars, 0, MaxItemStars) * 0.04f
                    + enhTier * 0.01f;
            }
        }

        public static void UnequipSlot(RedEquipSlot slot, HeroClass currentClass)
        {
            EnsureLoaded();
            if (slot == RedEquipSlot.Weapon)
            {
                if (currentClass == HeroClass.KiemThanh) _data.equippedBladeUid = "";
                else if (currentClass == HeroClass.TuLa) _data.equippedGauntletsUid = "";
                else if (currentClass == HeroClass.LongToc) _data.equippedOrbUid = "";
            }
            else if (slot == RedEquipSlot.Armor) _data.equippedArmorUid = "";
            else if (slot == RedEquipSlot.Wings) _data.equippedWingsUid = "";
            else if (slot == RedEquipSlot.Pants) _data.equippedPantsUid = "";
            else if (slot == RedEquipSlot.Boots) _data.equippedBootsUid = "";
            Save();
        }

        private static void GetCurrentSlotStats(RedEquipSlot slot, HeroClass heroClass, out float atk, out float armor, out float hp, out float energy, out float cc, out float cd)
        {
            atk = 0f; armor = 0f; hp = 0f; energy = 0f; cc = 0f; cd = 0f;
            if (slot == RedEquipSlot.Weapon)
            {
                var eq = GetEquippedWeaponForClass(heroClass);
                if (eq != null) GetItemStatBonus(eq, out atk, out armor, out hp, out energy, out cc, out cd);
                else { atk = 10f; cc = 0.05f; }
            }
            else if (slot == RedEquipSlot.Armor)
            {
                var eq = GetEquippedArmor();
                if (eq != null) GetItemStatBonus(eq, out atk, out armor, out hp, out energy, out cc, out cd);
                else { armor = 38f; }
            }
            else if (slot == RedEquipSlot.Pants)
            {
                var eq = GetEquippedPants();
                if (eq != null) GetItemStatBonus(eq, out atk, out armor, out hp, out energy, out cc, out cd);
                else { hp = 60f; }
            }
            else if (slot == RedEquipSlot.Boots)
            {
                var eq = GetEquippedBoots();
                if (eq != null) GetItemStatBonus(eq, out atk, out armor, out hp, out energy, out cc, out cd);
                else { armor = 10f; }
            }
            else if (slot == RedEquipSlot.Wings)
            {
                var eq = GetEquippedWings();
                if (eq != null) GetItemStatBonus(eq, out atk, out armor, out hp, out energy, out cc, out cd);
            }
        }

        private static string FormatDeltaPart(float delta, string label, bool isPercent = false)
        {
            int val = isPercent ? Mathf.RoundToInt(delta * 100f) : Mathf.RoundToInt(delta);
            if (val == 0) return "";
            string sign = val > 0 ? "+" : "";
            string arrow = val > 0 ? "▲" : "▼";
            return isPercent ? $"{sign}{val}% {label} {arrow}" : $"{sign}{val:N0} {label} {arrow}";
        }

        public static string BuildStatCompareText(float newAtk, float newArmor, float newHp, float newEnergy, float newCc, float newCd, RedEquipSlot slot, HeroClass heroClass, out bool isUpgrade)
        {
            GetCurrentSlotStats(slot, heroClass, out float curAtk, out float curArmor, out float curHp, out float curEnergy, out float curCc, out float curCd);
            float dAtk = newAtk - curAtk;
            float dArm = newArmor - curArmor;
            float dHp = newHp - curHp;
            float dEn = newEnergy - curEnergy;
            float dCc = newCc - curCc;
            float dCd = newCd - curCd;

            isUpgrade = (dAtk + dArm * 0.6f + dHp * 0.2f + dEn * 0.2f + dCc * 5000f + dCd * 2000f) > 0.01f;

            var parts = new List<string>(6);
            string p;
            if (!string.IsNullOrEmpty(p = FormatDeltaPart(dAtk, GameSettingsManager.L("Công", "ATK")))) parts.Add(p);
            if (!string.IsNullOrEmpty(p = FormatDeltaPart(dArm, GameSettingsManager.L("Giáp", "DEF")))) parts.Add(p);
            if (!string.IsNullOrEmpty(p = FormatDeltaPart(dHp, "HP"))) parts.Add(p);
            if (!string.IsNullOrEmpty(p = FormatDeltaPart(dEn, GameSettingsManager.L("Nội Năng", "Energy")))) parts.Add(p);
            if (!string.IsNullOrEmpty(p = FormatDeltaPart(dCc, GameSettingsManager.L("CM", "CRIT"), true))) parts.Add(p);
            if (!string.IsNullOrEmpty(p = FormatDeltaPart(dCd, GameSettingsManager.L("ST CM", "CDMG"), true))) parts.Add(p);

            if (parts.Count == 0)
                return GameSettingsManager.L("Chỉ số ngang món đang mặc", "Same stats as equipped");
            return $"{GameSettingsManager.L("So với đang mặc", "Vs Equipped")}: {string.Join(" • ", parts)}";
        }

        public static bool ToggleEquip(string uid, HeroClass currentClass)
        {
            EnsureLoaded();
            var item = FindByUid(uid);
            if (item == null) return false;
            if (!CanClassEquip(item.kind, currentClass)) return false;

            switch (item.kind)
            {
                case RedItemKind.CrimsonDragonBlade:
                    _data.equippedBladeUid = _data.equippedBladeUid == uid ? "" : uid;
                    break;
                case RedItemKind.CrimsonDragonGauntlets:
                    _data.equippedGauntletsUid = _data.equippedGauntletsUid == uid ? "" : uid;
                    break;
                case RedItemKind.CrimsonDragonOrb:
                    _data.equippedOrbUid = _data.equippedOrbUid == uid ? "" : uid;
                    break;
                case RedItemKind.CrimsonDragonArmor:
                    _data.equippedArmorUid = _data.equippedArmorUid == uid ? "" : uid;
                    break;
                case RedItemKind.CrimsonDragonWings:
                    _data.equippedWingsUid = _data.equippedWingsUid == uid ? "" : uid;
                    break;
                case RedItemKind.CrimsonDragonPants:
                    _data.equippedPantsUid = _data.equippedPantsUid == uid ? "" : uid;
                    break;
                case RedItemKind.CrimsonDragonBoots:
                    _data.equippedBootsUid = _data.equippedBootsUid == uid ? "" : uid;
                    break;
                default:
                    return false;
            }
            Save();
            return true;
        }

        /// <summary>
        /// Hệ số % chỉ số cộng thêm từ cấp cường hóa (+1..+15).
        /// Mỗi cấp tăng +6%, mốc đột phá +5 (+8%), +10 (+14%), +15 (+23%) tạo bước nhảy rõ rệt (tối đa +135% ở +15).
        /// </summary>
        public static float GetEnhanceBonusRatio(int enhanceLevel)
        {
            int lv = Mathf.Clamp(enhanceLevel, 0, MaxEnhanceLevel);
            if (lv <= 0) return 0f;
            float bonus = lv * 0.06f;
            if (lv >= 5) bonus += 0.08f;
            if (lv >= 10) bonus += 0.14f;
            if (lv >= 15) bonus += 0.23f;
            return bonus;
        }

        public static int GetEnhanceBonusPercent(int enhanceLevel)
        {
            return Mathf.RoundToInt(GetEnhanceBonusRatio(enhanceLevel) * 100f);
        }

        public static void GetItemStatBonus(RedItemInstance item, out float atk, out float armor, out float hp, out float energy, out float critChance, out float critDmg)
        {
            GetItemStatBonusAtEnhance(item, item != null ? item.enhanceLevel : 0, out atk, out armor, out hp, out energy, out critChance, out critDmg);
        }

        public static void GetItemStatBonusAtEnhance(RedItemInstance item, int targetEnhanceLevel, out float atk, out float armor, out float hp, out float energy, out float critChance, out float critDmg)
        {
            atk = 0f; armor = 0f; hp = 0f; energy = 0f; critChance = 0f; critDmg = 0f;
            if (item == null) return;
            if (RollStatsIfMissing(item)) Save();

            int s = Mathf.Clamp(item.stars, 0, MaxItemStars);
            int enh = Mathf.Clamp(targetEnhanceLevel, 0, MaxEnhanceLevel);
            float rarityScale = GetRarityStatScale(item.rarity);
            float critScale = GetRarityCritScale(item.rarity);
            float starMul = (1f + s * 0.15f) * rarityScale;
            float enhMul = 1f + GetEnhanceBonusRatio(enh);
            int enhMilestone = enh >= 15 ? 3 : (enh >= 10 ? 2 : (enh >= 5 ? 1 : 0));

            switch (item.kind)
            {
                case RedItemKind.CrimsonDragonBlade:
                case RedItemKind.CrimsonDragonGauntlets:
                case RedItemKind.CrimsonDragonOrb:
                    atk = Mathf.Round(item.rolledAtk * starMul * enhMul);
                    critChance = (item.rolledCritChancePct * critScale + s + enhMilestone) * 0.01f;
                    break;
                case RedItemKind.CrimsonDragonArmor:
                    armor = Mathf.Round(item.rolledArmor * starMul * enhMul);
                    break;
                case RedItemKind.CrimsonDragonPants:
                    hp = Mathf.Round(item.rolledHp * starMul * enhMul);
                    break;
                case RedItemKind.CrimsonDragonBoots:
                    energy = Mathf.Round(item.rolledEnergy * starMul * enhMul);
                    break;
                case RedItemKind.CrimsonDragonWings:
                    critChance = (item.rolledCritChancePct * critScale + s * 2 + enh * 0.4f + enhMilestone * 1.0f) * 0.01f;
                    critDmg = (item.rolledCritDamagePct * critScale + s * 8 + enh * 2.5f + enhMilestone * 5.0f) * 0.01f;
                    break;
            }
        }

        public static string GetItemStatSummary(RedItemInstance item)
        {
            GetItemStatBonus(item, out float atk, out float armor, out float hp, out float energy, out float cc, out float cd);
            var parts = new List<string>(5);
            if (atk > 0f) parts.Add($"+{Mathf.RoundToInt(atk):N0} {GameSettingsManager.L("Công", "ATK")}");
            if (armor > 0f) parts.Add($"+{Mathf.RoundToInt(armor):N0} {GameSettingsManager.L("Giáp", "DEF")}");
            if (hp > 0f) parts.Add($"+{Mathf.RoundToInt(hp):N0} HP");
            if (energy > 0f) parts.Add($"+{Mathf.RoundToInt(energy):N0} {GameSettingsManager.L("Nội Năng", "Energy")}");
            if (cc > 0f) parts.Add($"+{Mathf.RoundToInt(cc * 100f)}% {GameSettingsManager.L("Tỉ lệ CM", "CRIT")}");
            if (cd > 0f) parts.Add($"+{Mathf.RoundToInt(cd * 100f)}% {GameSettingsManager.L("ST CM", "CDMG")}");
            if (item != null && item.kind == RedItemKind.CrimsonDragonBoots)
            {
                int enhTier = Mathf.Clamp(item.enhanceLevel, 0, MaxEnhanceLevel) / 5;
                int spdPct = Mathf.RoundToInt((GetBootsBaseSpeedBonus(item.rarity) + Mathf.Clamp(item.stars, 0, MaxItemStars) * 0.04f + enhTier * 0.01f) * 100f);
                parts.Add($"+{spdPct}% {GameSettingsManager.L("Tốc chạy", "Speed")}");
            }
            return string.Join(" • ", parts);
        }

        private static void AccumulateEquippedSlot(RedItemInstance item, ref float bonusAtk, ref float bonusArmor, ref float bonusHp, ref float bonusEnergy, ref float bonusCritChance, ref float bonusCritDmg)
        {
            if (item == null) return;
            GetItemStatBonus(item, out float a, out float d, out float h, out float en, out float cc, out float cd);
            bonusAtk += a;
            bonusArmor += d;
            bonusHp += h;
            bonusEnergy += en;
            bonusCritChance += cc;
            bonusCritDmg += cd;
        }

        public static void ComputeEquippedBonuses(HeroClass heroClass, out float bonusAtk, out float bonusArmor, out float bonusHp, out float bonusEnergy, out float bonusCritChance, out float bonusCritDmg)
        {
            EnsureLoaded();
            bonusAtk = 0f;
            bonusArmor = 0f;
            bonusHp = 0f;
            bonusEnergy = 0f;
            bonusCritChance = 0f;
            bonusCritDmg = 0f;

            AccumulateEquippedSlot(GetEquippedWeaponForClass(heroClass), ref bonusAtk, ref bonusArmor, ref bonusHp, ref bonusEnergy, ref bonusCritChance, ref bonusCritDmg);
            AccumulateEquippedSlot(GetEquippedArmor(), ref bonusAtk, ref bonusArmor, ref bonusHp, ref bonusEnergy, ref bonusCritChance, ref bonusCritDmg);
            AccumulateEquippedSlot(GetEquippedWings(), ref bonusAtk, ref bonusArmor, ref bonusHp, ref bonusEnergy, ref bonusCritChance, ref bonusCritDmg);
            AccumulateEquippedSlot(GetEquippedPants(), ref bonusAtk, ref bonusArmor, ref bonusHp, ref bonusEnergy, ref bonusCritChance, ref bonusCritDmg);
            AccumulateEquippedSlot(GetEquippedBoots(), ref bonusAtk, ref bonusArmor, ref bonusHp, ref bonusEnergy, ref bonusCritChance, ref bonusCritDmg);
        }

        // === ĐỘT PHÁ CẢNH GIỚI (dùng Kim Cương Đỏ + Vàng) ===
        public static void GetRealmBreakthroughCost(out int diamondCost, out int goldCost)
        {
            EnsureLoaded();
            if (_data.breakthroughRealm >= MaxBreakthroughRealm)
            {
                diamondCost = -1;
                goldCost = -1;
                return;
            }
            diamondCost = 1 + _data.breakthroughRealm;
            goldCost = 5000 * (_data.breakthroughRealm + 1);
        }

        public static bool CanBreakthroughRealm(PlayerStats stats)
        {
            if (stats == null) return false;
            GetRealmBreakthroughCost(out int dc, out int gc);
            return dc > 0 && _data.redDiamondCount >= dc && stats.goldCoins >= gc;
        }

        public static bool TryBreakthroughRealm(PlayerStats stats)
        {
            if (!CanBreakthroughRealm(stats)) return false;
            GetRealmBreakthroughCost(out int dc, out int gc);
            _data.redDiamondCount -= dc;
            stats.goldCoins -= gc;
            _data.breakthroughRealm++;
            Save();
            stats.RecalculateDerivedStats(false);
            stats.SaveUpgrades();
            return true;
        }

        // === ĐỘT PHÁ SAO TRANG BỊ ĐỎ (★0 -> ★5 dùng Kim Cương Đỏ + Vàng) ===
        public static void GetStarUpgradeCost(RedItemInstance item, out int diamondCost, out int goldCost)
        {
            if (item == null || item.stars >= MaxItemStars)
            {
                diamondCost = -1;
                goldCost = -1;
                return;
            }
            diamondCost = 1 + item.stars;
            goldCost = 3500 * (item.stars + 1);
        }

        public static bool TryUpgradeItemStar(string uid, PlayerStats stats)
        {
            EnsureLoaded();
            var item = FindByUid(uid);
            if (item == null || stats == null) return false;
            GetStarUpgradeCost(item, out int dc, out int gc);
            if (dc <= 0 || _data.redDiamondCount < dc || stats.goldCoins < gc) return false;

            _data.redDiamondCount -= dc;
            stats.goldCoins -= gc;
            item.stars++;
            Save();
            stats.RecalculateDerivedStats(false);
            stats.SaveUpgrades();
            return true;
        }

        // === CƯỜNG HÓA TRANG BỊ (+1 -> +15 DÙNG XU VÀNG, AN TOÀN KHÔNG VỠ ĐỒ) ===
        public static int GetEnhanceGoldCost(int currentEnhanceLevel, GearRarity rarity)
        {
            if (currentEnhanceLevel < 0 || currentEnhanceLevel >= MaxEnhanceLevel)
                return 0;

            float rMul = rarity switch
            {
                GearRarity.Green => 0.35f,
                GearRarity.Blue => 0.55f,
                GearRarity.Purple => 0.85f,
                GearRarity.Orange => 1.20f,
                _ => 1.65f
            };
            int raw = Mathf.RoundToInt(EnhanceBaseGoldCosts[currentEnhanceLevel] * rMul);
            return Mathf.Max(100, ((raw + 25) / 50) * 50);
        }

        /// <summary>
        /// Tỉ lệ cường hóa thành công (0.0 .. 1.0): +1..+5 từ 100% -> 85%, giảm dần hợp lý tới 20% ở +15.
        /// </summary>
        public static float GetEnhanceSuccessChance(int currentEnhanceLevel)
        {
            if (currentEnhanceLevel < 0 || currentEnhanceLevel >= MaxEnhanceLevel)
                return 0f;
            return EnhanceSuccessRates[currentEnhanceLevel];
        }

        public static int GetEnhanceSuccessPercent(int currentEnhanceLevel)
        {
            return Mathf.RoundToInt(GetEnhanceSuccessChance(currentEnhanceLevel) * 100f);
        }

        public static bool TryEnhanceItem(string uid, PlayerStats stats, out bool upgraded, out string message)
        {
            EnsureLoaded();
            upgraded = false;
            var item = FindByUid(uid);
            if (item == null || item.kind == RedItemKind.RedDiamond)
            {
                message = GameSettingsManager.L("Hãy chọn 1 trang bị hợp lệ để cường hóa!", "Select a valid equipment piece to enhance!");
                return false;
            }
            if (stats == null)
            {
                message = GameSettingsManager.L("Không tìm thấy dữ liệu nhân vật!", "Player stats unavailable!");
                return false;
            }

            int curEnh = Mathf.Clamp(item.enhanceLevel, 0, MaxEnhanceLevel);
            if (curEnh >= MaxEnhanceLevel)
            {
                message = GameSettingsManager.L("Trang bị đã đạt cấp cường hóa tối đa +15!", "Equipment has reached MAX +15 enhancement!");
                return false;
            }

            int cost = GetEnhanceGoldCost(curEnh, item.rarity);
            if (stats.goldCoins < cost)
            {
                message = GameSettingsManager.L($"Không đủ Xu Vàng! Cần {cost:N0} Vàng.", $"Not enough Gold! Need {cost:N0} Gold.");
                return false;
            }

            stats.goldCoins -= cost;
            float chance = GetEnhanceSuccessChance(curEnh);
            bool rollOk = chance >= 0.999f || UnityEngine.Random.value < chance;

            if (rollOk)
            {
                item.enhanceLevel = Mathf.Min(MaxEnhanceLevel, curEnh + 1);
                upgraded = true;
                Save();
                stats.RecalculateDerivedStats(false);
                stats.SaveUpgrades();
                PlayEnhanceSuccessSfx();
                message = GameSettingsManager.L(
                    $"✦ Cường hóa thành công: {GetItemDisplayName(item)} (+{GetEnhanceBonusPercent(item.enhanceLevel)}% chỉ số)!",
                    $"✦ Enhanced: {GetItemDisplayName(item)} (+{GetEnhanceBonusPercent(item.enhanceLevel)}% stats)!");
            }
            else
            {
                item.enhanceLevel = curEnh;
                upgraded = false;
                Save();
                stats.SaveUpgrades();
                PlayEnhanceFailSfx();
                message = GameSettingsManager.L(
                    $"⚒ Rèn thất bại! {GetItemDisplayName(item)} giữ nguyên cấp (không mất đồ).",
                    $"⚒ Forge failed! {GetItemDisplayName(item)} kept its level safely.");
            }
            return true;
        }

        // === GIÁ BÁN XU VÀNG, BÁN LẺ & BÁN NHANH THEO PHẨM CHẤT ===
        /// <summary>
        /// Tính giá bán vật phẩm ra Xu Vàng: tăng dần theo GearRarity (Green &lt; Blue &lt; Purple &lt; Orange &lt; Red)
        /// cộng thêm phần hoàn trả từ stars và enhanceLevel.
        /// </summary>
        public static int GetSellGoldValue(RedItemInstance item)
        {
            if (item == null || item.kind == RedItemKind.RedDiamond)
                return 0;

            int baseGold;
            int starGold;
            switch (item.rarity)
            {
                case GearRarity.Green:
                    baseGold = 320;
                    starGold = 140;
                    break;
                case GearRarity.Blue:
                    baseGold = 780;
                    starGold = 300;
                    break;
                case GearRarity.Purple:
                    baseGold = 1900;
                    starGold = 650;
                    break;
                case GearRarity.Orange:
                    baseGold = 4600;
                    starGold = 1300;
                    break;
                default: // GearRarity.Red
                    baseGold = 11000;
                    starGold = 2500;
                    break;
            }

            int stars = Mathf.Clamp(item.stars, 0, MaxItemStars);
            int enh = Mathf.Clamp(item.enhanceLevel, 0, MaxEnhanceLevel);
            int totalSpentEnhance = 0;
            for (int lv = 0; lv < enh; lv++)
                totalSpentEnhance += GetEnhanceGoldCost(lv, item.rarity);

            int enhanceRefund = Mathf.RoundToInt(totalSpentEnhance * 0.45f);
            return baseGold + stars * starGold + enhanceRefund;
        }

        public static bool CanSellItem(RedItemInstance item)
        {
            return item != null
                && item.isTradeable
                && item.kind != RedItemKind.RedDiamond
                && !IsEquipped(item.uid);
        }

        public static int CountSellableByRarity(GearRarity rarity, out int totalGold)
        {
            EnsureLoaded();
            totalGold = 0;
            int count = 0;
            for (int i = 0; i < _data.items.Count; i++)
            {
                var it = _data.items[i];
                if (it != null && it.rarity == rarity && CanSellItem(it))
                {
                    count++;
                    totalGold += GetSellGoldValue(it);
                }
            }
            return count;
        }

        public static int SellItemForGold(string uid, PlayerStats stats)
        {
            EnsureLoaded();
            if (stats == null || string.IsNullOrEmpty(uid) || IsEquipped(uid))
                return 0;

            var item = FindByUid(uid);
            if (!CanSellItem(item))
                return 0;

            int earnedGold = GetSellGoldValue(item);
            _data.items.Remove(item);
            stats.goldCoins += earnedGold;
            Save();
            stats.SaveUpgrades();
            ProceduralSfxManager.PlayCoinPickup();
            return earnedGold;
        }

        public static int QuickSellByRarity(GearRarity rarity, PlayerStats stats, out int soldCount)
        {
            EnsureLoaded();
            soldCount = 0;
            if (stats == null) return 0;

            int totalGold = 0;
            for (int i = _data.items.Count - 1; i >= 0; i--)
            {
                var it = _data.items[i];
                if (it != null && it.rarity == rarity && CanSellItem(it))
                {
                    totalGold += GetSellGoldValue(it);
                    _data.items.RemoveAt(i);
                    soldCount++;
                }
            }

            if (soldCount > 0)
            {
                stats.goldCoins += totalGold;
                Save();
                stats.SaveUpgrades();
                ProceduralSfxManager.PlayCoinPickup();
            }
            return totalGold;
        }

        public static int QuickSellGreenAndBlue(PlayerStats stats, out int soldCount)
        {
            EnsureLoaded();
            soldCount = 0;
            if (stats == null) return 0;

            int totalGold = 0;
            for (int i = _data.items.Count - 1; i >= 0; i--)
            {
                var it = _data.items[i];
                if (it != null && (it.rarity == GearRarity.Green || it.rarity == GearRarity.Blue) && CanSellItem(it))
                {
                    totalGold += GetSellGoldValue(it);
                    _data.items.RemoveAt(i);
                    soldCount++;
                }
            }

            if (soldCount > 0)
            {
                stats.goldCoins += totalGold;
                Save();
                stats.SaveUpgrades();
                ProceduralSfxManager.PlayCoinPickup();
            }
            return totalGold;
        }

        // === BÁN / TRAO ĐỔI ĐỒ ĐỎ (Cho phép bán đồ nhặt dư hoặc đồ hệ khác lấy Vàng + Kim Cương Đỏ!) ===
        public static void GetTradeSellValue(RedItemInstance item, out int goldValue, out int diamondRefund)
        {
            if (item == null || item.kind == RedItemKind.RedDiamond)
            {
                goldValue = 0;
                diamondRefund = 0;
                return;
            }
            goldValue = GetSellGoldValue(item);
            int s = Mathf.Clamp(item.stars, 0, MaxItemStars);
            diamondRefund = item.rarity == GearRarity.Red ? (1 + s)
                          : item.rarity == GearRarity.Orange ? s
                          : 0;
        }

        public static bool TrySellOrTradeItem(string uid, PlayerStats stats, out int earnedGold, out int earnedDiamonds)
        {
            EnsureLoaded();
            earnedGold = 0;
            earnedDiamonds = 0;
            if (stats == null || string.IsNullOrEmpty(uid) || IsEquipped(uid)) return false;
            var item = FindByUid(uid);
            if (!CanSellItem(item)) return false;

            GetTradeSellValue(item, out earnedGold, out earnedDiamonds);
            _data.items.Remove(item);
            stats.goldCoins += earnedGold;
            _data.redDiamondCount += earnedDiamonds;
            Save();
            stats.SaveUpgrades();
            ProceduralSfxManager.PlayCoinPickup();
            return true;
        }

        /// <summary>
        /// Xóa bỏ thủ công (bằng tay) một món trang bị khỏi Túi Đồ / Tủ Đồ (tự tháo nếu đang mặc).
        /// </summary>
        public static bool TryDeleteItem(string uid)
        {
            EnsureLoaded();
            var item = FindByUid(uid);
            if (item == null) return false;

            if (_data.equippedBladeUid == uid) _data.equippedBladeUid = "";
            if (_data.equippedGauntletsUid == uid) _data.equippedGauntletsUid = "";
            if (_data.equippedOrbUid == uid) _data.equippedOrbUid = "";
            if (_data.equippedArmorUid == uid) _data.equippedArmorUid = "";
            if (_data.equippedWingsUid == uid) _data.equippedWingsUid = "";
            if (_data.equippedPantsUid == uid) _data.equippedPantsUid = "";
            if (_data.equippedBootsUid == uid) _data.equippedBootsUid = "";

            _data.items.Remove(item);
            Save();
            return true;
        }
    }
}
