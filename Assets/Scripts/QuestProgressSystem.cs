using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Shaderwing.Procedural;

namespace Shaderwing
{
    public enum QuestObjectiveType
    {
        KillEnemy = 0,
        SwitchHeroClass = 1,
        CollectLoot = 2,
        EnterVolcanicMap2 = 3,
        KillAnyInMap2 = 4,
        KillAnyBossInMap2 = 5
    }

    [Serializable]
    public class QuestSaveData
    {
        public int version = 1;
        public int activeQuestIndex = 0;
        public int currentCount = 0;
        public int triedClassMask = 0;
        public bool allCompleted = false;
        public List<string> completedQuestIds = new List<string>();
        public int totalEnemiesKilled = 0;
        public int totalBossesKilled = 0;
        public int totalLootCollected = 0;
    }

    /// <summary>
    /// Hệ thống Nhiệm Vụ theo chuỗi (Quest Chain) & Lưu Tiến Độ (PlayerPrefs JSON).
    /// - Zero-GC trong Update / OnGUI: cache toàn bộ Texture2D, GUIStyle, GUIContent và chuỗi hiển thị.
    /// - Nhấn N (New Input System — tách riêng khỏi phím J Đánh Thường) hoặc click nút [N] để thu gọn / mở rộng bảng Quest Tracker.
    /// - Hỗ trợ song ngữ qua GameSettingsManager.L(vi, en).
    /// </summary>
    public class QuestProgressSystem : MonoBehaviour
    {
        private struct QuestDefinition
        {
            public string id;
            public string titleVi;
            public string titleEn;
            public string descVi;
            public string descEn;
            public QuestObjectiveType objectiveType;
            public EnemyType targetEnemy;
            public bool requireBoss;
            public string targetItemId;
            public int requiredCount;
        }

        private const string SaveKey = "Shaderwing_QuestProgress_v1";
        private const float ToastDuration = 3.6f;

        private static QuestProgressSystem _instance;
        private static bool _isQuitting;

        // Cached textures (zero-GC)
        private static Texture2D _texPanelBg;
        private static Texture2D _texHeaderBg;
        private static Texture2D _texShadow;
        private static Texture2D _texGoldBorder;
        private static Texture2D _texGoldHighlight;
        private static Texture2D _texAccentCrimson;
        private static Texture2D _texBarTrack;
        private static Texture2D _texBarFillGold;
        private static Texture2D _texBarFillDone;
        private static Texture2D _texBarSheen;
        private static Texture2D _texToastBg;
        private static Texture2D _texBtnBg;
        private static bool _texturesBuilt;

        // Cached GUIStyles (zero-GC)
        private static GUIStyle _styleStepTag;
        private static GUIStyle _styleTitle;
        private static GUIStyle _styleTitleShadow;
        private static GUIStyle _styleDesc;
        private static GUIStyle _styleCounter;
        private static GUIStyle _styleToggleBtn;
        private static GUIStyle _styleToastHeader;
        private static GUIStyle _styleToastTitle;
        private static GUIStyle _styleToastSub;
        private static bool _stylesBuilt;
        private static int _lastStyledScaleKey = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
            _isQuitting = false;
            _texturesBuilt = false;
            _stylesBuilt = false;
            _lastStyledScaleKey = -1;

            _texPanelBg = null;
            _texHeaderBg = null;
            _texShadow = null;
            _texGoldBorder = null;
            _texGoldHighlight = null;
            _texAccentCrimson = null;
            _texBarTrack = null;
            _texBarFillGold = null;
            _texBarFillDone = null;
            _texBarSheen = null;
            _texToastBg = null;
            _texBtnBg = null;

            _styleStepTag = null;
            _styleTitle = null;
            _styleTitleShadow = null;
            _styleDesc = null;
            _styleCounter = null;
            _styleToggleBtn = null;
            _styleToastHeader = null;
            _styleToastTitle = null;
            _styleToastSub = null;
        }

