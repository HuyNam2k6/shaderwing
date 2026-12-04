using System;
using UnityEngine;

namespace Shaderwing
{
    /// <summary>
    /// Thanh công cụ Lò Rèn &amp; Bán Nhanh tích hợp trực tiếp trong Tủ Đồ (Wardrobe):
    /// - Bán món đang chọn ra Xu Vàng (tự khóa an toàn nếu đang mặc)
    /// - Bán nhanh toàn bộ đồ Xanh Lá / Xanh Dương chưa mặc
    /// - Cường hóa trang bị +1..+15 bằng Xu Vàng ngay tại chỗ (hiển thị tỉ lệ % &amp; chi phí)
    /// Tối ưu 100% Zero-GC trong vòng lặp OnGUI (không cấp phát chuỗi, closure hay GUIContent mỗi frame).
    /// </summary>
    public static class WardrobeForgePanelUI
    {
        private static Texture2D _plateBgTex;
        private static Texture2D _recessTex;
        private static Texture2D _forgeBtnTex;
        private static Texture2D _amberSellBtnTex;
        private static Texture2D _jadeBtnTex;
        private static Texture2D _cobaltBtnTex;
        private static Texture2D _disabledBtnTex;

        private static GUIStyle _mainBtnStyle;
        private static GUIStyle _subBtnStyle;
        private static GUIStyle _toastStyle;

        private static readonly GUIContent _emptyContent = GUIContent.none;
        private static readonly GUIContent _enhMainGc = new GUIContent("");
        private static readonly GUIContent _enhSubGc = new GUIContent("");
        private static readonly GUIContent _sellMainGc = new GUIContent("");
        private static readonly GUIContent _sellSubGc = new GUIContent("");
        private static readonly GUIContent _greenMainGc = new GUIContent("");
        private static readonly GUIContent _greenSubGc = new GUIContent("");
        private static readonly GUIContent _blueMainGc = new GUIContent("");
        private static readonly GUIContent _blueSubGc = new GUIContent("");
        private static readonly GUIContent _toastGc = new GUIContent("");

        // Cache trạng thái để không format string mỗi frame OnGUI (Zero-GC)
        private static int _cachedInvVersion = -1;
        private static string _cachedSelectedUid = null;
        private static GameLanguage _cachedLang = (GameLanguage)(-1);
        private static int _cachedGoldCoins = -1;
        private static bool _cachedCompactMode = false;

        private static bool _canEnhanceCached;
        private static bool _canSellSelectedCached;
        private static bool _canQuickGreenCached;
        private static bool _canQuickBlueCached;
        private static int _cachedEnhanceRatePct;

        private static float _feedbackUntilTime;
        private static bool _feedbackPositive;
        private static Rect _lastAreaRect;
        private static int _lastDrawnFrame = -1;

        public static Rect LastDrawnRect => _lastAreaRect;
        public static string LastStatusMessage => _toastGc.text;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            DestroyTex(ref _plateBgTex);
            DestroyTex(ref _recessTex);
            DestroyTex(ref _forgeBtnTex);
            DestroyTex(ref _amberSellBtnTex);
            DestroyTex(ref _jadeBtnTex);
            DestroyTex(ref _cobaltBtnTex);
            DestroyTex(ref _disabledBtnTex);

            _mainBtnStyle = null;
            _subBtnStyle = null;
            _toastStyle = null;

            _cachedInvVersion = -1;
            _cachedSelectedUid = null;
            _cachedLang = (GameLanguage)(-1);
            _cachedGoldCoins = -1;
            _cachedCompactMode = false;

            _canEnhanceCached = false;
            _canSellSelectedCached = false;
            _canQuickGreenCached = false;
            _canQuickBlueCached = false;
            _cachedEnhanceRatePct = 0;

            _feedbackUntilTime = 0f;
            _feedbackPositive = false;
            _lastAreaRect = Rect.zero;
            _lastDrawnFrame = -1;

