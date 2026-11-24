using UnityEngine;

namespace Shaderwing
{
    /// <summary>
    /// Manages HP and Energy (Nội năng) with automatic regeneration and HUD display.
    /// </summary>
    public class PlayerStats : MonoBehaviour
    {
        [Header("Stats")]
        public float maxHp = 100f;
        public float currentHp = 100f;
        public float maxEnergy = 100f;
        public float currentEnergy = 100f;
        public float energyRegenPerSec = 6f;

        [Header("Currency")]
        public int goldCoins = 0;
        public int diamonds = 0;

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
            currentHp = maxHp;
            currentEnergy = maxEnergy;
            whiteTex = new Texture2D(1, 1);
            whiteTex.SetPixel(0, 0, Color.white);
            whiteTex.Apply();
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
