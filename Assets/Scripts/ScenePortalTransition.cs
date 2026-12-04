using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Shaderwing
{
    /// <summary>
    /// Quản lý chuyển cảnh mượt qua Cổng Dịch Chuyển Không Gian (Portal):
    /// - Âm thanh dịch chuyển ProceduralSfxManager.PlayPortalWarp()
    /// - Khung kim loại rèn tối viền đồng vàng sắc sảo (No Plastic Look)
    /// - Thanh tiến trình nạp cảnh mượt theo AsyncOperation.progress (Zero-GC trong OnGUI)
    /// - Tên vùng đất đích song ngữ + Mẹo chiến đấu (Combat Tips) ngẫu nhiên.
    /// </summary>
    public class ScenePortalTransition : MonoBehaviour
    {
        public const string SceneMap1Sakura = "SampleScene";
        public const string SceneMap2Volcanic = "Map2_VolcanicAbyss";
        public const string PrefActiveHeroClass = "Shaderwing_ActiveHeroClass";

        private static ScenePortalTransition _instance;

        // Cached static textures & strings (Zero-GC trong OnGUI)
        private static Texture2D _texSolid;
        private static Texture2D _texBackdrop;
        private static Texture2D _texMetalPlate;
        private static Texture2D _texTipPlate;
        private static Texture2D _texBarTrough;
        private static Texture2D _texBarFillSakura;
        private static Texture2D _texBarFillVolcanic;
        private static Texture2D _texGoldRule;
        private static Texture2D _texDiamond;
        private static bool _texturesBuilt;
        private static string[] _pctLabels;

        private static readonly string[] CombatTipsVi =
        {
            "Nhấn phím [R] bất kỳ lúc nào để chuyển đổi linh hoạt giữa 3 hệ: Tu La, Kiếm Thánh và Long Tộc.",
            "Hệ Kiếm Thánh khi bật Kiếm Vực [L] tích đủ 3 đòn trúng đích sẽ khai mở tuyệt kỹ Thứ Nguyên Trảm!",
            "Trước khi Boss tung đại chiêu sẽ có thanh cảnh báo đỏ trên đỉnh màn hình — hãy lướt hoặc nhảy Khinh Công 5 bậc để né.",
            "Trang bị không dùng trong Tủ Đồ [C] có thể bán lấy Xu Vàng để Cường Hóa vũ khí chính lên mốc +10 và +15.",
            "World Boss Xích Diễm Long Vương giáng thế tại Đấu Trường Tuyết Bắc khi màn đêm buông xuống ở Đảo Anh Đào.",
            "Dung nham ở Xích Viêm Cốc gây sát thương chuẩn đốt theo % máu — hãy tận dụng Khinh Công trên không để vượt vực lửa.",
            "Mở bảng Linh Lực [U] để nâng cấp 4 Chỉ Số Gốc tức thì và cường hóa sát thương cho cả 4 kỹ năng chủ động.",
            "Mở Minimap góc phải hoặc nhấn phím [M] để phóng to/thu nhỏ tầm quét radar tìm Thợ Rèn, Cổng Dịch Chuyển và Boss."
        };

        private static readonly string[] CombatTipsEn =
        {
            "Press [R] anytime in combat to seamlessly switch between Asura, Blade Saint, and Dragonkin classes.",
            "While Blade Domain [L] is active, land 3 sword hits as Blade Saint to unlock the lethal Rift Sever!",
            "Watch the Boss Telegraph bar at the top of the screen — use your 5-step Air Walk to dodge lethal AoEs.",
            "Sell unused Green/Blue gear in Wardrobe [C] for Gold Coins to enhance your main weapons up to +15.",
            "Crimson Dragon Lord descends upon the Northern Snow Arena when Night falls over Sakura Island.",
            "Molten lava in the Volcanic Abyss deals % Max HP true damage — chain Air Jumps to cross fiery chasms.",
            "Open Spirit Essence [U] to instantly boost Base Stats and amplify damage multipliers across all 4 skills.",
            "Press [M] to cycle Minimap radar zoom ranges and track Bosses, Blacksmiths, and Dimensional Portals."
        };

        public static bool IsTransitioning => _instance != null && _instance._isTransitioning;

        private bool _isTransitioning;
        private bool _isVolcanicTarget;
        private float _blackAlpha;
        private float _displayProgress;
        private string _regionHeaderText = "";
        private string _titleText = "";
        private string _subtitleText = "";
        private string _tipHeaderText = "";
        private string _activeTipText = "";
        private int _lastTipIndex = -1;

        private GUIStyle _regionTagStyle;
        private GUIStyle _titleStyle;
        private GUIStyle _subStyle;
        private GUIStyle _pctStyle;
        private GUIStyle _tipHeaderStyle;
        private GUIStyle _tipBodyStyle;
        private int _lastStyledScaleKey = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
            _texturesBuilt = false;
            _texSolid = null;
            _texBackdrop = null;
            _texMetalPlate = null;
            _texTipPlate = null;
            _texBarTrough = null;
            _texBarFillSakura = null;
            _texBarFillVolcanic = null;
            _texGoldRule = null;
            _texDiamond = null;
            _pctLabels = null;
        }

        public static void TravelToScene(string targetSceneName, string titleText, string subtitleText = "")
        {
            if (string.IsNullOrEmpty(targetSceneName)) return;
            EnsureInstance();
            if (_instance._isTransitioning) return;

            if (!Application.CanStreamedLevelBeLoaded(targetSceneName))
            {
                Debug.LogWarning($"[ScenePortalTransition] Scene '{targetSceneName}' chưa có trong Build Settings.");
                return;
            }

            ProceduralSfxManager.PlayPortalWarp();
            _instance.StartCoroutine(_instance.TransitionRoutine(targetSceneName, titleText, subtitleText));
        }

        private static void EnsureInstance()
        {
            if (_instance != null) return;
            _instance = FindAnyObjectByType<ScenePortalTransition>();
            if (_instance != null) return;

            var go = new GameObject("__ScenePortalTransition");
            go.hideFlags = HideFlags.DontSave;
            if (Application.isPlaying)
                DontDestroyOnLoad(go);
            _instance = go.AddComponent<ScenePortalTransition>();
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private static void EnsurePctLabels()
        {
            if (_pctLabels != null) return;
            _pctLabels = new string[101];
            for (int i = 0; i <= 100; i++)
                _pctLabels[i] = i + "%";
        }

        private static void EnsureProceduralTextures()
        {
            if (_texturesBuilt && _texSolid != null && _texBackdrop != null) return;
            _texturesBuilt = true;

            _texSolid = CreateSolidTex(Color.white);

            // Nền tối sâu có vignette rìa than sắt (không đen phẳng đơn điệu)
            _texBackdrop = new Texture2D(64, 64, TextureFormat.RGBA32, false)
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
                    float r = Mathf.Clamp01(Mathf.Sqrt(nx * nx + ny * ny) / 1.35f);
                    Color center = new Color(0.055f, 0.062f, 0.082f, 1f);
                    Color edge = new Color(0.018f, 0.020f, 0.028f, 1f);
                    _texBackdrop.SetPixel(x, y, Color.Lerp(center, edge, r * r));
                }
            }
            _texBackdrop.Apply();

            // Tấm kim loại rèn xước dọc tối (Damascus Dark Steel)
            _texMetalPlate = CreateVerticalGradientTex(32,
                new Color(0.13f, 0.145f, 0.18f, 0.97f),
                new Color(0.075f, 0.082f, 0.105f, 0.98f),
                new Color(0.10f, 0.11f, 0.14f, 0.98f));

            _texTipPlate = CreateVerticalGradientTex(16,
                new Color(0.08f, 0.09f, 0.12f, 0.94f),
                new Color(0.05f, 0.055f, 0.075f, 0.95f),
                new Color(0.07f, 0.078f, 0.10f, 0.95f));

            _texBarTrough = CreateVerticalGradientTex(16,
                new Color(0.035f, 0.04f, 0.055f, 1f),
                new Color(0.065f, 0.072f, 0.092f, 1f),
                new Color(0.045f, 0.05f, 0.065f, 1f));

            // Thanh nạp Map 1: Vàng đồng cổ pha sắc hồng anh đào ấm
            _texBarFillSakura = CreateHorizontalGradientTex(64,
                new Color(0.58f, 0.42f, 0.20f, 1f),
                new Color(0.86f, 0.68f, 0.34f, 1f),
                new Color(0.96f, 0.84f, 0.56f, 1f));

            // Thanh nạp Map 2: Đồng nung chảy pha nham thạch trầm (không neon chói)
            _texBarFillVolcanic = CreateHorizontalGradientTex(64,
                new Color(0.52f, 0.18f, 0.10f, 1f),
                new Color(0.84f, 0.38f, 0.15f, 1f),
                new Color(0.96f, 0.68f, 0.28f, 1f));

            // Đường kẻ kim loại vàng đồng mờ dần 2 đầu
            _texGoldRule = new Texture2D(64, 1, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            for (int x = 0; x < 64; x++)
            {
                float u = x / 63f;
                float a = Mathf.Sin(u * Mathf.PI);
                _texGoldRule.SetPixel(x, 0, new Color(0.85f, 0.68f, 0.36f, a * a));
            }
            _texGoldRule.Apply();

            // Họa tiết đinh tán hình thoi 4 góc
            _texDiamond = new Texture2D(16, 16, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    float dx = Mathf.Abs(x - 7.5f) / 7.5f;
                    float dy = Mathf.Abs(y - 7.5f) / 7.5f;
                    float d = dx + dy;
                    float a = Mathf.Clamp01((1.02f - d) * 4.5f);
                    float inner = Mathf.Clamp01((0.55f - d) * 3.5f);
                    Color c = Color.Lerp(new Color(0.72f, 0.55f, 0.26f, a), new Color(0.98f, 0.88f, 0.60f, a), inner);
                    _texDiamond.SetPixel(x, y, c);
                }
            }
            _texDiamond.Apply();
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

        private static Texture2D CreateVerticalGradientTex(int h, Color top, Color mid, Color bot)
        {
            var t = new Texture2D(1, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            for (int y = 0; y < h; y++)
            {
                float u = y / (float)(h - 1); // 0=bottom, 1=top in Unity Texture2D
                Color c = u >= 0.5f
                    ? Color.Lerp(mid, top, (u - 0.5f) * 2f)
                    : Color.Lerp(bot, mid, u * 2f);
                t.SetPixel(0, y, c);
            }
            t.Apply();
            return t;
        }

        private static Texture2D CreateHorizontalGradientTex(int w, Color left, Color mid, Color right)
        {
            var t = new Texture2D(w, 1, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)(w - 1);
                Color c = u < 0.65f
                    ? Color.Lerp(left, mid, u / 0.65f)
                    : Color.Lerp(mid, right, (u - 0.65f) / 0.35f);
                t.SetPixel(x, 0, c);
            }
            t.Apply();
            return t;
        }

        private static void PersistPlayerBeforeSceneChange()
        {
            var player = FindAnyObjectByType<MultiClassPlayerController>();
            if (player != null)
            {
                PlayerPrefs.SetInt(PrefActiveHeroClass, (int)player.currentClass);
            }

            var stats = FindAnyObjectByType<PlayerStats>();
            if (stats != null)
            {
                stats.SaveUpgrades();
            }

            RedLootInventory.Save();
            if (QuestProgressSystem.Instance != null)
                QuestProgressSystem.Instance.SaveProgress();
            PlayerPrefs.Save();
        }

        private void PrepareTransitionStrings(string targetSceneName, string titleText, string subtitleText)
        {
            EnsurePctLabels();
            _isVolcanicTarget = targetSceneName == SceneMap2Volcanic;

            _regionHeaderText = _isVolcanicTarget
                ? GameSettingsManager.L("◆  CỔNG DỊCH CHUYỂN VỰC THẲM  ◆", "◆  ABYSSAL RIFT TRANSIT  ◆")
                : GameSettingsManager.L("◆  CỔNG DỊCH CHUYỂN THÁNH ĐỊA  ◆", "◆  SANCTUARY RIFT TRANSIT  ◆");

            if (!string.IsNullOrEmpty(titleText))
            {
                _titleText = titleText;
            }
            else
            {
                _titleText = _isVolcanicTarget
                    ? GameSettingsManager.L("XÍCH VIÊM CỐC — CỔ THÀNH DUNG NHAM", "VOLCANIC ABYSS — OBSIDIAN CITADEL")
                    : GameSettingsManager.L("ĐẢO ANH ĐÀO — QUẢNG TRƯỜNG LINH KIẾM", "SAKURA SKY ISLAND — SPIRIT PLAZA");
            }

            if (!string.IsNullOrEmpty(subtitleText))
            {
                _subtitleText = subtitleText;
            }
            else
            {
                _subtitleText = _isVolcanicTarget
                    ? GameSettingsManager.L("Vùng đất hắc diện thạch nung chảy & chiến trường Ma Đế", "Scorched basaltlands & domain of the Magma Overlord")
                    : GameSettingsManager.L("Đại lục đảo bay cổ phong & thánh địa tam hệ hội tụ", "Floating ancient archipelago & sanctuary of the Three Paths");
            }

            _tipHeaderText = GameSettingsManager.L("⚔  MẸO CHIẾN ĐẤU", "⚔  COMBAT TIP");

            int tipCount = CombatTipsVi.Length;
            int pick = Random.Range(0, tipCount);
            if (pick == _lastTipIndex && tipCount > 1)
                pick = (pick + 1) % tipCount;
            _lastTipIndex = pick;

            _activeTipText = GameSettingsManager.L(CombatTipsVi[pick], CombatTipsEn[pick]);
        }

        private IEnumerator TransitionRoutine(string targetSceneName, string titleText, string subtitleText)
        {
            _isTransitioning = true;
            _displayProgress = 0f;
            PrepareTransitionStrings(targetSceneName, titleText, subtitleText);

            WorldNpcHubManager.CloseAllNpcPanels();
            PersistPlayerBeforeSceneChange();

            // 1. Fade-to-Dark (màn hình khép lại mượt mà)
            const float fadeOutDur = 0.38f;
            float t = 0f;
            while (t < fadeOutDur)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / fadeOutDur);
                _blackAlpha = Mathf.SmoothStep(0f, 1f, u);
                _displayProgress = Mathf.Lerp(0f, 0.08f, u);
                yield return null;
            }
            _blackAlpha = 1f;

            // 2. Load Scene bất đồng bộ kèm theo dõi tiến trình mượt (loadOp.progress: 0..0.9 -> 0.08..0.90)
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(targetSceneName, LoadSceneMode.Single);
            float minShowElapsed = 0f;
            const float minLoadingShowSec = 0.62f;

            if (loadOp != null)
            {
                while (!loadOp.isDone)
                {
                    float dt = Time.unscaledDeltaTime;
                    minShowElapsed += dt;
                    float rawNorm = Mathf.Clamp01(loadOp.progress / 0.9f);
                    float targetBar = Mathf.Lerp(0.08f, 0.92f, rawNorm);
                    _displayProgress = Mathf.MoveTowards(_displayProgress, targetBar, dt * 2.4f);
                    yield return null;
                }
            }

            // 3. Chờ bản đồ Procedural sinh xong Chunk + Collider và kéo mượt thanh tiến trình lên 100%
            yield return null;
            yield return null;

            while (_displayProgress < 0.999f || minShowElapsed < minLoadingShowSec)
            {
                float dt = Time.unscaledDeltaTime;
                minShowElapsed += dt;
                _displayProgress = Mathf.MoveTowards(_displayProgress, 1f, dt * 2.6f);
                yield return null;
            }
            _displayProgress = 1f;
            yield return new WaitForSecondsRealtime(0.12f);

            // 4. Fade-in mở màn vùng đất mới
            const float fadeInDur = 0.50f;
            t = 0f;
            while (t < fadeInDur)
            {
                t += Time.unscaledDeltaTime;
                _blackAlpha = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(t / fadeInDur));
                yield return null;
            }

            _blackAlpha = 0f;
            _isTransitioning = false;
        }

        private void EnsureStyles(float uiScale)
        {
            int scaleKey = Mathf.RoundToInt(uiScale * 100f);
            Font uniFont = GameSettingsManager.GetUnicodeUiFont();

            if (_titleStyle == null)
            {
                _regionTagStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    font = uniFont
                };
                _titleStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    wordWrap = true,
                    font = uniFont
                };
                _subStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Normal,
                    wordWrap = true,
                    font = uniFont
                };
                _pctStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleRight,
                    fontStyle = FontStyle.Bold,
                    font = uniFont
                };
                _tipHeaderStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    font = uniFont
                };
                _tipBodyStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Normal,
                    wordWrap = true,
                    font = uniFont
                };
                _lastStyledScaleKey = -1;
            }

            if (_lastStyledScaleKey != scaleKey)
            {
                _lastStyledScaleKey = scaleKey;
                _regionTagStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12f * uiScale));
                _titleStyle.fontSize = Mathf.Max(16, Mathf.RoundToInt(25f * uiScale));
                _subStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(14f * uiScale));
                _pctStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * uiScale));
                _tipHeaderStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12f * uiScale));
                _tipBodyStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13.5f * uiScale));
            }
        }

        private static void DrawBeveledMetalFrame(Rect r, Texture2D fillTex, Color outerTrim, Color innerTrim, float alpha)
        {
            // Bóng đổ mềm phía dưới khung
            GUI.color = new Color(0f, 0f, 0f, 0.55f * alpha);
            GUI.DrawTexture(new Rect(r.x + 4f, r.y + 6f, r.width, r.height), _texSolid);

            // Nền kim loại xước tối
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(r, fillTex);

            // Viền đồng vàng ngoài (2px)
            Color o = new Color(outerTrim.r, outerTrim.g, outerTrim.b, outerTrim.a * alpha);
            GUI.color = o;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 2f), _texSolid);
            GUI.DrawTexture(new Rect(r.x, r.yMax - 2f, r.width, 2f), _texSolid);
            GUI.DrawTexture(new Rect(r.x, r.y, 2f, r.height), _texSolid);
            GUI.DrawTexture(new Rect(r.xMax - 2f, r.y, 2f, r.height), _texSolid);

            // Viền chìm thép tối phía trong (cách 5px tạo độ dày khối kim loại)
            Color inn = new Color(innerTrim.r, innerTrim.g, innerTrim.b, innerTrim.a * alpha);
            GUI.color = inn;
            Rect ir = new Rect(r.x + 5f, r.y + 5f, r.width - 10f, r.height - 10f);
            GUI.DrawTexture(new Rect(ir.x, ir.y, ir.width, 1f), _texSolid);
            GUI.DrawTexture(new Rect(ir.x, ir.yMax - 1f, ir.width, 1f), _texSolid);
            GUI.DrawTexture(new Rect(ir.x, ir.y, 1f, ir.height), _texSolid);
            GUI.DrawTexture(new Rect(ir.xMax - 1f, ir.y, 1f, ir.height), _texSolid);

            // 4 Đinh tán hình thoi ở 4 góc
            float ds = 12f;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(new Rect(r.x + 4f, r.y + 4f, ds, ds), _texDiamond);
            GUI.DrawTexture(new Rect(r.xMax - 4f - ds, r.y + 4f, ds, ds), _texDiamond);
            GUI.DrawTexture(new Rect(r.x + 4f, r.yMax - 4f - ds, ds, ds), _texDiamond);
            GUI.DrawTexture(new Rect(r.xMax - 4f - ds, r.yMax - 4f - ds, ds, ds), _texDiamond);
        }

        private static void DrawShadowedLabel(Rect r, string text, GUIStyle style, Color textCol, float alpha)
        {
            if (string.IsNullOrEmpty(text)) return;
            GUI.color = new Color(0f, 0f, 0f, 0.82f * alpha);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 2f, r.width, r.height), text, style);
            GUI.color = new Color(textCol.r, textCol.g, textCol.b, textCol.a * alpha);
            GUI.Label(r, text, style);
        }

        private void OnGUI()
        {
            if (_blackAlpha <= 0.002f) return;

            EnsureProceduralTextures();
            EnsurePctLabels();

            GUI.depth = -10000;
            float sw = Screen.width;
            float sh = Screen.height;

            // 1. Nền tối than sắt sâu có chiều sâu vignette
            GUI.color = new Color(1f, 1f, 1f, _blackAlpha);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), _texBackdrop);

            // Ánh khí quyển rất nhẹ theo chủ đề vùng đất đích (không chói nhựa)
            Color ambientTint = _isVolcanicTarget
                ? new Color(0.28f, 0.08f, 0.04f, 0.16f * _blackAlpha)
                : new Color(0.18f, 0.14f, 0.22f, 0.14f * _blackAlpha);
            GUI.color = ambientTint;
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), _texSolid);

            float cardAlpha = Mathf.Clamp01((_blackAlpha - 0.35f) / 0.65f);
            if (cardAlpha > 0.01f)
            {
                float uiScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.78f, 1.35f);
                EnsureStyles(uiScale);

                Color outerTrim = _isVolcanicTarget
                    ? new Color(0.82f, 0.46f, 0.22f, 0.92f)
                    : new Color(0.80f, 0.65f, 0.34f, 0.92f);
                Color innerTrim = new Color(0.32f, 0.27f, 0.19f, 0.75f);

                // 2. Bảng trung tâm Kim Loại Rèn hiển thị Vùng Đất & Thanh Tiến Trình
                float cardW = Mathf.Min(sw - 48f, 680f * uiScale);
                float cardH = 206f * uiScale;
                Rect cardRect = new Rect((sw - cardW) * 0.5f, sh * 0.44f - cardH * 0.5f, cardW, cardH);

                DrawBeveledMetalFrame(cardRect, _texMetalPlate, outerTrim, innerTrim, cardAlpha);

                // Nhãn phân vùng nhỏ phía trên
                Color tagCol = _isVolcanicTarget
                    ? new Color(0.95f, 0.58f, 0.32f, 1f)
                    : new Color(0.88f, 0.75f, 0.46f, 1f);
                DrawShadowedLabel(
                    new Rect(cardRect.x + 20f, cardRect.y + 16f * uiScale, cardRect.width - 40f, 22f * uiScale),
                    _regionHeaderText, _regionTagStyle, tagCol, cardAlpha);

                // Tên vùng đất đích nổi bật
                Color titleCol = _isVolcanicTarget
                    ? new Color(1.0f, 0.86f, 0.64f, 1f)
                    : new Color(0.99f, 0.91f, 0.68f, 1f);
                DrawShadowedLabel(
                    new Rect(cardRect.x + 24f, cardRect.y + 42f * uiScale, cardRect.width - 48f, 44f * uiScale),
                    _titleText, _titleStyle, titleCol, cardAlpha);

                // Đường kẻ đồng mảnh trang nhã
                GUI.color = new Color(1f, 1f, 1f, 0.75f * cardAlpha);
                GUI.DrawTexture(new Rect(cardRect.x + cardW * 0.14f, cardRect.y + 92f * uiScale, cardW * 0.72f, 2f), _texGoldRule);

                // Mô tả phụ vùng đất
                DrawShadowedLabel(
                    new Rect(cardRect.x + 28f, cardRect.y + 98f * uiScale, cardRect.width - 56f, 30f * uiScale),
                    _subtitleText, _subStyle, new Color(0.80f, 0.84f, 0.91f, 0.95f), cardAlpha);

                // 3. Thanh tiến trình nạp cảnh rãnh thép tối + lõi đồng/nham thạch
                float barMarginX = 36f * uiScale;
                float barW = cardRect.width - barMarginX * 2f;
                float barH = 18f * uiScale;
                float barY = cardRect.y + 146f * uiScale;
                Rect barRect = new Rect(cardRect.x + barMarginX, barY, barW, barH);

                // Viền rãnh thanh nạp
                GUI.color = new Color(0.38f, 0.33f, 0.24f, 0.88f * cardAlpha);
                GUI.DrawTexture(new Rect(barRect.x - 1f, barRect.y - 1f, barRect.width + 2f, barRect.height + 2f), _texSolid);
                GUI.color = new Color(1f, 1f, 1f, cardAlpha);
                GUI.DrawTexture(barRect, _texBarTrough);

                float prog = Mathf.Clamp01(_displayProgress);
                float fillW = Mathf.Max(0f, (barRect.width - 4f) * prog);
                if (fillW > 1f)
                {
                    Texture2D fillTex = _isVolcanicTarget ? _texBarFillVolcanic : _texBarFillSakura;
                    Rect fillRect = new Rect(barRect.x + 2f, barRect.y + 2f, fillW, barRect.height - 4f);
                    GUI.color = new Color(1f, 1f, 1f, cardAlpha);
                    GUI.DrawTexture(fillRect, fillTex);

                    // Ánh kim mảnh dọc mép trên của thanh tiến trình
                    GUI.color = new Color(1f, 0.96f, 0.84f, 0.32f * cardAlpha);
                    GUI.DrawTexture(new Rect(fillRect.x, fillRect.y, fillRect.width, 2f), _texSolid);

                    // Điểm sáng đầu mũi tiến trình (kontrol HDR, không cháy trắng)
                    float glintW = Mathf.Min(6f * uiScale, fillRect.width);
                    GUI.color = new Color(1f, 0.94f, 0.74f, 0.85f * cardAlpha);
                    GUI.DrawTexture(new Rect(fillRect.xMax - glintW, fillRect.y, glintW, fillRect.height), _texSolid);
                }

                // Phần trăm nạp cảnh Zero-GC (mảng tĩnh 0%..100%)
                int pctIdx = Mathf.Clamp(Mathf.RoundToInt(prog * 100f), 0, 100);
                DrawShadowedLabel(
                    new Rect(barRect.xMax - 80f * uiScale, barRect.yMax + 4f * uiScale, 80f * uiScale, 20f * uiScale),
                    _pctLabels[pctIdx], _pctStyle, new Color(0.92f, 0.82f, 0.58f, 1f), cardAlpha);

                // 4. Khung Mẹo Chiến Đấu (Combat Tips) phía dưới màn hình
                if (!string.IsNullOrEmpty(_activeTipText))
                {
                    float tipW = Mathf.Min(sw - 48f, 740f * uiScale);
                    float tipH = 74f * uiScale;
                    Rect tipRect = new Rect((sw - tipW) * 0.5f, Mathf.Min(sh - tipH - 28f * uiScale, cardRect.yMax + 26f * uiScale), tipW, tipH);

                    // Nền & viền mảnh tinh tế
                    GUI.color = new Color(1f, 1f, 1f, cardAlpha * 0.95f);
                    GUI.DrawTexture(tipRect, _texTipPlate);
                    GUI.color = new Color(outerTrim.r, outerTrim.g, outerTrim.b, 0.55f * cardAlpha);
                    GUI.DrawTexture(new Rect(tipRect.x, tipRect.y, tipRect.width, 1.5f), _texSolid);
                    GUI.DrawTexture(new Rect(tipRect.x, tipRect.yMax - 1.5f, tipRect.width, 1.5f), _texSolid);
                    GUI.DrawTexture(new Rect(tipRect.x, tipRect.y, 3f, tipRect.height), _texSolid);
                    GUI.DrawTexture(new Rect(tipRect.xMax - 3f, tipRect.y, 3f, tipRect.height), _texSolid);

                    DrawShadowedLabel(
                        new Rect(tipRect.x + 18f, tipRect.y + 7f * uiScale, tipRect.width - 36f, 20f * uiScale),
                        _tipHeaderText, _tipHeaderStyle, tagCol, cardAlpha);

                    DrawShadowedLabel(
                        new Rect(tipRect.x + 22f, tipRect.y + 27f * uiScale, tipRect.width - 44f, 42f * uiScale),
                        _activeTipText, _tipBodyStyle, new Color(0.86f, 0.89f, 0.94f, 1f), cardAlpha);
                }
            }

            GUI.color = Color.white;
        }
    }
}
