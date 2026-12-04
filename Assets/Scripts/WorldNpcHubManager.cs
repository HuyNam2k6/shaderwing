using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Shaderwing.Procedural;

namespace Shaderwing
{
    public enum WorldNpcKind
    {
        None = 0,
        SakuraMerchant = 1,   // Dưới gốc Cây Anh Đào — Mua & Bán vật phẩm
        SkillMaster = 2,      // Hang Núi Tuyết (Bắc – Tây Bắc) — Nâng cấp Kỹ năng, Chỉ số & Cảnh Giới
        DragonBlacksmith = 3, // Hang Đá Lửa (Đông Nam) — Nâng cấp Sao & Chế tạo Trang bị
        Map2Portal = 4,       // Cổng Dịch Chuyển Map 1 <-> Map 2
        Map3Portal = 5        // Cổng Dịch Chuyển sang Map 3 (Băng Tinh Cổ Thành — đặt tại Đảo Pha Lê Băng Đông Bắc Map 2)
    }

    /// <summary>
    /// Quản lý 3 NPC 3D Procedural cố định tại 3 địa danh biểu tượng trên Đảo Bay:
    /// 1. Thương Nhân Anh Đào (Dưới gốc Cây Anh Đào — Mua & Bán)
    /// 2. Sư Phụ Võ Đạo (Hang Núi Tuyết Tây Bắc — Nâng cấp Kỹ năng & Đột phá Cảnh Giới)
    /// 3. Thợ Rèn Long Hỏa (Hang Đá Lửa Đông Nam — Nâng cấp Sao & Chế tạo Trang bị)
    /// </summary>
    public class WorldNpcHubManager : MonoBehaviour
    {
        public static WorldNpcHubManager Instance { get; private set; }

        // Tọa độ grid chuẩn của 3 NPC & Cổng Dịch Chuyển — đặt Cổng ngay cạnh Quảng Trường Trung Tâm để vào game là thấy ngay lập tức!
        public static Vector3 MerchantBasePos => ProceduralSkyIslandMap.IsVolcanicMap2
            ? GridToWorld(-10f, 6f, -18f) : GridToWorld(4f, 3f, -4f);
        public static Vector3 SkillMasterBasePos => ProceduralSkyIslandMap.IsVolcanicMap2
            ? GridToWorld(0f, 6f, -14f) : GridToWorld(-49f, 7f, 54f);
        public static Vector3 BlacksmithBasePos => ProceduralSkyIslandMap.IsVolcanicMap2
            ? GridToWorld(10f, 6f, -18f) : GridToWorld(67f, 5f, -39f);
        public static Vector3 Map2PortalBasePos => ProceduralSkyIslandMap.IsVolcanicMap2
            ? GridToWorld(16f, 6f, -14f)  // Trên Map 2 (Ngay Quảng Trường Trung Tâm cạnh 3 NPC): Cổng Cổ Ngữ Quay Về Map 1
            : GridToWorld(11f, 3f, -10f); // Trên Map 1 (Ngay Rìa Đông Nam Quảng Trường Anh Đào): Cổng Lớn Sang Map 2
        public static Vector3 Map3PortalBasePos => GridToWorld(70f, 9f, 66f); // Trên Map 2 (Đảo Pha Lê Băng Đông Bắc): Cổng 2 — Đi sang Map 3

        private static Vector3 GridToWorld(float gx, float gy, float gz)
        {
            var map = ProceduralSkyIslandMap.ActiveInstance ?? FindAnyObjectByType<ProceduralSkyIslandMap>();
            float cellXZ = map != null ? map.cellSizeXZ : 4.0f;
            float cellY = map != null ? map.cellSizeY : 1.0f;
            Vector3 origin = map != null ? map.transform.position : Vector3.zero;
            return origin + new Vector3(gx * cellXZ, gy * cellY, gz * cellXZ);
        }

        public const float InteractRadius = 7.5f;
        private const string ContainerName = "__WorldNpcHub";

        private MultiClassPlayerController _player;
        private PlayerStats _stats;
        private Transform _npcRoot;

        private struct NpcRuntime
        {
            public WorldNpcKind Kind;
            public Transform Root;
            public Transform BodyVisual;
            public Transform AuraRing;
            public Transform ToolPivot;
            public Vector3 WorldPos;
            public Color ThemeColor;
        }

        private readonly List<NpcRuntime> _npcs = new List<NpcRuntime>();
        private readonly List<RedItemInstance> _reusableSellList = new List<RedItemInstance>(128);
        private WorldNpcKind _nearbyNpc = WorldNpcKind.None;
        private WorldNpcKind _activePanelNpc = WorldNpcKind.None;
        private int _merchantTab = 0;   // 0 = Vật Phẩm, 1 = Rương Đặc Biệt, 2 = Bán Đồ (Chưa Mặc)
        private int _merchantSelectedIndex = 0;
        private int _blacksmithTab = 0; // 0 = Cường Hóa (+1..+15), 1 = Nâng Cấp Sao, 2 = Chế Tạo Đồ Đỏ
        private int _blacksmithSelectedIndex = 0;
        private float _forgePulseTimer = 0f;
        private bool _lastForgeSuccess = false;
        private Vector2 _panelScrollPos = Vector2.zero;

        private string _toastMessage = "";
        private float _toastTimer = 0f;
        private Color _toastColor = new Color(1.0f, 0.88f, 0.36f);

        private Rect _interactBtnRect;
        private bool _interactBtnVisible;
        private Rect _activeWindowRect;

        private Texture2D _roundRectTex;
        private Texture2D _circleTex;
        private Texture2D _pillTex;
        private Texture2D _panelGradTex;
        private Texture2D _goldGlowTex;
        private Texture2D _selectedCardTex;
        private Texture2D _glossyBluePillTex;
        private Texture2D _glossyGoldPillTex;
        private Texture2D _glossyDarkPillTex;
        private Texture2D _glossyRedCloseTex;
        private Texture2D _woodBannerTex;
        private Texture2D _purpleIconBoxTex;
        private Texture2D _forgedIronPanelTex;
        private Texture2D _forgedAnvilSubTex;
        private Texture2D _forgedBronzeBtnTex;
        private Texture2D _forgedJadeBtnTex;
        private Texture2D _forgedCobaltBtnTex;
        private Texture2D _forgedSteelRowTex;
        private Texture2D _shopFrameTex;
        private Texture2D _shopHeartIcon;
        private Texture2D _shopStarIcon;
        private Texture2D _shopBoltIcon;
        private Texture2D _shopCartIcon;
        private GUIStyle _titleStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _btnStyle;
        private GUIStyle _badgeStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        public static bool IsAnyNpcPanelOpen => Instance != null && Instance._activePanelNpc != WorldNpcKind.None;

        public static void EnsureInitialized(MultiClassPlayerController player, PlayerStats stats)
        {
            if (Instance != null)
            {
                Instance._player = player;
                Instance._stats = stats;
                return;
            }

            var existing = FindAnyObjectByType<WorldNpcHubManager>();
            if (existing != null)
            {
                Instance = existing;
                Instance._player = player;
                Instance._stats = stats;
                return;
            }

            var go = new GameObject("__WorldNpcHubManager");
            var mgr = go.AddComponent<WorldNpcHubManager>();
            mgr._player = player;
            mgr._stats = stats;
        }

        public static void ShowNpcDirectionToast(WorldNpcKind targetNpc, string customPrefix = null)
        {
            if (Instance == null) return;
            Vector3 targetPos = Instance.GetNpcWorldPos(targetNpc);
            string distTxt = "";
            if (Instance._player != null)
            {
                float d = Vector3.Distance(Instance._player.transform.position, targetPos);
                distTxt = $" ({Mathf.RoundToInt(d)}m)";
            }

            string npcInfo = targetNpc switch
            {
                WorldNpcKind.SakuraMerchant => L(
                    $"Hãy đến gặp Thương Nhân dưới gốc Cây Anh Đào{distTxt} để Mua / Bán vật phẩm!",
                    $"Visit the Sakura Merchant under the Cherry Blossom Tree{distTxt} to Buy / Sell!"),
                WorldNpcKind.SkillMaster => L(
                    $"Hãy đến Hang Núi Tuyết (Tây Bắc){distTxt} gặp Sư Phụ Võ Đạo để nâng cấp Kỹ Năng!",
                    $"Visit the Skill Master in the North-West Snow Cave{distTxt} to upgrade Skills!"),
                WorldNpcKind.DragonBlacksmith => L(
                    $"Hãy đến Hang Đá Lửa (Đông Nam){distTxt} gặp Thợ Rèn Long Hỏa để Nâng cấp / Chế tạo Trang bị!",
                    $"Visit the Dragon Blacksmith in the South-East Fire Cave{distTxt} to Upgrade / Craft Gear!"),
                _ => ""
            };

            string msg = string.IsNullOrEmpty(customPrefix) ? npcInfo : $"{customPrefix} — {npcInfo}";
            Color col = targetNpc == WorldNpcKind.SkillMaster
                ? new Color(0.55f, 0.90f, 1.0f)
                : (targetNpc == WorldNpcKind.DragonBlacksmith ? new Color(1.0f, 0.68f, 0.32f) : new Color(1.0f, 0.72f, 0.88f));
            Instance.ShowToast(msg, col, 4.2f);
        }

        public static bool IsPointOverNpcUi(Vector2 guiPos)
        {
            if (Instance == null) return false;
            if (Instance._activePanelNpc != WorldNpcKind.None) return true;
            if (Instance._interactBtnVisible && Instance._interactBtnRect.Contains(guiPos)) return true;
            return false;
        }

        public static void CloseAllNpcPanels()
        {
            if (Instance != null)
                Instance._activePanelNpc = WorldNpcKind.None;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            if (_player == null) _player = FindAnyObjectByType<MultiClassPlayerController>();
            if (_stats == null) _stats = FindAnyObjectByType<PlayerStats>();
            BuildAllNpcs();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_roundRectTex != null) Destroy(_roundRectTex);
            if (_circleTex != null) Destroy(_circleTex);
            if (_pillTex != null) Destroy(_pillTex);
            if (_panelGradTex != null) Destroy(_panelGradTex);
            if (_goldGlowTex != null) Destroy(_goldGlowTex);
            if (_selectedCardTex != null) Destroy(_selectedCardTex);
            if (_glossyBluePillTex != null) Destroy(_glossyBluePillTex);
            if (_glossyGoldPillTex != null) Destroy(_glossyGoldPillTex);
            if (_glossyDarkPillTex != null) Destroy(_glossyDarkPillTex);
            if (_glossyRedCloseTex != null) Destroy(_glossyRedCloseTex);
            if (_woodBannerTex != null) Destroy(_woodBannerTex);
            if (_purpleIconBoxTex != null) Destroy(_purpleIconBoxTex);
            if (_forgedIronPanelTex != null) Destroy(_forgedIronPanelTex);
            if (_forgedAnvilSubTex != null) Destroy(_forgedAnvilSubTex);
            if (_forgedBronzeBtnTex != null) Destroy(_forgedBronzeBtnTex);
            if (_forgedJadeBtnTex != null) Destroy(_forgedJadeBtnTex);
            if (_forgedCobaltBtnTex != null) Destroy(_forgedCobaltBtnTex);
            if (_forgedSteelRowTex != null) Destroy(_forgedSteelRowTex);
        }

        private Vector3 GetNpcWorldPos(WorldNpcKind kind)
        {
            for (int i = 0; i < _npcs.Count; i++)
                if (_npcs[i].Kind == kind) return _npcs[i].WorldPos;

            return kind switch
            {
                WorldNpcKind.SakuraMerchant => MerchantBasePos,
                WorldNpcKind.SkillMaster => SkillMasterBasePos,
                WorldNpcKind.DragonBlacksmith => BlacksmithBasePos,
                _ => Vector3.zero
            };
        }

