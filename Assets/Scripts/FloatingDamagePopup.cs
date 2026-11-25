using System.Collections.Generic;
using UnityEngine;

namespace Shaderwing
{
    /// <summary>
    /// Hiển thị số sát thương nổi SIÊU TO, SẮC NÉT trên màn hình (Screen-Space Projected Overlay)
    /// chiếu thẳng lên trên đầu quái vật / Boss (luôn nổi trên mọi VFX, không bao giờ bị thân Boss che khuất):
    /// - Sát thương thường / Đốt: màu Vàng rực + viền đen đậm 8 hướng.
    /// - Chí Mạng (Bạo kích kiểu Liên Quân Mobile): số Đỏ rực siêu lớn + biểu tượng ngôi sao nổ 8 cánh đỏ-cam viền đen & tia sét vàng bên trong ngay sát trái.
    /// - Kèm bộ đếm Combo & Tổng sát thương (Combo Counter) giúp test combo cực đã mắt.
    /// </summary>
    public class FloatingDamagePopup : MonoBehaviour
    {
        private const int MaxActivePopups = 48;
        private const float ComboResetTimeout = 4.5f;

        private static FloatingDamagePopup _instance;
        private static Texture2D _critIconTex;
        private static Texture2D _critFlashTex;
        private static Texture2D _whiteTex;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticPopupManager()
        {
            _instance = null;
            _critIconTex = null;
            _critFlashTex = null;
            _whiteTex = null;
        }

        private class PopupEntry
        {
            public Vector3 WorldPos;
            public Vector2 ScreenOffset;
            public Vector2 ScreenVelocity;
            public string Text;
            public float Elapsed;
            public float Duration;
            public bool IsCrit;
            public bool IsDotTick;
            public Color MainColor;
            public Color OutlineColor;
        }

        private readonly List<PopupEntry> _active = new List<PopupEntry>(MaxActivePopups);
        private readonly Stack<PopupEntry> _pool = new Stack<PopupEntry>(MaxActivePopups);

        private Camera _cachedCam;
        private GUIStyle _dmgStyle;
        private GUIStyle _comboCountStyle;
        private GUIStyle _comboSubStyle;

        // Bộ đếm Combo & Tổng sát thương để test combo
        private int _comboHits;
        private float _comboTotalDamage;
        private float _comboLastHitTime = -10f;
        private float _comboPopTimer;

        public static void Show(Vector3 worldPos, float damage, bool isCrit, bool isDotTick = false)
        {
            if (!Application.isPlaying || damage <= 0.01f) return;

            if (_instance == null)
            {
                var mgrGo = new GameObject("__FloatingDamagePopupManager");
                _instance = mgrGo.AddComponent<FloatingDamagePopup>();
            }

            _instance.SpawnPopupInternal(worldPos, damage, isCrit, isDotTick);
        }

        private void OnDestroy()
        {
            _active.Clear();
            _pool.Clear();
            if (_instance == this)
                _instance = null;
        }

