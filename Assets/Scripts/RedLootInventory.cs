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
        Red = 0,    // Mặc định = 0 để tương thích 100% file save Đồ Đỏ cũ!
        Green = 1,  // Phẩm Xanh Lá (Uncommon — rớt từ quái thường)
        Blue = 2    // Phẩm Xanh Dương (Rare — rớt từ quái thường)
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
        public GearRarity rarity;  // Red (0) = Đồ Đỏ, Green (1) = Xanh Lá, Blue (2) = Xanh Dương
        public int stars;          // 0..5 (Đột phá sao bằng Kim Cương Đỏ)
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
        public const int MaxBreakthroughRealm = 10;

        private const string PrefInventoryJson = "Shaderwing_RedLootInv_v1";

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

        public static int RedDiamondCount { get { EnsureLoaded(); return _data.redDiamondCount; } }
        public static int BreakthroughRealm { get { EnsureLoaded(); return _data.breakthroughRealm; } }
        public static List<RedItemInstance> Items { get { EnsureLoaded(); return _data.items; } }

        // Hệ số nhân tổng sức mạnh từ Đột Phá Cảnh Giới (tăng dame mạnh để săn Boss Rồng 1,000,000 HP!)
        public static float RealmAttackMultiplier { get { EnsureLoaded(); return 1f + _data.breakthroughRealm * 0.48f; } }
        public static float RealmHpArmorMultiplier { get { EnsureLoaded(); return 1f + _data.breakthroughRealm * 0.35f; } }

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

            // Tự động roll chỉ số random chuẩn cho những món Đồ Đỏ cũ chưa có chỉ số random
            bool anyMigrated = false;
            for (int i = 0; i < _data.items.Count; i++)
            {
                if (RollStatsIfMissing(_data.items[i]))
                    anyMigrated = true;
            }
            if (anyMigrated) Save();
        }

        private static bool RollStatsIfMissing(RedItemInstance item)
        {
            if (item == null) return false;
            switch (item.kind)
            {
                case RedItemKind.CrimsonDragonBlade:
                case RedItemKind.CrimsonDragonGauntlets:
                case RedItemKind.CrimsonDragonOrb:
                    if (item.rolledAtk < 7000 || item.rolledAtk > 10000)
                    {
                        item.rolledAtk = UnityEngine.Random.Range(7000, 10001);
                        item.rolledCritChancePct = UnityEngine.Random.Range(5, 11);
                        item.rolledArmor = 0;
                        item.rolledHp = 0;
                        item.rolledEnergy = 0;
                        item.rolledCritDamagePct = 0;
                        return true;
                    }
                    return false;

                case RedItemKind.CrimsonDragonArmor:
                    if (item.rolledArmor < 6000 || item.rolledArmor > 15000)
                    {
                        item.rolledArmor = UnityEngine.Random.Range(6000, 15001);
                        item.rolledAtk = 0;
                        item.rolledHp = 0;
                        item.rolledEnergy = 0;
                        item.rolledCritChancePct = 0;
                        item.rolledCritDamagePct = 0;
                        return true;
                    }
                    return false;

                case RedItemKind.CrimsonDragonPants:
                    if (item.rolledHp < 50000 || item.rolledHp > 70000)
                    {
                        item.rolledHp = UnityEngine.Random.Range(50000, 70001);
                        item.rolledAtk = 0;
                        item.rolledArmor = 0;
                        item.rolledEnergy = 0;
                        item.rolledCritChancePct = 0;
                        item.rolledCritDamagePct = 0;
                        return true;
                    }
                    return false;

                case RedItemKind.CrimsonDragonBoots:
                    if (item.rolledEnergy < 50000 || item.rolledEnergy > 70000)
                    {
                        item.rolledEnergy = UnityEngine.Random.Range(50000, 70001);
                        item.rolledAtk = 0;
                        item.rolledArmor = 0;
                        item.rolledHp = 0;
                        item.rolledCritChancePct = 0;
                        item.rolledCritDamagePct = 0;
                        return true;
                    }
                    return false;

                case RedItemKind.CrimsonDragonWings:
                    if (item.rolledCritChancePct < 10 || item.rolledCritChancePct > 20 || item.rolledCritDamagePct < 50 || item.rolledCritDamagePct > 70)
                    {
                        item.rolledCritChancePct = UnityEngine.Random.Range(10, 21);
                        item.rolledCritDamagePct = UnityEngine.Random.Range(50, 71);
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
            try
            {
                PlayerPrefs.SetString(PrefInventoryJson, JsonUtility.ToJson(_data));
                PlayerPrefs.Save();
            }
            catch { }
        }

        public static Texture2D GetIcon(RedItemKind kind)
        {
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
            return LoadCachedIcon(resName);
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
                case RedItemKind.CrimsonDragonArmor: return GameSettingsManager.L("6K–15K Giáp", "6K–15K DEF");
                case RedItemKind.CrimsonDragonPants: return "50K–70K HP";
                case RedItemKind.CrimsonDragonBoots: return GameSettingsManager.L("50K–70K NN", "50K–70K EN");
                case RedItemKind.CrimsonDragonWings: return GameSettingsManager.L("10–20% CM", "10–20% CRIT");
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
                GearRarity.Blue => new Color(0.28f, 0.68f, 1.0f),
                _ => new Color(1.0f, 0.30f, 0.24f)
            };
        }

        public static string GetRarityTag(GearRarity rarity)
        {
            return rarity switch
            {
                GearRarity.Green => GameSettingsManager.L("Xanh Lá", "Green"),
                GearRarity.Blue => GameSettingsManager.L("Xanh Dương", "Blue"),
                _ => GameSettingsManager.L("Đồ Đỏ", "Crimson")
            };
        }

        public static float GetRarityStatScale(GearRarity rarity)
        {
            return rarity switch
            {
                GearRarity.Green => 0.22f,
                GearRarity.Blue => 0.45f,
                _ => 1.0f
            };
        }

        public static string GetItemDisplayName(RedItemInstance item)
        {
            if (item == null) return "";
            string baseName = GetItemName(item.kind);
            if (item.rarity == GearRarity.Red) return baseName;
            return $"[{GetRarityTag(item.rarity)}] {baseName}";
        }

        public static RedItemInstance AddEquipment(RedItemKind kind, GearRarity rarity = GearRarity.Red)
        {
            EnsureLoaded();
            if (kind == RedItemKind.RedDiamond)
            {
                AddRedDiamonds(1);
                return null;
            }

            var inst = new RedItemInstance
            {
                uid = Guid.NewGuid().ToString("N").Substring(0, 10),
                kind = kind,
                rarity = rarity,
                stars = 0,
                isTradeable = true
            };
            RollStatsIfMissing(inst);
            _data.items.Add(inst);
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
                return 0.18f + Mathf.Clamp(boots.stars, 0, MaxItemStars) * 0.04f; // Giày Đỏ: +18%..+38% Tốc chạy!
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
                else { armor = 50f; }
            }
            else if (slot == RedEquipSlot.Pants)
            {
                var eq = GetEquippedPants();
                if (eq != null) GetItemStatBonus(eq, out atk, out armor, out hp, out energy, out cc, out cd);
                else { hp = 40f; }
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

        public static void GetItemStatBonus(RedItemInstance item, out float atk, out float armor, out float hp, out float energy, out float critChance, out float critDmg)
        {
            atk = 0f; armor = 0f; hp = 0f; energy = 0f; critChance = 0f; critDmg = 0f;
            if (item == null) return;
            if (RollStatsIfMissing(item)) Save();

            int s = Mathf.Clamp(item.stars, 0, MaxItemStars);
            float rarityScale = GetRarityStatScale(item.rarity);
            float critScale = item.rarity == GearRarity.Green ? 0.35f : (item.rarity == GearRarity.Blue ? 0.65f : 1.0f);
            float starMul = (1f + s * 0.15f) * rarityScale;

            switch (item.kind)
            {
                case RedItemKind.CrimsonDragonBlade:
                case RedItemKind.CrimsonDragonGauntlets:
                case RedItemKind.CrimsonDragonOrb:
                    atk = Mathf.Round(item.rolledAtk * starMul);
                    critChance = (item.rolledCritChancePct * critScale + s) * 0.01f;
                    break;
                case RedItemKind.CrimsonDragonArmor:
                    armor = Mathf.Round(item.rolledArmor * starMul);
                    break;
                case RedItemKind.CrimsonDragonPants:
                    hp = Mathf.Round(item.rolledHp * starMul);
                    break;
                case RedItemKind.CrimsonDragonBoots:
                    energy = Mathf.Round(item.rolledEnergy * starMul);
                    break;
                case RedItemKind.CrimsonDragonWings:
                    critChance = (item.rolledCritChancePct * critScale + s * 2) * 0.01f;
                    critDmg = (item.rolledCritDamagePct * critScale + s * 8) * 0.01f;
                    break;
            }
        }

        public static string GetItemStatSummary(RedItemInstance item)
        {
            GetItemStatBonus(item, out float atk, out float armor, out float hp, out float energy, out float cc, out float cd);
            var parts = new List<string>();
            if (atk > 0f) parts.Add($"+{Mathf.RoundToInt(atk):N0} {GameSettingsManager.L("Công", "ATK")}");
            if (armor > 0f) parts.Add($"+{Mathf.RoundToInt(armor):N0} {GameSettingsManager.L("Giáp", "DEF")}");
            if (hp > 0f) parts.Add($"+{Mathf.RoundToInt(hp):N0} HP");
            if (energy > 0f) parts.Add($"+{Mathf.RoundToInt(energy):N0} {GameSettingsManager.L("Nội Năng", "Energy")}");
            if (cc > 0f) parts.Add($"+{Mathf.RoundToInt(cc * 100f)}% {GameSettingsManager.L("Tỉ lệ CM", "CRIT")}");
            if (cd > 0f) parts.Add($"+{Mathf.RoundToInt(cd * 100f)}% {GameSettingsManager.L("ST CM", "CDMG")}");
            if (item != null && item.kind == RedItemKind.CrimsonDragonBoots)
            {
                int spdPct = Mathf.RoundToInt((0.18f + Mathf.Clamp(item.stars, 0, MaxItemStars) * 0.04f) * 100f);
                parts.Add($"+{spdPct}% {GameSettingsManager.L("Tốc chạy", "Speed")}");
            }
            return string.Join(" • ", parts);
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

            RedItemInstance[] active =
            {
                GetEquippedWeaponForClass(heroClass),
                GetEquippedArmor(),
                GetEquippedWings(),
                GetEquippedPants(),
                GetEquippedBoots()
            };

            for (int i = 0; i < active.Length; i++)
            {
                if (active[i] == null) continue;
                GetItemStatBonus(active[i], out float a, out float d, out float h, out float en, out float cc, out float cd);
                bonusAtk += a;
                bonusArmor += d;
                bonusHp += h;
                bonusEnergy += en;
                bonusCritChance += cc;
                bonusCritDmg += cd;
            }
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
            goldCost = 1200 * (_data.breakthroughRealm + 1);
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
            goldCost = 800 * (item.stars + 1);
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
            return true;
        }

        // === BÁN / TRAO ĐỔI ĐỒ ĐỎ (Cho phép bán đồ nhặt dư hoặc đồ hệ khác lấy Vàng + Kim Cương Đỏ!) ===
        public static void GetTradeSellValue(RedItemInstance item, out int goldValue, out int diamondRefund)
        {
            if (item == null)
            {
                goldValue = 0;
                diamondRefund = 0;
                return;
            }
            if (item.rarity == GearRarity.Green)
            {
                goldValue = 220 + item.stars * 80;
                diamondRefund = 0;
                return;
            }
            if (item.rarity == GearRarity.Blue)
            {
                goldValue = 650 + item.stars * 200;
                diamondRefund = 0;
                return;
            }
            goldValue = 3500 + item.stars * 1200;
            diamondRefund = 1 + item.stars;
        }

        public static bool TrySellOrTradeItem(string uid, PlayerStats stats, out int earnedGold, out int earnedDiamonds)
        {
            EnsureLoaded();
            earnedGold = 0;
            earnedDiamonds = 0;
            var item = FindByUid(uid);
            if (item == null || stats == null || !item.isTradeable) return false;

            // Tự tháo nếu đang mặc
            if (_data.equippedBladeUid == uid) _data.equippedBladeUid = "";
            if (_data.equippedGauntletsUid == uid) _data.equippedGauntletsUid = "";
            if (_data.equippedOrbUid == uid) _data.equippedOrbUid = "";
            if (_data.equippedArmorUid == uid) _data.equippedArmorUid = "";
            if (_data.equippedWingsUid == uid) _data.equippedWingsUid = "";
            if (_data.equippedPantsUid == uid) _data.equippedPantsUid = "";
            if (_data.equippedBootsUid == uid) _data.equippedBootsUid = "";

            GetTradeSellValue(item, out earnedGold, out earnedDiamonds);
            _data.items.Remove(item);
            stats.goldCoins += earnedGold;
            _data.redDiamondCount += earnedDiamonds;
            Save();
            stats.RecalculateDerivedStats(false);
            return true;
        }
    }
}
