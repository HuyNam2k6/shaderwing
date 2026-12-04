using System;
using System.Text;
using UnityEngine;

namespace Shaderwing
{
    /// <summary>
    /// Thanh HP Boss cố định ở đỉnh giữa màn hình + Hệ thống Cảnh báo chiêu Boss (Telegraph / Skill Warning).
    /// Thiết kế tối ưu Zero-GC trong Update/OnGUI, không dùng màu nhựa phẳng, hỗ trợ song ngữ qua GameSettingsManager.L.
    /// </summary>
    public class BossHudOverlay : MonoBehaviour
    {
        private static BossHudOverlay _instance;

        // Cached 1xN / 1x1 procedural textures (Zero-GC per frame)
        private static Texture2D _solidTex;
        private static Texture2D _panelBgTex;
        private static Texture2D _barBgTex;
        private static Texture2D _hpFillTex;
        private static Texture2D _hpTrailTex;
        private static Texture2D _warnDangerBgTex;
        private static Texture2D _warnInfoBgTex;
        private static Texture2D _warnDangerFillTex;
        private static Texture2D _warnInfoFillTex;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
            _solidTex = null;
            _panelBgTex = null;
            _barBgTex = null;
            _hpFillTex = null;
            _hpTrailTex = null;
            _warnDangerBgTex = null;
            _warnInfoBgTex = null;
            _warnDangerFillTex = null;
            _warnInfoFillTex = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitializeAfterSceneLoad()
        {
            if (Application.isPlaying)
                EnsureInstance();
        }

        /// <summary>
        /// Đảm bảo BossHudOverlay đã tồn tại trong scene; tự tạo GameObject nếu chưa có.
        /// </summary>
        public static BossHudOverlay EnsureInstance()
        {
            if (_instance != null)
                return _instance;

            _instance = FindAnyObjectByType<BossHudOverlay>();
            if (_instance != null)
                return _instance;

            var go = new GameObject("__BossHudOverlay");
            if (Application.isPlaying)
                DontDestroyOnLoad(go);

            _instance = go.AddComponent<BossHudOverlay>();
            return _instance;
        }

        /// <summary>
        /// Gán trực tiếp Boss cần theo dõi (truyền null để quay lại chế độ tự dò trong ProceduralEnemy.ActiveEnemies).
        /// </summary>
        public static void SetTrackedBoss(ProceduralEnemy boss)
        {
            var inst = EnsureInstance();
            if (boss == null)
            {
                inst._manualTrackedBoss = null;
                return;
            }

            if (!boss.IsBoss || boss.IsDead || boss.currentHp <= 0f || !boss.ShouldShowHealthBar)
                return;

            inst._manualTrackedBoss = boss;
            inst.BindBoss(boss);
        }

        /// <summary>
        /// Hủy theo dõi Boss được gán thủ công, quay lại tự động dò Boss đang active.
        /// </summary>
        public static void ClearTrackedBoss()
        {
            if (_instance != null)
                _instance._manualTrackedBoss = null;
        }

        /// <summary>
        /// Hiển thị cảnh báo chiêu thức Boss (Telegraph / Skill Warning) kèm thanh đếm ngược thời gian ra chiêu.
        /// </summary>
        public static void ShowSkillWarning(string skillNameVi, string skillNameEn, float duration = 2.0f, bool isDanger = true)
        {
            var inst = EnsureInstance();
            if (inst._activeBoss == null || !inst._activeBoss.ShouldShowHealthBar)
                return;
            inst.TriggerSkillWarningInternal(skillNameVi, skillNameEn, duration, isDanger);
        }

        /// <summary>
        /// Ẩn sớm cảnh báo chiêu thức Boss nếu chiêu bị ngắt hoặc kết thúc.
        /// </summary>
        public static void HideSkillWarning()
        {
            if (_instance != null)
                _instance._warnRemaining = 0f;
        }

        public static bool IsBossBarVisible =>
            _instance != null && _instance._hudAlpha > 0.05f && !MultiClassPlayerController.IsAnyFullscreenOverlayOpen;

        public static ProceduralEnemy ActiveBoss => _instance != null ? _instance._activeBoss : null;

        // --- Runtime Tracking State ---
        private ProceduralEnemy _manualTrackedBoss;
        private ProceduralEnemy _activeBoss;
        private Transform _cachedPlayerTransform;
        private float _nextPlayerLookupTime;

