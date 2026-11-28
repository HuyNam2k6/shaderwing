using System;
using UnityEngine;

namespace Shaderwing
{
    /// <summary>
    /// Quản lý Chỉ Số Gốc (Sức Đánh Gốc, HP Gốc, Giáp Gốc, Nội Năng Gốc),
    /// Cơ chế cộng Tiềm Năng lũy tiến + Giới hạn cấp kiểu Ngọc Rồng Online (Dragon Boy),
    /// Cấp độ nâng cấp 4 Chiêu Thức (Cấp 1..7 MAX) và Trạng thái Cường Hóa Susanoo / Kiếm Vực.
    /// </summary>
    public class PlayerStats : MonoBehaviour
    {
        public const int MaxAttackUpgradeLevel = 1000000;
        public const int MaxHpUpgradeLevel = 1000000;
        public const int MaxArmorUpgradeLevel = 1000000;
        public const int MaxEnergyUpgradeLevel = 1000000;
        public const float MaxBaseStatValue = 1000000f; // Trần tối đa 1,000,000 cho từng chỉ số gốc!
        public const int MaxSkillLevel = 9; // 0..9 -> hiển thị Cấp 1..10 (MAX)

        // Chi phí nâng 9 bậc kỹ năng (Cấp 1->2 ... 9->10) — từ Cấp 5 trở đi tốn Linh Lực cực lớn!
        private static readonly int[] SkillUpgradeCosts = { 500, 1500, 4000, 25000, 120000, 350000, 900000, 2200000, 5000000 };

        // Thời gian chờ nâng cấp 9 bậc kỹ năng (giây) — từ Cấp 5 trở đi tốn thời gian cực lớn (15p -> 1g -> 3g -> 6g -> 12g -> 24g)!
        private static readonly int[] SkillUpgradeDurationsSec = { 15, 45, 120, 900, 3600, 10800, 21600, 43200, 86400 };

        // Càng cấp cao chiêu + % sát thương gây ra càng nhiều (Cấp 1..10 MAX: +0% -> +500%!)
        public static readonly int[] SkillDamageBonusPercents = { 0, 20, 45, 75, 115, 165, 225, 300, 390, 500 };

        // Thời điểm kết thúc nâng cấp lưu theo UTC Ticks (tắt game mở lại vẫn đếm tiếp!)
        private readonly long[] _statUpgradeEndTicks = new long[4];
        private readonly long[] _skillUpgradeEndTicks = new long[4];
        private readonly int[] _statUpgradeTotalSec = new int[4];
        private readonly int[] _skillUpgradeTotalSec = new int[4];

        public static int GetSkillDamageBonusPercent(int lv)
        {
            return SkillDamageBonusPercents[Mathf.Clamp(lv, 0, SkillDamageBonusPercents.Length - 1)];
        }

        public static float ComputeScaledStatValue(float initialVal, int addedPoints, int maxTarget)
        {
            return Mathf.Min(MaxBaseStatValue, initialVal + Mathf.Max(0, addedPoints));
        }

        [Header("Base Stats (Chỉ Số Gốc)")]
        public bool isUntargetable = false;
        public bool hideHud = false;
        public float initialBaseAttack = 25f;
        public float baseAttack = 25f;
        public float currentAttack = 25f;

        public float initialBaseMaxHp = 100f;
        public float baseMaxHp = 100f;
        public float maxHp = 100f;
        public float currentHp = 100f;

        public float initialBaseArmor = 12f;
        public float baseArmor = 12f;
        public float currentArmor = 12f;
        public float currentEndurance = 0f; // Khả năng chịu đựng (0..0.75)

        public float initialBaseMaxEnergy = 100f;
        public float baseMaxEnergy = 100f;
        public float maxEnergy = 100f;
        public float currentEnergy = 100f;
        public float initialBaseEnergyRegen = 8f;
        public float baseEnergyRegenPerSec = 8f;
        public float energyRegenPerSec = 8f;

        [Header("Equipment Bonus Stats (Chỉ Số Trang Bị Đang Mặc — Cân Bằng 3 Hệ)")]
        public HeroClass activeHeroClass = HeroClass.TuLa;
        public float equipBonusAttack = 10f;      // Vũ khí thường: +10 Công (cộng thêm Đồ Đỏ khi mặc)
        public float equipBonusArmor = 50f;       // Bộ Áo thường: +50 Giáp (cộng thêm Giáp Đỏ khi mặc)
        public float equipBonusHp = 40f;          // Quần thường: +40 HP (cộng thêm Giáp Đỏ khi mặc)
        public float baseCritChance = 0.20f;      // Tỉ lệ chí mạng gốc: 20%
        public float equipBonusCritChance = 0.05f;// Vũ khí cộng thêm: +5% Tỉ lệ chí mạng
        public float baseCritDamage = 1.75f;      // Sát thương chí mạng: 175%
        public float redBonusAttack = 0f;
        public float redBonusArmor = 0f;
        public float redBonusHp = 0f;
        public float redBonusEnergy = 0f;
        public float redBonusCritChance = 0f;
        public float redBonusCritDamage = 0f;

        public float CurrentCritChance
        {
            get
            {
                float wCrit = RedLootInventory.HasEquippedRedWeapon(activeHeroClass) ? 0f : equipBonusCritChance;
                if (isSusanooBuffActive) return 1.0f;
                float extra = (isBladeDomainBuffActive || isDragonSpiritBuffActive) ? 0.15f : 0f;
                return Mathf.Clamp01(baseCritChance + wCrit + redBonusCritChance + extra + CombatFeelManager.ComboCritBonus);
            }
        }

        public float CurrentCritDamageMultiplier => baseCritDamage + redBonusCritDamage;

        [Header("Class Ultimate Buff States (Pháp Tướng / Kiếm Vực / Long Hồn)")]
        public bool isSusanooBuffActive = false;
        public bool isBladeDomainBuffActive = false;
        public bool isDragonSpiritBuffActive = false;

