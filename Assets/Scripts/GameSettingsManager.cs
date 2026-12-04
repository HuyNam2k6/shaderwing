using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Shaderwing
{
    public enum GameLanguage
    {
        Vietnamese = 0,
        English = 1,
        Spanish = 2,
        Chinese = 3,
        Korean = 4,
        Japanese = 5,
        Swiss = 6,
        Swedish = 7,
        German = 8
    }

    public enum GraphicsPreset
    {
        Low = 0,
        Medium = 1,
        High = 2
    }

    /// <summary>
    /// Quản lý Cài Đặt Game (9 ngôn ngữ: Việt, Anh, Tây Ban Nha, Trung, Hàn, Nhật, Thụy Sĩ, Thụy Điển, Đức;
    /// Đồ họa Thấp/Trung bình/Cao; FPS 30/60/90/120; Âm lượng Tổng / BGM / SFX) — tự lưu PlayerPrefs và áp dụng tức thì.
    /// </summary>
    public static class GameSettingsManager
    {
        private const string PrefLang = "Shaderwing_Set_Lang_v2";
        private const string PrefGfx = "Shaderwing_Set_Gfx_v1";
        private const string PrefFps = "Shaderwing_Set_Fps_v1";
        private const string PrefShowFps = "Shaderwing_Set_ShowFps_v1";
        private const string PrefMasterVol = "Shaderwing_Set_MasterVol_v1";
        private const string PrefBgmVol = "Shaderwing_Set_BgmVol_v1";
        private const string PrefSfxVol = "Shaderwing_Set_SfxVol_v1";
        private const string PrefMuted = "Shaderwing_Set_Muted_v1";

        private static bool _initialized;
        private static Font _unicodeUiFont;

        public static readonly GameLanguage[] AllLanguages =
        {
            GameLanguage.English,
            GameLanguage.Vietnamese,
            GameLanguage.Spanish,
            GameLanguage.Chinese,
            GameLanguage.Korean,
            GameLanguage.Japanese,
            GameLanguage.Swiss,
            GameLanguage.Swedish,
            GameLanguage.German
        };

        // Tên hiển thị trong Bảng Chọn Ngôn Ngữ (Tiếng Anh + Tên bản địa rõ ràng)
        public static string GetLanguagePickerLabel(GameLanguage lang)
        {
            switch (lang)
            {
                case GameLanguage.English:    return "English (English)";
                case GameLanguage.Vietnamese: return "Vietnamese (Tiếng Việt)";
                case GameLanguage.Spanish:    return "Spanish (Español)";
                case GameLanguage.Chinese:    return "Chinese (中文)";
                case GameLanguage.Korean:     return "Korean (한국어)";
                case GameLanguage.Japanese:   return "Japanese (日本語)";
                case GameLanguage.Swiss:      return "Swiss (Schweizerdeutsch)";
                case GameLanguage.Swedish:    return "Swedish (Svenska)";
                case GameLanguage.German:     return "German (Deutsch)";
                default:                      return "English";
            }
        }

        public static string GetLanguageShortNative(GameLanguage lang)
        {
            switch (lang)
            {
                case GameLanguage.English:    return "English";
                case GameLanguage.Vietnamese: return "Tiếng Việt";
                case GameLanguage.Spanish:    return "Español";
                case GameLanguage.Chinese:    return "中文";
                case GameLanguage.Korean:     return "한국어";
                case GameLanguage.Japanese:   return "日本語";
                case GameLanguage.Swiss:      return "Schweizerdeutsch";
                case GameLanguage.Swedish:    return "Svenska";
                case GameLanguage.German:     return "Deutsch";
                default:                      return "English";
            }
        }

        public static GameLanguage Language { get; private set; } = GameLanguage.Vietnamese;
        public static GraphicsPreset GraphicsLevel { get; private set; } = GraphicsPreset.High;
        public static int TargetFps { get; private set; } = 60;
        public static bool ShowFpsCounter { get; private set; } = true;
        public static float MasterVolume { get; private set; } = 1.0f;
        public static float BgmVolume { get; private set; } = 0.75f;
        public static float SfxVolume { get; private set; } = 0.90f;
        public static bool IsMuted { get; private set; } = false;

        public static bool IsVietnamese
        {
            get { EnsureInitialized(); return Language == GameLanguage.Vietnamese; }
        }

        public static bool IsEnglish
        {
            get { EnsureInitialized(); return Language != GameLanguage.Vietnamese; }
        }

        public static float EffectiveMasterVolume => IsMuted ? 0f : MasterVolume;
        public static float EffectiveBgmVolume => IsMuted ? 0f : MasterVolume * BgmVolume;
        public static float EffectiveSfxVolume => IsMuted ? 0f : MasterVolume * SfxVolume;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticSettingsState()
        {
            _initialized = false;
            _unicodeUiFont = null;
            _runtimeCache.Clear();
            _cachedLang = GameLanguage.Vietnamese;
        }

        /// <summary>
        /// Kiểm tra xem người chơi đã có dữ liệu tiến độ thực sự từ phiên chơi trước hay chưa
        /// (bỏ qua gói tân thủ tự khởi tạo ở Frame 0 để lần đầu mở game / vừa New Game hiện đúng nút VÀO CHIẾN ĐẤU).
        /// </summary>
        public static bool HasSavedGameProgress()
        {
            if (PlayerPrefs.GetInt("Shaderwing_PlayerLevel_v1", 1) > 1)
                return true;
            if (PlayerPrefs.GetInt("Shaderwing_QNormal_v1", 0) > 0 || PlayerPrefs.GetInt("Shaderwing_QBoss_v1", 0) > 0)
                return true;
            if (PlayerPrefs.HasKey(ScenePortalTransition.PrefActiveHeroClass))
                return true;
            if (long.TryParse(PlayerPrefs.GetString("Shaderwing_PlayerExp_v1", "0"), out long exp) && exp > 0L)
                return true;
            if (long.TryParse(PlayerPrefs.GetString("Shaderwing_SpentPotential64_v5", "0"), out long spent) && spent > 0L)
                return true;
            if (PlayerPrefs.HasKey("Shaderwing_GoldCoins_v1") && PlayerPrefs.GetInt("Shaderwing_GoldCoins_v1", 1500) != 1500)
                return true;
            string questJson = PlayerPrefs.GetString("Shaderwing_QuestProgress_v1", string.Empty);
            if (!string.IsNullOrEmpty(questJson) && (questJson.Contains("\"activeQuestIndex\":1") || !questJson.Contains("\"activeQuestIndex\":0") || !questJson.Contains("\"currentCount\":0")))
                return true;
            return false;
        }

        public static bool ToggleMute()
        {
            SetMuted(!IsMuted);
            return IsMuted;
        }

        /// <summary>
        /// Nạp font hệ thống hỗ trợ đầy đủ tiếng Việt + Latin + Trung / Hàn / Nhật cho IMGUI.
        /// </summary>
        public static Font GetUnicodeUiFont()
        {
            if (_unicodeUiFont == null)
            {
                try
                {
                    // Ưu tiên Segoe UI lên đầu để tránh nạp atlas CJK nặng RAM khi dùng tiếng Việt/Anh, đồng thời gắn HideAndDontSave chống lỗi "Deleting invalid font reference." khi chuyển Scene!
                    _unicodeUiFont = Font.CreateDynamicFontFromOSFont(
                        new[] { "Segoe UI", "Microsoft YaHei UI", "Microsoft YaHei", "Malgun Gothic", "Yu Gothic UI", "Meiryo UI", "Arial" },
                        14);
                    if (_unicodeUiFont != null)
                        _unicodeUiFont.hideFlags = HideFlags.HideAndDontSave;
                }
                catch
                {
                    _unicodeUiFont = null;
                }
            }
            return _unicodeUiFont;
        }

        // Cache dịch để tránh cấp phát chuỗi mỗi frame OnGUI
        private static readonly Dictionary<string, string> _runtimeCache = new Dictionary<string, string>(512);
        private static GameLanguage _cachedLang = GameLanguage.Vietnamese;

        // Từ điển ánh xạ chính xác (key = English) -> [es, zh, ko, ja, ch, sv, de]
        private static readonly Dictionary<string, string[]> ExactDict = new Dictionary<string, string[]>
        {
            // === HEADER, CÀI ĐẶT & HỆ THỐNG ===
            { "⚙  SYSTEM SETTINGS", new[] { "⚙  AJUSTES DEL SISTEMA", "⚙  系统设置", "⚙  시스템 설정", "⚙  システム設定", "⚙  SYSTEM-IISCHTELLIGE", "⚙  SYSTEMINSTÄLLNINGAR", "⚙  SYSTEMEINSTELLUNGEN" } },
            { "⚙ SETTINGS", new[] { "⚙ AJUSTES", "⚙ 设置", "⚙ 설정", "⚙ 設定", "⚙ OPTIONÄ", "⚙ INSTÄLLN.", "⚙ OPTIONEN" } },
            { "Language", new[] { "Idioma", "语言", "언어", "言語", "Schprooch", "Språk", "Sprache" } },
            { "SELECT LANGUAGE", new[] { "SELECCIONAR IDIOMA", "选择语言", "언어 선택", "言語を選択", "SCHPROOCH WÄHLE", "VÄLJ SPRÅK", "SPRACHE WÄHLEN" } },
            { "Graphics", new[] { "Gráficos", "画质", "그래픽", "グラフィック", "Grafik", "Grafik", "Grafik" } },
            { "Low", new[] { "Bajo", "低", "낮음", "低", "Tüüf", "Låg", "Niedrig" } },
            { "Medium", new[] { "Medio", "中", "중간", "中", "Mittel", "Medel", "Mittel" } },
            { "High", new[] { "Alto", "高", "높음", "高", "Höch", "Hög", "Hoch" } },
            { "Target FPS", new[] { "FPS Límite", "帧率上限", "목표 FPS", "目標 FPS", "Ziil-FPS", "Mål-FPS", "Ziel-FPS" } },
            { "Show FPS", new[] { "Mostrar FPS", "显示帧率", "FPS 표시", "FPS 表示", "FPS Aazeige", "Visa FPS", "FPS anzeigen" } },
            { "On", new[] { "Sí", "开", "켜기", "オン", "Aa", "På", "Ein" } },
            { "Off", new[] { "No", "关", "끄기", "オフ", "Uus", "Av", "Aus" } },
            { "Master Volume", new[] { "Volumen General", "总音量", "마스터 볼륨", "マスター音量", "Haupt-Luutstärchi", "Huvudvolym", "Gesamtlautstärke" } },
            { "Music (BGM)", new[] { "Música (BGM)", "背景音乐", "배경음악 (BGM)", "音楽 (BGM)", "Musig (BGM)", "Musik (BGM)", "Musik (BGM)" } },
            { "Sound FX (SFX)", new[] { "Efectos (SFX)", "音效 (SFX)", "효과음 (SFX)", "効果音 (SFX)", "Effäkt (SFX)", "Ljudeffekter", "Soundeffekte" } },
            { "🔇 Muted", new[] { "🔇 Silenciado", "🔇 已静音", "🔇 음소거됨", "🔇 ミュート中", "🔇 Stumm", "🔇 Ljud av", "🔇 Stumm" } },
            { "🔊 Quick Mute", new[] { "🔊 Silenciar", "🔊 一键静音", "🔊 음소거", "🔊 ミュート", "🔊 Stummschalte", "🔊 Stäng av ljud", "🔊 Stummschalten" } },
            { "↺ Reset Defaults", new[] { "↺ Restablecer", "↺ 恢复默认", "↺ 초기화", "↺ 初期化", "↺ Zruggsetze", "↺ Återställ", "↺ Zurücksetzen" } },
            { "✓ Save & Close", new[] { "✓ Guardar y Cerrar", "✓ 保存并关闭", "✓ 저장 및 닫기", "✓ 保存して閉じる", "✓ Speichere", "✓ Spara & Stäng", "✓ Speichern" } },
            { "Back", new[] { "Volver", "返回", "뒤로", "戻る", "Zrugg", "Tillbaka", "Zurück" } },

            // === CHỈ SỐ HUD & TIỀN TỆ ===
            { "HP [SOVEREIGN]", new[] { "HP [SOBERANO]", "生命 [修罗法相]", "HP [수라법상]", "HP [修羅法相]", "HP [HERRSCHER]", "HP [HÄRSKARE]", "HP [HERRSCHER]" } },
            { "HP [DRAGON]", new[] { "HP [DRAGÓN]", "生命 [龙魂]", "HP [용혼]", "HP [龍魂]", "HP [DRACHE]", "HP [DRAKE]", "HP [DRACHE]" } },
            { "Energy", new[] { "Energía", "内力", "내력", "霊力", "Chraft", "Energi", "Energie" } },
            { "ATK", new[] { "ATQ", "攻击", "공격", "攻撃", "Aagriff", "ATK", "ANG" } },
            { "ATK [SOVEREIGN]", new[] { "ATQ [SOBERANO]", "攻击 [法相]", "공격 [법상]", "攻撃 [法相]", "ANG [HERRSCHER]", "ATK [HÄRSKARE]", "ANG [HERRSCHER]" } },
            { "ATK [DOMAIN]", new[] { "ATQ [DOMINIO]", "攻击 [剑域]", "공격 [검역]", "攻撃 [剣域]", "ANG [SCHWÄRT]", "ATK [DOMÄN]", "ANG [KLINGE]" } },
            { "ATK [DRAGON]", new[] { "ATQ [DRAGÓN]", "攻击 [龙魂]", "공격 [용혼]", "攻撃 [龍魂]", "ANG [DRACHE]", "ATK [DRAKE]", "ANG [DRACHE]" } },
            { "DEF", new[] { "DEF", "防御", "방어", "防御", "Vert.", "FÖRS", "VERT" } },
            { "DMG Red", new[] { "Red. Daño", "减伤", "피해감소", "軽減", "Schade-Red.", "Skadered.", "Schadensred." } },
            { "Tenacity", new[] { "Tenacidad", "韧性", "강인함", "強靭", "Uusdure", "Uthållighet", "Zähigkeit" } },
            { "Gold", new[] { "Oro", "金币", "골드", "ゴールド", "Gold", "Guld", "Gold" } },
            { "Gems", new[] { "Gemas", "钻石", "보석", "ダイヤ", "Edelstei", "Ädelstenar", "Juwelen" } },
            { "Events", new[] { "Eventos", "活动", "이벤트", "イベント", "Events", "Händelser", "Ereignisse" } },

            // === NÚT ĐIỀU KHIỂN HUD ===
            { "SPRINT", new[] { "CORRER", "疾跑", "질주", "ダッシュ", "RENNE", "SPRING", "SPRINT" } },
            { "SPRINT\nON", new[] { "CORRER\nON", "疾跑\n开", "질주\nON", "ダッシュ\nON", "RENNE\nAA", "SPRING\nPÅ", "SPRINT\nEIN" } },
            { "JUMP", new[] { "SALTAR", "跳跃", "점프", "ジャンプ", "GUMPE", "HOPPA", "SPRINGEN" } },
            { "PUNCH", new[] { "GOLPE", "拳击", "주먹", "拳撃", "SCHLAG", "SLAG", "SCHLAG" } },
            { "SLASH", new[] { "TAJO", "斩击", "베기", "斬撃", "HIEB", "HUGG", "HIEB" } },
            { "FIRE\nORB", new[] { "ORBE\nFUEGO", "火球", "화염구", "火球", "FÜÜR\nKUGLE", "ELD\nKLOT", "FEUER\nKUGEL" } },
            { "LEFT\nSLASH", new[] { "TAJO\nIZQ.", "左斩", "좌베기", "左斬り", "LINKS\nHIEB", "VÄNSTER\nHUGG", "LINKS\nHIEB" } },
            { "RIGHT\nSLASH", new[] { "TAJO\nDER.", "右斩", "우베기", "右斬り", "RÄCHTS\nHIEB", "HÖGER\nHUGG", "RECHTS\nHIEB" } },
            { "OBSIDIAN\nCLEAVE", new[] { "CORTE\nOSCURO", "黑炎裂地", "흑염참", "黒炎裂地", "SCHWARZ\nFLAMME", "OBSIDIAN\nKLYV", "OBSIDIAN\nSPALT" } },
            { "SPIRIT\nBLADE", new[] { "ESPADA\nESPÍRITU", "飞剑", "비검", "飛剣", "GEISCHT\nKLINGE", "ANDE\nKLINGA", "GEISTER\nKLINGE" } },
            { "DRAGON\nFIRE", new[] { "FUEGO\nDRAGÓN", "龙炎", "용염", "龍炎", "DRACHE\nFÜÜR", "DRAK\nELD", "DRACHEN\nFEUER" } },
            { "BURST", new[] { "ESTALLIDO", "爆发", "폭발", "爆発", "AUSBRUCH", "UTBROTT", "AUSBRUCH" } },
            { "CROSS\nSTUN!", new[] { "CRUZ\nATURDIR!", "十字眩晕!", "십자 기절!", "十字スタン!", "CHRÜZ\nSTUN!", "KORS\nSTUN!", "KREUZ\nSTUN!" } },
            { "CRIMSON\nMETEOR", new[] { "METEORO\nCARMESÍ", "血珠陨石", "혈주 운석", "紅珠隕石", "BLUT\nMETEOR", "BLOD\nMETEOR", "BLUT\nMETEOR" } },
            { "MYRIAD\nSWORDS", new[] { "MIL\nESPADAS", "万剑归宗", "만검귀종", "万剣帰宗", "TUUSIG\nSCHWÄRT", "TUSEN\nSVÄRD", "TAUSEND\nKLINGEN" } },
            { "RIFT\nSEVER!", new[] { "CORTE\nDIMENS.!", "次元斩!", "차원참!", "次元斬!", "RAUM\nSCHNITT!", "RIFT\nHUGG!", "RAUM\nSCHNITT!" } },
            { "DRAGON\nRIDE", new[] { "MONTAR\nDRAGÓN", "御龙飞行", "용 탑승", "龍騎乗", "DRACHE\nRITE", "DRAK\nRITT", "DRACHEN\nRITT" } },
            { "DRAGON\nBREATH!", new[] { "ALIENTO\nDRAGÓN!", "龙息横扫!", "용의 숨결!", "龍息掃射!", "DRACHE\nATEM!", "DRAK\nANDED.!", "DRACHEN\nATEM!" } },
            { "ASURA\nTITAN", new[] { "TITÁN\nASURA", "修罗法相", "수라법상", "修羅法相", "ASURA\nTITAN", "ASURA\nTITAN", "ASURA\nTITAN" } },
            { "BLADE\nDOMAIN", new[] { "DOMINIO\nESPADA", "剑域", "검역", "剣域", "KLINGE\nDOMÄNE", "SVÄRD\nDOMÄN", "KLINGEN\nDOMÄNE" } },
            { "3 DRAGONS", new[] { "3 DRAGONES", "三龙护体", "삼룡소환", "三龍召喚", "3 DRACHE", "3 DRAKAR", "3 DRACHEN" } },
            { "FIRE\nCANNON!", new[] { "DISPARAR\nCAÑÓN!", "发射龙炮!", "용포 발사!", "龍砲発射!", "KANONE\nFÜÜR!", "AVFYRA\nKANON!", "KANONE\nFEUERN!" } },
            { "ABYSSAL\nGRASP", new[] { "GARRA\nABISMAL", "地狱鬼爪", "지옥마수", "地獄魔爪", "ABGRUND\nGRIFF", "AVGUND\nGREPP", "ABGRUND\nGRIFF" } },
            { "5-SHADOW\nSLASH", new[] { "CORTE\n5 SOMBRAS", "五影斩阵", "오영참진", "五影斬陣", "5 SCHATTE\nHIEB", "5 SKUGG\nHUGG", "5 SCHATTEN\nHIEB" } },
            { "DRAGON\nCLAW", new[] { "GARRA\nDRAGÓN", "龙爪裂地", "용조열지", "龍爪裂地", "DRACHE\nCHLAUE", "DRAK\nKLO", "DRACHEN\nKLAUE" } },
            { "CLASS (R)", new[] { "CLASE (R)", "切换职业 (R)", "직업 변경 (R)", "クラス変更 (R)", "KLASS (R)", "KLASS (R)", "KLASSE (R)" } },
            { "TO BOSS (B)", new[] { "AL JEFE (B)", "传送BOSS (B)", "보스 이동 (B)", "ボスへ (B)", "ZUM BOSS (B)", "TILL BOSS (B)", "ZUM BOSS (B)" } },
            { "BAG\n(C)", new[] { "BOLSA\n(C)", "背包\n(C)", "가방\n(C)", "バッグ\n(C)", "TÄSCHE\n(C)", "VÄSKA\n(C)", "TASCHE\n(C)" } },
            { "SKILLS\n(U)", new[] { "HABIL.\n(U)", "技能\n(U)", "스킬\n(U)", "スキル\n(U)", "SKILLS\n(U)", "SKILLS\n(U)", "SKILLS\n(U)" } },
            { "DAWN", new[] { "ALBA", "黎明", "새벽", "夜明け", "MORGE", "GRYNING", "MORGEN" } },
            { "DAY", new[] { "DÍA", "白天", "낮", "昼", "TAG", "DAG", "TAG" } },
            { "SUNSET", new[] { "OCASO", "黄昏", "황혼", "夕暮れ", "AABIG", "SOLNEDG.", "ABEND" } },
            { "NIGHT", new[] { "NOCHE", "夜晚", "밤", "夜", "NACHT", "NATT", "NACHT" } },

            // === BẢNG NÂNG CẤP & TỦ ĐỒ ===
            { "Spirit Essence & Skills", new[] { "Esencia y Habilidades", "灵力与技能", "영력 및 스킬", "霊力とスキル", "Geischt & Skills", "Essens & Färdigheter", "Essenz & Fähigkeiten" } },
            { "Essence", new[] { "Esencia", "灵力", "영력", "霊力", "Essenz", "Essens", "Essenz" } },
            { "Overview", new[] { "Resumen", "总览", "전체", "概要", "Übersicht", "Översikt", "Übersicht" } },
            { "4 Skills", new[] { "4 Habilidades", "四大技能", "4대 스킬", "4スキル", "4 Skills", "4 Färdigh.", "4 Skills" } },
            { "Talents", new[] { "Talentos", "天赋", "특성", "天賦", "Talänt", "Talanger", "Talente" } },
            { "BASE ATTACK", new[] { "ATAQUE BASE", "基础攻击", "기본 공격력", "基礎攻撃力", "BASIS-AAGRIFF", "BASATTACK", "GRUNDANGRIFF" } },
            { "BASE MAX HP", new[] { "HP MÁX. BASE", "基础生命", "기본 최대 HP", "基礎最大HP", "BASIS MAX HP", "BAS MAX HP", "GRUND-MAX-HP" } },
            { "BASE DEFENSE", new[] { "DEFENSA BASE", "基础防御", "기본 방어력", "基礎防御力", "BASIS-VERT.", "BASFÖRSVAR", "GRUNDVERT." } },
            { "BASE ENERGY", new[] { "ENERGÍA BASE", "基础内力", "기본 내력", "基礎霊力", "BASIS-ENERGII", "BASENERGI", "GRUNDENERGIE" } },
            { "Refund Essence", new[] { "Reembolsar", "重置返还", "영력 초기화", "霊力リセット", "Zrugggää", "Återbetala", "Zurücksetzen" } },
            { "✓ MAXED", new[] { "✓ MÁXIMO", "✓ 已满级", "✓ 최대치", "✓ 最大", "✓ MAX", "✓ MAXAD", "✓ MAX" } },
            { "Inventory", new[] { "Inventario", "背包", "인벤토리", "バッグ", "Inventar", "Inventarie", "Inventar" } },
            { "Search items...", new[] { "Buscar objetos...", "搜索物品...", "아이템 검색...", "アイテム検索...", "Sueche...", "Sök föremål...", "Suchen..." } },
            { "Owned", new[] { "Obtenidos", "已拥有", "보유중", "所持数", "Im Bsitz", "Ägda", "Besitzt" } },
            { "Clear", new[] { "Limpiar", "清除", "해제", "解除", "Löösche", "Rensa", "Leeren" } },
            { "Sort", new[] { "Ordenar", "整理", "정렬", "整理", "Sortiere", "Sortera", "Sortieren" } },
            { "Equipped", new[] { "Equipado", "已装备", "장착중", "装備中", "Aagleit", "Utrustad", "Ausgerüstet" } },
            { "Active", new[] { "Activo", "使用中", "활성화", "使用中", "Aktiv", "Aktiv", "Aktiv" } },
            { "CHARACTER STATS", new[] { "ESTADÍSTICAS", "角色属性", "캐릭터 능력치", "ステータス", "CHARAKTER-WÄRT", "KARAKTÄRSSTATS", "CHARAKTERWERTE" } },
            { "Crit Rate", new[] { "Prob. Crítico", "暴击率", "치명타 확률", "会心率", "Krit-Chance", "Krit-Chans", "Krit-Chance" } },
            { "Crit DMG", new[] { "Daño Crítico", "暴击伤害", "치명타 피해", "会心ダメージ", "Krit-Schade", "Krit-Skada", "Krit-Schaden" } },
            { "Asura Gauntlets", new[] { "Guanteletes Asura", "修罗战拳", "수라 건틀릿", "修羅の籠手", "Asura-Händsche", "Asura-Handskar", "Asura-Handschuhe" } },
            { "Sprint", new[] { "Correr", "疾跑", "질주", "ダッシュ", "Renne", "Springa", "Sprinten" } },
            { "SWITCHED TO", new[] { "CAMBIADO A", "已切换至", "직업 변경", "クラス変更", "GWÄCHSLET ZU", "BYTTE TILL", "GEWECHSELT ZU" } },
            { "Blade Saint", new[] { "Santo de Espada", "剑圣", "검성", "剣聖", "Schwärt-Heilige", "Svärdshelgon", "Klingenheiliger" } },
            { "Dragonkin", new[] { "Dracónido", "龙族", "용족", "龍族", "Drachebluet", "Drakblod", "Drachenblut" } },
            { "Asura", new[] { "Asura", "修罗", "수라", "修羅", "Asura", "Asura", "Asura" } },
            { "ASURA CLASS (Fist & Sovereign)", new[] { "CLASE ASURA (Puño y Soberano)", "修罗职业（拳法与法相）", "수라 클래스 (권법 및 법상)", "修羅クラス（拳法・法相）", "ASURA-KLASS (Fuuscht & Titan)", "ASURA-KLASS (Näve & Titan)", "ASURA-KLASSE (Faust & Titan)" } },
            { "BLADE SAINT CLASS (Spirit Swords)", new[] { "CLASE SANTO DE ESPADA (Espadas)", "剑圣职业（御剑飞仙）", "검성 클래스 (어검 비검)", "剣聖クラス（御剣・飛剣）", "KLINGE-KLASS (Geischterschwärt)", "SVÄRDSKLASS (Andeklingor)", "KLINGEN-KLASSE (Geisterklingen)" } },
            { "DRAGONKIN CLASS (Dragonfire)", new[] { "CLASE DRACÓNIDO (Fuego Dragón)", "龙族职业（烈焰龙魂）", "용족 클래스 (화염 용혼)", "龍族クラス（龍炎・龍魂）", "DRACHE-KLASS (Drachefüür)", "DRAKKLASS (Drakeld)", "DRACHEN-KLASSE (Drachenfeuer)" } },

            // === MAIN MENU, TỬ VONG / HỒI SINH & CHUYỂN CẢNH ===
            { "PLAY", new[] { "JUGAR", "开始战斗", "전투 시작", "戦闘開始", "SPILE", "SPELA", "SPIELEN" } },
            { "CONTINUE", new[] { "CONTINUAR", "继续征程", "계속하기", "つづきから", "WIITERSPILE", "FORTSÄTT", "FORTSETZEN" } },
            { "AUDIO & GRAPHICS SETTINGS", new[] { "AJUSTES DE AUDIO Y GRÁFICOS", "音效与画质设置", "오디오 및 그래픽 설정", "音声・グラフィック設定", "AUDIO- & GRAFIK-OPTIONÄ", "LJUD- & GRAFIKINSTÄLLN.", "AUDIO- & GRAFIKOPTIONEN" } },
            { "NEW GAME (RESET PROGRESS)", new[] { "NUEVA PARTIDA (REINICIAR)", "重置进度（新游戏）", "진행도 초기화 (새 게임)", "進行状況リセット（新規）", "NEUS SPIL (ZRUGGSETZE)", "NYTT SPEL (ÅTERSTÄLL)", "NEUES SPIEL (ZURÜCKSETZEN)" } },
            { "CONFIRM RESET PROGRESS?", new[] { "¿CONFIRMAR REINICIO?", "确认重置所有进度？", "모든 진행도를 초기화할까요?", "進行状況をリセットしますか？", "FORTSCHRITT WÜRKLI LÖÖSCHE?", "ÅTERSTÄLL ALLA FRAMSTEG?", "FORTSCHRITT ZURÜCKSETZEN?" } },
            { "CONFIRM RESET", new[] { "CONFIRMAR", "确认重置", "초기화 확인", "リセット確定", "LÖÖSCHE", "BEKRÄFTA", "BESTÄTIGEN" } },
            { "CANCEL", new[] { "CANCELAR", "取消", "취소", "キャンセル", "ABBRÄCHE", "AVBRYT", "ABBRECHEN" } },
            { "FALLEN IN BATTLE", new[] { "CAÍDO EN BATALLA", "重伤倒地", "전투 불능", "戦闘不能", "IM KAMPF GFALLE", "FALLEN I STRID", "IM KAMPF GEFALLEN" } },
            { "RESPAWN NOW", new[] { "REAPARECER AHORA", "立即复活", "즉시 부활", "今すぐ復活", "JETZT WIEDERBELÄBE", "ÅTERUPPSTÅ NU", "SOFORT WIEDERBELEBEN" } },
            { "QUICK AUDIO MIXER", new[] { "MEZCLADOR DE AUDIO", "快捷音量调节", "빠른 오디오 믹서", "クイック音量設定", "SCHNÄLL-AUDIO", "SNABBLJUD", "SCHNELL-AUDIO" } },
            { "COMBAT TIP", new[] { "CONSEJO DE COMBATE", "战斗秘诀", "전투 팁", "戦闘のコツ", "KAMPF-TIPP", "STRIDSTIPS", "KAMPFTIPP" } }
        };

        // Từ khóa thay thế nhanh cho các chuỗi động (có số/tên chiêu)
        private static readonly (string en, string[] tr)[] DynamicTokens =
        {
            ("SPIRIT ESSENCE", new[] { "ESENCIA", "灵力", "영력", "霊力", "ESSENZ", "ESSENS", "ESSENZ" }),
            ("BASE STATS", new[] { "ESTADÍSTICAS BASE", "基础属性", "기본 능력치", "基礎ステータス", "BASIS-WÄRT", "BASSTATS", "GRUNDWERTE" }),
            ("SCALING COST", new[] { "COSTE PROGRESIVO", "递增消耗", "단계별 비용", "段階コスト", "STIGENDI CHÖSCHTE", "STIGANDE KOSTNAD", "STEIGENDE KOSTEN" }),
            ("COMBAT SKILLS", new[] { "HABILIDADES DE COMBATE", "战斗技能", "전투 스킬", "戦闘スキル", "KAMPF-SKILLS", "STRIDSFÄRDIGHETER", "KAMPFFÄHIGKEITEN" }),
            ("ALL 4", new[] { "LAS 4", "四大", "4대", "全4", "ALLI 4", "ALLA 4", "ALLE 4" }),
            ("NOT ENOUGH ENERGY", new[] { "ENERGÍA INSUFICIENTE", "内力不足", "내력 부족", "霊力不足", "Z'WENIG ENERGII", "OTILLRÄCKLIG ENERGI", "NICHT GENUG ENERGIE" }),
            ("Skill Power", new[] { "Poder", "技能威力", "스킬 위력", "スキル威力", "Skill-Chraft", "Färdighetskraft", "Skill-Kraft" }),
            ("Ultimate Power", new[] { "Poder Def.", "绝技威力", "궁극기 위력", "奥義威力", "Ulti-Chraft", "Ultimat Kraft", "Ulti-Kraft" }),
            ("Current Max", new[] { "Máx. Actual", "当前上限", "현재 최대", "現在最大", "Aktuell Max", "Nuvarande Max", "Aktuell Max" }),
            ("Current", new[] { "Actual", "当前", "현재", "現在", "Aktuell", "Nuvarande", "Aktuell" }),
            ("Base", new[] { "Base", "基础", "기본", "基礎", "Basis", "Bas", "Basis" }),
            ("Regen", new[] { "Regen", "回复", "회복", "回復", "Regen", "Återh.", "Regen" }),
            ("Need ", new[] { "Faltan ", "需要 ", "필요 ", "必要 ", "Brucht ", "Kräver ", "Benötigt " }),
            ("Lv ", new[] { "Nv ", "等级 ", "레벨 ", "Lv ", "Stufe ", "Nivå ", "Stufe " }),
            ("SE", new[] { "ES", "灵力", "영력", "霊力", "ES", "ES", "ES" }),
            ("DMG", new[] { "DAÑO", "伤害", "피해", "ダメージ", "SCHADE", "SKADA", "SCHADEN" }),
            ("SKILL 1", new[] { "HABILIDAD 1", "技能 1", "스킬 1", "スキル 1", "SKILL 1", "FÄRDIGHET 1", "FÄHIGKEIT 1" }),
            ("SKILL 2", new[] { "HABILIDAD 2", "技能 2", "스킬 2", "スキル 2", "SKILL 2", "FÄRDIGHET 2", "FÄHIGKEIT 2" }),
            ("SKILL 3", new[] { "HABILIDAD 3", "技能 3", "스킬 3", "スキル 3", "SKILL 3", "FÄRDIGHET 3", "FÄHIGKEIT 3" }),
            ("SKILL 4", new[] { "HABILIDAD 4", "技能 4", "스킬 4", "スキル 4", "SKILL 4", "FÄRDIGHET 4", "FÄHIGKEIT 4" }),
            ("PASSIVE", new[] { "PASIVA", "被动", "패시브", "パッシブ", "PASSIV", "PASSIV", "PASSIV" }),
            ("TALENT", new[] { "TALENTO", "天赋", "특성", "天賦", "TALÄNT", "TALANG", "TALENT" }),
            ("UPGRADED", new[] { "MEJORADO", "已升级", "강화 완료", "強化完了", "UFGWÄRTET", "UPPGRADERAD", "VERBESSERT" }),
            ("QUICK", new[] { "RÁPIDO", "快速升级", "빠른 강화", "一括強化", "SCHNÄLL", "SNABB", "SCHNELL" }),
            ("COOLDOWN", new[] { "ENFRIAMIENTO", "冷却中", "재사용 대기", "クールダウン", "ABKÜHLZIIT", "NEDKYLNING", "ABKLINGZEIT" }),
            ("STUNNED!", new[] { "¡ATURDIDO!", "眩晕中!", "기절!", "スタン!", "BETÄUBT!", "BEDÖVAD!", "BETÄUBT!" }),
            ("BURNING", new[] { "QUEMANDO", "灼烧", "화상", "燃焼", "BRÄNNT", "BRINNER", "BRENNT" }),
            ("SWORD MARK", new[] { "MARCA ESPADA", "剑印", "검인", "剣印", "SCHWÄRT-ZEICHE", "SVÄRDSMÄRKE", "KLINGENMAL" }),
            ("CRIMSON DRAGON LORD", new[] { "SEÑOR DRAGÓN CARMESÍ", "赤炎龙王", "적염용왕", "赤炎龍王", "ROTE DRACHEFÜRSCHT", "KARMINRÖD DRAKHERRE", "PURPURDRACHENFÜRST" }),
            ("IRONCLAD BONE KING", new[] { "REY HUESO ACORAZADO", "铁甲骨王", "철갑골왕", "鉄甲骨王", "IISÄ-CHNOCHEKÖNIG", "JÄRNBENKUNG", "EISENKNOCHENKÖNIG" }),
            ("THUNDER HORN EMPEROR", new[] { "EMPERADOR TRUENO", "独角雷帝", "독각뇌제", "独角雷帝", "DONNER-KAISER", "ÅSKKEJSARE", "DONNERKAISER" }),
            ("INFERNO FLORA QUEEN", new[] { "REINA FLORA INFERNAL", "火花女王", "화화여왕", "火花女王", "FÜÜRBLUEME-KÖNIGIN", "ELDFLORADROTTNING", "FEUERBLÜTENKÖNIGIN" }),
            ("CENTER — Sakura Plaza", new[] { "CENTRO — Plaza Sakura", "中心 — 樱花广场", "중앙 — 벚꽃 광장", "中央 — 桜広場", "ZÄNTRUM — Sakura-Platz", "CENTRUM — Sakuratorget", "ZENTRUM — Sakuraplatz" }),
            ("WEST FOREST", new[] { "BOSQUE OESTE", "西部密林", "서부 숲", "西の森", "WÄSCHTWALD", "VÄSTRA SKOGEN", "WESTWALD" }),
            ("LAKE & RIVERS", new[] { "LAGO Y RÍOS", "湖泊与河流", "호수와 강", "湖と川", "SEE & FLÜSS", "SJÖ & FLODER", "SEE & FLÜSSE" }),
            ("RED MESA", new[] { "MESETA ROJA", "红土荒原", "붉은 고원", "赤土台地", "ROTI HÖCHI", "RÖDA PLATÅN", "ROTE HÖHE" }),
            ("SNOW PEAKS", new[] { "PICOS NEVADOS", "雪山龙窟", "설산 용굴", "雪山・龍の洞窟", "SCHNEEBÄRG", "SNÖTOPPAR", "SCHNEEGIPFEL" }),
            ("NORTHEAST HIGHLAND", new[] { "ALTIPLANO NORESTE", "东北高原", "북동 고원", "北東高原", "NORDOST-HOCHLAND", "NORDÖSTRA HÖGLANDET", "NORDOST-HOCHLAND" }),
            ("SHADERWING CONTINENT", new[] { "CONTINENTE SHADERWING", "光翼大陆", "셰이더윙 대륙", "シェーダーウィング大陸", "SHADERWING-KONTINÄNT", "SHADERWING-KONTINENTEN", "SHADERWING-KONTINENT" })
        };

        /// <summary>
        /// Trả về chuỗi đúng theo 1 trong 9 ngôn ngữ đang chọn (tự động dịch & cache siêu nhanh).
        /// </summary>
        public static string L(string vi, string en)
        {
            EnsureInitialized();
            if (Language == GameLanguage.Vietnamese) return vi;
            if (Language == GameLanguage.English || string.IsNullOrEmpty(en)) return en;

            if (_cachedLang != Language)
            {
                _runtimeCache.Clear();
                _cachedLang = Language;
            }

            if (_runtimeCache.TryGetValue(en, out string cached))
                return cached;

            int langIdx = (int)Language - 2; // 0=es, 1=zh, 2=ko, 3=ja, 4=ch, 5=sv, 6=de
            if (langIdx < 0 || langIdx > 6) return en;

            string result;
            if (ExactDict.TryGetValue(en, out string[] arr) && langIdx < arr.Length)
            {
                result = arr[langIdx];
            }
            else
            {
                result = en;
                for (int i = 0; i < DynamicTokens.Length; i++)
                {
                    if (result.Contains(DynamicTokens[i].en))
                        result = result.Replace(DynamicTokens[i].en, DynamicTokens[i].tr[langIdx]);
                }
            }

            if (_runtimeCache.Count > 1024) _runtimeCache.Clear();
            _runtimeCache[en] = result;
            return result;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AutoInit()
        {
            _initialized = false;
            EnsureInitialized();
        }

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            Language = (GameLanguage)Mathf.Clamp(PlayerPrefs.GetInt(PrefLang, 0), 0, 8);
            GraphicsLevel = (GraphicsPreset)Mathf.Clamp(PlayerPrefs.GetInt(PrefGfx, 2), 0, 2);
            TargetFps = PlayerPrefs.GetInt(PrefFps, 60);
            if (TargetFps != 30 && TargetFps != 60 && TargetFps != 90 && TargetFps != 120)
                TargetFps = 60;
            ShowFpsCounter = PlayerPrefs.GetInt(PrefShowFps, 1) == 1;
            MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMasterVol, 1.0f));
            BgmVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefBgmVol, 0.75f));
            SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfxVol, 0.90f));
            IsMuted = PlayerPrefs.GetInt(PrefMuted, 0) == 1;

            ApplyGraphics();
            ApplyFps();
            ApplyAudio();
        }

        public static void SetLanguage(GameLanguage lang)
        {
            EnsureInitialized();
            if (Language == lang) return;
            Language = lang;
            _runtimeCache.Clear();
            _cachedLang = lang;
            PlayerPrefs.SetInt(PrefLang, (int)Language);
            PlayerPrefs.Save();
        }

        public static void SetGraphicsPreset(GraphicsPreset preset)
        {
            EnsureInitialized();
            GraphicsLevel = preset;
            PlayerPrefs.SetInt(PrefGfx, (int)GraphicsLevel);
            PlayerPrefs.Save();
            ApplyGraphics();
        }

        public static void SetTargetFps(int fps)
        {
            EnsureInitialized();
            TargetFps = fps;
            PlayerPrefs.SetInt(PrefFps, TargetFps);
            PlayerPrefs.Save();
            ApplyFps();
        }

        public static void SetShowFpsCounter(bool show)
        {
            EnsureInitialized();
            ShowFpsCounter = show;
            PlayerPrefs.SetInt(PrefShowFps, show ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void SetMasterVolume(float vol)
        {
            SetMasterVolumeRealtime(vol, true);
        }

        public static void SetMasterVolumeRealtime(float vol, bool flushToDisk)
        {
            EnsureInitialized();
            float clamped = Mathf.Clamp01(vol);
            bool unmute = clamped > 0.001f && IsMuted;
            if (Mathf.Abs(MasterVolume - clamped) < 0.0005f && !unmute) return;

            MasterVolume = clamped;
            if (unmute) IsMuted = false;
            PlayerPrefs.SetFloat(PrefMasterVol, MasterVolume);
            PlayerPrefs.SetInt(PrefMuted, IsMuted ? 1 : 0);
            if (flushToDisk) PlayerPrefs.Save();
            ApplyAudio();
        }

        public static void SetBgmVolume(float vol)
        {
            SetBgmVolumeRealtime(vol, true);
        }

        public static void SetBgmVolumeRealtime(float vol, bool flushToDisk)
        {
            EnsureInitialized();
            float clamped = Mathf.Clamp01(vol);
            if (Mathf.Abs(BgmVolume - clamped) < 0.0005f) return;

            BgmVolume = clamped;
            PlayerPrefs.SetFloat(PrefBgmVol, BgmVolume);
            if (flushToDisk) PlayerPrefs.Save();
            ApplyAudio();
        }

        public static void SetSfxVolume(float vol)
        {
            SetSfxVolumeRealtime(vol, true);
        }

        public static void SetSfxVolumeRealtime(float vol, bool flushToDisk)
        {
            EnsureInitialized();
            float clamped = Mathf.Clamp01(vol);
            if (Mathf.Abs(SfxVolume - clamped) < 0.0005f) return;

            SfxVolume = clamped;
            PlayerPrefs.SetFloat(PrefSfxVol, SfxVolume);
            if (flushToDisk) PlayerPrefs.Save();
            ApplyAudio();
        }

        public static void FlushAudioPrefs()
        {
            PlayerPrefs.Save();
        }

        public static void SetMuted(bool muted)
        {
            EnsureInitialized();
            if (IsMuted == muted) return;
            IsMuted = muted;
            PlayerPrefs.SetInt(PrefMuted, IsMuted ? 1 : 0);
            PlayerPrefs.Save();
            ApplyAudio();
        }

        public static void ResetToDefaults()
        {
            EnsureInitialized();
            GraphicsLevel = GraphicsPreset.High;
            TargetFps = 60;
            ShowFpsCounter = true;
            MasterVolume = 1.0f;
            BgmVolume = 0.75f;
            SfxVolume = 0.90f;
            IsMuted = false;

            PlayerPrefs.SetInt(PrefGfx, (int)GraphicsLevel);
            PlayerPrefs.SetInt(PrefFps, TargetFps);
            PlayerPrefs.SetInt(PrefShowFps, 1);
            PlayerPrefs.SetFloat(PrefMasterVol, MasterVolume);
            PlayerPrefs.SetFloat(PrefBgmVol, BgmVolume);
            PlayerPrefs.SetFloat(PrefSfxVol, SfxVolume);
            PlayerPrefs.SetInt(PrefMuted, 0);
            PlayerPrefs.Save();

            ApplyGraphics();
            ApplyFps();
            ApplyAudio();
        }

        private static void ApplyGraphics()
        {
            int qCount = QualitySettings.names != null ? QualitySettings.names.Length : 0;
            if (qCount > 0)
            {
                int qIdx = GraphicsLevel == GraphicsPreset.Low ? 0
                         : GraphicsLevel == GraphicsPreset.Medium ? Mathf.Clamp(qCount / 2, 0, qCount - 1)
                         : qCount - 1;
                QualitySettings.SetQualityLevel(qIdx, true);
            }

            switch (GraphicsLevel)
            {
                case GraphicsPreset.Low:
                    QualitySettings.shadows = UnityEngine.ShadowQuality.Disable;
                    QualitySettings.shadowDistance = 0f;
                    QualitySettings.lodBias = 0.75f;
                    QualitySettings.antiAliasing = 0;
                    break;
                case GraphicsPreset.Medium:
                    QualitySettings.shadows = UnityEngine.ShadowQuality.HardOnly;
                    QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Medium;
                    QualitySettings.shadowDistance = 46f;
                    QualitySettings.lodBias = 1.0f;
                    QualitySettings.antiAliasing = 0;
                    break;
                default:
                    QualitySettings.shadows = UnityEngine.ShadowQuality.All;
                    QualitySettings.shadowResolution = UnityEngine.ShadowResolution.High;
                    QualitySettings.shadowDistance = 68f;
                    QualitySettings.lodBias = 1.15f;
                    QualitySettings.antiAliasing = 2;
                    break;
            }

            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.renderScale = GraphicsLevel == GraphicsPreset.Low ? 0.75f
                                : GraphicsLevel == GraphicsPreset.Medium ? 0.90f
                                : 1.0f;
                urp.shadowDistance = GraphicsLevel == GraphicsPreset.Low ? 0f
                                   : GraphicsLevel == GraphicsPreset.Medium ? 46f
                                   : 68f;
                urp.msaaSampleCount = GraphicsLevel == GraphicsPreset.Low ? 1
                                    : GraphicsLevel == GraphicsPreset.Medium ? 1
                                    : 2;
            }
        }

        private static void ApplyFps()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = TargetFps;
        }

        private static void ApplyAudio()
        {
            AudioListener.volume = IsMuted ? 0f : MasterVolume;
            AudioListener.pause = false;
        }
    }
}