        private float _displayHpRatio = 1f;
        private float _trailHpRatio = 1f;
        private float _trailHoldTimer;
        private float _lastKnownHpRatio = 1f;
        private float _hudAlpha;
        private float _phaseFlashTimer;
        private int _currentPhase = 1;

        // --- Skill Warning State ---
        private string _warnVi = string.Empty;
        private string _warnEn = string.Empty;
        private float _warnDuration;
        private float _warnRemaining;
        private bool _warnIsDanger = true;
        private float _warnAlpha;

        // --- Cached GUIStyles & GUIContents (Zero-GC) ---
        private GUIStyle _tagStyle;
        private GUIStyle _nameStyle;
        private GUIStyle _phaseStyle;
        private GUIStyle _hpTextStyle;
        private GUIStyle _warnTitleStyle;
        private GUIStyle _warnTimerStyle;
        private bool _stylesReady;
        private float _lastStyleScale = -1f;

        private readonly GUIContent _tagContent = new GUIContent();
        private readonly GUIContent _nameContent = new GUIContent();
        private readonly GUIContent _phaseContent = new GUIContent();
        private readonly GUIContent _hpContent = new GUIContent();
        private readonly GUIContent _warnTitleContent = new GUIContent();
        private readonly GUIContent _warnTimerContent = new GUIContent();
        private readonly StringBuilder _sb = new StringBuilder(64);

        // --- Dirty-Check Caches for String Formatting ---
        private EnemyType _cachedBossType = (EnemyType)(-1);
        private int _cachedPhase = -1;
        private int _cachedHpInt = -1;
        private int _cachedMaxHpInt = -1;
        private int _cachedPctTenths = -1;
        private int _cachedWarnTenths = -1;
        private GameLanguage _cachedLang = (GameLanguage)(-1);
        private string _cachedWarnTextKeyVi;
        private string _cachedWarnTextKeyEn;
        private bool _cachedWarnDanger;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            if (Application.isPlaying)
                DontDestroyOnLoad(gameObject);
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }

        private void Update()
        {
            if (!Application.isPlaying)
                return;

            float dt = Time.deltaTime;
            UpdateTrackedBoss();
            UpdateHpSmoothing(dt);
            UpdateWarningTimer(dt);
        }

        private void UpdateTrackedBoss()
        {
            ProceduralEnemy target = null;

            if (_manualTrackedBoss != null && _manualTrackedBoss.ShouldShowHealthBar)
            {
                target = _manualTrackedBoss;
            }
            else
            {
                _manualTrackedBoss = null;

                var enemies = ProceduralEnemy.ActiveEnemies;
                int count = enemies.Count;
                if (count > 0)
                {
                    float latestHitTime = -1f;

                    for (int i = 0; i < count; i++)
                    {
                        var e = enemies[i];
                        if (e == null || !e.IsBoss || !e.ShouldShowHealthBar)
                            continue;

                        // Ưu tiên Boss vừa mới bị người chơi đánh trúng gần đây nhất
                        if (e.LastDamagedByPlayerTime > latestHitTime)
                        {
                            latestHitTime = e.LastDamagedByPlayerTime;
                            target = e;
                        }
                    }
                }
            }

            if (target != _activeBoss)
            {
                if (target != null)
                    BindBoss(target);
                else
                {
                    _activeBoss = null;
                    _warnRemaining = 0f;
                }
            }
        }

        private Transform GetReferenceTransform()
        {
            if (_cachedPlayerTransform != null)
                return _cachedPlayerTransform;

            if (Time.unscaledTime >= _nextPlayerLookupTime)
            {
                _nextPlayerLookupTime = Time.unscaledTime + 1.0f;
                var playerGo = GameObject.FindGameObjectWithTag("Player");
                if (playerGo != null)
                    _cachedPlayerTransform = playerGo.transform;
                else if (Camera.main != null)
                    _cachedPlayerTransform = Camera.main.transform;
            }

            return _cachedPlayerTransform;
        }

        private void BindBoss(ProceduralEnemy boss)
        {
            _activeBoss = boss;
            float maxHp = Mathf.Max(1f, boss.maxHp);
            float ratio = Mathf.Clamp01(boss.currentHp / maxHp);
            _displayHpRatio = ratio;
            _trailHpRatio = ratio;
            _lastKnownHpRatio = ratio;
            _trailHoldTimer = 0f;
            _currentPhase = ComputePhase(ratio);
            _phaseFlashTimer = 0f;
        }