        private void SpawnPopupInternal(Vector3 worldPos, float damage, bool isCrit, bool isDotTick)
        {
            EnsureSharedTextures();

            // Cập nhật bộ đếm Combo
            if (Time.time - _comboLastHitTime > ComboResetTimeout)
            {
                _comboHits = 0;
                _comboTotalDamage = 0f;
            }
            _comboHits++;
            _comboTotalDamage += damage;
            _comboLastHitTime = Time.time;
            _comboPopTimer = 0.16f;

            PopupEntry entry;
            if (_active.Count >= MaxActivePopups)
            {
                entry = _active[0];
                _active.RemoveAt(0);
            }
            else if (_pool.Count > 0)
            {
                entry = _pool.Pop();
            }
            else
            {
                entry = new PopupEntry();
            }

            int dmgInt = Mathf.Max(1, Mathf.RoundToInt(damage));
            entry.WorldPos = worldPos;
            entry.Text = dmgInt.ToString();
            entry.Elapsed = 0f;
            entry.IsCrit = isCrit;
            entry.IsDotTick = isDotTick;

            // Tản nhẹ ngang/dọc theo pixel để các số combo liên thanh không đè lên nhau
            float spreadX = isCrit ? Random.Range(-72f, 72f) : Random.Range(-56f, 56f);
            float spreadY = isCrit ? Random.Range(-38f, 12f) : Random.Range(-22f, 22f);
            entry.ScreenOffset = new Vector2(spreadX, spreadY);

            if (isCrit)
            {
                entry.MainColor = new Color(1.0f, 0.16f, 0.10f, 1.0f);
                entry.OutlineColor = new Color(0.14f, 0.01f, 0.01f, 0.98f);
                entry.Duration = 1.25f;
                entry.ScreenVelocity = new Vector2(Random.Range(-38f, 38f), -135f);
            }
            else
            {
                entry.MainColor = isDotTick
                    ? new Color(1.0f, 0.78f, 0.20f, 1.0f)
                    : new Color(1.0f, 0.93f, 0.12f, 1.0f);
                entry.OutlineColor = new Color(0.06f, 0.03f, 0.01f, 0.96f);
                entry.Duration = isDotTick ? 0.80f : 1.05f;
                entry.ScreenVelocity = new Vector2(Random.Range(-28f, 28f), isDotTick ? -78f : -105f);
            }

            _active.Add(entry);
        }

        private void Update()
        {
            if (_comboPopTimer > 0f)
                _comboPopTimer = Mathf.Max(0f, _comboPopTimer - Time.deltaTime);

            if (_active.Count == 0) return;

            float dt = Time.deltaTime;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var e = _active[i];
                e.Elapsed += dt;
                if (e.Elapsed >= e.Duration)
                {
                    _active.RemoveAt(i);
                    _pool.Push(e);
                    continue;
                }

                // Bay vút lên rồi chậm dần nhẹ nhàng
                e.ScreenVelocity.y += (e.IsCrit ? 175f : 145f) * dt;
                e.ScreenOffset += e.ScreenVelocity * dt;
            }
        }