        [Header("Linh Lực & Cấp Nâng Cấp (Cơ chế lũy tiến — 64-bit hỗ trợ hàng Tỉ)")]
        public long skillPoints = 600L; // Điểm Linh Lực hiện có
        public long totalSpentPotential = 0L;
        public int unreadWardrobeItems = 0;
        public string lastReceivedWardrobeItem = "";
        public float lastItemToastTimer = 0f;
        public bool HasUnreadWardrobeItems => unreadWardrobeItems > 0;
        public int skill1Level = 0;
        public int skill2Level = 0;
        public int skill3Level = 0;
        public int skill4Level = 0; // Chiêu 4 — Tuyệt Kỹ Ẩn
        public int attackUpgradeLevel = 0;
        public int hpUpgradeLevel = 0;
        public int armorUpgradeLevel = 0;
        public int energyUpgradeLevel = 0;

        // Hệ số Sức Đánh Gốc + Trang Bị Đỏ + Đột Phá Cảnh Giới & Cường Hóa cân bằng 3 hệ!
        public float BaseAttackMultiplier => Mathf.Max(0.1f, ((baseAttack + (RedLootInventory.HasEquippedRedWeapon(activeHeroClass) ? 0f : equipBonusAttack) + redBonusAttack) * RedLootInventory.RealmAttackMultiplier) / Mathf.Max(1f, initialBaseAttack + 10f));
        public float SusanooDamageMultiplier => isSusanooBuffActive ? (1.42f + skill2Level * 0.08f) : 1.0f;
        public float BladeDomainDamageMultiplier => isBladeDomainBuffActive ? (1.42f + skill2Level * 0.08f) : 1.0f;
        public float DragonSpiritDamageMultiplier => isDragonSpiritBuffActive ? (1.42f + skill2Level * 0.08f) : 1.0f;
        public float ClassBuffDamageMultiplier => isSusanooBuffActive ? SusanooDamageMultiplier
                                                : isBladeDomainBuffActive ? BladeDomainDamageMultiplier
                                                : isDragonSpiritBuffActive ? DragonSpiritDamageMultiplier
                                                : 1.0f;

        // Hệ số sát thương thực tế cho Đánh Thường & từng Kỹ Năng (Cấp 1..10 MAX, càng cấp cao +% sát thương càng lớn!)
        public float BasicAttackMultiplier => BaseAttackMultiplier * ClassBuffDamageMultiplier;
        public float Skill1DamageMultiplier => BaseAttackMultiplier * (1f + GetSkillDamageBonusPercent(skill1Level) * 0.01f) * ClassBuffDamageMultiplier;
        public float Skill2DamageMultiplier => BaseAttackMultiplier * (1f + GetSkillDamageBonusPercent(skill2Level) * 0.01f) * ClassBuffDamageMultiplier;
        public float Skill3DamageMultiplier => BaseAttackMultiplier * (1f + GetSkillDamageBonusPercent(skill3Level) * 0.01f) * ClassBuffDamageMultiplier;
        public float Skill4DamageMultiplier => BaseAttackMultiplier * (1f + GetSkillDamageBonusPercent(skill4Level) * 0.01f) * ClassBuffDamageMultiplier;
        public float HiddenSkillDamageMultiplier => Skill4DamageMultiplier;
        public float SkillDamageMultiplier => BaseAttackMultiplier * (1f + (GetSkillDamageBonusPercent(skill1Level) + GetSkillDamageBonusPercent(skill2Level) + GetSkillDamageBonusPercent(skill3Level) + GetSkillDamageBonusPercent(skill4Level)) * 0.0025f) * ClassBuffDamageMultiplier;

        public float ArmorDamageReductionPercent => (currentArmor / (currentArmor + 100f)) * 100f;

        [Header("Currency")]
        public int goldCoins = 0;
        public int diamonds = 0;

        private const string PrefSkillPoints = "Shaderwing_Potential_v4";
        private const string PrefSkillPoints64 = "Shaderwing_Potential64_v5";
        private const string PrefSpentPotential64 = "Shaderwing_SpentPotential64_v5";
        private const string PrefDiamonds = "Shaderwing_Diamonds_v1";
        private const string PrefTestGrant2M = "Shaderwing_TestGrant2M_v1";
        private const string PrefTestGrant10M20k = "Shaderwing_TestGrant10M_20kD_v1";
        private const string PrefTestGrant10B100M = "Shaderwing_TestGrant10B_100M_v1";
        private const string PrefTestGrantPlus100B = "Shaderwing_TestGrantPlus100B_v1";
        private const string PrefStatTimerPrefix = "Shaderwing_StatEndTicks_";
        private const string PrefSkillTimerPrefix = "Shaderwing_SkillEndTicks_";
        private const string PrefStatDurPrefix = "Shaderwing_StatDurSec_";
        private const string PrefSkillDurPrefix = "Shaderwing_SkillDurSec_";
        private const string PrefSpentPotential = "Shaderwing_SpentPotential_v4";
        private const string PrefSkill1Lv = "Shaderwing_Skill1Lv_v4";
        private const string PrefSkill2Lv = "Shaderwing_Skill2Lv_v4";
        private const string PrefSkill3Lv = "Shaderwing_Skill3Lv_v4";
        private const string PrefSkill4Lv = "Shaderwing_Skill4Lv_v4";
        private const string PrefAtkLv = "Shaderwing_AtkLv_v4";
        private const string PrefHpLv = "Shaderwing_HpLv_v4";
        private const string PrefArmorLv = "Shaderwing_ArmorLv_v4";
        private const string PrefEnergyLv = "Shaderwing_EnergyLv_v4";

        private Texture2D whiteTex;
        private GUIStyle _currencyStyle;
        private GUIStyle _barLabelStyle;
        private GUIStyle _miniStatStyle;