        private void UpdateHpSmoothing(float dt)
        {
            bool hasBoss = _activeBoss != null && !_activeBoss.IsDead && _activeBoss.currentHp > 0f && _activeBoss.ShouldShowHealthBar;
            _hudAlpha = Mathf.MoveTowards(_hudAlpha, hasBoss ? 1f : 0f, dt * (hasBoss ? 6.5f : 3.5f));

            if (!hasBoss)
                return;

            float maxHp = Mathf.Max(1f, _activeBoss.maxHp);
            float targetRatio = Mathf.Clamp01(_activeBoss.currentHp / maxHp);

            if (targetRatio < _lastKnownHpRatio - 0.0005f)
            {
                _trailHoldTimer = 0.34f;
            }
            else if (targetRatio > _displayHpRatio)
            {
                _trailHpRatio = Mathf.Max(_trailHpRatio, targetRatio);
            }
            _lastKnownHpRatio = targetRatio;

            _displayHpRatio = Mathf.Lerp(_displayHpRatio, targetRatio, 1f - Mathf.Exp(-14f * dt));
            if (Mathf.Abs(_displayHpRatio - targetRatio) < 0.0005f)
                _displayHpRatio = targetRatio;

            if (_trailHoldTimer > 0f)
            {
                _trailHoldTimer -= dt;
            }
            else if (_trailHpRatio > _displayHpRatio)
            {
                float drainSpeed = Mathf.Max(0.18f, (_trailHpRatio - _displayHpRatio) * 2.2f);
                _trailHpRatio = Mathf.MoveTowards(_trailHpRatio, _displayHpRatio, drainSpeed * dt);
            }
            else
            {
                _trailHpRatio = _displayHpRatio;
            }

            int newPhase = ComputePhase(targetRatio);
            if (newPhase > _currentPhase)
            {
                _currentPhase = newPhase;
                _phaseFlashTimer = 1.15f;
            }
            else if (newPhase < _currentPhase)
            {
                _currentPhase = newPhase;
            }

            if (_phaseFlashTimer > 0f)
                _phaseFlashTimer = Mathf.Max(0f, _phaseFlashTimer - dt);
        }

        private void UpdateWarningTimer(float dt)
        {
            if (_warnRemaining > 0f)
            {
                _warnRemaining = Mathf.Max(0f, _warnRemaining - dt);
                _warnAlpha = Mathf.MoveTowards(_warnAlpha, 1f, dt * 10f);
            }
            else
            {
                _warnAlpha = Mathf.MoveTowards(_warnAlpha, 0f, dt * 6f);
            }
        }

        private void TriggerSkillWarningInternal(string skillNameVi, string skillNameEn, float duration, bool isDanger)
        {
            _warnVi = skillNameVi ?? string.Empty;
            _warnEn = skillNameEn ?? string.Empty;
            _warnDuration = Mathf.Max(0.25f, duration);
            _warnRemaining = _warnDuration;
            _warnIsDanger = isDanger;
            _cachedWarnTenths = -1;
            _cachedWarnTextKeyVi = null;
        }

        private static int ComputePhase(float hpRatio)
        {
            if (hpRatio > 0.6667f) return 1;
            if (hpRatio > 0.3334f) return 2;
            return 3;
        }

        private void OnGUI()
        {
            if (!Application.isPlaying)
                return;
            if (MultiClassPlayerController.IsAnyFullscreenOverlayOpen)
                return;
            if (_hudAlpha <= 0.01f && _warnAlpha <= 0.01f)
                return;
            if (Event.current.type != EventType.Repaint)
                return;

            EnsureTextures();
            float scale = Mathf.Clamp(Screen.height / 1080f, 0.72f, 1.35f);
            EnsureStyles(scale);

            float topCursorY = 18f * scale;

            if (_hudAlpha > 0.01f && _activeBoss != null)
            {
                float panelW = Mathf.Min(Screen.width - 36f * scale, 640f * scale);
                float panelH = 74f * scale;
                float panelX = (Screen.width - panelW) * 0.5f;

                DrawBossHpPanel(new Rect(panelX, topCursorY, panelW, panelH), scale, _hudAlpha);
                topCursorY += panelH + 10f * scale;
            }

            if (_warnAlpha > 0.01f)
            {
                float warnW = Mathf.Min(Screen.width - 48f * scale, 480f * scale);
                float warnH = 44f * scale;
                float warnX = (Screen.width - warnW) * 0.5f;

                DrawSkillWarningBanner(new Rect(warnX, topCursorY, warnW, warnH), scale, _warnAlpha);
            }
        }

