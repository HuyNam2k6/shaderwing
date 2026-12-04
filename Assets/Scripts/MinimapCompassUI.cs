using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Shaderwing.Procedural;

namespace Shaderwing
{
    public enum MinimapMarkerType
    {
        Npc,
        Portal,
        QuestTarget,
        Boss,
        Custom
    }

    /// <summary>
    /// Minimap Radar & La bàn chỉ hướng (Compass Bar) góc trên-phải màn hình.
    /// - Thiết kế kim loại tối sắc sảo, vòng radar đồng tâm, icon phân biệt rõ Player, Quái, Boss, NPC, Portal, Quest.
    /// - Zero-GC trong Update/OnGUI: cache toàn bộ Texture2D, GUIStyle, Matrix4x4, chuỗi khoảng cách chỉ format khi thay đổi.
    /// - Hỗ trợ Zoom bằng phím M (New Input System) hoặc nút +/- trên UI.
    /// </summary>
    public class MinimapCompassUI : MonoBehaviour
    {
        private struct CustomMarker
        {
            public string Id;
            public Transform Target;
            public MinimapMarkerType Type;
            public string Label;
        }

        private static readonly float[] ZoomRanges = { 65f, 130f, 230f };
        private static readonly string[] CardinalLabels = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        private static readonly float[] CardinalAngles = { 0f, 45f, 90f, 135f, 180f, 225f, 270f, 315f };

        private static MinimapCompassUI _instance;
        private static readonly List<CustomMarker> _markers = new List<CustomMarker>(16);

        private static Texture2D _solidTex;
        private static Texture2D _radarDiscTex;
        private static Texture2D _radarRingTex;
        private static Texture2D _compassBgTex;
        private static Texture2D _playerArrowTex;
        private static Texture2D _dotTex;
        private static Texture2D _bossDiamondTex;
        private static Texture2D _markerTriangleTex;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
            _markers.Clear();
            _solidTex = null;
            _radarDiscTex = null;
            _radarRingTex = null;
            _compassBgTex = null;
            _playerArrowTex = null;
            _dotTex = null;
            _bossDiamondTex = null;
            _markerTriangleTex = null;
        }

