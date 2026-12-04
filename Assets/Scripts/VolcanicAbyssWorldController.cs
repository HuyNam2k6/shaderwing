using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Shaderwing.Procedural;

namespace Shaderwing
{
    /// <summary>
    /// Quản lý toàn bộ hệ sinh thái đặc trưng riêng của MAP 2 — XÍCH VIÊM CỔ THÀNH (Map2_VolcanicAbyss):
    /// 1. Biến thể Quái Hắc Diện / Dung Nham (khoác giáp đá nham thạch PBR, gai hắc diện thạch, vầng nhiệt & chỉ số chuẩn Map 2).
    /// 2. Boss Riêng Map 2: VIÊM MA CỔ ĐẾ (Obsidian Magma Overlord) ngự trị tại Đấu Trường Bộ Xương Rồng Tây Bắc (-64, 7, 62)
    ///    với ngoại hình giáp Hắc Diện Thạch - Lõi Dung Nham đa lớp, 3 đại chiêu thức (Vòng Lửa Địa Mạch, Mưa Thiên Thạch Hắc Diện,
    ///    Liệt Địa Thập Tự Dung Nham), tích hợp BossHudOverlay, QuestProgressSystem & rơi chiến lợi phẩm giá trị cao.
    /// 3. Cổng Đá Cổ Hắc Diện Thạch khắc Cổ Ngữ Xanh Ngọc & Hồng Anh Đào tại Đảo Đông Nam (WorldNpcHubManager.Map2PortalBasePos)
    ///    hiển thị bảng chỉ dẫn song ngữ, marker MinimapCompassUI & nhấn [F] / chạm nút quay về Map 1 (SampleScene).
    /// 4. Tàn tro núi lửa & bụi than hồng bay lơ lửng quanh camera (100% Zero-GC, tái sử dụng Mesh/Material, tắt shadow/collider).
    /// </summary>
    public class VolcanicAbyssWorldController : MonoBehaviour
    {
        private const string MarkerIdReturnPortal = "map2_return_portal_sakura";
        private const string MarkerIdOverlordBoss = "map2_overlord_boss";

        private const int AshFlakeCount = 10;
        private const int EmberSpeckCount = 14;
        private const int TotalAmbientParticles = AshFlakeCount + EmberSpeckCount;
        private const int PortalMoteCount = 10;
        private const int MaxActiveGravityShards = 64;

        private static VolcanicAbyssWorldController _instance;
        private static bool _sceneHookRegistered;

        private static readonly int BaseColorPropId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorPropId = Shader.PropertyToID("_Color");

        // Shared procedural meshes (cached across Map 2 lifetime, reset on SubsystemRegistration)
        private static Mesh _sharedHollowRingMesh;
        private static Mesh _sharedDiscMesh;
        private static Mesh _sharedSpikeConeMesh;
        private static Mesh _sharedDiamondShardMesh;
        private static Mesh _sharedAshQuadMesh;
        private static Mesh _sharedUnitCubeMesh;
        private static Mesh _sharedUnitSphereMesh;

        // Shared non-plastic PBR & controlled-HDR materials
        private static Material _matBasaltDark;
        private static Material _matBasaltRust;
        private static Material _matObsidianFacet;
        private static Material _matMagmaCrust;
        private static Material _matDarkForgedIron;
        private static Material _matBronzeTrim;
        private static Material _matMoltenCore;
        private static Material _matHeatRing;
        private static Material _matJadeRune;
        private static Material _matSakuraRune;
        private static Material _matPortalVortexJade;
        private static Material _matPortalVortexSakura;
        private static Material _matPortalSkyBeacon;
        private static Material _matAshFlake;
        private static Material _matEmberSpeck;
        private static Material _matVfxAlpha;
        private static Material _matVfxAdditive;

        // Cached Zero-GC UI Textures
        private static Texture2D _uiSolidTex;
        private static Texture2D _uiPlaqueBgTex;
        private static Texture2D _uiPortalBtnTex;
        private static Texture2D _uiOverlordHeaderCoverTex;
        private static Texture2D _uiOverlordTagBgTex;

        public static VolcanicAbyssWorldController Instance => _instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            if (_sceneHookRegistered)
            {
                SceneManager.sceneLoaded -= OnSceneLoadedStatic;
                _sceneHookRegistered = false;
            }

            _instance = null;
            _sharedHollowRingMesh = null;
            _sharedDiscMesh = null;
            _sharedSpikeConeMesh = null;
            _sharedDiamondShardMesh = null;
            _sharedAshQuadMesh = null;
            _sharedUnitCubeMesh = null;
            _sharedUnitSphereMesh = null;

            _matBasaltDark = null;
            _matBasaltRust = null;
            _matObsidianFacet = null;
            _matMagmaCrust = null;
            _matDarkForgedIron = null;
            _matBronzeTrim = null;
            _matMoltenCore = null;
            _matHeatRing = null;
            _matJadeRune = null;
            _matSakuraRune = null;
            _matPortalVortexJade = null;
            _matPortalVortexSakura = null;
            _matPortalSkyBeacon = null;
            _matAshFlake = null;
            _matEmberSpeck = null;
            _matVfxAlpha = null;
            _matVfxAdditive = null;

            _uiSolidTex = null;
            _uiPlaqueBgTex = null;
            _uiPortalBtnTex = null;
            _uiOverlordHeaderCoverTex = null;
            _uiOverlordTagBgTex = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrapAfterSceneLoad()
        {
            if (!_sceneHookRegistered)
            {
                SceneManager.sceneLoaded += OnSceneLoadedStatic;
                _sceneHookRegistered = true;
            }

            EvaluateSceneAndSpawnIfNeeded();
        }

        private static void OnSceneLoadedStatic(Scene scene, LoadSceneMode mode)
        {
            EvaluateSceneAndSpawnIfNeeded();
        }

        private static bool IsVolcanicMap2Active()
        {
            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid() && active.name == ScenePortalTransition.SceneMap2Volcanic)
                return true;
            return ProceduralSkyIslandMap.IsVolcanicMap2;
        }

        public static VolcanicAbyssWorldController EnsureInstanceIfVolcanic()
        {
            if (!Application.isPlaying || !IsVolcanicMap2Active())
                return null;

            if (_instance != null)
                return _instance;

            _instance = FindAnyObjectByType<VolcanicAbyssWorldController>();
            if (_instance != null)
                return _instance;

            var go = new GameObject("__VolcanicAbyssWorldController");
            _instance = go.AddComponent<VolcanicAbyssWorldController>();
            return _instance;
        }

        private static void EvaluateSceneAndSpawnIfNeeded()
        {
            if (!Application.isPlaying) return;

            if (IsVolcanicMap2Active())
            {
                EnsureInstanceIfVolcanic();
            }
            else if (_instance != null)
            {
                Destroy(_instance.gameObject);
                _instance = null;
            }
        }

        // --- Runtime Structures (Zero-GC) ---
        private struct EliteVisualEntry
        {
            public ProceduralEnemy Enemy;
            public Transform HeatRingPivot;
            public Transform DorsalCrownPivot;
            public bool WasDeadLastCheck;
        }

        private struct AmbientAshParticle
        {
            public Transform Tr;
            public Vector3 SeedOffset;
            public Vector3 DriftVel;
            public Vector3 SpinSpeed;
            public float BaseScale;
            public float Phase;
            public bool IsEmber;
        }

        private struct PortalSpiritMote
        {
            public Transform Tr;
            public float BaseAngle;
            public float Radius;
            public float Speed;
            public float HeightSpan;
            public float BaseScale;
        }

        private struct ActiveGravityShard
        {
            public bool Active;
            public GameObject Go;
            public Transform Tr;
            public MeshRenderer Mr;
            public Vector3 Velocity;
            public Vector3 Spin;
            public float FloorY;
            public float Elapsed;
            public float Duration;
            public float StartScale;
            public Color StartCol;
            public Color EndCol;
        }

        private Transform _worldGeneratedRoot;
        private Transform _vfxPoolRoot;
        private MultiClassPlayerController _player;
        private PlayerStats _playerStats;
        private Camera _mainCam;
        private float _refLookupTimer;

        // Elite Monster Variants Tracking
        private readonly HashSet<ProceduralEnemy> _upgradedEnemies = new HashSet<ProceduralEnemy>(64);
        private readonly List<EliteVisualEntry> _eliteEntries = new List<EliteVisualEntry>(48);
        private float _enemyScanTimer;

        // Exclusive Map 2 Boss: Viêm Ma Cổ Đế / Obsidian Magma Overlord
        private ProceduralEnemy _overlordBoss;
        private Transform _overlordBodyRoot;
        private Transform _overlordRightArm;
        private Transform _overlordLeftArm;
        private Transform _overlordCoreHeart;
        private Transform _overlordHalberdTip;
        private float _overlordSkillCooldown = 2.8f;
        private bool _overlordCastingSkill;
        private bool _overlordWasDead;
        private bool _overlordTrackedOnHud;
        private int _overlordLastSkillIndex = -1;
        private float _overlordBaseMoveSpeed = 4.8f;
        private float _arenaIntroBannerTimer;
        private bool _arenaIntroShownOnce;

        // Southeast Island Return Portal to Map 1
        private Transform _returnPortalRoot;
        private Transform _portalOuterRuneRing;
        private Transform _portalInnerRuneRing;
        private Transform _portalVortexDisc;
        private Vector3 _returnPortalWorldPos;
        private bool _defaultHubPortalHidden;
        private Rect _returnPortalBtnRect;
        private bool _returnPortalBtnVisible;
        private readonly PortalSpiritMote[] _portalMotes = new PortalSpiritMote[PortalMoteCount];

        public static bool IsPointOverReturnPortalUi(Vector2 guiPos)
        {
            return _instance != null && _instance._returnPortalBtnVisible && _instance._returnPortalBtnRect.Contains(guiPos);
        }

        // Zero-GC Volcanic Ash & Faint Cinders
        private Transform _ashContainer;
        private readonly AmbientAshParticle[] _ashParticles = new AmbientAshParticle[TotalAmbientParticles];

        // Zero-GC Object Pool for Boss VFX Parts & Gravity Shards
        private readonly Stack<GameObject> _ringPool = new Stack<GameObject>(24);
        private readonly Stack<GameObject> _discPool = new Stack<GameObject>(16);
        private readonly Stack<GameObject> _spikePool = new Stack<GameObject>(32);
        private readonly Stack<GameObject> _shardPool = new Stack<GameObject>(64);
        private readonly ActiveGravityShard[] _gravityShards = new ActiveGravityShard[MaxActiveGravityShards];
        private MaterialPropertyBlock _vfxMpb;
        private static readonly RaycastHit[] _rayHits = new RaycastHit[12];

        // Cached Zero-GC GUI Styles & Strings
        private GUIStyle _plaqueTitleStyle;
        private GUIStyle _plaqueSubStyle;
        private GUIStyle _portalBtnStyle;
        private GUIStyle _overlordTagStyle;
        private GUIStyle _overlordNameStyle;
        private GUIStyle _arenaBannerStyle;
        private float _lastGuiScale = -1f;
        private GameLanguage _cachedLang = (GameLanguage)(-1);
        private int _cachedPortalDistInt = -1;

        private readonly GUIContent _plaqueTitleContent = new GUIContent();
        private readonly GUIContent _plaqueSubContent = new GUIContent();
        private readonly GUIContent _portalPromptContent = new GUIContent();
        private readonly GUIContent _overlordTagContent = new GUIContent();
        private readonly GUIContent _overlordNameContent = new GUIContent();
        private readonly GUIContent _arenaBannerContent = new GUIContent();