        private void DrawBossHpPanel(Rect rect, float scale, float alpha)
        {
            RefreshBossTextCaches();

            Color prevColor = GUI.color;

            // 1. Outer drop shadow
            GUI.color = new Color(0f, 0f, 0f, 0.62f * alpha);
            GUI.DrawTexture(new Rect(rect.x + 3f * scale, rect.y + 4f * scale, rect.width, rect.height), _solidTex);

            // 2. Dark obsidian gradient body
            GUI.color = new Color(1f, 1f, 1f, 0.94f * alpha);
            GUI.DrawTexture(rect, _panelBgTex);

            // 3. Metallic border (gold-bronze in Phase 1, molten amber in Phase 2, blood-iron in Phase 3)
            Color borderColor = _currentPhase == 1
                ? new Color(0.72f, 0.56f, 0.27f, 0.95f * alpha)
                : (_currentPhase == 2
                    ? new Color(0.86f, 0.48f, 0.16f, 0.95f * alpha)
                    : new Color(0.82f, 0.20f, 0.18f, 0.98f * alpha));

            if (_phaseFlashTimer > 0f)
            {
                float pulse = Mathf.Sin(_phaseFlashTimer * 18f) * 0.5f + 0.5f;
                borderColor = Color.Lerp(borderColor, new Color(1f, 0.85f, 0.55f, alpha), pulse * 0.65f);
            }

            DrawBorder(rect, Mathf.Max(1f, 1.5f * scale), borderColor);

            // Inner dark bevel + subtle top highlight
            DrawBorder(new Rect(rect.x + 2f * scale, rect.y + 2f * scale, rect.width - 4f * scale, rect.height - 4f * scale),
                1f, new Color(0.03f, 0.02f, 0.04f, 0.85f * alpha));
            GUI.color = new Color(1f, 0.88f, 0.66f, 0.14f * alpha);
            GUI.DrawTexture(new Rect(rect.x + 3f * scale, rect.y + 2f * scale, rect.width - 6f * scale, 1.5f * scale), _solidTex);

            // Corner forged accents
            DrawCornerTicks(rect, 7f * scale, Mathf.Max(1.5f, 2f * scale), new Color(0.95f, 0.78f, 0.42f, 0.9f * alpha));

            float padX = 14f * scale;
            float headerY = rect.y + 7f * scale;
            float headerH = 24f * scale;

            // 4. Boss Tag + Boss Name (Left)
            float tagW = 68f * scale;
            Rect tagRect = new Rect(rect.x + padX, headerY + 2f * scale, tagW, headerH - 4f * scale);
            GUI.color = new Color(0.28f, 0.08f, 0.08f, 0.92f * alpha);
            GUI.DrawTexture(tagRect, _solidTex);
            DrawBorder(tagRect, 1f, new Color(0.80f, 0.60f, 0.28f, 0.85f * alpha));

            GUI.color = prevColor;
            DrawShadowedLabel(tagRect, _tagContent, _tagStyle, new Color(0.96f, 0.82f, 0.46f, alpha), alpha, scale);

            Rect nameRect = new Rect(tagRect.xMax + 8f * scale, headerY, rect.width - padX * 2f - tagW - 108f * scale, headerH);
            DrawShadowedLabel(nameRect, _nameContent, _nameStyle, new Color(0.97f, 0.93f, 0.85f, alpha), alpha, scale);

            // 5. Phase Badge (Right)
            Color phaseColor = _currentPhase == 1
                ? new Color(0.85f, 0.70f, 0.36f, alpha)
                : (_currentPhase == 2
                    ? new Color(0.95f, 0.56f, 0.18f, alpha)
                    : new Color(0.95f, 0.27f, 0.24f, alpha));
            Rect phaseRect = new Rect(rect.xMax - padX - 100f * scale, headerY, 100f * scale, headerH);
            DrawShadowedLabel(phaseRect, _phaseContent, _phaseStyle, phaseColor, alpha, scale);

            // 6. HP Bar Trough
            float barY = rect.y + 36f * scale;
            float barH = 24f * scale;
            Rect barRect = new Rect(rect.x + padX, barY, rect.width - padX * 2f, barH);

            GUI.color = new Color(1f, 1f, 1f, 0.96f * alpha);
            GUI.DrawTexture(barRect, _barBgTex);

            float innerPad = Mathf.Max(1.5f, 2f * scale);
            Rect fillBounds = new Rect(barRect.x + innerPad, barRect.y + innerPad, barRect.width - innerPad * 2f, barRect.height - innerPad * 2f);

            // Delayed Damage Trail
            if (_trailHpRatio > _displayHpRatio + 0.001f)
            {
                Rect trailRect = new Rect(fillBounds.x, fillBounds.y, fillBounds.width * Mathf.Clamp01(_trailHpRatio), fillBounds.height);
                GUI.color = new Color(1f, 1f, 1f, 0.92f * alpha);
                GUI.DrawTexture(trailRect, _hpTrailTex);
            }

            // Main HP Fill
            float clampedHp = Mathf.Clamp01(_displayHpRatio);
            if (clampedHp > 0.0005f)
            {
                Rect hpRect = new Rect(fillBounds.x, fillBounds.y, fillBounds.width * clampedHp, fillBounds.height);
                GUI.color = new Color(1f, 1f, 1f, 0.98f * alpha);
                GUI.DrawTexture(hpRect, _hpFillTex);

                // Top specular sheen
                GUI.color = new Color(1f, 0.86f, 0.78f, 0.20f * alpha);
                GUI.DrawTexture(new Rect(hpRect.x, hpRect.y, hpRect.width, Mathf.Max(1.5f, 2f * scale)), _solidTex);

                // Leading ember edge when damaged
                if (clampedHp < 0.999f)
                {
                    GUI.color = new Color(1f, 0.78f, 0.45f, 0.75f * alpha);
                    GUI.DrawTexture(new Rect(hpRect.xMax - 2f * scale, hpRect.y, 2f * scale, hpRect.height), _solidTex);
                }
            }

            // Phase Dividers (33.3% & 66.7%)
            DrawPhaseTick(fillBounds, 0.3333f, scale, alpha);
            DrawPhaseTick(fillBounds, 0.6667f, scale, alpha);

            // HP Bar metallic frame
            DrawBorder(barRect, 1f, new Color(0.55f, 0.43f, 0.24f, 0.85f * alpha));

            // 7. Centered HP Text (current / max + %)
            GUI.color = prevColor;
            DrawShadowedLabel(barRect, _hpContent, _hpTextStyle, new Color(0.98f, 0.96f, 0.92f, alpha), alpha, scale);
        }

