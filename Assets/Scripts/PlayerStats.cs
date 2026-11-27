using UnityEngine;

namespace Shaderwing
{
    /// <summary>
    /// Quản lý Chỉ Số Gốc (Sức Đánh Gốc, HP Gốc, Giáp Gốc, Nội Năng Gốc),
    /// Cấp độ nâng cấp 3 Chiêu Thức và Trạng thái Cường Hóa Chiến Thần Susanoo (Tăng Chịu Đựng, Giáp, HP, Dame).
    /// </summary>
    public class PlayerStats : MonoBehaviour
    {
        [Header("Base Stats (Chỉ Số Gốc)")]
        public bool isUntargetable = false;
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
        public float initialBaseEnergyRegen = 6f;
        public float baseEnergyRegenPerSec = 6f;
        public float energyRegenPerSec = 6f;

        [Header("Susanoo Buff State")]
        public bool isSusanooBuffActive = false;

        [Header("Skill Points & Upgrades (Tất cả chỉ số đều tăng GỐC)")]
        public int skillPoints = 8;
        public int skill1Level = 0;
        public int skill2Level = 0;
        public int skill3Level = 0;
        public int attackUpgradeLevel = 0;
        public int hpUpgradeLevel = 0;
        public int armorUpgradeLevel = 0;
        public int energyUpgradeLevel = 0;

        // Hệ số Sức Đánh Gốc & Cường Hóa Susanoo
        public float BaseAttackMultiplier => Mathf.Max(0.1f, baseAttack / Mathf.Max(1f, initialBaseAttack));
        public float SusanooDamageMultiplier => isSusanooBuffActive ? (1.45f + skill2Level * 0.10f) : 1.0f;

        // Hệ số sát thương thực tế cho Đánh Thường & từng Kỹ Năng (nâng cấp chiêu & công gốc làm chiêu khỏe hơn rõ rệt!)
        public float BasicAttackMultiplier => BaseAttackMultiplier * SusanooDamageMultiplier;
        public float Skill1DamageMultiplier => BaseAttackMultiplier * (1f + skill1Level * 0.25f) * SusanooDamageMultiplier;
        public float Skill2DamageMultiplier => BaseAttackMultiplier * (1f + skill2Level * 0.25f) * SusanooDamageMultiplier;
        public float Skill3DamageMultiplier => BaseAttackMultiplier * (1f + skill3Level * 0.25f) * SusanooDamageMultiplier;
        public float HiddenSkillDamageMultiplier => BaseAttackMultiplier * (1f + Mathf.Max(skill1Level, skill2Level) * 0.25f) * SusanooDamageMultiplier;
        public float SkillDamageMultiplier => BaseAttackMultiplier * (1f + (skill1Level + skill2Level + skill3Level) * 0.10f) * SusanooDamageMultiplier;

        public float ArmorDamageReductionPercent => (currentArmor / (currentArmor + 100f)) * 100f;

        [Header("Currency")]
        public int goldCoins = 0;
        public int diamonds = 0;

        private const string PrefSkillPoints = "Shaderwing_SkillPoints_v3";
        private const string PrefSkill1Lv = "Shaderwing_Skill1Lv_v3";
        private const string PrefSkill2Lv = "Shaderwing_Skill2Lv_v3";
        private const string PrefSkill3Lv = "Shaderwing_Skill3Lv_v3";
        private const string PrefAtkLv = "Shaderwing_AtkLv_v3";
        private const string PrefHpLv = "Shaderwing_HpLv_v3";
        private const string PrefArmorLv = "Shaderwing_ArmorLv_v3";
        private const string PrefEnergyLv = "Shaderwing_EnergyLv_v3";

        private Texture2D whiteTex;
        private GUIStyle _currencyStyle;
        private GUIStyle _barLabelStyle;
        private GUIStyle _miniStatStyle;