        private void OnGUI()
        {
            if (!Application.isPlaying) return;
            EnsureGuiStyles();
            EnsureSharedTextures();

            if (_cachedCam == null)
                _cachedCam = Camera.main;

            float uiScale = Mathf.Clamp(Screen.height / 720f, 0.82f, 1.55f);

            // 1. Vẽ toàn bộ số sát thương nổi ngay trên đầu quái vật (và kẹp nhẹ vào vùng nhìn thấy giữa màn hình)
            if (_active.Count > 0 && _cachedCam != null)
            {
                float minX = Screen.width * 0.12f;
                float maxX = Screen.width * 0.88f;
                float minY = Screen.height * 0.16f;
                float maxY = Screen.height * 0.72f;

                for (int i = 0; i < _active.Count; i++)
                {
                    var e = _active[i];
                    Vector3 vp = _cachedCam.WorldToScreenPoint(e.WorldPos);

                    Vector2 baseScreen;
                    if (vp.z > 0.1f)
                    {
                        baseScreen = new Vector2(vp.x, Screen.height - vp.y);
                        // Nếu quái/Boss quá to hoặc sát camera khiến đỉnh đầu vượt khung, kẹp gọn vào vùng giữa-trên màn hình để luôn nhìn rõ!
                        baseScreen.x = Mathf.Clamp(baseScreen.x, minX, maxX);
                        baseScreen.y = Mathf.Clamp(baseScreen.y, minY, maxY);
                    }
                    else
                    {
                        // Quái ở ngay sát sau camera (khi đang lướt xuyên Boss) -> hiện nổi ngay giữa màn hình
                        baseScreen = new Vector2(Screen.width * 0.5f, Screen.height * 0.36f);
                    }

                    Vector2 pos = baseScreen + e.ScreenOffset * uiScale;

                    // Rung mạnh lúc mới nổ Chí Mạng
                    if (e.IsCrit && e.Elapsed < 0.11f)
                    {
                        float shake = 5.5f * uiScale * (1f - e.Elapsed / 0.11f);
                        pos.x += Random.Range(-shake, shake);
                        pos.y += Random.Range(-shake, shake);
                    }

                    // Hiệu ứng nảy Pop-in cực đã tay
                    float popScale;
                    if (e.IsCrit)
                    {
                        if (e.Elapsed < 0.075f)
                            popScale = Mathf.Lerp(0.55f, 1.48f, e.Elapsed / 0.075f);
                        else if (e.Elapsed < 0.16f)
                            popScale = Mathf.Lerp(1.48f, 1.08f, (e.Elapsed - 0.075f) / 0.085f);
                        else
                            popScale = 1.08f;
                    }
                    else
                    {
                        float targetScale = e.IsDotTick ? 0.82f : 1.0f;
                        if (e.Elapsed < 0.065f)
                            popScale = targetScale * Mathf.Lerp(0.65f, 1.22f, e.Elapsed / 0.065f);
                        else if (e.Elapsed < 0.14f)
                            popScale = targetScale * Mathf.Lerp(1.22f, 1.0f, (e.Elapsed - 0.065f) / 0.075f);
                        else
                            popScale = targetScale;
                    }

                    float fadeStart = e.IsCrit ? 0.68f : 0.65f;
                    float ratio = e.Elapsed / e.Duration;
                    float alpha = ratio < fadeStart ? 1f : Mathf.Clamp01(1f - (ratio - fadeStart) / (1f - fadeStart));

                    float baseFontPx = e.IsCrit ? 56f : (e.IsDotTick ? 36f : 44f);
                    int fontSize = Mathf.Clamp(Mathf.RoundToInt(baseFontPx * uiScale * popScale), 20, 120);
                    _dmgStyle.fontSize = fontSize;

                    float textWidth = Mathf.Max(fontSize * 0.68f * e.Text.Length, fontSize * 1.4f);
                    float boxW = textWidth + fontSize * 1.4f;
                    float boxH = fontSize * 1.45f;
                    Rect textRect = new Rect(pos.x - boxW * 0.5f, pos.y - boxH * 0.5f, boxW, boxH);

                    // Chớp nổ phía sau khi vừa bạo kích
                    if (e.IsCrit && e.Elapsed < 0.18f && _critFlashTex != null)
                    {
                        float fr = e.Elapsed / 0.18f;
                        float flashSize = fontSize * Mathf.Lerp(1.3f, 3.1f, 1f - (1f - fr) * (1f - fr));
                        GUI.color = new Color(1.0f, 0.52f, 0.14f, 0.82f * (1f - fr * fr));
                        GUI.DrawTexture(new Rect(pos.x - flashSize * 0.5f, pos.y - flashSize * 0.5f, flashSize, flashSize), _critFlashTex);
                    }

                    // Biểu tượng Ngôi Sao Bạo Kích + Tia Sét kiểu Liên Quân Mobile ngay sát bên trái số
                    if (e.IsCrit && _critIconTex != null)
                    {
                        float iconSize = fontSize * 1.08f;
                        float iconX = pos.x - textWidth * 0.5f - iconSize * 0.82f;
                        float iconY = pos.y - iconSize * 0.52f;
                        GUI.color = new Color(1f, 1f, 1f, alpha);
                        GUI.DrawTexture(new Rect(iconX, iconY, iconSize, iconSize), _critIconTex);
                    }

                    // Viền đen đậm 8 hướng cho con số nổi bật tuyệt đối
                    float o = Mathf.Max(2.2f, fontSize * 0.068f);
                    Color oc = e.OutlineColor;
                    oc.a *= alpha;
                    GUI.color = oc;
                    GUI.Label(new Rect(textRect.x - o, textRect.y - o, textRect.width, textRect.height), e.Text, _dmgStyle);
                    GUI.Label(new Rect(textRect.x + o, textRect.y - o, textRect.width, textRect.height), e.Text, _dmgStyle);
                    GUI.Label(new Rect(textRect.x - o, textRect.y + o, textRect.width, textRect.height), e.Text, _dmgStyle);
                    GUI.Label(new Rect(textRect.x + o, textRect.y + o, textRect.width, textRect.height), e.Text, _dmgStyle);
                    GUI.Label(new Rect(textRect.x - o, textRect.y, textRect.width, textRect.height), e.Text, _dmgStyle);
                    GUI.Label(new Rect(textRect.x + o, textRect.y, textRect.width, textRect.height), e.Text, _dmgStyle);
                    GUI.Label(new Rect(textRect.x, textRect.y - o, textRect.width, textRect.height), e.Text, _dmgStyle);
                    GUI.Label(new Rect(textRect.x, textRect.y + o, textRect.width, textRect.height), e.Text, _dmgStyle);

                    // Chữ chính
                    Color mc = e.MainColor;
                    mc.a *= alpha;
                    GUI.color = mc;
                    GUI.Label(textRect, e.Text, _dmgStyle);
                }
                GUI.color = Color.white;
            }

            // 2. Bảng Đếm Combo & Tổng Sát Thương (bên phải phía trên cụm nút, cực tiện test combo)
            float sinceLast = Time.time - _comboLastHitTime;
            if (_comboHits >= 2 && sinceLast <= ComboResetTimeout)
            {
                float cAlpha = sinceLast > ComboResetTimeout - 0.8f
                    ? Mathf.Clamp01((ComboResetTimeout - sinceLast) / 0.8f)
                    : 1f;
                float pulse = _comboPopTimer > 0f ? (1f + 0.16f * (_comboPopTimer / 0.16f)) : 1f;

                float panelW = 220f * uiScale;
                float panelH = 74f * uiScale;
                float panelX = Screen.width - panelW - 18f * uiScale;
                float panelY = Screen.height * 0.25f;

                GUI.color = new Color(0.06f, 0.04f, 0.08f, 0.62f * cAlpha);
                if (_whiteTex != null)
                    GUI.DrawTexture(new Rect(panelX, panelY, panelW, panelH), _whiteTex);

                // Viền sáng vàng-cam bên trái
                GUI.color = new Color(1.0f, 0.62f, 0.12f, 0.95f * cAlpha);
                if (_whiteTex != null)
                    GUI.DrawTexture(new Rect(panelX, panelY, 5f * uiScale, panelH), _whiteTex);

                _comboCountStyle.fontSize = Mathf.RoundToInt(28f * uiScale * pulse);
                _comboSubStyle.fontSize = Mathf.RoundToInt(16f * uiScale);

                string comboStr = $"{_comboHits} HIT COMBO!";
                string totalStr = $"TỔNG DAME: {Mathf.RoundToInt(_comboTotalDamage):N0}";

                Rect rTop = new Rect(panelX + 12f * uiScale, panelY + 4f * uiScale, panelW - 18f * uiScale, 38f * uiScale);
                Rect rBot = new Rect(panelX + 12f * uiScale, panelY + 40f * uiScale, panelW - 18f * uiScale, 28f * uiScale);

                // Bóng đen
                GUI.color = new Color(0f, 0f, 0f, 0.92f * cAlpha);
                GUI.Label(new Rect(rTop.x + 2f, rTop.y + 2f, rTop.width, rTop.height), comboStr, _comboCountStyle);
                GUI.Label(new Rect(rBot.x + 1.5f, rBot.y + 1.5f, rBot.width, rBot.height), totalStr, _comboSubStyle);

                // Chữ sáng
                GUI.color = _comboHits >= 15
                    ? new Color(1.0f, 0.28f, 0.16f, cAlpha)
                    : new Color(1.0f, 0.88f, 0.22f, cAlpha);
                GUI.Label(rTop, comboStr, _comboCountStyle);

                GUI.color = new Color(1.0f, 0.96f, 0.85f, cAlpha);
                GUI.Label(rBot, totalStr, _comboSubStyle);
                GUI.color = Color.white;
            }
        }