        private void EnsureGuiStyles()
        {
            Font uniFont = GameSettingsManager.GetUnicodeUiFont();
            if (_currencyStyle == null)
            {
                _currencyStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleRight,
                    font = uniFont
                };
            }
            if (_barLabelStyle == null)
            {
                _barLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    fontSize = 13,
                    font = uniFont
                };
            }
            if (_miniStatStyle == null)
            {
                _miniStatStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    fontStyle = FontStyle.Bold,
                    fontSize = 12,
                    font = uniFont
                };
            }
        }

        private void Awake()
        {
            initialBaseMaxHp = Mathf.Max(1f, maxHp);
            initialBaseMaxEnergy = Mathf.Max(1f, maxEnergy);
            initialBaseEnergyRegen = Mathf.Max(0.5f, energyRegenPerSec);
            if (initialBaseAttack <= 0f) initialBaseAttack = 25f;
            if (initialBaseArmor <= 0f) initialBaseArmor = 12f;

            LoadUpgrades();
            RecalculateDerivedStats(true);

            whiteTex = new Texture2D(1, 1);
            whiteTex.SetPixel(0, 0, Color.white);
            whiteTex.Apply();
        }

        public void LoadUpgrades()
        {
            if (PlayerPrefs.HasKey(PrefSkillPoints64) || PlayerPrefs.HasKey(PrefSkillPoints))
            {
                if (PlayerPrefs.HasKey(PrefSkillPoints64) && long.TryParse(PlayerPrefs.GetString(PrefSkillPoints64, "0"), out long parsedSp))
                    skillPoints = Math.Max(0L, parsedSp);
                else
                    skillPoints = Math.Max(0L, (long)PlayerPrefs.GetInt(PrefSkillPoints, 600));

                if (PlayerPrefs.HasKey(PrefSpentPotential64) && long.TryParse(PlayerPrefs.GetString(PrefSpentPotential64, "0"), out long parsedSpent))
                    totalSpentPotential = Math.Max(0L, parsedSpent);
                else
                    totalSpentPotential = Math.Max(0L, (long)PlayerPrefs.GetInt(PrefSpentPotential, 0));

                skill1Level = Mathf.Clamp(PlayerPrefs.GetInt(PrefSkill1Lv, 0), 0, MaxSkillLevel);
                skill2Level = Mathf.Clamp(PlayerPrefs.GetInt(PrefSkill2Lv, 0), 0, MaxSkillLevel);
                skill3Level = Mathf.Clamp(PlayerPrefs.GetInt(PrefSkill3Lv, 0), 0, MaxSkillLevel);
                skill4Level = Mathf.Clamp(PlayerPrefs.GetInt(PrefSkill4Lv, 0), 0, MaxSkillLevel);
                attackUpgradeLevel = Mathf.Clamp(PlayerPrefs.GetInt(PrefAtkLv, 0), 0, MaxAttackUpgradeLevel);
                hpUpgradeLevel = Mathf.Clamp(PlayerPrefs.GetInt(PrefHpLv, 0), 0, MaxHpUpgradeLevel);
                armorUpgradeLevel = Mathf.Clamp(PlayerPrefs.GetInt(PrefArmorLv, 0), 0, MaxArmorUpgradeLevel);
                energyUpgradeLevel = Mathf.Clamp(PlayerPrefs.GetInt(PrefEnergyLv, 0), 0, MaxEnergyUpgradeLevel);
            }
            else
            {
                skillPoints = 10000000000L;
                totalSpentPotential = 0L;
            }

            diamonds = Mathf.Max(0, PlayerPrefs.GetInt(PrefDiamonds, diamonds));

            // Tặng gói test: 10 Tỉ (10,000,000,000) Linh Lực + 100 Triệu (100,000,000) Ngọc / Kim Cương!
            if (PlayerPrefs.GetInt(PrefTestGrant10B100M, 0) == 0)
            {
                skillPoints = Math.Max(skillPoints, 10000000000L);
                diamonds = Mathf.Max(diamonds, 100000000);
                PlayerPrefs.SetInt(PrefTestGrant10B100M, 1);
                PlayerPrefs.SetString(PrefSkillPoints64, skillPoints.ToString());
                PlayerPrefs.SetInt(PrefDiamonds, diamonds);
                PlayerPrefs.Save();
            }

            // Cộng thêm 100 Tỉ (100,000,000,000) Linh Lực để test nâng MAX 1,000,000 chỉ số!
            if (PlayerPrefs.GetInt(PrefTestGrantPlus100B, 0) == 0)
            {
                skillPoints += 100000000000L;
                PlayerPrefs.SetInt(PrefTestGrantPlus100B, 1);
                PlayerPrefs.SetString(PrefSkillPoints64, skillPoints.ToString());
                PlayerPrefs.Save();
            }

            // Nạp lại các bộ đếm thời gian nâng cấp đang chạy (UTC Ticks)
            for (int i = 0; i < 4; i++)
            {
                long.TryParse(PlayerPrefs.GetString(PrefStatTimerPrefix + i, "0"), out _statUpgradeEndTicks[i]);
                long.TryParse(PlayerPrefs.GetString(PrefSkillTimerPrefix + i, "0"), out _skillUpgradeEndTicks[i]);
                _statUpgradeTotalSec[i] = Mathf.Max(1, PlayerPrefs.GetInt(PrefStatDurPrefix + i, 1));
                _skillUpgradeTotalSec[i] = Mathf.Max(1, PlayerPrefs.GetInt(PrefSkillDurPrefix + i, 1));
            }
            CheckCompletedUpgradeTimers();
        }

        public void SaveUpgrades()
        {
            PlayerPrefs.SetString(PrefSkillPoints64, skillPoints.ToString());
            PlayerPrefs.SetString(PrefSpentPotential64, totalSpentPotential.ToString());
            PlayerPrefs.SetInt(PrefDiamonds, diamonds);
            PlayerPrefs.SetInt(PrefSkill1Lv, skill1Level);
            PlayerPrefs.SetInt(PrefSkill2Lv, skill2Level);
            PlayerPrefs.SetInt(PrefSkill3Lv, skill3Level);
            PlayerPrefs.SetInt(PrefSkill4Lv, skill4Level);
            PlayerPrefs.SetInt(PrefAtkLv, attackUpgradeLevel);
            PlayerPrefs.SetInt(PrefHpLv, hpUpgradeLevel);
            PlayerPrefs.SetInt(PrefArmorLv, armorUpgradeLevel);
            PlayerPrefs.SetInt(PrefEnergyLv, energyUpgradeLevel);
            for (int i = 0; i < 4; i++)
            {
                PlayerPrefs.SetString(PrefStatTimerPrefix + i, _statUpgradeEndTicks[i].ToString());
                PlayerPrefs.SetString(PrefSkillTimerPrefix + i, _skillUpgradeEndTicks[i].ToString());
                PlayerPrefs.SetInt(PrefStatDurPrefix + i, _statUpgradeTotalSec[i]);
                PlayerPrefs.SetInt(PrefSkillDurPrefix + i, _skillUpgradeTotalSec[i]);
            }
            PlayerPrefs.Save();
        }

        public void SetActiveHeroClass(HeroClass heroClass)
        {
            if (activeHeroClass == heroClass) return;
            activeHeroClass = heroClass;
            RecalculateDerivedStats(false);
        }

        public void RecalculateDerivedStats(bool refillFull = false)
        {
            float prevMaxHp = Mathf.Max(1f, maxHp);
            float prevMaxEnergy = Mathf.Max(1f, maxEnergy);

            // 1. Tính 4 Chỉ Số GỐC cộng thẳng điểm (+1 / +50 / +100 / +1,000 / +10,000 tới trần 1,000,000!)
            baseAttack = Mathf.Min(MaxBaseStatValue, initialBaseAttack + attackUpgradeLevel);
            baseMaxHp = Mathf.Min(MaxBaseStatValue, initialBaseMaxHp + hpUpgradeLevel);
            baseArmor = Mathf.Min(MaxBaseStatValue, initialBaseArmor + armorUpgradeLevel);
            baseMaxEnergy = Mathf.Min(MaxBaseStatValue, initialBaseMaxEnergy + energyUpgradeLevel);
            baseEnergyRegenPerSec = initialBaseEnergyRegen + (baseMaxEnergy * 0.02f);

            // 1b. Cộng dồn chỉ số Bộ Đồ Đỏ đang mặc — tự động THÁO chỉ số đồ thường cũ nếu slot đó đang mặc Đồ Đỏ!
            RedLootInventory.ComputeEquippedBonuses(activeHeroClass, out redBonusAttack, out redBonusArmor, out redBonusHp, out redBonusEnergy, out redBonusCritChance, out redBonusCritDamage);
            float activeNormalWeaponAtk = RedLootInventory.HasEquippedRedWeapon(activeHeroClass) ? 0f : equipBonusAttack;
            float activeNormalArmorDef = RedLootInventory.HasEquippedRedArmor() ? 0f : equipBonusArmor;
            float activeNormalPantsHp = RedLootInventory.HasEquippedRedPants() ? 0f : equipBonusHp;
            float activeNormalBootsDef = RedLootInventory.HasEquippedRedBoots() ? 0f : 10f;
            float realmAtkMul = RedLootInventory.RealmAttackMultiplier;
            float realmDefMul = RedLootInventory.RealmHpArmorMultiplier;

            // 2. Tính Chỉ Số Hiện Tại = (Gốc + Trang Bị Đang Mặc) × Đột Phá Cảnh Giới × Cường Hóa 3 hệ!
            float totalAtkBase = (baseAttack + activeNormalWeaponAtk + redBonusAttack) * realmAtkMul;
            float totalHpBase = (baseMaxHp + activeNormalPantsHp + redBonusHp) * realmDefMul;
            float totalArmorBase = (baseArmor + activeNormalArmorDef + activeNormalBootsDef + redBonusArmor) * realmDefMul;

            if (isSusanooBuffActive)
            {
                maxHp = Mathf.Round(totalHpBase * 1.60f + 120f + skill2Level * 40f);
                currentArmor = Mathf.Round(totalArmorBase * 1.50f + 75f + skill2Level * 18f);
                currentEndurance = Mathf.Clamp(0.42f + skill2Level * 0.04f, 0f, 0.66f);
                currentAttack = Mathf.Round(totalAtkBase * SusanooDamageMultiplier);
            }
            else if (isBladeDomainBuffActive)
            {
                maxHp = totalHpBase;
                currentArmor = Mathf.Round(totalArmorBase * 1.20f + 25f + skill2Level * 8f);
                currentEndurance = Mathf.Clamp(0.25f + skill2Level * 0.03f, 0f, 0.43f);
                currentAttack = Mathf.Round(totalAtkBase * BladeDomainDamageMultiplier);
            }
            else if (isDragonSpiritBuffActive)
            {
                maxHp = Mathf.Round(totalHpBase * 1.25f + 60f + skill2Level * 25f);
                currentArmor = Mathf.Round(totalArmorBase * 1.35f + 50f + skill2Level * 12f);
                currentEndurance = Mathf.Clamp(0.32f + skill2Level * 0.03f, 0f, 0.50f);
                currentAttack = Mathf.Round(totalAtkBase * DragonSpiritDamageMultiplier);
            }
            else
            {
                maxHp = totalHpBase;
                currentArmor = totalArmorBase;
                currentEndurance = 0f;
                currentAttack = totalAtkBase;
            }

            maxEnergy = Mathf.Round((baseMaxEnergy + redBonusEnergy) * realmDefMul);
            energyRegenPerSec = initialBaseEnergyRegen + (maxEnergy * 0.02f);

            if (refillFull)
            {
                currentHp = maxHp;
                currentEnergy = maxEnergy;
            }
            else
            {
                if (maxHp > prevMaxHp)
                    currentHp = Mathf.Min(maxHp, currentHp + (maxHp - prevMaxHp));
                else
                    currentHp = Mathf.Min(currentHp, maxHp);

                if (maxEnergy > prevMaxEnergy)
                    currentEnergy = Mathf.Min(maxEnergy, currentEnergy + (maxEnergy - prevMaxEnergy));
                else
                    currentEnergy = Mathf.Min(currentEnergy, maxEnergy);
            }
        }

        public void SetSusanooBuff(bool active)
        {
            if (isSusanooBuffActive == active) return;
            isSusanooBuffActive = active;
            RecalculateDerivedStats(false);
        }

        public void SetBladeDomainBuff(bool active)
        {
            if (isBladeDomainBuffActive == active) return;
            isBladeDomainBuffActive = active;
            RecalculateDerivedStats(false);
        }

        public void SetDragonSpiritBuff(bool active)
        {
            if (isDragonSpiritBuffActive == active) return;
            isDragonSpiritBuffActive = active;
            RecalculateDerivedStats(false);
        }

        // === CÔNG THỨC CHI PHÍ LINH LỰC O(1) CHO CỘNG TRỰC TIẾP +1 / +50 / +100 / +1,000 / +10,000 TỚI 1,000,000 ===
        private static readonly int[] BulkUpgradeTiers = { 10000, 1000, 100, 50 };

        public int GetStatRemainingToCap(int statIndex)
        {
            float curVal = statIndex == 0 ? baseAttack
                         : statIndex == 1 ? baseMaxHp
                         : statIndex == 2 ? baseArmor
                         : baseMaxEnergy;
            return Mathf.Max(0, Mathf.RoundToInt(MaxBaseStatValue - curVal));
        }

        private long ComputeDirectStatBulkCost(int statIndex, int curAdded, int steps)
        {
            if (steps <= 0) return -1L;
            long baseCost = statIndex == 0 ? 10L : (statIndex == 2 ? 8L : 5L);
            long div = statIndex == 0 ? 25L : (statIndex == 2 ? 35L : 50L);
            long n = steps;
            long v = Math.Max(0, curAdded);
            long sumScale = (n * (2L * v + n - 1L)) / (2L * div);
            long total = n * baseCost + sumScale;
            return Math.Max(1L, total);
        }

        public long GetAttackUpgradeCost(int curAdded) => ComputeDirectStatBulkCost(0, curAdded, 1);
        public long GetHpUpgradeCost(int curAdded) => ComputeDirectStatBulkCost(1, curAdded, 1);
        public long GetArmorUpgradeCost(int curAdded) => ComputeDirectStatBulkCost(2, curAdded, 1);
        public long GetEnergyUpgradeCost(int curAdded) => ComputeDirectStatBulkCost(3, curAdded, 1);

        public long GetStatCostNext(int statIndex)
        {
            if (GetStatRemainingToCap(statIndex) <= 0) return -1L;
            return ComputeDirectStatBulkCost(statIndex, GetStatLevel(statIndex), 1);
        }

        /// <summary>
        /// Tính chi phí Linh Lực để cộng trực tiếp 'steps' điểm chỉ số (+1, +50, +100, +1000, +10000) trong O(1).
        /// </summary>
        public long GetStatMultiCost(int statIndex, int steps, out int actualSteps)
        {
            actualSteps = 0;
            int remain = GetStatRemainingToCap(statIndex);
            if (remain <= 0 || steps <= 0) return -1L;
            actualSteps = Mathf.Min(steps, remain);
            return ComputeDirectStatBulkCost(statIndex, GetStatLevel(statIndex), actualSteps);
        }

        /// <summary>
        /// Tự động chọn mốc cộng nhanh cao nhất mà người chơi ĐỦ Linh Lực (+10,000 -> +1,000 -> +100 -> +50).
        /// Nếu không đủ +50 thì trả về 0 (chỉ hiện nút +1).
        /// </summary>
        public int GetBestAffordableBulkStep(int statIndex, out long bulkCost)
        {
            bulkCost = -1L;
            int remain = GetStatRemainingToCap(statIndex);
            if (remain < 50) return 0;

            for (int i = 0; i < BulkUpgradeTiers.Length; i++)
            {
                int tier = BulkUpgradeTiers[i];
                if (remain < tier) continue;
                long c = ComputeDirectStatBulkCost(statIndex, GetStatLevel(statIndex), tier);
                if (c > 0L && skillPoints >= c)
                {
                    bulkCost = c;
                    return tier;
                }
            }
            return 0;
        }

        public int GetStatUpgradeDurationSec(int statIndex, int lv)
        {
            return 0; // 4 Chỉ số gốc (SD, HP, Giáp, Nội năng) nâng tức thì ngay lập tức!
        }

        public int GetSkillUpgradeDurationSec(int currentLv)
        {
            if (currentLv < 0 || currentLv >= MaxSkillLevel) return 0;
            return SkillUpgradeDurationsSec[currentLv];
        }

        public int GetStatLevel(int statIndex)
        {
            switch (statIndex)
            {
                case 0: return attackUpgradeLevel;
                case 1: return hpUpgradeLevel;
                case 2: return armorUpgradeLevel;
                case 3: return energyUpgradeLevel;
                default: return 0;
            }
        }

        public bool IsStatUpgrading(int statIndex) => statIndex >= 0 && statIndex < 4 && _statUpgradeEndTicks[statIndex] > 0;
        public bool IsSkillUpgrading(int slotIndex) => slotIndex >= 1 && slotIndex <= 4 && _skillUpgradeEndTicks[slotIndex - 1] > 0;

        public double GetStatUpgradeRemainingSec(int statIndex)
        {
            if (!IsStatUpgrading(statIndex)) return 0.0;
            return Math.Max(0.0, (_statUpgradeEndTicks[statIndex] - DateTime.UtcNow.Ticks) / (double)TimeSpan.TicksPerSecond);
        }

        public double GetSkillUpgradeRemainingSec(int slotIndex)
        {
            if (!IsSkillUpgrading(slotIndex)) return 0.0;
            return Math.Max(0.0, (_skillUpgradeEndTicks[slotIndex - 1] - DateTime.UtcNow.Ticks) / (double)TimeSpan.TicksPerSecond);
        }

        public float GetStatUpgradeProgress(int statIndex)
        {
            if (!IsStatUpgrading(statIndex)) return 0f;
            double rem = GetStatUpgradeRemainingSec(statIndex);
            return Mathf.Clamp01(1f - (float)(rem / Math.Max(1, _statUpgradeTotalSec[statIndex])));
        }

        public float GetSkillUpgradeProgress(int slotIndex)
        {
            if (!IsSkillUpgrading(slotIndex)) return 0f;
            double rem = GetSkillUpgradeRemainingSec(slotIndex);
            return Mathf.Clamp01(1f - (float)(rem / Math.Max(1, _skillUpgradeTotalSec[slotIndex - 1])));
        }

        public static int GetInstantFinishDiamondCost(double remainSeconds)
        {
            if (remainSeconds <= 0.0) return 0;
            // ~1 KC mỗi 30 giây (15p = 30 KC, 1 giờ = 120 KC, 24 giờ = 2,880 KC)
            return Mathf.Max(1, Mathf.CeilToInt((float)(remainSeconds / 30.0)));
        }

        public static string FormatDurationShort(double seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt((float)seconds));
            if (s < 60) return $"{s}s";
            int m = s / 60;
            int rs = s % 60;
            if (m < 60) return rs > 0 ? $"{m}p {rs:00}s" : $"{m}p";
            int h = m / 60;
            int rm = m % 60;
            return $"{h}g {rm:00}p";
        }

        public int GetSkillUpgradeCost(int currentLv)
        {
            if (currentLv < 0 || currentLv >= MaxSkillLevel) return -1;
            return SkillUpgradeCosts[currentLv];
        }

        public int GetSkillLevel(int slotIndex)
        {
            if (slotIndex == 1) return skill1Level;
            if (slotIndex == 2) return skill2Level;
            if (slotIndex == 3) return skill3Level;
            if (slotIndex == 4) return skill4Level;
            return 0;
        }

        public bool CanAffordAnyUpgrade()
        {
            if (RedLootInventory.CanBreakthroughRealm(this)) return true;
            for (int s = 0; s < 4; s++)
            {
                long c = GetStatCostNext(s);
                if (c > 0L && skillPoints >= c) return true;
            }
            for (int k = 1; k <= 4; k++)
            {
                int c = GetSkillUpgradeCost(GetSkillLevel(k));
                if (c > 0 && skillPoints >= c) return true;
            }
            return false;
        }

        public bool TryUpgradeSkillSlot(int slotIndex)
        {
            if (slotIndex < 1 || slotIndex > 4) return false;
            if (IsSkillUpgrading(slotIndex)) return false;

            int curLv = GetSkillLevel(slotIndex);
            int cost = GetSkillUpgradeCost(curLv);
            if (cost < 0 || skillPoints < cost) return false;

            skillPoints -= cost;
            totalSpentPotential += cost;

            int durSec = GetSkillUpgradeDurationSec(curLv);
            if (durSec <= 0)
            {
                CompleteSkillUpgrade(slotIndex);
            }
            else
            {
                _skillUpgradeTotalSec[slotIndex - 1] = durSec;
                _skillUpgradeEndTicks[slotIndex - 1] = DateTime.UtcNow.AddSeconds(durSec).Ticks;
                SaveUpgrades();
            }
            return true;
        }

        private void CompleteSkillUpgrade(int slotIndex)
        {
            int idx = slotIndex - 1;
            if (idx < 0 || idx >= 4) return;
            _skillUpgradeEndTicks[idx] = 0;

            if (slotIndex == 1 && skill1Level < MaxSkillLevel) skill1Level++;
            else if (slotIndex == 2 && skill2Level < MaxSkillLevel) skill2Level++;
            else if (slotIndex == 3 && skill3Level < MaxSkillLevel) skill3Level++;
            else if (slotIndex == 4 && skill4Level < MaxSkillLevel) skill4Level++;

            RecalculateDerivedStats(false);
            SaveUpgrades();
        }

        public bool TryInstantFinishSkillWithDiamonds(int slotIndex)
        {
            if (!IsSkillUpgrading(slotIndex)) return false;
            int gemCost = GetInstantFinishDiamondCost(GetSkillUpgradeRemainingSec(slotIndex));
            if (diamonds < gemCost) return false;

            diamonds -= gemCost;
            CompleteSkillUpgrade(slotIndex);
            return true;
        }

        public bool ApplyAdTimeReductionSkill(int slotIndex, int reduceSeconds = 1800)
        {
            if (!IsSkillUpgrading(slotIndex)) return false;
            int idx = slotIndex - 1;
            _skillUpgradeEndTicks[idx] -= TimeSpan.FromSeconds(reduceSeconds).Ticks;
            if (GetSkillUpgradeRemainingSec(slotIndex) <= 0.0)
                CompleteSkillUpgrade(slotIndex);
            else
                SaveUpgrades();
            return true;
        }

        public bool TryUpgradeStatMulti(int statIndex, int steps)
        {
            if (statIndex < 0 || statIndex >= 4) return false;
            long cost = GetStatMultiCost(statIndex, steps, out int actualSteps);
            if (cost < 0L || actualSteps <= 0 || skillPoints < cost) return false;

            skillPoints -= cost;
            totalSpentPotential += cost;
            _statUpgradeEndTicks[statIndex] = 0;

            switch (statIndex)
            {
                case 0: attackUpgradeLevel = Mathf.Min(MaxAttackUpgradeLevel, attackUpgradeLevel + actualSteps); break;
                case 1: hpUpgradeLevel = Mathf.Min(MaxHpUpgradeLevel, hpUpgradeLevel + actualSteps); break;
                case 2: armorUpgradeLevel = Mathf.Min(MaxArmorUpgradeLevel, armorUpgradeLevel + actualSteps); break;
                case 3:
                    energyUpgradeLevel = Mathf.Min(MaxEnergyUpgradeLevel, energyUpgradeLevel + actualSteps);
                    RecalculateDerivedStats(false);
                    GainEnergy(maxEnergy * 0.25f);
                    SaveUpgrades();
                    return true;
                default: return false;
            }

            RecalculateDerivedStats(false);
            SaveUpgrades();
            return true;
        }

        private void CompleteStatUpgrade(int statIndex)
        {
            if (statIndex < 0 || statIndex >= 4) return;
            _statUpgradeEndTicks[statIndex] = 0;

            switch (statIndex)
            {
                case 0: if (attackUpgradeLevel < MaxAttackUpgradeLevel) attackUpgradeLevel++; break;
                case 1: if (hpUpgradeLevel < MaxHpUpgradeLevel) hpUpgradeLevel++; break;
                case 2: if (armorUpgradeLevel < MaxArmorUpgradeLevel) armorUpgradeLevel++; break;
                case 3:
                    if (energyUpgradeLevel < MaxEnergyUpgradeLevel) energyUpgradeLevel++;
                    RecalculateDerivedStats(false);
                    GainEnergy(maxEnergy * 0.25f);
                    SaveUpgrades();
                    return;
            }

            RecalculateDerivedStats(false);
            SaveUpgrades();
        }

        public bool TryInstantFinishStatWithDiamonds(int statIndex)
        {
            if (!IsStatUpgrading(statIndex)) return false;
            int gemCost = GetInstantFinishDiamondCost(GetStatUpgradeRemainingSec(statIndex));
            if (diamonds < gemCost) return false;

            diamonds -= gemCost;
            CompleteStatUpgrade(statIndex);
            return true;
        }

        public bool ApplyAdTimeReductionStat(int statIndex, int reduceSeconds = 1800)
        {
            if (!IsStatUpgrading(statIndex)) return false;
            _statUpgradeEndTicks[statIndex] -= TimeSpan.FromSeconds(reduceSeconds).Ticks;
            if (GetStatUpgradeRemainingSec(statIndex) <= 0.0)
                CompleteStatUpgrade(statIndex);
            else
                SaveUpgrades();
            return true;
        }

        public void CheckCompletedUpgradeTimers()
        {
            long now = DateTime.UtcNow.Ticks;
            for (int i = 0; i < 4; i++)
            {
                // Tự hoàn tất nếu có timer chỉ số gốc cũ còn sót lại
                if (_statUpgradeEndTicks[i] > 0)
                    CompleteStatUpgrade(i);
                if (_skillUpgradeEndTicks[i] > 0 && now >= _skillUpgradeEndTicks[i])
                    CompleteSkillUpgrade(i + 1);
            }
        }

        public bool TryUpgradeAttack() => TryUpgradeStatMulti(0, 1);
        public bool TryUpgradeHp() => TryUpgradeStatMulti(1, 1);
        public bool TryUpgradeArmor() => TryUpgradeStatMulti(2, 1);
        public bool TryUpgradeEnergy() => TryUpgradeStatMulti(3, 1);

        public void AddSkillPoints(int amount)
        {
            if (amount <= 0) return;
            skillPoints += amount;
            SaveUpgrades();
        }

        public void AddPotentialHit(int amount)
        {
            if (amount <= 0) return;
            skillPoints += amount;
        }

        public void NotifyNewWardrobeItem(string itemName)
        {
            if (string.IsNullOrEmpty(itemName)) return;
            unreadWardrobeItems++;
            lastReceivedWardrobeItem = itemName;
            lastItemToastTimer = 4.2f;
        }

        public void MarkWardrobeSeen()
        {
            unreadWardrobeItems = 0;
        }

        public long TotalSpentSkillPoints => totalSpentPotential;

        public void ResetUpgrades()
        {
            if (totalSpentPotential <= 0 &&
                skill1Level == 0 && skill2Level == 0 && skill3Level == 0 && skill4Level == 0 &&
                attackUpgradeLevel == 0 && hpUpgradeLevel == 0 && armorUpgradeLevel == 0 && energyUpgradeLevel == 0)
                return;

            skillPoints += totalSpentPotential;
            totalSpentPotential = 0;
            skill1Level = 0;
            skill2Level = 0;
            skill3Level = 0;
            skill4Level = 0;
            attackUpgradeLevel = 0;
            hpUpgradeLevel = 0;
            armorUpgradeLevel = 0;
            energyUpgradeLevel = 0;
            RecalculateDerivedStats(false);
            SaveUpgrades();
        }

        private void Update()
        {
            if (currentEnergy < maxEnergy)
            {
                currentEnergy = Mathf.Min(maxEnergy, currentEnergy + energyRegenPerSec * Time.deltaTime);
            }
            if (lastItemToastTimer > 0f)
            {
                lastItemToastTimer = Mathf.Max(0f, lastItemToastTimer - Time.deltaTime);
            }
            CheckCompletedUpgradeTimers();
        }

        public bool TrySpendEnergy(float amount)
        {
            if (currentEnergy < amount) return false;
            currentEnergy -= amount;
            return true;
        }

        public void GainEnergy(float amount)
        {
            currentEnergy = Mathf.Min(maxEnergy, currentEnergy + amount);
        }

        public void TakeDamage(float dmg)
        {
            if (isUntargetable || dmg <= 0f) return;

            // Giảm sát thương theo Giáp + Khả năng chịu đựng (Susanoo Endurance)
            float armorMitigation = 100f / (100f + Mathf.Max(0f, currentArmor));
            float enduranceMitigation = 1f - Mathf.Clamp(currentEndurance, 0f, 0.78f);
            float finalDmg = Mathf.Max(0.5f, dmg * armorMitigation * enduranceMitigation);
            currentHp = Mathf.Max(0f, currentHp - finalDmg);
        }

        public void Heal(float amount)
        {
            if (amount <= 0f) return;
            currentHp = Mathf.Min(maxHp, currentHp + amount);
        }

        private void OnGUI()
        {
            if (hideHud) return;
            EnsureGuiStyles();

            float barW = 260f;
            float barH = 22f;
            float x = 24f;
            float y = 24f;

            // HP Bar (Đổi màu theo trạng thái cường hóa Pháp Tướng / Long Hồn)
            Color hpCol = isSusanooBuffActive ? new Color(0.96f, 0.36f, 0.10f)
                        : isDragonSpiritBuffActive ? new Color(0.98f, 0.48f, 0.12f)
                        : new Color(0.85f, 0.2f, 0.2f);
            string hpTag = isSusanooBuffActive
                ? $"{GameSettingsManager.L("HP [PHÁP TƯỚNG]", "HP [SOVEREIGN]")}: {Mathf.CeilToInt(currentHp)}/{Mathf.RoundToInt(maxHp)}"
                : isDragonSpiritBuffActive
                ? $"{GameSettingsManager.L("HP [LONG HỒN]", "HP [DRAGON]")}: {Mathf.CeilToInt(currentHp)}/{Mathf.RoundToInt(maxHp)}"
                : $"HP: {Mathf.CeilToInt(currentHp)}/{Mathf.RoundToInt(maxHp)}";
            DrawBar(x, y, barW, barH, currentHp / Mathf.Max(1f, maxHp), hpCol, hpTag);

            // Energy Bar (Nội năng / Energy)
            DrawBar(x, y + 30f, barW, barH, currentEnergy / Mathf.Max(1f, maxEnergy), new Color(0.15f, 0.65f, 0.95f),
                $"{GameSettingsManager.L("Nội năng", "Energy")}: {Mathf.FloorToInt(currentEnergy)}/{Mathf.RoundToInt(maxEnergy)}");

            // Huy hiệu gọn hiển thị Công / Giáp / Chịu Đựng ngay bên phải thanh máu
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(x + barW + 10f, y, 238f, 52f), whiteTex);
            GUI.color = isSusanooBuffActive ? new Color(1.0f, 0.86f, 0.32f)
                      : isBladeDomainBuffActive ? new Color(0.35f, 0.96f, 0.90f)
                      : isDragonSpiritBuffActive ? new Color(1.0f, 0.68f, 0.24f)
                      : new Color(0.90f, 0.95f, 1.0f);
            string atkLabel = isSusanooBuffActive
                ? $"{GameSettingsManager.L("Công [PHÁP TƯỚNG]", "ATK [SOVEREIGN]")}: {Mathf.RoundToInt(currentAttack)}"
                : isBladeDomainBuffActive
                ? $"{GameSettingsManager.L("Công [KIẾM VỰC]", "ATK [DOMAIN]")}: {Mathf.RoundToInt(currentAttack)}"
                : isDragonSpiritBuffActive
                ? $"{GameSettingsManager.L("Công [LONG HỒN]", "ATK [DRAGON]")}: {Mathf.RoundToInt(currentAttack)}"
                : $"{GameSettingsManager.L("Công", "ATK")}: {Mathf.RoundToInt(currentAttack)}";
            GUI.Label(new Rect(x + barW + 18f, y + 3f, 220f, 22f),
                $"{atkLabel}   {GameSettingsManager.L("Giáp", "DEF")}: {Mathf.RoundToInt(currentArmor)}", _miniStatStyle);
            GUI.color = isSusanooBuffActive ? new Color(1.0f, 0.58f, 0.24f)
                      : isBladeDomainBuffActive ? new Color(0.45f, 0.88f, 1.0f)
                      : new Color(0.68f, 0.84f, 0.98f);
            GUI.Label(new Rect(x + barW + 18f, y + 26f, 220f, 22f),
                $"{GameSettingsManager.L("Giảm ST", "DMG Red")}: {Mathf.RoundToInt(ArmorDamageReductionPercent)}%   {GameSettingsManager.L("Chịu Đựng", "Tenacity")}: {Mathf.RoundToInt(currentEndurance * 100f)}%", _miniStatStyle);
            GUI.color = Color.white;

            // Gold Coins (Xu Vàng Rồng), Diamonds (Kim Cương) & Red Diamonds (Kim Cương Đỏ Đột Phá) — Top-Right
            float sw = Screen.width;
            Texture2D goldIcon = RedLootInventory.GetGoldCoinIcon();
            Texture2D redGemIcon = RedLootInventory.GetIcon(RedItemKind.RedDiamond);

            if (goldIcon != null)
                GUI.DrawTexture(new Rect(sw - 432f, 20f, 22f, 22f), goldIcon, ScaleMode.ScaleToFit, true);
            GUI.color = new Color(1f, 0.85f, 0.2f);
            GUI.Label(new Rect(sw - 408f, 20f, 130f, 24f), $"{GameSettingsManager.L("Vàng", "Gold")}: {goldCoins:N0}", _currencyStyle);

            GUI.color = new Color(0.35f, 0.92f, 1f);
            GUI.Label(new Rect(sw - 274f, 20f, 126f, 24f), $"💎 {diamonds:N0}", _currencyStyle);

            if (redGemIcon != null)
                GUI.DrawTexture(new Rect(sw - 142f, 20f, 22f, 22f), redGemIcon, ScaleMode.ScaleToFit, true);
            GUI.color = new Color(1.0f, 0.34f, 0.36f);
            GUI.Label(new Rect(sw - 118f, 20f, 94f, 24f), $"x{RedLootInventory.RedDiamondCount}", _currencyStyle);
            GUI.color = Color.white;

            // Events button (Top-Right below currency)
            if (GUI.Button(new Rect(sw - 135f, 50f, 110f, 30f), GameSettingsManager.L("Sự kiện", "Events")))
            {
                Debug.Log(GameSettingsManager.L("Mở bảng Sự kiện!", "Open Events!"));
            }

            // Thông báo ngắn khi vừa nhận đồ mới vào Tủ Đồ
            if (lastItemToastTimer > 0f && !string.IsNullOrEmpty(lastReceivedWardrobeItem))
            {
                float alpha = Mathf.Clamp01(lastItemToastTimer);
                float toastW = Mathf.Min(sw - 48f, 360f);
                float toastH = 30f;
                float toastX = 24f;
                float toastY = 166f;
                GUI.color = new Color(0.12f, 0.06f, 0.22f, 0.88f * alpha);
                GUI.DrawTexture(new Rect(toastX, toastY, toastW, toastH), whiteTex);
                GUI.color = new Color(1.0f, 0.28f, 0.28f, 0.95f * alpha);
                GUI.DrawTexture(new Rect(toastX, toastY, 4f, toastH), whiteTex);
                GUI.color = new Color(1.0f, 0.92f, 0.55f, alpha);
                GUI.Label(new Rect(toastX + 10f, toastY, toastW - 16f, toastH),
                    $"● {GameSettingsManager.L("Nhận đồ mới (Tủ Đồ)", "New Item (Bag)")}: {lastReceivedWardrobeItem}", _miniStatStyle);
                GUI.color = Color.white;
            }
        }

        private void DrawBar(float x, float y, float w, float h, float ratio, Color fillColor, string label)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.65f);
            GUI.DrawTexture(new Rect(x - 2, y - 2, w + 4, h + 4), whiteTex);

            GUI.color = fillColor;
            GUI.DrawTexture(new Rect(x, y, w * Mathf.Clamp01(ratio), h), whiteTex);

            GUI.color = Color.white;
            GUI.Label(new Rect(x, y, w, h), label, _barLabelStyle);
        }
    }
}
