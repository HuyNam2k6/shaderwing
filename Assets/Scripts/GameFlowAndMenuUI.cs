using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Shaderwing.Procedural;

namespace Shaderwing
{
    /// <summary>
    /// Quản lý Luồng Trò Chơi & Giao Diện Hệ Thống (Zero-GC, No Plastic Look):
    /// 1. Main Menu trên nền 3D trực tiếp (camera xoay vòng quanh Đảo Bay 3D thực tế + chuyển góc mượt về sau lưng nhân vật khi Play).
    /// 2. Bảng Cài Đặt Âm Thanh & Đồ Họa đầy đủ + Bảng Chỉnh Âm Lượng Nhanh (Quick Audio Mixer [F10]) đồng bộ tức thì với GameSettingsManager.
    /// 3. Đặt Lại Tiến Độ / New Game an toàn (xác nhận 2 bước, giữ nguyên cấu hình Âm thanh/Đồ họa/Ngôn ngữ).
    /// 4. Màn hình Trọng Thương / Hồi Sinh (Death & Respawn Overlay) với vignette đỏ-đen trầm, đếm ngược, nút Hồi Sinh Ngay và ánh kim quang hồi phục.
    /// </summary>
    public class GameFlowAndMenuUI : MonoBehaviour
    {
        private enum MenuSubModal
        {
            None = 0,
            Settings = 1,
            ConfirmNewGame = 2
        }

        private enum VolumeChannel
        {
            Master = 0,
            Bgm = 1,
            Sfx = 2
        }

        private static GameFlowAndMenuUI _instance;
        private static bool _hasEnteredGameplayThisSession;
        private static bool _isQuitting;

        /// <summary>
        /// Thuộc tính static để Coordinator khóa điều khiển nhân vật khi đang mở Main Menu.
        /// </summary>
        public static bool IsMainMenuOpen => _instance != null && _instance._isMainMenuActive;

        /// <summary>
        /// Đang mở bảng chỉnh âm lượng nhanh trong trận.
        /// </summary>
        public static bool IsQuickAudioOpen => _instance != null && _instance._isQuickAudioOpen;

        /// <summary>
        /// Đang hiển thị màn hình Trọng Thương / Hồi Sinh.
        /// </summary>
        public static bool IsPlayerDownedOverlayActive => _instance != null && _instance._isDownedActive;

        /// <summary>
        /// Sự kiện phát ra khi người chơi bấm nút "Hồi Sinh Ngay / Respawn Now".
        /// </summary>
        public static event Action OnImmediateRespawnRequested;

        // Cached static textures & zero-GC lookup tables
        private static Texture2D _texSolid;
        private static Texture2D _texTopLetterbox;
        private static Texture2D _texBotLetterbox;
        private static Texture2D _texMetalPanel;
        private static Texture2D _texSubSectionBg;
        private static Texture2D _texBtnNormal;
        private static Texture2D _texBtnHover;
        private static Texture2D _texBtnPrimary;
        private static Texture2D _texBtnPrimaryHover;
        private static Texture2D _texBtnDanger;
        private static Texture2D _texSliderTrack;
        private static Texture2D _texSliderFillGold;
        private static Texture2D _texDeathVignette;
        private static Texture2D _texDeathBanner;
        private static Texture2D _texReviveVeil;
        private static Texture2D _texGoldRule;
        private static Texture2D _texDiamond;
        private static Texture2D _texCrimsonEmblem;
        private static bool _texturesBuilt;

        private static string[] _pctLabels;
        private static string[] _tenthsSecLabels;

        // State: Main Menu & Live 3D Camera
        private bool _isMainMenuActive;
        private float _menuFadeAlpha;
        private MenuSubModal _activeSubModal = MenuSubModal.None;
        private bool _hasSavedProgressCached;
        private float _nextSaveCheckTime;

        private float _orbitAngleDeg = 28f;
        private float _orbitWaveTime;
        private Vector3 _lastOrbitCamPos;
        private Quaternion _lastOrbitCamRot = Quaternion.identity;
        private bool _hasLastOrbitPose;
        private float _camSwoopTimer;
        private const float CamSwoopDuration = 0.58f;
        private Camera _cachedMainCam;

        // State: Quick Audio Mixer (in-game)
        private bool _isQuickAudioOpen;
        private int _activeSliderDragId = -1;

        // State: Death & Respawn Overlay
        private PlayerStats _cachedStats;
        private float _nextStatsLookupTime;
        private bool _wasPlayerDeadLastFrame;
        private bool _isDownedActive;
        private float _downedDuration = 2.0f;
        private float _downedRemaining;
        private float _deathOverlayAlpha;
        private float _reviveFlashAlpha;

        // Cached localized UI labels (chỉ cập nhật khi đổi ngôn ngữ — Zero-GC trong OnGUI)
        private GameLanguage _cachedLang = (GameLanguage)(-1);
        private string _txtSubtitle;
        private string _txtBtnPlay;
        private string _txtBtnContinue;
        private string _txtBtnSettings;
        private string _txtBtnNewGame;
        private string _txtSettingsTitle;
        private string _txtMasterVol;
        private string _txtBgmVol;
        private string _txtSfxVol;
        private string _txtMuted;
        private string _txtQuickMute;
        private string _txtGraphics;
        private string _txtLow;
        private string _txtMed;
        private string _txtHigh;
        private string _txtTargetFps;
        private string _txtShowFps;
        private string _txtOn;
        private string _txtOff;
        private string _txtLanguage;
        private string _txtResetDefaults;
        private string _txtSaveBack;
        private string _txtConfirmResetTitle;
        private string _txtConfirmResetDesc;
        private string _txtConfirmResetYes;
        private string _txtCancel;
        private string _txtFallenTitle;
        private string _txtFallenSub;
        private string _txtRespawnNow;
        private string _txtQuickAudioHeader;
        private string _txtQuickMenuBtn;
        private string _txtHudAudioPill;
        private string _txtHudMenuPill;

        // Cached GUIStyles
        private GUIStyle _logoShadowStyle;
        private GUIStyle _logoMainStyle;
        private GUIStyle _logoSubStyle;
        private GUIStyle _btnMainStyle;
        private GUIStyle _btnSmallStyle;
        private GUIStyle _sectionHeaderStyle;
        private GUIStyle _rowLabelStyle;
        private GUIStyle _rowValueStyle;
        private GUIStyle _bodyWrapStyle;
        private GUIStyle _deathTitleStyle;
        private GUIStyle _deathSubStyle;
        private GUIStyle _pillBtnStyle;
        private int _lastStyledScaleKey = -1;

        private static readonly int[] FpsOptions = { 30, 60, 90, 120 };
        private static readonly string[] FpsOptionLabels = { "30 FPS", "60 FPS", "90 FPS", "120 FPS" };
        private static int _lastEscapeConsumedFrame = -1;

        public static bool WasEscapeConsumedThisFrame => _lastEscapeConsumedFrame == Time.frameCount;

        public static bool IsPointOverQuickAudioHud(Vector2 guiPos)
        {
            if (_instance == null || _instance._isMainMenuActive || _instance._isDownedActive || ScenePortalTransition.IsTransitioning)
                return false;
            if (MultiClassPlayerController.IsAnyFullscreenOverlayOpen)
                return false;

            float sw = Screen.width;
            float sh = Screen.height;
            float hudScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.72f, 1.30f);
            float x = 96f * hudScale;
            float y = 102f * hudScale;
            float pillsW = (90f + 6f + 72f) * hudScale;
            float pillH = 23f * hudScale;

            if (new Rect(x - 2f, y - 2f, pillsW + 4f, pillH + 4f).Contains(guiPos))
                return true;

            if (_instance._isQuickAudioOpen)
            {
                float uiScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.75f, 1.35f);
                Rect panelRect = new Rect(x - 4f, y + pillH + 4f * hudScale, 316f * uiScale + 8f, 186f * uiScale + 8f);
                if (panelRect.Contains(guiPos))
                    return true;
            }

            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
            _hasEnteredGameplayThisSession = false;
            _isQuitting = false;
            _lastEscapeConsumedFrame = -1;
            OnImmediateRespawnRequested = null;

            _texturesBuilt = false;
            _texSolid = null;
            _texTopLetterbox = null;
            _texBotLetterbox = null;
            _texMetalPanel = null;
            _texSubSectionBg = null;
            _texBtnNormal = null;
            _texBtnHover = null;
            _texBtnPrimary = null;
            _texBtnPrimaryHover = null;
            _texBtnDanger = null;
            _texSliderTrack = null;
            _texSliderFillGold = null;
            _texDeathVignette = null;
            _texDeathBanner = null;
            _texReviveVeil = null;
            _texGoldRule = null;
            _texDiamond = null;
            _texCrimsonEmblem = null;

            _pctLabels = null;
            _tenthsSecLabels = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitializeAfterSceneLoad()
        {
            if (Application.isPlaying)
                EnsureInstance();
        }

        public static GameFlowAndMenuUI EnsureInstance()
        {
            if (_instance != null) return _instance;
            if (_isQuitting) return null;

            _instance = FindAnyObjectByType<GameFlowAndMenuUI>();
            if (_instance != null) return _instance;

            var go = new GameObject("__GameFlowAndMenuUI");
            go.hideFlags = HideFlags.DontSave;
            if (Application.isPlaying)
                DontDestroyOnLoad(go);
            _instance = go.AddComponent<GameFlowAndMenuUI>();
            return _instance;
        }

        // =====================================================================
        // PUBLIC API ĐỂ COORDINATOR / GAMEPLAY GỌI TRỰC TIẾP
        // =====================================================================

        public static void OpenMainMenu()
        {
            var inst = EnsureInstance();
            if (inst == null) return;
            inst._isMainMenuActive = true;
            inst._activeSubModal = MenuSubModal.None;
            inst._isQuickAudioOpen = false;
            inst._hasSavedProgressCached = GameSettingsManager.HasSavedGameProgress();
            inst.SyncHudHiddenForMainMenu(true);
            WorldNpcHubManager.CloseAllNpcPanels();
        }