        private void DrawSkillWarningBanner(Rect rect, float scale, float alpha)
        {
            RefreshWarningTextCaches();

            Color prevColor = GUI.color;
            float pulse = Mathf.Sin(Time.unscaledTime * 8.5f) * 0.5f + 0.5f;

            // Outer shadow
            GUI.color = new Color(0f, 0f, 0f, 0.58f * alpha);
            GUI.DrawTexture(new Rect(rect.x + 2f * scale, rect.y + 3f * scale, rect.width, rect.height), _solidTex);

            // Body gradient
            GUI.color = new Color(1f, 1f, 1f, 0.93f * alpha);
            GUI.DrawTexture(rect, _warnIsDanger ? _warnDangerBgTex : _warnInfoBgTex);

            // Controlled pulsing border (no harsh blinding flash)
            Color baseBorder = _warnIsDanger
                ? new Color(0.86f, 0.22f, 0.18f, alpha)
                : new Color(0.84f, 0.64f, 0.24f, alpha);
            Color pulseBorder = _warnIsDanger
                ? new Color(1.00f, 0.58f, 0.32f, alpha)
                : new Color(1.00f, 0.88f, 0.52f, alpha);
            Color borderColor = Color.Lerp(baseBorder, pulseBorder, pulse * 0.55f);
            DrawBorder(rect, Mathf.Max(1f, 1.5f * scale), borderColor);

            // Countdown Progress Bar at bottom of warning banner
            float barH = 5f * scale;
            Rect progressBg = new Rect(rect.x + 6f * scale, rect.yMax - barH - 5f * scale, rect.width - 12f * scale, barH);
            GUI.color = new Color(0.04f, 0.02f, 0.03f, 0.9f * alpha);
            GUI.DrawTexture(progressBg, _solidTex);

            float ratio = _warnDuration > 0.001f ? Mathf.Clamp01(_warnRemaining / _warnDuration) : 0f;
            if (ratio > 0.001f)
            {
                Rect progressFill = new Rect(progressBg.x, progressBg.y, progressBg.width * ratio, progressBg.height);
                GUI.color = new Color(1f, 1f, 1f, 0.96f * alpha);
                GUI.DrawTexture(progressFill, _warnIsDanger ? _warnDangerFillTex : _warnInfoFillTex);
            }

            // Title & Remaining Seconds
            GUI.color = prevColor;
            Rect textRect = new Rect(rect.x + 12f * scale, rect.y + 4f * scale, rect.width - 78f * scale, rect.height - barH - 10f * scale);
            Color titleColor = _warnIsDanger
                ? new Color(1.0f, 0.82f, 0.74f, alpha)
                : new Color(0.98f, 0.90f, 0.70f, alpha);
            DrawShadowedLabel(textRect, _warnTitleContent, _warnTitleStyle, titleColor, alpha, scale);

            Rect timerRect = new Rect(rect.xMax - 68f * scale, textRect.y, 56f * scale, textRect.height);
            DrawShadowedLabel(timerRect, _warnTimerContent, _warnTimerStyle, new Color(1f, 0.92f, 0.76f, alpha), alpha, scale);
        }

