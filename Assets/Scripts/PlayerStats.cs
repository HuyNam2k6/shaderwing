using UnityEngine;

namespace Shaderwing
{
    /// <summary>
    /// Manages HP and Energy (Nội năng) with automatic regeneration and HUD display.
    /// </summary>
    public class PlayerStats : MonoBehaviour
    {
        [Header("Stats")]
        public bool isUntargetable = false;
        public float baseMaxHp = 100f;
        public float maxHp = 100f;
        public float currentHp = 100f;
        public float baseMaxEnergy = 100f;
        public float maxEnergy = 100f;
        public float currentEnergy = 100f;
        public float baseEnergyRegenPerSec = 6f;
        public float energyRegenPerSec = 6f;

        [Header("Skill Points & Upgrades")]
        public int skillPoints = 5;
        public int skill1Level = 0;
        public int skill2Level = 0;
        public int skill3Level = 0;
        public int hpUpgradeLevel = 0;
        public int energyUpgradeLevel = 0;

        public float Skill1DamageMultiplier => 1f + skill1Level * 0.15f;
        public float Skill2DamageMultiplier => 1f + skill2Level * 0.15f;
        public float Skill3DamageMultiplier => 1f + skill3Level * 0.15f;
        public float SkillDamageMultiplier => 1f + (skill1Level + skill2Level + skill3Level) * 0.05f;

        [Header("Currency")]
        public int goldCoins = 0;
        public int diamonds = 0;

        private const string PrefSkillPoints = "Shaderwing_SkillPoints_v2";
        private const string PrefSkill1Lv = "Shaderwing_Skill1Lv_v2";
        private const string PrefSkill2Lv = "Shaderwing_Skill2Lv_v2";
        private const string PrefSkill3Lv = "Shaderwing_Skill3Lv_v2";
        private const string PrefHpLv = "Shaderwing_HpLv_v2";
        private const string PrefEnergyLv = "Shaderwing_EnergyLv_v2";

        private Texture2D whiteTex;
        private GUIStyle _currencyStyle;
        private GUIStyle _barLabelStyle;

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
        }

        private void Awake()
        {
            baseMaxHp = Mathf.Max(1f, maxHp);
            baseMaxEnergy = Mathf.Max(1f, maxEnergy);
            baseEnergyRegenPerSec = Mathf.Max(0.5f, energyRegenPerSec);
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
                skillPoints = Mathf.Max(0, PlayerPrefs.GetInt(PrefSkillPoints, 5));
                skill1Level = Mathf.Max(0, PlayerPrefs.GetInt(PrefSkill1Lv, 0));
                skill2Level = Mathf.Max(0, PlayerPrefs.GetInt(PrefSkill2Lv, 0));
                skill3Level = Mathf.Max(0, PlayerPrefs.GetInt(PrefSkill3Lv, 0));
                hpUpgradeLevel = Mathf.Max(0, PlayerPrefs.GetInt(PrefHpLv, 0));
                energyUpgradeLevel = Mathf.Max(0, PlayerPrefs.GetInt(PrefEnergyLv, 0));
            }
        }

        public void SaveUpgrades()
        {
            PlayerPrefs.SetInt(PrefSkillPoints, skillPoints);
            PlayerPrefs.SetInt(PrefSkill1Lv, skill1Level);
            PlayerPrefs.SetInt(PrefSkill2Lv, skill2Level);
            PlayerPrefs.SetInt(PrefSkill3Lv, skill3Level);
            PlayerPrefs.SetInt(PrefHpLv, hpUpgradeLevel);
            PlayerPrefs.SetInt(PrefEnergyLv, energyUpgradeLevel);
            PlayerPrefs.Save();
        }

        public void RecalculateDerivedStats(bool refillFull = false)
        {
            maxHp = baseMaxHp + hpUpgradeLevel * 25f;
            maxEnergy = baseMaxEnergy + energyUpgradeLevel * 20f;
            energyRegenPerSec = baseEnergyRegenPerSec + energyUpgradeLevel * 1.2f;
            if (refillFull)
            {
                currentHp = maxHp;
                currentEnergy = maxEnergy;
            }
            else
            {
                currentHp = Mathf.Min(currentHp, maxHp);
                currentEnergy = Mathf.Min(currentEnergy, maxEnergy);
            }
        }

        public bool TryUpgradeSkillSlot(int slotIndex)
        {
            if (skillPoints <= 0) return false;
            if (slotIndex == 1) skill1Level++;
            else if (slotIndex == 2) skill2Level++;
            else if (slotIndex == 3) skill3Level++;
            else return false;
            skillPoints--;
            SaveUpgrades();
            return true;
        }

        public bool TryUpgradeHp()
        {
            if (skillPoints <= 0) return false;
            skillPoints--;
            hpUpgradeLevel++;
            RecalculateDerivedStats(false);
            Heal(25f);
            SaveUpgrades();
            return true;
        }

        public bool TryUpgradeEnergy()
        {
            if (skillPoints <= 0) return false;
            skillPoints--;
            energyUpgradeLevel++;
            RecalculateDerivedStats(false);
            GainEnergy(20f);
            SaveUpgrades();
            return true;
        }

        public void AddSkillPoints(int amount)
        {
            if (amount <= 0) return;
            skillPoints += amount;
            SaveUpgrades();
        }

        public int TotalSpentSkillPoints => skill1Level + skill2Level + skill3Level + hpUpgradeLevel + energyUpgradeLevel;

        public void ResetUpgrades()
        {
            int refunded = TotalSpentSkillPoints;
            if (refunded <= 0) return;
            skillPoints += refunded;
            skill1Level = 0;
            skill2Level = 0;
            skill3Level = 0;
            hpUpgradeLevel = 0;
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
            if (isUntargetable) return;
            currentHp = Mathf.Max(0f, currentHp - dmg);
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

            // HP Bar
            DrawBar(x, y, barW, barH, currentHp / maxHp, new Color(0.85f, 0.2f, 0.2f), $"HP: {Mathf.CeilToInt(currentHp)}/{maxHp}");
            // Energy Bar (Nội năng)
            DrawBar(x, y + 30f, barW, barH, currentEnergy / maxEnergy, new Color(0.15f, 0.65f, 0.95f), $"Nội năng: {Mathf.FloorToInt(currentEnergy)}/{maxEnergy}");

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
