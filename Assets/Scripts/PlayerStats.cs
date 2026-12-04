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

        // Chi phí nâng 9 bậc kỹ năng (Cấp 1->2 ... 9->10) — tăng tiến mượt theo mạch Linh Lực Map 1 -> Map 2
        private static readonly int[] SkillUpgradeCosts = { 300, 800, 1800, 3800, 7500, 14000, 25000, 42000, 70000 };

        // Thời gian chờ nâng cấp 9 bậc kỹ năng (giây) — nhịp độ hợp lý từ 5s đầu game tới 15p ở bậc tối đa
        private static readonly int[] SkillUpgradeDurationsSec = { 5, 15, 30, 60, 120, 240, 420, 600, 900 };

        // Càng cấp cao chiêu + % sát thương gây ra càng rõ rệt nhưng không phá vỡ TTK cuối game (Cấp 1..10 MAX: +0% -> +185%)
        public static readonly int[] SkillDamageBonusPercents = { 0, 12, 25, 40, 58, 78, 100, 125, 152, 185 };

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
        public bool isLavaBurning = false;
        public float lavaBurnIntensity = 0f;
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
        public float equipBonusArmor = 38f;       // Bộ Áo thường: +38 Giáp (cộng thêm Giáp Đỏ khi mặc)
        public float equipBonusHp = 60f;          // Quần thường: +60 HP (cộng thêm Giáp Đỏ khi mặc)
        public float baseCritChance = 0.20f;      // Tỉ lệ chí mạng gốc: 20%
        public float equipBonusCritChance = 0.05f;// Vũ khí cộng thêm: +5% Tỉ lệ chí mạng
        public float baseCritDamage = 1.75f;      // Sát thương chí mạng: 175%
        public float redBonusAttack = 0f;
        public float redBonusArmor = 0f;
        public float passiveMaxHpBonusPercent = 0f;
        public System.Action OnPlayerDamaged;
        public float redBonusHp = 0f;
        public float redBonusEnergy = 0f;
        public float redBonusCritChance = 0f;
        public float redBonusCritDamage = 0f;

        public float CurrentCritChance
        {
            get
            {
                float wCrit = RedLootInventory.HasEquippedRedWeapon(activeHeroClass) ? 0f : equipBonusCritChance;
                float extra = isSusanooBuffActive ? 0.35f
                            : ((isBladeDomainBuffActive || isDragonSpiritBuffActive) ? 0.22f : 0f);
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

        // Hệ số Sức Đánh Gốc + Cấp Độ + Trang Bị + Đột Phá Cảnh Giới & Cường Hóa cân bằng 3 hệ!
        public float BaseAttackMultiplier => Mathf.Max(0.1f, ((baseAttack + LevelBonusAttack + (RedLootInventory.HasEquippedRedWeapon(activeHeroClass) ? 0f : equipBonusAttack) + redBonusAttack) * RedLootInventory.RealmAttackMultiplier) / Mathf.Max(1f, initialBaseAttack + 10f));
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

        public enum HudPopupKind { None, DiamondTopUp, GoldExchange, Quests }

        [Header("Currency")]
        public int goldCoins = 0;
        public int diamonds = 0;
        public string playerName = "NamHuyDev";
        public int playerLevel = 1;
        public long currentExp = 0;
        public System.Action OnSettingsButtonClicked;
        public HudPopupKind activePopup = HudPopupKind.None;
        public bool IsAnyPopupOpen => activePopup != HudPopupKind.None;

        public int questKillsNormal;
        public int questKillsBoss;
        public int questKillsDragonBoss;
        private int _questClaimedMask;
        private Vector2 _questScrollPos;

        private const string PrefPlayerLevel = "Shaderwing_PlayerLevel_v1";
        private const string PrefPlayerExp = "Shaderwing_PlayerExp_v1";
        private const string PrefQuestNormal = "Shaderwing_QNormal_v1";
        private const string PrefQuestBoss = "Shaderwing_QBoss_v1";
        private const string PrefQuestDragon = "Shaderwing_QDragon_v1";
        private const string PrefQuestClaimed = "Shaderwing_QClaimed_v1";
        private float _levelUpBannerTimer;
        private string _levelUpBannerText = "";
        private Texture2D _hudCircleTex;
        private Texture2D _hudRoundRectTex;

        public long ExpToNextLevel => 180L + (long)(playerLevel - 1) * 140L + (long)(playerLevel - 1) * (playerLevel - 1) * 28L;
        public float LevelBonusAttack => Mathf.Max(0, playerLevel - 1) * 12f;
        public float LevelBonusHp => Mathf.Max(0, playerLevel - 1) * 85f;
        public float LevelBonusArmor => Mathf.Max(0, playerLevel - 1) * 14f;
        public float LevelBonusEnergy => Mathf.Max(0, playerLevel - 1) * 18f;

        private const string PrefSkillPoints = "Shaderwing_Potential_v4";
        private const string PrefSkillPoints64 = "Shaderwing_Potential64_v5";
        private const string PrefSpentPotential64 = "Shaderwing_SpentPotential64_v5";
        private const string PrefGoldCoins = "Shaderwing_GoldCoins_v1";
        private const string PrefDiamonds = "Shaderwing_Diamonds_v1";
        private const string PrefStarterPackGranted = "Shaderwing_StarterPack_v1";
        private const string PrefBalanceResetTestGrant = "Shaderwing_RebalanceTestGrant_v1";
        private const string PrefTestGrant10B100M = "Shaderwing_TestGrant10B_100M_v1";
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
        private readonly GUIContent _calcSizeGc = new GUIContent();

        /// <summary>
        /// Cho biết thanh trạng thái đếm ngược / xuất hiện World Boss Rồng bên dưới thanh EXP có đang hiển thị không
        /// (để bảng Quest Tracker tự động dời xuống tránh đè nhau).
        /// </summary>
        public static bool IsNightDragonStatusPillVisible
        {
            get
            {
                float bossSecsLeft = Shaderwing.Procedural.ProceduralSkyIslandMap.CurrentSecondsUntilNightBoss;
                float bossLead = Shaderwing.Procedural.ProceduralSkyIslandMap.BossWarningLeadSeconds;
                if (bossSecsLeft > 0f && bossSecsLeft <= bossLead)
                    return true;
                return Shaderwing.Procedural.ProceduralSkyIslandMap.ActiveInstance != null
                    && Shaderwing.Procedural.ProceduralSkyIslandMap.ActiveInstance.mapThemeId == 0
                    && Shaderwing.Procedural.ProceduralSkyIslandMap.IsCurrentlyNight
                    && ProceduralEnemy.IsNightDragonAlive;
            }
        }

        private void EnsureGuiStyles()
        {
            Font uniFont = GameSettingsManager.GetUnicodeUiFont();
            if (_currencyStyle == null)
            {
                _currencyStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleRight,
                    wordWrap = false,
                    clipping = TextClipping.Overflow,
                    font = uniFont
                };
                _currencyStyle.normal.textColor = Color.white;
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

        private void OnApplicationQuit()
        {
            SaveUpgrades();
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
                skillPoints = 600L;
                totalSpentPotential = 0L;
            }

            goldCoins = Mathf.Max(0, PlayerPrefs.GetInt(PrefGoldCoins, Mathf.Max(1500, goldCoins)));
            diamonds = Mathf.Max(0, PlayerPrefs.GetInt(PrefDiamonds, diamonds));
            playerLevel = Mathf.Max(1, PlayerPrefs.GetInt(PrefPlayerLevel, 1));
            if (long.TryParse(PlayerPrefs.GetString(PrefPlayerExp, "0"), out long parsedExp))
                currentExp = Math.Max(0L, parsedExp);
            questKillsNormal = Mathf.Max(0, PlayerPrefs.GetInt(PrefQuestNormal, 0));
            questKillsBoss = Mathf.Max(0, PlayerPrefs.GetInt(PrefQuestBoss, 0));
            questKillsDragonBoss = Mathf.Max(0, PlayerPrefs.GetInt(PrefQuestDragon, 0));
            _questClaimedMask = PlayerPrefs.GetInt(PrefQuestClaimed, 0);

            // Thu hồi gói TestGrant 10B/100B cũ (nếu còn lưu trong PlayerPrefs) để trả lại mạch cày cuốc chuẩn
            if (PlayerPrefs.GetInt(PrefBalanceResetTestGrant, 0) == 0)
            {
                bool changed = false;
                if (skillPoints >= 5000000L || PlayerPrefs.GetInt(PrefTestGrant10B100M, 0) == 1)
                {
                    if (skillPoints >= 5000000L) skillPoints = 600L;
                    if (totalSpentPotential >= 5000000L)
                    {
                        totalSpentPotential = 0L;
                        attackUpgradeLevel = Mathf.Min(attackUpgradeLevel, 150);
                        hpUpgradeLevel = Mathf.Min(hpUpgradeLevel, 800);
                        armorUpgradeLevel = Mathf.Min(armorUpgradeLevel, 150);
                        energyUpgradeLevel = Mathf.Min(energyUpgradeLevel, 300);
                    }
                    changed = true;
                }
                if (diamonds >= 1000000)
                {
                    diamonds = 100;
                    changed = true;
                }
                PlayerPrefs.SetInt(PrefBalanceResetTestGrant, 1);
                if (changed) SaveUpgrades();
                else PlayerPrefs.Save();
            }

            // Gói Khởi Đầu Tân Thủ chuẩn: 600 Linh Lực + 1,500 Xu Vàng + 100 Kim Cương Xanh
            if (PlayerPrefs.GetInt(PrefStarterPackGranted, 0) == 0)
            {
                skillPoints = Math.Max(skillPoints, 600L);
                goldCoins = Mathf.Max(goldCoins, 1500);
                diamonds = Mathf.Max(diamonds, 100);
                PlayerPrefs.SetInt(PrefStarterPackGranted, 1);
                SaveUpgrades();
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
            PlayerPrefs.SetInt(PrefGoldCoins, goldCoins);
            PlayerPrefs.SetInt(PrefDiamonds, diamonds);
            PlayerPrefs.SetInt(PrefPlayerLevel, playerLevel);
            PlayerPrefs.SetString(PrefPlayerExp, currentExp.ToString());
            PlayerPrefs.SetInt(PrefQuestNormal, questKillsNormal);
            PlayerPrefs.SetInt(PrefQuestBoss, questKillsBoss);
            PlayerPrefs.SetInt(PrefQuestDragon, questKillsDragonBoss);
            PlayerPrefs.SetInt(PrefQuestClaimed, _questClaimedMask);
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

            // 2. Tính Chỉ Số Hiện Tại = (Gốc + Cấp Độ + Trang Bị Đang Mặc) × Đột Phá Cảnh Giới × Cường Hóa 3 hệ!
            float passiveHpMul = 1f + Mathf.Clamp(passiveMaxHpBonusPercent, 0f, 0.25f);
            float totalAtkBase = (baseAttack + LevelBonusAttack + activeNormalWeaponAtk + redBonusAttack) * realmAtkMul;
            float totalHpBase = Mathf.Round((baseMaxHp + LevelBonusHp + activeNormalPantsHp + redBonusHp) * realmDefMul * passiveHpMul);
            float totalArmorBase = (baseArmor + LevelBonusArmor + activeNormalArmorDef + activeNormalBootsDef + redBonusArmor) * realmDefMul;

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

            maxEnergy = Mathf.Round((baseMaxEnergy + LevelBonusEnergy + redBonusEnergy) * realmDefMul);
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
            long baseCost = statIndex == 0 ? 10L : (statIndex == 2 ? 8L : (statIndex == 3 ? 4L : 2L));
            long div = statIndex == 0 ? 25L : (statIndex == 2 ? 35L : (statIndex == 3 ? 60L : 80L));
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
            // Bảo vệ người chơi trong lúc toàn Map 1 đang xem Boss Rồng xuất hiện
            if (ProceduralEnemy.IsMap1DragonIntroActive) return;

            // Giảm sát thương theo Giáp + Khả năng chịu đựng (Susanoo Endurance)
            float armorMitigation = 100f / (100f + Mathf.Max(0f, currentArmor));
            float enduranceMitigation = 1f - Mathf.Clamp(currentEndurance, 0f, 0.78f);
            float finalDmg = Mathf.Max(0.5f, dmg * armorMitigation * enduranceMitigation);
            currentHp = Mathf.Max(0f, currentHp - finalDmg);
            OnPlayerDamaged?.Invoke();
        }

        /// <summary>
        /// Sát thương chuẩn xuyên giáp (dùng cho dung nham / môi trường nguy hiểm).
        /// </summary>
        public void TakeTrueDamage(float dmg)
        {
            if (dmg <= 0f) return;
            currentHp = Mathf.Max(0f, currentHp - dmg);
        }

        public void FullRestoreOnRespawn()
        {
            currentHp = maxHp;
            currentEnergy = maxEnergy;
            isLavaBurning = false;
            lavaBurnIntensity = 0f;
        }

        public void Heal(float amount)
        {
            if (amount <= 0f) return;
            currentHp = Mathf.Min(maxHp, currentHp + amount);
        }

        public void GainExp(long amount)
        {
            if (amount <= 0L) return;
            currentExp += amount;
            bool leveledUp = false;
            int safety = 0;
            while (currentExp >= ExpToNextLevel && safety++ < 50)
            {
                currentExp -= ExpToNextLevel;
                playerLevel++;
                leveledUp = true;
            }
            if (leveledUp)
            {
                RecalculateDerivedStats(true);
                _levelUpBannerText = GameSettingsManager.L(
                    $"★ LÊN CẤP Lv.{playerLevel}! (+12 Công • +85 HP • +14 Giáp • +18 Nội Năng)",
                    $"★ LEVEL UP Lv.{playerLevel}! (+12 ATK • +85 HP • +14 DEF • +18 Energy)");
                _levelUpBannerTimer = 4.0f;
                ProceduralSfxManager.PlayRedLootDrop();
            }
            SaveUpgrades();
        }

        public void RecordEnemyKill(bool isBoss, bool isDragonBoss)
        {
            if (isDragonBoss)
            {
                questKillsDragonBoss++;
                questKillsBoss++;
            }
            else if (isBoss)
            {
                questKillsBoss++;
            }
            else
            {
                questKillsNormal++;
            }
            SaveUpgrades();
        }

        private struct QuestDef
        {
            public string TitleVi;
            public string TitleEn;
            public int Target;
            public int RewardGold;
            public int RewardDiamonds;
            public int RewardRedDiamonds;
            public long RewardExp;
            public int MetricKind; // 0=normal, 1=boss, 2=dragon, 3=level
        }

        private static readonly QuestDef[] AllQuests =
        {
            new QuestDef { TitleVi = "Khởi Đầu Tu Luyện — Hạ 5 Quái Thường", TitleEn = "First Hunt — Defeat 5 Normal Monsters", Target = 5, RewardGold = 1200, RewardExp = 220, MetricKind = 0 },
            new QuestDef { TitleVi = "Sát Thần Diệt Quái — Hạ 20 Quái Thường", TitleEn = "Monster Slayer — Defeat 20 Normal Monsters", Target = 20, RewardGold = 3200, RewardExp = 650, RewardRedDiamonds = 1, MetricKind = 0 },
            new QuestDef { TitleVi = "Chinh Phục Lãnh Chúa — Hạ 3 Boss Khu Vực", TitleEn = "Boss Conqueror — Defeat 3 Area Bosses", Target = 3, RewardGold = 7500, RewardExp = 1600, RewardRedDiamonds = 2, MetricKind = 1 },
            new QuestDef { TitleVi = "Đồ Long Chiến Thần — Hạ 1 Boss Rồng Đêm", TitleEn = "Dragon Slayer — Defeat 1 Night Dragon Boss", Target = 1, RewardGold = 18000, RewardExp = 4000, RewardRedDiamonds = 4, MetricKind = 2 },
            new QuestDef { TitleVi = "Tu Luyện Đột Phá — Đạt Cấp Độ Lv.5", TitleEn = "Cultivation — Reach Level 5", Target = 5, RewardGold = 5000, RewardDiamonds = 150, RewardRedDiamonds = 2, MetricKind = 3 },
            new QuestDef { TitleVi = "Chí Tôn Tuyệt Đỉnh — Đạt Cấp Độ Lv.10", TitleEn = "Supreme Master — Reach Level 10", Target = 10, RewardGold = 22000, RewardDiamonds = 500, RewardRedDiamonds = 5, MetricKind = 3 }
        };

        private int GetQuestProgress(QuestDef q)
        {
            switch (q.MetricKind)
            {
                case 0: return questKillsNormal;
                case 1: return questKillsBoss;
                case 2: return questKillsDragonBoss;
                default: return playerLevel;
            }
        }

        private bool IsQuestClaimed(int idx) => (_questClaimedMask & (1 << idx)) != 0;

        public bool HasAnyClaimableQuest()
        {
            for (int i = 0; i < AllQuests.Length; i++)
            {
                if (!IsQuestClaimed(i) && GetQuestProgress(AllQuests[i]) >= AllQuests[i].Target)
                    return true;
            }
            return false;
        }

        private void ClaimQuestReward(int idx)
        {
            if (idx < 0 || idx >= AllQuests.Length || IsQuestClaimed(idx)) return;
            var q = AllQuests[idx];
            if (GetQuestProgress(q) < q.Target) return;

            _questClaimedMask |= (1 << idx);
            if (q.RewardGold > 0) goldCoins += q.RewardGold;
            if (q.RewardDiamonds > 0) diamonds += q.RewardDiamonds;
            if (q.RewardRedDiamonds > 0) RedLootInventory.AddRedDiamonds(q.RewardRedDiamonds);
            if (q.RewardExp > 0) GainExp(q.RewardExp);
            else SaveUpgrades();

            ProceduralSfxManager.PlayCoinPickup();
            NotifyNewWardrobeItem(GameSettingsManager.L($"Đã nhận thưởng nhiệm vụ!", "Quest reward claimed!"));
        }

        /// <summary>
        /// Kiểm tra điểm chạm/click (tọa độ GUI y=0 ở mép trên) có nằm trên cụm HUD trên hoặc Popup đang mở không,
        /// giúp chặn tuyệt đối việc nhân vật đánh hoặc xoay camera khi nhấn nút UI!
        /// </summary>
        public bool IsPointOverTopHud(Vector2 guiPos)
        {
            if (hideHud) return false;
            if (IsAnyPopupOpen) return true;

            float sw = Screen.width;
            float sh = Screen.height;
            float uiScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.72f, 1.30f);

            // Vùng góc trên trái (Avatar + Thanh HP/Nội năng/EXP)
            if (new Rect(0f, 0f, 320f * uiScale, 100f * uiScale).Contains(guiPos))
                return true;

            // Vùng góc trên phải: hàng Tiền Tệ + Cài Đặt (y = 0..48*u) và cụm 4 nút Sự kiện/Nhiệm vụ/Cửa hàng/Đặc quyền bên trái Minimap (x = sw-376*u..sw-170*u, y = 46..108*u)
            if (new Rect(sw - 450f * uiScale, 0f, 450f * uiScale, 48f * uiScale).Contains(guiPos))
                return true;
            if (new Rect(sw - 378f * uiScale, 46f * uiScale, 210f * uiScale, 62f * uiScale).Contains(guiPos))
                return true;

            return false;
        }

        private void EnsureHudShapes()
        {
            if (_hudCircleTex == null)
            {
                const int s = 64;
                _hudCircleTex = new Texture2D(s, s, TextureFormat.RGBA32, false);
                Color[] cols = new Color[s * s];
                float r = s * 0.5f;
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                        float a = Mathf.Clamp01((r - d) * 1.4f);
                        cols[y * s + x] = new Color(1f, 1f, 1f, a);
                    }
                }
                _hudCircleTex.SetPixels(cols);
                _hudCircleTex.Apply();
            }
            if (_hudRoundRectTex == null)
            {
                const int s = 32;
                _hudRoundRectTex = new Texture2D(s, s, TextureFormat.RGBA32, false);
                Color[] cols = new Color[s * s];
                float rad = 8f;
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - s * 0.5f) - (s * 0.5f - rad));
                        float dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - s * 0.5f) - (s * 0.5f - rad));
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Clamp01((rad - d) * 1.4f);
                        cols[y * s + x] = new Color(1f, 1f, 1f, a);
                    }
                }
                _hudRoundRectTex.SetPixels(cols);
                _hudRoundRectTex.Apply();
            }
        }

        private void DrawHudCircle(Vector2 center, float radius, Color col)
        {
            GUI.color = col;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), _hudCircleTex);
        }

        private void DrawHudPill(Rect r, Color fillCol, Color borderCol)
        {
            GUI.color = borderCol;
            GUI.DrawTexture(new Rect(r.x - 1.5f, r.y - 1.5f, r.width + 3f, r.height + 3f), _hudRoundRectTex);
            GUI.color = fillCol;
            GUI.DrawTexture(r, _hudRoundRectTex);
        }

        private void DrawStylizedAvatarPortrait(Vector2 center, float radius)
        {
            // Khung tròn vàng kim phát sáng + nền đỏ rực + chân dung nhân vật voxel phong cách ảnh mẫu
            DrawHudCircle(center, radius + 3.5f, new Color(1.0f, 0.80f, 0.24f, 0.96f));
            DrawHudCircle(center, radius + 1.2f, new Color(0.32f, 0.10f, 0.08f, 0.98f));
            DrawHudCircle(center, radius, new Color(0.42f, 0.08f, 0.12f, 0.96f));

            float headW = radius * 1.05f;
            float headH = radius * 0.96f;
            float hx = center.x - headW * 0.5f;
            float hy = center.y - headH * 0.42f;
            // Tóc đen gọn gàng (đã bỏ băng đô theo thiết kế nhân vật mới)
            GUI.color = new Color(0.10f, 0.08f, 0.14f);
            GUI.DrawTexture(new Rect(hx - 2f, hy - headH * 0.22f, headW + 4f, headH * 0.36f), whiteTex);
            // Khuôn mặt
            GUI.color = new Color(0.96f, 0.80f, 0.68f);
            GUI.DrawTexture(new Rect(hx, hy, headW, headH * 0.78f), whiteTex);
            // Đôi mắt sáng sắc nét
            float eyeS = headW * 0.18f;
            GUI.color = new Color(0.10f, 0.08f, 0.14f);
            GUI.DrawTexture(new Rect(center.x - headW * 0.28f, hy + headH * 0.32f, eyeS, eyeS), whiteTex);
            GUI.DrawTexture(new Rect(center.x + headW * 0.10f, hy + headH * 0.32f, eyeS, eyeS), whiteTex);
            // Áo giáp vai đỏ-vàng phía dưới cằm
            GUI.color = new Color(0.76f, 0.10f, 0.12f);
            GUI.DrawTexture(new Rect(center.x - radius * 0.65f, hy + headH * 0.76f, radius * 1.30f, radius * 0.32f), whiteTex);
            GUI.color = new Color(0.98f, 0.78f, 0.22f);
            GUI.DrawTexture(new Rect(center.x - radius * 0.18f, hy + headH * 0.76f, radius * 0.36f, radius * 0.24f), whiteTex);

            // Huy hiệu Lv.X vàng kim ở đáy Avatar
            float badgeW = radius * 1.38f;
            float badgeH = 18f;
            Rect bRect = new Rect(center.x - badgeW * 0.5f, center.y + radius - 9f, badgeW, badgeH);
            DrawHudPill(bRect, new Color(0.32f, 0.18f, 0.04f, 0.96f), new Color(1.0f, 0.84f, 0.28f, 0.98f));
            GUI.color = new Color(1.0f, 0.92f, 0.44f);
            _barLabelStyle.fontSize = 11;
            GUI.Label(bRect, $"Lv.{playerLevel}", _barLabelStyle);
            GUI.color = Color.white;
        }

        private static readonly string[] FeatIconsStatic = { "🎁", "📋", "🏪", "👑" };
        private static readonly Color[] FeatBgColsStatic =
        {
            new Color(0.32f, 0.12f, 0.16f, 0.92f),
            new Color(0.12f, 0.18f, 0.34f, 0.92f),
            new Color(0.28f, 0.14f, 0.18f, 0.92f),
            new Color(0.30f, 0.20f, 0.08f, 0.92f)
        };
        private readonly string[] _cachedFeatNames = new string[4];
        private GameLanguage _cachedHudLang = (GameLanguage)(-1);
        private int _cachedHpCur = -1, _cachedHpMax = -1;
        private int _cachedEnCur = -1, _cachedEnMax = -1;
        private long _cachedExpCur = -1, _cachedExpNeed = -1;
        private int _cachedGoldVal = -1, _cachedBlueVal = -1, _cachedRedVal = -1;
        private float _cachedPillScale = -1f;
        private float _cachedGoldW = 88f, _cachedBlueW = 98f, _cachedRedW = 78f;
        private string _cachedHpTag = "";
        private string _cachedEnTag = "";
        private string _cachedExpTag = "";
        private string _cachedGoldTxt = "0";
        private string _cachedBlueTxt = "0";
        private string _cachedRedTxt = "x0";

        private void OnGUI()
        {
            if (GameFlowAndMenuUI.IsMainMenuOpen || ScenePortalTransition.IsTransitioning || ProceduralEnemy.IsMap1DragonIntroActive)
                return;
            bool anyModalOpen = WorldNpcHubManager.IsAnyNpcPanelOpen
                || (MultiClassPlayerController.ActivePlayers.Count > 0
                    && MultiClassPlayerController.ActivePlayers[0] != null
                    && (MultiClassPlayerController.ActivePlayers[0].IsWardrobeOpen
                        || MultiClassPlayerController.ActivePlayers[0].IsSkillPanelOpen
                        || MultiClassPlayerController.ActivePlayers[0].IsSettingsOpen));
            if (hideHud || anyModalOpen) return;

            EventType evType = Event.current.type;
            if (!IsAnyPopupOpen && evType != EventType.Repaint && evType != EventType.MouseDown && evType != EventType.MouseUp)
                return;

            EnsureGuiStyles();
            EnsureHudShapes();

            if (evType == EventType.Repaint && _levelUpBannerTimer > 0f)
                _levelUpBannerTimer = Mathf.Max(0f, _levelUpBannerTimer - Time.deltaTime);

            float sw = Screen.width;
            float sh = Screen.height;
            float uiScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.72f, 1.30f);

            GameLanguage curLang = GameSettingsManager.Language;
            bool langChanged = curLang != _cachedHudLang;
            if (langChanged)
            {
                _cachedHudLang = curLang;
                _cachedFeatNames[0] = GameSettingsManager.L("Sự Kiện", "Events");
                _cachedFeatNames[1] = GameSettingsManager.L("Nhiệm Vụ", "Quests");
                _cachedFeatNames[2] = GameSettingsManager.L("Cửa Hàng", "Shop");
                _cachedFeatNames[3] = GameSettingsManager.L("Đặc Quyền", "VIP");
            }

            // === 1. GÓC TRÊN TRÁI: AVATAR TRÒN VIỀN VÀNG + TÊN + HP + NỘI NĂNG + EXP (Zero-GC Cached Strings!) ===
            float avR = 34f * uiScale;
            Vector2 avCenter = new Vector2(18f * uiScale + avR, 14f * uiScale + avR);
            float infoX = avCenter.x + avR + 10f * uiScale;
            float barW = 216f * uiScale;
            float nameY = 12f * uiScale;
            float hpY = nameY + 23f * uiScale;
            float barH = 19f * uiScale;
            float enY = hpY + barH + 5f * uiScale;
            float expY = enY + barH + 5f * uiScale;
            float expH = 14f * uiScale;
            long needExp = ExpToNextLevel;
            float expRatio = needExp > 0L ? Mathf.Clamp01((float)((double)currentExp / needExp)) : 1f;

            if (evType == EventType.Repaint)
            {
                DrawStylizedAvatarPortrait(avCenter, avR);

                GUI.color = Color.white;
                _miniStatStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(15 * uiScale));
                GUI.Label(new Rect(infoX + 2f, nameY, barW, 22f * uiScale), playerName, _miniStatStyle);

                int hpCurInt = Mathf.CeilToInt(currentHp);
                int hpMaxInt = Mathf.RoundToInt(maxHp);
                if (hpCurInt != _cachedHpCur || hpMaxInt != _cachedHpMax)
                {
                    _cachedHpCur = hpCurInt;
                    _cachedHpMax = hpMaxInt;
                    _cachedHpTag = $"HP: {hpCurInt} / {hpMaxInt}";
                }

                Color hpCol = isSusanooBuffActive ? new Color(0.98f, 0.40f, 0.12f)
                            : isDragonSpiritBuffActive ? new Color(0.98f, 0.50f, 0.14f)
                            : new Color(0.92f, 0.22f, 0.28f);
                DrawBar(infoX, hpY, barW, barH, currentHp / Mathf.Max(1f, maxHp), hpCol, _cachedHpTag, "❤", new Color(1.0f, 0.36f, 0.42f));

                int enCurInt = Mathf.FloorToInt(currentEnergy);
                int enMaxInt = Mathf.RoundToInt(maxEnergy);
                if (enCurInt != _cachedEnCur || enMaxInt != _cachedEnMax || langChanged)
                {
                    _cachedEnCur = enCurInt;
                    _cachedEnMax = enMaxInt;
                    _cachedEnTag = $"{GameSettingsManager.L("Nội năng", "Energy")}: {enCurInt} / {enMaxInt}";
                }
                DrawBar(infoX, enY, barW, barH, currentEnergy / Mathf.Max(1f, maxEnergy), new Color(0.16f, 0.64f, 0.98f), _cachedEnTag, "⚡", new Color(0.45f, 0.92f, 1.0f));

                if (currentExp != _cachedExpCur || needExp != _cachedExpNeed)
                {
                    _cachedExpCur = currentExp;
                    _cachedExpNeed = needExp;
                    _cachedExpTag = $"EXP: {currentExp:N0} / {needExp:N0} ({Mathf.FloorToInt(expRatio * 100f)}%)";
                }
                DrawBar(infoX, expY, barW, expH, expRatio, new Color(0.96f, 0.72f, 0.14f), _cachedExpTag, "★", new Color(1.0f, 0.88f, 0.30f));
            }

            // Bộ đếm ngược 1 phút trước khi World Boss Rồng xuất hiện — đặt gọn bên dưới thanh Quick Audio (y = 130 * uiScale)
            float bossSecsLeft = Shaderwing.Procedural.ProceduralSkyIslandMap.CurrentSecondsUntilNightBoss;
            float bossLead = Shaderwing.Procedural.ProceduralSkyIslandMap.BossWarningLeadSeconds;
            if (bossSecsLeft > 0f && bossSecsLeft <= bossLead)
            {
                float cdY = 130f * uiScale;
                float cdH = 20f * uiScale;
                int totalSec = Mathf.Clamp(Mathf.CeilToInt(bossSecsLeft), 0, 60);
                int mm = totalSec / 60;
                int ss = totalSec % 60;
                float ratio = Mathf.Clamp01(bossSecsLeft / bossLead);
                bool urgent = totalSec <= 10;
                float blink = urgent ? (0.68f + 0.32f * Mathf.Sin(Time.unscaledTime * 11f)) : 1f;
                Color barFillCol = Color.Lerp(new Color(0.96f, 0.18f, 0.14f), new Color(1.0f, 0.54f, 0.12f), ratio);
                Color borderCol = urgent
                    ? new Color(1.0f, 0.24f, 0.18f, 0.96f * blink)
                    : new Color(1.0f, 0.72f, 0.22f, 0.92f);

                Rect cdRect = new Rect(infoX, cdY, barW, cdH);
                DrawHudPill(cdRect, new Color(0.14f, 0.04f, 0.04f, 0.92f), borderCol);
                float fillW = Mathf.Max(0f, (barW - 4f) * ratio);
                if (fillW > 1f)
                {
                    GUI.color = new Color(barFillCol.r, barFillCol.g, barFillCol.b, 0.85f * blink);
                    GUI.DrawTexture(new Rect(infoX + 2f, cdY + 2f, fillW, cdH - 4f), Texture2D.whiteTexture);
                }
                GUI.color = new Color(1.0f, 0.95f, 0.72f);
                _barLabelStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.5f * uiScale));
                string cdLabel = GameSettingsManager.L(
                    $"🐉 Boss Rồng xuất hiện: {mm:00}:{ss:00}",
                    $"🐉 Dragon Boss in: {mm:00}:{ss:00}");
                GUI.Label(cdRect, cdLabel, _barLabelStyle);
                GUI.color = Color.white;
            }
            else if (Shaderwing.Procedural.ProceduralSkyIslandMap.ActiveInstance != null &&
                     Shaderwing.Procedural.ProceduralSkyIslandMap.ActiveInstance.mapThemeId == 0 &&
                     Shaderwing.Procedural.ProceduralSkyIslandMap.IsCurrentlyNight &&
                     ProceduralEnemy.IsNightDragonAlive)
            {
                float cdY = 130f * uiScale;
                float cdH = 19f * uiScale;
                Rect liveRect = new Rect(infoX, cdY, barW, cdH);
                float pulse = 0.78f + 0.22f * Mathf.Sin(Time.unscaledTime * 5.5f);
                DrawHudPill(liveRect, new Color(0.22f, 0.04f, 0.06f, 0.92f), new Color(1.0f, 0.28f, 0.22f, pulse));
                GUI.color = new Color(1.0f, 0.86f, 0.36f);
                _barLabelStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * uiScale));
                GUI.Label(liveRect, GameSettingsManager.L("🔥 Xích Diễm Long Vương Đã Xuất Hiện!", "🔥 Crimson Dragon Lord Has Arrived!"), _barLabelStyle);
                GUI.color = Color.white;
            }

            // === 2. GÓC TRÊN PHẢI: 3 THẺ TIỀN TỆ GẦN NHAU + NÚT CÀI ĐẶT ⚙ TRÒN (Zero-GC Cached Widths!) ===
            Texture2D goldIcon = RedLootInventory.GetGoldCoinIcon();
            Texture2D blueGemIcon = RedLootInventory.GetBlueDiamondIcon();
            Texture2D redGemIcon = RedLootInventory.GetIcon(RedItemKind.RedDiamond);

            float pillH = 29f * uiScale;
            float pillY = 14f * uiScale;
            float gap = 7f * uiScale;
            float iconSize = 21f * uiScale;
            float plusW = 16f * uiScale;
            float cfgR = 17f * uiScale;
            Vector2 cfgCenter = new Vector2(sw - 16f * uiScale - cfgR, pillY + pillH * 0.5f);

            _currencyStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13 * uiScale));
            int curRedCount = RedLootInventory.RedDiamondCount;
            bool scaleChanged = Mathf.Abs(uiScale - _cachedPillScale) > 0.005f;
            if (goldCoins != _cachedGoldVal || diamonds != _cachedBlueVal || curRedCount != _cachedRedVal || scaleChanged)
            {
                _cachedPillScale = uiScale;
                if (goldCoins != _cachedGoldVal) { _cachedGoldVal = goldCoins; _cachedGoldTxt = $"{goldCoins:N0}"; }
                if (diamonds != _cachedBlueVal) { _cachedBlueVal = diamonds; _cachedBlueTxt = $"{diamonds:N0}"; }
                if (curRedCount != _cachedRedVal) { _cachedRedVal = curRedCount; _cachedRedTxt = $"x{curRedCount}"; }

                _calcSizeGc.text = _cachedRedTxt;
                _cachedRedW = Mathf.Max(78f * uiScale, _currencyStyle.CalcSize(_calcSizeGc).x + iconSize + plusW + 20f * uiScale);
                _calcSizeGc.text = _cachedBlueTxt;
                _cachedBlueW = Mathf.Max(98f * uiScale, _currencyStyle.CalcSize(_calcSizeGc).x + iconSize + plusW + 20f * uiScale);
                _calcSizeGc.text = _cachedGoldTxt;
                _cachedGoldW = Mathf.Max(88f * uiScale, _currencyStyle.CalcSize(_calcSizeGc).x + iconSize + plusW + 20f * uiScale);
            }

            string goldTxt = _cachedGoldTxt;
            string blueTxt = _cachedBlueTxt;
            string redTxt = _cachedRedTxt;
            float redW = _cachedRedW;
            float blueW = _cachedBlueW;
            float goldW = _cachedGoldW;

            float redX = cfgCenter.x - cfgR - gap - redW;
            float blueX = redX - gap - blueW;
            float goldX = blueX - gap - goldW;

            // Pill 1: Vàng (Nhấn để mở bảng Quy Đổi Vàng bằng Kim Cương!)
            Rect goldPillRect = new Rect(goldX, pillY, goldW, pillH);
            DrawHudPill(goldPillRect, new Color(0.07f, 0.08f, 0.18f, 0.92f), new Color(0.96f, 0.78f, 0.24f, 0.82f));
            GUI.color = Color.white;
            if (goldIcon != null) GUI.DrawTexture(new Rect(goldX + 5f * uiScale, pillY + (pillH - iconSize) * 0.5f, iconSize, iconSize), goldIcon, ScaleMode.ScaleToFit, true);
            GUI.color = new Color(1f, 0.90f, 0.34f);
            GUI.Label(new Rect(goldX + iconSize + 6f * uiScale, pillY, goldW - iconSize - plusW - 10f * uiScale, pillH), goldTxt, _currencyStyle);
            GUI.color = new Color(1f, 0.86f, 0.28f);
            _barLabelStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(15 * uiScale));
            GUI.Label(new Rect(goldX + goldW - plusW - 3f * uiScale, pillY - 1f, plusW, pillH), "+", _barLabelStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(goldPillRect, ""))
                activePopup = activePopup == HudPopupKind.GoldExchange ? HudPopupKind.None : HudPopupKind.GoldExchange;

            // Pill 2: Kim Cương Xanh (Nhấn để mở mục Nạp Kim Cương!)
            Rect bluePillRect = new Rect(blueX, pillY, blueW, pillH);
            DrawHudPill(bluePillRect, new Color(0.07f, 0.08f, 0.18f, 0.92f), new Color(0.32f, 0.84f, 1.0f, 0.82f));
            GUI.color = Color.white;
            if (blueGemIcon != null) GUI.DrawTexture(new Rect(blueX + 5f * uiScale, pillY + (pillH - iconSize) * 0.5f, iconSize, iconSize), blueGemIcon, ScaleMode.ScaleToFit, true);
            GUI.color = new Color(0.48f, 0.95f, 1f);
            GUI.Label(new Rect(blueX + iconSize + 6f * uiScale, pillY, blueW - iconSize - plusW - 10f * uiScale, pillH), blueTxt, _currencyStyle);
            GUI.color = new Color(0.75f, 0.96f, 1f);
            GUI.Label(new Rect(blueX + blueW - plusW - 3f * uiScale, pillY - 1f, plusW, pillH), "+", _barLabelStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(bluePillRect, ""))
                activePopup = activePopup == HudPopupKind.DiamondTopUp ? HudPopupKind.None : HudPopupKind.DiamondTopUp;

            // Pill 3: Kim Cương Đỏ
            DrawHudPill(new Rect(redX, pillY, redW, pillH), new Color(0.14f, 0.06f, 0.14f, 0.94f), new Color(1.0f, 0.34f, 0.38f, 0.86f));
            GUI.color = Color.white;
            if (redGemIcon != null) GUI.DrawTexture(new Rect(redX + 5f * uiScale, pillY + (pillH - iconSize) * 0.5f, iconSize, iconSize), redGemIcon, ScaleMode.ScaleToFit, true);
            GUI.color = new Color(1.0f, 0.44f, 0.46f);
            GUI.Label(new Rect(redX + iconSize + 6f * uiScale, pillY, redW - iconSize - plusW - 10f * uiScale, pillH), redTxt, _currencyStyle);
            GUI.color = new Color(1.0f, 0.70f, 0.72f);
            GUI.Label(new Rect(redX + redW - plusW - 3f * uiScale, pillY - 1f, plusW, pillH), "+", _barLabelStyle);

            // Nút Cài Đặt ⚙ hình tròn góc trên cùng bên phải
            DrawHudCircle(cfgCenter, cfgR + 2f, new Color(0.45f, 0.62f, 1.0f, 0.90f));
            DrawHudCircle(cfgCenter, cfgR, new Color(0.10f, 0.12f, 0.28f, 0.95f));
            GUI.color = Color.white;
            _barLabelStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(18 * uiScale));
            GUI.Label(new Rect(cfgCenter.x - cfgR, cfgCenter.y - cfgR, cfgR * 2f, cfgR * 2f), "⚙", _barLabelStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(new Rect(cfgCenter.x - cfgR, cfgCenter.y - cfgR, cfgR * 2f, cfgR * 2f), ""))
            {
                activePopup = HudPopupKind.None;
                OnSettingsButtonClicked?.Invoke();
            }

            // === 3. HÀNG 4 NÚT TRÒN VIỀN VÀNG BÊN TRÁI MINIMAP: Sự Kiện | Nhiệm Vụ | Cửa Hàng | Đặc Quyền ===
            float featR = 19f * uiScale;
            float featGap = 52f * uiScale;
            float featY = 69f * uiScale;
            float featStartX = sw - 172f * uiScale - featR - featGap * 3f;
            string[] featIcons = FeatIconsStatic;
            string[] featNames = _cachedFeatNames;
            Color[] featBgCols = FeatBgColsStatic;

            bool hasQuestDot = HasAnyClaimableQuest();
            for (int f = 0; f < 4; f++)
            {
                Vector2 fc = new Vector2(featStartX + f * featGap, featY);
                DrawHudCircle(fc, featR + 2.2f, new Color(0.98f, 0.78f, 0.26f, 0.92f));
                DrawHudCircle(fc, featR, featBgCols[f]);

                GUI.color = new Color(1.0f, 0.92f, 0.62f);
                _barLabelStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(17 * uiScale));
                GUI.Label(new Rect(fc.x - featR, fc.y - featR, featR * 2f, featR * 2f), featIcons[f], _barLabelStyle);

                // Chấm đỏ thông báo nhỏ góc trên phải nút (Nhiệm vụ chỉ báo khi có thưởng chờ nhận!)
                if (f != 1 || hasQuestDot)
                {
                    Vector2 dotC = fc + new Vector2(featR * 0.72f, -featR * 0.72f);
                    DrawHudCircle(dotC, 5.5f * uiScale, new Color(0.96f, 0.16f, 0.20f, 0.98f));
                }

                // Nhãn dưới nút
                GUI.color = Color.white;
                _barLabelStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.5f * uiScale));
                GUI.Label(new Rect(fc.x - 32f * uiScale, fc.y + featR + 1f, 64f * uiScale, 16f * uiScale), featNames[f], _barLabelStyle);

                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(new Rect(fc.x - featR, fc.y - featR, featR * 2f, featR * 2f), ""))
                {
                    if (f == 1)
                        activePopup = activePopup == HudPopupKind.Quests ? HudPopupKind.None : HudPopupKind.Quests;
                    else if (f == 2)
                        WorldNpcHubManager.ShowNpcDirectionToast(WorldNpcKind.SakuraMerchant);
                    else if (f == 3)
                        activePopup = activePopup == HudPopupKind.DiamondTopUp ? HudPopupKind.None : HudPopupKind.DiamondTopUp;
                    else
                        NotifyNewWardrobeItem($"{featNames[f]} — {GameSettingsManager.L("Săn Boss Rồng Đêm x2 Tỉ Lệ Đồ Đỏ!", "Night Dragon Boss x2 Red Drop!")}");
                }
            }
            GUI.color = Color.white;

            // Vẽ Popup đang mở (Nạp Kim Cương / Quy Đổi Vàng / Nhiệm Vụ Chuyên Sâu)
            if (IsAnyPopupOpen)
                DrawActiveHudPopup(sw, sh, uiScale, goldIcon, blueGemIcon, redGemIcon);

            // Banner ăn mừng LÊN CẤP nổi bật ở giữa phía trên màn hình
            if (_levelUpBannerTimer > 0f && !string.IsNullOrEmpty(_levelUpBannerText))
            {
                float alpha = Mathf.Clamp01(_levelUpBannerTimer);
                float bw = Mathf.Min(sw - 80f, 520f * uiScale);
                float bh = 38f * uiScale;
                Rect br = new Rect((sw - bw) * 0.5f, 76f * uiScale, bw, bh);
                DrawHudPill(br, new Color(0.24f, 0.12f, 0.04f, 0.92f * alpha), new Color(1.0f, 0.86f, 0.26f, 0.98f * alpha));
                GUI.color = new Color(1.0f, 0.94f, 0.46f, alpha);
                _barLabelStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(14 * uiScale));
                GUI.Label(br, _levelUpBannerText, _barLabelStyle);
                GUI.color = Color.white;
            }

            // Thông báo ngắn khi vừa nhận đồ mới vào Tủ Đồ (đặt bên dưới bảng Quest Tracker để không đè lên thanh Quick Audio hay Quest)
            if (lastItemToastTimer > 0f && !string.IsNullOrEmpty(lastReceivedWardrobeItem))
            {
                float alpha = Mathf.Clamp01(lastItemToastTimer);
                float toastW = Mathf.Min(sw - 48f, 340f * uiScale);
                float toastH = 28f * uiScale;
                float toastX = infoX;
                float toastY = (IsNightDragonStatusPillVisible ? 262f : 238f) * uiScale;
                GUI.color = new Color(0.12f, 0.06f, 0.22f, 0.88f * alpha);
                GUI.DrawTexture(new Rect(toastX, toastY, toastW, toastH), whiteTex);
                GUI.color = new Color(1.0f, 0.28f, 0.28f, 0.95f * alpha);
                GUI.DrawTexture(new Rect(toastX, toastY, 4f, toastH), whiteTex);
                GUI.color = new Color(1.0f, 0.92f, 0.55f, alpha);
                GUI.Label(new Rect(toastX + 10f, toastY, toastW - 16f, toastH),
                    $"● {lastReceivedWardrobeItem}", _miniStatStyle);
                GUI.color = Color.white;
            }
        }

        private void DrawBar(float x, float y, float w, float h, float ratio, Color fillColor, string label, string icon = null, Color? iconColor = null)
        {
            DrawHudPill(new Rect(x, y, w, h), new Color(0.06f, 0.06f, 0.14f, 0.88f), new Color(0.92f, 0.76f, 0.34f, 0.42f));

            float fillW = Mathf.Max(0f, (w - 2f) * Mathf.Clamp01(ratio));
            if (fillW > 1f)
            {
                GUI.color = fillColor;
                GUI.DrawTexture(new Rect(x + 1f, y + 1f, fillW, h - 2f), _hudRoundRectTex);
                // Dải sáng bóng nhẹ nửa trên thanh bar
                GUI.color = new Color(1f, 1f, 1f, 0.18f);
                GUI.DrawTexture(new Rect(x + 2f, y + 1f, Mathf.Max(0f, fillW - 2f), (h - 2f) * 0.45f), whiteTex);
            }

            if (!string.IsNullOrEmpty(icon))
            {
                GUI.color = iconColor ?? Color.white;
                _barLabelStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(h * 0.72f));
                GUI.Label(new Rect(x + 4f, y, h, h), icon, _barLabelStyle);
            }

            GUI.color = Color.white;
            _barLabelStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(h * 0.62f));
            GUI.Label(new Rect(x + 14f, y, w - 16f, h), label, _barLabelStyle);
        }

        private void DrawActiveHudPopup(float sw, float sh, float uiScale, Texture2D goldIcon, Texture2D blueGemIcon, Texture2D redGemIcon)
        {
            // Nền phủ tối toàn màn hình chặn xuyên click xuống game
            GUI.color = new Color(0.02f, 0.02f, 0.06f, 0.68f);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), whiteTex);

            float pw = Mathf.Min(sw * 0.82f, 620f * uiScale);
            float ph = Mathf.Min(sh * 0.78f, 440f * uiScale);
            float px = (sw - pw) * 0.5f;
            float py = (sh - ph) * 0.5f;
            float pad = 18f * uiScale;

            // Khung Fantasy xanh tím sâu + viền vàng kim hoàng gia
            DrawHudPill(new Rect(px, py, pw, ph), new Color(0.06f, 0.07f, 0.16f, 0.97f), new Color(0.96f, 0.76f, 0.26f, 0.96f));

            // Header tiêu đề + Nút đóng đỏ X
            string title = activePopup == HudPopupKind.DiamondTopUp
                ? GameSettingsManager.L("◆ NẠP KIM CƯƠNG XANH", "◆ TOP UP DIAMONDS")
                : activePopup == HudPopupKind.GoldExchange
                ? GameSettingsManager.L("◆ QUY ĐỔI VÀNG BẰNG KIM CƯƠNG", "◆ EXCHANGE DIAMONDS FOR GOLD")
                : GameSettingsManager.L("◆ HỆ THỐNG NHIỆM VỤ CHIẾN THẦN", "◆ WARRIOR QUESTS");

            GUI.color = new Color(1.0f, 0.88f, 0.36f);
            _barLabelStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(19 * uiScale));
            TextAnchor oldAlign = _barLabelStyle.alignment;
            _barLabelStyle.alignment = TextAnchor.MiddleLeft;
            GUI.Label(new Rect(px + pad, py + 12f * uiScale, pw - 70f * uiScale, 32f * uiScale), title, _barLabelStyle);
            _barLabelStyle.alignment = oldAlign;

            float closeS = 30f * uiScale;
            Rect closeRect = new Rect(px + pw - pad - closeS, py + 12f * uiScale, closeS, closeS);
            DrawHudPill(closeRect, new Color(0.84f, 0.18f, 0.20f, 0.98f), new Color(1.0f, 0.80f, 0.34f, 0.90f));
            GUI.color = Color.white;
            _barLabelStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(15 * uiScale));
            GUI.Label(closeRect, "✕", _barLabelStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(closeRect, ""))
            {
                activePopup = HudPopupKind.None;
                return;
            }

            GUI.color = new Color(0.95f, 0.76f, 0.28f, 0.45f);
            GUI.DrawTexture(new Rect(px + pad, py + 50f * uiScale, pw - pad * 2f, 1.4f), whiteTex);

            float bodyY = py + 60f * uiScale;
            float bodyH = ph - 76f * uiScale;
            float bodyW = pw - pad * 2f;

            if (activePopup == HudPopupKind.DiamondTopUp)
            {
                // 4 Gói Nạp Kim Cương Xanh (2x2 lưới đẹp mắt)
                string[] packNames = { "Gói Tân Thủ", "Gói Chiến Thần", "Gói Long Đế", "Gói Chí Tôn" };
                int[] baseGems = { 1000, 5000, 20000, 100000 };
                int[] bonusGems = { 200, 1500, 8000, 50000 };
                string[] prices = { "20,000đ", "100,000đ", "400,000đ", "1,500,000đ" };

                float gapX = 14f * uiScale;
                float gapY = 14f * uiScale;
                float cardW = (bodyW - gapX) * 0.5f;
                float cardH = (bodyH - gapY) * 0.5f;

                for (int i = 0; i < 4; i++)
                {
                    int col = i % 2;
                    int row = i / 2;
                    Rect cr = new Rect(px + pad + col * (cardW + gapX), bodyY + row * (cardH + gapY), cardW, cardH);
                    DrawHudPill(cr, new Color(0.08f, 0.14f, 0.28f, 0.95f), new Color(0.35f, 0.86f, 1.0f, 0.82f));

                    GUI.color = new Color(1.0f, 0.88f, 0.36f);
                    _barLabelStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13.5f * uiScale));
                    GUI.Label(new Rect(cr.x + 8f, cr.y + 8f * uiScale, cr.width - 16f, 22f * uiScale), packNames[i], _barLabelStyle);

                    if (blueGemIcon != null)
                    {
                        GUI.color = Color.white;
                        float isize = 44f * uiScale;
                        GUI.DrawTexture(new Rect(cr.x + 18f * uiScale, cr.y + 38f * uiScale, isize, isize), blueGemIcon, ScaleMode.ScaleToFit, true);
                    }

                    GUI.color = new Color(0.45f, 0.96f, 1.0f);
                    _barLabelStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(16 * uiScale));
                    GUI.Label(new Rect(cr.x + 68f * uiScale, cr.y + 38f * uiScale, cr.width - 76f * uiScale, 24f * uiScale),
                        $"+{baseGems[i]:N0} KC", _barLabelStyle);

                    GUI.color = new Color(0.45f, 1.0f, 0.62f);
                    _barLabelStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.5f * uiScale));
                    GUI.Label(new Rect(cr.x + 68f * uiScale, cr.y + 62f * uiScale, cr.width - 76f * uiScale, 20f * uiScale),
                        $"Tặng thêm +{bonusGems[i]:N0} KC", _barLabelStyle);

                    Rect btnR = new Rect(cr.x + 16f * uiScale, cr.yMax - 38f * uiScale, cr.width - 32f * uiScale, 28f * uiScale);
                    DrawHudPill(btnR, new Color(0.94f, 0.70f, 0.16f, 0.98f), new Color(1.0f, 0.94f, 0.56f, 0.95f));
                    GUI.color = new Color(0.12f, 0.06f, 0.02f);
                    _barLabelStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(12.5f * uiScale));
                    GUI.Label(btnR, $"NẠP NGAY • {prices[i]}", _barLabelStyle);
                    GUI.color = new Color(1f, 1f, 1f, 0f);
                    if (GUI.Button(btnR, ""))
                    {
                        int total = baseGems[i] + bonusGems[i];
                        diamonds += total;
                        SaveUpgrades();
                        ProceduralSfxManager.PlayCoinPickup();
                        NotifyNewWardrobeItem($"Nạp thành công +{total:N0} Kim Cương Xanh!");
                    }
                }
            }
            else if (activePopup == HudPopupKind.GoldExchange)
            {
                // 4 Gói Quy Đổi Vàng Bằng Kim Cương Xanh (khớp kinh tế mới, không lạm phát)
                int[] costGems = { 50, 200, 500, 1500 };
                int[] gainGold = { 2500, 11000, 30000, 100000 };
                string[] tags = { "Gói Cơ Bản", "Ưu đãi +10%", "Ưu đãi +20%", "Siêu Hời +33%" };

                float gapX = 14f * uiScale;
                float gapY = 14f * uiScale;
                float cardW = (bodyW - gapX) * 0.5f;
                float cardH = (bodyH - gapY) * 0.5f;

                for (int i = 0; i < 4; i++)
                {
                    int col = i % 2;
                    int row = i / 2;
                    Rect cr = new Rect(px + pad + col * (cardW + gapX), bodyY + row * (cardH + gapY), cardW, cardH);
                    DrawHudPill(cr, new Color(0.16f, 0.11f, 0.07f, 0.95f), new Color(0.98f, 0.78f, 0.24f, 0.85f));

                    GUI.color = new Color(0.48f, 1.0f, 0.66f);
                    _barLabelStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12f * uiScale));
                    GUI.Label(new Rect(cr.x + 8f, cr.y + 8f * uiScale, cr.width - 16f, 20f * uiScale), tags[i], _barLabelStyle);

                    if (goldIcon != null)
                    {
                        GUI.color = Color.white;
                        float isize = 44f * uiScale;
                        GUI.DrawTexture(new Rect(cr.x + 18f * uiScale, cr.y + 36f * uiScale, isize, isize), goldIcon, ScaleMode.ScaleToFit, true);
                    }

                    GUI.color = new Color(1.0f, 0.88f, 0.28f);
                    _barLabelStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(16 * uiScale));
                    GUI.Label(new Rect(cr.x + 68f * uiScale, cr.y + 42f * uiScale, cr.width - 76f * uiScale, 28f * uiScale),
                        $"+{gainGold[i]:N0} Vàng", _barLabelStyle);

                    bool canAfford = diamonds >= costGems[i];
                    Rect btnR = new Rect(cr.x + 16f * uiScale, cr.yMax - 38f * uiScale, cr.width - 32f * uiScale, 28f * uiScale);
                    DrawHudPill(btnR, canAfford ? new Color(0.18f, 0.58f, 0.96f, 0.98f) : new Color(0.24f, 0.24f, 0.30f, 0.90f),
                        canAfford ? new Color(0.55f, 0.94f, 1.0f, 0.95f) : new Color(0.45f, 0.45f, 0.52f, 0.65f));
                    GUI.color = canAfford ? Color.white : new Color(0.68f, 0.68f, 0.74f);
                    _barLabelStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(12.5f * uiScale));
                    GUI.Label(btnR, $"ĐỔI BẰNG {costGems[i]:N0} KC", _barLabelStyle);
                    if (canAfford)
                    {
                        GUI.color = new Color(1f, 1f, 1f, 0f);
                        if (GUI.Button(btnR, ""))
                        {
                            diamonds -= costGems[i];
                            goldCoins += gainGold[i];
                            SaveUpgrades();
                            ProceduralSfxManager.PlayCoinPickup();
                            NotifyNewWardrobeItem($"Quy đổi thành công +{gainGold[i]:N0} Vàng!");
                        }
                    }
                }
            }
            else if (activePopup == HudPopupKind.Quests)
            {
                // Danh sách 6 Nhiệm Vụ Chuyên Sâu có thanh tiến độ thực + nút Nhận Thưởng!
                float rowH = 66f * uiScale;
                float rowGap = 8f * uiScale;
                float contentH = AllQuests.Length * (rowH + rowGap);
                float innerW = bodyW - 18f * uiScale;

                _questScrollPos = GUI.BeginScrollView(new Rect(px + pad, bodyY, bodyW, bodyH), _questScrollPos, new Rect(0f, 0f, innerW, contentH));
                for (int i = 0; i < AllQuests.Length; i++)
                {
                    var q = AllQuests[i];
                    int cur = GetQuestProgress(q);
                    bool done = cur >= q.Target;
                    bool claimed = IsQuestClaimed(i);
                    Rect rr = new Rect(2f, i * (rowH + rowGap) + 2f, innerW - 4f, rowH - 2f);

                    DrawHudPill(rr,
                        claimed ? new Color(0.08f, 0.14f, 0.12f, 0.88f) : (done ? new Color(0.22f, 0.14f, 0.08f, 0.96f) : new Color(0.09f, 0.11f, 0.22f, 0.94f)),
                        claimed ? new Color(0.32f, 0.68f, 0.45f, 0.55f) : (done ? new Color(1.0f, 0.86f, 0.28f, 0.96f) : new Color(0.36f, 0.44f, 0.70f, 0.65f)));

                    float btnW = 112f * uiScale;
                    float textW = rr.width - btnW - 24f * uiScale;

                    _barLabelStyle.alignment = TextAnchor.MiddleLeft;
                    GUI.color = new Color(1.0f, 0.92f, 0.52f);
                    _barLabelStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(12.5f * uiScale));
                    string qTitle = GameSettingsManager.IsEnglish ? q.TitleEn : q.TitleVi;
                    GUI.Label(new Rect(rr.x + 12f * uiScale, rr.y + 6f * uiScale, textW, 20f * uiScale), qTitle, _barLabelStyle);

                    // Chuỗi phần thưởng
                    string rewardStr = $"Thưởng: +{q.RewardGold:N0} Vàng";
                    if (q.RewardExp > 0) rewardStr += $" • +{q.RewardExp:N0} EXP";
                    if (q.RewardDiamonds > 0) rewardStr += $" • +{q.RewardDiamonds:N0} KC";
                    if (q.RewardRedDiamonds > 0) rewardStr += $" • +{q.RewardRedDiamonds} KC Đỏ";
                    GUI.color = new Color(0.68f, 0.94f, 1.0f);
                    _barLabelStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.8f * uiScale));
                    GUI.Label(new Rect(rr.x + 12f * uiScale, rr.y + 26f * uiScale, textW, 18f * uiScale), rewardStr, _barLabelStyle);

                    // Thanh tiến độ nhỏ
                    float pBarW = textW * 0.72f;
                    float pBarH = 10f * uiScale;
                    float pBarX = rr.x + 12f * uiScale;
                    float pBarY = rr.y + 48f * uiScale;
                    GUI.color = new Color(0.04f, 0.05f, 0.10f, 0.92f);
                    GUI.DrawTexture(new Rect(pBarX, pBarY, pBarW, pBarH), whiteTex);
                    float prog = Mathf.Clamp01((float)cur / Mathf.Max(1, q.Target));
                    GUI.color = done ? new Color(0.32f, 0.96f, 0.54f) : new Color(0.96f, 0.74f, 0.18f);
                    GUI.DrawTexture(new Rect(pBarX, pBarY, pBarW * prog, pBarH), whiteTex);
                    GUI.color = Color.white;
                    GUI.Label(new Rect(pBarX + pBarW + 8f * uiScale, pBarY - 4f, 70f * uiScale, 18f * uiScale), $"{Mathf.Min(cur, q.Target)}/{q.Target}", _barLabelStyle);

                    _barLabelStyle.alignment = TextAnchor.MiddleCenter;
                    Rect btnR = new Rect(rr.xMax - btnW - 10f * uiScale, rr.y + (rr.height - 32f * uiScale) * 0.5f, btnW, 32f * uiScale);
                    DrawHudPill(btnR,
                        claimed ? new Color(0.16f, 0.34f, 0.22f, 0.90f) : (done ? new Color(0.96f, 0.72f, 0.16f, 0.98f) : new Color(0.18f, 0.20f, 0.32f, 0.90f)),
                        claimed ? new Color(0.40f, 0.85f, 0.55f, 0.75f) : (done ? new Color(1.0f, 0.94f, 0.54f, 0.98f) : new Color(0.38f, 0.44f, 0.62f, 0.65f)));
                    GUI.color = claimed ? new Color(0.55f, 0.98f, 0.68f) : (done ? new Color(0.12f, 0.06f, 0.02f) : new Color(0.70f, 0.74f, 0.84f));
                    _barLabelStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.5f * uiScale));
                    GUI.Label(btnR, claimed ? "Đã Nhận ✓" : (done ? "Nhận Thưởng" : "Đang Làm"), _barLabelStyle);

                    if (done && !claimed)
                    {
                        GUI.color = new Color(1f, 1f, 1f, 0f);
                        if (GUI.Button(btnR, ""))
                            ClaimQuestReward(i);
                    }
                }
                GUI.EndScrollView();
                _barLabelStyle.alignment = oldAlign;
            }
            GUI.color = Color.white;
        }
    }
}