            _enhMainGc.text = "";
            _enhSubGc.text = "";
            _sellMainGc.text = "";
            _sellSubGc.text = "";
            _greenMainGc.text = "";
            _greenSubGc.text = "";
            _blueMainGc.text = "";
            _blueSubGc.text = "";
            _toastGc.text = "";
        }

        private static void DestroyTex(ref Texture2D tex)
        {
            if (tex != null)
            {
                UnityEngine.Object.Destroy(tex);
                tex = null;
            }
        }

        /// <summary>
        /// Chiều cao khuyến nghị cho thanh công cụ tùy theo bề rộng vùng chứa.
        /// </summary>
        public static float GetRecommendedHeight(float width, float uiScale = 1f)
        {
            float s = Mathf.Max(0.65f, uiScale);
            return width >= 460f * s ? 50f * s : 76f * s;
        }

        /// <summary>
        /// Kiểm tra con trỏ chuột/chạm có nằm trên thanh Lò Rèn &amp; Bán Nhanh vừa vẽ không
        /// (giúp chặn xoay mô hình 3D nhân vật khi đặt ở vùng giữa Tủ Đồ).
        /// </summary>
        public static bool IsPointOverToolbar(Vector2 guiPos)
        {
            if (Time.frameCount - _lastDrawnFrame > 1) return false;
            return _lastAreaRect.width > 1f && _lastAreaRect.Contains(guiPos);
        }