        public static void CloseMainMenuAndPlay()
        {
            var inst = EnsureInstance();
            if (inst == null || !inst._isMainMenuActive) return;

            _hasEnteredGameplayThisSession = true;
            inst._isMainMenuActive = false;
            inst._activeSubModal = MenuSubModal.None;
            if (inst._hasLastOrbitPose)
                inst._camSwoopTimer = CamSwoopDuration;
            inst.SyncHudHiddenForMainMenu(false);
            ProceduralSfxManager.PlayUiClick();
        }

        public static void ToggleQuickAudioPanel()
        {
            var inst = EnsureInstance();
            if (inst == null || inst._isMainMenuActive) return;
            inst._isQuickAudioOpen = !inst._isQuickAudioOpen;
            ProceduralSfxManager.PlayUiClick();
        }

        public static void OpenQuickAudioPanel(bool open)
        {
            var inst = EnsureInstance();
            if (inst == null) return;
            inst._isQuickAudioOpen = open && !inst._isMainMenuActive;
        }

        /// <summary>
        /// Thông báo người chơi vừa bị gục ngã / trọng thương để mở màn hình Death & Respawn Overlay.
        /// </summary>
        public static void NotifyPlayerDowned(float respawnDuration = 2.0f)
        {
            var inst = EnsureInstance();
            if (inst == null) return;

            float dur = Mathf.Max(0.5f, respawnDuration);
            bool newlyTriggered = !inst._isDownedActive;
            inst._isDownedActive = true;
            inst._downedDuration = dur;
            inst._downedRemaining = dur;
            inst._wasPlayerDeadLastFrame = true;
            inst._isQuickAudioOpen = false;

            if (newlyTriggered)
                ProceduralSfxManager.PlayPlayerDeath();
        }

        /// <summary>
        /// Thông báo người chơi đã hồi sinh, phát âm thanh & hiệu ứng bừng sáng kim quang.
        /// </summary>
        public static void NotifyPlayerRevived()
        {
            var inst = EnsureInstance();
            if (inst == null) return;
            inst.CompletePlayerRevivalVisuals();
        }

        // =====================================================================
        // LIFECYCLE & UPDATE / LATEUPDATE (ZERO-GC)
        // =====================================================================

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            EnsureLookupArrays();
            GameSettingsManager.EnsureInitialized();
            ProceduralSfxManager.Ensure();