        private static readonly QuestDefinition[] Quests = new QuestDefinition[]
        {
            new QuestDefinition
            {
                id = "q_tri_class",
                titleVi = "Thức Tỉnh Tam Hệ",
                titleEn = "Tri-Class Awakening",
                descVi = "Nhấn [R] để thử nghiệm cả 3 hệ (Tu La, Kiếm Thánh, Long Tộc)",
                descEn = "Press [R] to experience all 3 classes (Asura, Blade, Dragon)",
                objectiveType = QuestObjectiveType.SwitchHeroClass,
                requiredCount = 3
            },
            new QuestDefinition
            {
                id = "q_skeletons",
                titleVi = "Thanh Trừng Cốt Binh",
                titleEn = "Purge the Armored Dead",
                descVi = "Tiêu diệt Bộ Xương Giáp Sắt tại vùng đất hoang",
                descEn = "Defeat Armored Skeletons across the frontier",
                objectiveType = QuestObjectiveType.KillEnemy,
                targetEnemy = EnemyType.ArmoredSkeleton,
                requireBoss = false,
                requiredCount = 8
            },
            new QuestDefinition
            {
                id = "q_demons",
                titleVi = "Thợ Săn Lôi Quỷ",
                titleEn = "Thunder Demon Hunter",
                descVi = "Hạ gục Quỷ Một Sừng phóng sét",
                descEn = "Eliminate One-Horn Thunder Demons",
                objectiveType = QuestObjectiveType.KillEnemy,
                targetEnemy = EnemyType.OneHornDemon,
                requireBoss = false,
                requiredCount = 6
            },
            new QuestDefinition
            {
                id = "q_flowers",
                titleVi = "Dập Tắt Hỏa Hoa",
                titleEn = "Extinguish the Inferno",
                descVi = "Tiêu diệt Hoa Phun Lửa trong khu rừng rực cháy",
                descEn = "Destroy Flower Flamethrowers in the wilds",
                objectiveType = QuestObjectiveType.KillEnemy,
                targetEnemy = EnemyType.FlowerFlamethrower,
                requireBoss = false,
                requiredCount = 6
            },
            new QuestDefinition
            {
                id = "q_first_loot",
                titleVi = "Chiến Lợi Phẩm",
                titleEn = "Spoils of Battle",
                descVi = "Thu thập Xu Vàng, Kim Cương Đỏ hoặc Trang Bị Đỏ rơi ra",
                descEn = "Collect dropped Gold Coins, Red Diamonds, or Red Gear",
                objectiveType = QuestObjectiveType.CollectLoot,
                targetItemId = "",
                requiredCount = 5
            },
            new QuestDefinition
            {
                id = "q_boss_skeleton",
                titleVi = "Cốt Vương Thiết Giáp",
                titleEn = "Fall of the Skeleton Lord",
                descVi = "Đánh bại Boss SkeletonLordBoss tại Bãi Đất Đỏ",
                descEn = "Defeat Boss SkeletonLordBoss at the Red Wasteland",
                objectiveType = QuestObjectiveType.KillEnemy,
                targetEnemy = EnemyType.SkeletonLordBoss,
                requireBoss = true,
                requiredCount = 1
            },
            new QuestDefinition
            {
                id = "q_boss_flora",
                titleVi = "Hỏa Hoa Nữ Hoàng",
                titleEn = "Wilt the Inferno Flora",
                descVi = "Đánh bại Boss InfernoFloraBoss tại Rừng Xanh Phía Tây",
                descEn = "Defeat Boss InfernoFloraBoss in the Western Forest",
                objectiveType = QuestObjectiveType.KillEnemy,
                targetEnemy = EnemyType.InfernoFloraBoss,
                requireBoss = true,
                requiredCount = 1
            },
            new QuestDefinition
            {
                id = "q_boss_demon",
                titleVi = "Lôi Đế Độc Giác",
                titleEn = "Silence the Thunder Demon",
                descVi = "Đánh bại Boss ThunderDemonBoss tại Cao Nguyên Đông Bắc",
                descEn = "Defeat Boss ThunderDemonBoss on the Northeast Highland",
                objectiveType = QuestObjectiveType.KillEnemy,
                targetEnemy = EnemyType.ThunderDemonBoss,
                requireBoss = true,
                requiredCount = 1
            },
            new QuestDefinition
            {
                id = "q_red_diamond",
                titleVi = "Tinh Thể Đột Phá",
                titleEn = "Crimson Breakthrough",
                descVi = "Thu thập Kim Cương Đỏ từ Boss hoặc rương chiến lợi phẩm",
                descEn = "Collect Red Diamonds from Bosses or loot drops",
                objectiveType = QuestObjectiveType.CollectLoot,
                targetItemId = "RedDiamond",
                requiredCount = 2
            },
            new QuestDefinition
            {
                id = "q_boss_dragon",
                titleVi = "Xích Diễm Long Vương",
                titleEn = "Slayer of the Ancient Dragon",
                descVi = "Chinh phục World Boss AncientDragonBoss tại Đấu Trường",
                descEn = "Conquer World Boss AncientDragonBoss in the Arena",
                objectiveType = QuestObjectiveType.KillEnemy,
                targetEnemy = EnemyType.AncientDragonBoss,
                requireBoss = true,
                requiredCount = 1
            },
            new QuestDefinition
            {
                id = "q_enter_map2",
                titleVi = "Bước Vào Vực Núi Lửa",
                titleEn = "Into the Volcanic Abyss",
                descVi = "Bước qua Cổng Dịch Chuyển Đông Bắc để tiến vào Map 2",
                descEn = "Enter the Northeast Portal to travel to Map 2 Volcanic Abyss",
                objectiveType = QuestObjectiveType.EnterVolcanicMap2,
                requiredCount = 1
            },
            new QuestDefinition
            {
                id = "q_map2_vanguard",
                titleVi = "Chinh Phạt Luyện Ngục",
                titleEn = "Purge the Volcanic Vanguard",
                descVi = "Tiêu diệt quái vật tinh anh tại Vực Núi Lửa (Map 2)",
                descEn = "Defeat elite monsters across the Volcanic Abyss (Map 2)",
                objectiveType = QuestObjectiveType.KillAnyInMap2,
                requiredCount = 10
            },
            new QuestDefinition
            {
                id = "q_map2_boss",
                titleVi = "Bá Chủ Vực Thẳm",
                titleEn = "Overlord of the Abyss",
                descVi = "Hạ gục Thủ Lĩnh trấn giữ Vực Núi Lửa (Map 2)",
                descEn = "Slay the Boss ruling the Volcanic Abyss (Map 2)",
                objectiveType = QuestObjectiveType.KillAnyBossInMap2,
                requireBoss = true,
                requiredCount = 1
            }
        };