        private void EnsureGuiStyles()
        {
            if (_currencyStyle == null)
            {
                _currencyStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleRight
                };
            }
            if (_barLabelStyle == null)
            {
                _barLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    fontSize = 13
                };
            }
            if (_miniStatStyle == null)
            {
                _miniStatStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    fontStyle = FontStyle.Bold,
                    fontSize = 12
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
            if (PlayerPrefs.HasKey(PrefSkillPoints))
            {
                skillPoints = Mathf.Max(0, PlayerPrefs.GetInt(PrefSkillPoints, 8));
                skill1Level = Mathf.Max(0, PlayerPrefs.GetInt(PrefSkill1Lv, 0));
                skill2Level = Mathf.Max(0, PlayerPrefs.GetInt(PrefSkill2Lv, 0));
                skill3Level = Mathf.Max(0, PlayerPrefs.GetInt(PrefSkill3Lv, 0));
                attackUpgradeLevel = Mathf.Max(0, PlayerPrefs.GetInt(PrefAtkLv, 0));
                hpUpgradeLevel = Mathf.Max(0, PlayerPrefs.GetInt(PrefHpLv, 0));
                armorUpgradeLevel = Mathf.Max(0, PlayerPrefs.GetInt(PrefArmorLv, 0));
                energyUpgradeLevel = Mathf.Max(0, PlayerPrefs.GetInt(PrefEnergyLv, 0));
            }
        }

        public void SaveUpgrades()
        {
            PlayerPrefs.SetInt(PrefSkillPoints, skillPoints);
            PlayerPrefs.SetInt(PrefSkill1Lv, skill1Level);
            PlayerPrefs.SetInt(PrefSkill2Lv, skill2Level);
            PlayerPrefs.SetInt(PrefSkill3Lv, skill3Level);
            PlayerPrefs.SetInt(PrefAtkLv, attackUpgradeLevel);
            PlayerPrefs.SetInt(PrefHpLv, hpUpgradeLevel);
            PlayerPrefs.SetInt(PrefArmorLv, armorUpgradeLevel);
            PlayerPrefs.SetInt(PrefEnergyLv, energyUpgradeLevel);
            PlayerPrefs.Save();
        }