        private void RefreshBossTextCaches()
        {
            GameLanguage lang = GameSettingsManager.Language;
            EnemyType bossType = _activeBoss.enemyType;

            if (bossType != _cachedBossType || lang != _cachedLang)
            {
                _cachedBossType = bossType;
                _tagContent.text = bossType == EnemyType.AncientDragonBoss ? "WORLD BOSS" : "BOSS";
                _nameContent.text = GetLocalizedBossName(bossType);
                _cachedPhase = -1;
            }

            if (_currentPhase != _cachedPhase || lang != _cachedLang)
            {
                _cachedPhase = _currentPhase;
                _phaseContent.text = _currentPhase switch
                {
                    1 => GameSettingsManager.L("GIAI ĐOẠN I", "PHASE I"),
                    2 => GameSettingsManager.L("GIAI ĐOẠN II", "PHASE II"),
                    _ => GameSettingsManager.L("GIAI ĐOẠN III", "PHASE III")
                };
            }

            int hpInt = Mathf.Max(0, Mathf.CeilToInt(_activeBoss.currentHp));
            int maxHpInt = Mathf.Max(1, Mathf.CeilToInt(_activeBoss.maxHp));
            int pctTenths = Mathf.Clamp(Mathf.RoundToInt((_activeBoss.currentHp / maxHpInt) * 1000f), 0, 1000);

            if (hpInt != _cachedHpInt || maxHpInt != _cachedMaxHpInt || pctTenths != _cachedPctTenths || lang != _cachedLang)
            {
                _cachedHpInt = hpInt;
                _cachedMaxHpInt = maxHpInt;
                _cachedPctTenths = pctTenths;

                _sb.Clear();
                AppendFormattedInt(_sb, hpInt);
                _sb.Append(" / ");
                AppendFormattedInt(_sb, maxHpInt);
                _sb.Append("  (");
                _sb.Append(pctTenths / 10);
                _sb.Append('.');
                _sb.Append(pctTenths % 10);
                _sb.Append("%)");
                _hpContent.text = _sb.ToString();
            }

            _cachedLang = lang;
        }

        private void RefreshWarningTextCaches()
        {
            GameLanguage lang = GameSettingsManager.Language;
            if (_cachedWarnTextKeyVi != _warnVi || _cachedWarnTextKeyEn != _warnEn ||
                _cachedWarnDanger != _warnIsDanger || _cachedLang != lang)
            {
                _cachedWarnTextKeyVi = _warnVi;
                _cachedWarnTextKeyEn = _warnEn;
                _cachedWarnDanger = _warnIsDanger;

                string skill = GameSettingsManager.L(_warnVi, _warnEn);
                string prefix = _warnIsDanger
                    ? GameSettingsManager.L("[!] CẢNH BÁO: ", "[!] WARNING: ")
                    : GameSettingsManager.L("[*] CHIÊU THỨC: ", "[*] SKILL: ");

                _sb.Clear();
                _sb.Append(prefix);
                _sb.Append(skill);
                _warnTitleContent.text = _sb.ToString();
            }

            int tenths = Mathf.Max(0, Mathf.CeilToInt(_warnRemaining * 10f));
            if (tenths != _cachedWarnTenths)
            {
                _cachedWarnTenths = tenths;
                _sb.Clear();
                _sb.Append(tenths / 10);
                _sb.Append('.');
                _sb.Append(tenths % 10);
                _sb.Append('s');
                _warnTimerContent.text = _sb.ToString();
            }
        }

