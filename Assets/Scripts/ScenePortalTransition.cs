using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Shaderwing
{
    /// <summary>
    /// Quản lý chuyển cảnh mượt qua Cổng Dịch Chuyển (Portal):
    /// Màn hình tối đen (Fade-to-Black) -> Lưu trạng thái nhân vật -> Load Scene mới -> Sáng dần lại (Fade-In).
    /// </summary>
    public class ScenePortalTransition : MonoBehaviour
    {
        public const string SceneMap1Sakura = "SampleScene";
        public const string SceneMap2Volcanic = "Map2_VolcanicAbyss";
        public const string PrefActiveHeroClass = "Shaderwing_ActiveHeroClass";

        private static ScenePortalTransition _instance;

        public static bool IsTransitioning => _instance != null && _instance._isTransitioning;

        private bool _isTransitioning;
        private float _blackAlpha;
        private string _titleText = "";
        private string _subtitleText = "";
        private GUIStyle _titleStyle;
        private GUIStyle _subStyle;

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

            _instance.StartCoroutine(_instance.TransitionRoutine(targetSceneName, titleText, subtitleText));
        }

        private static void EnsureInstance()
        {
            if (_instance != null) return;
            var go = new GameObject("__ScenePortalTransition");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<ScenePortalTransition>();
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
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
            PlayerPrefs.Save();
        }

        private IEnumerator TransitionRoutine(string targetSceneName, string titleText, string subtitleText)
        {
            _isTransitioning = true;
            _titleText = titleText ?? "";
            _subtitleText = subtitleText ?? "";

            WorldNpcHubManager.CloseAllNpcPanels();
            PersistPlayerBeforeSceneChange();

            // 1. Fade-to-Black (màn hình tối đen mượt)
            const float fadeOutDur = 0.42f;
            float t = 0f;
            while (t < fadeOutDur)
            {
                t += Time.unscaledDeltaTime;
                _blackAlpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / fadeOutDur));
                yield return null;
            }
            _blackAlpha = 1f;

            // Giữ đen tối thiểu 1 nhịp để người chơi cảm nhận chuyển không gian rõ ràng
            yield return new WaitForSecondsRealtime(0.18f);

            // 2. Load Scene mới bất đồng bộ
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(targetSceneName, LoadSceneMode.Single);
            if (loadOp != null)
            {
                while (!loadOp.isDone)
                    yield return null;
            }

            // 3. Chờ 2 frame để bản đồ Procedural sinh xong collider và nhân vật đứng vững mặt đất
            yield return null;
            yield return null;
            yield return new WaitForSecondsRealtime(0.16f);

            // 4. Fade-in (màn hình sáng dần mở ra Map mới)
            const float fadeInDur = 0.55f;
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

        private void EnsureStyles()
        {
            if (_titleStyle == null)
            {
                _titleStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    wordWrap = true
                };
            }
            if (_subStyle == null)
            {
                _subStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Normal,
                    wordWrap = true
                };
            }
        }

        private void OnGUI()
        {
            if (_blackAlpha <= 0.002f) return;

            GUI.depth = -10000;
            float sw = Screen.width;
            float sh = Screen.height;

            GUI.color = new Color(0f, 0f, 0f, _blackAlpha);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), Texture2D.whiteTexture);

            // Khi màn hình đã gần đen hoàn toàn, hiện dòng tên vùng đất mới trang nhã giữa màn hình
            float textAlpha = Mathf.Clamp01((_blackAlpha - 0.55f) / 0.45f);
            if (textAlpha > 0.01f && !string.IsNullOrEmpty(_titleText))
            {
                EnsureStyles();
                float uiScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.78f, 1.35f);
                _titleStyle.fontSize = Mathf.RoundToInt(28f * uiScale);
                _subStyle.fontSize = Mathf.RoundToInt(15f * uiScale);

                float cy = sh * 0.5f;
                GUI.color = new Color(1.0f, 0.88f, 0.46f, textAlpha);
                GUI.Label(new Rect(40f, cy - 34f * uiScale, sw - 80f, 42f * uiScale), _titleText, _titleStyle);

                if (!string.IsNullOrEmpty(_subtitleText))
                {
                    GUI.color = new Color(0.84f, 0.88f, 0.96f, textAlpha * 0.9f);
                    GUI.Label(new Rect(40f, cy + 12f * uiScale, sw - 80f, 28f * uiScale), _subtitleText, _subStyle);
                }
            }

            GUI.color = Color.white;
        }
    }
}
