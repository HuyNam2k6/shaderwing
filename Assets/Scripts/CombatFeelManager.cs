using System.Collections;
using UnityEngine;

namespace Shaderwing
{
    /// <summary>
    /// Quản lý Game Feel Hành Động AAA:
    /// - Bảng đếm Combo (HITS! + Hạng D -> C -> B -> A -> S -> SS -> SSS) tăng thêm % Chí Mạng khi giữ chuỗi!
    /// - Hit-Stop (khựng khung hình 0.035s khi nổ Chí Mạng lớn / Nội tại Đồ Đỏ).
    /// - Slow-Motion Điện Ảnh (0.28x trong 1.1s) khi kết liễu Boss!
    /// </summary>
    public class CombatFeelManager : MonoBehaviour
    {
        private static CombatFeelManager _instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
        }

        private int _comboCount;
        private float _comboResetTimer;
        private float _comboPopScale = 1f;
        private float _lastHitStopTime = -10f;
        private float _lastMobFinisherTime = -10f;
        private bool _isBossFinisherActive;
        private Coroutine _timeScaleCo;
        private GUIStyle _comboCountStyle;
        private GUIStyle _comboRankStyle;
        private GUIStyle _comboSubStyle;
        private PlayerStats _cachedStats;

        public static int CurrentCombo => _instance != null ? _instance._comboCount : 0;

        /// <summary>
        /// Thưởng thêm Tỉ lệ Chí Mạng khi giữ chuỗi Combo cao (tối đa +15% ở SSS!).
        /// </summary>
        public static float ComboCritBonus
        {
            get
            {
                int c = CurrentCombo;
                if (c >= 45) return 0.15f;
                if (c >= 30) return 0.11f;
                if (c >= 18) return 0.08f;
                if (c >= 10) return 0.05f;
                if (c >= 5) return 0.02f;
                return 0f;
            }
        }