        private static string GetLocalizedBossName(EnemyType type)
        {
            return type switch
            {
                EnemyType.AncientDragonBoss => GameSettingsManager.L("Xích Diễm Long Vương", "Crimson Flame Dragon Lord"),
                EnemyType.SkeletonLordBoss => GameSettingsManager.L("Cốt Vương Thiết Giáp", "Ironclad Skeleton Lord"),
                EnemyType.ThunderDemonBoss => GameSettingsManager.L("Lôi Đế Độc Giác", "One-Horned Thunder Emperor"),
                EnemyType.InfernoFloraBoss => GameSettingsManager.L("Hỏa Hoa Nữ Hoàng", "Inferno Flora Queen"),
                EnemyType.ColossusTitanBoss => GameSettingsManager.L("Bạo Chúa Nham Thạch", "Magma Colossus Titan"),
                EnemyType.ScorpionEmperorBoss => GameSettingsManager.L("Đế Vương Bò Cạp Hắc Diện", "Obsidian Scorpion Emperor"),
                EnemyType.ReaperArchonBoss => GameSettingsManager.L("Tử Thần Hắc Hỏa", "Blackflame Reaper Archon"),
                _ => GameSettingsManager.L("Thủ Lĩnh", "Boss")
            };
        }

        private static void AppendFormattedInt(StringBuilder sb, int value)
        {
            if (value < 1000)
            {
                sb.Append(value);
                return;
            }

            if (value >= 1000000)
            {
                int m = value / 1000000;
                int k = (value / 1000) % 1000;
                int u = value % 1000;
                sb.Append(m).Append(',');
                AppendZeroPadded3(sb, k);
                sb.Append(',');
                AppendZeroPadded3(sb, u);
            }
            else
            {
                int k = value / 1000;
                int u = value % 1000;
                sb.Append(k).Append(',');
                AppendZeroPadded3(sb, u);
            }
        }

        private static void AppendZeroPadded3(StringBuilder sb, int val)
        {
            if (val < 10) sb.Append("00");
            else if (val < 100) sb.Append('0');
            sb.Append(val);
        }

        private static void DrawPhaseTick(Rect fillBounds, float normX, float scale, float alpha)
        {
            float x = Mathf.Round(fillBounds.x + fillBounds.width * normX);
            GUI.color = new Color(0.05f, 0.03f, 0.04f, 0.85f * alpha);
            GUI.DrawTexture(new Rect(x - 1f, fillBounds.y, 2f, fillBounds.height), _solidTex);
            GUI.color = new Color(0.88f, 0.72f, 0.40f, 0.55f * alpha);
            GUI.DrawTexture(new Rect(x, fillBounds.y + 1f * scale, 1f, fillBounds.height - 2f * scale), _solidTex);
        }