            // Mở Main Menu trên nền 3D trực tiếp ở lần đầu tiên khởi động phiên chơi
            if (!_hasEnteredGameplayThisSession)
            {
                _isMainMenuActive = true;
                _menuFadeAlpha = 1f;
                _hasSavedProgressCached = GameSettingsManager.HasSavedGameProgress();
            }
        }

        private void OnEnable()
        {
            SceneManager.activeSceneChanged += OnSceneChanged;
        }

        private void OnDisable()
        {
            SceneManager.activeSceneChanged -= OnSceneChanged;
        }

        private void OnApplicationQuit()
        {
            _isQuitting = true;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void OnSceneChanged(Scene oldScene, Scene newScene)
        {
            _cachedStats = null;
            _cachedMainCam = null;
            _wasPlayerDeadLastFrame = false;
            _isDownedActive = false;
            _deathOverlayAlpha = 0f;
            _hasSavedProgressCached = GameSettingsManager.HasSavedGameProgress();
        }

        private void SyncHudHiddenForMainMenu(bool hide)
        {
            var stats = ResolvePlayerStats();
            if (stats != null)
                stats.hideHud = hide;
        }

        private PlayerStats ResolvePlayerStats()
        {
            if (_cachedStats != null) return _cachedStats;
            if (Time.unscaledTime >= _nextStatsLookupTime)
            {
                _nextStatsLookupTime = Time.unscaledTime + 0.5f;
                _cachedStats = FindAnyObjectByType<PlayerStats>();
            }
            return _cachedStats;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt > 0.1f) dt = 0.1f;

            var kb = Keyboard.current;

            // 1. Luồng Main Menu
            if (_isMainMenuActive)
            {
                _menuFadeAlpha = Mathf.MoveTowards(_menuFadeAlpha, 1f, dt * 3.2f);
                _orbitWaveTime += dt;
                _orbitAngleDeg = Mathf.Repeat(_orbitAngleDeg + dt * 7.2f, 360f);

                if (Time.unscaledTime >= _nextSaveCheckTime)
                {
                    _nextSaveCheckTime = Time.unscaledTime + 1.0f;
                    _hasSavedProgressCached = GameSettingsManager.HasSavedGameProgress();
                    SyncHudHiddenForMainMenu(true);
                }

                if (kb != null && kb.escapeKey.wasPressedThisFrame)
                {
                    if (_activeSubModal != MenuSubModal.None)
                    {
                        _activeSubModal = MenuSubModal.None;
                        GameSettingsManager.FlushAudioPrefs();
                        ProceduralSfxManager.PlayUiClick();
                    }
                    else if (_hasEnteredGameplayThisSession)
                    {
                        CloseMainMenuAndPlay();
                    }
                }
                return;
            }

            if (_menuFadeAlpha > 0f)
                _menuFadeAlpha = Mathf.MoveTowards(_menuFadeAlpha, 0f, dt * 3.4f);

            // 2. Phím tắt Bảng Chỉnh Âm Lượng Nhanh (F10)
            if (MultiClassPlayerController.IsAnyFullscreenOverlayOpen)
            {
                if (_isQuickAudioOpen)
                {
                    _isQuickAudioOpen = false;
                    GameSettingsManager.FlushAudioPrefs();
                }
            }
            else if (kb != null && kb.f10Key.wasPressedThisFrame && !ScenePortalTransition.IsTransitioning)
            {
                ToggleQuickAudioPanel();
            }
            if (_isQuickAudioOpen && kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                _isQuickAudioOpen = false;
                _lastEscapeConsumedFrame = Time.frameCount;
                GameSettingsManager.FlushAudioPrefs();
                ProceduralSfxManager.PlayUiClick();
            }

            // 3. Tự động theo dõi trạng thái Tử Vong / Hồi Sinh từ PlayerStats
            UpdateDeathAndRespawnTracking(dt, kb);
        }

        private void UpdateDeathAndRespawnTracking(float dt, Keyboard kb)
        {
            if (ScenePortalTransition.IsTransitioning)
            {
                _isDownedActive = false;
                _deathOverlayAlpha = 0f;
                return;
            }

            if (_reviveFlashAlpha > 0f)
                _reviveFlashAlpha = Mathf.MoveTowards(_reviveFlashAlpha, 0f, dt * 1.45f);

            PlayerStats stats = ResolvePlayerStats();
            if (stats != null)
            {
                bool deadNow = stats.currentHp <= 0f;
                if (deadNow && !_wasPlayerDeadLastFrame)
                {
                    // Tự động kích hoạt nếu NotifyPlayerDowned chưa được gọi trước đó trong frame này
                    if (!_isDownedActive)
                        NotifyPlayerDowned(2.0f);
                }
                else if (!deadNow && (_wasPlayerDeadLastFrame || _isDownedActive))
                {
                    CompletePlayerRevivalVisuals();
                }
                _wasPlayerDeadLastFrame = deadNow;
            }

            if (_isDownedActive)
            {
                _deathOverlayAlpha = Mathf.MoveTowards(_deathOverlayAlpha, 1f, dt * 4.2f);
                _downedRemaining = Mathf.Max(0f, _downedRemaining - dt);

                // Phím Space hoặc F để Hồi Sinh Ngay Lập Tức
                if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame))
                {
                    TriggerImmediateRespawnNow();
                }
            }
            else if (_deathOverlayAlpha > 0f)
            {
                _deathOverlayAlpha = Mathf.MoveTowards(_deathOverlayAlpha, 0f, dt * 3.6f);
            }
        }

        private void CompletePlayerRevivalVisuals()
        {
            if (!_isDownedActive && !_wasPlayerDeadLastFrame) return;
            _isDownedActive = false;
            _wasPlayerDeadLastFrame = false;
            _downedRemaining = 0f;
            _reviveFlashAlpha = 0.52f;
            ProceduralSfxManager.PlayPlayerRevive();
        }

        private void TriggerImmediateRespawnNow()
        {
            PlayerStats stats = ResolvePlayerStats();
            if (stats != null)
            {
                stats.FullRestoreOnRespawn();
            }

            // Đưa nhân vật đứng thẳng tại điểm hồi sinh bản đồ nếu đang nằm gục
            var players = MultiClassPlayerController.ActivePlayers;
            if (players.Count > 0 && players[0] != null)
            {
                var p = players[0];
                var map = ProceduralSkyIslandMap.ActiveInstance ?? FindAnyObjectByType<ProceduralSkyIslandMap>();
                if (map != null)
                {
                    Vector3 spawn = map.GetMapSpawnPoint();
                    if (Physics.Raycast(spawn + Vector3.up * 25f, Vector3.down, out RaycastHit hit, 80f))
                        spawn.y = hit.point.y + 0.05f;
                    p.transform.position = spawn;
                }
                Transform bodyRoot = p.transform.Find("__PlayerVisualBody");
                if (bodyRoot != null)
                {
                    bodyRoot.localPosition = Vector3.zero;
                    bodyRoot.localRotation = Quaternion.identity;
                }
            }

            OnImmediateRespawnRequested?.Invoke();
            CompletePlayerRevivalVisuals();
        }

        private void LateUpdate()
        {
            // Điều khiển Camera xoay vòng mượt quanh Đảo Bay 3D trực tiếp khi ở Main Menu
            // và lướt mượt (swoop) về sau lưng nhân vật khi nhấn Play / Continue!
            if (!_isMainMenuActive && _camSwoopTimer <= 0f) return;

            if (_cachedMainCam == null)
                _cachedMainCam = Camera.main;
            if (_cachedMainCam == null) return;

            Transform camTr = _cachedMainCam.transform;

            if (_isMainMenuActive)
            {
                var map = ProceduralSkyIslandMap.ActiveInstance;
                bool isMap2 = map != null && map.mapThemeId == 1;
                Vector3 mapOrigin = map != null ? map.transform.position : Vector3.zero;

                Vector3 lookCenter = mapOrigin + new Vector3(0f, isMap2 ? 14.5f : 10.5f, isMap2 ? -18f : -8f);
                float radius = (isMap2 ? 72f : 76f) + Mathf.Sin(_orbitWaveTime * 0.27f) * 6.5f;
                float height = (isMap2 ? 31f : 26.5f) + Mathf.Sin(_orbitWaveTime * 0.41f) * 3.8f;

                float rad = _orbitAngleDeg * Mathf.Deg2Rad;
                Vector3 orbitOffset = new Vector3(Mathf.Sin(rad) * radius, height, Mathf.Cos(rad) * radius);
                Vector3 targetPos = lookCenter + orbitOffset;
                Quaternion targetRot = Quaternion.LookRotation((lookCenter - targetPos).normalized, Vector3.up);

                if (!_hasLastOrbitPose)
                {
                    _lastOrbitCamPos = targetPos;
                    _lastOrbitCamRot = targetRot;
                    _hasLastOrbitPose = true;
                }
                else
                {
                    float follow = 1f - Mathf.Exp(-4.5f * Time.unscaledDeltaTime);
                    _lastOrbitCamPos = Vector3.Lerp(_lastOrbitCamPos, targetPos, follow);
                    _lastOrbitCamRot = Quaternion.Slerp(_lastOrbitCamRot, targetRot, follow);
                }

                camTr.position = _lastOrbitCamPos;
                camTr.rotation = _lastOrbitCamRot;
                _cachedMainCam.fieldOfView = Mathf.Lerp(_cachedMainCam.fieldOfView, 64f, 4f * Time.unscaledDeltaTime);
            }
            else if (_camSwoopTimer > 0f)
            {
                // MultiClassPlayerController.Update() vừa đặt camTr vào vị trí gameplay chuẩn -> nội suy mượt từ góc panorama xuống!
                Vector3 gameplayPos = camTr.position;
                Quaternion gameplayRot = camTr.rotation;

                _camSwoopTimer = Mathf.Max(0f, _camSwoopTimer - Time.unscaledDeltaTime);
                float u = 1f - (_camSwoopTimer / CamSwoopDuration);
                float smooth = u * u * (3f - 2f * u);

                camTr.position = Vector3.Lerp(_lastOrbitCamPos, gameplayPos, smooth);
                camTr.rotation = Quaternion.Slerp(_lastOrbitCamRot, gameplayRot, smooth);

                if (_camSwoopTimer <= 0f)
                    _hasLastOrbitPose = false;
            }
        }

        // =====================================================================
        // ĐẶT LẠI TIẾN ĐỘ (NEW GAME) AN TOÀN — GIỮ NGUYÊN CÀI ĐẶT ÂM THANH & ĐỒ HỌA
        // =====================================================================

        private void ExecuteConfirmedNewGameReset()
        {
            // 1. Xóa các khóa tiến độ trong PlayerPrefs (TUYỆT ĐỐI KHÔNG xóa Shaderwing_Set_* của GameSettingsManager)
            string[] progressKeys =
            {
                "Shaderwing_QuestProgress_v1",
                "Shaderwing_Potential_v4",
                "Shaderwing_Potential64_v5",
                "Shaderwing_SpentPotential64_v5",
                "Shaderwing_SpentPotential_v4",
                "Shaderwing_GoldCoins_v1",
                "Shaderwing_Diamonds_v1",
                "Shaderwing_StarterPack_v1",
                "Shaderwing_RebalanceTestGrant_v1",
                "Shaderwing_PlayerLevel_v1",
                "Shaderwing_PlayerExp_v1",
                "Shaderwing_QNormal_v1",
                "Shaderwing_QBoss_v1",
                "Shaderwing_QDragon_v1",
                "Shaderwing_QClaimed_v1",
                "Shaderwing_Skill1Lv_v4",
                "Shaderwing_Skill2Lv_v4",
                "Shaderwing_Skill3Lv_v4",
                "Shaderwing_Skill4Lv_v4",
                "Shaderwing_AtkLv_v4",
                "Shaderwing_HpLv_v4",
                "Shaderwing_ArmorLv_v4",
                "Shaderwing_EnergyLv_v4",
                "Shaderwing_TestGrant2M_v1",
                "Shaderwing_TestGrant10M_20kD_v1",
                "Shaderwing_TestGrant10B_100M_v1",
                "Shaderwing_TestGrantPlus100B_v1",
                "Shaderwing_RedLootInv_v1",
                "Shaderwing_RestoreDragonAndAdd5Voxel_v4",
                "Shaderwing_StarterVoxelGreen_v1",
                "Shaderwing_Wardrobe_Hat",
                "Shaderwing_Wardrobe_Headband",
                "Shaderwing_Wardrobe_Face",
                "Shaderwing_Wardrobe_Back",
                "Shaderwing_Wardrobe_OutfitCol",
                "Shaderwing_Wardrobe_HairCol",
                ScenePortalTransition.PrefActiveHeroClass
            };

            for (int i = 0; i < progressKeys.Length; i++)
                PlayerPrefs.DeleteKey(progressKeys[i]);

            for (int i = 0; i < 4; i++)
            {
                PlayerPrefs.DeleteKey("Shaderwing_StatEndTicks_" + i);
                PlayerPrefs.DeleteKey("Shaderwing_SkillEndTicks_" + i);
                PlayerPrefs.DeleteKey("Shaderwing_StatDurSec_" + i);
                PlayerPrefs.DeleteKey("Shaderwing_SkillDurSec_" + i);
            }
            PlayerPrefs.Save();

            // 2. Làm mới bộ nhớ đệm tĩnh của QuestProgressSystem & RedLootInventory
            var questSys = FindAnyObjectByType<QuestProgressSystem>();
            if (questSys != null)
                questSys.ResetAllProgress();

            try
            {
                MethodInfo resetInv = typeof(RedLootInventory).GetMethod("ResetStatics", BindingFlags.NonPublic | BindingFlags.Static);
                if (resetInv != null) resetInv.Invoke(null, null);
            }
            catch { }

            // 3. Đóng Main Menu & nạp mới lại Đảo Khởi Nguyên (SampleScene)
            _activeSubModal = MenuSubModal.None;
            _hasEnteredGameplayThisSession = true;
            _isMainMenuActive = false;
            _hasSavedProgressCached = false;
            SyncHudHiddenForMainMenu(false);

            ProceduralSfxManager.PlayPortalWarp();
            if (Application.CanStreamedLevelBeLoaded(ScenePortalTransition.SceneMap1Sakura))
                SceneManager.LoadScene(ScenePortalTransition.SceneMap1Sakura, LoadSceneMode.Single);
            else
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex, LoadSceneMode.Single);
        }

        // =====================================================================
        // CACHE TEXTURES, CHUỖI ĐỊNH DẠNG & STYLES (ZERO-GC PER FRAME)
        // =====================================================================

        private static void EnsureLookupArrays()
        {
            if (_pctLabels == null)
            {
                _pctLabels = new string[101];
                for (int i = 0; i <= 100; i++)
                    _pctLabels[i] = i + "%";
            }
            if (_tenthsSecLabels == null)
            {
                _tenthsSecLabels = new string[201];
                for (int i = 0; i <= 200; i++)
                {
                    int whole = i / 10;
                    int frac = i % 10;
                    _tenthsSecLabels[i] = whole + "." + frac + "s";
                }
            }
        }

        private void RefreshLocalizedLabelsIfNeeded()
        {
            GameLanguage lang = GameSettingsManager.Language;
            if (_cachedLang == lang && _txtBtnPlay != null) return;
            _cachedLang = lang;

            _txtSubtitle = GameSettingsManager.L(
                "ĐẠI LỤC QUANG DỰC  •  TAM HỆ TRANH HÙNG",
                "FLOATING REALM OF ASURA, BLADE & DRAGON");
            _txtBtnPlay = GameSettingsManager.L("⚔   VÀO CHIẾN ĐẤU", "⚔   PLAY");
            _txtBtnContinue = GameSettingsManager.L("⚔   TIẾP TỤC CHIẾN ĐẤU", "⚔   CONTINUE");
            _txtBtnSettings = GameSettingsManager.L("⚙   CÀI ĐẶT ÂM THANH & ĐỒ HỌA", "⚙   AUDIO & GRAPHICS SETTINGS");
            _txtBtnNewGame = GameSettingsManager.L("↺   ĐẶT LẠI TIẾN ĐỘ (NEW GAME)", "↺   NEW GAME (RESET PROGRESS)");

            _txtSettingsTitle = GameSettingsManager.L("⚙  CÀI ĐẶT ÂM THANH & ĐỒ HỌA", "⚙  AUDIO & GRAPHICS SETTINGS");
            _txtMasterVol = GameSettingsManager.L("Âm lượng Tổng (Master)", "Master Volume");
            _txtBgmVol = GameSettingsManager.L("Nhạc nền (BGM)", "Music (BGM)");
            _txtSfxVol = GameSettingsManager.L("Hiệu ứng (SFX)", "Sound FX (SFX)");
            _txtMuted = GameSettingsManager.L("🔇 Đang Tắt Tiếng", "🔇 Muted");
            _txtQuickMute = GameSettingsManager.L("🔊 Tắt Tiếng Nhanh", "🔊 Quick Mute");
            _txtGraphics = GameSettingsManager.L("Chất lượng Đồ họa", "Graphics");
            _txtLow = GameSettingsManager.L("Thấp", "Low");
            _txtMed = GameSettingsManager.L("Trung bình", "Medium");
            _txtHigh = GameSettingsManager.L("Cao", "High");
            _txtTargetFps = GameSettingsManager.L("Giới hạn FPS", "Target FPS");
            _txtShowFps = GameSettingsManager.L("Hiện bộ đếm FPS", "Show FPS");
            _txtOn = GameSettingsManager.L("Bật", "On");
            _txtOff = GameSettingsManager.L("Tắt", "Off");
            _txtLanguage = GameSettingsManager.L("Ngôn ngữ (Language)", "Language");
            _txtResetDefaults = GameSettingsManager.L("↺ Mặc Định", "↺ Reset Defaults");
            _txtSaveBack = GameSettingsManager.L("✓ Lưu & Đóng", "✓ Save & Close");

            _txtConfirmResetTitle = GameSettingsManager.L("⚠  XÁC NHẬN ĐẶT LẠI TIẾN ĐỘ?", "⚠  CONFIRM RESET PROGRESS?");
            _txtConfirmResetDesc = GameSettingsManager.L(
                "Toàn bộ Cấp độ, Linh lực, Trang bị, Cường hóa và Nhiệm vụ sẽ khởi tạo lại từ đầu.\n(Cài đặt Âm lượng, Đồ họa và Ngôn ngữ vẫn được giữ nguyên.)",
                "All Character Levels, Spirit Essence, Gear, Enhancements, and Quests will be reset to a fresh start.\n(Audio, Graphics, and Language settings will be preserved.)");
            _txtConfirmResetYes = GameSettingsManager.L("🔥 XÁC NHẬN ĐẶT LẠI", "🔥 CONFIRM RESET");
            _txtCancel = GameSettingsManager.L("HỦY BỎ", "CANCEL");

            _txtFallenTitle = GameSettingsManager.L("TRỌNG THƯƠNG", "FALLEN IN BATTLE");
            _txtFallenSub = GameSettingsManager.L(
                "Nguyên thần đang quy tụ về Đảo Khởi Nguyên...",
                "Spirit essence converging back to the Sanctuary...");
            _txtRespawnNow = GameSettingsManager.L("⚡ HỒI SINH NGAY [SPACE]", "⚡ RESPAWN NOW [SPACE]");

            _txtQuickAudioHeader = GameSettingsManager.L("🔊 CHỈNH ÂM LƯỢNG NHANH", "🔊 QUICK AUDIO MIXER");
            _txtQuickMenuBtn = GameSettingsManager.L("☰ Về Màn Hình Chính", "☰ Main Menu");
            _txtHudAudioPill = GameSettingsManager.L("🔊 Âm thanh", "🔊 Audio");
            _txtHudMenuPill = GameSettingsManager.L("☰ Menu", "☰ Menu");
        }

        private static void EnsureProceduralTextures()
        {
            if (_texturesBuilt && _texSolid != null && _texDeathVignette != null) return;
            _texturesBuilt = true;

            _texSolid = CreateSolidTex(Color.white);

            // Top & Bottom cinematic letterbox (giữ vùng trung tâm 3D trong trẻo)
            _texTopLetterbox = CreateAlphaGradientVertical(48, new Color(0.02f, 0.025f, 0.038f, 0.86f), new Color(0.02f, 0.025f, 0.038f, 0f));
            _texBotLetterbox = CreateAlphaGradientVertical(48, new Color(0.02f, 0.025f, 0.038f, 0f), new Color(0.02f, 0.025f, 0.038f, 0.90f));

            // Tấm nền Kim Loại Rèn tối xước dọc (Damascus Dark Iron)
            _texMetalPanel = CreateVertical3StopTex(32,
                new Color(0.125f, 0.138f, 0.175f, 0.96f),
                new Color(0.072f, 0.080f, 0.105f, 0.97f),
                new Color(0.095f, 0.105f, 0.138f, 0.97f));

            _texSubSectionBg = CreateVertical3StopTex(16,
                new Color(0.052f, 0.058f, 0.078f, 0.88f),
                new Color(0.042f, 0.048f, 0.065f, 0.90f),
                new Color(0.058f, 0.064f, 0.085f, 0.88f));

            // Nút kim loại thường & hover
            _texBtnNormal = CreateVertical3StopTex(24,
                new Color(0.16f, 0.175f, 0.22f, 0.94f),
                new Color(0.095f, 0.105f, 0.135f, 0.96f),
                new Color(0.12f, 0.13f, 0.165f, 0.96f));

            _texBtnHover = CreateVertical3StopTex(24,
                new Color(0.24f, 0.22f, 0.18f, 0.97f),
                new Color(0.15f, 0.135f, 0.11f, 0.98f),
                new Color(0.19f, 0.17f, 0.13f, 0.98f));

            // Nút chính (Play / Continue / Respawn): Đồng thau nung ấm
            _texBtnPrimary = CreateVertical3StopTex(24,
                new Color(0.46f, 0.33f, 0.14f, 0.97f),
                new Color(0.28f, 0.19f, 0.08f, 0.98f),
                new Color(0.36f, 0.25f, 0.10f, 0.98f));

            _texBtnPrimaryHover = CreateVertical3StopTex(24,
                new Color(0.62f, 0.45f, 0.19f, 0.99f),
                new Color(0.38f, 0.26f, 0.11f, 0.99f),
                new Color(0.48f, 0.34f, 0.14f, 0.99f));

            // Nút nguy hiểm (Confirm Reset): Xích thiết trầm (không đỏ chói nhựa)
            _texBtnDanger = CreateVertical3StopTex(24,
                new Color(0.44f, 0.13f, 0.12f, 0.97f),
                new Color(0.26f, 0.07f, 0.07f, 0.98f),
                new Color(0.34f, 0.09f, 0.09f, 0.98f));

            _texSliderTrack = CreateVertical3StopTex(12,
                new Color(0.035f, 0.040f, 0.055f, 1f),
                new Color(0.065f, 0.072f, 0.092f, 1f),
                new Color(0.045f, 0.050f, 0.068f, 1f));

            _texSliderFillGold = CreateHorizontalGradientTex(48,
                new Color(0.56f, 0.40f, 0.18f, 1f),
                new Color(0.88f, 0.70f, 0.34f, 1f));

            // Vignette Trọng Thương (Đỏ-Đen trầm ở rìa, trong suốt vùng giữa để thấy nhân vật gục trên mặt đất)
            _texDeathVignette = new Texture2D(96, 96, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            for (int y = 0; y < 96; y++)
            {
                float ny = (y / 95f) * 2f - 1f;
                for (int x = 0; x < 96; x++)
                {
                    float nx = (x / 95f) * 2f - 1f;
                    float dist = Mathf.Sqrt(nx * nx * 0.92f + ny * ny * 1.08f);
                    float edge = Mathf.Clamp01((dist - 0.32f) / 0.95f);
                    float a = edge * edge * 0.90f;
                    Color deepBlood = Color.Lerp(new Color(0.24f, 0.03f, 0.03f, a), new Color(0.03f, 0.01f, 0.015f, a), Mathf.Clamp01((dist - 0.65f) / 0.6f));
                    _texDeathVignette.SetPixel(x, y, deepBlood);
                }
            }
            _texDeathVignette.Apply();

            _texDeathBanner = CreateVertical3StopTex(24,
                new Color(0.14f, 0.05f, 0.06f, 0.94f),
                new Color(0.07f, 0.025f, 0.03f, 0.96f),
                new Color(0.11f, 0.04f, 0.045f, 0.95f));

            // Màn kim quang hồi sinh dịu ấm (Radial golden-ivory bloom, không trắng gắt)
            _texReviveVeil = new Texture2D(64, 64, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            for (int y = 0; y < 64; y++)
            {
                float ny = (y / 63f) * 2f - 1f;
                for (int x = 0; x < 64; x++)
                {
                    float nx = (x / 63f) * 2f - 1f;
                    float d = Mathf.Clamp01(Mathf.Sqrt(nx * nx + ny * ny) / 1.35f);
                    float glow = 1f - d * 0.55f;
                    _texReviveVeil.SetPixel(x, y, new Color(1.0f, 0.92f, 0.68f, glow));
                }
            }
            _texReviveVeil.Apply();

            // Thanh viền vàng đồng mảnh tắt dần 2 đầu
            _texGoldRule = new Texture2D(64, 1, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            for (int x = 0; x < 64; x++)
            {
                float a = Mathf.Sin((x / 63f) * Mathf.PI);
                _texGoldRule.SetPixel(x, 0, new Color(0.88f, 0.71f, 0.36f, a * a));
            }
            _texGoldRule.Apply();

            // Đinh tán hình thoi vàng đồng
            _texDiamond = BuildDiamondTex(16, new Color(0.74f, 0.56f, 0.26f, 1f), new Color(0.99f, 0.89f, 0.62f, 1f));
            // Huy hiệu lõi đỏ-vàng trên đỉnh Logo SHADERWING
            _texCrimsonEmblem = BuildDiamondTex(28, new Color(0.68f, 0.16f, 0.14f, 1f), new Color(1.0f, 0.76f, 0.36f, 1f));
        }

        private static Texture2D BuildDiamondTex(int size, Color outer, Color inner)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = (Mathf.Abs(x - half) + Mathf.Abs(y - half)) / half;
                    float a = Mathf.Clamp01((1.02f - d) * 5f);
                    float core = Mathf.Clamp01((0.52f - d) * 3.2f);
                    Color c = Color.Lerp(outer, inner, core);
                    c.a *= a;
                    t.SetPixel(x, y, c);
                }
            }
            t.Apply();
            return t;
        }

        private static Texture2D CreateSolidTex(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        private static Texture2D CreateAlphaGradientVertical(int h, Color top, Color bot)
        {
            var t = new Texture2D(1, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            for (int y = 0; y < h; y++)
            {
                float u = y / (float)(h - 1);
                t.SetPixel(0, y, Color.Lerp(bot, top, u));
            }
            t.Apply();
            return t;
        }

        private static Texture2D CreateVertical3StopTex(int h, Color top, Color mid, Color bot)
        {
            var t = new Texture2D(1, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            for (int y = 0; y < h; y++)
            {
                float u = y / (float)(h - 1);
                Color c = u >= 0.5f
                    ? Color.Lerp(mid, top, (u - 0.5f) * 2f)
                    : Color.Lerp(bot, mid, u * 2f);
                t.SetPixel(0, y, c);
            }
            t.Apply();
            return t;
        }

        private static Texture2D CreateHorizontalGradientTex(int w, Color left, Color right)
        {
            var t = new Texture2D(w, 1, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            for (int x = 0; x < w; x++)
                t.SetPixel(x, 0, Color.Lerp(left, right, x / (float)(w - 1)));
            t.Apply();
            return t;
        }

        private void EnsureStyles(float uiScale)
        {
            int scaleKey = Mathf.RoundToInt(uiScale * 100f);
            Font uniFont = GameSettingsManager.GetUnicodeUiFont();

            if (_logoMainStyle == null)
            {
                _logoMainStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    clipping = TextClipping.Overflow,
                    font = uniFont
                };
                _logoShadowStyle = new GUIStyle(_logoMainStyle);
                _logoSubStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    font = uniFont
                };
                _btnMainStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    font = uniFont
                };
                _btnSmallStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    font = uniFont
                };
                _sectionHeaderStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    font = uniFont
                };
                _rowLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    fontStyle = FontStyle.Bold,
                    font = uniFont
                };
                _rowValueStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleRight,
                    fontStyle = FontStyle.Bold,
                    font = uniFont
                };
                _bodyWrapStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Normal,
                    wordWrap = true,
                    font = uniFont
                };
                _deathTitleStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    font = uniFont
                };
                _deathSubStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Normal,
                    wordWrap = true,
                    font = uniFont
                };
                _pillBtnStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    font = uniFont
                };
                _lastStyledScaleKey = -1;
            }

            if (_lastStyledScaleKey != scaleKey)
            {
                _lastStyledScaleKey = scaleKey;
                _logoMainStyle.fontSize = Mathf.Max(26, Mathf.RoundToInt(46f * uiScale));
                _logoShadowStyle.fontSize = _logoMainStyle.fontSize;
                _logoSubStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12.5f * uiScale));
                _btnMainStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(15.5f * uiScale));
                _btnSmallStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12.5f * uiScale));
                _sectionHeaderStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(18f * uiScale));
                _rowLabelStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13.5f * uiScale));
                _rowValueStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13.5f * uiScale));
                _bodyWrapStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(14f * uiScale));
                _deathTitleStyle.fontSize = Mathf.Max(20, Mathf.RoundToInt(32f * uiScale));
                _deathSubStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(14f * uiScale));
                _pillBtnStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(11f * uiScale));
            }
        }

        // =====================================================================
        // ONGUI RENDERING (MAIN MENU 3D + QUICK AUDIO + DEATH/RESPAWN)
        // =====================================================================

        private void OnGUI()
        {
            if (!Application.isPlaying) return;
            if (ScenePortalTransition.IsTransitioning) return;

            bool drawMenu = _isMainMenuActive || _menuFadeAlpha > 0.005f;
            bool drawDeath = _deathOverlayAlpha > 0.005f || _reviveFlashAlpha > 0.005f;
            bool drawHudQuickAudio = !_isMainMenuActive && _menuFadeAlpha <= 0.01f && !_isDownedActive;

            if (!drawMenu && !drawDeath && !drawHudQuickAudio) return;

            EnsureProceduralTextures();
            EnsureLookupArrays();
            RefreshLocalizedLabelsIfNeeded();

            GUI.depth = -9000;
            float sw = Screen.width;
            float sh = Screen.height;
            float uiScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.75f, 1.35f);
            EnsureStyles(uiScale);

            if (drawMenu)
            {
                DrawLive3DMainMenu(sw, sh, uiScale, _menuFadeAlpha);
            }
            else
            {
                if (drawHudQuickAudio)
                    DrawInGameQuickAudioControls(sw, sh, uiScale);

                if (drawDeath)
                    DrawDeathAndRespawnOverlay(sw, sh, uiScale);
            }

            GUI.color = Color.white;
        }

        // ---------------------------------------------------------------------
        // 1. VẼ MAIN MENU TRÊN NỀN 3D TRỰC TIẾP
        // ---------------------------------------------------------------------

        private void DrawLive3DMainMenu(float sw, float sh, float uiScale, float alpha)
        {
            // Viền rìa trên & dưới kiểu điện ảnh để tôn cảnh Đảo Bay 3D xoay thực tế ở trung tâm
            float barH = sh * 0.22f;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(new Rect(0f, 0f, sw, barH), _texTopLetterbox);
            GUI.DrawTexture(new Rect(0f, sh - barH, sw, barH), _texBotLetterbox);

            // Khối Logo SHADERWING Kim Loại Rèn + Viền Vàng Đồng ở phần trên màn hình
            float plaqueW = Mathf.Min(sw - 40f, 560f * uiScale);
            float plaqueH = 118f * uiScale;
            Rect plaqueRect = new Rect((sw - plaqueW) * 0.5f, sh * 0.075f, plaqueW, plaqueH);

            DrawForgedMetalPlaque(
                plaqueRect,
                _texMetalPanel,
                new Color(0.85f, 0.68f, 0.34f, 0.95f),
                new Color(0.36f, 0.28f, 0.16f, 0.85f),
                alpha);

            // Huy hiệu Kim Cương Đỏ-Vàng đính đỉnh Logo
            float embS = 24f * uiScale;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(new Rect(plaqueRect.center.x - embS * 0.5f, plaqueRect.y - embS * 0.45f, embS, embS), _texCrimsonEmblem);

            // Chữ Logo SHADERWING đa lớp: bóng thép sâu + thân vàng kim rèn + viền sáng đỉnh
            Rect logoRect = new Rect(plaqueRect.x, plaqueRect.y + 12f * uiScale, plaqueRect.width, 58f * uiScale);
            GUI.color = new Color(0.02f, 0.02f, 0.03f, 0.92f * alpha);
            GUI.Label(new Rect(logoRect.x + 2.5f, logoRect.y + 3.5f, logoRect.width, logoRect.height), "S H A D E R W I N G", _logoShadowStyle);
            GUI.color = new Color(0.62f, 0.42f, 0.14f, 0.88f * alpha);
            GUI.Label(new Rect(logoRect.x, logoRect.y + 1.5f, logoRect.width, logoRect.height), "S H A D E R W I N G", _logoShadowStyle);
            GUI.color = new Color(0.99f, 0.90f, 0.64f, alpha);
            GUI.Label(logoRect, "S H A D E R W I N G", _logoMainStyle);

            // Đường chỉ đồng mảnh & khẩu hiệu Tam Hệ
            GUI.color = new Color(1f, 1f, 1f, 0.82f * alpha);
            GUI.DrawTexture(new Rect(plaqueRect.x + plaqueW * 0.12f, plaqueRect.y + 74f * uiScale, plaqueW * 0.76f, 2f), _texGoldRule);

            DrawShadowedText(
                new Rect(plaqueRect.x + 16f, plaqueRect.y + 81f * uiScale, plaqueRect.width - 32f, 26f * uiScale),
                _txtSubtitle, _logoSubStyle, new Color(0.84f, 0.78f, 0.64f, 1f), alpha);

            if (!_isMainMenuActive) return;

            // Nếu đang mở Modal Cài Đặt hoặc Xác Nhận New Game
            if (_activeSubModal == MenuSubModal.Settings)
            {
                DrawSettingsModal(sw, sh, uiScale, alpha);
                return;
            }
            if (_activeSubModal == MenuSubModal.ConfirmNewGame)
            {
                DrawConfirmNewGameModal(sw, sh, uiScale, alpha);
                return;
            }

            // Cụm 3 Nút Hành Động Chính ở phần dưới-giữa (để lộ trọn vẹn Đảo Bay 3D ở trung tâm!)
            float btnW = Mathf.Min(sw - 48f, 386f * uiScale);
            float btnH = 48f * uiScale;
            float gapY = 12f * uiScale;
            float totalMenuH = btnH * 3f + gapY * 2f;
            float startY = Mathf.Max(plaqueRect.yMax + 34f * uiScale, sh - totalMenuH - 54f * uiScale);
            float btnX = (sw - btnW) * 0.5f;

            string playLabel = _hasSavedProgressCached ? _txtBtnContinue : _txtBtnPlay;
            if (DrawForgedButton(new Rect(btnX, startY, btnW, btnH), playLabel, _btnMainStyle, true, false, alpha))
            {
                CloseMainMenuAndPlay();
            }

            if (DrawForgedButton(new Rect(btnX, startY + btnH + gapY, btnW, btnH), _txtBtnSettings, _btnMainStyle, false, false, alpha))
            {
                _activeSubModal = MenuSubModal.Settings;
                ProceduralSfxManager.PlayUiClick();
            }

            if (DrawForgedButton(new Rect(btnX, startY + (btnH + gapY) * 2f, btnW, btnH), _txtBtnNewGame, _btnMainStyle, false, false, alpha))
            {
                _activeSubModal = MenuSubModal.ConfirmNewGame;
                ProceduralSfxManager.PlayUiClick();
            }
        }

        // ---------------------------------------------------------------------
        // 2. MODAL CÀI ĐẶT ÂM THANH, ĐỒ HỌA, FPS & NGÔN NGỮ (ĐỒNG BỘ TỨC THÌ)
        // ---------------------------------------------------------------------

        private void DrawSettingsModal(float sw, float sh, float uiScale, float alpha)
        {
            // Màn mờ che nhẹ phía sau modal
            GUI.color = new Color(0.01f, 0.015f, 0.025f, 0.58f * alpha);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), _texSolid);

            float mw = Mathf.Min(sw - 32f, 620f * uiScale);
            float mh = Mathf.Min(sh - 36f, 476f * uiScale);
            Rect mr = new Rect((sw - mw) * 0.5f, (sh - mh) * 0.53f, mw, mh);

            DrawForgedMetalPlaque(
                mr, _texMetalPanel,
                new Color(0.84f, 0.67f, 0.34f, 0.96f),
                new Color(0.35f, 0.28f, 0.17f, 0.85f),
                alpha);

            float padX = 26f * uiScale;
            float curY = mr.y + 16f * uiScale;
            float innerW = mr.width - padX * 2f;

            DrawShadowedText(new Rect(mr.x + padX, curY, innerW, 28f * uiScale),
                _txtSettingsTitle, _sectionHeaderStyle, new Color(0.99f, 0.89f, 0.60f, 1f), alpha);
            curY += 32f * uiScale;

            GUI.color = new Color(1f, 1f, 1f, 0.75f * alpha);
            GUI.DrawTexture(new Rect(mr.x + innerW * 0.1f, curY, innerW * 0.8f, 2f), _texGoldRule);
            curY += 12f * uiScale;

            // --- KHỐI ÂM LƯỢNG (MASTER / BGM / SFX + MUTE) ---
            float rowH = 28f * uiScale;
            DrawVolumeSliderRow(new Rect(mr.x + padX, curY, innerW, rowH), 101, _txtMasterVol,
                GameSettingsManager.MasterVolume, VolumeChannel.Master, uiScale, alpha);
            curY += rowH + 6f * uiScale;

            DrawVolumeSliderRow(new Rect(mr.x + padX, curY, innerW, rowH), 102, _txtBgmVol,
                GameSettingsManager.BgmVolume, VolumeChannel.Bgm, uiScale, alpha);
            curY += rowH + 6f * uiScale;

            DrawVolumeSliderRow(new Rect(mr.x + padX, curY, innerW, rowH), 103, _txtSfxVol,
                GameSettingsManager.SfxVolume, VolumeChannel.Sfx, uiScale, alpha);
            curY += rowH + 8f * uiScale;

            // Nút Tắt Tiếng Nhanh (Quick Mute)
            float muteW = 190f * uiScale;
            string muteTxt = GameSettingsManager.IsMuted ? _txtMuted : _txtQuickMute;
            if (DrawForgedButton(new Rect(mr.x + mr.width - padX - muteW, curY, muteW, 28f * uiScale),
                muteTxt, _btnSmallStyle, GameSettingsManager.IsMuted, GameSettingsManager.IsMuted, alpha))
            {
                bool nowMuted = GameSettingsManager.ToggleMute();
                if (!nowMuted) ProceduralSfxManager.PlayUiClick();
            }
            curY += 36f * uiScale;

            // --- CHẤT LƯỢNG ĐỒ HỌA (LOW / MEDIUM / HIGH) ---
            DrawShadowedText(new Rect(mr.x + padX, curY, 190f * uiScale, 28f * uiScale),
                _txtGraphics, _rowLabelStyle, new Color(0.88f, 0.86f, 0.80f, 1f), alpha);

            float segX = mr.x + padX + 195f * uiScale;
            float segAreaW = innerW - 195f * uiScale;
            float segGap = 6f * uiScale;
            float segW = (segAreaW - segGap * 2f) / 3f;
            GraphicsPreset curGfx = GameSettingsManager.GraphicsLevel;

            if (DrawForgedButton(new Rect(segX, curY, segW, 28f * uiScale), _txtLow, _btnSmallStyle, curGfx == GraphicsPreset.Low, false, alpha))
            {
                GameSettingsManager.SetGraphicsPreset(GraphicsPreset.Low);
                ProceduralSfxManager.PlayUiClick();
            }
            if (DrawForgedButton(new Rect(segX + segW + segGap, curY, segW, 28f * uiScale), _txtMed, _btnSmallStyle, curGfx == GraphicsPreset.Medium, false, alpha))
            {
                GameSettingsManager.SetGraphicsPreset(GraphicsPreset.Medium);
                ProceduralSfxManager.PlayUiClick();
            }
            if (DrawForgedButton(new Rect(segX + (segW + segGap) * 2f, curY, segW, 28f * uiScale), _txtHigh, _btnSmallStyle, curGfx == GraphicsPreset.High, false, alpha))
            {
                GameSettingsManager.SetGraphicsPreset(GraphicsPreset.High);
                ProceduralSfxManager.PlayUiClick();
            }
            curY += 36f * uiScale;

            // --- FPS (30 / 60 / 90 / 120 + SHOW FPS) ---
            DrawShadowedText(new Rect(mr.x + padX, curY, 190f * uiScale, 28f * uiScale),
                _txtTargetFps, _rowLabelStyle, new Color(0.88f, 0.86f, 0.80f, 1f), alpha);

            float fpsBtnW = (segAreaW - segGap * 4f) / 5f;
            int curFps = GameSettingsManager.TargetFps;
            for (int i = 0; i < FpsOptions.Length; i++)
            {
                int fVal = FpsOptions[i];
                Rect fr = new Rect(segX + i * (fpsBtnW + segGap), curY, fpsBtnW, 28f * uiScale);
                if (DrawForgedButton(fr, FpsOptionLabels[i], _btnSmallStyle, curFps == fVal, false, alpha))
                {
                    GameSettingsManager.SetTargetFps(fVal);
                    ProceduralSfxManager.PlayUiClick();
                }
            }
            // Toggle Show FPS ở ô thứ 5
            Rect showFpsRect = new Rect(segX + 4 * (fpsBtnW + segGap), curY, fpsBtnW, 28f * uiScale);
            string showFpsLbl = GameSettingsManager.ShowFpsCounter ? _txtOn : _txtOff;
            if (DrawForgedButton(showFpsRect, showFpsLbl, _btnSmallStyle, GameSettingsManager.ShowFpsCounter, false, alpha))
            {
                GameSettingsManager.SetShowFpsCounter(!GameSettingsManager.ShowFpsCounter);
                ProceduralSfxManager.PlayUiClick();
            }
            curY += 38f * uiScale;

            // --- NGÔN NGỮ (9 NGÔN NGỮ TRONG GAMESETTINGSMANAGER) ---
            DrawShadowedText(new Rect(mr.x + padX, curY, innerW, 22f * uiScale),
                _txtLanguage, _rowLabelStyle, new Color(0.92f, 0.82f, 0.56f, 1f), alpha);
            curY += 24f * uiScale;

            var langs = GameSettingsManager.AllLanguages;
            int cols = 3;
            float lGap = 6f * uiScale;
            float lBtnW = (innerW - lGap * (cols - 1)) / cols;
            float lBtnH = 27f * uiScale;
            GameLanguage activeLang = GameSettingsManager.Language;

            for (int i = 0; i < langs.Length; i++)
            {
                int r = i / cols;
                int c = i % cols;
                GameLanguage itemLang = langs[i];
                Rect lr = new Rect(mr.x + padX + c * (lBtnW + lGap), curY + r * (lBtnH + 5f * uiScale), lBtnW, lBtnH);
                if (DrawForgedButton(lr, GameSettingsManager.GetLanguageShortNative(itemLang), _btnSmallStyle, activeLang == itemLang, false, alpha))
                {
                    GameSettingsManager.SetLanguage(itemLang);
                    ProceduralSfxManager.PlayUiClick();
                }
            }

            // --- HÀNG NÚT ĐÁY: MẶC ĐỊNH & LƯU/ĐÓNG ---
            float botBtnH = 36f * uiScale;
            float botY = mr.yMax - botBtnH - 16f * uiScale;
            float halfBtnW = (innerW - 14f * uiScale) * 0.5f;

            if (DrawForgedButton(new Rect(mr.x + padX, botY, halfBtnW, botBtnH), _txtResetDefaults, _btnSmallStyle, false, false, alpha))
            {
                GameSettingsManager.ResetToDefaults();
                ProceduralSfxManager.PlayUiClick();
            }
            if (DrawForgedButton(new Rect(mr.x + padX + halfBtnW + 14f * uiScale, botY, halfBtnW, botBtnH), _txtSaveBack, _btnMainStyle, true, false, alpha))
            {
                GameSettingsManager.FlushAudioPrefs();
                _activeSubModal = MenuSubModal.None;
                ProceduralSfxManager.PlayUiClick();
            }
        }

        // ---------------------------------------------------------------------
        // 3. MODAL XÁC NHẬN AN TOÀN TRƯỚC KHI ĐẶT LẠI TIẾN ĐỘ (NEW GAME)
        // ---------------------------------------------------------------------

        private void DrawConfirmNewGameModal(float sw, float sh, float uiScale, float alpha)
        {
            GUI.color = new Color(0.01f, 0.01f, 0.02f, 0.66f * alpha);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), _texSolid);

            float mw = Mathf.Min(sw - 40f, 500f * uiScale);
            float mh = 228f * uiScale;
            Rect mr = new Rect((sw - mw) * 0.5f, (sh - mh) * 0.5f, mw, mh);

            DrawForgedMetalPlaque(
                mr, _texMetalPanel,
                new Color(0.86f, 0.42f, 0.28f, 0.96f),
                new Color(0.38f, 0.18f, 0.14f, 0.85f),
                alpha);

            DrawShadowedText(
                new Rect(mr.x + 20f, mr.y + 20f * uiScale, mr.width - 40f, 30f * uiScale),
                _txtConfirmResetTitle, _sectionHeaderStyle, new Color(1.0f, 0.78f, 0.48f, 1f), alpha);

            GUI.color = new Color(1f, 1f, 1f, 0.75f * alpha);
            GUI.DrawTexture(new Rect(mr.x + mw * 0.12f, mr.y + 56f * uiScale, mw * 0.76f, 2f), _texGoldRule);

            DrawShadowedText(
                new Rect(mr.x + 26f, mr.y + 66f * uiScale, mr.width - 52f, 84f * uiScale),
                _txtConfirmResetDesc, _bodyWrapStyle, new Color(0.86f, 0.88f, 0.93f, 1f), alpha);

            float btnH = 40f * uiScale;
            float btnY = mr.yMax - btnH - 20f * uiScale;
            float btnW = (mr.width - 56f * uiScale) * 0.5f;

            if (DrawForgedButton(new Rect(mr.x + 22f * uiScale, btnY, btnW, btnH), _txtCancel, _btnMainStyle, false, false, alpha))
            {
                _activeSubModal = MenuSubModal.None;
                ProceduralSfxManager.PlayUiClick();
            }
            if (DrawForgedButton(new Rect(mr.xMax - 22f * uiScale - btnW, btnY, btnW, btnH), _txtConfirmResetYes, _btnMainStyle, false, true, alpha))
            {
                ExecuteConfirmedNewGameReset();
            }
        }

        // ---------------------------------------------------------------------
        // 4. BẢNG CHỈNH ÂM LƯỢNG NHANH TRONG TRẬN (QUICK AUDIO MIXER)
        // ---------------------------------------------------------------------

        private void DrawInGameQuickAudioControls(float sw, float sh, float uiScale)
        {
            if (MultiClassPlayerController.IsAnyFullscreenOverlayOpen) return;

            float hudScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.72f, 1.30f);

            // Căn thẳng hàng bên dưới thanh EXP (x = 96 * hudScale, y = 102 * hudScale), không đè lên nút Túi Đồ bên trái hay bảng Quest Tracker phía dưới
            float x = 96f * hudScale;
            float y = 102f * hudScale;
            float audioBtnW = 90f * hudScale;
            float menuBtnW = 72f * hudScale;
            float pillH = 23f * hudScale;

            if (DrawForgedButton(new Rect(x, y, audioBtnW, pillH), _txtHudAudioPill, _pillBtnStyle, _isQuickAudioOpen, false, 0.94f))
            {
                ToggleQuickAudioPanel();
            }

            if (DrawForgedButton(new Rect(x + audioBtnW + 6f * hudScale, y, menuBtnW, pillH), _txtHudMenuPill, _pillBtnStyle, false, false, 0.94f))
            {
                ProceduralSfxManager.PlayUiClick();
                OpenMainMenu();
                return;
            }

            if (!_isQuickAudioOpen) return;

            float pw = 316f * uiScale;
            float ph = 186f * uiScale;
            Rect pr = new Rect(x, y + pillH + 6f * hudScale, pw, ph);

            DrawForgedMetalPlaque(
                pr, _texMetalPanel,
                new Color(0.82f, 0.66f, 0.34f, 0.96f),
                new Color(0.34f, 0.27f, 0.16f, 0.85f),
                0.98f);

            float pad = 14f * uiScale;
            float cy = pr.y + 10f * uiScale;
            float iw = pr.width - pad * 2f;

            DrawShadowedText(new Rect(pr.x + pad, cy, iw - 28f * uiScale, 22f * uiScale),
                _txtQuickAudioHeader, _rowLabelStyle, new Color(0.98f, 0.88f, 0.58f, 1f), 1f);

            if (DrawForgedButton(new Rect(pr.xMax - pad - 24f * uiScale, cy, 24f * uiScale, 22f * uiScale), "✕", _btnSmallStyle, false, false, 1f))
            {
                _isQuickAudioOpen = false;
                GameSettingsManager.FlushAudioPrefs();
                ProceduralSfxManager.PlayUiClick();
            }
            cy += 28f * uiScale;

            float sRowH = 24f * uiScale;
            DrawVolumeSliderRowCompact(new Rect(pr.x + pad, cy, iw, sRowH), 201, "Master",
                GameSettingsManager.MasterVolume, VolumeChannel.Master, uiScale);
            cy += sRowH + 6f * uiScale;

            DrawVolumeSliderRowCompact(new Rect(pr.x + pad, cy, iw, sRowH), 202, "BGM",
                GameSettingsManager.BgmVolume, VolumeChannel.Bgm, uiScale);
            cy += sRowH + 6f * uiScale;

            DrawVolumeSliderRowCompact(new Rect(pr.x + pad, cy, iw, sRowH), 203, "SFX",
                GameSettingsManager.SfxVolume, VolumeChannel.Sfx, uiScale);
            cy += sRowH + 10f * uiScale;

            float bW = (iw - 8f * uiScale) * 0.5f;
            string muteStr = GameSettingsManager.IsMuted ? _txtMuted : _txtQuickMute;
            if (DrawForgedButton(new Rect(pr.x + pad, cy, bW, 28f * uiScale), muteStr, _btnSmallStyle, GameSettingsManager.IsMuted, GameSettingsManager.IsMuted, 1f))
            {
                bool nowMuted = GameSettingsManager.ToggleMute();
                if (!nowMuted) ProceduralSfxManager.PlayUiClick();
            }

            if (DrawForgedButton(new Rect(pr.x + pad + bW + 8f * uiScale, cy, bW, 28f * uiScale), _txtQuickMenuBtn, _btnSmallStyle, false, false, 1f))
            {
                _isQuickAudioOpen = false;
                GameSettingsManager.FlushAudioPrefs();
                ProceduralSfxManager.PlayUiClick();
                OpenMainMenu();
            }
        }

        // ---------------------------------------------------------------------
        // 5. MÀN HÌNH TỬ VONG / HỒI SINH (DEATH & RESPAWN OVERLAY)
        // ---------------------------------------------------------------------

        private void DrawDeathAndRespawnOverlay(float sw, float sh, float uiScale)
        {
            // Hiệu ứng sáng bừng kim quang dịu ấm khi vừa hồi sinh
            if (_reviveFlashAlpha > 0.005f)
            {
                GUI.color = new Color(1f, 0.94f, 0.72f, _reviveFlashAlpha);
                GUI.DrawTexture(new Rect(0f, 0f, sw, sh), _texReviveVeil);
            }

            if (_deathOverlayAlpha <= 0.005f) return;

            // Nhịp thở tim trầm ở rìa vignette đỏ-đen (không chói nhựa, không che khuất tâm màn hình)
            float pulse = 0.88f + 0.12f * Mathf.Sin(Time.unscaledTime * 3.8f);
            GUI.color = new Color(1f, 1f, 1f, _deathOverlayAlpha * pulse);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), _texDeathVignette);

            // Bảng thông báo Trọng Thương bằng sắt đen viền đồng huyết
            float cardW = Mathf.Min(sw - 40f, 520f * uiScale);
            float cardH = 182f * uiScale;
            Rect cardRect = new Rect((sw - cardW) * 0.5f, sh * 0.64f - cardH * 0.5f, cardW, cardH);

            DrawForgedMetalPlaque(
                cardRect, _texDeathBanner,
                new Color(0.76f, 0.24f, 0.20f, 0.92f),
                new Color(0.36f, 0.12f, 0.10f, 0.82f),
                _deathOverlayAlpha);

            // Chữ TRỌNG THƯƠNG / FALLEN IN BATTLE sắc nét có chiều sâu
            DrawShadowedText(
                new Rect(cardRect.x + 20f, cardRect.y + 14f * uiScale, cardRect.width - 40f, 42f * uiScale),
                _txtFallenTitle, _deathTitleStyle, new Color(0.96f, 0.34f, 0.28f, 1f), _deathOverlayAlpha);

            GUI.color = new Color(0.92f, 0.36f, 0.26f, 0.65f * _deathOverlayAlpha);
            GUI.DrawTexture(new Rect(cardRect.x + cardW * 0.15f, cardRect.y + 58f * uiScale, cardW * 0.70f, 2f), _texGoldRule);

            DrawShadowedText(
                new Rect(cardRect.x + 24f, cardRect.y + 64f * uiScale, cardRect.width - 48f, 26f * uiScale),
                _txtFallenSub, _deathSubStyle, new Color(0.84f, 0.80f, 0.78f, 0.95f), _deathOverlayAlpha);

            // Thanh đếm ngược thời gian tự hồi sinh (Zero-GC qua bảng _tenthsSecLabels)
            float barW = cardRect.width - 68f * uiScale;
            float barH = 14f * uiScale;
            Rect barRect = new Rect(cardRect.x + 34f * uiScale, cardRect.y + 96f * uiScale, barW, barH);

            GUI.color = new Color(0.45f, 0.20f, 0.18f, 0.85f * _deathOverlayAlpha);
            GUI.DrawTexture(new Rect(barRect.x - 1f, barRect.y - 1f, barRect.width + 2f, barRect.height + 2f), _texSolid);
            GUI.color = new Color(1f, 1f, 1f, _deathOverlayAlpha);
            GUI.DrawTexture(barRect, _texSliderTrack);

            float ratio = _downedDuration > 0.01f ? Mathf.Clamp01(1f - (_downedRemaining / _downedDuration)) : 1f;
            float fillW = (barRect.width - 4f) * ratio;
            if (fillW > 1f)
            {
                GUI.color = new Color(0.92f, 0.56f, 0.24f, _deathOverlayAlpha);
                GUI.DrawTexture(new Rect(barRect.x + 2f, barRect.y + 2f, fillW, barRect.height - 4f), _texSliderFillGold);
            }

            int tenthsIdx = Mathf.Clamp(Mathf.CeilToInt(_downedRemaining * 10f), 0, _tenthsSecLabels.Length - 1);
            DrawShadowedText(
                new Rect(barRect.xMax - 60f * uiScale, barRect.y - 18f * uiScale, 60f * uiScale, 18f * uiScale),
                _tenthsSecLabels[tenthsIdx], _rowValueStyle, new Color(0.98f, 0.84f, 0.56f, 1f), _deathOverlayAlpha);

            // Nút HỒI SINH NGAY / RESPAWN NOW
            float respBtnW = Mathf.Min(cardRect.width - 68f * uiScale, 280f * uiScale);
            float respBtnH = 38f * uiScale;
            Rect respBtnRect = new Rect(cardRect.center.x - respBtnW * 0.5f, cardRect.y + 124f * uiScale, respBtnW, respBtnH);

            if (_isDownedActive && DrawForgedButton(respBtnRect, _txtRespawnNow, _btnMainStyle, true, false, _deathOverlayAlpha))
            {
                TriggerImmediateRespawnNow();
            }
        }

        // =====================================================================
        // PRIMITIVES VẼ KHUNG KIM LOẠI RÈN, NÚT BẤM & THANH TRƯỢT ZERO-GC
        // =====================================================================

        private static void DrawForgedMetalPlaque(Rect r, Texture2D bgTex, Color outerBorder, Color innerBorder, float alpha)
        {
            // Đổ bóng khối phía dưới
            GUI.color = new Color(0f, 0f, 0f, 0.56f * alpha);
            GUI.DrawTexture(new Rect(r.x + 4f, r.y + 6f, r.width, r.height), _texSolid);

            // Thân tấm thép tối
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(r, bgTex);

            // Viền đồng ngoài (2px)
            GUI.color = new Color(outerBorder.r, outerBorder.g, outerBorder.b, outerBorder.a * alpha);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 2f), _texSolid);
            GUI.DrawTexture(new Rect(r.x, r.yMax - 2f, r.width, 2f), _texSolid);
            GUI.DrawTexture(new Rect(r.x, r.y, 2f, r.height), _texSolid);
            GUI.DrawTexture(new Rect(r.xMax - 2f, r.y, 2f, r.height), _texSolid);

            // Viền rãnh trong (cách 5px)
            Rect ir = new Rect(r.x + 5f, r.y + 5f, r.width - 10f, r.height - 10f);
            GUI.color = new Color(innerBorder.r, innerBorder.g, innerBorder.b, innerBorder.a * alpha);
            GUI.DrawTexture(new Rect(ir.x, ir.y, ir.width, 1f), _texSolid);
            GUI.DrawTexture(new Rect(ir.x, ir.yMax - 1f, ir.width, 1f), _texSolid);
            GUI.DrawTexture(new Rect(ir.x, ir.y, 1f, ir.height), _texSolid);
            GUI.DrawTexture(new Rect(ir.xMax - 1f, ir.y, 1f, ir.height), _texSolid);

            // 4 đinh tán góc
            float ds = 11f;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(new Rect(r.x + 3.5f, r.y + 3.5f, ds, ds), _texDiamond);
            GUI.DrawTexture(new Rect(r.xMax - 3.5f - ds, r.y + 3.5f, ds, ds), _texDiamond);
            GUI.DrawTexture(new Rect(r.x + 3.5f, r.yMax - 3.5f - ds, ds, ds), _texDiamond);
            GUI.DrawTexture(new Rect(r.xMax - 3.5f - ds, r.yMax - 3.5f - ds, ds, ds), _texDiamond);
        }

        private static bool DrawForgedButton(Rect r, string label, GUIStyle style, bool isPrimaryOrSelected, bool isDanger, float alpha)
        {
            Event ev = Event.current;
            bool hover = r.Contains(ev.mousePosition);

            // Bóng nút
            GUI.color = new Color(0f, 0f, 0f, 0.42f * alpha);
            GUI.DrawTexture(new Rect(r.x + 2f, r.y + 3f, r.width, r.height), _texSolid);

            Texture2D fill = isDanger
                ? _texBtnDanger
                : isPrimaryOrSelected
                    ? (hover ? _texBtnPrimaryHover : _texBtnPrimary)
                    : (hover ? _texBtnHover : _texBtnNormal);

            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(r, fill);

            Color border = isDanger
                ? (hover ? new Color(1.0f, 0.48f, 0.38f, 0.98f) : new Color(0.82f, 0.28f, 0.24f, 0.90f))
                : isPrimaryOrSelected
                    ? (hover ? new Color(1.0f, 0.88f, 0.52f, 1f) : new Color(0.92f, 0.74f, 0.36f, 0.95f))
                    : (hover ? new Color(0.86f, 0.70f, 0.38f, 0.92f) : new Color(0.46f, 0.40f, 0.30f, 0.82f));

            GUI.color = new Color(border.r, border.g, border.b, border.a * alpha);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 1.5f), _texSolid);
            GUI.DrawTexture(new Rect(r.x, r.yMax - 1.5f, r.width, 1.5f), _texSolid);
            GUI.DrawTexture(new Rect(r.x, r.y, 2f, r.height), _texSolid);
            GUI.DrawTexture(new Rect(r.xMax - 2f, r.y, 2f, r.height), _texSolid);

            // Vạch ánh kim mảnh sát mép trên
            if (hover || isPrimaryOrSelected)
            {
                GUI.color = new Color(1f, 0.95f, 0.78f, (hover ? 0.28f : 0.16f) * alpha);
                GUI.DrawTexture(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, 2f), _texSolid);
            }

            Color txtCol = isDanger
                ? new Color(1.0f, 0.88f, 0.84f, 1f)
                : isPrimaryOrSelected
                    ? new Color(1.0f, 0.95f, 0.76f, 1f)
                    : (hover ? new Color(1.0f, 0.92f, 0.70f, 1f) : new Color(0.88f, 0.89f, 0.93f, 1f));

            DrawShadowedText(r, label, style, txtCol, alpha);

            if (ev.type == EventType.MouseDown && ev.button == 0 && hover)
            {
                ev.Use();
                return true;
            }
            return false;
        }

        private static void ApplyVolumeChannelRealtime(VolumeChannel channel, float val)
        {
            switch (channel)
            {
                case VolumeChannel.Master:
                    GameSettingsManager.SetMasterVolumeRealtime(val, false);
                    break;
                case VolumeChannel.Bgm:
                    GameSettingsManager.SetBgmVolumeRealtime(val, false);
                    break;
                case VolumeChannel.Sfx:
                    GameSettingsManager.SetSfxVolumeRealtime(val, false);
                    break;
            }
        }

        private void DrawVolumeSliderRow(Rect r, int sliderId, string label, float currentVal, VolumeChannel channel, float uiScale, float alpha)
        {
            float labelW = 190f * uiScale;
            float pctW = 52f * uiScale;
            DrawShadowedText(new Rect(r.x, r.y, labelW, r.height), label, _rowLabelStyle, new Color(0.88f, 0.86f, 0.80f, 1f), alpha);

            Rect sliderRect = new Rect(r.x + labelW + 6f * uiScale, r.y + (r.height - 14f * uiScale) * 0.5f, r.width - labelW - pctW - 12f * uiScale, 14f * uiScale);
            float nextVal = DrawForgedHorizontalSlider(sliderRect, sliderId, currentVal, uiScale, alpha);
            if (Mathf.Abs(nextVal - currentVal) > 0.0005f)
                ApplyVolumeChannelRealtime(channel, nextVal);

            int pct = Mathf.Clamp(Mathf.RoundToInt(nextVal * 100f), 0, 100);
            DrawShadowedText(new Rect(r.xMax - pctW, r.y, pctW, r.height), _pctLabels[pct], _rowValueStyle, new Color(0.96f, 0.84f, 0.54f, 1f), alpha);
        }

        private void DrawVolumeSliderRowCompact(Rect r, int sliderId, string label, float currentVal, VolumeChannel channel, float uiScale)
        {
            float labelW = 58f * uiScale;
            float pctW = 44f * uiScale;
            DrawShadowedText(new Rect(r.x, r.y, labelW, r.height), label, _rowLabelStyle, new Color(0.88f, 0.86f, 0.80f, 1f), 1f);

            Rect sliderRect = new Rect(r.x + labelW + 4f * uiScale, r.y + (r.height - 12f * uiScale) * 0.5f, r.width - labelW - pctW - 8f * uiScale, 12f * uiScale);
            float nextVal = DrawForgedHorizontalSlider(sliderRect, sliderId, currentVal, uiScale, 1f);
            if (Mathf.Abs(nextVal - currentVal) > 0.0005f)
                ApplyVolumeChannelRealtime(channel, nextVal);

            int pct = Mathf.Clamp(Mathf.RoundToInt(nextVal * 100f), 0, 100);
            DrawShadowedText(new Rect(r.xMax - pctW, r.y, pctW, r.height), _pctLabels[pct], _rowValueStyle, new Color(0.96f, 0.84f, 0.54f, 1f), 1f);
        }

        private float DrawForgedHorizontalSlider(Rect trackRect, int sliderId, float val, float uiScale, float alpha)
        {
            Event ev = Event.current;
            Rect hitRect = new Rect(trackRect.x - 6f, trackRect.y - 6f, trackRect.width + 12f, trackRect.height + 12f);

            if (ev.type == EventType.MouseDown && ev.button == 0 && hitRect.Contains(ev.mousePosition))
            {
                _activeSliderDragId = sliderId;
                val = Mathf.Clamp01((ev.mousePosition.x - trackRect.x) / Mathf.Max(1f, trackRect.width));
                ev.Use();
            }
            else if (ev.type == EventType.MouseDrag && _activeSliderDragId == sliderId)
            {
                val = Mathf.Clamp01((ev.mousePosition.x - trackRect.x) / Mathf.Max(1f, trackRect.width));
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && _activeSliderDragId == sliderId)
            {
                _activeSliderDragId = -1;
                GameSettingsManager.FlushAudioPrefs();
                if (sliderId == 103 || sliderId == 203)
                    ProceduralSfxManager.PlayUiClick();
                ev.Use();
            }

            // Viền rãnh thanh trượt
            GUI.color = new Color(0.42f, 0.36f, 0.25f, 0.88f * alpha);
            GUI.DrawTexture(new Rect(trackRect.x - 1f, trackRect.y - 1f, trackRect.width + 2f, trackRect.height + 2f), _texSolid);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(trackRect, _texSliderTrack);

            float fillW = Mathf.Clamp01(val) * (trackRect.width - 2f);
            if (fillW > 1f)
            {
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.DrawTexture(new Rect(trackRect.x + 1f, trackRect.y + 1f, fillW, trackRect.height - 2f), _texSliderFillGold);
            }

            // Con trượt hình thoi vàng đồng
            float thumbSize = Mathf.Max(14f, 18f * uiScale);
            float thumbX = trackRect.x + Mathf.Clamp01(val) * trackRect.width - thumbSize * 0.5f;
            float thumbY = trackRect.center.y - thumbSize * 0.5f;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(new Rect(thumbX, thumbY, thumbSize, thumbSize), _texDiamond);

            return val;
        }

        private static void DrawShadowedText(Rect r, string text, GUIStyle style, Color col, float alpha)
        {
            if (string.IsNullOrEmpty(text)) return;
            GUI.color = new Color(0f, 0f, 0f, 0.84f * alpha);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, style);
            GUI.color = new Color(col.r, col.g, col.b, col.a * alpha);
            GUI.Label(r, text, style);
        }
    }
}