        private QuestSaveData _saveData = new QuestSaveData();
        private bool _isCollapsed;
        private bool _isDirty = true;
        private GameLanguage _lastLang = (GameLanguage)(-1);

        // Smooth UI animation state
        private float _displayProgress;
        private float _targetProgress;
        private float _toastTimer;
        private string _toastTitle = "";
        private string _toastSubtitle = "";

        // Cached display strings (rebuilt only when _isDirty or language changes)
        private string _cachedHeaderLabel = "";
        private string _cachedStepLabel = "";
        private string _cachedTitle = "";
        private string _cachedDesc = "";
        private string _cachedCounter = "";
        private string _cachedToggleText = "N";
        private string _cachedCollapsedText = "";
        private Rect _lastToggleBtnRect;
        private int _lastDrawnFrame = -1;

        public static bool IsPointOverQuestUi(Vector2 guiPos)
        {
            if (_instance == null || Time.frameCount - _instance._lastDrawnFrame > 1)
                return false;
            return _instance._lastToggleBtnRect.width > 1f && _instance._lastToggleBtnRect.Contains(guiPos);
        }

        // Cached GUIContent wrappers to avoid per-frame allocations
        private readonly GUIContent _toggleContent = new GUIContent();

        public static QuestProgressSystem Instance => _instance;

        public bool IsCollapsed
        {
            get => _isCollapsed;
            set
            {
                if (_isCollapsed == value) return;
                _isCollapsed = value;
                _isDirty = true;
            }
        }

        public int ActiveQuestIndex => _saveData != null ? _saveData.activeQuestIndex : 0;
        public int TotalQuests => Quests.Length;
        public bool AllQuestsCompleted => _saveData != null && _saveData.allCompleted;

        /// <summary>
        /// Đảm bảo QuestProgressSystem tồn tại trong scene (tự tạo nếu chưa có).
        /// </summary>
        public static QuestProgressSystem EnsureInstance()
        {
            if (_isQuitting) return null;
            if (_instance != null) return _instance;

            _instance = FindAnyObjectByType<QuestProgressSystem>();
            if (_instance == null)
            {
                GameObject go = new GameObject("QuestProgressSystem");
                _instance = go.AddComponent<QuestProgressSystem>();
            }
            return _instance;
        }

        /// <summary>
        /// Hook gọi khi tiêu diệt quái thường hoặc Boss.
        /// </summary>
        public static void NotifyEnemyKilled(EnemyType enemyType, bool isBoss)
        {
            QuestProgressSystem sys = EnsureInstance();
            if (sys == null) return;
            sys.HandleEnemyKilled(enemyType, isBoss);
        }

        /// <summary>
        /// Hook gọi khi người chơi đổi hệ nhân vật (TuLa / KiemThanh / LongToc).
        /// </summary>
        public static void NotifyClassSwitched(HeroClass heroClass)
        {
            QuestProgressSystem sys = EnsureInstance();
            if (sys == null) return;
            sys.HandleClassSwitched(heroClass);
        }