        private float SampleSafeGroundY(Vector3 pos, float fallbackY, bool insideCave)
        {
            // Nếu đứng trong hang, chỉ bắn ray từ độ cao thấp (+4.5m) để không bắt nhầm lên nóc núi!
            float rayStartOffset = insideCave ? 4.5f : 35f;
            float rayDist = insideCave ? 12f : 70f;
            Vector3 origin = new Vector3(pos.x, fallbackY + rayStartOffset, pos.z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, rayDist))
            {
                if (!insideCave || Mathf.Abs(hit.point.y - fallbackY) <= 5.5f)
                    return hit.point.y;
            }
            return fallbackY;
        }

        private void BuildAllNpcs()
        {
            if (_npcRoot != null)
            {
                Destroy(_npcRoot.gameObject);
                _npcRoot = null;
            }
            _npcs.Clear();

            var container = new GameObject(ContainerName);
            container.hideFlags = HideFlags.DontSave;
            container.transform.SetParent(transform, false);
            _npcRoot = container.transform;

            bool onMap2 = ProceduralSkyIslandMap.IsVolcanicMap2;

            // 1. NPC Thương Nhân Anh Đào
            Vector3 mPos = MerchantBasePos;
            mPos.y = SampleSafeGroundY(mPos, mPos.y, false);
            SpawnNpc(WorldNpcKind.SakuraMerchant, "NPC_SakuraMerchant", mPos, onMap2 ? 155f : 215f,
                new Color(0.96f, 0.45f, 0.68f), new Color(1.0f, 0.82f, 0.30f));

            // 2. NPC Sư Phụ Võ Đạo
            Vector3 sPos = SkillMasterBasePos;
            sPos.y = SampleSafeGroundY(sPos, sPos.y, !onMap2);
            SpawnNpc(WorldNpcKind.SkillMaster, "NPC_SkillMaster", sPos, 180f,
                new Color(0.32f, 0.78f, 1.0f), new Color(0.86f, 0.96f, 1.0f));

            // 3. NPC Thợ Rèn Long Hỏa
            Vector3 bPos = BlacksmithBasePos;
            bPos.y = SampleSafeGroundY(bPos, bPos.y, !onMap2);
            SpawnNpc(WorldNpcKind.DragonBlacksmith, "NPC_DragonBlacksmith", bPos, onMap2 ? 205f : 180f,
                new Color(1.0f, 0.42f, 0.14f), new Color(1.0f, 0.78f, 0.24f));

            // 4. Cổng Dịch Chuyển (Map 1 <-> Map 2)
            Vector3 pPos = Map2PortalBasePos;
            pPos.y = SampleSafeGroundY(pPos, pPos.y, false);
            if (onMap2)
            {
                // Trên Map 2: Cổng 1 (Đảo Đông Nam) — Xoáy Hồng Anh Đào & Xanh Lam quay về Map 1
                SpawnPortal(WorldNpcKind.Map2Portal, "Portal_ReturnToMap1", pPos, 315f,
                    new Color(1.0f, 0.56f, 0.82f), new Color(0.42f, 0.86f, 1.0f), new Color(1.0f, 0.52f, 0.80f));

                // Trên Map 2: Cổng 2 (Đảo Pha Lê Băng Đông Bắc) — Xoáy Băng Lam & Cực Quang dẫn sang Map 3
                Vector3 p3Pos = Map3PortalBasePos;
                p3Pos.y = SampleSafeGroundY(p3Pos, p3Pos.y, false);
                SpawnPortal(WorldNpcKind.Map3Portal, "Portal_ToMap3Frozen", p3Pos, 225f,
                    new Color(0.32f, 0.94f, 1.0f), new Color(0.24f, 0.96f, 0.72f), new Color(0.28f, 0.88f, 1.0f));
            }
            else
            {
                // Trên Map 1: Cổng sang Map 2 (Xích Viêm Cổ Thành) — Xoáy Tím & Cam Lửa
                SpawnPortal(WorldNpcKind.Map2Portal, "Portal_Map2Gateway", pPos, 220f,
                    new Color(1.0f, 0.52f, 0.16f), new Color(0.76f, 0.28f, 1.0f), new Color(0.88f, 0.36f, 0.85f));
            }
        }

        private void SpawnPortal(WorldNpcKind kind, string goName, Vector3 pos, float yawDeg, Color runeCol, Color vortexCol, Color beaconCol)
        {
            var root = new GameObject(goName);
            root.hideFlags = HideFlags.DontSave;
            root.transform.SetParent(_npcRoot, false);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            Material stoneMat = MakeLitMat(kind == WorldNpcKind.Map3Portal ? new Color(0.14f, 0.20f, 0.30f) : new Color(0.20f, 0.20f, 0.28f), 0.28f, 0.22f);
            Material runeMat = MakeEmissiveMat(runeCol, 1.12f);
            Material vortexMat = MakeEmissiveMat(vortexCol, 1.18f);

            // Bệ đá bậc thang & vòng hào quang bệ
            CreatePart(PrimitiveType.Cylinder, "PortalBase", root.transform, new Vector3(0f, 0.18f, 0f), new Vector3(5.2f, 0.18f, 5.2f), stoneMat);
            var aura = CreatePart(PrimitiveType.Cylinder, "AuraRing", root.transform, new Vector3(0f, 0.38f, 0f), new Vector3(4.5f, 0.04f, 4.5f), runeMat);

            // 2 Trụ đá cổ + vòm cổng trên đỉnh
            CreatePart(PrimitiveType.Cube, "PillarL", root.transform, new Vector3(-2.3f, 3.1f, 0f), new Vector3(0.85f, 5.8f, 0.95f), stoneMat);
            CreatePart(PrimitiveType.Cube, "PillarR", root.transform, new Vector3(2.3f, 3.1f, 0f), new Vector3(0.85f, 5.8f, 0.95f), stoneMat);
            CreatePart(PrimitiveType.Cube, "ArchTop", root.transform, new Vector3(0f, 6.1f, 0f), new Vector3(5.8f, 0.85f, 1.05f), stoneMat);
            CreatePart(PrimitiveType.Cube, "RuneL", root.transform, new Vector3(-2.3f, 3.1f, 0.50f), new Vector3(0.20f, 4.4f, 0.08f), runeMat);
            CreatePart(PrimitiveType.Cube, "RuneR", root.transform, new Vector3(2.3f, 3.1f, 0.50f), new Vector3(0.20f, 4.4f, 0.08f), runeMat);

            // Lõi xoáy năng lượng lớn đứng giữa cổng + cột sáng thông thiên từ đỉnh cổng lên trời (không chắn lòng cổng)
            var core = new GameObject("PortalVortex").transform;
            core.SetParent(root.transform, false);
            core.localPosition = new Vector3(0f, 3.3f, 0f);
            CreatePart(PrimitiveType.Cylinder, "VortexDisc", core, Vector3.zero, new Vector3(4.2f, 0.08f, 4.2f), vortexMat)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            CreatePart(PrimitiveType.Sphere, "VortexCore", core, Vector3.zero, new Vector3(1.35f, 1.35f, 0.38f), runeMat);
            CreatePart(PrimitiveType.Cylinder, "BeaconLight", root.transform, new Vector3(0f, 19.5f, 0f), new Vector3(0.36f, 13.0f, 0.36f), MakeEmissiveMat(beaconCol, 0.96f));

            // Đăng ký Marker lên MinimapCompassUI để luôn định vị được Cổng Dịch Chuyển trên Radar
            string markerId = kind == WorldNpcKind.Map3Portal ? "hub_portal_map3" : (ProceduralSkyIslandMap.IsVolcanicMap2 ? "hub_portal_return_map1" : "hub_portal_to_map2");
            string markerLabel = kind == WorldNpcKind.Map3Portal
                ? GameSettingsManager.L("Cổng Map 3 (Băng Tinh)", "Map 3 Portal")
                : (ProceduralSkyIslandMap.IsVolcanicMap2
                    ? GameSettingsManager.L("Cổng Về Map 1 (Đảo Anh Đào)", "Return Portal (Map 1)")
                    : GameSettingsManager.L("Cổng Sang Map 2 (Xích Viêm Cốc)", "Portal to Map 2"));
            MinimapCompassUI.RegisterMarker(markerId, root.transform, MinimapMarkerType.Portal, markerLabel);

            _npcs.Add(new NpcRuntime
            {
                Kind = kind,
                Root = root.transform,
                BodyVisual = core,
                AuraRing = aura.transform,
                ToolPivot = null,
                WorldPos = pos,
                ThemeColor = runeCol
            });
        }

        private void SpawnNpc(WorldNpcKind kind, string goName, Vector3 pos, float yawDeg, Color primaryCol, Color accentCol)
        {
            var root = new GameObject(goName);
            root.hideFlags = HideFlags.DontSave;
            root.transform.SetParent(_npcRoot, false);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            Material robeMat = MakeLitMat(primaryCol, 0.25f, 0.2f);
            Material accentMat = MakeLitMat(accentCol, 0.55f, 0.45f);
            Material skinMat = MakeLitMat(new Color(0.98f, 0.84f, 0.72f), 0.15f, 0.0f);
            Material darkMat = MakeLitMat(new Color(0.14f, 0.12f, 0.18f), 0.2f, 0.15f);
            Material glowMat = MakeEmissiveMat(primaryCol, 2.2f);

            // Vòng tròn hào quang dưới chân NPC (không collider)
            var aura = CreatePart(PrimitiveType.Cylinder, "AuraRing", root.transform,
                new Vector3(0f, 0.06f, 0f), new Vector3(2.8f, 0.04f, 2.8f), glowMat);

            // Cột ánh sáng mảnh dịu chiếu lên trời/vòm hang để dễ thấy từ xa
            CreatePart(PrimitiveType.Cylinder, "BeaconLight", root.transform,
                new Vector3(0f, 4.5f, 0f), new Vector3(0.18f, 4.5f, 0.18f), MakeEmissiveMat(accentCol, 1.4f));

            // Thân nhân vật Voxel 3D
            var body = new GameObject("BodyVisual").transform;
            body.SetParent(root.transform, false);

            // Chân
            CreatePart(PrimitiveType.Cube, "LegL", body, new Vector3(-0.22f, 0.45f, 0f), new Vector3(0.32f, 0.90f, 0.34f), darkMat);
            CreatePart(PrimitiveType.Cube, "LegR", body, new Vector3(0.22f, 0.45f, 0f), new Vector3(0.32f, 0.90f, 0.34f), darkMat);
            // Thân áo choàng
            CreatePart(PrimitiveType.Cube, "Torso", body, new Vector3(0f, 1.38f, 0f), new Vector3(0.86f, 1.02f, 0.50f), robeMat);
            CreatePart(PrimitiveType.Cube, "Sash", body, new Vector3(0f, 1.02f, 0f), new Vector3(0.90f, 0.18f, 0.54f), accentMat);
            // Cầu vai
            CreatePart(PrimitiveType.Cube, "ShoulderL", body, new Vector3(-0.56f, 1.72f, 0f), new Vector3(0.32f, 0.34f, 0.44f), accentMat);
            CreatePart(PrimitiveType.Cube, "ShoulderR", body, new Vector3(0.56f, 1.72f, 0f), new Vector3(0.32f, 0.34f, 0.44f), accentMat);
            // Tay
            CreatePart(PrimitiveType.Cube, "ArmL", body, new Vector3(-0.56f, 1.24f, 0.08f), new Vector3(0.26f, 0.72f, 0.28f), robeMat);
            var toolPivot = new GameObject("ToolPivot").transform;
            toolPivot.SetParent(body, false);
            toolPivot.localPosition = new Vector3(0.56f, 1.56f, 0.08f);
            CreatePart(PrimitiveType.Cube, "ArmR", toolPivot, new Vector3(0f, -0.32f, 0f), new Vector3(0.26f, 0.72f, 0.28f), robeMat);

            // Đầu & Mắt
            CreatePart(PrimitiveType.Cube, "Head", body, new Vector3(0f, 2.24f, 0f), new Vector3(0.68f, 0.68f, 0.68f), skinMat);
            CreatePart(PrimitiveType.Cube, "EyeL", body, new Vector3(-0.15f, 2.26f, 0.35f), new Vector3(0.11f, 0.09f, 0.04f), darkMat);
            CreatePart(PrimitiveType.Cube, "EyeR", body, new Vector3(0.15f, 2.26f, 0.35f), new Vector3(0.11f, 0.09f, 0.04f), darkMat);

            // Phụ kiện đặc trưng từng NPC
            if (kind == WorldNpcKind.SakuraMerchant)
            {
                // Nón thương nhân viền vàng + Quầy hàng gỗ + 2 đèn lồng phát sáng
                CreatePart(PrimitiveType.Cylinder, "HatBrim", body, new Vector3(0f, 2.62f, 0f), new Vector3(1.25f, 0.07f, 1.25f), accentMat);
                CreatePart(PrimitiveType.Cylinder, "HatTop", body, new Vector3(0f, 2.78f, 0f), new Vector3(0.62f, 0.16f, 0.62f), robeMat);

                Material woodMat = MakeLitMat(new Color(0.42f, 0.24f, 0.14f), 0.15f, 0.05f);
                Material lanternMat = MakeEmissiveMat(new Color(1.0f, 0.78f, 0.30f), 2.5f);
                CreatePart(PrimitiveType.Cube, "StallCounter", root.transform, new Vector3(0f, 0.55f, 1.55f), new Vector3(3.2f, 1.1f, 0.95f), woodMat);
                CreatePart(PrimitiveType.Cube, "StallCloth", root.transform, new Vector3(0f, 1.12f, 1.55f), new Vector3(3.3f, 0.10f, 1.05f), robeMat);
                CreatePart(PrimitiveType.Cube, "PostL", root.transform, new Vector3(-1.45f, 1.75f, 1.55f), new Vector3(0.18f, 3.5f, 0.18f), woodMat);
                CreatePart(PrimitiveType.Cube, "PostR", root.transform, new Vector3(1.45f, 1.75f, 1.55f), new Vector3(0.18f, 3.5f, 0.18f), woodMat);
                CreatePart(PrimitiveType.Cube, "Canopy", root.transform, new Vector3(0f, 3.55f, 1.45f), new Vector3(3.8f, 0.24f, 1.85f), robeMat);
                CreatePart(PrimitiveType.Cube, "LanternL", root.transform, new Vector3(-1.45f, 3.05f, 2.1f), new Vector3(0.36f, 0.46f, 0.36f), lanternMat);
                CreatePart(PrimitiveType.Cube, "LanternR", root.transform, new Vector3(1.45f, 3.05f, 2.1f), new Vector3(0.36f, 0.46f, 0.36f), lanternMat);
            }
            else if (kind == WorldNpcKind.SkillMaster)
            {
                // Râu trắng + Vương miện đạo sư + Trượng linh lực phát sáng băng lam
                Material beardMat = MakeLitMat(new Color(0.92f, 0.95f, 1.0f), 0.1f, 0f);
                CreatePart(PrimitiveType.Cube, "Hair", body, new Vector3(0f, 2.58f, -0.04f), new Vector3(0.74f, 0.22f, 0.74f), beardMat);
                CreatePart(PrimitiveType.Cube, "Beard", body, new Vector3(0f, 1.86f, 0.34f), new Vector3(0.30f, 0.48f, 0.14f), beardMat);
                CreatePart(PrimitiveType.Cylinder, "Staff", toolPivot, new Vector3(0f, -0.30f, 0.28f), new Vector3(0.10f, 1.45f, 0.10f), accentMat);
                CreatePart(PrimitiveType.Sphere, "StaffOrb", toolPivot, new Vector3(0f, 1.18f, 0.28f), new Vector3(0.36f, 0.36f, 0.36f), glowMat);
            }
            else if (kind == WorldNpcKind.DragonBlacksmith)
            {
                // Băng trán thợ rèn + Búa rèn rực lửa + Đe sắt + Lò rèn dung nham
                CreatePart(PrimitiveType.Cube, "Headband", body, new Vector3(0f, 2.48f, 0f), new Vector3(0.74f, 0.16f, 0.74f), robeMat);
                CreatePart(PrimitiveType.Cylinder, "HammerHandle", toolPivot, new Vector3(0f, -0.45f, 0.38f), new Vector3(0.10f, 0.65f, 0.10f), darkMat);
                CreatePart(PrimitiveType.Cube, "HammerHead", toolPivot, new Vector3(0f, -0.45f, 0.85f), new Vector3(0.34f, 0.34f, 0.62f), glowMat);

                Material ironMat = MakeLitMat(new Color(0.24f, 0.24f, 0.28f), 0.65f, 0.75f);
                Material magmaMat = MakeEmissiveMat(new Color(1.0f, 0.34f, 0.08f), 3.0f);
                CreatePart(PrimitiveType.Cube, "AnvilBase", root.transform, new Vector3(1.45f, 0.42f, 1.15f), new Vector3(0.85f, 0.84f, 0.65f), ironMat);
                CreatePart(PrimitiveType.Cube, "AnvilTop", root.transform, new Vector3(1.45f, 0.92f, 1.15f), new Vector3(1.25f, 0.24f, 0.72f), ironMat);
                CreatePart(PrimitiveType.Cube, "ForgeStone", root.transform, new Vector3(-1.75f, 1.0f, 0.65f), new Vector3(1.65f, 2.0f, 1.45f), darkMat);
                CreatePart(PrimitiveType.Cube, "ForgeMagma", root.transform, new Vector3(-1.75f, 0.85f, 1.25f), new Vector3(1.05f, 0.85f, 0.35f), magmaMat);
            }

            // Đèn PointLight ấm chiếu nổi bật NPC
            var lightGo = new GameObject("NpcLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 3.2f, 1.2f);
            var pt = lightGo.AddComponent<Light>();
            pt.type = LightType.Point;
            pt.color = Color.Lerp(primaryCol, Color.white, 0.35f);
            pt.intensity = 4.5f;
            pt.range = 14f;

            _npcs.Add(new NpcRuntime
            {
                Kind = kind,
                Root = root.transform,
                BodyVisual = body,
                AuraRing = aura.transform,
                ToolPivot = toolPivot,
                WorldPos = pos,
                ThemeColor = primaryCol
            });
        }

        private GameObject CreatePart(PrimitiveType type, string partName, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = partName;
            go.hideFlags = HideFlags.DontSave;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null) mr.sharedMaterial = mat;
            return go;
        }

        private Material MakeLitMat(Color color, float smoothness, float metallic)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = new Material(sh);
            m.hideFlags = HideFlags.DontSave;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            else m.color = color;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            return m;
        }

        private Material MakeEmissiveMat(Color color, float intensity)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            var m = new Material(sh);
            m.hideFlags = HideFlags.DontSave;
            Color hdr = color * intensity;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", hdr);
            else m.color = hdr;
            return m;
        }

        private void Update()
        {
            if (_toastTimer > 0f)
                _toastTimer = Mathf.Max(0f, _toastTimer - Time.unscaledDeltaTime);
            if (_forgePulseTimer > 0f)
                _forgePulseTimer = Mathf.Max(0f, _forgePulseTimer - Time.unscaledDeltaTime * 2.0f);

            if (GameFlowAndMenuUI.IsMainMenuOpen || ScenePortalTransition.IsTransitioning)
                return;

            float t = Time.time;
            WorldNpcKind closest = WorldNpcKind.None;
            float bestDist = InteractRadius;
            bool skipMap2PortalForObsidianGate = ProceduralSkyIslandMap.IsVolcanicMap2 && VolcanicAbyssWorldController.Instance != null;

            for (int i = 0; i < _npcs.Count; i++)
            {
                var n = _npcs[i];
                if (n.BodyVisual != null)
                {
                    if (n.Kind == WorldNpcKind.Map2Portal || n.Kind == WorldNpcKind.Map3Portal)
                        n.BodyVisual.Rotate(0f, 0f, 55f * Time.deltaTime, Space.Self);
                    else
                        n.BodyVisual.localPosition = new Vector3(0f, Mathf.Sin(t * 2.4f + i * 1.3f) * 0.06f, 0f);
                }
                if (n.AuraRing != null)
                    n.AuraRing.Rotate(0f, 32f * Time.deltaTime, 0f, Space.Self);
                if (n.ToolPivot != null)
                {
                    float swing = n.Kind == WorldNpcKind.DragonBlacksmith
                        ? Mathf.Sin(t * 4.5f) * 22f
                        : Mathf.Sin(t * 2.0f + i) * 8f;
                    n.ToolPivot.localRotation = Quaternion.Euler(swing, 0f, 0f);
                }

                if (skipMap2PortalForObsidianGate && n.Kind == WorldNpcKind.Map2Portal)
                    continue;

                if (_player != null)
                {
                    Vector3 pPos = _player.transform.position;
                    float d = Vector3.Distance(pPos, n.WorldPos);
                    float flatDist = Vector2.Distance(new Vector2(pPos.x, pPos.z), new Vector2(n.WorldPos.x, n.WorldPos.z));
                    // Bước thẳng vào lõi xoáy Cổng Map 2 (khoảng cách ngang <= 2.8m, sau 2.5s kể từ khi nạp scene) tự động dịch chuyển mượt!
                    if (n.Kind == WorldNpcKind.Map2Portal && flatDist <= 2.8f && Mathf.Abs(pPos.y - n.WorldPos.y) <= 3.6f && Time.timeSinceLevelLoad > 2.5f
                        && !GameFlowAndMenuUI.IsPlayerDownedOverlayActive && !ProceduralEnemy.IsMap1DragonIntroActive)
                    {
                        OpenNpcInteraction(WorldNpcKind.Map2Portal);
                        return;
                    }
                    if (d < bestDist)
                    {
                        bestDist = d;
                        closest = n.Kind;
                    }
                }
            }

            _nearbyNpc = closest;

            // Tự đóng bảng NPC nếu người chơi đi quá xa
            if (_activePanelNpc != WorldNpcKind.None && _nearbyNpc != _activePanelNpc)
                _activePanelNpc = WorldNpcKind.None;

            // Xử lý phím New Input System (F để tương tác, ESC để đóng — khóa khi đang gục ngã hoặc mở Modal khác)
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame && _activePanelNpc != WorldNpcKind.None)
                {
                    _activePanelNpc = WorldNpcKind.None;
                }
                else if (kb.fKey.wasPressedThisFrame
                    && _nearbyNpc != WorldNpcKind.None
                    && _activePanelNpc == WorldNpcKind.None
                    && !GameFlowAndMenuUI.IsPlayerDownedOverlayActive
                    && !ProceduralEnemy.IsMap1DragonIntroActive)
                {
                    bool otherModal = (_player != null && (_player.IsWardrobeOpen || _player.IsSkillPanelOpen || _player.IsSettingsOpen))
                                   || (_stats != null && _stats.IsAnyPopupOpen);
                    if (!otherModal)
                        OpenNpcInteraction(_nearbyNpc);
                }
            }
        }

        public void OpenNpcInteraction(WorldNpcKind kind)
        {
            if (_stats != null) _stats.activePopup = PlayerStats.HudPopupKind.None;
            _panelScrollPos = Vector2.zero;

            if (kind == WorldNpcKind.Map3Portal)
            {
                _activePanelNpc = WorldNpcKind.None;
                ShowToast(L(
                    "❄ Cổng Dịch Chuyển — Map 3 (Băng Tinh Cổ Thành) đã mở ấn! Map 3 sẽ sớm ra mắt ở bản cập nhật kế tiếp.",
                    "❄ Portal to Map 3 (Frozen Crystal Citadel) is sealed — Map 3 coming in the next update!"),
                    new Color(0.36f, 0.94f, 1.0f), 4.2f);
                return;
            }

            if (kind == WorldNpcKind.Map2Portal)
            {
                _activePanelNpc = WorldNpcKind.None;
                if (ScenePortalTransition.IsTransitioning) return;

                if (ProceduralSkyIslandMap.IsVolcanicMap2)
                {
                    ScenePortalTransition.TravelToScene(
                        ScenePortalTransition.SceneMap1Sakura,
                        L("🌸 ĐẢO ANH ĐÀO — MAP 1", "🌸 SAKURA SKY ISLAND — MAP 1"),
                        L("Đang dịch chuyển trở về Đảo Anh Đào...", "Teleporting back to Sakura Sky Island..."));
                }
                else
                {
                    ScenePortalTransition.TravelToScene(
                        ScenePortalTransition.SceneMap2Volcanic,
                        L("🌋 XÍCH VIÊM CỐC — MAP 2", "🌋 VOLCANIC ABYSS — MAP 2"),
                        L("Đang mở cổng không gian tới Xích Viêm Cốc...", "Opening dimensional rift to Volcanic Abyss..."));
                }
                return;
            }

            if (kind == WorldNpcKind.SkillMaster)
            {
                _activePanelNpc = WorldNpcKind.None;
                if (_player != null)
                    _player.OpenSkillPanelFromNpc();
                return;
            }

            _activePanelNpc = kind;
            if (_player != null)
                _player.CloseOtherPanelsForNpc();
        }

        private void ShowToast(string msg, Color col, float duration = 3.2f)
        {
            _toastMessage = msg;
            _toastColor = col;
            _toastTimer = duration;
        }

        private static string L(string vi, string en) => GameSettingsManager.L(vi, en);

        private void EnsureGuiStyles()
        {
            Font uniFont = GameSettingsManager.GetUnicodeUiFont();
            if (_roundRectTex == null)
            {
                _roundRectTex = BuildRoundedTexture(64, 16);
                _circleTex = BuildCircleTexture(64);
                _pillTex = BuildRoundedTexture(64, 31);
                _panelGradTex = BuildVerticalGradientRoundedTexture(128, 22, new Color(0.20f, 0.23f, 0.44f, 0.98f), new Color(0.09f, 0.11f, 0.25f, 0.99f));
                _goldGlowTex = BuildRadialGlowTexture(128, new Color(1.0f, 0.84f, 0.36f, 0.92f));
                _selectedCardTex = BuildHorizontalGradientRoundedTexture(384, 72, 16, new Color(0.24f, 0.22f, 0.34f, 0.96f), new Color(0.78f, 0.54f, 0.24f, 0.95f));
                _glossyBluePillTex = BuildGlossyPillTexture(128, 64, new Color(0.34f, 0.72f, 1.0f, 1f), new Color(0.14f, 0.42f, 0.88f, 1f));
                _glossyGoldPillTex = BuildGlossyPillTexture(128, 64, new Color(1.0f, 0.78f, 0.24f, 1f), new Color(0.88f, 0.46f, 0.10f, 1f));
                _glossyDarkPillTex = BuildGlossyPillTexture(128, 64, new Color(0.24f, 0.28f, 0.50f, 0.96f), new Color(0.12f, 0.15f, 0.30f, 0.96f));
                _glossyRedCloseTex = BuildGlossyPillTexture(64, 64, new Color(0.98f, 0.36f, 0.34f, 1f), new Color(0.76f, 0.14f, 0.16f, 1f));
                _woodBannerTex = BuildGlossyPillTexture(128, 48, new Color(0.56f, 0.26f, 0.18f, 0.99f), new Color(0.34f, 0.13f, 0.10f, 0.99f));
                _purpleIconBoxTex = BuildVerticalGradientRoundedTexture(96, 20, new Color(0.46f, 0.22f, 0.76f, 0.98f), new Color(0.22f, 0.10f, 0.42f, 0.99f));
                _forgedIronPanelTex = BuildVerticalGradientRoundedTexture(128, 16, new Color(0.13f, 0.12f, 0.14f, 0.99f), new Color(0.05f, 0.05f, 0.07f, 0.99f));
                _forgedAnvilSubTex = BuildVerticalGradientRoundedTexture(128, 14, new Color(0.06f, 0.06f, 0.08f, 0.98f), new Color(0.11f, 0.09f, 0.11f, 0.98f));
                _forgedBronzeBtnTex = BuildVerticalGradientRoundedTexture(96, 12, new Color(0.84f, 0.54f, 0.20f, 0.99f), new Color(0.44f, 0.22f, 0.08f, 0.99f));
                _forgedJadeBtnTex = BuildVerticalGradientRoundedTexture(96, 12, new Color(0.20f, 0.56f, 0.36f, 0.98f), new Color(0.09f, 0.28f, 0.17f, 0.99f));
                _forgedCobaltBtnTex = BuildVerticalGradientRoundedTexture(96, 12, new Color(0.20f, 0.48f, 0.78f, 0.98f), new Color(0.09f, 0.23f, 0.42f, 0.99f));
                _forgedSteelRowTex = BuildVerticalGradientRoundedTexture(96, 12, new Color(0.16f, 0.15f, 0.19f, 0.95f), new Color(0.09f, 0.09f, 0.12f, 0.96f));
                _shopFrameTex = Resources.Load<Texture2D>("ShopUi/sakura_shop_frame");
                _shopHeartIcon = Resources.Load<Texture2D>("ShopUi/icon_heart");
                _shopStarIcon = Resources.Load<Texture2D>("ShopUi/icon_star");
                _shopBoltIcon = Resources.Load<Texture2D>("ShopUi/icon_bolt");
                _shopCartIcon = Resources.Load<Texture2D>("ShopUi/icon_cart");
            }
            if (_titleStyle == null)
            {
                _titleStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    clipping = TextClipping.Overflow,
                    font = uniFont
                };
            }
            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    fontStyle = FontStyle.Bold,
                    wordWrap = true,
                    font = uniFont
                };
            }
            if (_btnStyle == null)
            {
                _btnStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    clipping = TextClipping.Overflow,
                    font = uniFont
                };
            }
            if (_badgeStyle == null)
            {
                _badgeStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    clipping = TextClipping.Overflow,
                    font = uniFont
                };
            }
        }

        private void DrawBox(Rect r, Color col)
        {
            Color prev = GUI.color;
            GUI.color = col;
            GUI.DrawTexture(r, _roundRectTex, ScaleMode.StretchToFill, true);
            GUI.color = prev;
        }

        private Camera _cachedMainCam;
        private readonly GUIContent _calcGc = new GUIContent();

        private void OnGUI()
        {
            if (GameFlowAndMenuUI.IsMainMenuOpen || ScenePortalTransition.IsTransitioning || ProceduralEnemy.IsMap1DragonIntroActive)
                return;
            if (_stats != null && _stats.hideHud) return;

            EventType evType = Event.current.type;
            if (_activePanelNpc == WorldNpcKind.None && _nearbyNpc == WorldNpcKind.None && evType != EventType.Repaint)
                return;

            EnsureGuiStyles();

            float sw = Screen.width;
            float sh = Screen.height;
            float uiScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.72f, 1.35f);

            // 1. Nhãn tên NPC nổi trên đầu trong không gian 3D (chỉ vẽ ở pha Repaint!)
            bool hideWorldTags = _activePanelNpc != WorldNpcKind.None
                || GameFlowAndMenuUI.IsPlayerDownedOverlayActive
                || (_player != null && (_player.IsWardrobeOpen || _player.IsSkillPanelOpen || _player.IsSettingsOpen))
                || (_stats != null && _stats.IsAnyPopupOpen);

            if (!hideWorldTags && evType == EventType.Repaint)
                DrawFloatingNpcNameplates(sw, sh, uiScale);

            // 2. Nút Tương Tác khi đứng gần NPC
            _interactBtnVisible = false;
            if (!hideWorldTags && _nearbyNpc != WorldNpcKind.None)
            {
                float bw = 270f * uiScale;
                float bh = 46f * uiScale;
                _interactBtnRect = new Rect((sw - bw) * 0.5f, sh - 122f * uiScale, bw, bh);
                _interactBtnVisible = true;

                Color borderCol = _nearbyNpc == WorldNpcKind.SkillMaster
                    ? new Color(0.40f, 0.86f, 1.0f, 0.96f)
                    : (_nearbyNpc == WorldNpcKind.DragonBlacksmith
                        ? new Color(1.0f, 0.54f, 0.18f, 0.96f)
                        : new Color(1.0f, 0.76f, 0.30f, 0.96f));

                DrawBox(new Rect(_interactBtnRect.x - 2f, _interactBtnRect.y - 2f, _interactBtnRect.width + 4f, _interactBtnRect.height + 4f), borderCol);
                DrawBox(_interactBtnRect, new Color(0.08f, 0.09f, 0.22f, 0.94f));

                _btnStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(14.5f * uiScale));
                GUI.color = new Color(1.0f, 0.95f, 0.80f);
                GUI.Label(_interactBtnRect, GetInteractPromptText(_nearbyNpc), _btnStyle);

                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(_interactBtnRect, ""))
                    OpenNpcInteraction(_nearbyNpc);
                GUI.color = Color.white;
            }

            // 3. Giao diện bảng Thương Nhân / Thợ Rèn khi đang mở
            if (_activePanelNpc == WorldNpcKind.SakuraMerchant)
                DrawMerchantWindow(sw, sh, uiScale);
            else if (_activePanelNpc == WorldNpcKind.DragonBlacksmith)
                DrawBlacksmithWindow(sw, sh, uiScale);

            // 4. Thông báo Toast chỉ đường / kết quả giao dịch (chỉ vẽ ở Repaint, 0 cấp phát GUIContent!)
            if (evType == EventType.Repaint && _toastTimer > 0f && !string.IsNullOrEmpty(_toastMessage))
            {
                float alpha = Mathf.Clamp01(_toastTimer * 1.8f);
                _titleStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13.5f * uiScale));
                _calcGc.text = _toastMessage;
                float tw = Mathf.Min(sw - 40f, _titleStyle.CalcSize(_calcGc).x + 36f * uiScale);
                float th = 38f * uiScale;
                Rect tr = new Rect((sw - tw) * 0.5f, 86f * uiScale, tw, th);
                DrawBox(new Rect(tr.x - 1.5f, tr.y - 1.5f, tr.width + 3f, tr.height + 3f), new Color(_toastColor.r, _toastColor.g, _toastColor.b, 0.85f * alpha));
                DrawBox(tr, new Color(0.06f, 0.08f, 0.18f, 0.94f * alpha));
                GUI.color = new Color(_toastColor.r, _toastColor.g, _toastColor.b, alpha);
                GUI.Label(tr, _toastMessage, _titleStyle);
                GUI.color = Color.white;
            }
        }

        private void DrawFloatingNpcNameplates(float sw, float sh, float uiScale)
        {
            if (_cachedMainCam == null)
                _cachedMainCam = Camera.main;
            if (_cachedMainCam == null) return;

            bool skipMap2Portal = ProceduralSkyIslandMap.IsVolcanicMap2 && VolcanicAbyssWorldController.Instance != null;
            for (int i = 0; i < _npcs.Count; i++)
            {
                var n = _npcs[i];
                if (skipMap2Portal && n.Kind == WorldNpcKind.Map2Portal) continue;
                float dist = _player != null ? Vector3.Distance(_player.transform.position, n.WorldPos) : 0f;
                bool isPortal = n.Kind == WorldNpcKind.Map2Portal || n.Kind == WorldNpcKind.Map3Portal;
                if (dist > (isPortal ? 340f : 95f)) continue;

                Vector3 headWorld = n.WorldPos + new Vector3(0f, isPortal ? 6.85f : 3.65f, 0f);
                Vector3 sp = _cachedMainCam.WorldToScreenPoint(headWorld);
                if (sp.z <= 0.5f) continue;

                float gx = sp.x;
                float gy = sh - sp.y;
                if (gx < -120f || gx > sw + 120f || gy < 10f || gy > sh - 10f) continue;

                string title = GetNpcDisplayName(n.Kind);
                string sub = GetNpcSubtitle(n.Kind);
                _badgeStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12.2f * uiScale));
                _calcGc.text = title;
                float w = Mathf.Max(148f * uiScale, _badgeStyle.CalcSize(_calcGc).x + 22f * uiScale);
                float h = 36f * uiScale;
                Rect r = new Rect(gx - w * 0.5f, gy - h, w, h);

                DrawBox(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(n.ThemeColor.r, n.ThemeColor.g, n.ThemeColor.b, 0.80f));
                DrawBox(r, new Color(0.06f, 0.08f, 0.18f, 0.86f));
                GUI.color = Color.Lerp(n.ThemeColor, Color.white, 0.55f);
                GUI.Label(new Rect(r.x, r.y + 2f, r.width, 18f * uiScale), title, _badgeStyle);
                _badgeStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.2f * uiScale));
                GUI.color = new Color(0.86f, 0.90f, 0.98f);
                GUI.Label(new Rect(r.x, r.y + 18f * uiScale, r.width, 16f * uiScale), sub, _badgeStyle);
                GUI.color = Color.white;
            }
        }

        private string GetNpcDisplayName(WorldNpcKind kind) => kind switch
        {
            WorldNpcKind.SakuraMerchant => L("🌸 Thương Nhân Anh Đào", "🌸 Sakura Merchant"),
            WorldNpcKind.SkillMaster => L("❄ Sư Phụ Võ Đạo", "❄ Skill Master"),
            WorldNpcKind.DragonBlacksmith => L("🔥 Thợ Rèn Long Hỏa", "🔥 Dragon Blacksmith"),
            WorldNpcKind.Map2Portal => ProceduralSkyIslandMap.IsVolcanicMap2
                ? L("🌸 Cổng Về — Đảo Anh Đào (Map 1)", "🌸 Return Portal — Map 1")
                : L("🌀 Cổng Dịch Chuyển — Xích Viêm Cổ Thành (Map 2)", "🌀 Portal — Volcanic Citadel (Map 2)"),
            WorldNpcKind.Map3Portal => L("❄ Cổng Tiến Vào — Băng Tinh Cổ Thành (Map 3)", "❄ Portal — Frozen Citadel (Map 3)"),
            _ => ""
        };

        private string GetNpcSubtitle(WorldNpcKind kind) => kind switch
        {
            WorldNpcKind.SakuraMerchant => L("Mua & Bán Vật Phẩm", "Buy & Sell Items"),
            WorldNpcKind.SkillMaster => L("Nâng Cấp Kỹ Năng & Cảnh Giới", "Skills & Breakthrough"),
            WorldNpcKind.DragonBlacksmith => L("Rèn & Nâng Cấp Trang Bị", "Craft & Upgrade Gear"),
            WorldNpcKind.Map2Portal => ProceduralSkyIslandMap.IsVolcanicMap2
                ? L("Dịch Chuyển Về Map 1 Ngay", "Return to Map 1 Instantly")
                : L("Dịch Chuyển Sang Map 2 Ngay", "Travel to Map 2 Instantly"),
            WorldNpcKind.Map3Portal => L("Vùng Đất Băng Tinh (Sắp Mở Khóa)", "Frozen Realm (Unlocking Soon)"),
            _ => ""
        };

        private string GetInteractPromptText(WorldNpcKind kind) => kind switch
        {
            WorldNpcKind.SakuraMerchant => L("[F] Mở Cửa Hàng Anh Đào", "[F] Open Sakura Shop"),
            WorldNpcKind.SkillMaster => L("[F] Gặp Sư Phụ Kỹ Năng", "[F] Talk to Skill Master"),
            WorldNpcKind.DragonBlacksmith => L("[F] Mở Lò Rèn Long Hỏa", "[F] Open Dragon Forge"),
            WorldNpcKind.Map2Portal => ProceduralSkyIslandMap.IsVolcanicMap2
                ? L("[F] Quay Về Map 1 (Đảo Anh Đào)", "[F] Return to Map 1 (Sakura Island)")
                : L("[F] Dịch Chuyển Sang Map 2 (Xích Viêm Cổ Thành)", "[F] Teleport to Map 2 (Volcanic Citadel)"),
            WorldNpcKind.Map3Portal => L("[F] Kiểm Tra Cổng Map 3 (Băng Tinh Cổ Thành)", "[F] Inspect Map 3 Portal (Frozen Citadel)"),
            _ => ""
        };

        // =========================================================================
        // 1. GIAO DIỆN CỬA HÀNG THƯƠNG NHÂN ANH ĐÀO — PHONG CÁCH NGỌC RỒNG (DRAGON BOY)
        // =========================================================================
        private struct DragonBoyShopItem
        {
            public string Name;
            public string Tag;
            public string Desc;
            public int GoldPrice;
            public int BlueDiamondPrice;
            public bool AllowBuyFive;
            public Texture2D Icon;
            public string Emoji;
            public Action<int> OnBuy;
        }

        private List<DragonBoyShopItem> BuildDragonBoyShopCatalog(int tab)
        {
            var list = new List<DragonBoyShopItem>();
            if (tab == 0)
            {
                list.Add(new DragonBoyShopItem
                {
                    Name = L("Bình Hồi Phục Đại", "Grand Recovery Potion"),
                    Tag = L("Tiêu hao • Hồi phục", "Consumable • Recovery"),
                    Desc = L("Uống vào lập tức hồi đầy 100% HP và 100% Nội Năng.\nRất cần khi chuẩn bị đánh Boss Khu Vực & Boss Rồng!", "Instantly restores 100% HP and 100% Energy.\nEssential before Area & Dragon Boss fights!"),
                    GoldPrice = 1200,
                    AllowBuyFive = false,
                    Icon = _shopHeartIcon,
                    Emoji = "❤",
                    OnBuy = (_) =>
                    {
                        if (_stats == null || _stats.goldCoins < 1200) return;
                        _stats.goldCoins -= 1200;
                        _stats.currentHp = _stats.maxHp;
                        _stats.currentEnergy = _stats.maxEnergy;
                        _stats.SaveUpgrades();
                        ShowToast(L("Đã dùng Bình Hồi Phục Đại — Hồi đầy 100% HP & Nội Năng!", "Full HP & Energy restored!"), new Color(0.45f, 1.0f, 0.65f));
                    }
                });
                list.Add(new DragonBoyShopItem
                {
                    Name = L("Linh Đan Tụ Khí", "Spirit Essence Pill"),
                    Tag = L("Tu luyện • +1,000 Linh Lực", "Training • +1,000 Essence"),
                    Desc = L("Hấp thụ ngay +1,000 điểm Linh Lực.\nDùng để nâng 4 Chiêu thức & Chỉ số tại Sư Phụ Võ Đạo.", "Grants +1,000 Spirit Essence immediately.\nUse at the Skill Master."),
                    GoldPrice = 4500,
                    AllowBuyFive = true,
                    Icon = _shopStarIcon,
                    Emoji = "✦",
                    OnBuy = (qty) =>
                    {
                        int cost = 4500 * qty;
                        if (_stats == null || _stats.goldCoins < cost) return;
                        _stats.goldCoins -= cost;
                        _stats.skillPoints += 1000L * qty;
                        _stats.SaveUpgrades();
                        ShowToast(L($"Đã mua x{qty} Linh Đan: +{1000 * qty:N0} Linh Lực!", $"Purchased x{qty} Spirit Pill: +{1000 * qty:N0} Essence!"), new Color(0.55f, 0.90f, 1.0f));
                    }
                });
                list.Add(new DragonBoyShopItem
                {
                    Name = L("Đại Linh Đan (+5,000)", "Supreme Spirit Pill (+5,000)"),
                    Tag = L("Tu luyện cao cấp", "High-Tier Training"),
                    Desc = L("Dược phẩm tinh luyện cộng thẳng +5,000 Linh Lực, hỗ trợ đột phá kỹ năng bậc cao.", "Refined elixir granting +5,000 Spirit Essence directly."),
                    GoldPrice = 20000,
                    AllowBuyFive = true,
                    Icon = _shopBoltIcon,
                    Emoji = "⚡",
                    OnBuy = (qty) =>
                    {
                        int cost = 20000 * qty;
                        if (_stats == null || _stats.goldCoins < cost) return;
                        _stats.goldCoins -= cost;
                        _stats.skillPoints += 5000L * qty;
                        _stats.SaveUpgrades();
                        ShowToast(L($"Đã mua x{qty} Đại Linh Đan: +{5000 * qty:N0} Linh Lực!", $"Purchased x{qty} Supreme Pill!"), new Color(0.60f, 0.94f, 1.0f));
                    }
                });
            }
            else if (tab == 1)
            {
                // === 5 BỘ TRANG PHỤC VOXEL MỚI (ÁO + QUẦN + GIÀY + VŨ KHÍ ĐÚNG HỆ) ===
                AddFullGearSetShopItem(list, GearRarity.Green, 1,
                    L("Bộ Thanh Ngọc Phong Vệ (Xanh Lá)", "Jade Wind Sentinel Set (Green)"),
                    L("Xanh Lá • Cầu Vai Trúc • 4 Món", "Green • Bamboo Guard • 4 Pcs"),
                    L("Trọn bộ Thanh Ngọc Phong Vệ: Áo, Quần, Ủng & Vũ Khí đúng Hệ.", "Full Jade Wind Sentinel set: Armor, Greaves, Boots & Class Weapon."),
                    4500, 0);
                AddFullGearSetShopItem(list, GearRarity.Blue, 1,
                    L("Bộ Băng Tinh Kiếm Sĩ (Xanh Dương)", "Glacier Astral Blade Set (Blue)"),
                    L("Xanh Dương • Tinh Thể Băng • 4 Món", "Blue • Ice Crystal • 4 Pcs"),
                    L("Trọn bộ Băng Tinh Kiếm Sĩ: Áo cổ cao kim cương băng, Quần, Ủng & Vũ Khí.", "Full Glacier Astral set: Frost crystal coat, Greaves, Boots & Weapon."),
                    12500, 0);
                AddFullGearSetShopItem(list, GearRarity.Purple, 1,
                    L("Bộ Tinh Vân U Ảnh (Tím)", "Starlight Phantom Set (Purple)"),
                    L("Tím Sử Thi • Chòm Sao Tử Tinh • 4 Món", "Purple Epic • Starlight • 4 Pcs"),
                    L("Trọn bộ Tinh Vân U Ảnh: Áo choàng chòm sao vai cánh vàng, Quần, Ủng & Vũ Khí.", "Full Starlight Phantom set: Constellation coat, Greaves, Boots & Weapon."),
                    28000, 0);
                AddFullGearSetShopItem(list, GearRarity.Orange, 1,
                    L("Bộ Thái Dương Phượng Hoàng (Cam)", "Solar Phoenix Set (Orange)"),
                    L("Cam Truyền Thuyết • Cánh Phượng Hoàng • 4 Món", "Orange Legendary • Phoenix • 4 Pcs"),
                    L("Trọn bộ Thái Dương Phượng Hoàng: Chiến bào mặt trời cánh vàng, Quần, Ủng & Vũ Khí.", "Full Solar Phoenix set: Sun emblem phoenix armor, Greaves, Boots & Weapon."),
                    58000, 0);
                AddFullGearSetShopItem(list, GearRarity.Red, 1,
                    L("Bộ Anh Đào Tu La Tướng (Đỏ)", "Sakura Ashura Shogun Set (Red)"),
                    L("Đỏ Thần Thoại • Mũ Shogun Trăng Vàng • 4 Món", "Red Mythic • Shogun • 4 Pcs"),
                    L("Trọn bộ Anh Đào Tu La Tướng: Giáp Shogun mạch hồng anh đào + Mũ trăng vàng, Quần, Ủng & Vũ Khí.", "Full Sakura Ashura Shogun set: Horned crescent helmet, armor, greaves, boots & weapon."),
                    0, 800);

                list.Add(new DragonBoyShopItem
                {
                    Name = L("Rương Bí Ẩn Xích Long", "Crimson Dragon Mystery Chest"),
                    Tag = L("Trang Bị Đỏ ngẫu nhiên", "Random Mythic Gear"),
                    Desc = L("Mở ngay 1 món Trang Bị Đỏ bất kỳ (Vũ Khí / Áo / Quần / Giày / Cánh) với chỉ số ngẫu nhiên vào Túi Đồ.", "Grants 1 random Crimson Dragon Mythic Gear piece with random stats."),
                    GoldPrice = 68000,
                    AllowBuyFive = false,
                    Icon = RedLootInventory.GetIcon(RedItemKind.CrimsonDragonArmor, GearRarity.Red),
                    Emoji = "🎁",
                    OnBuy = (_) =>
                    {
                        if (_stats == null || _stats.goldCoins < 68000) return;
                        if (RedLootInventory.Items.Count >= RedLootInventory.MaxInventoryCapacity)
                        {
                            ShowToast(L($"Túi Đồ đã đầy ({RedLootInventory.MaxInventoryCapacity}/{RedLootInventory.MaxInventoryCapacity})! Hãy bán bớt đồ dư trước.", $"Bag is full ({RedLootInventory.MaxInventoryCapacity}/{RedLootInventory.MaxInventoryCapacity})! Sell spare gear first."), new Color(1.0f, 0.45f, 0.36f));
                            return;
                        }
                        _stats.goldCoins -= 68000;
                        RedItemKind[] pool =
                        {
                            RedItemKind.CrimsonDragonGauntlets, RedItemKind.CrimsonDragonBlade, RedItemKind.CrimsonDragonOrb,
                            RedItemKind.CrimsonDragonArmor, RedItemKind.CrimsonDragonPants, RedItemKind.CrimsonDragonBoots,
                            RedItemKind.CrimsonDragonWings
                        };
                        var item = RedLootInventory.AddEquipment(pool[UnityEngine.Random.Range(0, pool.Length)], GearRarity.Red);
                        _stats.unreadWardrobeItems++;
                        _stats.SaveUpgrades();
                        ShowToast(L($"Mở Rương nhận: {RedLootInventory.GetItemName(item.kind, item.rarity, item.styleVariant)}!", $"Opened: {RedLootInventory.GetItemName(item.kind, item.rarity, item.styleVariant)}!"), new Color(1.0f, 0.82f, 0.32f));
                    }
                });
                list.Add(new DragonBoyShopItem
                {
                    Name = L("Rương Vũ Khí Đúng Hệ", "Class Weapon Mythic Chest"),
                    Tag = L("Đảm bảo đúng Hệ đang dùng", "Guaranteed Current Class"),
                    Desc = L("Mở ra ngay Vũ Khí Đỏ tương ứng với Hệ nhân vật hiện tại của bạn (Tu La / Kiếm Thánh / Long Tộc).", "Guaranteed Mythic Weapon matching your active hero class."),
                    BlueDiamondPrice = 450,
                    AllowBuyFive = false,
                    Icon = RedLootInventory.GetIcon(_player != null && _player.currentClass == HeroClass.KiemThanh ? RedItemKind.CrimsonDragonBlade : (_player != null && _player.currentClass == HeroClass.LongToc ? RedItemKind.CrimsonDragonOrb : RedItemKind.CrimsonDragonGauntlets), GearRarity.Red),
                    Emoji = "⚔",
                    OnBuy = (_) =>
                    {
                        if (_stats == null || _stats.diamonds < 450) return;
                        if (RedLootInventory.Items.Count >= RedLootInventory.MaxInventoryCapacity)
                        {
                            ShowToast(L($"Túi Đồ đã đầy ({RedLootInventory.MaxInventoryCapacity}/{RedLootInventory.MaxInventoryCapacity})! Hãy bán bớt đồ dư trước.", $"Bag is full ({RedLootInventory.MaxInventoryCapacity}/{RedLootInventory.MaxInventoryCapacity})! Sell spare gear first."), new Color(1.0f, 0.45f, 0.36f));
                            return;
                        }
                        _stats.diamonds -= 450;
                        RedItemKind wk = _player != null && _player.currentClass == HeroClass.KiemThanh
                            ? RedItemKind.CrimsonDragonBlade
                            : (_player != null && _player.currentClass == HeroClass.LongToc ? RedItemKind.CrimsonDragonOrb : RedItemKind.CrimsonDragonGauntlets);
                        var item = RedLootInventory.AddEquipment(wk, GearRarity.Red);
                        _stats.unreadWardrobeItems++;
                        _stats.SaveUpgrades();
                        ShowToast(L($"Nhận Vũ Khí Đỏ: {RedLootInventory.GetItemName(item.kind, item.rarity, item.styleVariant)}!", $"Received: {RedLootInventory.GetItemName(item.kind, item.rarity, item.styleVariant)}!"), new Color(1.0f, 0.82f, 0.32f));
                    }
                });
            }
            return list;
        }

        private void AddFullGearSetShopItem(List<DragonBoyShopItem> list, GearRarity rarity, int styleVariant, string name, string tag, string desc, int goldPrice, int diamondPrice)
        {
            list.Add(new DragonBoyShopItem
            {
                Name = name,
                Tag = tag,
                Desc = desc,
                GoldPrice = goldPrice,
                BlueDiamondPrice = diamondPrice,
                AllowBuyFive = false,
                Icon = RedLootInventory.GetIcon(RedItemKind.CrimsonDragonArmor, rarity, styleVariant),
                Emoji = "🛡",
                OnBuy = (_) =>
                {
                    if (_stats == null) return;
                    if (goldPrice > 0 && _stats.goldCoins < goldPrice) return;
                    if (diamondPrice > 0 && _stats.diamonds < diamondPrice) return;
                    if (RedLootInventory.Items.Count + 4 > RedLootInventory.MaxInventoryCapacity)
                    {
                        ShowToast(L("Túi Đồ cần trống ít nhất 4 ô để nhận trọn bộ! Hãy bán bớt đồ dư trước.", "Need at least 4 free bag slots for a full set! Sell spare gear first."), new Color(1.0f, 0.45f, 0.36f));
                        return;
                    }
                    if (goldPrice > 0) _stats.goldCoins -= goldPrice;
                    if (diamondPrice > 0) _stats.diamonds -= diamondPrice;

                    RedItemKind weaponKind = _player != null && _player.currentClass == HeroClass.KiemThanh
                        ? RedItemKind.CrimsonDragonBlade
                        : (_player != null && _player.currentClass == HeroClass.LongToc ? RedItemKind.CrimsonDragonOrb : RedItemKind.CrimsonDragonGauntlets);

                    RedLootInventory.AddEquipment(RedItemKind.CrimsonDragonArmor, rarity, styleVariant);
                    RedLootInventory.AddEquipment(RedItemKind.CrimsonDragonPants, rarity, styleVariant);
                    RedLootInventory.AddEquipment(RedItemKind.CrimsonDragonBoots, rarity, styleVariant);
                    RedLootInventory.AddEquipment(weaponKind, rarity, styleVariant);
                    _stats.unreadWardrobeItems += 4;
                    _stats.SaveUpgrades();

                    ShowToast(L($"Đã mua trọn {name}! Mở Túi Đồ để trang bị ngay.", $"Purchased full {name}! Open Bag to equip."), RedLootInventory.GetRarityColor(rarity), 4.0f);
                }
            });
        }

        private void DrawPill(Rect r, Color col)
        {
            Color prev = GUI.color;
            GUI.color = col;
            if (r.width <= r.height + 1f)
            {
                GUI.DrawTexture(r, _circleTex, ScaleMode.StretchToFill, true);
            }
            else
            {
                float d = r.height;
                float rad = d * 0.5f;
                GUI.DrawTexture(new Rect(r.x, r.y, d, d), _circleTex, ScaleMode.StretchToFill, true);
                GUI.DrawTexture(new Rect(r.xMax - d, r.y, d, d), _circleTex, ScaleMode.StretchToFill, true);
                GUI.DrawTexture(new Rect(r.x + rad, r.y, r.width - d, d), Texture2D.whiteTexture, ScaleMode.StretchToFill, true);
            }
            GUI.color = prev;
        }

        private void DrawMerchantWindow(float sw, float sh, float uiScale)
        {
            // Nền tối dịu ngoài cửa sổ
            DrawBox(new Rect(0f, 0f, sw, sh), new Color(0.02f, 0.02f, 0.07f, 0.56f));

            // Giữ đúng 100% tỉ lệ khung ảnh mẫu sakura_shop_frame.png (997 x 660 -> aspect = 1.5106)
            const float frameAspect = 997f / 660f;
            float h = Mathf.Min(sh * 0.88f, 610f * uiScale);
            float w = h * frameAspect;
            if (w > sw * 0.92f)
            {
                w = sw * 0.92f;
                h = w / frameAspect;
            }
            float rx = (sw - w) * 0.5f;
            float ry = (sh - h) * 0.50f;
            _activeWindowRect = new Rect(rx, ry, w, h);
            float k = h / 660f; // Tỉ lệ chuẩn hóa theo khung ảnh gốc

            // Vẽ toàn bộ khung Sakura Shop 2D vẽ tay 100% chuẩn ảnh mẫu
            if (_shopFrameTex != null)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(_activeWindowRect, _shopFrameTex, ScaleMode.StretchToFill, true);
            }
            else
            {
                DrawBox(new Rect(rx - 2.5f, ry - 2.5f, w + 5f, h + 5f), new Color(0.98f, 0.82f, 0.42f, 0.98f));
                GUI.color = Color.white;
                GUI.DrawTexture(_activeWindowRect, _panelGradTex, ScaleMode.StretchToFill, true);
            }

            // 1. Tiêu đề nằm chính giữa bảng gỗ hoa anh đào + icon xe đẩy trắng sắc nét
            Rect titleRect = new Rect(rx + w * 0.21f, ry + h * 0.024f, w * 0.58f, h * 0.088f);
            string titleTxt = L("CỬA HÀNG ANH ĐÀO — MUA & BÁN", "SAKURA SHOP — BUY & SELL");
            _titleStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(25f * k));
            float tTextW = _titleStyle.CalcSize(new GUIContent(titleTxt)).x;
            float cartS = 28f * k;
            float titleTotalW = (_shopCartIcon != null ? cartS + 10f * k : 0f) + tTextW;
            float txStart = titleRect.x + (titleRect.width - titleTotalW) * 0.5f;
            if (_shopCartIcon != null)
            {
                GUI.color = new Color(1.0f, 0.96f, 0.88f);
                GUI.DrawTexture(new Rect(txStart, titleRect.y + (titleRect.height - cartS) * 0.5f, cartS, cartS), _shopCartIcon, ScaleMode.ScaleToFit, true);
                txStart += cartS + 10f * k;
            }
            GUI.color = new Color(1.0f, 0.96f, 0.86f);
            _titleStyle.alignment = TextAnchor.MiddleLeft;
            GUI.Label(new Rect(txStart, titleRect.y, tTextW + 10f, titleRect.height), titleTxt, _titleStyle);
            _titleStyle.alignment = TextAnchor.MiddleCenter;

            // 2. Nút đóng X đỏ bóng viền trắng góc trên phải (khớp vị trí ảnh mẫu)
            float closeS = 44f * k;
            Rect closeRect = new Rect(rx + w * 0.920f, ry + h * 0.072f, closeS, closeS);
            DrawBox(new Rect(closeRect.x - 2.2f, closeRect.y - 2.2f, closeS + 4.4f, closeS + 4.4f), new Color(1.0f, 0.96f, 0.96f, 0.98f));
            GUI.color = Color.white;
            GUI.DrawTexture(closeRect, _glossyRedCloseTex, ScaleMode.StretchToFill, true);
            _btnStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(20f * k));
            GUI.color = Color.white;
            GUI.Label(closeRect, "✕", _btnStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(closeRect, "")) _activePanelNpc = WorldNpcKind.None;
            GUI.color = Color.white;

            // 3. Thanh tiền tệ dạng viên thuốc bo tròn 2 đầu chuẩn ảnh mẫu — CHỈ HIỂN THỊ Gold | Blue Diamonds (bỏ Dragon Orbs!)
            if (_stats != null)
            {
                Texture2D gTex = RedLootInventory.GetGoldCoinIcon();
                Texture2D bTex = RedLootInventory.GetBlueDiamondIcon();
                string goldStr = L($"Vàng: {_stats.goldCoins:N0}", $"Gold: {_stats.goldCoins:N0}");
                string diaStr = L($"Kim Cương: {_stats.diamonds:N0}", $"Blue Diamonds: {_stats.diamonds:N0}");

                _badgeStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(15.5f * k));
                float icoS = 22f * k;
                float gTextW = _badgeStyle.CalcSize(new GUIContent(goldStr)).x;
                float dTextW = _badgeStyle.CalcSize(new GUIContent(diaStr)).x;
                float sidePad = 24f * k;
                float midGap = 28f * k;
                float contentW = (icoS + 6f * k + gTextW) + midGap + (icoS + 6f * k + dTextW);
                float curPillW = Mathf.Min(w * 0.74f, Mathf.Max(w * 0.44f, contentW + sidePad * 2f));
                float curPillH = h * 0.058f;
                Rect curPillRect = new Rect(rx + (w - curPillW) * 0.5f, ry + h * 0.127f, curPillW, curPillH);

                DrawPill(new Rect(curPillRect.x - 1.5f, curPillRect.y - 1.5f, curPillRect.width + 3f, curPillRect.height + 3f), new Color(0.96f, 0.80f, 0.38f, 0.62f));
                DrawPill(curPillRect, new Color(0.06f, 0.07f, 0.16f, 0.96f));

                float cx = curPillRect.x + (curPillRect.width - contentW) * 0.5f;
                float cy = curPillRect.y;

                // Mục 1: Gold
                if (gTex != null)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(cx, cy + (curPillH - icoS) * 0.5f, icoS, icoS), gTex, ScaleMode.ScaleToFit, true);
                }
                cx += icoS + 6f * k;
                _badgeStyle.alignment = TextAnchor.MiddleLeft;
                GUI.color = new Color(1.0f, 0.90f, 0.46f);
                GUI.Label(new Rect(cx, cy, gTextW + 6f, curPillH), goldStr, _badgeStyle);
                cx += gTextW + midGap * 0.5f;

                // Vạch phân cách | mảnh chính giữa
                GUI.color = new Color(0.85f, 0.86f, 0.95f, 0.48f);
                GUI.DrawTexture(new Rect(cx, cy + 7f * k, 1.4f, curPillH - 14f * k), Texture2D.whiteTexture);
                cx += midGap * 0.5f;

                // Mục 2: Blue Diamonds
                if (bTex != null)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(cx, cy + (curPillH - icoS) * 0.5f, icoS, icoS), bTex, ScaleMode.ScaleToFit, true);
                }
                cx += icoS + 6f * k;
                GUI.color = new Color(1.0f, 0.94f, 0.72f);
                GUI.Label(new Rect(cx, cy, dTextW + 6f, curPillH), diaStr, _badgeStyle);
                _badgeStyle.alignment = TextAnchor.MiddleCenter;
                GUI.color = Color.white;
            }

            // 4. 3 Tab viên thuốc bóng bẩy nổi khối nằm đúng vùng đỉnh khung (Items | Chests | Sell Spare)
            float tabY = ry + h * 0.200f;
            float tabH = h * 0.074f;
            float tabGap = w * 0.018f;
            float tabTotalW = w * 0.745f;
            float tabStartX = rx + (w - tabTotalW) * 0.5f;
            float tabW = (tabTotalW - tabGap * 2f) / 3f;

            DrawSakuraPillTab(new Rect(tabStartX, tabY, tabW, tabH), L("Vật Phẩm", "Items"), _merchantTab == 0, k, () => { _merchantTab = 0; _merchantSelectedIndex = 0; _panelScrollPos = Vector2.zero; });
            DrawSakuraPillTab(new Rect(tabStartX + tabW + tabGap, tabY, tabW, tabH), L("Trang Bị & Rương", "Gear & Chests"), _merchantTab == 1, k, () => { _merchantTab = 1; _merchantSelectedIndex = 0; _panelScrollPos = Vector2.zero; });
            DrawSakuraPillTab(new Rect(tabStartX + (tabW + tabGap) * 2f, tabY, tabW, tabH), L("Bán Đồ Dư", "Sell Spare"), _merchantTab == 2, k, () => { _merchantTab = 2; _merchantSelectedIndex = 0; _panelScrollPos = Vector2.zero; });

            // 5. Cột trái & Cột phải khớp lọt lòng 2 khung mảnh có sẵn trong sakura_shop_frame.png!
            Rect leftRect = new Rect(rx + w * 0.050f, ry + h * 0.326f, w * 0.464f, h * 0.556f);
            Rect rightRect = new Rect(rx + w * 0.554f, ry + h * 0.316f, w * 0.402f, h * 0.628f);

            if (_merchantTab == 2)
                DrawDragonBoySellSplit(leftRect, rightRect, k * 1.12f);
            else
                DrawDragonBoyBuySplit(leftRect, rightRect, k * 1.12f);

            GUI.color = Color.white;
        }

        private void DrawCurrencyInlineSegment(Rect r, Texture2D icon, float icoS, string text, Color textCol)
        {
            float tx = r.x + 12f;
            if (icon != null)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(tx, r.y + (r.height - icoS) * 0.5f, icoS, icoS), icon, ScaleMode.ScaleToFit, true);
                tx += icoS + 5f;
            }
            GUI.color = textCol;
            _badgeStyle.alignment = TextAnchor.MiddleLeft;
            GUI.Label(new Rect(tx, r.y, r.xMax - tx - 6f, r.height), text, _badgeStyle);
            _badgeStyle.alignment = TextAnchor.MiddleCenter;
        }

        private void DrawSakuraPillTab(Rect r, string label, bool selected, float uiScale, Action onClick)
        {
            if (selected)
            {
                DrawPill(new Rect(r.x - 3f, r.y - 3f, r.width + 6f, r.height + 6f), new Color(1.0f, 0.86f, 0.36f, 0.42f));
                DrawPill(new Rect(r.x - 1.5f, r.y - 1.5f, r.width + 3f, r.height + 3f), new Color(1.0f, 0.94f, 0.64f, 0.98f));
                GUI.color = Color.white;
                GUI.DrawTexture(r, _glossyGoldPillTex, ScaleMode.StretchToFill, true);
            }
            else
            {
                DrawPill(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(0.46f, 0.52f, 0.78f, 0.48f));
                GUI.color = Color.white;
                GUI.DrawTexture(r, _glossyDarkPillTex, ScaleMode.StretchToFill, true);
            }

            _btnStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(14f * uiScale));
            GUI.color = selected ? Color.white : new Color(0.84f, 0.88f, 0.98f);
            GUI.Label(r, label, _btnStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(r, "")) onClick?.Invoke();
            GUI.color = Color.white;
        }

        private void DrawDragonBoyBuySplit(Rect leftRect, Rect rightRect, float uiScale)
        {
            var catalog = BuildDragonBoyShopCatalog(_merchantTab);
            if (catalog.Count == 0) return;
            _merchantSelectedIndex = Mathf.Clamp(_merchantSelectedIndex, 0, catalog.Count - 1);

            // Cột trái: Vẽ trực tiếp bên trong khung mảnh có sẵn của sakura_shop_frame.png
            float rowH = 74f * uiScale;
            float gap = 10f * uiScale;
            float pad = 8f * uiScale;
            Rect innerView = new Rect(leftRect.x + pad, leftRect.y + pad, leftRect.width - pad * 2f, leftRect.height - pad * 2f);
            Rect contentRect = new Rect(0f, 0f, innerView.width - 10f, catalog.Count * (rowH + gap));

            Texture2D goldTex = RedLootInventory.GetGoldCoinIcon();
            Texture2D blueTex = RedLootInventory.GetBlueDiamondIcon();

            _panelScrollPos = GUI.BeginScrollView(innerView, _panelScrollPos, contentRect);
            for (int i = 0; i < catalog.Count; i++)
            {
                var item = catalog[i];
                bool sel = (i == _merchantSelectedIndex);
                Rect r = new Rect(8f, i * (rowH + gap) + 5f, contentRect.width - 16f, rowH - 8f);

                if (sel)
                {
                    DrawBox(new Rect(r.x - 4f, r.y - 4f, r.width + 8f, r.height + 8f), new Color(1.0f, 0.86f, 0.38f, 0.34f));
                    DrawBox(new Rect(r.x - 1.8f, r.y - 1.8f, r.width + 3.6f, r.height + 3.6f), new Color(1.0f, 0.90f, 0.48f, 0.98f));
                    GUI.color = Color.white;
                    GUI.DrawTexture(r, _selectedCardTex, ScaleMode.StretchToFill, true);
                }
                else
                {
                    DrawBox(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(0.40f, 0.46f, 0.68f, 0.42f));
                    DrawBox(r, new Color(0.18f, 0.21f, 0.38f, 0.90f));
                }

                float icoS = rowH - 22f * uiScale;
                Rect icoR = new Rect(r.x + 10f * uiScale, r.y + (r.height - icoS) * 0.5f, icoS, icoS);
                DrawBox(new Rect(icoR.x - 1.5f, icoR.y - 1.5f, icoS + 3f, icoS + 3f), sel ? new Color(1.0f, 0.88f, 0.42f, 0.98f) : new Color(0.72f, 0.64f, 0.46f, 0.65f));
                DrawBox(icoR, new Color(0.12f, 0.14f, 0.28f, 0.96f));
                if (item.Icon != null)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(icoR.x + 4f, icoR.y + 4f, icoR.width - 8f, icoR.height - 8f), item.Icon, ScaleMode.ScaleToFit, true);
                }
                else
                {
                    _titleStyle.fontSize = Mathf.Max(20, Mathf.RoundToInt(25f * uiScale));
                    GUI.color = new Color(1.0f, 0.86f, 0.26f);
                    GUI.Label(icoR, item.Emoji, _titleStyle);
                }

                float tx = icoR.xMax + 14f * uiScale;
                float tw = r.width - (tx - r.x) - 10f * uiScale;
                _labelStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(14.2f * uiScale));
                GUI.color = Color.white;
                GUI.Label(new Rect(tx, r.y + 11f * uiScale, tw, 24f * uiScale), item.Name, _labelStyle);

                float pIcoS = 16f * uiScale;
                float py = r.y + 39f * uiScale;
                Texture2D pTex = item.BlueDiamondPrice > 0 ? blueTex : goldTex;
                if (pTex != null)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(tx, py + 2f, pIcoS, pIcoS), pTex, ScaleMode.ScaleToFit, true);
                }
                string priceStr = item.BlueDiamondPrice > 0
                    ? L($"{item.BlueDiamondPrice:N0} KC Xanh", $"{item.BlueDiamondPrice:N0} Diamonds")
                    : L($"{item.GoldPrice:N0} Vàng", $"{item.GoldPrice:N0} Gold");
                _labelStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12.2f * uiScale));
                GUI.color = item.BlueDiamondPrice > 0 ? new Color(0.58f, 0.96f, 1.0f) : new Color(1.0f, 0.88f, 0.36f);
                GUI.Label(new Rect(tx + pIcoS + 6f * uiScale, py, tw - pIcoS - 6f, 22f * uiScale), priceStr, _labelStyle);

                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(r, "")) _merchantSelectedIndex = i;
                GUI.color = Color.white;
            }
            GUI.EndScrollView();

            // Cột phải: Vẽ trực tiếp bên trong khung phải có sẵn của sakura_shop_frame.png
            var cur = catalog[_merchantSelectedIndex];
            float rx = rightRect.x + 18f * uiScale;
            float rw = rightRect.width - 36f * uiScale;
            float ry = rightRect.y + 20f * uiScale;

            // Hào quang vàng xoay tỏa mềm phía sau khung icon tím nổi khối
            float bigIco = 76f * uiScale;
            Vector2 bigCenter = new Vector2(rightRect.x + rightRect.width * 0.5f, ry + bigIco * 0.5f);
            float glowS = bigIco * 2.10f;
            GUI.color = new Color(1f, 1f, 1f, 0.75f + 0.14f * Mathf.Sin(Time.time * 3.2f));
            GUI.DrawTexture(new Rect(bigCenter.x - glowS * 0.5f, bigCenter.y - glowS * 0.5f, glowS, glowS), _goldGlowTex, ScaleMode.ScaleToFit, true);
            GUI.color = Color.white;

            Rect bigIcoR = new Rect(bigCenter.x - bigIco * 0.5f, ry, bigIco, bigIco);
            DrawBox(new Rect(bigIcoR.x - 2.8f, bigIcoR.y - 2.8f, bigIco + 5.6f, bigIco + 5.6f), new Color(1.0f, 0.86f, 0.42f, 0.98f));
            GUI.color = Color.white;
            GUI.DrawTexture(bigIcoR, _purpleIconBoxTex, ScaleMode.StretchToFill, true);
            if (cur.Icon != null)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(bigIcoR.x + 6f, bigIcoR.y + 6f, bigIco - 12f, bigIco - 12f), cur.Icon, ScaleMode.ScaleToFit, true);
            }
            else
            {
                _titleStyle.fontSize = Mathf.Max(28, Mathf.RoundToInt(36f * uiScale));
                GUI.color = new Color(1.0f, 0.88f, 0.24f);
                GUI.Label(bigIcoR, cur.Emoji, _titleStyle);
            }

            // Tên món vàng kem lớn căn giữa
            ry += bigIco + 14f * uiScale;
            _titleStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(17.5f * uiScale));
            GUI.color = new Color(1.0f, 0.95f, 0.68f);
            GUI.Label(new Rect(rx, ry, rw, 26f * uiScale), cur.Name, _titleStyle);

            // Nhãn Tag viên thuốc tím có 2 ngôi sao ✦ ... ✦
            ry += 28f * uiScale;
            string tagTxt = $"✦   {cur.Tag}   ✦";
            _badgeStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.6f * uiScale));
            float tagW = Mathf.Min(rw, _badgeStyle.CalcSize(new GUIContent(tagTxt)).x + 30f * uiScale);
            Rect tagR = new Rect(rightRect.x + (rightRect.width - tagW) * 0.5f, ry, tagW, 25f * uiScale);
            DrawPill(tagR, new Color(0.36f, 0.24f, 0.62f, 0.95f));
            GUI.color = new Color(0.95f, 0.90f, 1.0f);
            GUI.Label(tagR, tagTxt, _badgeStyle);

            // Mô tả căn trái gọn gàng (chuẩn bố cục ảnh mẫu)
            ry += 34f * uiScale;
            _labelStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12.2f * uiScale));
            GUI.color = new Color(0.88f, 0.92f, 0.99f);
            GUI.Label(new Rect(rx + 6f, ry, rw - 12f, 76f * uiScale), cur.Desc, _labelStyle);

            // Đường kẻ ngang mờ + viên thoi vàng ◆ ở giữa
            float btnH = 44f * uiScale;
            float btnY = rightRect.yMax - btnH - 18f * uiScale;
            float sepY = btnY - 46f * uiScale;
            GUI.color = new Color(0.88f, 0.76f, 0.42f, 0.32f);
            GUI.DrawTexture(new Rect(rx + 8f, sepY, rw - 16f, 1.2f), Texture2D.whiteTexture);
            GUI.color = new Color(1.0f, 0.86f, 0.42f, 0.96f);
            _badgeStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.5f * uiScale));
            GUI.Label(new Rect(rightRect.x + rightRect.width * 0.5f - 10f, sepY - 9f, 20f, 18f), "◆", _badgeStyle);

            // Dòng Giá căn giữa có icon xu vàng / kim cương thật ngay giữa!
            string priceLblPrefix = L("Giá:", "Price:");
            string priceNum = cur.BlueDiamondPrice > 0
                ? L($"{cur.BlueDiamondPrice:N0} KC Xanh", $"{cur.BlueDiamondPrice:N0} Diamonds")
                : L($"{cur.GoldPrice:N0} Vàng", $"{cur.GoldPrice:N0} Gold");
            _titleStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(13.8f * uiScale));
            float preW = _titleStyle.CalcSize(new GUIContent(priceLblPrefix)).x;
            float numW = _titleStyle.CalcSize(new GUIContent(priceNum)).x;
            float pIcoSize = 18f * uiScale;
            float totalPriceW = preW + 8f + pIcoSize + 5f + numW;
            float pxStart = rightRect.x + (rightRect.width - totalPriceW) * 0.5f;
            float pyPrice = btnY - 32f * uiScale;

            GUI.color = new Color(0.92f, 0.94f, 1.0f);
            GUI.Label(new Rect(pxStart, pyPrice, preW + 4f, 24f * uiScale), priceLblPrefix, _titleStyle);
            Texture2D curPTex = cur.BlueDiamondPrice > 0 ? blueTex : goldTex;
            if (curPTex != null)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(pxStart + preW + 6f, pyPrice + (24f * uiScale - pIcoSize) * 0.5f, pIcoSize, pIcoSize), curPTex, ScaleMode.ScaleToFit, true);
            }
            GUI.color = cur.BlueDiamondPrice > 0 ? new Color(0.58f, 0.96f, 1.0f) : new Color(1.0f, 0.90f, 0.44f);
            GUI.Label(new Rect(pxStart + preW + 6f + pIcoSize + 5f, pyPrice, numW + 6f, 24f * uiScale), priceNum, _titleStyle);

            bool can1 = cur.BlueDiamondPrice > 0
                ? (_stats != null && _stats.diamonds >= cur.BlueDiamondPrice)
                : (_stats != null && _stats.goldCoins >= cur.GoldPrice);

            if (cur.AllowBuyFive)
            {
                bool can5 = _stats != null && _stats.goldCoins >= cur.GoldPrice * 5;
                float bw = (rw - 14f * uiScale) * 0.5f;
                DrawSakuraPillActionBtn(new Rect(rx, btnY, bw, btnH), L("MUA x1", "BUY x1"), can1, true, uiScale, () => cur.OnBuy?.Invoke(1));
                DrawSakuraPillActionBtn(new Rect(rx + bw + 14f * uiScale, btnY, bw, btnH), L("MUA x5", "BUY x5"), can5, false, uiScale, () => cur.OnBuy?.Invoke(5));
            }
            else
            {
                DrawSakuraPillActionBtn(new Rect(rx + rw * 0.12f, btnY, rw * 0.76f, btnH), L("MUA NGAY", "BUY NOW"), can1, false, uiScale, () => cur.OnBuy?.Invoke(1));
            }
        }

        private void DrawForgedQuickSellBtn(Rect r, string title, string subGold, bool interactable, Texture2D activeTex, Color borderCol, float uiScale, Action onClick)
        {
            if (interactable)
            {
                DrawBox(new Rect(r.x - 1.5f, r.y - 1.5f, r.width + 3f, r.height + 3f), borderCol);
                GUI.color = Color.white;
                GUI.DrawTexture(r, activeTex, ScaleMode.StretchToFill, true);
                GUI.color = new Color(1f, 1f, 1f, 0.14f);
                GUI.DrawTexture(new Rect(r.x + 6f, r.y + 2f, r.width - 12f, 1.2f), Texture2D.whiteTexture);
            }
            else
            {
                DrawBox(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(0.32f, 0.34f, 0.42f, 0.48f));
                DrawBox(r, new Color(0.11f, 0.12f, 0.18f, 0.88f));
            }

            if (!string.IsNullOrEmpty(subGold))
            {
                _btnStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.4f * uiScale));
                GUI.color = interactable ? new Color(0.98f, 0.98f, 0.95f) : new Color(0.55f, 0.58f, 0.66f);
                GUI.Label(new Rect(r.x + 4f, r.y + 3f * uiScale, r.width - 8f, 18f * uiScale), title, _btnStyle);

                _badgeStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.2f * uiScale));
                GUI.color = interactable ? new Color(1.0f, 0.90f, 0.44f) : new Color(0.46f, 0.48f, 0.56f);
                GUI.Label(new Rect(r.x + 4f, r.y + 20f * uiScale, r.width - 8f, 16f * uiScale), subGold, _badgeStyle);
            }
            else
            {
                _btnStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.6f * uiScale));
                GUI.color = interactable ? new Color(0.98f, 0.98f, 0.95f) : new Color(0.55f, 0.58f, 0.66f);
                GUI.Label(r, title, _btnStyle);
            }

            if (interactable)
            {
                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(r, "")) onClick?.Invoke();
            }
            GUI.color = Color.white;
        }

        private void DrawDragonBoySellSplit(Rect leftRect, Rect rightRect, float uiScale)
        {
            // CHỈ HIỆN TRANG BỊ CHƯA MẶC — ẨN TUYỆT ĐỐI TOÀN BỘ ĐỒ ĐANG MẶC TRÊN NGƯỜI!
            var items = RedLootInventory.Items;
            _reusableSellList.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null && RedLootInventory.CanSellItem(items[i]))
                    _reusableSellList.Add(items[i]);
            }

            int greenCnt = RedLootInventory.CountSellableByRarity(GearRarity.Green, out int greenGold);
            int blueCnt = RedLootInventory.CountSellableByRarity(GearRarity.Blue, out int blueGold);

            float pad = 10f * uiScale;
            float quickH = 40f * uiScale;
            float quickY = leftRect.yMax - pad - quickH;
            float quickGap = 8f * uiScale;
            float quickW = (leftRect.width - pad * 2f - quickGap) * 0.5f;

            // 2 Nút Bán Nhanh Xanh Lá & Bán Nhanh Xanh Dương nằm cố định dưới đáy cột trái
            DrawForgedQuickSellBtn(
                new Rect(leftRect.x + pad, quickY, quickW, quickH),
                L($"♻ Bán Nhanh Xanh Lá ({greenCnt})", $"♻ Quick Sell Green ({greenCnt})"),
                greenCnt > 0 ? L($"+{greenGold:N0} Xu Vàng", $"+{greenGold:N0} Gold") : L("Trống", "None"),
                greenCnt > 0 && _stats != null,
                _forgedJadeBtnTex,
                new Color(0.42f, 0.88f, 0.56f, 0.92f),
                uiScale,
                () =>
                {
                    if (_stats == null) return;
                    int earned = RedLootInventory.QuickSellByRarity(GearRarity.Green, _stats, out int soldCnt);
                    if (soldCnt > 0)
                    {
                        _merchantSelectedIndex = 0;
                        ShowToast(L($"Đã bán nhanh {soldCnt} món Xanh Lá: +{earned:N0} Xu Vàng!",
                            $"Quick-sold {soldCnt} Green items: +{earned:N0} Gold!"), new Color(0.46f, 0.96f, 0.62f));
                    }
                });

            DrawForgedQuickSellBtn(
                new Rect(leftRect.x + pad + quickW + quickGap, quickY, quickW, quickH),
                L($"♻ Bán Nhanh Xanh Dương ({blueCnt})", $"♻ Quick Sell Blue ({blueCnt})"),
                blueCnt > 0 ? L($"+{blueGold:N0} Xu Vàng", $"+{blueGold:N0} Gold") : L("Trống", "None"),
                blueCnt > 0 && _stats != null,
                _forgedCobaltBtnTex,
                new Color(0.48f, 0.82f, 1.0f, 0.92f),
                uiScale,
                () =>
                {
                    if (_stats == null) return;
                    int earned = RedLootInventory.QuickSellByRarity(GearRarity.Blue, _stats, out int soldCnt);
                    if (soldCnt > 0)
                    {
                        _merchantSelectedIndex = 0;
                        ShowToast(L($"Đã bán nhanh {soldCnt} món Xanh Dương: +{earned:N0} Xu Vàng!",
                            $"Quick-sold {soldCnt} Blue items: +{earned:N0} Gold!"), new Color(0.54f, 0.86f, 1.0f));
                    }
                });

            Rect listAreaRect = new Rect(leftRect.x + pad, leftRect.y + pad, leftRect.width - pad * 2f, Mathf.Max(60f, quickY - leftRect.y - pad - 8f * uiScale));

            if (_reusableSellList.Count == 0)
            {
                _titleStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(13.2f * uiScale));
                GUI.color = new Color(0.78f, 0.84f, 0.94f);
                GUI.Label(listAreaRect, L("Không có trang bị chưa mặc để bán.\n(Đồ đang mặc trên người được khóa an toàn)", "No unequipped items to sell.\n(Equipped gear is safely locked)"), _titleStyle);
                GUI.color = new Color(0.68f, 0.74f, 0.86f);
                GUI.Label(rightRect, L("Chọn trang bị dư trong Túi Đồ\nđể bán lấy Xu Vàng.", "Select spare gear in Bag\nto sell for Gold Coins."), _titleStyle);
                GUI.color = Color.white;
                return;
            }

            _merchantSelectedIndex = Mathf.Clamp(_merchantSelectedIndex, 0, _reusableSellList.Count - 1);

            float rowH = 68f * uiScale;
            float gap = 8f * uiScale;
            Rect contentRect = new Rect(0f, 0f, listAreaRect.width - 10f, _reusableSellList.Count * (rowH + gap));

            _panelScrollPos = GUI.BeginScrollView(listAreaRect, _panelScrollPos, contentRect);
            for (int i = 0; i < _reusableSellList.Count; i++)
            {
                var it = _reusableSellList[i];
                bool sel = (i == _merchantSelectedIndex);
                int gVal = RedLootInventory.GetSellGoldValue(it);
                RedLootInventory.GetTradeSellValue(it, out _, out int dVal);
                Rect r = new Rect(6f, i * (rowH + gap) + 4f, contentRect.width - 12f, rowH - 6f);

                if (sel)
                {
                    DrawBox(new Rect(r.x - 3f, r.y - 3f, r.width + 6f, r.height + 6f), new Color(1.0f, 0.86f, 0.38f, 0.32f));
                    DrawBox(new Rect(r.x - 1.8f, r.y - 1.8f, r.width + 3.6f, r.height + 3.6f), new Color(1.0f, 0.90f, 0.48f, 0.98f));
                    GUI.color = Color.white;
                    GUI.DrawTexture(r, _selectedCardTex, ScaleMode.StretchToFill, true);
                }
                else
                {
                    DrawBox(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(0.40f, 0.46f, 0.68f, 0.42f));
                    DrawBox(r, new Color(0.18f, 0.21f, 0.38f, 0.90f));
                }

                float icoS = rowH - 18f * uiScale;
                Rect icoR = new Rect(r.x + 8f * uiScale, r.y + (r.height - icoS) * 0.5f, icoS, icoS);
                DrawBox(icoR, new Color(0.11f, 0.09f, 0.20f, 0.95f));
                Texture2D tex = RedLootInventory.GetIcon(it.kind, it.rarity, it.styleVariant);
                if (tex != null)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(icoR.x + 3f, icoR.y + 3f, icoR.width - 6f, icoR.height - 6f), tex, ScaleMode.ScaleToFit, true);
                }

                float tx = icoR.xMax + 11f * uiScale;
                float tw = r.width - (tx - r.x) - 8f * uiScale;
                _labelStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(12.8f * uiScale));
                GUI.color = it.rarity == GearRarity.Red ? Color.white : RedLootInventory.GetRarityColor(it.rarity);
                string starSuffix = it.stars > 0 ? $" ★{it.stars}" : "";
                GUI.Label(new Rect(tx, r.y + 8f * uiScale, tw, 22f * uiScale), $"{RedLootInventory.GetItemDisplayName(it)}{starSuffix}", _labelStyle);

                _labelStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.4f * uiScale));
                GUI.color = new Color(1.0f, 0.88f, 0.36f);
                string valStr = dVal > 0 ? L($"+{gVal:N0} Xu Vàng  (hoặc +{dVal} Châu)", $"+{gVal:N0} Gold  (or +{dVal} Orbs)") : L($"+{gVal:N0} Xu Vàng", $"+{gVal:N0} Gold");
                GUI.Label(new Rect(tx, r.y + 34f * uiScale, tw, 20f * uiScale), valStr, _labelStyle);

                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(r, "")) _merchantSelectedIndex = i;
                GUI.color = Color.white;
            }
            GUI.EndScrollView();

            // Cột phải: Chi tiết món đang chọn để bán
            var selIt = _reusableSellList[_merchantSelectedIndex];
            int sellGold = RedLootInventory.GetSellGoldValue(selIt);
            RedLootInventory.GetTradeSellValue(selIt, out _, out int sellDia);
            float rx = rightRect.x + 18f * uiScale;
            float rw = rightRect.width - 36f * uiScale;
            float ry = rightRect.y + 18f * uiScale;

            float bigIco = 74f * uiScale;
            Vector2 bigCenter = new Vector2(rightRect.x + rightRect.width * 0.5f, ry + bigIco * 0.5f);
            float glowS = bigIco * 1.95f;
            GUI.color = new Color(1f, 1f, 1f, 0.68f);
            GUI.DrawTexture(new Rect(bigCenter.x - glowS * 0.5f, bigCenter.y - glowS * 0.5f, glowS, glowS), _goldGlowTex, ScaleMode.ScaleToFit, true);
            GUI.color = Color.white;

            Rect bigIcoR = new Rect(bigCenter.x - bigIco * 0.5f, ry, bigIco, bigIco);
            Color selRarityCol = selIt.rarity == GearRarity.Red ? new Color(1.0f, 0.62f, 0.30f, 0.98f) : RedLootInventory.GetRarityColor(selIt.rarity);
            DrawBox(new Rect(bigIcoR.x - 2.8f, bigIcoR.y - 2.8f, bigIco + 5.6f, bigIco + 5.6f), selRarityCol);
            GUI.color = Color.white;
            GUI.DrawTexture(bigIcoR, _purpleIconBoxTex, ScaleMode.StretchToFill, true);
            Texture2D selTex = RedLootInventory.GetIcon(selIt.kind, selIt.rarity, selIt.styleVariant);
            if (selTex != null)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(bigIcoR.x + 5f, bigIcoR.y + 5f, bigIco - 10f, bigIco - 10f), selTex, ScaleMode.ScaleToFit, true);
            }

            ry += bigIco + 12f * uiScale;
            _titleStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(16.0f * uiScale));
            GUI.color = selIt.rarity == GearRarity.Red ? new Color(1.0f, 0.94f, 0.64f) : selRarityCol;
            string selStars = selIt.stars > 0 ? $" ★{selIt.stars}" : "";
            GUI.Label(new Rect(rx, ry, rw, 26f * uiScale), $"{RedLootInventory.GetItemDisplayName(selIt)}{selStars}", _titleStyle);

            ry += 28f * uiScale;
            string clsTag = $"✦   {RedLootInventory.GetRarityTag(selIt.rarity)} • {RedLootInventory.GetClassRequirementTag(selIt.kind)}   ✦";
            _badgeStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.4f * uiScale));
            float tagW = Mathf.Min(rw, _badgeStyle.CalcSize(new GUIContent(clsTag)).x + 28f * uiScale);
            Rect tagR = new Rect(rightRect.x + (rightRect.width - tagW) * 0.5f, ry, tagW, 24f * uiScale);
            DrawPill(tagR, new Color(0.36f, 0.24f, 0.62f, 0.95f));
            GUI.color = new Color(0.95f, 0.90f, 1.0f);
            GUI.Label(tagR, clsTag, _badgeStyle);

            ry += 30f * uiScale;
            _labelStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12.0f * uiScale));
            GUI.color = new Color(0.88f, 0.92f, 0.99f);
            GUI.Label(new Rect(rx + 6f, ry, rw - 12f, 72f * uiScale), RedLootInventory.GetItemStatSummary(selIt), _labelStyle);

            float btnH = 42f * uiScale;
            float btnY = rightRect.yMax - btnH - 16f * uiScale;
            string recvStr = L($"Giá thu mua: +{sellGold:N0} Xu Vàng", $"Sell Value: +{sellGold:N0} Gold");
            _titleStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(13.5f * uiScale));
            GUI.color = new Color(1.0f, 0.90f, 0.42f);
            GUI.Label(new Rect(rx, btnY - 30f * uiScale, rw, 24f * uiScale), recvStr, _titleStyle);

            string uidCopy = selIt.uid;
            if (sellDia > 0)
            {
                float halfW = (rw - 10f * uiScale) * 0.5f;
                DrawSakuraPillActionBtn(new Rect(rx, btnY, halfW, btnH), L("BÁN LẤY XU VÀNG", "SELL FOR GOLD"), true, false, uiScale, () =>
                {
                    if (_stats == null) return;
                    int earned = RedLootInventory.SellItemForGold(uidCopy, _stats);
                    if (earned > 0)
                        ShowToast(L($"Đã bán nhận +{earned:N0} Xu Vàng!", $"Sold for +{earned:N0} Gold!"), new Color(1.0f, 0.86f, 0.34f));
                });
                DrawSakuraPillActionBtn(new Rect(rx + halfW + 10f * uiScale, btnY, halfW, btnH), L($"BÁN +{sellDia} CHÂU", $"SELL +{sellDia} ORBS"), true, true, uiScale, () =>
                {
                    if (_stats != null && RedLootInventory.TrySellOrTradeItem(uidCopy, _stats, out int g, out int d))
                    {
                        ShowToast(L($"Đã bán nhận +{g:N0} Xu Vàng & +{d} Pháp Châu!",
                            $"Sold for +{g:N0} Gold & +{d} Dragon Orbs!"), new Color(0.58f, 0.92f, 1.0f));
                    }
                });
            }
            else
            {
                DrawSakuraPillActionBtn(new Rect(rx + rw * 0.08f, btnY, rw * 0.84f, btnH), L("BÁN LẤY XU VÀNG", "SELL FOR GOLD"), true, false, uiScale, () =>
                {
                    if (_stats == null) return;
                    int earned = RedLootInventory.SellItemForGold(uidCopy, _stats);
                    if (earned > 0)
                        ShowToast(L($"Đã bán nhận +{earned:N0} Xu Vàng!", $"Sold for +{earned:N0} Gold!"), new Color(1.0f, 0.86f, 0.34f));
                });
            }
        }

        private void DrawSakuraPillActionBtn(Rect r, string label, bool interactable, bool isBlueStyle, float uiScale, Action onClick)
        {
            if (interactable)
            {
                Color borderCol = isBlueStyle ? new Color(0.68f, 0.90f, 1.0f, 0.98f) : new Color(1.0f, 0.92f, 0.56f, 0.98f);
                DrawPill(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, r.height + 4f), borderCol);
                GUI.color = Color.white;
                GUI.DrawTexture(r, isBlueStyle ? _glossyBluePillTex : _glossyGoldPillTex, ScaleMode.StretchToFill, true);
            }
            else
            {
                DrawPill(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(0.36f, 0.38f, 0.48f, 0.55f));
                DrawPill(r, new Color(0.18f, 0.20f, 0.28f, 0.88f));
            }
            _btnStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13.5f * uiScale));
            GUI.color = interactable ? Color.white : new Color(0.60f, 0.62f, 0.72f);
            if (_shopCartIcon != null)
            {
                float cS = 16f * uiScale;
                float lW = _btnStyle.CalcSize(new GUIContent(label)).x;
                float totW = cS + 5f * uiScale + lW;
                float sx = r.x + (r.width - totW) * 0.5f;
                GUI.DrawTexture(new Rect(sx, r.y + (r.height - cS) * 0.5f, cS, cS), _shopCartIcon, ScaleMode.ScaleToFit, true);
                _btnStyle.alignment = TextAnchor.MiddleLeft;
                GUI.Label(new Rect(sx + cS + 5f * uiScale, r.y, lW + 6f, r.height), label, _btnStyle);
                _btnStyle.alignment = TextAnchor.MiddleCenter;
            }
            else
            {
                GUI.Label(r, label, _btnStyle);
            }
            if (interactable)
            {
                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(r, "")) onClick?.Invoke();
            }
            GUI.color = Color.white;
        }

        // =========================================================================
        // 2. GIAO DIỆN NPC THỢ RÈN LONG HỎA — KIM LOẠI RÈN HẮC THIẾT & ĐỒNG ĐỎ (CHỐNG NHỰA)
        // =========================================================================
        private void DrawBlacksmithWindow(float sw, float sh, float uiScale)
        {
            // Màn sương than hồng trầm phía sau
            DrawBox(new Rect(0f, 0f, sw, sh), new Color(0.02f, 0.02f, 0.04f, 0.72f));

            float w = Mathf.Min(sw - 32f, 830f * uiScale);
            float h = Mathf.Min(sh - 36f, 548f * uiScale);
            _activeWindowRect = new Rect((sw - w) * 0.5f, (sh - h) * 0.5f, w, h);

            // Khung Hắc Thiết đa lớp: bóng tối ngoài -> viền đồng rèn -> rãnh thép xám -> tấm sắt rèn nhám
            DrawBox(new Rect(_activeWindowRect.x - 4f, _activeWindowRect.y - 4f, w + 8f, h + 8f), new Color(0.03f, 0.02f, 0.03f, 0.90f));
            DrawBox(new Rect(_activeWindowRect.x - 2.2f, _activeWindowRect.y - 2.2f, w + 4.4f, h + 4.4f), new Color(0.76f, 0.46f, 0.18f, 0.96f));
            DrawBox(new Rect(_activeWindowRect.x - 0.8f, _activeWindowRect.y - 0.8f, w + 1.6f, h + 1.6f), new Color(0.24f, 0.20f, 0.18f, 0.98f));
            GUI.color = Color.white;
            GUI.DrawTexture(_activeWindowRect, _forgedIronPanelTex, ScaleMode.StretchToFill, true);

            // Vệt phản quang kim loại mảnh trên đỉnh tấm rèn + 4 đinh tán góc
            GUI.color = new Color(1.0f, 0.84f, 0.58f, 0.18f);
            GUI.DrawTexture(new Rect(_activeWindowRect.x + 18f, _activeWindowRect.y + 2f, w - 36f, 1.4f), Texture2D.whiteTexture);
            _badgeStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.5f * uiScale));
            GUI.color = new Color(0.84f, 0.56f, 0.24f, 0.88f);
            GUI.Label(new Rect(_activeWindowRect.x + 6f, _activeWindowRect.y + 4f, 16f, 16f), "◆", _badgeStyle);
            GUI.Label(new Rect(_activeWindowRect.xMax - 22f, _activeWindowRect.y + 4f, 16f, 16f), "◆", _badgeStyle);
            GUI.Label(new Rect(_activeWindowRect.x + 6f, _activeWindowRect.yMax - 20f, 16f, 16f), "◆", _badgeStyle);
            GUI.Label(new Rect(_activeWindowRect.xMax - 22f, _activeWindowRect.yMax - 20f, 16f, 16f), "◆", _badgeStyle);

            float pad = 16f * uiScale;
            float x = _activeWindowRect.x + pad;
            float y = _activeWindowRect.y + 12f * uiScale;
            float innerW = w - pad * 2f;

            _titleStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(18.5f * uiScale));
            GUI.color = new Color(0.98f, 0.78f, 0.42f);
            GUI.Label(new Rect(x, y, innerW - 40f * uiScale, 28f * uiScale),
                L("⚒ LÒ RÈN LONG HỎA — CƯỜNG HÓA • ĐỘT PHÁ SAO • RÈN THẦN BINH", "⚒ DRAGON FORGE — ENHANCE • STAR BREAKTHROUGH • CRAFT"), _titleStyle);

            Rect closeRect = new Rect(_activeWindowRect.xMax - 42f * uiScale, _activeWindowRect.y + 10f * uiScale, 30f * uiScale, 30f * uiScale);
            DrawBox(new Rect(closeRect.x - 1.2f, closeRect.y - 1.2f, closeRect.width + 2.4f, closeRect.height + 2.4f), new Color(0.88f, 0.56f, 0.28f, 0.88f));
            DrawBox(closeRect, new Color(0.56f, 0.14f, 0.14f, 0.96f));
            _btnStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(14f * uiScale));
            GUI.color = new Color(1.0f, 0.94f, 0.88f);
            GUI.Label(closeRect, "✕", _btnStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(closeRect, "")) _activePanelNpc = WorldNpcKind.None;
            GUI.color = Color.white;

            // Dải tiền tệ khắc chìm trên nền thép tối
            y += 32f * uiScale;
            float curBarH = 26f * uiScale;
            Rect curBarR = new Rect(x + innerW * 0.10f, y, innerW * 0.80f, curBarH);
            DrawBox(new Rect(curBarR.x - 1f, curBarR.y - 1f, curBarR.width + 2f, curBarR.height + 2f), new Color(0.56f, 0.38f, 0.18f, 0.58f));
            DrawBox(curBarR, new Color(0.05f, 0.05f, 0.07f, 0.94f));
            string curTxt = _stats != null
                ? L($"Xu Vàng: {_stats.goldCoins:N0}   ◆   Xích Long Pháp Châu: {RedLootInventory.RedDiamondCount:N0}   ◆   Túi Đồ: {RedLootInventory.Items.Count}/{RedLootInventory.MaxInventoryCapacity}",
                    $"Gold: {_stats.goldCoins:N0}   ◆   Dragon Orbs: {RedLootInventory.RedDiamondCount:N0}   ◆   Bag: {RedLootInventory.Items.Count}/{RedLootInventory.MaxInventoryCapacity}")
                : "";
            _badgeStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.8f * uiScale));
            GUI.color = new Color(0.96f, 0.84f, 0.48f);
            GUI.Label(curBarR, curTxt, _badgeStyle);

            // 3 Tab kim loại rèn: Cường Hóa (+1..+15) | Đột Phá Sao | Chế Tạo Đồ Đỏ
            y += curBarH + 8f * uiScale;
            float tabGap = 8f * uiScale;
            float tabW = (innerW - tabGap * 2f) / 3f;
            float tabH = 34f * uiScale;
            DrawTabButton(new Rect(x, y, tabW, tabH),
                L("⚒ CƯỜNG HÓA (+1..+15)", "⚒ ENHANCE (+1..+15)"), _blacksmithTab == 0, uiScale,
                () => { _blacksmithTab = 0; _panelScrollPos = Vector2.zero; });
            DrawTabButton(new Rect(x + tabW + tabGap, y, tabW, tabH),
                L("★ ĐỘT PHÁ SAO (★1..★5)", "★ STAR BREAKTHROUGH"), _blacksmithTab == 1, uiScale,
                () => { _blacksmithTab = 1; _panelScrollPos = Vector2.zero; });
            DrawTabButton(new Rect(x + (tabW + tabGap) * 2f, y, tabW, tabH),
                L("🔥 CHẾ TẠO ĐỒ ĐỎ", "🔥 CRAFT MYTHIC GEAR"), _blacksmithTab == 2, uiScale,
                () => { _blacksmithTab = 2; _panelScrollPos = Vector2.zero; });

            y += tabH + 10f * uiScale;
            float listH = _activeWindowRect.yMax - y - pad;
            Rect viewRect = new Rect(x, y, innerW, listH);

            if (_blacksmithTab == 0)
                DrawBlacksmithEnhanceTab(viewRect, uiScale);
            else if (_blacksmithTab == 1)
                DrawBlacksmithUpgradeTab(viewRect, uiScale);
            else
                DrawBlacksmithCraftTab(viewRect, uiScale);

            GUI.color = Color.white;
        }

        private void DrawBlacksmithEnhanceTab(Rect viewRect, float uiScale)
        {
            var items = RedLootInventory.Items;
            if (items.Count == 0)
            {
                _titleStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(14f * uiScale));
                GUI.color = new Color(0.80f, 0.78f, 0.74f);
                GUI.Label(viewRect, L("Chưa có trang bị trong Túi Đồ để Cường Hóa.\nHãy sang tab '🔥 Chế Tạo Đồ Đỏ' hoặc săn quái/Boss!", "No gear in Bag to Enhance.\nSwitch to '🔥 Craft' or hunt monsters/Bosses!"), _titleStyle);
                GUI.color = Color.white;
                return;
            }

            _blacksmithSelectedIndex = Mathf.Clamp(_blacksmithSelectedIndex, 0, items.Count - 1);

            float splitGap = 12f * uiScale;
            float leftW = viewRect.width * 0.49f;
            float rightW = viewRect.width - leftW - splitGap;
            Rect leftCol = new Rect(viewRect.x, viewRect.y, leftW, viewRect.height);
            Rect rightCol = new Rect(viewRect.x + leftW + splitGap, viewRect.y, rightW, viewRect.height);

            // CỘT TRÁI: Danh sách trang bị rèn
            DrawBox(new Rect(leftCol.x - 1f, leftCol.y - 1f, leftCol.width + 2f, leftCol.height + 2f), new Color(0.46f, 0.34f, 0.22f, 0.55f));
            GUI.color = Color.white;
            GUI.DrawTexture(leftCol, _forgedAnvilSubTex, ScaleMode.StretchToFill, true);

            float padL = 7f * uiScale;
            Rect scrollViewport = new Rect(leftCol.x + padL, leftCol.y + padL, leftCol.width - padL * 2f, leftCol.height - padL * 2f);
            float rowH = 62f * uiScale;
            float rowGap = 6f * uiScale;
            Rect contentR = new Rect(0f, 0f, scrollViewport.width - 14f, items.Count * (rowH + rowGap));

            _panelScrollPos = GUI.BeginScrollView(scrollViewport, _panelScrollPos, contentR);
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it == null) continue;
                bool sel = (i == _blacksmithSelectedIndex);
                bool eq = RedLootInventory.IsEquipped(it.uid);
                Color rarCol = RedLootInventory.GetRarityColor(it.rarity);
                Rect r = new Rect(2f, i * (rowH + rowGap), contentR.width - 4f, rowH);

                DrawBox(new Rect(r.x - 1.4f, r.y - 1.4f, r.width + 2.8f, r.height + 2.8f),
                    sel ? new Color(0.96f, 0.72f, 0.28f, 0.96f) : new Color(0.32f, 0.28f, 0.26f, 0.58f));
                GUI.color = sel ? new Color(1.15f, 0.96f, 0.80f, 1f) : Color.white;
                GUI.DrawTexture(r, _forgedSteelRowTex, ScaleMode.StretchToFill, true);
                GUI.color = Color.white;

                float icoS = rowH - 12f * uiScale;
                Rect icoR = new Rect(r.x + 6f * uiScale, r.y + 6f * uiScale, icoS, icoS);
                DrawBox(new Rect(icoR.x - 1f, icoR.y - 1f, icoS + 2f, icoS + 2f), rarCol);
                DrawBox(icoR, new Color(0.06f, 0.06f, 0.08f, 0.96f));
                Texture2D ico = RedLootInventory.GetIcon(it.kind, it.rarity, it.styleVariant);
                if (ico != null)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(icoR.x + 3f, icoR.y + 3f, icoS - 6f, icoS - 6f), ico, ScaleMode.ScaleToFit, true);
                }

                // Huy hiệu +X ở góc dưới icon
                if (it.enhanceLevel > 0)
                {
                    float bW = 28f * uiScale;
                    float bH = 15f * uiScale;
                    Rect bR = new Rect(icoR.xMax - bW + 2f, icoR.yMax - bH + 1f, bW, bH);
                    DrawBox(bR, new Color(0.76f, 0.36f, 0.10f, 0.96f));
                    _badgeStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(9.5f * uiScale));
                    GUI.color = new Color(1.0f, 0.94f, 0.68f);
                    GUI.Label(bR, $"+{it.enhanceLevel}", _badgeStyle);
                }

                float tx = icoR.xMax + 9f * uiScale;
                float tw = r.xMax - tx - 6f * uiScale;
                _labelStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12.0f * uiScale));
                GUI.color = it.rarity == GearRarity.Red ? new Color(1.0f, 0.78f, 0.44f) : rarCol;
                string eqTag = eq ? L(" [ĐANG MẶC]", " [EQ]") : "";
                string starStr = it.stars > 0 ? $" ★{it.stars}" : "";
                GUI.Label(new Rect(tx, r.y + 6f * uiScale, tw, 20f * uiScale), $"{RedLootInventory.GetItemDisplayName(it)}{starStr}{eqTag}", _labelStyle);

                _labelStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.5f * uiScale));
                if (it.enhanceLevel >= RedLootInventory.MaxEnhanceLevel)
                {
                    GUI.color = new Color(1.0f, 0.84f, 0.36f);
                    GUI.Label(new Rect(tx, r.y + 30f * uiScale, tw, 20f * uiScale), L("✦ Đã đạt Đỉnh Phong +15 (MAX)", "✦ Maxed +15 Enhancement"), _labelStyle);
                }
                else
                {
                    int nextCost = RedLootInventory.GetEnhanceGoldCost(it.enhanceLevel, it.rarity);
                    int nextPct = RedLootInventory.GetEnhanceSuccessPercent(it.enhanceLevel);
                    GUI.color = new Color(0.84f, 0.86f, 0.92f);
                    GUI.Label(new Rect(tx, r.y + 30f * uiScale, tw, 20f * uiScale),
                        L($"Lên +{it.enhanceLevel + 1}: {nextPct}%  •  {nextCost:N0} Vàng", $"To +{it.enhanceLevel + 1}: {nextPct}%  •  {nextCost:N0}G"), _labelStyle);
                }

                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(r, "")) _blacksmithSelectedIndex = i;
                GUI.color = Color.white;
            }
            GUI.EndScrollView();

            // CỘT PHẢI: Bệ Đe Rèn Cường Hóa (+1..+15)
            var selItem = items[_blacksmithSelectedIndex];
            if (selItem == null) return;

            Color anvilBorder = _forgePulseTimer > 0.01f
                ? Color.Lerp(new Color(0.76f, 0.46f, 0.20f, 0.90f), _lastForgeSuccess ? new Color(1.0f, 0.88f, 0.36f, 1f) : new Color(0.92f, 0.34f, 0.22f, 1f), _forgePulseTimer)
                : new Color(0.70f, 0.44f, 0.20f, 0.88f);
            DrawBox(new Rect(rightCol.x - 1.5f, rightCol.y - 1.5f, rightCol.width + 3f, rightCol.height + 3f), anvilBorder);
            GUI.color = Color.white;
            GUI.DrawTexture(rightCol, _forgedAnvilSubTex, ScaleMode.StretchToFill, true);

            float rx = rightCol.x + 14f * uiScale;
            float rw = rightCol.width - 28f * uiScale;
            float ry = rightCol.y + 12f * uiScale;

            // Icon lớn trên đe rèn + quầng than ấm kiểm soát HDR
            float anvilIco = 64f * uiScale;
            Vector2 centerIco = new Vector2(rightCol.x + rightCol.width * 0.5f, ry + anvilIco * 0.5f);
            float emberScale = anvilIco * (1.85f + _forgePulseTimer * 0.35f);
            GUI.color = _forgePulseTimer > 0.01f && !_lastForgeSuccess
                ? new Color(0.95f, 0.32f, 0.18f, 0.45f)
                : new Color(1.0f, 0.68f, 0.26f, 0.42f + _forgePulseTimer * 0.30f);
            GUI.DrawTexture(new Rect(centerIco.x - emberScale * 0.5f, centerIco.y - emberScale * 0.5f, emberScale, emberScale), _goldGlowTex, ScaleMode.ScaleToFit, true);
            GUI.color = Color.white;

            Rect bigR = new Rect(centerIco.x - anvilIco * 0.5f, ry, anvilIco, anvilIco);
            Color selRarCol = RedLootInventory.GetRarityColor(selItem.rarity);
            DrawBox(new Rect(bigR.x - 2.2f, bigR.y - 2.2f, anvilIco + 4.4f, anvilIco + 4.4f), selRarCol);
            DrawBox(bigR, new Color(0.08f, 0.07f, 0.09f, 0.98f));
            Texture2D selIco = RedLootInventory.GetIcon(selItem.kind, selItem.rarity, selItem.styleVariant);
            if (selIco != null)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(bigR.x + 4f, bigR.y + 4f, anvilIco - 8f, anvilIco - 8f), selIco, ScaleMode.ScaleToFit, true);
            }

            ry += anvilIco + 8f * uiScale;
            _titleStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(15.2f * uiScale));
            GUI.color = selItem.rarity == GearRarity.Red ? new Color(1.0f, 0.86f, 0.48f) : selRarCol;
            GUI.Label(new Rect(rx, ry, rw, 22f * uiScale), RedLootInventory.GetItemDisplayName(selItem), _titleStyle);

            // Thanh 15 nấc Cường Hóa (+1 .. +15) với mốc đại đột phá +5 / +10 / +15 nổi bật
            ry += 26f * uiScale;
            int curEnh = Mathf.Clamp(selItem.enhanceLevel, 0, RedLootInventory.MaxEnhanceLevel);
            float pipGap = 3.2f * uiScale;
            float pipW = (rw - pipGap * 14f) / 15f;
            float pipBaseH = 12f * uiScale;
            for (int p = 1; p <= RedLootInventory.MaxEnhanceLevel; p++)
            {
                bool isMilestone = (p == 5 || p == 10 || p == 15);
                float ph = isMilestone ? pipBaseH + 5f * uiScale : pipBaseH;
                float py = ry + (pipBaseH + 5f * uiScale - ph) * 0.5f;
                Rect pr = new Rect(rx + (p - 1) * (pipW + pipGap), py, pipW, ph);
                bool reached = p <= curEnh;
                bool isNext = p == curEnh + 1;

                Color pipCol = reached
                    ? (isMilestone ? new Color(1.0f, 0.78f, 0.24f, 0.98f) : new Color(0.88f, 0.50f, 0.16f, 0.96f))
                    : isNext
                        ? new Color(0.56f, 0.44f, 0.24f, 0.65f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f))
                        : new Color(0.16f, 0.16f, 0.20f, 0.92f);
                DrawBox(pr, pipCol);
            }

            ry += pipBaseH + 8f * uiScale;
            _badgeStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.0f * uiScale));
            GUI.color = new Color(0.82f, 0.76f, 0.66f);
            GUI.Label(new Rect(rx, ry, rw, 15f * uiScale),
                L($"Cấp hiện tại: +{curEnh}/15  (Cộng thêm +{RedLootInventory.GetEnhanceBonusPercent(curEnh)}% chỉ số • Mốc nhảy: +5 / +10 / +15)",
                  $"Current: +{curEnh}/15  (+{RedLootInventory.GetEnhanceBonusPercent(curEnh)}% bonus • Milestones: +5 / +10 / +15)"), _badgeStyle);

            // Bảng đối chiếu chỉ số Trước -> Sau khi Cường Hóa
            ry += 19f * uiScale;
            float statBoxH = 74f * uiScale;
            Rect statBoxR = new Rect(rx, ry, rw, statBoxH);
            DrawBox(new Rect(statBoxR.x - 1f, statBoxR.y - 1f, statBoxR.width + 2f, statBoxR.height + 2f), new Color(0.46f, 0.34f, 0.20f, 0.62f));
            DrawBox(statBoxR, new Color(0.05f, 0.05f, 0.07f, 0.94f));

            RedLootInventory.GetItemStatBonusAtEnhance(selItem, curEnh, out float cAtk, out float cArm, out float cHp, out float cEn, out float cCc, out float cCd);
            if (curEnh >= RedLootInventory.MaxEnhanceLevel)
            {
                _titleStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(12.8f * uiScale));
                GUI.color = new Color(1.0f, 0.86f, 0.38f);
                GUI.Label(new Rect(statBoxR.x + 8f, statBoxR.y + 8f * uiScale, statBoxR.width - 16f, 26f * uiScale),
                    L("★ THẦN BINH ĐỈNH PHONG +15 (+135% CHỈ SỐ CƯỜNG HÓA)", "★ SUPREME +15 FORGED (+135% ENHANCE BONUS)"), _titleStyle);
                _badgeStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.4f * uiScale));
                GUI.color = new Color(0.88f, 0.94f, 0.98f);
                GUI.Label(new Rect(statBoxR.x + 8f, statBoxR.y + 36f * uiScale, statBoxR.width - 16f, 28f * uiScale),
                    RedLootInventory.GetItemStatSummary(selItem), _badgeStyle);
            }
            else
            {
                int nextLv = curEnh + 1;
                RedLootInventory.GetItemStatBonusAtEnhance(selItem, nextLv, out float nAtk, out float nArm, out float nHp, out float nEn, out float nCc, out float nCd);
                string previewLine = BuildEnhancePreviewLine(cAtk, cArm, cHp, cEn, cCc, cCd, nAtk, nArm, nHp, nEn, nCc, nCd);

                _titleStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(12.6f * uiScale));
                GUI.color = new Color(0.52f, 0.96f, 0.68f);
                GUI.Label(new Rect(statBoxR.x + 8f, statBoxR.y + 8f * uiScale, statBoxR.width - 16f, 24f * uiScale), previewLine, _titleStyle);

                bool nextIsMilestone = (nextLv == 5 || nextLv == 10 || nextLv == 15);
                _badgeStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.8f * uiScale));
                GUI.color = nextIsMilestone ? new Color(1.0f, 0.82f, 0.32f) : new Color(0.80f, 0.84f, 0.92f);
                string subLine = nextIsMilestone
                    ? L($"🔥 Đột phá Mốc +{nextLv}: Hệ số vọt lên +{RedLootInventory.GetEnhanceBonusPercent(nextLv)}% chỉ số!",
                        $"🔥 Milestone +{nextLv}: Bonus jumps to +{RedLootInventory.GetEnhanceBonusPercent(nextLv)}% stats!")
                    : L($"Hệ số cường hóa: +{RedLootInventory.GetEnhanceBonusPercent(curEnh)}%  ➔  +{RedLootInventory.GetEnhanceBonusPercent(nextLv)}%",
                        $"Enhance Multiplier: +{RedLootInventory.GetEnhanceBonusPercent(curEnh)}%  ➔  +{RedLootInventory.GetEnhanceBonusPercent(nextLv)}%");
                GUI.Label(new Rect(statBoxR.x + 8f, statBoxR.y + 36f * uiScale, statBoxR.width - 16f, 20f * uiScale), subLine, _badgeStyle);

                GUI.color = new Color(0.68f, 0.84f, 0.74f);
                _badgeStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(9.8f * uiScale));
                GUI.Label(new Rect(statBoxR.x + 8f, statBoxR.y + 54f * uiScale, statBoxR.width - 16f, 16f * uiScale),
                    L("🛡 Bảo hộ Lò Rèn: Thất bại giữ nguyên cấp, không bao giờ mất đồ", "🛡 Safe Forge: Failure keeps current level, item never breaks"), _badgeStyle);
            }

            // Nút Đập Búa Cường Hóa & Tỉ lệ + Giá Xu Vàng ở đáy bệ rèn
            float btnH = 44f * uiScale;
            float btnY = rightCol.yMax - btnH - 12f * uiScale;

            if (curEnh < RedLootInventory.MaxEnhanceLevel)
            {
                int goldCost = RedLootInventory.GetEnhanceGoldCost(curEnh, selItem.rarity);
                int ratePct = RedLootInventory.GetEnhanceSuccessPercent(curEnh);
                bool canAfford = _stats != null && _stats.goldCoins >= goldCost;

                Color rateCol = ratePct >= 85 ? new Color(0.46f, 0.96f, 0.62f)
                              : ratePct >= 50 ? new Color(1.0f, 0.86f, 0.38f)
                              : new Color(1.0f, 0.60f, 0.30f);
                _titleStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(12.8f * uiScale));
                GUI.color = rateCol;
                GUI.Label(new Rect(rx, btnY - 26f * uiScale, rw * 0.48f, 22f * uiScale),
                    L($"Tỉ lệ: {ratePct}%", $"Success: {ratePct}%"), _titleStyle);

                GUI.color = canAfford ? new Color(1.0f, 0.88f, 0.42f) : new Color(1.0f, 0.44f, 0.40f);
                GUI.Label(new Rect(rx + rw * 0.48f, btnY - 26f * uiScale, rw * 0.52f, 22f * uiScale),
                    L($"Chi phí: {goldCost:N0} Vàng", $"Cost: {goldCost:N0} Gold"), _titleStyle);

                Rect forgeBtnR = new Rect(rx + rw * 0.06f, btnY, rw * 0.88f, btnH);
                string uidToEnh = selItem.uid;
                DrawForgedQuickSellBtn(
                    forgeBtnR,
                    L($"⚒ CƯỜNG HÓA LÊN +{curEnh + 1}", $"⚒ ENHANCE TO +{curEnh + 1}"),
                    canAfford ? L($"Tiêu hao {goldCost:N0} Xu Vàng • Tỉ lệ {ratePct}%", $"Spend {goldCost:N0} Gold • {ratePct}% Chance") : L($"Thiếu Xu Vàng ({goldCost:N0}G)", $"Need {goldCost:N0} Gold"),
                    canAfford,
                    _forgedBronzeBtnTex,
                    new Color(0.96f, 0.68f, 0.28f, 0.96f),
                    uiScale,
                    () =>
                    {
                        if (_stats != null && RedLootInventory.TryEnhanceItem(uidToEnh, _stats, out bool upOk, out string msg))
                        {
                            _forgePulseTimer = 1f;
                            _lastForgeSuccess = upOk;
                            ShowToast(msg, upOk ? new Color(1.0f, 0.86f, 0.34f) : new Color(0.96f, 0.56f, 0.36f), 3.6f);
                        }
                    });
            }
            else
            {
                Rect maxBtnR = new Rect(rx + rw * 0.08f, btnY, rw * 0.84f, btnH);
                DrawForgedQuickSellBtn(maxBtnR, L("✦ ĐÃ ĐẠT CƯỜNG HÓA TỐI ĐA +15", "✦ MAX ENHANCEMENT +15 REACHED"), null, false, _forgedBronzeBtnTex, Color.gray, uiScale, null);
            }
        }

        private string BuildEnhancePreviewLine(float cAtk, float cArm, float cHp, float cEn, float cCc, float cCd,
            float nAtk, float nArm, float nHp, float nEn, float nCc, float nCd)
        {
            if (nAtk > 0f)
                return L($"⚔ Công: +{Mathf.RoundToInt(cAtk):N0}  ➔  +{Mathf.RoundToInt(nAtk):N0} (+{Mathf.RoundToInt(nAtk - cAtk):N0})",
                         $"⚔ ATK: +{Mathf.RoundToInt(cAtk):N0}  ➔  +{Mathf.RoundToInt(nAtk):N0} (+{Mathf.RoundToInt(nAtk - cAtk):N0})");
            if (nArm > 0f)
                return L($"🛡 Giáp: +{Mathf.RoundToInt(cArm):N0}  ➔  +{Mathf.RoundToInt(nArm):N0} (+{Mathf.RoundToInt(nArm - cArm):N0})",
                         $"🛡 DEF: +{Mathf.RoundToInt(cArm):N0}  ➔  +{Mathf.RoundToInt(nArm):N0} (+{Mathf.RoundToInt(nArm - cArm):N0})");
            if (nHp > 0f)
                return $"❤ HP: +{Mathf.RoundToInt(cHp):N0}  ➔  +{Mathf.RoundToInt(nHp):N0} (+{Mathf.RoundToInt(nHp - cHp):N0})";
            if (nEn > 0f)
                return L($"⚡ Nội Năng: +{Mathf.RoundToInt(cEn):N0}  ➔  +{Mathf.RoundToInt(nEn):N0} (+{Mathf.RoundToInt(nEn - cEn):N0})",
                         $"⚡ Energy: +{Mathf.RoundToInt(cEn):N0}  ➔  +{Mathf.RoundToInt(nEn):N0} (+{Mathf.RoundToInt(nEn - cEn):N0})");
            return L($"✦ Chí Mạng: +{Mathf.RoundToInt(cCc * 100f)}%/{Mathf.RoundToInt(cCd * 100f)}%  ➔  +{Mathf.RoundToInt(nCc * 100f)}%/{Mathf.RoundToInt(nCd * 100f)}%",
                     $"✦ CRIT/CDMG: +{Mathf.RoundToInt(cCc * 100f)}%/{Mathf.RoundToInt(cCd * 100f)}%  ➔  +{Mathf.RoundToInt(nCc * 100f)}%/{Mathf.RoundToInt(nCd * 100f)}%");
        }

        private void DrawBlacksmithUpgradeTab(Rect viewRect, float uiScale)
        {
            var items = RedLootInventory.Items;
            if (items.Count == 0)
            {
                _titleStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(14f * uiScale));
                GUI.color = new Color(0.78f, 0.78f, 0.86f);
                GUI.Label(viewRect, L("Bạn chưa có Trang Bị nào.\nHãy chuyển sang tab '🔥 Chế Tạo Đồ Đỏ' hoặc săn Boss Rồng để sở hữu!", "No Gear yet.\nSwitch to '🔥 Craft' or hunt Bosses!"), _titleStyle);
                return;
            }

            float rowH = 68f * uiScale;
            float gap = 7f * uiScale;
            Rect contentRect = new Rect(0f, 0f, viewRect.width - 18f, items.Count * (rowH + gap));
            _panelScrollPos = GUI.BeginScrollView(viewRect, _panelScrollPos, contentRect);

            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it == null) continue;

                bool eq = RedLootInventory.IsEquipped(it.uid);
                RedLootInventory.GetStarUpgradeCost(it, out int dCost, out int gCost);
                bool canUp = dCost > 0 && _stats != null && RedLootInventory.RedDiamondCount >= dCost && _stats.goldCoins >= gCost;

                string eqBadge = eq ? L(" [ĐANG MẶC]", " [EQUIPPED]") : "";
                string title = $"{RedLootInventory.GetItemDisplayName(it)} ★{it.stars}/5{eqBadge}";
                string desc = RedLootInventory.GetItemStatSummary(it);
                string btnTxt = dCost > 0 ? $"★ +1 ({dCost} {L("Châu", "Orbs")} / {gCost:N0}G)" : "MAX ★5";

                string uidCopy = it.uid;
                DrawShopRow(i, rowH, gap, contentRect.width, uiScale, title, desc, btnTxt, canUp, () =>
                {
                    if (_stats != null && RedLootInventory.TryUpgradeItemStar(uidCopy, _stats))
                    {
                        ShowToast(L($"Đột phá thành công {RedLootInventory.GetItemDisplayName(it)} lên ★{it.stars}!",
                            $"Upgraded {RedLootInventory.GetItemDisplayName(it)} to ★{it.stars}!"), new Color(1.0f, 0.82f, 0.30f));
                    }
                }, RedLootInventory.GetIcon(it.kind, it.rarity, it.styleVariant));
            }

            GUI.EndScrollView();
        }

        private void DrawBlacksmithCraftTab(Rect viewRect, float uiScale)
        {
            RedItemKind[] recipes =
            {
                RedItemKind.CrimsonDragonGauntlets,
                RedItemKind.CrimsonDragonBlade,
                RedItemKind.CrimsonDragonOrb,
                RedItemKind.CrimsonDragonArmor,
                RedItemKind.CrimsonDragonPants,
                RedItemKind.CrimsonDragonBoots,
                RedItemKind.CrimsonDragonWings
            };
            int[] goldCosts = { 45000, 45000, 45000, 40000, 36000, 36000, 52000 };
            int[] redCosts = { 3, 3, 3, 2, 2, 2, 4 };

            float rowH = 68f * uiScale;
            float gap = 7f * uiScale;
            Rect contentRect = new Rect(0f, 0f, viewRect.width - 18f, recipes.Length * (rowH + gap));
            _panelScrollPos = GUI.BeginScrollView(viewRect, _panelScrollPos, contentRect);

            for (int i = 0; i < recipes.Length; i++)
            {
                RedItemKind kind = recipes[i];
                int gCost = goldCosts[i];
                int dCost = redCosts[i];
                bool bagHasRoom = RedLootInventory.Items.Count < RedLootInventory.MaxInventoryCapacity;
                bool canCraft = bagHasRoom && _stats != null && _stats.goldCoins >= gCost && RedLootInventory.RedDiamondCount >= dCost;

                string title = $"{RedLootInventory.GetItemName(kind)} ({RedLootInventory.GetClassRequirementTag(kind)})";
                string desc = bagHasRoom
                    ? L("Rèn mới 100% với chỉ số ngẫu nhiên (random roll) — có cơ hội nổ dòng cực cao!", "Forges a fresh Mythic item with random rolled stats!")
                    : L($"Túi Đồ đã đầy ({RedLootInventory.MaxInventoryCapacity}/{RedLootInventory.MaxInventoryCapacity}) — hãy bán bớt đồ dư dưới gốc Cây Anh Đào!", $"Bag full ({RedLootInventory.MaxInventoryCapacity}/{RedLootInventory.MaxInventoryCapacity}) — sell spare gear at the Sakura Merchant!");
                string btnTxt = $"⚒ {gCost:N0}G + {dCost} {L("Châu", "Orbs")}";

                DrawShopRow(i, rowH, gap, contentRect.width, uiScale, title, desc, btnTxt, canCraft, () =>
                {
                    if (_stats == null || _stats.goldCoins < gCost || RedLootInventory.RedDiamondCount < dCost) return;
                    _stats.goldCoins -= gCost;
                    RedLootInventory.AddRedDiamonds(-dCost);
                    var crafted = RedLootInventory.AddEquipment(kind);
                    _stats.unreadWardrobeItems++;
                    _stats.SaveUpgrades();
                    RedLootInventory.PlayEnhanceSuccessSfx();
                    ShowToast(L($"Rèn thành công: {RedLootInventory.GetItemName(crafted.kind, crafted.rarity, crafted.styleVariant)} ({RedLootInventory.GetItemStatSummary(crafted)})!",
                        $"Forged: {RedLootInventory.GetItemName(crafted.kind, crafted.rarity, crafted.styleVariant)}!"), new Color(1.0f, 0.72f, 0.28f), 4.2f);
                }, RedLootInventory.GetIcon(kind));
            }

            GUI.EndScrollView();
        }

        private void DrawTabButton(Rect r, string label, bool selected, float uiScale, Action onClick)
        {
            DrawBox(new Rect(r.x - 1.4f, r.y - 1.4f, r.width + 2.8f, r.height + 2.8f),
                selected ? new Color(0.96f, 0.68f, 0.26f, 0.96f) : new Color(0.36f, 0.30f, 0.26f, 0.55f));
            GUI.color = Color.white;
            GUI.DrawTexture(r, selected ? _forgedBronzeBtnTex : _forgedSteelRowTex, ScaleMode.StretchToFill, true);
            if (selected)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.16f);
                GUI.DrawTexture(new Rect(r.x + 8f, r.y + 2f, r.width - 16f, 1.2f), Texture2D.whiteTexture);
            }
            _btnStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(12.6f * uiScale));
            GUI.color = selected ? new Color(1.0f, 0.96f, 0.84f) : new Color(0.76f, 0.76f, 0.82f);
            GUI.Label(r, label, _btnStyle);
            GUI.color = new Color(1f, 1f, 1f, 0f);
            if (GUI.Button(r, "")) onClick?.Invoke();
            GUI.color = Color.white;
        }

        private void DrawShopRow(int index, float rowH, float gap, float width, float uiScale,
            string title, string desc, string actionText, bool interactable, Action onClick, Texture2D icon = null)
        {
            float y = index * (rowH + gap);
            Rect r = new Rect(0f, y, width, rowH);
            DrawBox(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(0.42f, 0.32f, 0.22f, 0.50f));
            GUI.color = Color.white;
            GUI.DrawTexture(r, _forgedSteelRowTex, ScaleMode.StretchToFill, true);

            float leftPad = 10f * uiScale;
            if (icon != null)
            {
                float icoSize = rowH - 14f * uiScale;
                Rect icoRect = new Rect(leftPad, r.y + 7f * uiScale, icoSize, icoSize);
                DrawBox(new Rect(icoRect.x - 1f, icoRect.y - 1f, icoSize + 2f, icoSize + 2f), new Color(0.68f, 0.44f, 0.22f, 0.72f));
                DrawBox(icoRect, new Color(0.06f, 0.06f, 0.09f, 0.95f));
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(icoRect.x + 2f, icoRect.y + 2f, icoRect.width - 4f, icoRect.height - 4f), icon, ScaleMode.ScaleToFit, true);
                leftPad += icoSize + 10f * uiScale;
            }

            float btnW = 164f * uiScale;
            float btnH = rowH - 20f * uiScale;
            float textW = width - leftPad - btnW - 18f * uiScale;

            _labelStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * uiScale));
            GUI.color = new Color(0.98f, 0.84f, 0.50f);
            GUI.Label(new Rect(leftPad, r.y + 6f * uiScale, textW, 24f * uiScale), title, _labelStyle);

            _labelStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(10.8f * uiScale));
            GUI.color = new Color(0.82f, 0.84f, 0.90f);
            GUI.Label(new Rect(leftPad, r.y + 30f * uiScale, textW, rowH - 34f * uiScale), desc, _labelStyle);

            Rect bRect = new Rect(width - btnW - 10f * uiScale, r.y + 10f * uiScale, btnW, btnH);
            if (interactable)
            {
                DrawBox(new Rect(bRect.x - 1.2f, bRect.y - 1.2f, bRect.width + 2.4f, bRect.height + 2.4f), new Color(0.96f, 0.68f, 0.28f, 0.92f));
                GUI.color = Color.white;
                GUI.DrawTexture(bRect, _forgedBronzeBtnTex, ScaleMode.StretchToFill, true);
            }
            else
            {
                DrawBox(bRect, new Color(0.18f, 0.18f, 0.22f, 0.88f));
            }
            _btnStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11.6f * uiScale));
            GUI.color = interactable ? new Color(1.0f, 0.96f, 0.86f) : new Color(0.56f, 0.58f, 0.64f);
            GUI.Label(bRect, actionText, _btnStyle);

            if (interactable)
            {
                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(bRect, "")) onClick?.Invoke();
            }
            GUI.color = Color.white;
        }

        private static Texture2D BuildRoundedTexture(int size, int radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int dx = x < radius ? radius - x : (x >= size - radius ? x - (size - radius - 1) : 0);
                    int dy = y < radius ? radius - y : (y >= size - radius ? y - (size - radius - 1) : 0);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(radius - dist + 0.5f);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildCircleTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half));
                    float a = Mathf.Clamp01(half - d);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildVerticalGradientRoundedTexture(int size, int radius, Color topCol, Color botCol)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float t = y / (float)(size - 1);
                Color rowCol = Color.Lerp(botCol, topCol, t);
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
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildHorizontalGradientRoundedTexture(int width, int height, int radius, Color leftCol, Color rightCol)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var px = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float t = x / (float)(width - 1);
                    Color c = Color.Lerp(leftCol, rightCol, t);
                    int dx = x < radius ? radius - x : (x >= width - radius ? x - (width - radius - 1) : 0);
                    int dy = y < radius ? radius - y : (y >= height - radius ? y - (height - radius - 1) : 0);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(radius - dist + 0.5f) * c.a;
                    px[y * width + x] = new Color(c.r, c.g, c.b, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildRadialGlowTexture(int size, Color col)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                    float glow = Mathf.Pow(Mathf.Clamp01(1f - d), 2.2f);
                    px[y * size + x] = new Color(col.r, col.g, col.b, glow * col.a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildGlossyPillTexture(int width, int height, Color topCol, Color botCol)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var px = new Color[width * height];
            float rad = height * 0.5f;
            for (int y = 0; y < height; y++)
            {
                float t = y / (float)(height - 1); // 0 = bottom, 1 = top
                Color baseCol = Color.Lerp(botCol, topCol, t);
                // Ánh bóng glossy nhẹ ở nửa trên nút (t > 0.55) tạo cảm giác nổi khối 3D chuẩn ảnh mẫu!
                float gloss = t > 0.54f ? Mathf.Pow((t - 0.54f) / 0.46f, 1.4f) * 0.28f : 0f;
                Color finalCol = new Color(
                    Mathf.Clamp01(baseCol.r + gloss),
                    Mathf.Clamp01(baseCol.g + gloss),
                    Mathf.Clamp01(baseCol.b + gloss),
                    baseCol.a);

                for (int x = 0; x < width; x++)
                {
                    float dx = x < rad ? rad - (x + 0.5f) : (x >= width - rad ? (x + 0.5f) - (width - rad) : 0f);
                    float dy = (y + 0.5f) - rad;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(rad - dist + 0.5f) * finalCol.a;
                    px[y * width + x] = new Color(finalCol.r, finalCol.g, finalCol.b, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }
    }
}