        private static void DrawBorder(Rect rect, float thickness, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, thickness), _solidTex);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), _solidTex);
            GUI.DrawTexture(new Rect(rect.x, rect.y, thickness, rect.height), _solidTex);
            GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), _solidTex);
        }

        private static void DrawCornerTicks(Rect rect, float len, float thick, Color color)
        {
            GUI.color = color;
            // Top-Left
            GUI.DrawTexture(new Rect(rect.x, rect.y, len, thick), _solidTex);
            GUI.DrawTexture(new Rect(rect.x, rect.y, thick, len), _solidTex);
            // Top-Right
            GUI.DrawTexture(new Rect(rect.xMax - len, rect.y, len, thick), _solidTex);
            GUI.DrawTexture(new Rect(rect.xMax - thick, rect.y, thick, len), _solidTex);
            // Bottom-Left
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - thick, len, thick), _solidTex);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - len, thick, len), _solidTex);
            // Bottom-Right
            GUI.DrawTexture(new Rect(rect.xMax - len, rect.yMax - thick, len, thick), _solidTex);
            GUI.DrawTexture(new Rect(rect.xMax - thick, rect.yMax - len, thick, len), _solidTex);
        }

        private static void DrawShadowedLabel(Rect rect, GUIContent content, GUIStyle style, Color textColor, float alpha, float scale)
        {
            float off = Mathf.Max(1f, 1.2f * scale);
            style.normal.textColor = new Color(0.03f, 0.02f, 0.04f, 0.92f * alpha);
            GUI.Label(new Rect(rect.x + off, rect.y + off, rect.width, rect.height), content, style);
            GUI.Label(new Rect(rect.x - off * 0.5f, rect.y, rect.width, rect.height), content, style);
            style.normal.textColor = textColor;
            GUI.Label(rect, content, style);
        }

        private void EnsureStyles(float scale)
        {
            if (_stylesReady && Mathf.Abs(_lastStyleScale - scale) < 0.02f)
                return;

            _lastStyleScale = scale;
            _stylesReady = true;

            _tagStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = Mathf.RoundToInt(10f * scale),
                clipping = TextClipping.Clip
            };

            _nameStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Bold,
                fontSize = Mathf.RoundToInt(16f * scale),
                clipping = TextClipping.Clip
            };

            _phaseStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleRight,
                fontStyle = FontStyle.Bold,
                fontSize = Mathf.RoundToInt(12f * scale),
                clipping = TextClipping.Clip
            };

            _hpTextStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = Mathf.RoundToInt(13f * scale),
                clipping = TextClipping.Clip
            };

            _warnTitleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Bold,
                fontSize = Mathf.RoundToInt(14f * scale),
                clipping = TextClipping.Clip
            };

            _warnTimerStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleRight,
                fontStyle = FontStyle.Bold,
                fontSize = Mathf.RoundToInt(13f * scale),
                clipping = TextClipping.Clip
            };
        }

        private static void EnsureTextures()
        {
            if (_solidTex == null)
            {
                _solidTex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
                _solidTex.SetPixel(0, 0, Color.white);
                _solidTex.Apply(false, true);
            }

            if (_panelBgTex == null)
            {
                _panelBgTex = BuildVerticalGradient(16,
                    new Color(0.11f, 0.08f, 0.12f, 0.94f),
                    new Color(0.06f, 0.05f, 0.08f, 0.96f),
                    new Color(0.04f, 0.03f, 0.05f, 0.98f));
            }

            if (_barBgTex == null)
            {
                _barBgTex = BuildVerticalGradient(8,
                    new Color(0.03f, 0.02f, 0.03f, 1f),
                    new Color(0.06f, 0.04f, 0.06f, 1f),
                    new Color(0.09f, 0.06f, 0.08f, 1f));
            }

            if (_hpFillTex == null)
            {
                _hpFillTex = BuildVerticalGradient(16,
                    new Color(0.88f, 0.24f, 0.18f, 1f),
                    new Color(0.66f, 0.11f, 0.12f, 1f),
                    new Color(0.36f, 0.05f, 0.08f, 1f));
            }

            if (_hpTrailTex == null)
            {
                _hpTrailTex = BuildVerticalGradient(8,
                    new Color(1.00f, 0.90f, 0.62f, 1f),
                    new Color(0.88f, 0.56f, 0.18f, 1f),
                    new Color(0.62f, 0.32f, 0.08f, 1f));
            }

            if (_warnDangerBgTex == null)
            {
                _warnDangerBgTex = BuildVerticalGradient(12,
                    new Color(0.18f, 0.04f, 0.06f, 0.94f),
                    new Color(0.10f, 0.02f, 0.04f, 0.96f),
                    new Color(0.06f, 0.01f, 0.02f, 0.98f));
            }

            if (_warnInfoBgTex == null)
            {
                _warnInfoBgTex = BuildVerticalGradient(12,
                    new Color(0.15f, 0.10f, 0.05f, 0.94f),
                    new Color(0.09f, 0.06f, 0.03f, 0.96f),
                    new Color(0.05f, 0.03f, 0.02f, 0.98f));
            }

            if (_warnDangerFillTex == null)
            {
                _warnDangerFillTex = BuildVerticalGradient(4,
                    new Color(1.00f, 0.52f, 0.24f, 1f),
                    new Color(0.85f, 0.18f, 0.14f, 1f),
                    new Color(0.55f, 0.08f, 0.08f, 1f));
            }

            if (_warnInfoFillTex == null)
            {
                _warnInfoFillTex = BuildVerticalGradient(4,
                    new Color(1.00f, 0.85f, 0.42f, 1f),
                    new Color(0.82f, 0.56f, 0.16f, 1f),
                    new Color(0.54f, 0.34f, 0.08f, 1f));
            }
        }

        private static Texture2D BuildVerticalGradient(int height, Color top, Color mid, Color bottom)
        {
            var tex = new Texture2D(1, height, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp
            };

            for (int y = 0; y < height; y++)
            {
                float t = height > 1 ? (float)y / (height - 1) : 0f;
                // Unity Texture2D y=0 is bottom, y=height-1 is top
                Color c = t < 0.5f
                    ? Color.Lerp(bottom, mid, t * 2f)
                    : Color.Lerp(mid, top, (t - 0.5f) * 2f);
                tex.SetPixel(0, y, c);
            }

            tex.Apply(false, true);
            return tex;
        }
    }
}