        private void EnsureGuiStyles()
        {
            if (_dmgStyle == null)
            {
                _dmgStyle = new GUIStyle(GUI.skin.label)
                {
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    clipping = TextClipping.Overflow
                };
            }
            if (_comboCountStyle == null)
            {
                _comboCountStyle = new GUIStyle(GUI.skin.label)
                {
                    fontStyle = FontStyle.BoldAndItalic,
                    alignment = TextAnchor.MiddleRight,
                    clipping = TextClipping.Overflow
                };
            }
            if (_comboSubStyle == null)
            {
                _comboSubStyle = new GUIStyle(GUI.skin.label)
                {
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleRight,
                    clipping = TextClipping.Overflow
                };
            }
        }

        private static void EnsureSharedTextures()
        {
            if (_whiteTex == null)
            {
                _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _whiteTex.SetPixel(0, 0, Color.white);
                _whiteTex.Apply();
            }

            if (_critIconTex == null)
                _critIconTex = BuildCritIconTexture2D(128);

            if (_critFlashTex == null)
                _critFlashTex = BuildCritFlashTexture2D(96);
        }

        /// <summary>
        /// Vẽ Texture2D biểu tượng Bạo Kích kiểu Liên Quân Mobile:
        /// Ngôi sao nổ 8 cánh đỏ-cam viền đen sắc nét + lõi tia sét vàng rực phát sáng bên trong.
        /// </summary>
        private static Texture2D BuildCritIconTexture2D(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;

            // Tọa độ đa giác tia sét vàng ở giữa (chuẩn hóa -1..1)
            Vector2[] boltPoly =
            {
                new Vector2( 0.16f,  0.54f),
                new Vector2(-0.30f, -0.02f),
                new Vector2(-0.02f, -0.02f),
                new Vector2(-0.18f, -0.54f),
                new Vector2( 0.30f,  0.02f),
                new Vector2( 0.02f,  0.02f)
            };

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f - half) / half;
                    float ny = (y + 0.5f - half) / half;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);
                    float ang = Mathf.Atan2(ny, nx);

                    // Hàm bán kính ngôi sao 8 cánh xen kẽ gai dài/ngắn
                    float wave = Mathf.Cos(ang * 8f + 0.35f);
                    float alt = Mathf.Cos(ang * 4f + 0.18f);
                    float starR = 0.54f + 0.30f * wave + 0.08f * alt;
                    float outlineR = starR + 0.085f;

                    Color c = new Color(0f, 0f, 0f, 0f);
                    if (dist <= outlineR)
                    {
                        if (dist <= starR)
                        {
                            // Gradient đỏ rực -> cam vàng rực từ viền vào lõi
                            float innerT = Mathf.Clamp01(1f - dist / Mathf.Max(0.01f, starR));
                            c = Color.Lerp(new Color(0.95f, 0.12f, 0.04f, 1f), new Color(1.0f, 0.54f, 0.06f, 1f), innerT);
                        }
                        else
                        {
                            float aa = Mathf.Clamp01((outlineR - dist) / 0.035f);
                            c = new Color(0.10f, 0.01f, 0.01f, aa);
                        }
                    }

                    // Vẽ tia sét vàng chói ở chính giữa
                    if (PointInPolygon(new Vector2(nx, ny), boltPoly))
                    {
                        float centerGlow = Mathf.Clamp01(1f - dist * 1.4f);
                        c = Color.Lerp(new Color(1.0f, 0.92f, 0.18f, 1f), new Color(1.0f, 1.0f, 0.85f, 1f), centerGlow);
                    }

                    pixels[y * size + x] = c;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildCritFlashTexture2D(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f - half) / half;
                    float ny = (y + 0.5f - half) / half;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);
                    float ang = Mathf.Atan2(ny, nx);
                    float rays = 0.65f + 0.35f * Mathf.Abs(Mathf.Cos(ang * 6f));
                    float a = Mathf.Clamp01(1f - dist / rays);
                    a = a * a;
                    pixels[y * size + x] = new Color(1f, 0.86f, 0.45f, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        private static bool PointInPolygon(Vector2 p, Vector2[] poly)
        {
            bool inside = false;
            int n = poly.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 pi = poly[i];
                Vector2 pj = poly[j];
                bool intersect = ((pi.y > p.y) != (pj.y > p.y)) &&
                    (p.x < (pj.x - pi.x) * (p.y - pi.y) / ((pj.y - pi.y) + 0.00001f) + pi.x);
                if (intersect) inside = !inside;
            }
            return inside;
        }
    }
}