        public static CombatFeelManager Ensure()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("__CombatFeelManager");
            go.hideFlags = HideFlags.DontSave;
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<CombatFeelManager>();
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                Time.timeScale = 1f;
                _instance = null;
            }
        }

        public static void RegisterHit(bool isCrit, bool isHeavy = false)
        {
            var m = Ensure();
            m._comboCount++;
            m._comboResetTimer = 4.5f;
            m._comboPopScale = isCrit ? 1.38f : 1.22f;

            if (isCrit)
                ProceduralSfxManager.PlayCritHit();

            // Không ghi đè làm mất hiệu ứng Slow-Motion Đòn Kết Liễu Boss đang diễn ra!
            if (m._isBossFinisherActive)
                return;

            if ((isCrit || isHeavy) && Time.unscaledTime - m._lastHitStopTime >= 0.28f)
            {
                m._lastHitStopTime = Time.unscaledTime;
                m.TriggerTimePulse(0.12f, isHeavy ? 0.045f : 0.030f, false);
            }
        }

        /// <summary>
        /// Kích hoạt ngay tại KHOẢNH KHẮC ĐÒN KẾT LIỄU trúng mục tiêu (khi quái/Boss vẫn còn đang hiển thị và lĩnh trọn chiêu cuối,
        /// trước khi ngã gục và văng vật phẩm ra ở tốc độ bình thường 1.0x!).
        /// </summary>
        public static void RegisterFinishingBlow(bool isBoss, bool isCrit)
        {
            var m = Ensure();
            m._comboCount++;
            m._comboResetTimer = 4.5f;
            m._comboPopScale = 1.45f;

            if (isCrit)
                ProceduralSfxManager.PlayCritHit();

            if (isBoss)
            {
                m._lastHitStopTime = Time.unscaledTime;
                m.TriggerTimePulse(0.22f, 0.82f, true);
            }
            else if (Time.unscaledTime - m._lastMobFinisherTime >= 0.45f)
            {
                m._lastMobFinisherTime = Time.unscaledTime;
                m._lastHitStopTime = Time.unscaledTime;
                m.TriggerTimePulse(0.18f, 0.11f, false);
            }
        }

        public static void TriggerBossKillSlowMo()
        {
            var m = Ensure();
            m.TriggerTimePulse(0.22f, 0.82f, true);
        }

        private void TriggerTimePulse(float targetScale, float unscaledDuration, bool isBossFinisher)
        {
            if (_timeScaleCo != null) StopCoroutine(_timeScaleCo);
            _isBossFinisherActive = isBossFinisher;
            _timeScaleCo = StartCoroutine(TimeScalePulseRoutine(targetScale, unscaledDuration));
        }

        private IEnumerator TimeScalePulseRoutine(float scale, float dur)
        {
            Time.timeScale = scale;
            float elapsed = 0f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                if (elapsed > dur * 0.60f)
                {
                    float u = (elapsed - dur * 0.60f) / Mathf.Max(0.01f, dur * 0.40f);
                    Time.timeScale = Mathf.Lerp(scale, 1f, u);
                }
                yield return null;
            }
            Time.timeScale = 1f;
            _isBossFinisherActive = false;
            _timeScaleCo = null;
        }

        private void Update()
        {
            if (_comboResetTimer > 0f)
            {
                _comboResetTimer -= Time.deltaTime;
                if (_comboResetTimer <= 0f)
                    _comboCount = 0;
            }

            if (_comboPopScale > 1f)
                _comboPopScale = Mathf.MoveTowards(_comboPopScale, 1f, Time.unscaledDeltaTime * 3.2f);
        }

        private void EnsureStyles()
        {
            if (_comboCountStyle != null) return;
            Font f = GameSettingsManager.GetUnicodeUiFont();
            _comboCountStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight, font = f };
            _comboRankStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight, font = f };
            _comboSubStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight, font = f };
        }

        private void OnGUI()
        {
            if (!Application.isPlaying || _comboCount < 2) return;
            if (Event.current.type != EventType.Repaint) return;
            if (MultiClassPlayerController.IsAnyFullscreenOverlayOpen) return;
            if (_cachedStats == null)
            {
                var p = GameObject.FindWithTag("Player");
                if (p != null) _cachedStats = p.GetComponent<PlayerStats>();
            }
            if (_cachedStats != null && _cachedStats.hideHud) return;

            EnsureStyles();

            float uiScale = Mathf.Clamp(Mathf.Min(Screen.width / 1280f, Screen.height / 720f), 0.72f, 1.25f);
            float rightX = Screen.width - 20f * uiScale;
            float topY = Mathf.Max(282f * uiScale, Screen.height * 0.38f);

            string rank;
            Color rankCol;
            if (_comboCount >= 45) { rank = "SSS"; rankCol = new Color(1.0f, 0.20f, 0.16f); }
            else if (_comboCount >= 30) { rank = "SS"; rankCol = new Color(1.0f, 0.45f, 0.12f); }
            else if (_comboCount >= 18) { rank = "S"; rankCol = new Color(1.0f, 0.80f, 0.18f); }
            else if (_comboCount >= 10) { rank = "A"; rankCol = new Color(0.82f, 0.38f, 1.0f); }
            else if (_comboCount >= 5) { rank = "B"; rankCol = new Color(0.32f, 0.86f, 1.0f); }
            else { rank = "C"; rankCol = new Color(0.76f, 0.92f, 1.0f); }

            float w = 220f * uiScale;
            float x = rightX - w;

            // Hạng Combo lớn (S / SS / SSS)
            _comboRankStyle.fontSize = Mathf.RoundToInt(34f * uiScale * _comboPopScale);
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.Label(new Rect(x + 2f, topY + 2f, w, 46f * uiScale), rank, _comboRankStyle);
            GUI.color = rankCol;
            GUI.Label(new Rect(x, topY, w, 46f * uiScale), rank, _comboRankStyle);

            // Số Hit Combo
            _comboCountStyle.fontSize = Mathf.RoundToInt(20f * uiScale * Mathf.Lerp(1f, _comboPopScale, 0.6f));
            string hitTxt = $"{_comboCount} HITS!";
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.Label(new Rect(x + 1.5f, topY + 42f * uiScale + 1.5f, w, 28f * uiScale), hitTxt, _comboCountStyle);
            GUI.color = Color.white;
            GUI.Label(new Rect(x, topY + 42f * uiScale, w, 28f * uiScale), hitTxt, _comboCountStyle);

            // Thanh thời gian giữ Combo + thưởng % Chí Mạng
            float barW = 136f * uiScale;
            float barX = rightX - barW;
            float barY = topY + 72f * uiScale;
            float ratio = Mathf.Clamp01(_comboResetTimer / 4.5f);
            GUI.color = new Color(0f, 0f, 0f, 0.62f);
            GUI.DrawTexture(new Rect(barX, barY, barW, 5f * uiScale), Texture2D.whiteTexture);
            GUI.color = rankCol;
            GUI.DrawTexture(new Rect(barX + barW * (1f - ratio), barY, barW * ratio, 5f * uiScale), Texture2D.whiteTexture);

            float critPct = ComboCritBonus * 100f;
            if (critPct > 0.5f)
            {
                _comboSubStyle.fontSize = Mathf.RoundToInt(11f * uiScale);
                GUI.color = new Color(1.0f, 0.90f, 0.42f);
                GUI.Label(new Rect(x, barY + 7f * uiScale, w, 18f * uiScale),
                    $"+{Mathf.RoundToInt(critPct)}% {GameSettingsManager.L("Chí Mạng", "Crit")}", _comboSubStyle);
            }
            GUI.color = Color.white;
        }
    }
}