        public void RecalculateDerivedStats(bool refillFull = false)
        {
            float prevMaxHp = Mathf.Max(1f, maxHp);

            // 1. Tính 4 Chỉ Số GỐC đã cộng điểm nâng cấp
            baseAttack = initialBaseAttack + attackUpgradeLevel * 6f;
            baseMaxHp = initialBaseMaxHp + hpUpgradeLevel * 35f;
            baseArmor = initialBaseArmor + armorUpgradeLevel * 12f;
            baseMaxEnergy = initialBaseMaxEnergy + energyUpgradeLevel * 25f;
            baseEnergyRegenPerSec = initialBaseEnergyRegen + energyUpgradeLevel * 1.5f;

            // 2. Tính Chỉ Số Hiện Tại (áp dụng thêm Cường Hóa Susanoo nếu đang bật!)
            if (isSusanooBuffActive)
            {
                maxHp = Mathf.Round(baseMaxHp * 1.65f + 120f + skill2Level * 45f);
                currentArmor = Mathf.Round(baseArmor * 1.55f + 80f + skill2Level * 20f);
                currentEndurance = Mathf.Clamp(0.45f + skill2Level * 0.03f, 0f, 0.72f);
                currentAttack = Mathf.Round(baseAttack * SusanooDamageMultiplier);
            }
            else
            {
                maxHp = baseMaxHp;
                currentArmor = baseArmor;
                currentEndurance = 0f;
                currentAttack = baseAttack;
            }

            maxEnergy = baseMaxEnergy;
            energyRegenPerSec = baseEnergyRegenPerSec;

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

                currentEnergy = Mathf.Min(currentEnergy, maxEnergy);
            }
        }

        public void SetSusanooBuff(bool active)
        {
            if (isSusanooBuffActive == active) return;
            isSusanooBuffActive = active;
            RecalculateDerivedStats(false);
        }

        public bool TryUpgradeSkillSlot(int slotIndex)
        {
            if (skillPoints <= 0) return false;
            if (slotIndex == 1) skill1Level++;
            else if (slotIndex == 2) skill2Level++;
            else if (slotIndex == 3) skill3Level++;
            else return false;
            skillPoints--;
            RecalculateDerivedStats(false);
            SaveUpgrades();
            return true;
        }

        public bool TryUpgradeAttack()
        {
            if (skillPoints <= 0) return false;
            skillPoints--;
            attackUpgradeLevel++;
            RecalculateDerivedStats(false);
            SaveUpgrades();
            return true;
        }

        public bool TryUpgradeHp()
        {
            if (skillPoints <= 0) return false;
            skillPoints--;
            hpUpgradeLevel++;
            RecalculateDerivedStats(false);
            SaveUpgrades();
            return true;
        }

        public bool TryUpgradeArmor()
        {
            if (skillPoints <= 0) return false;
            skillPoints--;
            armorUpgradeLevel++;
            RecalculateDerivedStats(false);
            SaveUpgrades();
            return true;
        }

        public bool TryUpgradeEnergy()
        {
            if (skillPoints <= 0) return false;
            skillPoints--;
            energyUpgradeLevel++;
            RecalculateDerivedStats(false);
            GainEnergy(25f);
            SaveUpgrades();
            return true;
        }

        public void AddSkillPoints(int amount)
        {
            if (amount <= 0) return;
            skillPoints += amount;
            SaveUpgrades();
        }

        public int TotalSpentSkillPoints =>
            skill1Level + skill2Level + skill3Level +
            attackUpgradeLevel + hpUpgradeLevel + armorUpgradeLevel + energyUpgradeLevel;

        public void ResetUpgrades()
        {
            int refunded = TotalSpentSkillPoints;
            if (refunded <= 0) return;
            skillPoints += refunded;
            skill1Level = 0;
            skill2Level = 0;
            skill3Level = 0;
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
            EnsureGuiStyles();

            float barW = 260f;
            float barH = 22f;
            float x = 24f;
            float y = 24f;

            // HP Bar (Đổi rực ánh Hoàng Kim - Huyết Hỏa khi đang bật Susanoo!)
            Color hpCol = isSusanooBuffActive ? new Color(0.96f, 0.36f, 0.10f) : new Color(0.85f, 0.2f, 0.2f);
            string hpTag = isSusanooBuffActive ? $"HP [SUSANOO]: {Mathf.CeilToInt(currentHp)}/{Mathf.RoundToInt(maxHp)}" : $"HP: {Mathf.CeilToInt(currentHp)}/{Mathf.RoundToInt(maxHp)}";
            DrawBar(x, y, barW, barH, currentHp / Mathf.Max(1f, maxHp), hpCol, hpTag);

            // Energy Bar (Nội năng)
            DrawBar(x, y + 30f, barW, barH, currentEnergy / Mathf.Max(1f, maxEnergy), new Color(0.15f, 0.65f, 0.95f), $"Nội năng: {Mathf.FloorToInt(currentEnergy)}/{Mathf.RoundToInt(maxEnergy)}");

            // Huy hiệu gọn hiển thị Công / Giáp / Chịu Đựng ngay bên phải thanh máu (không chạm nút Tủ Đồ/Kỹ Năng)
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(x + barW + 10f, y, 210f, 52f), whiteTex);
            GUI.color = isSusanooBuffActive ? new Color(1.0f, 0.86f, 0.32f) : new Color(0.90f, 0.95f, 1.0f);
            GUI.Label(new Rect(x + barW + 18f, y + 3f, 198f, 22f),
                $"Công: {Mathf.RoundToInt(currentAttack)}   Giáp: {Mathf.RoundToInt(currentArmor)}", _miniStatStyle);
            GUI.color = isSusanooBuffActive ? new Color(1.0f, 0.58f, 0.24f) : new Color(0.68f, 0.84f, 0.98f);
            GUI.Label(new Rect(x + barW + 18f, y + 26f, 198f, 22f),
                $"Giảm ST: {Mathf.RoundToInt(ArmorDamageReductionPercent)}%   Chịu Đựng: {Mathf.RoundToInt(currentEndurance * 100f)}%", _miniStatStyle);
            GUI.color = Color.white;

            // Gold Coins & Diamonds (Top-Right)
            float sw = Screen.width;
            GUI.color = new Color(1f, 0.85f, 0.2f);
            GUI.Label(new Rect(sw - 280f, 20f, 130f, 24f), $"Vàng: {goldCoins}", _currencyStyle);
            GUI.color = new Color(0.35f, 0.9f, 1f);
            GUI.Label(new Rect(sw - 145f, 20f, 120f, 24f), $"KC: {diamonds}", _currencyStyle);
            GUI.color = Color.white;

            // Events button (Top-Right below currency)
            if (GUI.Button(new Rect(sw - 135f, 50f, 110f, 30f), "Sự kiện"))
            {
                Debug.Log("Mở bảng Sự kiện!");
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