        public static MinimapCompassUI EnsureInstance()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("__MinimapCompassUI");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<MinimapCompassUI>();
            return _instance;
        }

        public static void SetPlayer(Transform player, Transform cam = null)
        {
            EnsureInstance();
            _instance._player = player;
            if (cam != null)
                _instance._cam = cam;
        }

        public static void RegisterMarker(string id, Transform target, MinimapMarkerType type, string label = "")
        {
            if (string.IsNullOrEmpty(id) || target == null) return;
            EnsureInstance();

            for (int i = 0; i < _markers.Count; i++)
            {
                if (_markers[i].Id == id)
                {
                    _markers[i] = new CustomMarker
                    {
                        Id = id,
                        Target = target,
                        Type = type,
                        Label = label ?? string.Empty
                    };
                    return;
                }
            }

            _markers.Add(new CustomMarker
            {
                Id = id,
                Target = target,
                Type = type,
                Label = label ?? string.Empty
            });
        }

        public static void UnregisterMarker(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            for (int i = _markers.Count - 1; i >= 0; i--)
            {
                if (_markers[i].Id == id)
                {
                    _markers.RemoveAt(i);
                    return;
                }
            }
        }

        public static void ClearMarkers()
        {
            _markers.Clear();
        }

        public static bool IsPointOverMinimap(Vector2 guiPos)
        {
            if (_instance == null || _instance._player == null || MultiClassPlayerController.IsAnyFullscreenOverlayOpen)
                return false;

            float sw = Screen.width;
            float sh = Screen.height;
            float scale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.72f, 1.30f);
            float radarSize = Mathf.Round(144f * scale);
            float marginRight = Mathf.Round(16f * scale);
            float compassY = Mathf.Round(50f * scale);
            float totalH = Mathf.Round(206f * scale);
            return new Rect(sw - marginRight - radarSize - 2f, compassY - 2f, radarSize + 4f, totalH + 4f).Contains(guiPos);
        }

        private Transform _player;
        private Transform _cam;
        private int _zoomIndex = 1;
        private float _playerSearchCooldown;
        private string _cachedZoomLabel = "130m [M]";
        private string _cachedMapTitle = "";
        private bool _cachedWasMap2;
        private bool _mapTitleInitialized;
        private int _cachedZoomMeters = 130;
        private bool _cachedIsVietnamese = true;

        private GUIStyle _cardinalStyle;
        private GUIStyle _subCardinalStyle;
        private GUIStyle _smallLabelStyle;
        private GUIStyle _btnStyle;
        private float _cachedStyleScale = -1f;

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
                _instance = null;
        }

        private void Update()
        {
            if (!Application.isPlaying) return;

            Keyboard kb = Keyboard.current;
            if (kb != null
                && kb.mKey.wasPressedThisFrame
                && !MultiClassPlayerController.IsAnyFullscreenOverlayOpen
                && GUIUtility.keyboardControl == 0)
            {
                CycleZoom();
            }

            if (_player == null)
            {
                _playerSearchCooldown -= Time.unscaledDeltaTime;
                if (_playerSearchCooldown <= 0f)
                {
                    _playerSearchCooldown = 0.5f;
                    var ctrl = FindAnyObjectByType<MultiClassPlayerController>();
                    if (ctrl != null)
                        _player = ctrl.transform;
                }
            }

            if (_cam == null && Camera.main != null)
                _cam = Camera.main.transform;
        }

        public void CycleZoom()
        {
            _zoomIndex = (_zoomIndex + 1) % ZoomRanges.Length;
            RefreshZoomLabel();
        }

        private void StepZoom(int delta)
        {
            _zoomIndex = Mathf.Clamp(_zoomIndex + delta, 0, ZoomRanges.Length - 1);
            RefreshZoomLabel();
        }

        private void RefreshZoomLabel()
        {
            int meters = Mathf.RoundToInt(ZoomRanges[_zoomIndex]);
            _cachedZoomMeters = meters;
            _cachedZoomLabel = meters + "m [M]";
        }

        private void OnGUI()
        {
            if (!Application.isPlaying || _player == null) return;
            if (MultiClassPlayerController.IsAnyFullscreenOverlayOpen) return;

            EnsureTextures();
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1280f, Screen.height / 720f), 0.72f, 1.30f);
            EnsureStyles(scale);

            // Căn sát mép phải ngay dưới thanh Tiền Tệ + nút Cài Đặt (y = 50 * scale .. 254 * scale), tách bạch hoàn toàn với 4 nút Sự kiện & thẻ Đấu Boss bên trái
            float radarSize = Mathf.Round(144f * scale);
            float marginRight = Mathf.Round(16f * scale);
            float marginTop = Mathf.Round(50f * scale);
            float compassHeight = Mathf.Round(20f * scale);
            float gap = Mathf.Round(4f * scale);

            float radarX = Screen.width - marginRight - radarSize;
            float compassY = marginTop;
            float radarY = compassY + compassHeight + gap;

            float camYaw = _cam != null ? _cam.eulerAngles.y : _player.eulerAngles.y;
            float playerYaw = _player.eulerAngles.y;

            if (Event.current.type == EventType.Repaint)
            {
                DrawCompassBar(new Rect(radarX, compassY, radarSize, compassHeight), camYaw, scale);
                DrawRadarMinimap(new Rect(radarX, radarY, radarSize, radarSize), camYaw, playerYaw, scale);
            }
            DrawZoomControls(new Rect(radarX, radarY + radarSize + 3f * scale, radarSize, 18f * scale), scale);
        }

        private void DrawCompassBar(Rect rect, float camYaw, float scale)
        {
            // Khung nền tối & viền đồng sẫm
            GUI.DrawTexture(rect, _compassBgTex);
            DrawRectBorder(rect, new Color(0.55f, 0.44f, 0.24f, 0.85f), 1f);

            GUI.BeginGroup(rect);
            float halfW = rect.width * 0.5f;
            float fovHalfSpan = 85f;

            // Vạch tâm chỉ hướng camera đang nhìn
            GUI.color = new Color(0.95f, 0.78f, 0.36f, 0.9f);
            GUI.DrawTexture(new Rect(halfW - 1f, 0f, 2f, 5f * scale), _solidTex);
            GUI.color = Color.white;

            // Các hướng N / NE / E / SE / S / SW / W / NW
            for (int i = 0; i < CardinalAngles.Length; i++)
            {
                float delta = Mathf.DeltaAngle(camYaw, CardinalAngles[i]);
                if (Mathf.Abs(delta) > fovHalfSpan) continue;

                float x = halfW + (delta / fovHalfSpan) * (halfW - 10f * scale);
                bool isMain = (i % 2) == 0;
                GUIStyle st = isMain ? _cardinalStyle : _subCardinalStyle;
                st.normal.textColor = i == 0
                    ? new Color(0.96f, 0.42f, 0.32f, 1f)
                    : (isMain ? new Color(0.94f, 0.88f, 0.72f, 0.95f) : new Color(0.68f, 0.66f, 0.60f, 0.78f));

                float w = 26f * scale;
                GUI.Label(new Rect(x - w * 0.5f, 1f, w, rect.height - 2f), CardinalLabels[i], st);
            }

            // Marker Boss trên thanh la bàn
            Vector3 pPos = _player.position;
            List<ProceduralEnemy> enemies = ProceduralEnemy.ActiveEnemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                ProceduralEnemy e = enemies[i];
                if (e == null || !e.IsBoss || e.currentHp <= 0f) continue;
                DrawCompassMarker(e.transform.position - pPos, camYaw, halfW, fovHalfSpan, rect.height, scale, new Color(0.96f, 0.26f, 0.22f, 1f));
            }

            // Marker Cổng Dịch Chuyển & 3 NPC cố định trên Map 1 / Map 2
            if (ProceduralSkyIslandMap.ActiveInstance != null)
            {
                bool hasCustomMap2Gate = ProceduralSkyIslandMap.IsVolcanicMap2 && VolcanicAbyssWorldController.Instance != null;
                if (!hasCustomMap2Gate)
                    DrawCompassMarker(WorldNpcHubManager.Map2PortalBasePos - pPos, camYaw, halfW, fovHalfSpan, rect.height, scale, GetMarkerColor(MinimapMarkerType.Portal));
                if (ProceduralSkyIslandMap.IsVolcanicMap2)
                    DrawCompassMarker(WorldNpcHubManager.Map3PortalBasePos - pPos, camYaw, halfW, fovHalfSpan, rect.height, scale, GetMarkerColor(MinimapMarkerType.Portal));

                DrawCompassMarker(WorldNpcHubManager.MerchantBasePos - pPos, camYaw, halfW, fovHalfSpan, rect.height, scale, GetMarkerColor(MinimapMarkerType.Npc));
                DrawCompassMarker(WorldNpcHubManager.SkillMasterBasePos - pPos, camYaw, halfW, fovHalfSpan, rect.height, scale, GetMarkerColor(MinimapMarkerType.Npc));
                DrawCompassMarker(WorldNpcHubManager.BlacksmithBasePos - pPos, camYaw, halfW, fovHalfSpan, rect.height, scale, GetMarkerColor(MinimapMarkerType.Npc));
            }

            // Marker tùy chỉnh (NPC / Portal / Quest) trên la bàn
            for (int i = 0; i < _markers.Count; i++)
            {
                CustomMarker m = _markers[i];
                if (m.Target == null) continue;
                DrawCompassMarker(m.Target.position - pPos, camYaw, halfW, fovHalfSpan, rect.height, scale, GetMarkerColor(m.Type));
            }

            GUI.EndGroup();
        }

        private void DrawCompassMarker(Vector3 offset, float camYaw, float halfW, float fovHalfSpan, float barHeight, float scale, Color col)
        {
            if (offset.sqrMagnitude < 0.01f) return;
            float angle = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
            float delta = Mathf.DeltaAngle(camYaw, angle);
            float clamped = Mathf.Clamp(delta, -fovHalfSpan + 6f, fovHalfSpan - 6f);
            float x = halfW + (clamped / fovHalfSpan) * (halfW - 10f * scale);
            float s = 6f * scale;

            GUI.color = col;
            GUI.DrawTexture(new Rect(x - s * 0.5f, barHeight - s - 2f, s, s), _markerTriangleTex);
            GUI.color = Color.white;
        }

        private void DrawRadarMinimap(Rect rect, float camYaw, float playerYaw, float scale)
        {
            GUI.DrawTexture(rect, _radarDiscTex);
            GUI.DrawTexture(rect, _radarRingTex);

            float radius = rect.width * 0.5f;
            float usableRadius = radius - 10f * scale;
            Vector2 center = new Vector2(rect.x + radius, rect.y + radius);
            float range = ZoomRanges[_zoomIndex];

            // Xoay toàn bộ điểm radar theo hướng camera để "trên màn hình = phía trước mặt"
            float rad = camYaw * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            Vector3 pPos = _player.position;

            // Vẽ chữ N nhỏ trên viền radar để định hướng Bắc thực
            float nAngle = -camYaw * Mathf.Deg2Rad;
            Vector2 nPos = new Vector2(
                center.x + Mathf.Sin(nAngle) * (radius - 9f * scale),
                center.y - Mathf.Cos(nAngle) * (radius - 9f * scale));
            _smallLabelStyle.normal.textColor = new Color(0.96f, 0.45f, 0.35f, 0.95f);
            GUI.Label(new Rect(nPos.x - 9f * scale, nPos.y - 8f * scale, 18f * scale, 16f * scale), "N", _smallLabelStyle);

            // Vẽ các Enemy từ ProceduralEnemy.ActiveEnemies
            List<ProceduralEnemy> enemies = ProceduralEnemy.ActiveEnemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                ProceduralEnemy e = enemies[i];
                if (e == null || e.currentHp <= 0f) continue;

                Vector3 diff = e.transform.position - pPos;
                float rx = diff.x * cos - diff.z * sin;
                float rz = diff.x * sin + diff.z * cos;

                Vector2 radarOffset = new Vector2(rx, -rz) / range * usableRadius;
                float mag = radarOffset.magnitude;
                bool clamped = false;
                if (mag > usableRadius)
                {
                    radarOffset = radarOffset / mag * usableRadius;
                    clamped = true;
                }

                Vector2 pt = center + radarOffset;
                if (e.IsBoss)
                {
                    float sz = 11f * scale;
                    GUI.color = new Color(1f, 0.25f, 0.2f, 1f);
                    GUI.DrawTexture(new Rect(pt.x - sz * 0.5f, pt.y - sz * 0.5f, sz, sz), _bossDiamondTex);
                }
                else if (!clamped)
                {
                    float sz = 5.5f * scale;
                    GUI.color = new Color(0.92f, 0.46f, 0.24f, 0.92f);
                    GUI.DrawTexture(new Rect(pt.x - sz * 0.5f, pt.y - sz * 0.5f, sz, sz), _dotTex);
                }
            }

            // Vẽ 3 NPC & Cổng Dịch Chuyển của Map 1 / Map 2
            if (ProceduralSkyIslandMap.ActiveInstance != null)
            {
                bool hasCustomMap2Gate = ProceduralSkyIslandMap.IsVolcanicMap2 && VolcanicAbyssWorldController.Instance != null;
                DrawWorldPointOnRadar(WorldNpcHubManager.MerchantBasePos, pPos, cos, sin, range, usableRadius, center, 7.5f * scale, GetMarkerColor(MinimapMarkerType.Npc), _dotTex);
                DrawWorldPointOnRadar(WorldNpcHubManager.SkillMasterBasePos, pPos, cos, sin, range, usableRadius, center, 7.5f * scale, GetMarkerColor(MinimapMarkerType.Npc), _dotTex);
                DrawWorldPointOnRadar(WorldNpcHubManager.BlacksmithBasePos, pPos, cos, sin, range, usableRadius, center, 7.5f * scale, GetMarkerColor(MinimapMarkerType.Npc), _dotTex);
                if (!hasCustomMap2Gate)
                    DrawWorldPointOnRadar(WorldNpcHubManager.Map2PortalBasePos, pPos, cos, sin, range, usableRadius, center, 9.5f * scale, GetMarkerColor(MinimapMarkerType.Portal), _bossDiamondTex);
                if (ProceduralSkyIslandMap.IsVolcanicMap2)
                    DrawWorldPointOnRadar(WorldNpcHubManager.Map3PortalBasePos, pPos, cos, sin, range, usableRadius, center, 9.5f * scale, GetMarkerColor(MinimapMarkerType.Portal), _bossDiamondTex);
            }

            // Vẽ các CustomMarker (NPC / Portal / Quest)
            for (int i = 0; i < _markers.Count; i++)
            {
                CustomMarker m = _markers[i];
                if (m.Target == null) continue;

                Vector3 diff = m.Target.position - pPos;
                float rx = diff.x * cos - diff.z * sin;
                float rz = diff.x * sin + diff.z * cos;

                Vector2 radarOffset = new Vector2(rx, -rz) / range * usableRadius;
                float mag = radarOffset.magnitude;
                if (mag > usableRadius)
                    radarOffset = radarOffset / mag * usableRadius;

                Vector2 pt = center + radarOffset;
                float sz = m.Type == MinimapMarkerType.Boss ? 11f * scale : 8f * scale;
                GUI.color = GetMarkerColor(m.Type);
                GUI.DrawTexture(new Rect(pt.x - sz * 0.5f, pt.y - sz * 0.5f, sz, sz),
                    m.Type == MinimapMarkerType.Boss ? _bossDiamondTex : _dotTex);
            }

            // Vẽ mũi tên Player ở tâm (xoay theo góc lệch giữa hướng nhân vật và camera)
            float arrowAngle = playerYaw - camYaw;
            float arrowSize = 16f * scale;
            Matrix4x4 prevMatrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(arrowAngle, center);
            GUI.color = new Color(0.98f, 0.86f, 0.45f, 1f);
            GUI.DrawTexture(new Rect(center.x - arrowSize * 0.5f, center.y - arrowSize * 0.5f, arrowSize, arrowSize), _playerArrowTex);
            GUI.matrix = prevMatrix;
            GUI.color = Color.white;
        }

        private static void DrawWorldPointOnRadar(Vector3 worldPos, Vector3 pPos, float cos, float sin, float range, float usableRadius, Vector2 center, float sz, Color col, Texture2D tex)
        {
            Vector3 diff = worldPos - pPos;
            float rx = diff.x * cos - diff.z * sin;
            float rz = diff.x * sin + diff.z * cos;

            Vector2 radarOffset = new Vector2(rx, -rz) / range * usableRadius;
            float mag = radarOffset.magnitude;
            if (mag > usableRadius)
                radarOffset = radarOffset / mag * usableRadius;

            Vector2 pt = center + radarOffset;
            GUI.color = col;
            GUI.DrawTexture(new Rect(pt.x - sz * 0.5f, pt.y - sz * 0.5f, sz, sz), tex);
        }

        private void DrawZoomControls(Rect rect, float scale)
        {
            float btnW = 22f * scale;
            Rect minusRect = new Rect(rect.x, rect.y, btnW, rect.height);
            Rect labelRect = new Rect(rect.x + btnW + 4f * scale, rect.y, rect.width - (btnW * 2f + 8f * scale), rect.height);
            Rect plusRect = new Rect(rect.xMax - btnW, rect.y, btnW, rect.height);

            GUI.color = new Color(0.10f, 0.09f, 0.12f, 0.85f);
            GUI.DrawTexture(minusRect, _solidTex);
            GUI.DrawTexture(plusRect, _solidTex);
            GUI.color = Color.white;

            DrawRectBorder(minusRect, new Color(0.55f, 0.44f, 0.24f, 0.7f), 1f);
            DrawRectBorder(plusRect, new Color(0.55f, 0.44f, 0.24f, 0.7f), 1f);

            if (GUI.Button(minusRect, "-", _btnStyle))
                StepZoom(1); // tăng phạm vi (zoom out)
            if (GUI.Button(plusRect, "+", _btnStyle))
                StepZoom(-1); // giảm phạm vi (zoom in)

            int curMeters = Mathf.RoundToInt(ZoomRanges[_zoomIndex]);
            bool isVi = GameSettingsManager.L("vi", "en") == "vi";
            bool isMap2 = ProceduralSkyIslandMap.IsVolcanicMap2;
            if (curMeters != _cachedZoomMeters || isVi != _cachedIsVietnamese || !_mapTitleInitialized || isMap2 != _cachedWasMap2)
            {
                _cachedIsVietnamese = isVi;
                _cachedWasMap2 = isMap2;
                _mapTitleInitialized = true;
                _cachedMapTitle = isMap2
                    ? GameSettingsManager.L("MAP 2 · VỰC NÚI LỬA", "MAP 2 · VOLCANIC ABYSS")
                    : GameSettingsManager.L("MAP 1 · ĐẢO ANH ĐÀO", "MAP 1 · SAKURA ISLAND");
                RefreshZoomLabel();
            }

            _smallLabelStyle.normal.textColor = new Color(0.84f, 0.80f, 0.70f, 0.92f);
            GUI.Label(labelRect, _cachedZoomLabel, _smallLabelStyle);
            _smallLabelStyle.normal.textColor = isMap2 ? new Color(0.96f, 0.56f, 0.34f, 0.92f) : new Color(0.92f, 0.76f, 0.86f, 0.92f);
            GUI.Label(new Rect(rect.x, rect.y + rect.height + 1f, rect.width, 16f * scale), _cachedMapTitle, _smallLabelStyle);
        }

        private static Color GetMarkerColor(MinimapMarkerType type)
        {
            switch (type)
            {
                case MinimapMarkerType.Npc:
                    return new Color(0.32f, 0.88f, 0.56f, 1f);
                case MinimapMarkerType.Portal:
                    return new Color(0.36f, 0.78f, 1.00f, 1f);
                case MinimapMarkerType.QuestTarget:
                    return new Color(1.00f, 0.82f, 0.26f, 1f);
                case MinimapMarkerType.Boss:
                    return new Color(1.00f, 0.24f, 0.20f, 1f);
                default:
                    return new Color(0.88f, 0.88f, 0.92f, 1f);
            }
        }

        private static void DrawRectBorder(Rect r, Color col, float thickness)
        {
            GUI.color = col;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, thickness), _solidTex);
            GUI.DrawTexture(new Rect(r.x, r.yMax - thickness, r.width, thickness), _solidTex);
            GUI.DrawTexture(new Rect(r.x, r.y, thickness, r.height), _solidTex);
            GUI.DrawTexture(new Rect(r.xMax - thickness, r.y, thickness, r.height), _solidTex);
            GUI.color = Color.white;
        }

        private void EnsureStyles(float scale)
        {
            if (_cardinalStyle != null && Mathf.Abs(_cachedStyleScale - scale) < 0.01f) return;
            _cachedStyleScale = scale;

            _cardinalStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = Mathf.RoundToInt(12f * scale)
            };
            _subCardinalStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Normal,
                fontSize = Mathf.RoundToInt(10f * scale)
            };
            _smallLabelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = Mathf.RoundToInt(10.5f * scale)
            };
            _btnStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = Mathf.RoundToInt(12f * scale)
            };
            _btnStyle.normal.textColor = new Color(0.94f, 0.86f, 0.64f, 1f);
        }

        private static void EnsureTextures()
        {
            if (_solidTex == null)
            {
                _solidTex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
                _solidTex.SetPixel(0, 0, Color.white);
                _solidTex.Apply(false, true);
            }

            if (_compassBgTex == null)
            {
                _compassBgTex = new Texture2D(1, 12, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
                for (int y = 0; y < 12; y++)
                {
                    float t = y / 11f;
                    Color c = Color.Lerp(new Color(0.04f, 0.04f, 0.06f, 0.92f), new Color(0.11f, 0.10f, 0.14f, 0.90f), t);
                    _compassBgTex.SetPixel(0, y, c);
                }
                _compassBgTex.Apply(false, true);
            }

            if (_radarDiscTex == null)
            {
                const int size = 128;
                _radarDiscTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.DontSave,
                    filterMode = FilterMode.Bilinear
                };
                float half = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        if (r > 1f)
                        {
                            _radarDiscTex.SetPixel(x, y, Color.clear);
                        }
                        else if (r > 0.94f)
                        {
                            float rim = Mathf.Clamp01(1f - (r - 0.94f) / 0.06f);
                            _radarDiscTex.SetPixel(x, y, new Color(0.56f, 0.44f, 0.24f, rim * 0.95f));
                        }
                        else
                        {
                            float vignette = Mathf.Lerp(0.11f, 0.04f, r);
                            _radarDiscTex.SetPixel(x, y, new Color(vignette * 0.9f, vignette * 0.95f, vignette * 1.25f, 0.86f));
                        }
                    }
                }
                _radarDiscTex.Apply(false, true);
            }

            if (_radarRingTex == null)
            {
                const int size = 128;
                _radarRingTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.DontSave,
                    filterMode = FilterMode.Bilinear
                };
                float half = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        bool ring = Mathf.Abs(r - 0.33f) < 0.015f || Mathf.Abs(r - 0.66f) < 0.015f;
                        bool cross = r < 0.92f && (Mathf.Abs(dx) < 0.012f || Mathf.Abs(dy) < 0.012f);
                        if (ring || cross)
                            _radarRingTex.SetPixel(x, y, new Color(0.55f, 0.50f, 0.36f, 0.22f));
                        else
                            _radarRingTex.SetPixel(x, y, Color.clear);
                    }
                }
                _radarRingTex.Apply(false, true);
            }

            if (_dotTex == null)
            {
                const int s = 16;
                _dotTex = new Texture2D(s, s, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
                float h = (s - 1) * 0.5f;
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x, y), new Vector2(h, h)) / h;
                        float a = Mathf.Clamp01((1f - d) * 3f);
                        _dotTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                }
                _dotTex.Apply(false, true);
            }

            if (_bossDiamondTex == null)
            {
                const int s = 16;
                _bossDiamondTex = new Texture2D(s, s, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
                float h = (s - 1) * 0.5f;
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float d = (Mathf.Abs(x - h) + Mathf.Abs(y - h)) / h;
                        float a = Mathf.Clamp01((1f - d) * 3f);
                        _bossDiamondTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                }
                _bossDiamondTex.Apply(false, true);
            }

            if (_playerArrowTex == null)
            {
                const int s = 24;
                _playerArrowTex = new Texture2D(s, s, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
                float h = (s - 1) * 0.5f;
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float nx = Mathf.Abs(x - h) / h;
                        float ny = (y - h) / h; // +1 is top in Unity Texture2D
                        bool inside = ny <= 0.85f && ny >= -0.75f && nx <= (0.85f - ny) * 0.52f && !(ny < -0.35f && nx < 0.25f);
                        _playerArrowTex.SetPixel(x, y, inside ? Color.white : Color.clear);
                    }
                }
                _playerArrowTex.Apply(false, true);
            }

            if (_markerTriangleTex == null)
            {
                const int s = 12;
                _markerTriangleTex = new Texture2D(s, s, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
                float h = (s - 1) * 0.5f;
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float nx = Mathf.Abs(x - h) / h;
                        float ny = y / (float)(s - 1);
                        bool inside = nx <= ny * 0.9f;
                        _markerTriangleTex.SetPixel(x, y, inside ? Color.white : Color.clear);
                    }
                }
                _markerTriangleTex.Apply(false, true);
            }
        }
    }
}