        /// <summary>
        /// Hook gọi khi người chơi nhặt chiến lợi phẩm (Xu, Kim Cương Đỏ, Trang Bị Đỏ...).
        /// </summary>
        public static void NotifyLootCollected(string itemId, int amount = 1)
        {
            QuestProgressSystem sys = EnsureInstance();
            if (sys == null) return;
            sys.HandleLootCollected(itemId, amount);
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);
            LoadProgress();
        }

        private void OnApplicationQuit()
        {
            _isQuitting = true;
            SaveProgress();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                SaveProgress();
                _instance = null;
            }
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null
                && kb.nKey.wasPressedThisFrame
                && !MultiClassPlayerController.IsAnyFullscreenOverlayOpen
                && GUIUtility.keyboardControl == 0)
            {
                _isCollapsed = !_isCollapsed;
                _isDirty = true;
            }

            if (_toastTimer > 0f)
            {
                _toastTimer = Mathf.Max(0f, _toastTimer - Time.unscaledDeltaTime);
            }

            if (!_saveData.allCompleted && ProceduralSkyIslandMap.IsVolcanicMap2)
            {
                QuestDefinition q = GetCurrentQuest();
                if (q.objectiveType == QuestObjectiveType.EnterVolcanicMap2)
                    AdvanceCurrentQuestProgress(1);
            }

            _displayProgress = Mathf.MoveTowards(_displayProgress, _targetProgress, Time.unscaledDeltaTime * 2.4f);
        }

        private void HandleEnemyKilled(EnemyType enemyType, bool isBoss)
        {
            _saveData.totalEnemiesKilled++;
            if (isBoss) _saveData.totalBossesKilled++;

            if (!_saveData.allCompleted)
            {
                QuestDefinition q = GetCurrentQuest();
                if (q.objectiveType == QuestObjectiveType.KillEnemy && q.targetEnemy == enemyType)
                {
                    if (!q.requireBoss || isBoss)
                    {
                        AdvanceCurrentQuestProgress(1);
                        return;
                    }
                }
                else if (q.objectiveType == QuestObjectiveType.KillAnyInMap2 && ProceduralSkyIslandMap.IsVolcanicMap2)
                {
                    AdvanceCurrentQuestProgress(1);
                    return;
                }
                else if (q.objectiveType == QuestObjectiveType.KillAnyBossInMap2 && ProceduralSkyIslandMap.IsVolcanicMap2 && isBoss)
                {
                    AdvanceCurrentQuestProgress(1);
                    return;
                }
            }

            _isDirty = true;
            SaveProgress();
        }

        private void HandleClassSwitched(HeroClass heroClass)
        {
            int bit = 1 << (int)heroClass;
            bool newlyTried = (_saveData.triedClassMask & bit) == 0;
            _saveData.triedClassMask |= bit;

            if (!_saveData.allCompleted)
            {
                QuestDefinition q = GetCurrentQuest();
                if (q.objectiveType == QuestObjectiveType.SwitchHeroClass && newlyTried)
                {
                    int distinctCount = CountBits(_saveData.triedClassMask);
                    _saveData.currentCount = Mathf.Clamp(distinctCount, 0, q.requiredCount);
                    CheckQuestCompletion(q);
                    return;
                }
            }

            if (newlyTried)
            {
                _isDirty = true;
                SaveProgress();
            }
        }

        private void HandleLootCollected(string itemId, int amount)
        {
            int add = Mathf.Max(1, amount);
            _saveData.totalLootCollected += add;

            if (!_saveData.allCompleted)
            {
                QuestDefinition q = GetCurrentQuest();
                if (q.objectiveType == QuestObjectiveType.CollectLoot)
                {
                    bool matches = string.IsNullOrEmpty(q.targetItemId)
                        || string.Equals(q.targetItemId, itemId, StringComparison.OrdinalIgnoreCase);
                    if (matches)
                    {
                        AdvanceCurrentQuestProgress(add);
                        return;
                    }
                }
            }

            _isDirty = true;
            SaveProgress();
        }

        private void AdvanceCurrentQuestProgress(int delta)
        {
            if (_saveData.allCompleted) return;
            QuestDefinition q = GetCurrentQuest();
            _saveData.currentCount = Mathf.Min(q.requiredCount, _saveData.currentCount + Mathf.Max(1, delta));
            CheckQuestCompletion(q);
        }

        private void CheckQuestCompletion(QuestDefinition q)
        {
            if (_saveData.currentCount >= q.requiredCount)
            {
                if (!_saveData.completedQuestIds.Contains(q.id))
                    _saveData.completedQuestIds.Add(q.id);

                TriggerCompletionToast(q);

                _saveData.activeQuestIndex++;
                if (_saveData.activeQuestIndex >= Quests.Length)
                {
                    _saveData.activeQuestIndex = Quests.Length - 1;
                    _saveData.allCompleted = true;
                    _saveData.currentCount = Quests[_saveData.activeQuestIndex].requiredCount;
                }
                else
                {
                    _saveData.currentCount = 0;
                    // Nếu nhiệm vụ kế tiếp là SwitchHeroClass và đã thử trước đó thì đồng bộ luôn
                    QuestDefinition next = GetCurrentQuest();
                    if (next.objectiveType == QuestObjectiveType.SwitchHeroClass)
                    {
                        _saveData.currentCount = Mathf.Min(next.requiredCount, CountBits(_saveData.triedClassMask));
                    }
                }

                _displayProgress = 0f;
            }

            RefreshTargetProgress();
            _isDirty = true;
            SaveProgress();
        }

        private void TriggerCompletionToast(QuestDefinition completed)
        {
            _toastTimer = ToastDuration;
            _toastTitle = GameSettingsManager.L(completed.titleVi, completed.titleEn);
            _toastSubtitle = GameSettingsManager.L("Đã hoàn thành nhiệm vụ", "Quest Completed");
        }

        private QuestDefinition GetCurrentQuest()
        {
            int idx = Mathf.Clamp(_saveData.activeQuestIndex, 0, Quests.Length - 1);
            return Quests[idx];
        }

        private void RefreshTargetProgress()
        {
            if (_saveData.allCompleted)
            {
                _targetProgress = 1f;
                return;
            }

            QuestDefinition q = GetCurrentQuest();
            _targetProgress = Mathf.Clamp01((float)_saveData.currentCount / Mathf.Max(1, q.requiredCount));
        }

        /// <summary>
        /// Lưu toàn bộ tiến độ nhiệm vụ vào PlayerPrefs dưới dạng JSON.
        /// </summary>
        public void SaveProgress()
        {
            if (_saveData == null) _saveData = new QuestSaveData();
            string json = JsonUtility.ToJson(_saveData);
            PlayerPrefs.SetString(SaveKey, json);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Tải tiến độ nhiệm vụ từ PlayerPrefs (JSON).
        /// </summary>
        public void LoadProgress()
        {
            string json = PlayerPrefs.GetString(SaveKey, string.Empty);
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    QuestSaveData loaded = JsonUtility.FromJson<QuestSaveData>(json);
                    if (loaded != null)
                    {
                        _saveData = loaded;
                        if (_saveData.completedQuestIds == null)
                            _saveData.completedQuestIds = new List<string>();
                        _saveData.activeQuestIndex = Mathf.Clamp(_saveData.activeQuestIndex, 0, Quests.Length - 1);
                    }
                }
                catch
                {
                    _saveData = new QuestSaveData();
                }
            }
            else
            {
                _saveData = new QuestSaveData();
            }

            RefreshTargetProgress();
            _displayProgress = _targetProgress;
            _isDirty = true;
        }

        /// <summary>
        /// Đặt lại toàn bộ tiến độ nhiệm vụ về ban đầu và xóa dữ liệu lưu.
        /// </summary>
        public void ResetAllProgress()
        {
            _saveData = new QuestSaveData();
            PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.Save();

            _toastTimer = 0f;
            _displayProgress = 0f;
            _targetProgress = 0f;
            _isDirty = true;
        }

        private static int CountBits(int mask)
        {
            int count = 0;
            while (mask != 0)
            {
                count += mask & 1;
                mask >>= 1;
            }
            return count;
        }

        private void RebuildDisplayStringsIfNeeded()
        {
            GameLanguage currentLang = GameSettingsManager.Language;
            if (!_isDirty && _lastLang == currentLang) return;

            _lastLang = currentLang;
            _isDirty = false;

            _cachedHeaderLabel = GameSettingsManager.L("NHIỆM VỤ", "QUESTS");
            _cachedToggleText = _isCollapsed ? "+" : "N";

            if (_saveData.allCompleted)
            {
                _cachedStepLabel = GameSettingsManager.L("HOÀN TẤT CHUỖI", "CHAIN COMPLETE");
                _cachedTitle = GameSettingsManager.L("Chinh Phục Shaderwing", "Master of Shaderwing");
                _cachedDesc = GameSettingsManager.L(
                    $"Đã hạ {_saveData.totalBossesKilled} Boss · {_saveData.totalEnemiesKilled} Quái · {_saveData.totalLootCollected} Vật phẩm",
                    $"Slain {_saveData.totalBossesKilled} Bosses · {_saveData.totalEnemiesKilled} Foes · {_saveData.totalLootCollected} Loot");
                _cachedCounter = $"{Quests.Length}/{Quests.Length}";
                _cachedCollapsedText = $"{_cachedHeaderLabel} ({_cachedCounter})";
            }
            else
            {
                QuestDefinition q = GetCurrentQuest();
                int stepNum = _saveData.activeQuestIndex + 1;
                _cachedStepLabel = $"{GameSettingsManager.L("BƯỚC", "STEP")} {stepNum}/{Quests.Length}";
                _cachedTitle = GameSettingsManager.L(q.titleVi, q.titleEn);
                _cachedDesc = GameSettingsManager.L(q.descVi, q.descEn);
                _cachedCounter = $"{_saveData.currentCount}/{q.requiredCount}";
                _cachedCollapsedText = $"{_cachedHeaderLabel} [{stepNum}/{Quests.Length}] · {_cachedCounter}";
            }

            RefreshTargetProgress();
        }

        private void OnGUI()
        {
            if (MultiClassPlayerController.IsAnyFullscreenOverlayOpen)
                return;

            float sw = Screen.width;
            float sh = Screen.height;
            float uiScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.72f, 1.30f);

            EnsureTextures();
            EnsureStyles(uiScale);
            RebuildDisplayStringsIfNeeded();

            DrawQuestTrackerPanel(uiScale);
            if (_toastTimer > 0f)
            {
                DrawCompletionToast(sw, uiScale);
            }
        }

        private void DrawQuestTrackerPanel(float uiScale)
        {
            // Đặt thẳng hàng cột phải của thanh HP/EXP (x = 96 * uiScale), tách biệt hoàn toàn với cột 2 nút Túi Đồ & Kỹ Năng (x = 19..85 * uiScale) và dưới thanh Quick Audio (y = 102..125 * uiScale)
            float x = 96f * uiScale;
            float y = (PlayerStats.IsNightDragonStatusPillVisible ? 154f : 130f) * uiScale;
            float width = _isCollapsed ? 196f * uiScale : 256f * uiScale;
            float headerH = 24f * uiScale;
            float bodyH = _isCollapsed ? 0f : 78f * uiScale;
            float totalH = headerH + bodyH;

            // Đổ bóng ngoài panel
            GUI.DrawTexture(new Rect(x + 2f, y + 3f, width, totalH), _texShadow);

            // Nền gradient tối sâu
            GUI.DrawTexture(new Rect(x, y, width, totalH), _texPanelBg);
            // Thanh header tối kim loại
            GUI.DrawTexture(new Rect(x, y, width, headerH), _texHeaderBg);

            // Viền vàng đồng sắc sảo 1px + vạch sáng đỉnh
            DrawPanelBorder(x, y, width, totalH);

            // Dải nhấn đỏ thẫm bên cạnh trái header
            GUI.DrawTexture(new Rect(x + 1f, y + 4f * uiScale, 3f * uiScale, headerH - 8f * uiScale), _texAccentCrimson);

            if (_isCollapsed)
            {
                GUI.Label(new Rect(x + 10f * uiScale, y, width - 38f * uiScale, headerH), _cachedCollapsedText, _styleStepTag);
            }
            else
            {
                GUI.Label(new Rect(x + 10f * uiScale, y, 110f * uiScale, headerH), _cachedHeaderLabel, _styleStepTag);
                GUI.Label(new Rect(x + 95f * uiScale, y, width - 132f * uiScale, headerH), _cachedStepLabel, _styleCounter);
            }

            // Nút thu gọn/mở rộng [N]
            float btnSize = 19f * uiScale;
            Rect btnRect = new Rect(x + width - btnSize - 4f * uiScale, y + (headerH - btnSize) * 0.5f, btnSize, btnSize);
            _lastToggleBtnRect = btnRect;
            _lastDrawnFrame = Time.frameCount;
            GUI.DrawTexture(btnRect, _texBtnBg);
            _toggleContent.text = _cachedToggleText;
            if (GUI.Button(btnRect, _toggleContent, _styleToggleBtn))
            {
                _isCollapsed = !_isCollapsed;
                _isDirty = true;
            }

            if (_isCollapsed) return;

            // Nội dung nhiệm vụ
            float padX = 11f * uiScale;
            float contentW = width - padX * 2f;
            float titleY = y + headerH + 6f * uiScale;

            // Tiêu đề có bóng đổ nhẹ
            GUI.Label(new Rect(x + padX + 1f, titleY + 1f, contentW, 20f * uiScale), _cachedTitle, _styleTitleShadow);
            GUI.Label(new Rect(x + padX, titleY, contentW, 20f * uiScale), _cachedTitle, _styleTitle);

            // Mô tả nhiệm vụ
            float descY = titleY + 19f * uiScale;
            GUI.Label(new Rect(x + padX, descY, contentW, 30f * uiScale), _cachedDesc, _styleDesc);

            // Thanh tiến độ + số lượng
            float barY = y + totalH - 18f * uiScale;
            float counterW = 54f * uiScale;
            float barW = contentW - counterW - 6f * uiScale;
            float barH = 9f * uiScale;

            Rect trackRect = new Rect(x + padX, barY + 2f * uiScale, barW, barH);
            GUI.DrawTexture(trackRect, _texBarTrack);

            float fillRatio = Mathf.Clamp01(_displayProgress);
            if (fillRatio > 0.005f)
            {
                Rect fillRect = new Rect(trackRect.x + 1f, trackRect.y + 1f, Mathf.Max(2f, (trackRect.width - 2f) * fillRatio), trackRect.height - 2f);
                Texture2D fillTex = _saveData.allCompleted ? _texBarFillDone : _texBarFillGold;
                GUI.DrawTexture(fillRect, fillTex);
                GUI.DrawTexture(new Rect(fillRect.x, fillRect.y, fillRect.width, Mathf.Max(1f, fillRect.height * 0.35f)), _texBarSheen);
            }

            // Viền mảnh quanh track
            GUI.DrawTexture(new Rect(trackRect.x, trackRect.y, trackRect.width, 1f), _texGoldBorder);
            GUI.DrawTexture(new Rect(trackRect.x, trackRect.yMax - 1f, trackRect.width, 1f), _texShadow);

            GUI.Label(new Rect(x + padX + barW + 4f * uiScale, barY - 2f * uiScale, counterW, 18f * uiScale), _cachedCounter, _styleCounter);
        }

        private void DrawCompletionToast(float sw, float uiScale)
        {
            float elapsed = ToastDuration - _toastTimer;
            float alpha = 1f;
            if (elapsed < 0.25f)
                alpha = elapsed / 0.25f;
            else if (_toastTimer < 0.65f)
                alpha = _toastTimer / 0.65f;

            alpha = Mathf.Clamp01(alpha);
            if (alpha <= 0.01f) return;

            float slideOffset = (1f - Mathf.Clamp01(elapsed / 0.25f)) * -10f * uiScale;
            float w = 320f * uiScale;
            float h = 56f * uiScale;
            float x = (sw - w) * 0.5f;
            float y = 108f * uiScale + slideOffset;

            Color prevColor = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);

            GUI.DrawTexture(new Rect(x + 2f, y + 3f, w, h), _texShadow);
            GUI.DrawTexture(new Rect(x, y, w, h), _texToastBg);
            DrawPanelBorder(x, y, w, h);

            // Thanh nhấn ngọc lục bảo / vàng kim hai bên
            GUI.DrawTexture(new Rect(x + 2f, y + 8f * uiScale, 3f * uiScale, h - 16f * uiScale), _texBarFillDone);
            GUI.DrawTexture(new Rect(x + w - 5f * uiScale, y + 8f * uiScale, 3f * uiScale, h - 16f * uiScale), _texBarFillDone);

            GUI.Label(new Rect(x + 12f * uiScale, y + 6f * uiScale, w - 24f * uiScale, 18f * uiScale), _toastSubtitle, _styleToastHeader);
            GUI.Label(new Rect(x + 12f * uiScale, y + 24f * uiScale, w - 24f * uiScale, 26f * uiScale), _toastTitle, _styleToastTitle);

            GUI.color = prevColor;
        }

        private static void DrawPanelBorder(float x, float y, float w, float h)
        {
            GUI.DrawTexture(new Rect(x, y, w, 1f), _texGoldBorder);
            GUI.DrawTexture(new Rect(x, y + h - 1f, w, 1f), _texGoldBorder);
            GUI.DrawTexture(new Rect(x, y, 1f, h), _texGoldBorder);
            GUI.DrawTexture(new Rect(x + w - 1f, y, 1f, h), _texGoldBorder);
            GUI.DrawTexture(new Rect(x + 1f, y + 1f, w - 2f, 1f), _texGoldHighlight);
        }

        private static void EnsureTextures()
        {
            if (_texturesBuilt && _texPanelBg != null) return;
            _texturesBuilt = true;

            _texPanelBg = MakeVerticalGradient(
                new Color(0.08f, 0.09f, 0.13f, 0.88f),
                new Color(0.03f, 0.04f, 0.06f, 0.93f), 32);

            _texHeaderBg = MakeVerticalGradient(
                new Color(0.14f, 0.13f, 0.16f, 0.94f),
                new Color(0.07f, 0.07f, 0.10f, 0.94f), 16);

            _texToastBg = MakeVerticalGradient(
                new Color(0.10f, 0.12f, 0.14f, 0.94f),
                new Color(0.04f, 0.05f, 0.07f, 0.96f), 24);

            _texShadow = MakeSolidTex(new Color(0f, 0f, 0f, 0.45f));
            _texGoldBorder = MakeSolidTex(new Color(0.76f, 0.59f, 0.27f, 0.68f));
            _texGoldHighlight = MakeSolidTex(new Color(1.0f, 0.90f, 0.65f, 0.18f));
            _texAccentCrimson = MakeSolidTex(new Color(0.84f, 0.24f, 0.22f, 0.95f));
            _texBarTrack = MakeSolidTex(new Color(0.02f, 0.02f, 0.04f, 0.92f));
            _texBarFillGold = MakeVerticalGradient(
                new Color(0.95f, 0.76f, 0.34f, 1f),
                new Color(0.74f, 0.45f, 0.14f, 1f), 12);
            _texBarFillDone = MakeVerticalGradient(
                new Color(0.32f, 0.85f, 0.58f, 1f),
                new Color(0.14f, 0.54f, 0.35f, 1f), 12);
            _texBarSheen = MakeSolidTex(new Color(1f, 1f, 1f, 0.22f));
            _texBtnBg = MakeSolidTex(new Color(0.18f, 0.17f, 0.21f, 0.90f));
        }

        private static Texture2D MakeSolidTex(Color c)
        {
            Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp
            };
            tex.SetPixel(0, 0, c);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D MakeVerticalGradient(Color top, Color bottom, int height)
        {
            Texture2D tex = new Texture2D(1, height, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            for (int y = 0; y < height; y++)
            {
                float t = (float)y / Mathf.Max(1, height - 1);
                tex.SetPixel(0, y, Color.Lerp(bottom, top, t));
            }
            tex.Apply(false, true);
            return tex;
        }

        private static void EnsureStyles(float uiScale)
        {
            int scaleKey = Mathf.RoundToInt(uiScale * 100f);
            if (_stylesBuilt && _lastStyledScaleKey == scaleKey && _styleTitle != null) return;

            _stylesBuilt = true;
            _lastStyledScaleKey = scaleKey;

            _styleStepTag = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * uiScale)),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            _styleStepTag.normal.textColor = new Color(0.90f, 0.75f, 0.40f, 1f);

            _styleTitle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(12, Mathf.RoundToInt(13.5f * uiScale)),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            _styleTitle.normal.textColor = new Color(0.96f, 0.94f, 0.89f, 1f);

            _styleTitleShadow = new GUIStyle(_styleTitle);
            _styleTitleShadow.normal.textColor = new Color(0f, 0f, 0f, 0.78f);

            _styleDesc = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * uiScale)),
                wordWrap = true,
                alignment = TextAnchor.UpperLeft
            };
            _styleDesc.normal.textColor = new Color(0.75f, 0.80f, 0.88f, 0.95f);

            _styleCounter = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * uiScale)),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight
            };
            _styleCounter.normal.textColor = new Color(0.92f, 0.86f, 0.70f, 1f);

            _styleToggleBtn = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * uiScale)),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _styleToggleBtn.normal.textColor = new Color(0.92f, 0.82f, 0.56f, 1f);
            _styleToggleBtn.hover.textColor = Color.white;

            _styleToastHeader = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * uiScale)),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _styleToastHeader.normal.textColor = new Color(0.45f, 0.92f, 0.68f, 1f);

            _styleToastTitle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(13, Mathf.RoundToInt(15f * uiScale)),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _styleToastTitle.normal.textColor = new Color(0.98f, 0.95f, 0.86f, 1f);

            _styleToastSub = new GUIStyle(_styleDesc)
            {
                alignment = TextAnchor.MiddleCenter
            };
        }
    }
}