        private bool _initializedWorld;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            _vfxMpb = new MaterialPropertyBlock();
        }

        private void Start()
        {
            if (!Application.isPlaying) return;
            if (!IsVolcanicMap2Active())
            {
                Destroy(gameObject);
                return;
            }

            StartCoroutine(DeferredInitRoutine());
        }

        private IEnumerator DeferredInitRoutine()
        {
            // Chờ 1 nhịp để ProceduralSkyIslandMap & EnemyCampSpawner dựng xong collider và bãi quái gốc
            yield return null;
            InitializeVolcanicWorldIfNeeded();
        }

        private void OnDestroy()
        {
            MinimapCompassUI.UnregisterMarker(MarkerIdReturnPortal);
            MinimapCompassUI.UnregisterMarker(MarkerIdOverlordBoss);

            if (_overlordTrackedOnHud)
            {
                BossHudOverlay.ClearTrackedBoss();
                BossHudOverlay.HideSkillWarning();
                _overlordTrackedOnHud = false;
            }

            if (_instance == this)
                _instance = null;
        }

        private void InitializeVolcanicWorldIfNeeded()
        {
            if (_initializedWorld) return;
            var map = ProceduralSkyIslandMap.ActiveInstance ?? FindAnyObjectByType<ProceduralSkyIslandMap>();
            if (map == null || map.mapThemeId != 1) return;

            _initializedWorld = true;

            EnsureSharedMeshesAndMaterials();
            map.ApplyVolcanicMap2MaterialAndAtmosphereRefinement();

            QuestProgressSystem.EnsureInstance();
            BossHudOverlay.EnsureInstance();
            MinimapCompassUI.EnsureInstance();

            var rootGo = new GameObject("__VolcanicAbyssRuntimeContent");
            rootGo.hideFlags = HideFlags.DontSave;
            rootGo.transform.SetParent(transform, false);
            _worldGeneratedRoot = rootGo.transform;

            var poolGo = new GameObject("__VolcanicVfxPool");
            poolGo.hideFlags = HideFlags.DontSave;
            poolGo.transform.SetParent(_worldGeneratedRoot, false);
            _vfxPoolRoot = poolGo.transform;

            RefreshPlayerAndCameraRefs();
            BuildAncientObsidianReturnPortal();
            SpawnObsidianMagmaOverlordBoss();
            BuildAmbientVolcanicAshSystem();
            ScanAndUpgradeVolcanicMonsters();
        }

        private void Update()
        {
            if (!Application.isPlaying) return;

            if (!_initializedWorld)
            {
                InitializeVolcanicWorldIfNeeded();
                if (!_initializedWorld) return;
            }

            float dt = Time.deltaTime;
            var map = ProceduralSkyIslandMap.ActiveInstance;
            if (map != null && map.mapThemeId == 1 && !map.IsVolcanicMaterialsRefined)
                map.ApplyVolcanicMap2MaterialAndAtmosphereRefinement();

            _refLookupTimer -= Time.unscaledDeltaTime;
            if (_refLookupTimer <= 0f || _player == null || _mainCam == null)
            {
                _refLookupTimer = 0.8f;
                RefreshPlayerAndCameraRefs();
            }

            if (!_defaultHubPortalHidden)
                TryHideSimpleHubReturnPortalMesh();

            _enemyScanTimer -= dt;
            if (_enemyScanTimer <= 0f)
            {
                _enemyScanTimer = 0.45f;
                ScanAndUpgradeVolcanicMonsters();
            }

            UpdateEliteMonsterVisuals(dt);
            UpdateObsidianOverlordBoss(dt);
            UpdateAncientReturnPortal(dt);
            UpdateGravityShards(dt);
            UpdateSubtleVolcanicAtmosphere(dt);

            if (_arenaIntroBannerTimer > 0f)
                _arenaIntroBannerTimer = Mathf.Max(0f, _arenaIntroBannerTimer - Time.unscaledDeltaTime);
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying || !_initializedWorld) return;
            UpdateAmbientVolcanicAsh(Time.deltaTime);
        }

        private void RefreshPlayerAndCameraRefs()
        {
            if (_player == null)
                _player = FindAnyObjectByType<MultiClassPlayerController>();
            if (_player != null && _playerStats == null)
                _playerStats = _player.GetComponent<PlayerStats>();
            if (_playerStats == null)
                _playerStats = FindAnyObjectByType<PlayerStats>();
            if (_mainCam == null)
                _mainCam = Camera.main;
        }

        private static Vector3 GridToWorld(float gx, float gy, float gz)
        {
            var map = ProceduralSkyIslandMap.ActiveInstance ?? FindAnyObjectByType<ProceduralSkyIslandMap>();
            float cellXZ = map != null ? map.cellSizeXZ : 2.5f;
            float cellY = map != null ? map.cellSizeY : 1.0f;
            Vector3 origin = map != null ? map.transform.position : Vector3.zero;
            return origin + new Vector3(gx * cellXZ, gy * cellY, gz * cellXZ);
        }

        private static float SampleSolidGroundY(Vector3 worldPos, float fallbackY)
        {
            float refY = fallbackY;
            var map = ProceduralSkyIslandMap.ActiveInstance;
            if (map != null && map.TryGetTerrainSurfaceY(worldPos, out float surfY))
                refY = surfY;

            int hitCount = Physics.RaycastNonAlloc(new Vector3(worldPos.x, refY + 14f, worldPos.z), Vector3.down, _rayHits, 32f);
            float bestY = refY;
            float bestDiff = float.MaxValue;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _rayHits[i].collider;
                if (col == null) continue;
                string n = col.name;
                if (n.Contains("Leaf") || n.Contains("Props_") || n.Contains("Cloud")) continue;
                float py = _rayHits[i].point.y;
                if (py > refY + 3.5f) continue;
                float diff = Mathf.Abs(py - refY);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    bestY = py;
                }
            }
            return bestY;
        }

        // =========================================================================================
        // 1. BIẾN THỂ QUÁI HẮC DIỆN / DUNG NHAM TRÊN MAP 2 (VOLCANIC ELITE MONSTER VARIANTS)
        // =========================================================================================

        private void ScanAndUpgradeVolcanicMonsters()
        {
            List<ProceduralEnemy> active = ProceduralEnemy.ActiveEnemies;
            int count = active.Count;
            for (int i = 0; i < count; i++)
            {
                ProceduralEnemy enemy = active[i];
                if (enemy == null || enemy == _overlordBoss) continue;
                if (enemy.enemyType == EnemyType.AncientDragonBoss
                    || enemy.enemyType == EnemyType.MagmaGolem
                    || enemy.enemyType == EnemyType.AbyssalScorpion
                    || enemy.enemyType == EnemyType.AshenWraith
                    || enemy.enemyType == EnemyType.ColossusTitanBoss
                    || enemy.enemyType == EnemyType.ScorpionEmperorBoss
                    || enemy.enemyType == EnemyType.ReaperArchonBoss)
                {
                    _upgradedEnemies.Add(enemy);
                    continue;
                }

                if (_upgradedEnemies.Contains(enemy)) continue;

                Transform bodyRoot = enemy.transform.Find("__EnemyBody");
                if (bodyRoot == null) continue;

                _upgradedEnemies.Add(enemy);
                ApplyVolcanicVariantToEnemy(enemy, bodyRoot);
            }
        }

        private void ApplyVolcanicVariantToEnemy(ProceduralEnemy enemy, Transform bodyRoot)
        {
            // Với 6 loài Quái & Đại Boss mới độc quyền của Map 2: giữ nguyên 100% thiết kế PBR & chỉ số gốc riêng biệt,
            // chỉ gắn thêm vòng nhiệt dung nham dưới chân để hòa quyện với mặt đất Xích Viêm!
            if (enemy.IsMap2NativeSpecies)
            {
                enemy.isVolcanicElite = true;
                var nativeHeat = new GameObject("VolcanicHeatHalo").transform;
                nativeHeat.gameObject.hideFlags = HideFlags.DontSave;
                nativeHeat.SetParent(bodyRoot, false);
                nativeHeat.localPosition = new Vector3(0f, 0.055f, 0f);
                float rNative = enemy.IsBoss ? 1.85f : 1.05f;
                CreateStaticMeshChild("ThermalRingOuter", nativeHeat, _sharedHollowRingMesh, Vector3.zero, Quaternion.identity, new Vector3(rNative, 1f, rNative), _matHeatRing, false);
                _eliteEntries.Add(new EliteVisualEntry
                {
                    Enemy = enemy,
                    HeatRingPivot = nativeHeat,
                    DorsalCrownPivot = null,
                    WasDeadLastCheck = enemy.IsDead
                });
                return;
            }

            // Nâng chỉ số xứng tầm Map 2 (dự phòng cho quái khác nếu có)
            bool wasFullHp = enemy.currentHp >= enemy.maxHp * 0.98f;
            enemy.isVolcanicElite = true;
            switch (enemy.enemyType)
            {
                case EnemyType.ArmoredSkeleton:
                    enemy.maxHp = 11500f;
                    enemy.damageMultiplier = 52f;
                    enemy.moveSpeed = 4.65f;
                    enemy.aggroRange = 22f;
                    bodyRoot.localScale *= 1.14f;
                    break;
                case EnemyType.OneHornDemon:
                    enemy.maxHp = 15500f;
                    enemy.damageMultiplier = 48f;
                    enemy.moveSpeed = 4.10f;
                    enemy.aggroRange = 24f;
                    bodyRoot.localScale *= 1.15f;
                    break;
                case EnemyType.FlowerFlamethrower:
                    enemy.maxHp = 13000f;
                    enemy.damageMultiplier = 55f;
                    enemy.moveSpeed = 3.55f;
                    enemy.aggroRange = 22f;
                    bodyRoot.localScale *= 1.14f;
                    break;
                case EnemyType.SkeletonLordBoss:
                    enemy.maxHp = 180000f;
                    enemy.damageMultiplier = 22f;
                    enemy.aggroRange = 32f;
                    break;
                case EnemyType.InfernoFloraBoss:
                    enemy.maxHp = 220000f;
                    enemy.damageMultiplier = 20f;
                    enemy.aggroRange = 32f;
                    break;
                case EnemyType.ThunderDemonBoss:
                    enemy.maxHp = 260000f;
                    enemy.damageMultiplier = 18f;
                    enemy.aggroRange = 34f;
                    break;
            }

            if (wasFullHp)
                enemy.currentHp = enemy.maxHp;

            // Khoác vật liệu PBR Hắc Diện Thạch - Bazan - Khe Dung Nham cho giáp quái Map 2 (không dùng màu neon nhựa!)
            MeshRenderer[] renderers = bodyRoot.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer mr = renderers[i];
                if (mr == null) continue;
                string rn = mr.name;

                if (rn.Contains("Armor") || rn.Contains("Helmet") || rn.Contains("Boot") || rn.Contains("Shield") || rn.Contains("FuelTank"))
                {
                    mr.sharedMaterial = _matMagmaCrust;
                }
                else if (rn.Contains("Pauldron") || rn.Contains("Trim") || rn.Contains("Brace") || rn.Contains("Guard") || rn.Contains("Collar"))
                {
                    mr.sharedMaterial = _matObsidianFacet;
                }
                else if (rn.Contains("Bone") || rn.Contains("Skull") || rn.Contains("Spine") || rn.Contains("Stem") || rn.Contains("DemonArm"))
                {
                    mr.sharedMaterial = _matBasaltDark;
                }
                else if (rn.Contains("Petal_"))
                {
                    mr.sharedMaterial = (i & 1) == 0 ? _matObsidianFacet : _matBasaltRust;
                }
            }

            // Gắn thêm vầng nhiệt dung nham dưới chân & cụm gai Hắc Diện Thạch sau lưng
            var heatPivot = new GameObject("VolcanicHeatHalo").transform;
            heatPivot.gameObject.hideFlags = HideFlags.DontSave;
            heatPivot.SetParent(bodyRoot, false);
            heatPivot.localPosition = new Vector3(0f, 0.055f, 0f);
            float haloR = enemy.IsBoss ? 1.85f : 1.02f;
            CreateStaticMeshChild("ThermalRingOuter", heatPivot, _sharedHollowRingMesh, Vector3.zero, Quaternion.identity, new Vector3(haloR, 1f, haloR), _matHeatRing, false);
            CreateStaticMeshChild("ThermalRingInner", heatPivot, _sharedHollowRingMesh, Vector3.up * 0.015f, Quaternion.identity, new Vector3(haloR * 0.68f, 1f, haloR * 0.68f), _matObsidianFacet, false);

            Transform dorsalPivot = null;
            if (!enemy.IsBoss)
            {
                dorsalPivot = new GameObject("VolcanicObsidianCarapace").transform;
                dorsalPivot.gameObject.hideFlags = HideFlags.DontSave;
                dorsalPivot.SetParent(bodyRoot, false);
                dorsalPivot.localPosition = new Vector3(0f, 1.30f, -0.18f);

                // Tấm giáp lưng vỏ dung nham nứt + 3 gai Hắc Diện Thạch vát nhọn
                CreateStaticMeshChild("MagmaBackPlate", dorsalPivot, _sharedUnitCubeMesh, Vector3.zero, Quaternion.Euler(8f, 0f, 0f), new Vector3(0.52f, 0.56f, 0.16f), _matMagmaCrust, false);
                CreateStaticMeshChild("ObsidianSpine_C", dorsalPivot, _sharedDiamondShardMesh, new Vector3(0f, 0.24f, -0.10f), Quaternion.Euler(-52f, 0f, 0f), new Vector3(0.16f, 0.14f, 0.54f), _matObsidianFacet, false);
                CreateStaticMeshChild("ObsidianSpine_L", dorsalPivot, _sharedDiamondShardMesh, new Vector3(-0.22f, 0.14f, -0.08f), Quaternion.Euler(-45f, -24f, 18f), new Vector3(0.13f, 0.12f, 0.42f), _matObsidianFacet, false);
                CreateStaticMeshChild("ObsidianSpine_R", dorsalPivot, _sharedDiamondShardMesh, new Vector3(0.22f, 0.14f, -0.08f), Quaternion.Euler(-45f, 24f, -18f), new Vector3(0.13f, 0.12f, 0.42f), _matObsidianFacet, false);
                CreateStaticMeshChild("MoltenCoreNode", dorsalPivot, _sharedUnitSphereMesh, new Vector3(0f, 0.04f, -0.09f), Quaternion.identity, new Vector3(0.18f, 0.22f, 0.10f), _matMoltenCore, false);
            }

            _eliteEntries.Add(new EliteVisualEntry
            {
                Enemy = enemy,
                HeatRingPivot = heatPivot,
                DorsalCrownPivot = dorsalPivot,
                WasDeadLastCheck = enemy.IsDead
            });
        }

        private void UpdateEliteMonsterVisuals(float dt)
        {
            for (int i = _eliteEntries.Count - 1; i >= 0; i--)
            {
                EliteVisualEntry entry = _eliteEntries[i];
                if (entry.Enemy == null)
                {
                    _eliteEntries.RemoveAt(i);
                    continue;
                }

                bool nowDead = entry.Enemy.IsDead;
                if (!entry.WasDeadLastCheck && nowDead && !entry.Enemy.IsBoss)
                {
                    // Quái tinh anh Map 2 thưởng thêm xu vàng núi lửa xứng tầm độ khó Map 2
                    if (Random.value < 0.65f)
                    {
                        float ang = Random.Range(0f, Mathf.PI * 2f);
                        Vector3 off = new Vector3(Mathf.Cos(ang) * 1.6f, 0f, Mathf.Sin(ang) * 1.6f);
                        WorldLootDrop.SpawnGoldCoin(entry.Enemy.transform.position, off, Random.Range(110, 190));
                    }
                }
                entry.WasDeadLastCheck = nowDead;
                _eliteEntries[i] = entry;

                if (!nowDead && entry.HeatRingPivot != null && entry.HeatRingPivot.gameObject.activeInHierarchy)
                {
                    if (_player == null || (entry.Enemy.transform.position - _player.transform.position).sqrMagnitude <= 4225f) // <= 65m
                        entry.HeatRingPivot.Rotate(0f, 44f * dt, 0f, Space.Self);
                }
            }
        }

        // =========================================================================================
        // 2. BOSS RIÊNG MAP 2: VIÊM MA CỔ ĐẾ / OBSIDIAN MAGMA OVERLORD (-64, 7, 62)
        // =========================================================================================

        private void SpawnObsidianMagmaOverlordBoss()
        {
            Vector3 arenaPos = GridToWorld(-64f, 7f, 62f);
            arenaPos.y = SampleSolidGroundY(arenaPos, arenaPos.y);

            var bossGo = new GameObject("WorldBoss_ObsidianMagmaOverlord");
            bossGo.hideFlags = HideFlags.DontSave;
            bossGo.transform.SetParent(_worldGeneratedRoot, false);
            bossGo.transform.position = arenaPos;
            bossGo.transform.rotation = Quaternion.Euler(0f, 135f, 0f); // Nhìn thẳng ra cầu vào Đấu Trường Xương Rồng

            _overlordBoss = bossGo.AddComponent<ProceduralEnemy>();
            _overlordBoss.Initialize(EnemyType.ThunderDemonBoss, arenaPos);

            // Thiết lập chỉ số Bá Chủ Vực Thẳm Map 2 (950,000 HP — cao hơn World Boss Rồng Map 1 một bậc hợp lý)
            _overlordBoss.isOverlordBoss = true;
            _overlordBoss.maxHp = 950000f;
            _overlordBoss.currentHp = 950000f;
            _overlordBaseMoveSpeed = 4.85f;
            _overlordBoss.moveSpeed = _overlordBaseMoveSpeed;
            _overlordBoss.aggroRange = 38f;
            _overlordBoss.attackRange = -1f;
            _overlordBoss.attackCooldown = 99999f;
            _upgradedEnemies.Add(_overlordBoss);

            RebuildOverlordMultiLayerModel();

            MinimapCompassUI.RegisterMarker(
                MarkerIdOverlordBoss,
                _overlordBoss.transform,
                MinimapMarkerType.Boss,
                GameSettingsManager.L("Viêm Ma Cổ Đế", "Obsidian Magma Overlord"));
        }

        private void RebuildOverlordMultiLayerModel()
        {
            if (_overlordBoss == null) return;
            _overlordBodyRoot = _overlordBoss.transform.Find("__EnemyBody");
            if (_overlordBodyRoot == null) return;

            Transform legL = _overlordBodyRoot.Find("Leg_LPivot");
            Transform legR = _overlordBodyRoot.Find("Leg_RPivot");
            Transform armL = _overlordBodyRoot.Find("Arm_LPivot");
            Transform armR = _overlordBodyRoot.Find("Arm_RPivot");
            Transform auraRing = _overlordBodyRoot.Find("BossAuraRingPivot");
            Transform backHalo = _overlordBodyRoot.Find("BossBackHaloPivot");

            // Xóa hình khối mặc định nhưng giữ nguyên 6 khớp Pivot để ProceduralEnemy tự diễn hoạt bước chân & xoay hào quang!
            for (int i = _overlordBodyRoot.childCount - 1; i >= 0; i--)
            {
                Transform c = _overlordBodyRoot.GetChild(i);
                if (c == legL || c == legR || c == armL || c == armR || c == auraRing || c == backHalo)
                {
                    ClearTransformChildren(c);
                }
                else
                {
                    Destroy(c.gameObject);
                }
            }

            _overlordBodyRoot.localScale = Vector3.one * 2.55f;
            _overlordLeftArm = armL;
            _overlordRightArm = armR;

            // 1. Pháp Trận Địa Mạch Hắc Diện - Dung Nham dưới chân
            if (auraRing != null)
            {
                auraRing.localPosition = new Vector3(0f, 0.05f, 0f);
                CreateStaticMeshChild("OverlordSealOuter", auraRing, _sharedHollowRingMesh, Vector3.zero, Quaternion.identity, new Vector3(1.95f, 1f, 1.95f), _matHeatRing, false);
                CreateStaticMeshChild("OverlordSealMid", auraRing, _sharedHollowRingMesh, Vector3.up * 0.02f, Quaternion.identity, new Vector3(1.42f, 1f, 1.42f), _matBronzeTrim, false);
                for (int i = 0; i < 8; i++)
                {
                    float ang = i * 45f * Mathf.Deg2Rad;
                    Vector3 rp = new Vector3(Mathf.Cos(ang) * 1.68f, 0.03f, Mathf.Sin(ang) * 1.68f);
                    CreateStaticMeshChild($"SealTooth_{i}", auraRing, _sharedDiamondShardMesh, rp, Quaternion.Euler(0f, -i * 45f + 90f, 0f), new Vector3(0.18f, 0.06f, 0.34f), _matObsidianFacet, false);
                }
            }

            // 2. Vòng 8 Mảnh Hắc Diện Tinh Thể Lơ Lửng Sau Lưng (Tectonic Obsidian Halo)
            if (backHalo != null)
            {
                backHalo.localPosition = new Vector3(0f, 1.68f, -0.44f);
                CreateStaticMeshChild("HaloIronRing", backHalo, _sharedHollowRingMesh, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(1.18f, 1f, 1.18f), _matDarkForgedIron, false);
                for (int i = 0; i < 8; i++)
                {
                    float deg = i * 45f;
                    float rad = deg * Mathf.Deg2Rad;
                    Vector3 sp = new Vector3(Mathf.Cos(rad) * 1.26f, Mathf.Sin(rad) * 1.26f, 0f);
                    Quaternion sr = Quaternion.Euler(0f, 0f, deg - 90f) * Quaternion.Euler(-90f, 0f, 0f);
                    CreateStaticMeshChild($"HaloObsidianShard_{i}", backHalo, _sharedDiamondShardMesh, sp, sr, new Vector3(0.22f, 0.16f, 0.72f), (i & 1) == 0 ? _matObsidianFacet : _matMagmaCrust, true);
                    CreateStaticMeshChild($"HaloEmberTip_{i}", backHalo, _sharedSpikeConeMesh, sp * 1.18f, Quaternion.Euler(0f, 0f, deg - 90f), new Vector3(0.12f, 0.24f, 0.12f), _matMoltenCore, false);
                }
            }

            // 3. Đôi Chân Trụ Đá Bazan & Giáp Hắc Diện Thạch Rèn Nặng
            if (legL != null)
            {
                legL.localPosition = new Vector3(-0.25f, 0.88f, 0f);
                CreateStaticMeshChild("ThighBasalt_L", legL, _sharedUnitCubeMesh, new Vector3(0f, -0.26f, 0f), Quaternion.identity, new Vector3(0.30f, 0.46f, 0.32f), _matBasaltDark, true);
                CreateStaticMeshChild("GreaveObsidian_L", legL, _sharedUnitCubeMesh, new Vector3(0f, -0.64f, 0.02f), Quaternion.identity, new Vector3(0.34f, 0.48f, 0.36f), _matMagmaCrust, true);
                CreateStaticMeshChild("KneeSpike_L", legL, _sharedDiamondShardMesh, new Vector3(0f, -0.42f, 0.20f), Quaternion.Euler(-25f, 0f, 0f), new Vector3(0.18f, 0.14f, 0.36f), _matObsidianFacet, true);
            }
            if (legR != null)
            {
                legR.localPosition = new Vector3(0.25f, 0.88f, 0f);
                CreateStaticMeshChild("ThighBasalt_R", legR, _sharedUnitCubeMesh, new Vector3(0f, -0.26f, 0f), Quaternion.identity, new Vector3(0.30f, 0.46f, 0.32f), _matBasaltDark, true);
                CreateStaticMeshChild("GreaveObsidian_R", legR, _sharedUnitCubeMesh, new Vector3(0f, -0.64f, 0.02f), Quaternion.identity, new Vector3(0.34f, 0.48f, 0.36f), _matMagmaCrust, true);
                CreateStaticMeshChild("KneeSpike_R", legR, _sharedDiamondShardMesh, new Vector3(0f, -0.42f, 0.20f), Quaternion.Euler(-25f, 0f, 0f), new Vector3(0.18f, 0.14f, 0.36f), _matObsidianFacet, true);
            }

            // 4. Thân Giáp Hắc Diện Đa Lớp + Lõi Lò Luyện Dung Nham Lộ Thiên Giữa Ngực
            CreateStaticMeshChild("PelvisPlate", _overlordBodyRoot, _sharedUnitCubeMesh, new Vector3(0f, 0.90f, 0f), Quaternion.identity, new Vector3(0.92f, 0.22f, 0.54f), _matDarkForgedIron, true);
            CreateStaticMeshChild("WarTasset_F", _overlordBodyRoot, _sharedUnitCubeMesh, new Vector3(0f, 0.66f, 0.27f), Quaternion.Euler(8f, 0f, 0f), new Vector3(0.44f, 0.42f, 0.08f), _matObsidianFacet, true);
            CreateStaticMeshChild("TorsoBasaltCore", _overlordBodyRoot, _sharedUnitCubeMesh, new Vector3(0f, 1.34f, 0f), Quaternion.identity, new Vector3(0.96f, 0.82f, 0.54f), _matMagmaCrust, true);
            CreateStaticMeshChild("ChestRibL", _overlordBodyRoot, _sharedUnitCubeMesh, new Vector3(-0.34f, 1.38f, 0.26f), Quaternion.Euler(0f, 0f, -14f), new Vector3(0.28f, 0.64f, 0.12f), _matObsidianFacet, true);
            CreateStaticMeshChild("ChestRibR", _overlordBodyRoot, _sharedUnitCubeMesh, new Vector3(0.34f, 1.38f, 0.26f), Quaternion.Euler(0f, 0f, 14f), new Vector3(0.28f, 0.64f, 0.12f), _matObsidianFacet, true);
            CreateStaticMeshChild("CollarBronze", _overlordBodyRoot, _sharedUnitCubeMesh, new Vector3(0f, 1.76f, 0.02f), Quaternion.identity, new Vector3(0.76f, 0.14f, 0.56f), _matBronzeTrim, true);
            CreateStaticMeshChild("ObsidianMantleBack", _overlordBodyRoot, _sharedUnitCubeMesh, new Vector3(0f, 1.12f, -0.32f), Quaternion.Euler(6f, 0f, 0f), new Vector3(1.04f, 1.38f, 0.09f), _matBasaltDark, true);

            var heartGo = CreateStaticMeshChild("FurnaceMagmaHeart", _overlordBodyRoot, _sharedUnitSphereMesh, new Vector3(0f, 1.36f, 0.24f), Quaternion.identity, new Vector3(0.34f, 0.40f, 0.18f), _matMoltenCore, false);
            _overlordCoreHeart = heartGo.transform;

            // 5. Đầu Mũ Chiến Đế Hắc Diện + 4 Sừng Cổ Long + Vương Miện Tinh Thể Đen
            var headPivot = new GameObject("OverlordHead").transform;
            headPivot.gameObject.hideFlags = HideFlags.DontSave;
            headPivot.SetParent(_overlordBodyRoot, false);
            headPivot.localPosition = new Vector3(0f, 2.02f, 0.02f);

            CreateStaticMeshChild("HelmSkull", headPivot, _sharedUnitCubeMesh, Vector3.zero, Quaternion.identity, new Vector3(0.54f, 0.54f, 0.54f), _matObsidianFacet, true);
            CreateStaticMeshChild("HelmVisor", headPivot, _sharedUnitCubeMesh, new Vector3(0f, -0.05f, 0.26f), Quaternion.identity, new Vector3(0.56f, 0.22f, 0.08f), _matDarkForgedIron, true);
            CreateStaticMeshChild("EyeEmber_L", headPivot, _sharedUnitCubeMesh, new Vector3(-0.12f, 0.06f, 0.28f), Quaternion.identity, new Vector3(0.13f, 0.07f, 0.04f), _matMoltenCore, false);
            CreateStaticMeshChild("EyeEmber_R", headPivot, _sharedUnitCubeMesh, new Vector3(0.12f, 0.06f, 0.28f), Quaternion.identity, new Vector3(0.13f, 0.07f, 0.04f), _matMoltenCore, false);
            CreateStaticMeshChild("CrownCenterSpire", headPivot, _sharedDiamondShardMesh, new Vector3(0f, 0.42f, 0.12f), Quaternion.Euler(-78f, 0f, 0f), new Vector3(0.18f, 0.14f, 0.58f), _matMagmaCrust, true);

            // Cặp Đại Giác uốn vươn cao hai bên thái dương
            CreateStaticMeshChild("GreatHorn_L", headPivot, _sharedSpikeConeMesh, new Vector3(-0.34f, 0.34f, -0.04f), Quaternion.Euler(-18f, 0f, 34f), new Vector3(0.20f, 0.78f, 0.20f), _matObsidianFacet, true);
            CreateStaticMeshChild("GreatHorn_R", headPivot, _sharedSpikeConeMesh, new Vector3(0.34f, 0.34f, -0.04f), Quaternion.Euler(-18f, 0f, -34f), new Vector3(0.20f, 0.78f, 0.20f), _matObsidianFacet, true);
            CreateStaticMeshChild("SubHorn_L", headPivot, _sharedSpikeConeMesh, new Vector3(-0.28f, 0.16f, -0.20f), Quaternion.Euler(-48f, -15f, 26f), new Vector3(0.14f, 0.52f, 0.14f), _matBasaltRust, true);
            CreateStaticMeshChild("SubHorn_R", headPivot, _sharedSpikeConeMesh, new Vector3(0.28f, 0.16f, -0.20f), Quaternion.Euler(-48f, 15f, -26f), new Vector3(0.14f, 0.52f, 0.14f), _matBasaltRust, true);

            // 6. Tay Trái: Cầu Vai Dung Nham + Khiên Tháp Hắc Diện (Obsidian Bastion Shield)
            if (armL != null)
            {
                armL.localPosition = new Vector3(-0.64f, 1.62f, 0f);
                CreateStaticMeshChild("Pauldron_L", armL, _sharedUnitCubeMesh, new Vector3(-0.08f, 0.10f, 0f), Quaternion.Euler(0f, 0f, 12f), new Vector3(0.48f, 0.38f, 0.52f), _matMagmaCrust, true);
                CreateStaticMeshChild("PauldronHorn_L", armL, _sharedDiamondShardMesh, new Vector3(-0.26f, 0.32f, 0f), Quaternion.Euler(-55f, -90f, 0f), new Vector3(0.20f, 0.16f, 0.54f), _matObsidianFacet, true);
                CreateStaticMeshChild("Forearm_L", armL, _sharedUnitCubeMesh, new Vector3(0f, -0.36f, 0f), Quaternion.identity, new Vector3(0.26f, 0.68f, 0.26f), _matDarkForgedIron, true);
                CreateStaticMeshChild("BastionShieldBody", armL, _sharedUnitCubeMesh, new Vector3(-0.20f, -0.46f, 0.22f), Quaternion.identity, new Vector3(0.14f, 1.18f, 0.78f), _matObsidianFacet, true);
                CreateStaticMeshChild("BastionShieldTrim", armL, _sharedUnitCubeMesh, new Vector3(-0.25f, -0.46f, 0.22f), Quaternion.identity, new Vector3(0.06f, 1.24f, 0.84f), _matBronzeTrim, true);
                CreateStaticMeshChild("BastionShieldMagma", armL, _sharedDiamondShardMesh, new Vector3(-0.29f, -0.46f, 0.22f), Quaternion.Euler(0f, -90f, 0f), new Vector3(0.32f, 0.64f, 0.12f), _matMoltenCore, false);
            }

            // 7. Tay Phải: XÍCH VIÊM HẮC DIỆN ĐẠI KÍCH (Obsidian Magma Great-Halberd)
            if (armR != null)
            {
                armR.localPosition = new Vector3(0.64f, 1.62f, 0f);
                CreateStaticMeshChild("Pauldron_R", armR, _sharedUnitCubeMesh, new Vector3(0.08f, 0.10f, 0f), Quaternion.Euler(0f, 0f, -12f), new Vector3(0.48f, 0.38f, 0.52f), _matMagmaCrust, true);
                CreateStaticMeshChild("PauldronHorn_R", armR, _sharedDiamondShardMesh, new Vector3(0.26f, 0.32f, 0f), Quaternion.Euler(-55f, 90f, 0f), new Vector3(0.20f, 0.16f, 0.54f), _matObsidianFacet, true);
                CreateStaticMeshChild("Forearm_R", armR, _sharedUnitCubeMesh, new Vector3(0f, -0.36f, 0f), Quaternion.identity, new Vector3(0.26f, 0.68f, 0.26f), _matDarkForgedIron, true);

                var weaponPivot = new GameObject("OverlordGreatHalberd").transform;
                weaponPivot.gameObject.hideFlags = HideFlags.DontSave;
                weaponPivot.SetParent(armR, false);
                weaponPivot.localPosition = new Vector3(0.02f, -0.58f, 0.18f);

                CreateStaticMeshChild("HalberdShaft", weaponPivot, _sharedUnitCubeMesh, new Vector3(0f, 0f, 0.65f), Quaternion.identity, new Vector3(0.11f, 0.11f, 2.75f), _matDarkForgedIron, true);
                CreateStaticMeshChild("HalberdGuard", weaponPivot, _sharedUnitCubeMesh, new Vector3(0f, 0f, 1.48f), Quaternion.identity, new Vector3(0.64f, 0.18f, 0.18f), _matBronzeTrim, true);
                CreateStaticMeshChild("HalberdCoreGem", weaponPivot, _sharedUnitSphereMesh, new Vector3(0f, 0f, 1.52f), Quaternion.identity, new Vector3(0.24f, 0.24f, 0.24f), _matMoltenCore, false);
                CreateStaticMeshChild("HalberdSpearTip", weaponPivot, _sharedDiamondShardMesh, new Vector3(0f, 0f, 1.56f), Quaternion.identity, new Vector3(0.32f, 0.14f, 1.38f), _matObsidianFacet, true);
                CreateStaticMeshChild("HalberdMoltenEdge", weaponPivot, _sharedDiamondShardMesh, new Vector3(0f, 0f, 1.62f), Quaternion.identity, new Vector3(0.38f, 0.06f, 1.26f), _matMoltenCore, false);
                CreateStaticMeshChild("HalberdAxeWing_U", weaponPivot, _sharedDiamondShardMesh, new Vector3(0f, 0.16f, 1.42f), Quaternion.Euler(-52f, 0f, 0f), new Vector3(0.12f, 0.42f, 0.74f), _matMagmaCrust, true);
                CreateStaticMeshChild("HalberdAxeWing_D", weaponPivot, _sharedDiamondShardMesh, new Vector3(0f, -0.16f, 1.42f), Quaternion.Euler(52f, 0f, 0f), new Vector3(0.12f, 0.42f, 0.74f), _matMagmaCrust, true);

                var tipGo = new GameObject("HalberdImpactTip");
                tipGo.hideFlags = HideFlags.DontSave;
                tipGo.transform.SetParent(weaponPivot, false);
                tipGo.transform.localPosition = new Vector3(0f, 0f, 2.70f);
                _overlordHalberdTip = tipGo.transform;
            }
        }

        private void UpdateObsidianOverlordBoss(float dt)
        {
            if (_overlordBoss == null) return;

            bool isDeadNow = _overlordBoss.IsDead;

            // Xử lý khoảnh khắc kết liễu Viêm Ma Cổ Đế
            if (!_overlordWasDead && isDeadNow)
            {
                _overlordWasDead = true;
                _overlordCastingSkill = false;
                if (_overlordTrackedOnHud)
                {
                    BossHudOverlay.HideSkillWarning();
                    BossHudOverlay.ClearTrackedBoss();
                    _overlordTrackedOnHud = false;
                }
                HandleOverlordDefeated();
                return;
            }

            // Khi hồi sinh lại sau chu kỳ nghỉ Đấu Trường -> đặt lại đúng 950,000 HP
            if (_overlordWasDead && !isDeadNow)
            {
                _overlordWasDead = false;
                _overlordBoss.maxHp = 950000f;
                _overlordBoss.currentHp = 950000f;
                _overlordBoss.moveSpeed = _overlordBaseMoveSpeed;
                _overlordSkillCooldown = 2.5f;
            }

            if (isDeadNow) return;

            // Nhịp đập Lõi Dung Nham trước ngực Boss theo Phase máu
            float hpRatio = Mathf.Clamp01(_overlordBoss.currentHp / Mathf.Max(1f, _overlordBoss.maxHp));
            int phase = hpRatio > 0.6667f ? 1 : (hpRatio > 0.3334f ? 2 : 3);
            if (_overlordCoreHeart != null)
            {
                float pulseSpeed = phase == 1 ? 4.2f : (phase == 2 ? 7.0f : 10.5f);
                float s = 1f + Mathf.Sin(Time.time * pulseSpeed) * 0.12f;
                _overlordCoreHeart.localScale = new Vector3(0.34f * s, 0.40f * s, 0.18f * s);
            }

            if (_player == null) return;

            Vector3 toPlayer = _player.transform.position - _overlordBoss.transform.position;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;

            // Thanh BossHudOverlay CHỈ hiển thị khi người chơi đã đánh trúng Viêm Ma Cổ Đế (ShouldShowHealthBar == true)
            if (dist <= 38f && !_arenaIntroShownOnce)
            {
                _arenaIntroShownOnce = true;
                _arenaIntroBannerTimer = 4.6f;
            }

            _overlordTrackedOnHud = _overlordBoss.ShouldShowHealthBar
                && BossHudOverlay.ActiveBoss == _overlordBoss
                && BossHudOverlay.IsBossBarVisible;

            if (_overlordCastingSkill)
            {
                if (toPlayer.sqrMagnitude > 0.04f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(toPlayer.normalized);
                    _overlordBoss.transform.rotation = Quaternion.Slerp(_overlordBoss.transform.rotation, targetRot, 7.5f * dt);
                }
                return;
            }

            _overlordBaseMoveSpeed = phase == 1 ? 4.85f : (phase == 2 ? 5.35f : 5.85f);
            _overlordBoss.moveSpeed = _overlordBaseMoveSpeed;

            if (dist > 36f) return;

            _overlordSkillCooldown -= dt;
            if (_overlordSkillCooldown <= 0f && dist <= 28f)
            {
                int nextSkill = PickNextOverlordSkill(dist);
                float baseCd = phase == 1 ? 4.1f : (phase == 2 ? 3.3f : 2.65f);
                _overlordSkillCooldown = baseCd;
                StartCoroutine(ExecuteOverlordSkillRoutine(nextSkill, phase));
            }
        }

        private int PickNextOverlordSkill(float distToPlayer)
        {
            // 0 = Vòng Lửa Địa Mạch, 1 = Thiên Thạch Hắc Diện Trận, 2 = Liệt Địa Thập Tự Dung Nham
            int pick;
            if (distToPlayer > 15f)
                pick = Random.value < 0.65f ? 1 : 0;
            else
                pick = Random.Range(0, 3);

            if (pick == _overlordLastSkillIndex)
                pick = (pick + 1 + Random.Range(0, 2)) % 3;

            _overlordLastSkillIndex = pick;
            return pick;
        }

        private IEnumerator ExecuteOverlordSkillRoutine(int skillIndex, int phase)
        {
            _overlordCastingSkill = true;
            if (_overlordBoss != null)
                _overlordBoss.moveSpeed = 0f;

            if (skillIndex == 0)
            {
                BossHudOverlay.ShowSkillWarning(
                    "ĐỊA MẠCH DUNG NHAM — NHẢY QUA VÒNG LỬA!",
                    "TECTONIC MAGMA RINGS — JUMP OVER!",
                    1.30f,
                    true);
                yield return StartCoroutine(OverlordMagmaRingsSkillRoutine(phase));
            }
            else if (skillIndex == 1)
            {
                BossHudOverlay.ShowSkillWarning(
                    "THIÊN THẠCH HẮC DIỆN TRẬN!",
                    "OBSIDIAN METEOR CATACLYSM!",
                    1.50f,
                    true);
                yield return StartCoroutine(OverlordMeteorCataclysmSkillRoutine(phase));
            }
            else
            {
                BossHudOverlay.ShowSkillWarning(
                    "LIỆT ĐỊA THẬP TỰ DUNG NHAM!",
                    "OBSIDIAN FISSURE ERUPTION!",
                    1.15f,
                    true);
                yield return StartCoroutine(OverlordCrossFissureSkillRoutine(phase));
            }

            if (_overlordBoss != null && !_overlordBoss.IsDead)
                _overlordBoss.moveSpeed = _overlordBaseMoveSpeed;

            _overlordCastingSkill = false;
        }

        /// <summary>
        /// Chiêu 1: ĐỊA MẠCH DUNG NHAM — Dậm Đại Kích xuống sàn Đấu Trường, phát tán 2-3 Vòng Lửa Mặt Đất đồng tâm
        /// lan rộng từ 1.8m ra 22m (người chơi có thể Nhảy / Khinh Công vượt qua sóng lửa!).
        /// </summary>
        private IEnumerator OverlordMagmaRingsSkillRoutine(int phase)
        {
            if (_overlordBoss == null) yield break;
            Vector3 origin = _overlordBoss.transform.position;
            origin.y = SampleSolidGroundY(origin, origin.y);

            StartCoroutine(PlayPooledTelegraphRoutine(origin, 19.5f, 1.25f, new Color(0.95f, 0.34f, 0.08f)));

            // Tư thế giơ Đại Kích tụ lực trên cao
            float windup = 1.25f;
            float t = 0f;
            while (t < windup && _overlordBoss != null && !_overlordBoss.IsDead)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / windup);
                if (_overlordRightArm != null)
                    _overlordRightArm.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -142f, u), 0f, -12f);
                if (_overlordLeftArm != null)
                    _overlordLeftArm.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -48f, u), 22f, 0f);
                yield return null;
            }

            if (_overlordBoss == null || _overlordBoss.IsDead) yield break;

            // Bổ Đại Kích xuống đất!
            if (_overlordRightArm != null) _overlordRightArm.localRotation = Quaternion.Euler(36f, 0f, 0f);
            ProceduralSfxManager.PlayDragonRoar();
            ProceduralSkyIslandMap.ActiveInstance?.CreateTemporaryCrater(origin, 3.4f, 2.8f, true);
            SpawnGravityShardBurst(origin + Vector3.up * 0.4f, 12, 6.5f, 13.5f, 0.36f);

            int waveCount = phase >= 3 ? 3 : 2;
            for (int w = 0; w < waveCount; w++)
            {
                if (_overlordBoss == null || _overlordBoss.IsDead) break;
                StartCoroutine(ExpandGroundMagmaWaveRingRoutine(origin, 22.0f, 1.35f, 4800f + phase * 950f));
                if (w < waveCount - 1)
                    yield return new WaitForSeconds(0.46f);
            }

            yield return new WaitForSeconds(0.35f);
            if (_overlordRightArm != null) _overlordRightArm.localRotation = Quaternion.identity;
            if (_overlordLeftArm != null) _overlordLeftArm.localRotation = Quaternion.identity;
        }

        private IEnumerator ExpandGroundMagmaWaveRingRoutine(Vector3 center, float maxRadius, float duration, float waveDamage)
        {
            GameObject outerRing = AcquirePooledMesh(_ringPool, _sharedHollowRingMesh, _matVfxAdditive, "MagmaWaveOuter");
            GameObject innerRing = AcquirePooledMesh(_ringPool, _sharedHollowRingMesh, _matVfxAlpha, "MagmaWaveCrust");

            const int crownSpikes = 8;
            GameObject[] spikes = new GameObject[crownSpikes];
            for (int i = 0; i < crownSpikes; i++)
                spikes[i] = AcquirePooledMesh(_spikePool, _sharedSpikeConeMesh, _matObsidianFacet, "WaveObsidianTooth");

            MeshRenderer outerMr = outerRing.GetComponent<MeshRenderer>();
            MeshRenderer innerMr = innerRing.GetComponent<MeshRenderer>();

            float yBase = center.y + 0.18f;
            outerRing.transform.position = new Vector3(center.x, yBase, center.z);
            innerRing.transform.position = new Vector3(center.x, yBase + 0.04f, center.z);

            bool hitPlayerThisWave = false;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / duration);
                float curR = Mathf.Lerp(1.6f, maxRadius, u);
                float fade = 1f - u * u * 0.85f;

                outerRing.transform.localScale = new Vector3(curR, 1f, curR);
                outerRing.transform.Rotate(0f, 95f * Time.deltaTime, 0f, Space.Self);
                innerRing.transform.localScale = new Vector3(curR * 0.92f, 1f, curR * 0.92f);
                innerRing.transform.Rotate(0f, -120f * Time.deltaTime, 0f, Space.Self);

                ApplyRendererMpbColor(outerMr, new Color(0.96f, 0.38f, 0.08f, 0.82f * fade));
                ApplyRendererMpbColor(innerMr, new Color(0.22f, 0.08f, 0.06f, 0.88f * fade));

                float toothH = Mathf.Sin(u * Mathf.PI) * 1.45f;
                for (int i = 0; i < crownSpikes; i++)
                {
                    float ang = (i * (360f / crownSpikes) + elapsed * 75f) * Mathf.Deg2Rad;
                    spikes[i].transform.position = new Vector3(center.x + Mathf.Cos(ang) * curR, center.y + 0.05f, center.z + Mathf.Sin(ang) * curR);
                    spikes[i].transform.rotation = Quaternion.Euler(14f, -ang * Mathf.Rad2Deg, 0f);
                    spikes[i].transform.localScale = new Vector3(0.52f, Mathf.Max(0.12f, toothH), 0.52f);
                }

                // Kiểm tra va chạm vòng lửa mặt đất (nhảy cao hơn +1.75m sẽ né hoàn toàn!)
                if (!hitPlayerThisWave && _player != null && _playerStats != null)
                {
                    Vector3 pPos = _player.transform.position;
                    float dx = pPos.x - center.x;
                    float dz = pPos.z - center.z;
                    float pDist = Mathf.Sqrt(dx * dx + dz * dz);
                    float heightAboveFloor = pPos.y - center.y;

                    if (Mathf.Abs(pDist - curR) <= 1.35f && heightAboveFloor < 1.75f && heightAboveFloor > -1.5f)
                    {
                        hitPlayerThisWave = true;
                        _playerStats.TakeDamage(waveDamage);
                    }
                }

                yield return null;
            }

            ReleasePooledMesh(_ringPool, outerRing);
            ReleasePooledMesh(_ringPool, innerRing);
            for (int i = 0; i < crownSpikes; i++)
                ReleasePooledMesh(_spikePool, spikes[i]);
        }

        /// <summary>
        /// Chiêu 2: THIÊN THẠCH HẮC DIỆN TRẬN — Triệu hồi 6-8 khối thiên thạch Hắc Diện - Dung Nham lao chéo từ bầu trời
        /// có gia tốc rơi, nổ sóng xung kích đa lớp, văng mảnh đá bazan chịu trọng lực & đục hố địa hình tạm thời!
        /// </summary>
        private IEnumerator OverlordMeteorCataclysmSkillRoutine(int phase)
        {
            if (_overlordBoss == null) yield break;

            int meteorCount = phase == 1 ? 5 : (phase == 2 ? 7 : 8);
            Vector3 arenaCenter = _overlordBoss.transform.position;
            Vector3 playerRef = _player != null ? _player.transform.position : (arenaCenter + _overlordBoss.transform.forward * 10f);

            if (_overlordRightArm != null) _overlordRightArm.localRotation = Quaternion.Euler(-125f, 0f, 15f);
            if (_overlordLeftArm != null) _overlordLeftArm.localRotation = Quaternion.Euler(-115f, 0f, -15f);

            for (int i = 0; i < meteorCount; i++)
            {
                if (_overlordBoss == null || _overlordBoss.IsDead) break;

                Vector3 targetPos;
                if (i == 0 && _player != null)
                {
                    targetPos = _player.transform.position;
                }
                else if (i == 3 && _player != null)
                {
                    targetPos = _player.transform.position + _player.transform.forward * 3.5f;
                }
                else
                {
                    float ang = (i * (360f / meteorCount) + Random.Range(-18f, 18f)) * Mathf.Deg2Rad;
                    float rad = Random.Range(4.5f, 15.5f);
                    targetPos = playerRef + new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                }

                targetPos.y = SampleSolidGroundY(targetPos, arenaCenter.y);
                StartCoroutine(SpawnSingleObsidianMeteorRoutine(targetPos, 0.95f, 6200f + phase * 1200f, i % 2 == 0));

                yield return new WaitForSeconds(0.18f);
            }

            yield return new WaitForSeconds(0.85f);
            if (_overlordRightArm != null) _overlordRightArm.localRotation = Quaternion.identity;
            if (_overlordLeftArm != null) _overlordLeftArm.localRotation = Quaternion.identity;
        }

        private IEnumerator SpawnSingleObsidianMeteorRoutine(Vector3 impactPos, float telegraphDur, float impactDamage, bool deformTerrain)
        {
            const float blastRadius = 3.8f;
            StartCoroutine(PlayPooledTelegraphRoutine(impactPos, blastRadius, telegraphDur, new Color(0.94f, 0.28f, 0.08f)));

            // Chờ pha cảnh báo đầu trước khi thiên thạch xé gió lao xuống
            float preWait = telegraphDur * 0.42f;
            yield return new WaitForSeconds(preWait);

            float fallDur = Mathf.Max(0.28f, telegraphDur - preWait);
            Vector3 skyStart = impactPos + new Vector3(-7.5f, 24.0f, -5.5f);
            Vector3 fallDir = (impactPos - skyStart).normalized;

            // Khối thiên thạch đa lớp: Vỏ Hắc Diện Thạch vát cạnh + Lõi Dung Nham nóng chảy + Đuôi lửa kéo dài
            GameObject shell = AcquirePooledMesh(_shardPool, _sharedDiamondShardMesh, _matMagmaCrust, "MeteorObsidianShell");
            GameObject core = AcquirePooledMesh(_discPool, _sharedUnitSphereMesh, _matMoltenCore, "MeteorMoltenCore");
            GameObject tail = AcquirePooledMesh(_spikePool, _sharedSpikeConeMesh, _matVfxAdditive, "MeteorFlameTail");

            MeshRenderer tailMr = tail.GetComponent<MeshRenderer>();
            ApplyRendererMpbColor(tailMr, new Color(0.98f, 0.44f, 0.08f, 0.78f));

            float elapsed = 0f;
            while (elapsed < fallDur)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / fallDur);
                // Gia tốc rơi bậc 2 tạo lực đập cực nặng!
                float accelU = u * u;
                Vector3 curPos = Vector3.Lerp(skyStart, impactPos + Vector3.up * 0.35f, accelU);

                shell.transform.position = curPos;
                shell.transform.Rotate(260f * Time.deltaTime, 190f * Time.deltaTime, 140f * Time.deltaTime, Space.Self);
                shell.transform.localScale = new Vector3(1.55f, 1.35f, 1.85f);

                core.transform.position = curPos;
                core.transform.localScale = Vector3.one * 1.18f;

                tail.transform.position = curPos - fallDir * 1.85f;
                tail.transform.rotation = Quaternion.FromToRotation(Vector3.up, -fallDir);
                tail.transform.localScale = new Vector3(1.35f, Mathf.Lerp(2.4f, 5.2f, u), 1.35f);

                yield return null;
            }

            ReleasePooledMesh(_shardPool, shell);
            ReleasePooledMesh(_discPool, core);
            ReleasePooledMesh(_spikePool, tail);

            // Nổ va chạm đa lớp: Lõi chớp + Sóng xung kích mặt đất + Mảnh vỡ Hắc Diện chịu trọng lực + Hố Voxel
            StartCoroutine(PlayPooledImpactShockwaveRoutine(impactPos, 0.9f, blastRadius * 1.28f, 0.38f));
            SpawnGravityShardBurst(impactPos + Vector3.up * 0.35f, 8, 5.5f, 12.0f, 0.32f);

            if (deformTerrain)
                ProceduralSkyIslandMap.ActiveInstance?.CreateTemporaryCrater(impactPos, 2.8f, 2.6f, true);

            if (_player != null && _playerStats != null)
            {
                Vector3 diff = _player.transform.position - impactPos;
                diff.y = 0f;
                if (diff.magnitude <= blastRadius && Mathf.Abs(_player.transform.position.y - impactPos.y) < 3.6f)
                    _playerStats.TakeDamage(impactDamage);
            }
        }

        /// <summary>
        /// Chiêu 3: LIỆT ĐỊA THẬP TỰ DUNG NHAM — Quét Đại Kích khắc 4 khe địa chấn chữ X hướng thẳng vào người chơi,
        /// kích nổ tuần tự gai Hắc Diện Thạch khổng lồ dọc 4 hướng!
        /// </summary>
        private IEnumerator OverlordCrossFissureSkillRoutine(int phase)
        {
            if (_overlordBoss == null) yield break;

            Vector3 origin = _overlordBoss.transform.position;
            origin.y = SampleSolidGroundY(origin, origin.y);

            Vector3 forwardDir = _overlordBoss.transform.forward;
            if (_player != null)
            {
                Vector3 toP = _player.transform.position - origin;
                toP.y = 0f;
                if (toP.sqrMagnitude > 0.05f)
                    forwardDir = toP.normalized;
            }

            Vector3[] dirs = new Vector3[4];
            dirs[0] = forwardDir;
            dirs[1] = Quaternion.Euler(0f, 90f, 0f) * forwardDir;
            dirs[2] = Quaternion.Euler(0f, 180f, 0f) * forwardDir;
            dirs[3] = Quaternion.Euler(0f, 270f, 0f) * forwardDir;

            const int stepsPerLine = 6;
            const float stepSpacing = 2.85f;

            // Cảnh báo 4 đường nứt địa chấn trước 0.95s
            for (int d = 0; d < 4; d++)
            {
                for (int s = 1; s <= stepsPerLine; s += 2)
                {
                    Vector3 pt = origin + dirs[d] * (s * stepSpacing);
                    pt.y = SampleSolidGroundY(pt, origin.y);
                    StartCoroutine(PlayPooledTelegraphRoutine(pt, 1.85f, 0.92f, new Color(0.96f, 0.36f, 0.08f)));
                }
            }

            if (_overlordRightArm != null) _overlordRightArm.localRotation = Quaternion.Euler(-35f, -65f, 0f);
            yield return new WaitForSeconds(0.92f);

            if (_overlordBoss == null || _overlordBoss.IsDead) yield break;
            if (_overlordRightArm != null) _overlordRightArm.localRotation = Quaternion.Euler(18f, 55f, 0f);

            float spikeDamage = 5400f + phase * 1050f;
            bool hitPlayerOnce = false;

            for (int s = 1; s <= stepsPerLine; s++)
            {
                float dist = s * stepSpacing;
                for (int d = 0; d < 4; d++)
                {
                    Vector3 pt = origin + dirs[d] * dist;
                    pt.y = SampleSolidGroundY(pt, origin.y);
                    StartCoroutine(EruptObsidianFissureSpikeRoutine(pt, dirs[d], 0.52f));

                    if (s == 3 || s == 6)
                        SpawnGravityShardBurst(pt + Vector3.up * 0.3f, 4, 4.0f, 9.0f, 0.25f);

                    if (!hitPlayerOnce && _player != null && _playerStats != null)
                    {
                        Vector3 diff = _player.transform.position - pt;
                        diff.y = 0f;
                        if (diff.magnitude <= 2.15f && Mathf.Abs(_player.transform.position.y - pt.y) < 3.2f)
                        {
                            hitPlayerOnce = true;
                            _playerStats.TakeDamage(spikeDamage);
                        }
                    }
                }
                yield return new WaitForSeconds(0.085f);
            }

            yield return new WaitForSeconds(0.35f);
            if (_overlordRightArm != null) _overlordRightArm.localRotation = Quaternion.identity;
        }

        private IEnumerator EruptObsidianFissureSpikeRoutine(Vector3 groundPos, Vector3 dir, float duration)
        {
            GameObject spike = AcquirePooledMesh(_shardPool, _sharedDiamondShardMesh, _matObsidianFacet, "FissureObsidianSpike");
            GameObject baseRing = AcquirePooledMesh(_ringPool, _sharedHollowRingMesh, _matVfxAdditive, "FissureBaseGlow");
            MeshRenderer ringMr = baseRing.GetComponent<MeshRenderer>();

            Quaternion baseRot = Quaternion.LookRotation(dir) * Quaternion.Euler(-74f, 0f, 0f);
            spike.transform.rotation = baseRot;
            baseRing.transform.position = groundPos + Vector3.up * 0.12f;
            baseRing.transform.rotation = Quaternion.identity;

            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / duration);
                float rise = u < 0.28f ? (u / 0.28f) : Mathf.Clamp01(1f - (u - 0.28f) / 0.72f);
                float len = Mathf.Lerp(0.2f, 3.65f, rise);

                spike.transform.position = groundPos + Vector3.up * (len * 0.22f);
                spike.transform.localScale = new Vector3(0.78f, 0.72f, len);

                float ringS = Mathf.Lerp(0.8f, 2.25f, u);
                baseRing.transform.localScale = new Vector3(ringS, 1f, ringS);
                ApplyRendererMpbColor(ringMr, new Color(0.96f, 0.40f, 0.08f, (1f - u) * 0.72f));
                yield return null;
            }

            ReleasePooledMesh(_shardPool, spike);
            ReleasePooledMesh(_ringPool, baseRing);
        }

        private void HandleOverlordDefeated()
        {
            Vector3 center = _overlordBoss != null ? _overlordBoss.transform.position : GridToWorld(-64f, 7f, 62f);

            // Đảm bảo chắc chắn QuestProgressSystem ghi nhận tiêu diệt Boss Bá Chủ Vực Thẳm Map 2 ngay khi kết liễu
            QuestProgressSystem qSys = QuestProgressSystem.EnsureInstance();
            if (qSys != null && !qSys.AllQuestsCompleted && qSys.ActiveQuestIndex == qSys.TotalQuests - 1)
            {
                QuestProgressSystem.NotifyEnemyKilled(_overlordBoss != null ? _overlordBoss.enemyType : EnemyType.ThunderDemonBoss, true);
            }

            if (_playerStats != null)
            {
                _playerStats.GainExp(7500L);
                _playerStats.AddSkillPoints(5000);
            }

            // Chờ hết 0.82s Slow-Motion của Đòn Kết Liễu (lúc Boss ngã gục xong) rồi mới tung vật phẩm ở tốc độ thực 1.0x!
            StartCoroutine(SpawnOverlordLootAfterFinisherRoutine(center));
        }

        private IEnumerator SpawnOverlordLootAfterFinisherRoutine(Vector3 center)
        {
            yield return new WaitForSecondsRealtime(0.83f);

            ProceduralSfxManager.PlayRedLootDrop();
            SpawnGravityShardBurst(center + Vector3.up * 1.6f, 18, 7.5f, 15.0f, 0.42f);

            // 1. Mưa 20 Đồng Xu Vàng Rồng giá trị cao (420 - 680 Vàng/xu ~ 11,000 Vàng)
            const int coinCount = 20;
            for (int i = 0; i < coinCount; i++)
            {
                float ang = (i / (float)coinCount) * Mathf.PI * 2f + Random.Range(-0.18f, 0.18f);
                float dist = Random.Range(2.2f, 7.6f);
                Vector3 offset = new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                WorldLootDrop.SpawnGoldCoin(center, offset, Random.Range(420, 681));
            }

            // 2. Chắc chắn rơi 2 viên Xích Long Pháp Châu / Kim Cương Đỏ Đột Phá
            for (int d = 0; d < 2; d++)
            {
                float ang = (d * Mathf.PI) + Random.Range(-0.4f, 0.4f);
                Vector3 dOff = new Vector3(Mathf.Cos(ang) * 2.8f, 0f, Mathf.Sin(ang) * 2.8f);
                WorldLootDrop.SpawnRedDiamond(center, dOff);
            }

            // 3. Chắc chắn rơi 1 Trang Bị Cao Cấp (60% Đồ Đỏ Thần Thoại, 40% Đồ Cam Hoàng Kim)
            RedItemKind[] equipPool =
            {
                RedItemKind.CrimsonDragonBlade,
                RedItemKind.CrimsonDragonGauntlets,
                RedItemKind.CrimsonDragonOrb,
                RedItemKind.CrimsonDragonArmor,
                RedItemKind.CrimsonDragonPants,
                RedItemKind.CrimsonDragonBoots,
                RedItemKind.CrimsonDragonWings
            };
            GearRarity rarity = Random.value < 0.60f ? GearRarity.Red : GearRarity.Orange;
            RedItemKind chosen = equipPool[Random.Range(0, equipPool.Length)];
            float eAng = Random.Range(0f, Mathf.PI * 2f);
            Vector3 eOff = new Vector3(Mathf.Cos(eAng) * 2.4f, 0f, Mathf.Sin(eAng) * 2.4f);
            WorldLootDrop.SpawnRedEquipment(center, eOff, chosen, rarity == GearRarity.Red ? "LocalPlayer" : "", rarity);
        }

        // =========================================================================================
        // 3. CỔNG ĐÁ CỔ HẮC DIỆN THẠCH QUAY VỀ MAP 1 (ANCIENT OBSIDIAN RUNE GATE — ĐẢO ĐÔNG NAM)
        // =========================================================================================

        private void BuildAncientObsidianReturnPortal()
        {
            Vector3 basePos = WorldNpcHubManager.Map2PortalBasePos;
            basePos.y = SampleSolidGroundY(basePos, basePos.y);
            _returnPortalWorldPos = basePos;

            var root = new GameObject("AncientObsidianGate_ToMap1Sakura");
            root.hideFlags = HideFlags.DontSave;
            root.transform.SetParent(_worldGeneratedRoot, false);
            root.transform.position = basePos;
            root.transform.rotation = Quaternion.Euler(0f, 315f, 0f); // Hướng chính diện về phía cầu nối từ Đảo Trung Tâm
            _returnPortalRoot = root.transform;

            // 1. Tam Cấp Đài Đá Bazan & Hắc Diện Thạch Vát Cạnh
            CreateStaticMeshChild("DaisStep_Bottom", _returnPortalRoot, _sharedUnitCubeMesh, new Vector3(0f, 0.14f, 0f), Quaternion.identity, new Vector3(6.8f, 0.28f, 5.4f), _matBasaltDark, true);
            CreateStaticMeshChild("DaisStep_Mid", _returnPortalRoot, _sharedUnitCubeMesh, new Vector3(0f, 0.34f, 0f), Quaternion.identity, new Vector3(5.8f, 0.22f, 4.4f), _matObsidianFacet, true);
            CreateStaticMeshChild("DaisRuneCircle_Jade", _returnPortalRoot, _sharedHollowRingMesh, new Vector3(0f, 0.47f, 0f), Quaternion.identity, new Vector3(2.85f, 1f, 2.85f), _matPortalVortexJade, false);
            CreateStaticMeshChild("DaisRuneCircle_Sakura", _returnPortalRoot, _sharedHollowRingMesh, new Vector3(0f, 0.49f, 0f), Quaternion.identity, new Vector3(2.15f, 1f, 2.15f), _matPortalVortexSakura, false);

            // 2. Hai Cột Trụ Hắc Diện Thạch Khắc Cổ Ngữ Phát Sáng Xanh Ngọc & Hồng Anh Đào
            for (int side = -1; side <= 1; side += 2)
            {
                float px = side * 2.45f;
                string tag = side < 0 ? "L" : "R";

                CreateStaticMeshChild($"PillarPlinth_{tag}", _returnPortalRoot, _sharedUnitCubeMesh, new Vector3(px, 0.85f, 0f), Quaternion.identity, new Vector3(1.32f, 0.82f, 1.32f), _matBasaltDark, true);
                CreateStaticMeshChild($"PillarShaft_{tag}", _returnPortalRoot, _sharedUnitCubeMesh, new Vector3(px, 3.65f, 0f), Quaternion.identity, new Vector3(0.96f, 4.85f, 1.02f), _matObsidianFacet, true);
                CreateStaticMeshChild($"PillarCap_{tag}", _returnPortalRoot, _sharedUnitCubeMesh, new Vector3(px, 6.24f, 0f), Quaternion.identity, new Vector3(1.28f, 0.42f, 1.28f), _matBronzeTrim, true);
                CreateStaticMeshChild($"PillarSpire_{tag}", _returnPortalRoot, _sharedDiamondShardMesh, new Vector3(px, 7.15f, 0f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0.54f, 0.54f, 1.35f), _matObsidianFacet, true);

                // 5 Khắc Chữ Cổ Ngữ (xen kẽ Xanh Ngọc Lục Bảo & Hồng Anh Đào) khảm sâu mặt trước & mặt sau cột
                for (int r = 0; r < 5; r++)
                {
                    float ry = 1.65f + r * 0.92f;
                    Material runeMat = (r % 2 == 0) ? _matJadeRune : _matSakuraRune;
                    float rw = (r % 2 == 0) ? 0.34f : 0.22f;
                    CreateStaticMeshChild($"RuneFront_{tag}_{r}", _returnPortalRoot, _sharedUnitCubeMesh, new Vector3(px, ry, 0.53f), Quaternion.Euler(0f, 0f, r * 25f), new Vector3(rw, 0.14f, 0.04f), runeMat, false);
                    CreateStaticMeshChild($"RuneBack_{tag}_{r}", _returnPortalRoot, _sharedUnitCubeMesh, new Vector3(px, ry, -0.53f), Quaternion.Euler(0f, 0f, -r * 25f), new Vector3(rw, 0.14f, 0.04f), runeMat, false);
                }

                // Rãnh mạch ngọc dọc thân trụ
                CreateStaticMeshChild($"JadeChannel_{tag}", _returnPortalRoot, _sharedUnitCubeMesh, new Vector3(px - side * 0.49f, 3.65f, 0f), Quaternion.identity, new Vector3(0.05f, 4.4f, 0.18f), _matJadeRune, false);
            }

            // 3. Xà Ngang Cổ Thành 2 Tầng (Torii-Obsidian Arch Lintel) + Đá Khóa Vòm (Keystone)
            CreateStaticMeshChild("ArchLowerBeam", _returnPortalRoot, _sharedUnitCubeMesh, new Vector3(0f, 6.45f, 0f), Quaternion.identity, new Vector3(6.35f, 0.56f, 1.16f), _matObsidianFacet, true);
            CreateStaticMeshChild("ArchUpperLintel", _returnPortalRoot, _sharedUnitCubeMesh, new Vector3(0f, 7.12f, 0f), Quaternion.identity, new Vector3(7.45f, 0.48f, 1.34f), _matBasaltDark, true);
            CreateStaticMeshChild("ArchWing_L", _returnPortalRoot, _sharedDiamondShardMesh, new Vector3(-3.95f, 7.28f, 0f), Quaternion.Euler(-18f, -90f, 0f), new Vector3(0.45f, 0.32f, 1.15f), _matObsidianFacet, true);
            CreateStaticMeshChild("ArchWing_R", _returnPortalRoot, _sharedDiamondShardMesh, new Vector3(3.95f, 7.28f, 0f), Quaternion.Euler(-18f, 90f, 0f), new Vector3(0.45f, 0.32f, 1.15f), _matObsidianFacet, true);
            CreateStaticMeshChild("ArchBronzeTrim", _returnPortalRoot, _sharedUnitCubeMesh, new Vector3(0f, 6.78f, 0f), Quaternion.identity, new Vector3(5.85f, 0.12f, 1.24f), _matBronzeTrim, true);
            CreateStaticMeshChild("ArchJadeKeystone", _returnPortalRoot, _sharedDiamondShardMesh, new Vector3(0f, 6.82f, 0.64f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0.48f, 0.24f, 0.88f), _matJadeRune, false);
            CreateStaticMeshChild("ArchSakuraKeystoneB", _returnPortalRoot, _sharedDiamondShardMesh, new Vector3(0f, 6.82f, -0.64f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0.48f, 0.24f, 0.88f), _matSakuraRune, false);

            // 4. Lõi Xoáy Không Gian Đa Lớp (Xanh Ngọc & Hồng Anh Đào trong trẻo, không lóa trắng)
            var vortexHub = new GameObject("DimensionalRiftVortex").transform;
            vortexHub.gameObject.hideFlags = HideFlags.DontSave;
            vortexHub.SetParent(_returnPortalRoot, false);
            vortexHub.localPosition = new Vector3(0f, 3.45f, 0f);

            var discGo = CreateStaticMeshChild("HorizonDisc", vortexHub, _sharedDiscMesh, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(2.05f, 1f, 2.55f), _matPortalVortexJade, false);
            _portalVortexDisc = discGo.transform;

            var outerGo = CreateStaticMeshChild("OuterJadeRing", vortexHub, _sharedHollowRingMesh, new Vector3(0f, 0f, 0.04f), Quaternion.Euler(90f, 0f, 0f), new Vector3(2.12f, 1f, 2.62f), _matPortalVortexJade, false);
            _portalOuterRuneRing = outerGo.transform;

            var innerGo = CreateStaticMeshChild("InnerSakuraRing", vortexHub, _sharedHollowRingMesh, new Vector3(0f, 0f, -0.04f), Quaternion.Euler(90f, 0f, 0f), new Vector3(1.52f, 1f, 1.92f), _matPortalVortexSakura, false);
            _portalInnerRuneRing = innerGo.transform;

            // Cột sáng ngọc bích dịu xuất phát từ ĐỈNH VÒM CỔNG chiếu thẳng lên trời (không chắn giữa lòng cổng!)
            CreateStaticMeshChild("ReturnSkyBeacon", _returnPortalRoot, _sharedUnitCubeMesh, new Vector3(0f, 20.2f, 0f), Quaternion.identity, new Vector3(0.32f, 25.0f, 0.32f), _matPortalSkyBeacon, false);

            // 10 Hạt Linh Khí Anh Đào & Ngọc Bích xoay nhẹ trong lòng cổng (Unlit 2 mặt + Mesh 8 đỉnh pháp tuyến chuẩn -> 0% NaN/Bloom lóa)
            for (int i = 0; i < PortalMoteCount; i++)
            {
                Material mMat = (i % 2 == 0) ? _matPortalVortexSakura : _matPortalVortexJade;
                var moteGo = CreateStaticMeshChild($"SakuraJadeMote_{i}", vortexHub, _sharedAshQuadMesh, Vector3.zero, Quaternion.identity, Vector3.one * 0.13f, mMat, false);
                _portalMotes[i] = new PortalSpiritMote
                {
                    Tr = moteGo.transform,
                    BaseAngle = i * (Mathf.PI * 2f / PortalMoteCount),
                    Radius = 0.65f + (i % 4) * 0.34f,
                    Speed = (i % 2 == 0 ? 1.15f : -0.95f) * (0.85f + (i % 3) * 0.18f),
                    HeightSpan = 1.65f,
                    BaseScale = 0.11f + (i % 3) * 0.035f
                };
            }

            // 5. Bia Đá Cổ Ngữ Chỉ Đường đặt bên cạnh bậc thềm Cổng
            var steleRoot = new GameObject("AncientWayfinderStele").transform;
            steleRoot.gameObject.hideFlags = HideFlags.DontSave;
            steleRoot.SetParent(_returnPortalRoot, false);
            steleRoot.localPosition = new Vector3(3.85f, 0f, 1.65f);
            steleRoot.localRotation = Quaternion.Euler(0f, -24f, 0f);
            CreateStaticMeshChild("SteleBase", steleRoot, _sharedUnitCubeMesh, new Vector3(0f, 0.25f, 0f), Quaternion.identity, new Vector3(1.15f, 0.50f, 0.72f), _matBasaltDark, true);
            CreateStaticMeshChild("SteleSlab", steleRoot, _sharedUnitCubeMesh, new Vector3(0f, 1.45f, 0f), Quaternion.identity, new Vector3(0.86f, 2.05f, 0.28f), _matObsidianFacet, true);
            CreateStaticMeshChild("SteleJadeInlay", steleRoot, _sharedUnitCubeMesh, new Vector3(0f, 1.52f, 0.15f), Quaternion.identity, new Vector3(0.54f, 1.42f, 0.03f), _matJadeRune, false);

            // Đăng ký Marker Cổng Quay Về Map 1 lên MinimapCompassUI
            MinimapCompassUI.RegisterMarker(
                MarkerIdReturnPortal,
                _returnPortalRoot,
                MinimapMarkerType.Portal,
                GameSettingsManager.L("Cổng Về Đảo Anh Đào (Map 1)", "Return Gate — Sakura Island (Map 1)"));

            TryHideSimpleHubReturnPortalMesh();
        }

        private void TryHideSimpleHubReturnPortalMesh()
        {
            if (WorldNpcHubManager.Instance == null) return;
            Transform hubContainer = WorldNpcHubManager.Instance.transform.Find("__WorldNpcHub");
            if (hubContainer == null) return;

            Transform simplePortal = hubContainer.Find("Portal_ReturnToMap1");
            if (simplePortal == null) return;

            // Tắt hẳn cổng hộp mặc định & marker trùng lặp để nhường chỗ hoàn toàn cho Cổng Cổ Ngữ Hắc Diện Thạch
            MinimapCompassUI.UnregisterMarker("hub_portal_return_map1");
            if (simplePortal.gameObject.activeSelf)
                simplePortal.gameObject.SetActive(false);
            _defaultHubPortalHidden = true;
        }

        private void UpdateAncientReturnPortal(float dt)
        {
            if (_returnPortalRoot == null) return;

            float t = Time.time;
            if (_portalOuterRuneRing != null)
                _portalOuterRuneRing.Rotate(0f, 28f * dt, 0f, Space.Self);
            if (_portalInnerRuneRing != null)
                _portalInnerRuneRing.Rotate(0f, -42f * dt, 0f, Space.Self);
            if (_portalVortexDisc != null)
            {
                float breath = 1f + Mathf.Sin(t * 2.2f) * 0.04f;
                _portalVortexDisc.localScale = new Vector3(2.05f * breath, 1f, 2.55f * breath);
            }

            for (int i = 0; i < PortalMoteCount; i++)
            {
                PortalSpiritMote m = _portalMotes[i];
                if (m.Tr == null) continue;
                float ang = m.BaseAngle + t * m.Speed;
                float x = Mathf.Cos(ang) * m.Radius;
                float y = Mathf.Sin(ang * 1.3f + i) * m.HeightSpan;
                float z = Mathf.Sin(ang * 2f) * 0.24f;
                m.Tr.localPosition = new Vector3(x, y, z);
                m.Tr.Rotate(65f * dt, 90f * dt, 45f * dt, Space.Self);
            }

            // Bước qua giữa 2 trụ cổng (khoảng cách ngang XZ <= 2.95m) hoặc bấm [F] (<= 8.8m) để dịch chuyển mượt về Map 1
            if (_player != null
                && !ScenePortalTransition.IsTransitioning
                && !GameFlowAndMenuUI.IsMainMenuOpen
                && !GameFlowAndMenuUI.IsPlayerDownedOverlayActive
                && !MultiClassPlayerController.IsAnyFullscreenOverlayOpen)
            {
                Vector3 pPos = _player.transform.position;
                float flatDist = Vector2.Distance(
                    new Vector2(pPos.x, pPos.z),
                    new Vector2(_returnPortalWorldPos.x, _returnPortalWorldPos.z));
                float dy = Mathf.Abs(pPos.y - _returnPortalWorldPos.y);

                if (flatDist <= 2.95f && dy <= 3.8f && Time.timeSinceLevelLoad > 2.5f)
                {
                    TriggerReturnToMap1Sakura();
                }
                else if (flatDist <= 8.8f && dy <= 5.5f)
                {
                    Keyboard kb = Keyboard.current;
                    if (kb != null && kb.fKey.wasPressedThisFrame)
                    {
                        TriggerReturnToMap1Sakura();
                    }
                }
            }
        }

        private static void TriggerReturnToMap1Sakura()
        {
            if (ScenePortalTransition.IsTransitioning) return;
            ScenePortalTransition.TravelToScene(
                ScenePortalTransition.SceneMap1Sakura,
                GameSettingsManager.L("🌸 ĐẢO ANH ĐÀO — MAP 1", "🌸 SAKURA SKY ISLAND — MAP 1"),
                GameSettingsManager.L(
                    "Cổ ngữ Hắc Diện khai mở — Đang đưa bạn trở về Đảo Anh Đào...",
                    "Ancient Obsidian Runes awakened — Returning to Sakura Sky Island..."));
        }

        // =========================================================================================
        // 4. TÀN TRO NÚI LỬA & BỤI THAN HỒNG LƠ LỬNG (100% ZERO-GC CAMERA VOLUME WRAP)
        // =========================================================================================

        private void BuildAmbientVolcanicAshSystem()
        {
            var ashRootGo = new GameObject("__VolcanicAshField_ZeroGC");
            ashRootGo.hideFlags = HideFlags.DontSave;
            ashRootGo.transform.SetParent(_worldGeneratedRoot, false);
            _ashContainer = ashRootGo.transform;

            System.Random rng = new System.Random(20260202);
            for (int i = 0; i < TotalAmbientParticles; i++)
            {
                bool isEmber = i >= AshFlakeCount;
                var flakeGo = new GameObject(isEmber ? $"VolcanicCinder_{i}" : $"VolcanicAsh_{i}");
                flakeGo.hideFlags = HideFlags.DontSave;
                flakeGo.transform.SetParent(_ashContainer, false);

                MeshFilter mf = flakeGo.AddComponent<MeshFilter>();
                mf.sharedMesh = _sharedAshQuadMesh;

                MeshRenderer mr = flakeGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = isEmber ? _matEmberSpeck : _matAshFlake;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;

                float baseScale = isEmber
                    ? Mathf.Lerp(0.055f, 0.110f, (float)rng.NextDouble())
                    : Mathf.Lerp(0.095f, 0.220f, (float)rng.NextDouble());

                flakeGo.transform.localScale = new Vector3(baseScale, baseScale * (isEmber ? 1.35f : 0.78f), baseScale);

                _ashParticles[i] = new AmbientAshParticle
                {
                    Tr = flakeGo.transform,
                    SeedOffset = new Vector3(
                        ((float)rng.NextDouble() - 0.5f) * 48f,
                        ((float)rng.NextDouble() - 0.5f) * 22f,
                        ((float)rng.NextDouble() - 0.5f) * 48f),
                    DriftVel = isEmber
                        ? new Vector3(0.65f + (float)rng.NextDouble() * 0.7f, 0.85f + (float)rng.NextDouble() * 0.9f, -0.35f + (float)rng.NextDouble() * 0.7f)
                        : new Vector3(0.85f + (float)rng.NextDouble() * 0.8f, -0.38f - (float)rng.NextDouble() * 0.35f, 0.25f + (float)rng.NextDouble() * 0.6f),
                    SpinSpeed = new Vector3(
                        40f + (float)rng.NextDouble() * 85f,
                        55f + (float)rng.NextDouble() * 95f,
                        30f + (float)rng.NextDouble() * 65f),
                    BaseScale = baseScale,
                    Phase = (float)rng.NextDouble() * Mathf.PI * 2f,
                    IsEmber = isEmber
                };
            }
        }

        private void UpdateAmbientVolcanicAsh(float dt)
        {
            if (_ashContainer == null) return;
            bool showAsh = GameSettingsManager.GraphicsLevel != GraphicsPreset.Low;
            if (_ashContainer.gameObject.activeSelf != showAsh)
                _ashContainer.gameObject.SetActive(showAsh);
            if (!showAsh) return;

            Vector3 anchor = _mainCam != null
                ? _mainCam.transform.position + _mainCam.transform.forward * 10f
                : (_player != null ? _player.transform.position + Vector3.up * 3f : Vector3.zero);

            float t = Time.time;
            const float spanXZ = 48f;
            const float halfXZ = 24f;
            const float spanY = 22f;
            const float halfY = 11f;

            for (int i = 0; i < TotalAmbientParticles; i++)
            {
                AmbientAshParticle p = _ashParticles[i];
                if (p.Tr == null) continue;

                float wx = p.SeedOffset.x + t * p.DriftVel.x + Mathf.Sin(t * 0.75f + p.Phase) * 1.65f;
                float wy = p.SeedOffset.y + t * p.DriftVel.y + Mathf.Cos(t * 0.92f + p.Phase) * 0.85f;
                float wz = p.SeedOffset.z + t * p.DriftVel.z + Mathf.Cos(t * 0.64f + p.Phase * 1.3f) * 1.65f;

                // Cuộn tuần hoàn quanh hộp không gian Camera -> chỉ cần 56 hạt mà phủ kín toàn bộ Map 2 với 0 GC!
                float rx = RepeatCentered(wx - anchor.x, spanXZ, halfXZ);
                float ry = RepeatCentered(wy - anchor.y, spanY, halfY);
                float rz = RepeatCentered(wz - anchor.z, spanXZ, halfXZ);

                p.Tr.position = new Vector3(anchor.x + rx, anchor.y + ry, anchor.z + rz);
                p.Tr.Rotate(p.SpinSpeed.x * dt, p.SpinSpeed.y * dt, p.SpinSpeed.z * dt, Space.Self);
            }
        }

        private static float RepeatCentered(float val, float length, float halfLen)
        {
            float m = val % length;
            if (m < 0f) m += length;
            return m - halfLen;
        }

        private void UpdateSubtleVolcanicAtmosphere(float dt)
        {
            // Hơi thở nhiệt ấm sáng từ biển dung nham phía dưới (giữ Map 2 luôn sáng rõ chi tiết đá & nhân vật, 0 tối mù!)
            float breath = 0.96f + 0.04f * Mathf.Sin(Time.time * 1.35f);
            Color baseGnd = new Color(0.54f * breath, 0.32f * breath, 0.24f * breath, 1f);
            RenderSettings.ambientGroundColor = Color.Lerp(RenderSettings.ambientGroundColor, baseGnd, Mathf.Clamp01(dt * 2.5f));
        }

        // =========================================================================================
        // 5. HỆ THỐNG BẢNG CHỈ DẪN SONG NGỮ & HEADER BOSS CỔ ĐẾ (100% ZERO-GC OnGUI)
        // =========================================================================================

        private void OnGUI()
        {
            if (!Application.isPlaying || !_initializedWorld) return;
            if (MultiClassPlayerController.IsAnyFullscreenOverlayOpen) return;

            EnsureUiAssets();
            float sw = Screen.width;
            float sh = Screen.height;
            float hudScale = Mathf.Clamp(sh / 1080f, 0.72f, 1.35f);
            float uiScale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.72f, 1.32f);
            EnsureUiStyles(hudScale, uiScale);
            RefreshLocalizedStaticLabelsIfNeeded();

            // 1. Khi đang giao chiến với Viêm Ma Cổ Đế (đã bị người chơi đánh trúng) -> đồng bộ danh hiệu [CỔ ĐẾ / OVERLORD] lên thanh BossHudOverlay
            if (_overlordTrackedOnHud && _overlordBoss != null && !_overlordBoss.IsDead && _overlordBoss.ShouldShowHealthBar && BossHudOverlay.IsBossBarVisible && Event.current.type == EventType.Repaint)
            {
                DrawOverlordBossHudNameplate(sw, hudScale);
            }

            // 2. Banner chào mừng khí chất sử thi khi lần đầu bước chân vào Đấu Trường Bộ Xương Rồng Tây Bắc
            if (_arenaIntroBannerTimer > 0.01f && Event.current.type == EventType.Repaint)
            {
                DrawArenaEncounterBanner(sw, uiScale);
            }

            // 3. Bảng chỉ dẫn song ngữ & Nút dịch chuyển tại Cổng Đá Cổ Hắc Diện Thạch (Quảng Trường Trung Tâm)
            bool hideWorldUi = WorldNpcHubManager.IsAnyNpcPanelOpen
                || (_player != null && (_player.IsWardrobeOpen || _player.IsSkillPanelOpen))
                || (_playerStats != null && _playerStats.IsAnyPopupOpen);

            if (!hideWorldUi && _player != null && _returnPortalRoot != null)
            {
                DrawReturnPortalSignboardAndPrompt(sw, sh, uiScale);
            }
            else
            {
                _returnPortalBtnVisible = false;
            }
        }

        private void DrawOverlordBossHudNameplate(float sw, float scale)
        {
            int prevDepth = GUI.depth;
            Color prevCol = GUI.color;
            GUI.depth = -5;

            float panelW = Mathf.Min(sw - 36f * scale, 640f * scale);
            float panelX = (sw - panelW) * 0.5f;
            float padX = 14f * scale;
            float headerY = 18f * scale + 7f * scale;
            float headerH = 24f * scale;
            float tagW = 68f * scale;

            Rect tagRect = new Rect(panelX + padX, headerY + 2f * scale, tagW, headerH - 4f * scale);
            Rect nameRect = new Rect(tagRect.xMax + 8f * scale, headerY + 1f * scale, panelW - padX * 2f - tagW - 110f * scale, headerH - 2f * scale);

            // Che sạch chữ mặc định bằng nền đá Hắc Diện khớp tuyệt đối với BossHudOverlay rồi vẽ danh hiệu Viêm Ma Cổ Đế
            GUI.color = Color.white;
            GUI.DrawTexture(nameRect, _uiOverlordHeaderCoverTex);
            GUI.DrawTexture(tagRect, _uiOverlordTagBgTex);
            DrawGuiBorder(tagRect, 1f, new Color(0.88f, 0.62f, 0.24f, 0.92f));

            DrawShadowLabel(tagRect, _overlordTagContent, _overlordTagStyle, new Color(1.0f, 0.84f, 0.44f, 1f), scale);
            DrawShadowLabel(nameRect, _overlordNameContent, _overlordNameStyle, new Color(0.98f, 0.93f, 0.84f, 1f), scale);

            GUI.color = prevCol;
            GUI.depth = prevDepth;
        }

        private void DrawArenaEncounterBanner(float sw, float uiScale)
        {
            float alpha = Mathf.Clamp01(_arenaIntroBannerTimer < 0.7f ? _arenaIntroBannerTimer / 0.7f : Mathf.Min(1f, (4.6f - _arenaIntroBannerTimer) * 2.5f));
            if (alpha <= 0.01f) return;

            float w = Mathf.Min(sw - 48f, 520f * uiScale);
            float h = 42f * uiScale;
            Rect r = new Rect((sw - w) * 0.5f, 148f * uiScale, w, h);

            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha * 0.94f);
            GUI.DrawTexture(r, _uiPlaqueBgTex);
            DrawGuiBorder(r, 1.5f, new Color(0.86f, 0.48f, 0.18f, alpha * 0.92f));
            DrawShadowLabel(r, _arenaBannerContent, _arenaBannerStyle, new Color(1.0f, 0.86f, 0.56f, alpha), uiScale);
            GUI.color = prev;
        }

        private void DrawReturnPortalSignboardAndPrompt(float sw, float sh, float uiScale)
        {
            Vector3 pPos = _player.transform.position;
            float dist = Vector3.Distance(pPos, _returnPortalWorldPos);
            float flatDist = Vector2.Distance(
                new Vector2(pPos.x, pPos.z),
                new Vector2(_returnPortalWorldPos.x, _returnPortalWorldPos.z));

            if (dist > 58f)
            {
                _returnPortalBtnVisible = false;
                return;
            }

            int distInt = Mathf.RoundToInt(flatDist);
            if (distInt != _cachedPortalDistInt)
            {
                _cachedPortalDistInt = distInt;
                _plaqueSubContent.text = GameSettingsManager.L(
                    $"Quảng Trường Cổ Thành -> Đảo Anh Đào • Cách {distInt}m",
                    $"Central Citadel Plaza -> Sakura Island • {distInt}m");
            }

            // 1. Bảng chỉ dẫn song ngữ gắn trên vòm Cổng Đá Cổ Hắc Diện Thạch trong không gian 3D
            if (_mainCam != null)
            {
                Vector3 worldAnchor = _returnPortalWorldPos + new Vector3(0f, 8.15f, 0f);
                Vector3 sp = _mainCam.WorldToScreenPoint(worldAnchor);
                if (sp.z > 0.5f)
                {
                    float gx = sp.x;
                    float gy = sh - sp.y;
                    if (gx > -100f && gx < sw + 100f && gy > 16f && gy < sh - 20f)
                    {
                        float pw = 336f * uiScale;
                        float ph = 48f * uiScale;
                        Rect plaqueRect = new Rect(gx - pw * 0.5f, gy - ph, pw, ph);

                        Color prev = GUI.color;
                        GUI.color = new Color(0f, 0f, 0f, 0.55f);
                        GUI.DrawTexture(new Rect(plaqueRect.x + 2f, plaqueRect.y + 3f, plaqueRect.width, plaqueRect.height), _uiSolidTex);

                        GUI.color = new Color(1f, 1f, 1f, 0.95f);
                        GUI.DrawTexture(plaqueRect, _uiPlaqueBgTex);
                        DrawGuiBorder(plaqueRect, 1.5f, new Color(0.26f, 0.86f, 0.72f, 0.88f));

                        // Điểm nhấn 2 vạch cổ ngữ Xanh Ngọc & Hồng Anh Đào ở hai đầu bảng
                        GUI.color = new Color(0.24f, 0.92f, 0.76f, 0.90f);
                        GUI.DrawTexture(new Rect(plaqueRect.x + 4f * uiScale, plaqueRect.y + 6f * uiScale, 3f * uiScale, plaqueRect.height - 12f * uiScale), _uiSolidTex);
                        GUI.color = new Color(0.96f, 0.52f, 0.74f, 0.90f);
                        GUI.DrawTexture(new Rect(plaqueRect.xMax - 7f * uiScale, plaqueRect.y + 6f * uiScale, 3f * uiScale, plaqueRect.height - 12f * uiScale), _uiSolidTex);

                        DrawShadowLabel(
                            new Rect(plaqueRect.x + 10f * uiScale, plaqueRect.y + 4f * uiScale, plaqueRect.width - 20f * uiScale, 22f * uiScale),
                            _plaqueTitleContent, _plaqueTitleStyle, new Color(0.72f, 0.98f, 0.90f, 1f), uiScale);
                        DrawShadowLabel(
                            new Rect(plaqueRect.x + 10f * uiScale, plaqueRect.y + 24f * uiScale, plaqueRect.width - 20f * uiScale, 20f * uiScale),
                            _plaqueSubContent, _plaqueSubStyle, new Color(0.96f, 0.80f, 0.88f, 0.96f), uiScale);
                        GUI.color = prev;
                    }
                }
            }

            // 2. Khi đứng gần Cổng (<= 8.8m): hiện nút bấm / chạm trực quan để quay về Map 1 (SampleScene)
            if (flatDist <= 8.8f && Mathf.Abs(pPos.y - _returnPortalWorldPos.y) <= 5.5f)
            {
                float bw = 356f * uiScale;
                float bh = 48f * uiScale;
                float by = sh - 124f * uiScale;
                Rect btnRect = new Rect((sw - bw) * 0.5f, by, bw, bh);
                _returnPortalBtnRect = btnRect;
                _returnPortalBtnVisible = true;

                int prevDepth = GUI.depth;
                GUI.depth = -12;
                Color prev = GUI.color;

                GUI.color = new Color(0f, 0f, 0f, 0.62f);
                GUI.DrawTexture(new Rect(btnRect.x + 2f, btnRect.y + 3f, btnRect.width, btnRect.height), _uiSolidTex);

                GUI.color = Color.white;
                GUI.DrawTexture(btnRect, _uiPortalBtnTex);
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.2f);
                Color rimCol = Color.Lerp(new Color(0.24f, 0.86f, 0.72f, 0.95f), new Color(0.96f, 0.58f, 0.78f, 0.95f), pulse);
                DrawGuiBorder(btnRect, 1.5f, rimCol);

                DrawShadowLabel(btnRect, _portalPromptContent, _portalBtnStyle, new Color(0.96f, 0.98f, 0.96f, 1f), uiScale);

                if (GUI.Button(btnRect, GUIContent.none, GUIStyle.none))
                {
                    TriggerReturnToMap1Sakura();
                }

                GUI.color = prev;
                GUI.depth = prevDepth;
            }
            else
            {
                _returnPortalBtnVisible = false;
            }
        }

        private void RefreshLocalizedStaticLabelsIfNeeded()
        {
            GameLanguage curLang = GameSettingsManager.Language;
            if (curLang == _cachedLang) return;
            _cachedLang = curLang;
            _cachedPortalDistInt = -1;

            _overlordTagContent.text = GameSettingsManager.L("CỔ ĐẾ", "OVERLORD");
            _overlordNameContent.text = GameSettingsManager.L(
                "Viêm Ma Cổ Đế · Bá Chủ Vực Thẳm",
                "Obsidian Magma Overlord");
            _arenaBannerContent.text = GameSettingsManager.L(
                "⚔ ĐẤU TRƯỜNG BỘ XƯƠNG RỒNG — VIÊM MA CỔ ĐẾ TRẤN GIỮ ⚔",
                "⚔ DRAGON SKELETON ARENA — LAIR OF THE OBSIDIAN OVERLORD ⚔");
            _plaqueTitleContent.text = GameSettingsManager.L(
                "CỔNG CỔ NGỮ — QUAY VỀ ĐẢO ANH ĐÀO (MAP 1)",
                "ANCIENT RUNE GATE — TO SAKURA ISLAND (MAP 1)");
            _portalPromptContent.text = GameSettingsManager.L(
                "[F] KHAI MỞ CỔNG VỀ ĐẢO ANH ĐÀO (MAP 1)",
                "[F] TRAVEL TO SAKURA SKY ISLAND (MAP 1)");
        }

        // =========================================================================================
        // 6. BỘ DỰNG MESH, MATERIAL PBR CHỐNG NHỰA & OBJECT POOLING (ZERO-GC)
        // =========================================================================================

        private void EnsureSharedMeshesAndMaterials()
        {
            if (_sharedUnitCubeMesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _sharedUnitCubeMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }
            if (_sharedUnitSphereMesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _sharedUnitSphereMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }
            if (_sharedHollowRingMesh == null)
                _sharedHollowRingMesh = BuildHollowRingMesh(36, 0.80f, 1.00f);
            if (_sharedDiscMesh == null)
                _sharedDiscMesh = BuildFlatDiscMesh(32);
            if (_sharedSpikeConeMesh == null)
                _sharedSpikeConeMesh = BuildConeSpikeMesh(6);
            if (_sharedDiamondShardMesh == null)
                _sharedDiamondShardMesh = BuildFacetedDiamondShardMesh();
            if (_sharedAshQuadMesh == null)
                _sharedAshQuadMesh = BuildAshDiamondFlakeMesh();

            // Vật liệu PBR chuẩn địa chất núi lửa (tuyệt đối không bóng nhựa, không cam neon!)
            if (_matBasaltDark == null)
            {
                _matBasaltDark = ProceduralPbrTextures.CreateVolcanicLitMaterial(
                    "Mat_VolcanicBasaltDark",
                    new Color(0.15f, 0.14f, 0.16f),
                    PbrSurfaceKind.VolcanicBasalt,
                    0.06f, 0.09f);
            }
            if (_matBasaltRust == null)
            {
                _matBasaltRust = ProceduralPbrTextures.CreateVolcanicLitMaterial(
                    "Mat_VolcanicBasaltRust",
                    new Color(0.36f, 0.17f, 0.13f),
                    PbrSurfaceKind.VolcanicBasalt,
                    0.08f, 0.10f);
            }
            if (_matObsidianFacet == null)
            {
                _matObsidianFacet = ProceduralPbrTextures.CreateVolcanicLitMaterial(
                    "Mat_FacetedObsidian",
                    new Color(0.09f, 0.09f, 0.13f),
                    PbrSurfaceKind.FacetedObsidian,
                    0.20f, 0.44f);
            }
            if (_matMagmaCrust == null)
            {
                _matMagmaCrust = ProceduralPbrTextures.CreateVolcanicLitMaterial(
                    "Mat_MagmaCrackedCrust",
                    new Color(0.18f, 0.14f, 0.15f),
                    PbrSurfaceKind.MagmaCrackedCrust,
                    0.08f, 0.11f,
                    new Color(1.55f, 0.58f, 0.12f));
            }
            if (_matDarkForgedIron == null)
            {
                _matDarkForgedIron = ProceduralPbrTextures.CreateVolcanicLitMaterial(
                    "Mat_VolcanicForgedIron",
                    new Color(0.18f, 0.19f, 0.23f),
                    PbrSurfaceKind.ForgedMetal,
                    0.82f, 0.52f);
            }
            if (_matBronzeTrim == null)
            {
                _matBronzeTrim = ProceduralPbrTextures.CreateVolcanicLitMaterial(
                    "Mat_WeatheredBronze",
                    new Color(0.68f, 0.48f, 0.24f),
                    PbrSurfaceKind.ForgedMetal,
                    0.78f, 0.50f,
                    new Color(0.14f, 0.08f, 0.02f));
            }
            if (_matMoltenCore == null)
            {
                _matMoltenCore = CreateControlledEmissiveLitMat(
                    "Mat_ControlledMoltenCore",
                    new Color(0.92f, 0.38f, 0.08f),
                    new Color(1.75f, 0.62f, 0.10f),
                    0.18f);
            }
            if (_matHeatRing == null)
            {
                _matHeatRing = CreateTransparentUnlitMat("Mat_VolcanicHeatRing", new Color(0.88f, 0.34f, 0.08f, 0.58f), false);
            }
            if (_matJadeRune == null)
            {
                _matJadeRune = CreateControlledEmissiveLitMat(
                    "Mat_AncientJadeRune",
                    new Color(0.16f, 0.76f, 0.62f),
                    new Color(0.10f, 0.56f, 0.44f),
                    0.35f);
            }
            if (_matSakuraRune == null)
            {
                _matSakuraRune = CreateControlledEmissiveLitMat(
                    "Mat_AncientSakuraRune",
                    new Color(0.88f, 0.44f, 0.64f),
                    new Color(0.62f, 0.24f, 0.40f),
                    0.32f);
            }
            if (_matPortalVortexJade == null)
                _matPortalVortexJade = CreateTransparentUnlitMat("Mat_PortalVortexJade", new Color(0.14f, 0.64f, 0.58f, 0.44f), false);
            if (_matPortalVortexSakura == null)
                _matPortalVortexSakura = CreateTransparentUnlitMat("Mat_PortalVortexSakura", new Color(0.88f, 0.46f, 0.68f, 0.52f), false);
            if (_matPortalSkyBeacon == null)
                _matPortalSkyBeacon = CreateTransparentUnlitMat("Mat_PortalSkyBeacon", new Color(0.22f, 0.84f, 0.72f, 0.22f), false);

            if (_matAshFlake == null)
                _matAshFlake = CreateTransparentUnlitMat("Mat_VolcanicAshFlake", new Color(0.22f, 0.19f, 0.20f, 0.62f), false);
            if (_matEmberSpeck == null)
                _matEmberSpeck = CreateTransparentUnlitMat("Mat_VolcanicCinderSpeck", new Color(0.92f, 0.42f, 0.12f, 0.72f), true);

            if (_matVfxAlpha == null)
                _matVfxAlpha = CreateTransparentUnlitMat("Mat_VolcanicVfxAlpha", Color.white, false);
            if (_matVfxAdditive == null)
                _matVfxAdditive = CreateTransparentUnlitMat("Mat_VolcanicVfxAdditive", Color.white, true);
        }

        private static Material CreateControlledEmissiveLitMat(string name, Color baseCol, Color hdrEmission, float smoothness)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = new Material(sh)
            {
                name = name,
                hideFlags = HideFlags.DontSave,
                enableInstancing = true
            };
            m.color = baseCol;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseCol);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.10f);
            if (m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", hdrEmission);
            }
            return m;
        }

        private static Material CreateTransparentUnlitMat(string name, Color col, bool additive)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var m = new Material(sh)
            {
                name = name,
                hideFlags = HideFlags.DontSave,
                enableInstancing = true
            };
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            if (m.HasProperty("_Cull")) m.SetInt("_Cull", (int)CullMode.Off);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent + (additive ? 35 : 10);
            m.color = col;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            return m;
        }

        private static GameObject CreateStaticMeshChild(
            string name,
            Transform parent,
            Mesh mesh,
            Vector3 localPos,
            Quaternion localRot,
            Vector3 localScale,
            Material mat,
            bool castShadow)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = castShadow;
            return go;
        }

        private static void ClearTransformChildren(Transform tr)
        {
            if (tr == null) return;
            for (int i = tr.childCount - 1; i >= 0; i--)
                Destroy(tr.GetChild(i).gameObject);
        }

        // --- Zero-GC VFX Pool Helpers ---

        private GameObject AcquirePooledMesh(Stack<GameObject> pool, Mesh mesh, Material mat, string fallbackName)
        {
            GameObject go = null;
            while (pool.Count > 0 && go == null)
                go = pool.Pop();

            if (go == null)
            {
                go = new GameObject(fallbackName);
                go.hideFlags = HideFlags.DontSave;
                go.transform.SetParent(_vfxPoolRoot, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.sharedMaterial = mat;
            }
            else
            {
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.GetComponent<MeshRenderer>();
                mr.SetPropertyBlock(null);
                mr.sharedMaterial = mat;
                go.SetActive(true);
            }
            return go;
        }

        private void ReleasePooledMesh(Stack<GameObject> pool, GameObject go)
        {
            if (go == null) return;
            go.SetActive(false);
            go.transform.SetParent(_vfxPoolRoot, false);
            pool.Push(go);
        }

        private void ApplyRendererMpbColor(MeshRenderer mr, Color col)
        {
            if (mr == null) return;
            _vfxMpb.SetColor(BaseColorPropId, col);
            _vfxMpb.SetColor(ColorPropId, col);
            mr.SetPropertyBlock(_vfxMpb);
        }

        private IEnumerator PlayPooledTelegraphRoutine(Vector3 center, float radius, float duration, Color baseCol)
        {
            GameObject outer = AcquirePooledMesh(_ringPool, _sharedHollowRingMesh, _matVfxAlpha, "VolcanicTeleOuter");
            GameObject fill = AcquirePooledMesh(_discPool, _sharedDiscMesh, _matVfxAlpha, "VolcanicTeleFill");
            GameObject prog = AcquirePooledMesh(_ringPool, _sharedHollowRingMesh, _matVfxAlpha, "VolcanicTeleProg");

            MeshRenderer outerMr = outer.GetComponent<MeshRenderer>();
            MeshRenderer fillMr = fill.GetComponent<MeshRenderer>();
            MeshRenderer progMr = prog.GetComponent<MeshRenderer>();

            Vector3 basePos = center + Vector3.up * 0.13f;
            outer.transform.position = basePos;
            outer.transform.rotation = Quaternion.identity;
            outer.transform.localScale = new Vector3(radius, 1f, radius);

            fill.transform.position = basePos + Vector3.up * 0.015f;
            fill.transform.rotation = Quaternion.identity;

            prog.transform.position = basePos + Vector3.up * 0.03f;
            prog.transform.rotation = Quaternion.identity;

            ApplyRendererMpbColor(outerMr, new Color(baseCol.r, baseCol.g, baseCol.b, 0.78f));
            ApplyRendererMpbColor(fillMr, new Color(baseCol.r, baseCol.g, baseCol.b, 0.18f));
            ApplyRendererMpbColor(progMr, new Color(1.0f, 0.72f, 0.28f, 0.75f));

            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / Mathf.Max(0.05f, duration));
                float curR = Mathf.Lerp(radius * 0.08f, radius, u);
                outer.transform.Rotate(0f, 70f * Time.deltaTime, 0f, Space.Self);
                fill.transform.localScale = new Vector3(curR, 1f, curR);
                prog.transform.localScale = new Vector3(curR, 1f, curR);
                prog.transform.Rotate(0f, -135f * Time.deltaTime, 0f, Space.Self);
                yield return null;
            }

            ReleasePooledMesh(_ringPool, outer);
            ReleasePooledMesh(_discPool, fill);
            ReleasePooledMesh(_ringPool, prog);
        }

        private IEnumerator PlayPooledImpactShockwaveRoutine(Vector3 center, float startR, float endR, float duration)
        {
            GameObject r1 = AcquirePooledMesh(_ringPool, _sharedHollowRingMesh, _matVfxAdditive, "ImpactShockOuter");
            GameObject r2 = AcquirePooledMesh(_ringPool, _sharedHollowRingMesh, _matVfxAlpha, "ImpactShockSlag");
            GameObject flash = AcquirePooledMesh(_discPool, _sharedUnitSphereMesh, _matVfxAdditive, "ImpactCoreFlash");

            MeshRenderer mr1 = r1.GetComponent<MeshRenderer>();
            MeshRenderer mr2 = r2.GetComponent<MeshRenderer>();
            MeshRenderer flashMr = flash.GetComponent<MeshRenderer>();

            r1.transform.position = center + Vector3.up * 0.22f;
            r2.transform.position = center + Vector3.up * 0.14f;
            flash.transform.position = center + Vector3.up * 0.55f;

            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / Mathf.Max(0.05f, duration));
                float ease = 1f - (1f - u) * (1f - u);
                float a = 1f - u;

                float s1 = Mathf.Lerp(startR, endR, ease);
                float s2 = Mathf.Lerp(startR * 0.68f, endR * 0.88f, ease);
                r1.transform.localScale = new Vector3(s1, 1f, s1);
                r2.transform.localScale = new Vector3(s2, 1f, s2);
                flash.transform.localScale = Vector3.one * Mathf.Lerp(2.1f, 0.25f, u);

                ApplyRendererMpbColor(mr1, new Color(0.98f, 0.44f, 0.09f, 0.78f * a));
                ApplyRendererMpbColor(mr2, new Color(0.24f, 0.10f, 0.08f, 0.75f * a));
                ApplyRendererMpbColor(flashMr, new Color(1.0f, 0.68f, 0.22f, 0.72f * a * a));
                yield return null;
            }

            ReleasePooledMesh(_ringPool, r1);
            ReleasePooledMesh(_ringPool, r2);
            ReleasePooledMesh(_discPool, flash);
        }

        private void SpawnGravityShardBurst(Vector3 origin, int count, float minSpeed, float maxSpeed, float baseScale)
        {
            int spawned = 0;
            for (int i = 0; i < MaxActiveGravityShards && spawned < count; i++)
            {
                if (_gravityShards[i].Active) continue;

                bool glowingSpark = (spawned % 2) == 0;
                GameObject go = AcquirePooledMesh(
                    _shardPool,
                    _sharedDiamondShardMesh,
                    glowingSpark ? _matVfxAdditive : _matObsidianFacet,
                    "VolcanicGravityShard");

                float ang = Random.Range(0f, Mathf.PI * 2f);
                float hSpd = Random.Range(minSpeed, maxSpeed);
                float vSpd = Random.Range(minSpeed * 0.95f, maxSpeed * 1.15f);

                go.transform.position = origin;
                go.transform.rotation = Random.rotation;
                float sc = baseScale * Random.Range(0.75f, 1.30f);
                go.transform.localScale = Vector3.one * sc;

                _gravityShards[i] = new ActiveGravityShard
                {
                    Active = true,
                    Go = go,
                    Tr = go.transform,
                    Mr = go.GetComponent<MeshRenderer>(),
                    Velocity = new Vector3(Mathf.Cos(ang) * hSpd, vSpd, Mathf.Sin(ang) * hSpd),
                    Spin = new Vector3(Random.Range(-420f, 420f), Random.Range(-420f, 420f), Random.Range(-420f, 420f)),
                    FloorY = origin.y - 0.25f,
                    Elapsed = 0f,
                    Duration = Random.Range(0.55f, 0.92f),
                    StartScale = sc,
                    StartCol = glowingSpark ? new Color(1.0f, 0.62f, 0.16f, 0.92f) : new Color(0.16f, 0.14f, 0.18f, 1f),
                    EndCol = glowingSpark ? new Color(0.72f, 0.16f, 0.04f, 0f) : new Color(0.10f, 0.09f, 0.12f, 1f)
                };

                spawned++;
            }
        }

        private void UpdateGravityShards(float dt)
        {
            for (int i = 0; i < MaxActiveGravityShards; i++)
            {
                if (!_gravityShards[i].Active) continue;

                ActiveGravityShard s = _gravityShards[i];
                s.Elapsed += dt;
                if (s.Elapsed >= s.Duration || s.Tr == null)
                {
                    if (s.Go != null) ReleasePooledMesh(_shardPool, s.Go);
                    s.Active = false;
                    _gravityShards[i] = s;
                    continue;
                }

                float u = s.Elapsed / s.Duration;
                s.Velocity.y -= 26.5f * dt;
                Vector3 next = s.Tr.position + s.Velocity * dt;
                if (next.y <= s.FloorY && s.Velocity.y < 0f)
                {
                    next.y = s.FloorY;
                    s.Velocity.y = -s.Velocity.y * 0.34f;
                    s.Velocity.x *= 0.65f;
                    s.Velocity.z *= 0.65f;
                }

                s.Tr.position = next;
                s.Tr.Rotate(s.Spin * dt, Space.Self);
                s.Tr.localScale = Vector3.one * (s.StartScale * (1f - u * 0.72f));

                if (s.EndCol.a < 0.5f && s.Mr != null)
                    ApplyRendererMpbColor(s.Mr, Color.Lerp(s.StartCol, s.EndCol, u));

                _gravityShards[i] = s;
            }
        }

        // --- Procedural Mesh Builders (Safe Tangents & Normals) ---

        private static Mesh BuildHollowRingMesh(int segs, float innerR, float outerR)
        {
            var mesh = new Mesh { name = "VolcanicHollowRing", hideFlags = HideFlags.DontSave };
            int topCount = segs * 2;
            var verts = new Vector3[topCount * 2];
            var norms = new Vector3[topCount * 2];
            var uvs = new Vector2[topCount * 2];
            var tris = new int[segs * 12];

            for (int i = 0; i < segs; i++)
            {
                float u = i / (float)segs;
                float a = u * Mathf.PI * 2f;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                Vector3 pIn = new Vector3(c * innerR, 0f, s * innerR);
                Vector3 pOut = new Vector3(c * outerR, 0f, s * outerR);

                int t0 = i * 2;
                verts[t0] = pIn; norms[t0] = Vector3.up; uvs[t0] = new Vector2(u, 0f);
                verts[t0 + 1] = pOut; norms[t0 + 1] = Vector3.up; uvs[t0 + 1] = new Vector2(u, 1f);

                int b0 = topCount + i * 2;
                verts[b0] = pIn; norms[b0] = Vector3.down; uvs[b0] = new Vector2(u, 0f);
                verts[b0 + 1] = pOut; norms[b0 + 1] = Vector3.down; uvs[b0 + 1] = new Vector2(u, 1f);
            }

            int ti = 0;
            for (int i = 0; i < segs; i++)
            {
                int i0 = i * 2, i1 = i0 + 1;
                int n0 = ((i + 1) % segs) * 2, n1 = n0 + 1;
                tris[ti++] = i0; tris[ti++] = n0; tris[ti++] = n1;
                tris[ti++] = i0; tris[ti++] = n1; tris[ti++] = i1;

                int bi0 = topCount + i0, bi1 = topCount + i1;
                int bn0 = topCount + n0, bn1 = topCount + n1;
                tris[ti++] = bi0; tris[ti++] = bn1; tris[ti++] = bn0;
                tris[ti++] = bi0; tris[ti++] = bi1; tris[ti++] = bn1;
            }

            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildFlatDiscMesh(int segs)
        {
            var mesh = new Mesh { name = "VolcanicFlatDisc", hideFlags = HideFlags.DontSave };
            int topCount = segs + 1;
            var verts = new Vector3[topCount * 2];
            var norms = new Vector3[topCount * 2];
            var uvs = new Vector2[topCount * 2];
            var tris = new int[segs * 6];

            verts[0] = Vector3.zero; norms[0] = Vector3.up; uvs[0] = new Vector2(0.5f, 0.5f);
            verts[topCount] = Vector3.zero; norms[topCount] = Vector3.down; uvs[topCount] = new Vector2(0.5f, 0.5f);

            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                Vector3 p = new Vector3(c, 0f, s);
                Vector2 uv = new Vector2(c * 0.5f + 0.5f, s * 0.5f + 0.5f);
                verts[i + 1] = p; norms[i + 1] = Vector3.up; uvs[i + 1] = uv;
                verts[topCount + i + 1] = p; norms[topCount + i + 1] = Vector3.down; uvs[topCount + i + 1] = uv;
            }

            int ti = 0;
            for (int i = 0; i < segs; i++)
            {
                int cur = i + 1;
                int nxt = (i + 1) % segs + 1;
                tris[ti++] = 0; tris[ti++] = nxt; tris[ti++] = cur;
                tris[ti++] = topCount; tris[ti++] = topCount + cur; tris[ti++] = topCount + nxt;
            }

            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildConeSpikeMesh(int sides)
        {
            // Tách riêng từng tam giác mặt bên (flat-shaded facets) để cạnh tinh thể sắc gọn & Tangent không suy biến!
            var mesh = new Mesh { name = "VolcanicFacetedCone", hideFlags = HideFlags.DontSave };
            var verts = new List<Vector3>(sides * 6);
            var uvs = new List<Vector2>(sides * 6);
            var tris = new List<int>(sides * 6);

            Vector3 apex = new Vector3(0f, 1f, 0f);
            Vector3 bottomCenter = Vector3.zero;

            for (int i = 0; i < sides; i++)
            {
                float a0 = (i / (float)sides) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)sides) * Mathf.PI * 2f;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * 0.5f, 0f, Mathf.Sin(a0) * 0.5f);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * 0.5f, 0f, Mathf.Sin(a1) * 0.5f);

                int b = verts.Count;
                verts.Add(apex); verts.Add(p1); verts.Add(p0);
                uvs.Add(new Vector2(0.5f, 1f)); uvs.Add(new Vector2(1f, 0f)); uvs.Add(new Vector2(0f, 0f));
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);

                int bb = verts.Count;
                verts.Add(bottomCenter); verts.Add(p0); verts.Add(p1);
                uvs.Add(new Vector2(0.5f, 0.5f)); uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f));
                tris.Add(bb); tris.Add(bb + 1); tris.Add(bb + 2);
            }

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildFacetedDiamondShardMesh()
        {
            // Khối tinh thể Hắc Diện Thạch vát đa diện tách đỉnh hoàn toàn (Flat-Shaded Facets -> cạnh sắc bén 100%)
            Vector3 tip = new Vector3(0f, 0f, 1.0f);
            Vector3 baseBack = new Vector3(0f, 0f, -0.15f);
            Vector3 mL = new Vector3(-0.5f, 0f, 0.62f);
            Vector3 mR = new Vector3(0.5f, 0f, 0.62f);
            Vector3 mU = new Vector3(0f, 0.5f, 0.62f);
            Vector3 mD = new Vector3(0f, -0.5f, 0.62f);

            Vector3[,] faces =
            {
                { tip, mU, mL },
                { tip, mR, mU },
                { tip, mL, mD },
                { tip, mD, mR },
                { baseBack, mL, mU },
                { baseBack, mU, mR },
                { baseBack, mD, mL },
                { baseBack, mR, mD }
            };

            int faceCount = faces.GetLength(0);
            var verts = new Vector3[faceCount * 3];
            var uvs = new Vector2[faceCount * 3];
            var tris = new int[faceCount * 3];

            for (int f = 0; f < faceCount; f++)
            {
                int idx = f * 3;
                verts[idx] = faces[f, 0];
                verts[idx + 1] = faces[f, 1];
                verts[idx + 2] = faces[f, 2];
                uvs[idx] = new Vector2(0.5f, 1f);
                uvs[idx + 1] = new Vector2(0f, 0f);
                uvs[idx + 2] = new Vector2(1f, 0f);
                tris[idx] = idx;
                tris[idx + 1] = idx + 1;
                tris[idx + 2] = idx + 2;
            }

            var mesh = new Mesh { name = "ObsidianFacetedShard", hideFlags = HideFlags.DontSave };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildAshDiamondFlakeMesh()
        {
            // Tách riêng 4 đỉnh mặt trước (Normal = -Z) và 4 đỉnh mặt sau (Normal = +Z) để không bao giờ triệt tiêu pháp tuyến thành (0,0,0) -> NaN!
            var mesh = new Mesh { name = "VolcanicAshFlakeQuad", hideFlags = HideFlags.DontSave };
            Vector3 v0 = new Vector3(0f, -0.5f, 0f);
            Vector3 v1 = new Vector3(-0.42f, 0.05f, 0f);
            Vector3 v2 = new Vector3(0f, 0.5f, 0f);
            Vector3 v3 = new Vector3(0.42f, -0.05f, 0f);

            mesh.vertices = new[] { v0, v1, v2, v3, v0, v1, v2, v3 };
            mesh.normals = new[]
            {
                Vector3.back, Vector3.back, Vector3.back, Vector3.back,
                Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward
            };
            mesh.uv = new[]
            {
                new Vector2(0.5f, 0f), new Vector2(0f, 0.5f), new Vector2(0.5f, 1f), new Vector2(1f, 0.5f),
                new Vector2(0.5f, 0f), new Vector2(1f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0f, 0.5f)
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6 };
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        // --- Zero-GC UI Helpers ---

        private static void EnsureUiAssets()
        {
            if (_uiSolidTex == null)
            {
                _uiSolidTex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
                _uiSolidTex.SetPixel(0, 0, Color.white);
                _uiSolidTex.Apply(false, true);
            }
            if (_uiPlaqueBgTex == null)
            {
                _uiPlaqueBgTex = BuildVerticalGradTex(16,
                    new Color(0.11f, 0.09f, 0.13f, 0.95f),
                    new Color(0.06f, 0.06f, 0.09f, 0.97f),
                    new Color(0.03f, 0.03f, 0.05f, 0.98f));
            }
            if (_uiPortalBtnTex == null)
            {
                _uiPortalBtnTex = BuildVerticalGradTex(16,
                    new Color(0.10f, 0.22f, 0.24f, 0.96f),
                    new Color(0.07f, 0.13f, 0.18f, 0.98f),
                    new Color(0.14f, 0.08f, 0.15f, 0.98f));
            }
            if (_uiOverlordHeaderCoverTex == null)
            {
                _uiOverlordHeaderCoverTex = BuildVerticalGradTex(8,
                    new Color(0.055f, 0.042f, 0.068f, 1f),
                    new Color(0.072f, 0.055f, 0.085f, 1f),
                    new Color(0.092f, 0.068f, 0.102f, 1f));
            }
            if (_uiOverlordTagBgTex == null)
            {
                _uiOverlordTagBgTex = BuildVerticalGradTex(8,
                    new Color(0.36f, 0.11f, 0.07f, 1f),
                    new Color(0.22f, 0.06f, 0.05f, 1f),
                    new Color(0.14f, 0.04f, 0.04f, 1f));
            }
        }

        private static Texture2D BuildVerticalGradTex(int height, Color top, Color mid, Color bottom)
        {
            var tex = new Texture2D(1, height, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp
            };
            for (int y = 0; y < height; y++)
            {
                float t = y / (float)(height - 1);
                Color c = t < 0.5f
                    ? Color.Lerp(bottom, mid, t * 2f)
                    : Color.Lerp(mid, top, (t - 0.5f) * 2f);
                tex.SetPixel(0, y, c);
            }
            tex.Apply(false, true);
            return tex;
        }

        private void EnsureUiStyles(float hudScale, float uiScale)
        {
            float key = hudScale * 10f + uiScale;
            if (_plaqueTitleStyle != null && Mathf.Abs(_lastGuiScale - key) < 0.02f) return;
            _lastGuiScale = key;

            Font uniFont = GameSettingsManager.GetUnicodeUiFont();

            _plaqueTitleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = Mathf.Max(11, Mathf.RoundToInt(12.5f * uiScale)),
                clipping = TextClipping.Clip,
                font = uniFont
            };
            _plaqueSubStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Normal,
                fontSize = Mathf.Max(10, Mathf.RoundToInt(10.8f * uiScale)),
                clipping = TextClipping.Clip,
                font = uniFont
            };
            _portalBtnStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = Mathf.Max(12, Mathf.RoundToInt(14.2f * uiScale)),
                clipping = TextClipping.Clip,
                font = uniFont
            };
            _overlordTagStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = Mathf.RoundToInt(10f * hudScale),
                clipping = TextClipping.Clip,
                font = uniFont
            };
            _overlordNameStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Bold,
                fontSize = Mathf.RoundToInt(16f * hudScale),
                clipping = TextClipping.Clip,
                font = uniFont
            };
            _arenaBannerStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = Mathf.Max(12, Mathf.RoundToInt(14.5f * uiScale)),
                clipping = TextClipping.Clip,
                font = uniFont
            };
        }

        private static void DrawGuiBorder(Rect r, float thick, Color col)
        {
            Color prev = GUI.color;
            GUI.color = col;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, thick), _uiSolidTex);
            GUI.DrawTexture(new Rect(r.x, r.yMax - thick, r.width, thick), _uiSolidTex);
            GUI.DrawTexture(new Rect(r.x, r.y, thick, r.height), _uiSolidTex);
            GUI.DrawTexture(new Rect(r.xMax - thick, r.y, thick, r.height), _uiSolidTex);
            GUI.color = prev;
        }

        private static void DrawShadowLabel(Rect r, GUIContent content, GUIStyle style, Color col, float scale)
        {
            float off = Mathf.Max(1f, 1.2f * scale);
            style.normal.textColor = new Color(0.02f, 0.01f, 0.03f, col.a * 0.92f);
            GUI.Label(new Rect(r.x + off, r.y + off, r.width, r.height), content, style);
            style.normal.textColor = col;
            GUI.Label(r, content, style);
        }
    }
}