        private static void EnsureResources()
        {
            if (_plateBgTex == null)
            {
                _plateBgTex = BuildForgedGradientTex(64, 10, new Color(0.11f, 0.11f, 0.14f, 0.96f), new Color(0.05f, 0.05f, 0.08f, 0.98f));
                _recessTex = BuildForgedGradientTex(48, 8, new Color(0.05f, 0.05f, 0.07f, 0.94f), new Color(0.09f, 0.09f, 0.12f, 0.95f));
                _forgeBtnTex = BuildForgedGradientTex(64, 9, new Color(0.82f, 0.46f, 0.16f, 0.99f), new Color(0.42f, 0.18f, 0.07f, 0.99f));
                _amberSellBtnTex = BuildForgedGradientTex(64, 9, new Color(0.76f, 0.56f, 0.18f, 0.99f), new Color(0.38f, 0.25f, 0.08f, 0.99f));
                _jadeBtnTex = BuildForgedGradientTex(64, 9, new Color(0.18f, 0.52f, 0.34f, 0.98f), new Color(0.08f, 0.25f, 0.16f, 0.99f));
                _cobaltBtnTex = BuildForgedGradientTex(64, 9, new Color(0.18f, 0.44f, 0.74f, 0.98f), new Color(0.08f, 0.20f, 0.38f, 0.99f));
                _disabledBtnTex = BuildForgedGradientTex(48, 9, new Color(0.15f, 0.16f, 0.21f, 0.90f), new Color(0.09f, 0.10f, 0.14f, 0.92f));
            }

            Font uniFont = GameSettingsManager.GetUnicodeUiFont();
            if (_mainBtnStyle == null)
            {
                _mainBtnStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    clipping = TextClipping.Clip,
                    font = uniFont
                };
            }
            if (_subBtnStyle == null)
            {
                _subBtnStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    clipping = TextClipping.Clip,
                    font = uniFont
                };
            }
            if (_toastStyle == null)
            {
                _toastStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    clipping = TextClipping.Clip,
                    font = uniFont
                };
            }
        }

        private static void RefreshCachedLabelsIfNeeded(PlayerStats stats, string selectedItemUid, bool compactSingleRow)
        {
            int invVer = RedLootInventory.ChangeVersion;
            GameLanguage lang = GameSettingsManager.Language;
            int curGold = stats != null ? stats.goldCoins : -1;

            if (invVer == _cachedInvVersion
                && string.Equals(selectedItemUid, _cachedSelectedUid, StringComparison.Ordinal)
                && lang == _cachedLang
                && curGold == _cachedGoldCoins
                && compactSingleRow == _cachedCompactMode)
            {
                return;
            }

            _cachedInvVersion = invVer;
            _cachedSelectedUid = selectedItemUid;
            _cachedLang = lang;
            _cachedGoldCoins = curGold;
            _cachedCompactMode = compactSingleRow;

            // 1. Bán Nhanh Xanh Lá & Xanh Dương
            int greenCnt = RedLootInventory.CountSellableByRarity(GearRarity.Green, out int greenGold);
            int blueCnt = RedLootInventory.CountSellableByRarity(GearRarity.Blue, out int blueGold);
            _canQuickGreenCached = greenCnt > 0 && stats != null;
            _canQuickBlueCached = blueCnt > 0 && stats != null;

            _greenMainGc.text = compactSingleRow
                ? GameSettingsManager.L($"♻ X.Lá ({greenCnt})", $"♻ Green ({greenCnt})")
                : GameSettingsManager.L($"♻ Bán Xanh Lá ({greenCnt})", $"♻ Quick Green ({greenCnt})");
            _greenSubGc.text = greenCnt > 0 ? $"+{greenGold:N0}G" : GameSettingsManager.L("Trống", "Empty");

            _blueMainGc.text = compactSingleRow
                ? GameSettingsManager.L($"♻ X.Dương ({blueCnt})", $"♻ Blue ({blueCnt})")
                : GameSettingsManager.L($"♻ Bán Xanh Dương ({blueCnt})", $"♻ Quick Blue ({blueCnt})");
            _blueSubGc.text = blueCnt > 0 ? $"+{blueGold:N0}G" : GameSettingsManager.L("Trống", "Empty");

            // 2. Món đang chọn: Bán lẻ & Cường Hóa +1..+15
            RedItemInstance selItem = !string.IsNullOrEmpty(selectedItemUid) ? RedLootInventory.FindByUid(selectedItemUid) : null;
            if (selItem == null || selItem.kind == RedItemKind.RedDiamond)
            {
                _canSellSelectedCached = false;
                _canEnhanceCached = false;
                _cachedEnhanceRatePct = 0;

                _sellMainGc.text = GameSettingsManager.L("💰 Bán Món Chọn", "💰 Sell Selected");
                _sellSubGc.text = GameSettingsManager.L("Chọn trang bị", "Select gear");

                _enhMainGc.text = GameSettingsManager.L("⚒ Cường Hóa (+1..+15)", "⚒ Enhance (+1..+15)");
                _enhSubGc.text = GameSettingsManager.L("Chọn 1 trang bị trong Túi Đồ để rèn", "Select a gear piece in Bag to forge");
                return;
            }

            // Bán món đang chọn (không cho bán đồ đang mặc)
            bool isEq = RedLootInventory.IsEquipped(selItem.uid);
            if (isEq)
            {
                _canSellSelectedCached = false;
                _sellMainGc.text = GameSettingsManager.L("🔒 Đang Mặc", "🔒 Equipped");
                _sellSubGc.text = GameSettingsManager.L("Không thể bán", "Locked");
            }
            else if (RedLootInventory.CanSellItem(selItem))
            {
                int sellVal = RedLootInventory.GetSellGoldValue(selItem);
                _canSellSelectedCached = stats != null && sellVal > 0;
                _sellMainGc.text = GameSettingsManager.L("💰 Bán Món Chọn", "💰 Sell Item");
                _sellSubGc.text = $"+{sellVal:N0}G";
            }
            else
            {
                _canSellSelectedCached = false;
                _sellMainGc.text = GameSettingsManager.L("💰 Bán Món Chọn", "💰 Sell Item");
                _sellSubGc.text = GameSettingsManager.L("Khóa", "Locked");
            }

            // Cường hóa +1..+15
            int curEnh = Mathf.Clamp(selItem.enhanceLevel, 0, RedLootInventory.MaxEnhanceLevel);
            if (curEnh >= RedLootInventory.MaxEnhanceLevel)
            {
                _canEnhanceCached = false;
                _cachedEnhanceRatePct = 100;
                _enhMainGc.text = GameSettingsManager.L("✦ ĐẠT TỐI ĐA +15", "✦ MAXED +15");
                _enhSubGc.text = GameSettingsManager.L($"+{RedLootInventory.GetEnhanceBonusPercent(curEnh)}% chỉ số cường hóa", $"+{RedLootInventory.GetEnhanceBonusPercent(curEnh)}% enhance stats");
            }
            else
            {
                int nextLv = curEnh + 1;
                int enhCost = RedLootInventory.GetEnhanceGoldCost(curEnh, selItem.rarity);
                int ratePct = RedLootInventory.GetEnhanceSuccessPercent(curEnh);
                bool enoughGold = stats != null && stats.goldCoins >= enhCost;

                _canEnhanceCached = enoughGold;
                _cachedEnhanceRatePct = ratePct;

                if (compactSingleRow)
                {
                    _enhMainGc.text = GameSettingsManager.L($"⚒ Cường Hóa +{nextLv} ({ratePct}%)", $"⚒ Enhance +{nextLv} ({ratePct}%)");
                    _enhSubGc.text = enoughGold ? $"{enhCost:N0}G" : GameSettingsManager.L($"Cần {enhCost:N0}G", $"Need {enhCost:N0}G");
                }
                else
                {
                    _enhMainGc.text = GameSettingsManager.L(
                        $"⚒ Cường Hóa +{curEnh} ➔ +{nextLv}   •   Tỉ lệ {ratePct}%   •   {enhCost:N0} Vàng",
                        $"⚒ Enhance +{curEnh} ➔ +{nextLv}   •   {ratePct}% Rate   •   {enhCost:N0} Gold");
                    _enhSubGc.text = enoughGold
                        ? GameSettingsManager.L(
                            $"Cộng thêm +{RedLootInventory.GetEnhanceBonusPercent(nextLv)}% chỉ số (Thất bại giữ nguyên cấp)",
                            $"+{RedLootInventory.GetEnhanceBonusPercent(nextLv)}% bonus stats (Safe on fail)")
                        : GameSettingsManager.L(
                            $"Không đủ Xu Vàng (Cần {enhCost:N0} Vàng)",
                            $"Not enough Gold (Need {enhCost:N0} Gold)");
                }
            }
        }

        private static void InvalidateCache()
        {
            _cachedInvVersion = -1;
        }

        private static void ShowFeedback(string text, bool positive)
        {
            _toastGc.text = text ?? "";
            _feedbackPositive = positive;
            _feedbackUntilTime = Time.unscaledTime + 3.0f;
        }

        /// <summary>
        /// Vẽ thanh Bán Nhanh &amp; Cường Hóa (+1..+15) ngay bên trong Tủ Đồ (Zero-GC mỗi frame OnGUI).
        /// Tự động thích ứng bố cục 2 tầng hoặc 1 hàng ngang tùy theo kích thước areaRect.
        /// </summary>
        public static void DrawToolbarInWardrobe(
            Rect areaRect,
            float uiScale,
            PlayerStats stats,
            string selectedItemUid,
            Action onInventoryChanged = null)
        {
            if (areaRect.width <= 10f || areaRect.height <= 10f) return;

            EnsureResources();
            float s = Mathf.Clamp(uiScale, 0.68f, 1.40f);
            _lastAreaRect = areaRect;
            _lastDrawnFrame = Time.frameCount;

            bool twoRowLayout = areaRect.height >= 60f * s;
            RefreshCachedLabelsIfNeeded(stats, selectedItemUid, !twoRowLayout);

            Color prevGuiCol = GUI.color;

            // Khung nền Hắc Thiết đa lớp: viền đồng cổ ngoài -> rãnh tối -> mặt thép nhám -> highlight kim loại mảnh
            DrawTintedTex(new Rect(areaRect.x - 1.5f, areaRect.y - 1.5f, areaRect.width + 3f, areaRect.height + 3f),
                _plateBgTex, new Color(0.84f, 0.64f, 0.26f, 0.85f));
            DrawTintedTex(areaRect, _plateBgTex, Color.white);
            GUI.color = new Color(1.0f, 0.88f, 0.62f, 0.14f);
            GUI.DrawTexture(new Rect(areaRect.x + 8f, areaRect.y + 1.5f, areaRect.width - 16f, 1.1f), Texture2D.whiteTexture);

            float pad = Mathf.Max(4f, 5f * s);
            float gap = Mathf.Max(4f, 5f * s);
            float innerX = areaRect.x + pad;
            float innerY = areaRect.y + pad;
            float innerW = areaRect.width - pad * 2f;
            float innerH = areaRect.height - pad * 2f;

            bool clickedEnhance = false;
            bool clickedSell = false;
            bool clickedGreen = false;
            bool clickedBlue = false;

            Color enhSubCol = !_canEnhanceCached
                ? new Color(0.76f, 0.62f, 0.56f)
                : (_cachedEnhanceRatePct >= 85 ? new Color(0.56f, 0.98f, 0.68f)
                    : (_cachedEnhanceRatePct >= 50 ? new Color(1.0f, 0.90f, 0.46f) : new Color(1.0f, 0.68f, 0.36f)));

            if (twoRowLayout)
            {
                float topH = innerH * 0.50f - gap * 0.5f;
                float botH = innerH - topH - gap;
                Rect enhRect = new Rect(innerX, innerY, innerW, topH);

                clickedEnhance = DrawForgedButton(
                    enhRect,
                    _enhMainGc,
                    _enhSubGc,
                    _canEnhanceCached,
                    _forgeBtnTex,
                    new Color(0.98f, 0.68f, 0.26f, 0.95f),
                    enhSubCol,
                    s);

                float colW = (innerW - gap * 2f) / 3f;
                float botY = innerY + topH + gap;

                clickedSell = DrawForgedButton(
                    new Rect(innerX, botY, colW, botH),
                    _sellMainGc,
                    _sellSubGc,
                    _canSellSelectedCached,
                    _amberSellBtnTex,
                    new Color(0.96f, 0.80f, 0.34f, 0.92f),
                    new Color(1.0f, 0.90f, 0.44f),
                    s);

                clickedGreen = DrawForgedButton(
                    new Rect(innerX + colW + gap, botY, colW, botH),
                    _greenMainGc,
                    _greenSubGc,
                    _canQuickGreenCached,
                    _jadeBtnTex,
                    new Color(0.40f, 0.86f, 0.54f, 0.92f),
                    new Color(0.76f, 0.98f, 0.82f),
                    s);

                clickedBlue = DrawForgedButton(
                    new Rect(innerX + (colW + gap) * 2f, botY, colW, botH),
                    _blueMainGc,
                    _blueSubGc,
                    _canQuickBlueCached,
                    _cobaltBtnTex,
                    new Color(0.46f, 0.80f, 1.0f, 0.92f),
                    new Color(0.78f, 0.92f, 1.0f),
                    s);
            }
            else
            {
                float enhW = innerW * 0.34f;
                float remW = innerW - enhW - gap * 3f;
                float smallW = remW / 3f;

                clickedEnhance = DrawForgedButton(
                    new Rect(innerX, innerY, enhW, innerH),
                    _enhMainGc,
                    _enhSubGc,
                    _canEnhanceCached,
                    _forgeBtnTex,
                    new Color(0.98f, 0.68f, 0.26f, 0.95f),
                    enhSubCol,
                    s);

                float x1 = innerX + enhW + gap;
                clickedSell = DrawForgedButton(
                    new Rect(x1, innerY, smallW, innerH),
                    _sellMainGc,
                    _sellSubGc,
                    _canSellSelectedCached,
                    _amberSellBtnTex,
                    new Color(0.96f, 0.80f, 0.34f, 0.92f),
                    new Color(1.0f, 0.90f, 0.44f),
                    s);

                float x2 = x1 + smallW + gap;
                clickedGreen = DrawForgedButton(
                    new Rect(x2, innerY, smallW, innerH),
                    _greenMainGc,
                    _greenSubGc,
                    _canQuickGreenCached,
                    _jadeBtnTex,
                    new Color(0.40f, 0.86f, 0.54f, 0.92f),
                    new Color(0.76f, 0.98f, 0.82f),
                    s);

                float x3 = x2 + smallW + gap;
                clickedBlue = DrawForgedButton(
                    new Rect(x3, innerY, smallW, innerH),
                    _blueMainGc,
                    _blueSubGc,
                    _canQuickBlueCached,
                    _cobaltBtnTex,
                    new Color(0.46f, 0.80f, 1.0f, 0.92f),
                    new Color(0.78f, 0.92f, 1.0f),
                    s);
            }

            // Xử lý sự kiện nhấn nút (chỉ chạy 1 lần khi user click — không phát sinh GC khi đứng yên)
            if (clickedEnhance && stats != null && !string.IsNullOrEmpty(selectedItemUid))
            {
                if (RedLootInventory.TryEnhanceItem(selectedItemUid, stats, out bool upOk, out string msg))
                {
                    InvalidateCache();
                    ShowFeedback(msg, upOk);
                    onInventoryChanged?.Invoke();
                }
                else if (!string.IsNullOrEmpty(msg))
                {
                    ShowFeedback(msg, false);
                }
            }
            else if (clickedSell && stats != null && !string.IsNullOrEmpty(selectedItemUid))
            {
                int earned = RedLootInventory.SellItemForGold(selectedItemUid, stats);
                if (earned > 0)
                {
                    InvalidateCache();
                    ShowFeedback(GameSettingsManager.L($"💰 Đã bán trang bị: +{earned:N0} Xu Vàng!", $"💰 Sold item: +{earned:N0} Gold!"), true);
                    onInventoryChanged?.Invoke();
                }
            }
            else if (clickedGreen && stats != null)
            {
                int earned = RedLootInventory.QuickSellByRarity(GearRarity.Green, stats, out int soldCnt);
                if (soldCnt > 0)
                {
                    InvalidateCache();
                    ShowFeedback(GameSettingsManager.L($"♻ Đã bán nhanh {soldCnt} món Xanh Lá: +{earned:N0} Vàng!", $"♻ Sold {soldCnt} Green items: +{earned:N0} Gold!"), true);
                    onInventoryChanged?.Invoke();
                }
            }
            else if (clickedBlue && stats != null)
            {
                int earned = RedLootInventory.QuickSellByRarity(GearRarity.Blue, stats, out int soldCnt);
                if (soldCnt > 0)
                {
                    InvalidateCache();
                    ShowFeedback(GameSettingsManager.L($"♻ Đã bán nhanh {soldCnt} món Xanh Dương: +{earned:N0} Vàng!", $"♻ Sold {soldCnt} Blue items: +{earned:N0} Gold!"), true);
                    onInventoryChanged?.Invoke();
                }
            }

            // Dải thông báo kết quả rèn / bán nổi gọn ngay mép trên thanh công cụ
            float remFeedback = _feedbackUntilTime - Time.unscaledTime;
            if (remFeedback > 0f && !string.IsNullOrEmpty(_toastGc.text))
            {
                float alpha = Mathf.Clamp01(remFeedback * 2.0f);
                float bannerH = Mathf.Max(20f, 22f * s);
                Rect bannerR = new Rect(areaRect.x + 4f, areaRect.y - bannerH - 3f, areaRect.width - 8f, bannerH);
                Color rimCol = _feedbackPositive
                    ? new Color(0.98f, 0.82f, 0.32f, 0.92f * alpha)
                    : new Color(0.94f, 0.44f, 0.32f, 0.92f * alpha);
                DrawTintedTex(new Rect(bannerR.x - 1f, bannerR.y - 1f, bannerR.width + 2f, bannerR.height + 2f), _recessTex, rimCol);
                DrawTintedTex(bannerR, _recessTex, new Color(1f, 1f, 1f, 0.96f * alpha));

                _toastStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.6f * s));
                GUI.color = _feedbackPositive
                    ? new Color(1.0f, 0.92f, 0.50f, alpha)
                    : new Color(1.0f, 0.68f, 0.54f, alpha);
                GUI.Label(bannerR, _toastGc, _toastStyle);
            }

            GUI.color = prevGuiCol;
        }

        private static bool DrawForgedButton(
            Rect r,
            GUIContent mainGc,
            GUIContent subGc,
            bool interactable,
            Texture2D activeTex,
            Color borderCol,
            Color subTextCol,
            float s)
        {
            if (interactable)
            {
                DrawTintedTex(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), _plateBgTex, borderCol);
                DrawTintedTex(r, activeTex, Color.white);
                GUI.color = new Color(1f, 1f, 1f, 0.12f);
                GUI.DrawTexture(new Rect(r.x + 5f, r.y + 1.5f, Mathf.Max(2f, r.width - 10f), 1f), Texture2D.whiteTexture);
            }
            else
            {
                DrawTintedTex(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), _plateBgTex, new Color(0.28f, 0.30f, 0.40f, 0.48f));
                DrawTintedTex(r, _disabledBtnTex, Color.white);
            }

            bool showTwoLines = r.height >= 28f * s && !string.IsNullOrEmpty(subGc.text);
            if (showTwoLines)
            {
                float topH = r.height * 0.54f;
                _mainBtnStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.4f * s));
                GUI.color = interactable ? new Color(1.0f, 0.98f, 0.92f) : new Color(0.58f, 0.62f, 0.70f);
                GUI.Label(new Rect(r.x + 3f, r.y + 1f, r.width - 6f, topH), mainGc, _mainBtnStyle);

                _subBtnStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(9.2f * s));
                GUI.color = interactable ? subTextCol : new Color(0.46f, 0.50f, 0.58f);
                GUI.Label(new Rect(r.x + 3f, r.y + topH - 1f, r.width - 6f, r.height - topH), subGc, _subBtnStyle);
            }
            else
            {
                _mainBtnStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.2f * s));
                GUI.color = interactable ? new Color(1.0f, 0.98f, 0.92f) : new Color(0.58f, 0.62f, 0.70f);
                GUI.Label(new Rect(r.x + 3f, r.y, r.width - 6f, r.height), mainGc, _mainBtnStyle);
            }

            if (!interactable) return false;

            GUI.color = new Color(1f, 1f, 1f, 0f);
            return GUI.Button(r, _emptyContent);
        }

        private static void DrawTintedTex(Rect r, Texture2D tex, Color col)
        {
            GUI.color = col;
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true);
        }

        private static Texture2D BuildForgedGradientTex(int size, int radius, Color topCol, Color botCol)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float t = y / (float)(size - 1);
                Color rowCol = Color.Lerp(botCol, topCol, t);
                // Biến thiên ánh thép nhám tinh tế tránh mảng màu nhựa phẳng
                float grain = Mathf.Sin(y * 1.9f) * 0.012f;
                rowCol.r = Mathf.Clamp01(rowCol.r + grain);
                rowCol.g = Mathf.Clamp01(rowCol.g + grain);
                rowCol.b = Mathf.Clamp01(rowCol.b + grain);

                for (int x = 0; x < size; x++)
                {
                    int dx = x < radius ? radius - x : (x >= size - radius ? x - (size - radius - 1) : 0);
                    int dy = y < radius ? radius - y : (y >= size - radius ? y - (size - radius - 1) : 0);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(radius - dist + 0.5f) * rowCol.a;
                    px[y * size + x] = new Color(rowCol.r, rowCol.g, rowCol.b, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return tex;
        }
    }
}
