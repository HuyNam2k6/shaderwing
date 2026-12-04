using System.Collections.Generic;
using UnityEngine;

namespace Shaderwing
{
    public enum WorldDropCategory
    {
        DragonGoldCoin = 0,
        RedDiamond = 1,
        RedEquipment = 2
    }

    /// <summary>
    /// Vật phẩm rơi 3D trên mặt đất (Đồng Xu Vàng Rồng, Kim Cương Đỏ Đột Phá, Trang Bị Đỏ Hiếm).
    /// Luật nhặt đồ chuẩn MMORPG:
    /// - Trang Bị Đỏ Hiếm: 60 giây đầu chỉ người kết liễu (killerOwnerId) mới nhặt được; sau 60 giây mở tự do (FFA) ai nhanh tay nhất nhặt được!
    /// - Xu Vàng Rồng & Kim Cương Đỏ: không khóa chủ sở hữu, ai nhanh tay nhất nhặt được!
    /// </summary>
    public class WorldLootDrop : MonoBehaviour
    {
        public static readonly List<WorldLootDrop> ActiveDrops = new List<WorldLootDrop>();

        public WorldDropCategory category;
        public RedItemKind redItemKind;
        public GearRarity gearRarity = GearRarity.Red;
        public int goldAmount;

        // Chủ sở hữu (người kết liễu Boss) — chỉ áp dụng cho RedEquipment trong 60 giây đầu
        public string killerOwnerId = "";
        public float ownerLockRemaining = 0f;
        public float lifetimeRemaining = 180f;

        private Vector3 _startPos;
        private Vector3 _targetPos;
        private float _arcTimer;
        private float _arcDuration = 0.65f;
        private float _arcHeight = 2.6f;
        private bool _landed;
        private bool _collected;

        private Transform _visualRoot;
        private Transform _beamTr;
        private Transform _iconCardTr;
        private TextMesh _labelMesh;
        private Transform _playerTr;
        private PlayerStats _playerStats;

        private const string LocalPlayerId = "LocalPlayer";
        private static readonly Dictionary<string, Material> _iconMatCache = new Dictionary<string, Material>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearStaticCaches()
        {
            ActiveDrops.Clear();
            _iconMatCache.Clear();
            _sharedGoldGlowMat = null;
            _sharedRedGemMat = null;
            _sharedRedEquipMat = null;
            _sharedGreenEquipMat = null;
            _sharedBlueEquipMat = null;
            _sharedPurpleEquipMat = null;
            _sharedOrangeEquipMat = null;
            _cachedMainCam = null;
        }

        public static WorldLootDrop SpawnGoldCoin(Vector3 origin, Vector3 landOffset, int goldValue)
        {
            var go = new GameObject($"Drop_DragonGoldCoin_{goldValue}");
            go.hideFlags = HideFlags.DontSave;
            var drop = go.AddComponent<WorldLootDrop>();
            drop.Init(WorldDropCategory.DragonGoldCoin, RedItemKind.RedDiamond, GearRarity.Red, goldValue, origin, origin + landOffset, "", 0f);
            return drop;
        }

        public static WorldLootDrop SpawnRedDiamond(Vector3 origin, Vector3 landOffset)
        {
            var go = new GameObject("Drop_RedDiamond");
            go.hideFlags = HideFlags.DontSave;
            var drop = go.AddComponent<WorldLootDrop>();
            // Kim Cương Đỏ ai nhanh tay nhặt cũng được (ownerLock = 0)
            drop.Init(WorldDropCategory.RedDiamond, RedItemKind.RedDiamond, GearRarity.Red, 0, origin, origin + landOffset, "", 0f);
            return drop;
        }

        public static WorldLootDrop SpawnRedEquipment(Vector3 origin, Vector3 landOffset, RedItemKind equipKind, string killerId, GearRarity rarity = GearRarity.Red)
        {
            var go = new GameObject($"Drop_{rarity}Equip_{equipKind}");
            go.hideFlags = HideFlags.DontSave;
            var drop = go.AddComponent<WorldLootDrop>();
            // Đồ Đỏ từ Boss khóa 60s cho người kết liễu; đồ Xanh Lá / Xanh Dương từ quái thường nhặt tự do ngay!
            float lockSec = rarity == GearRarity.Red && !string.IsNullOrEmpty(killerId) ? 60f : 0f;
            drop.Init(WorldDropCategory.RedEquipment, equipKind, rarity, 0, origin, origin + landOffset, killerId, lockSec);
            return drop;
        }

        private void Init(WorldDropCategory cat, RedItemKind kind, GearRarity rarity, int gold, Vector3 start, Vector3 target, string ownerId, float lockSeconds)
        {
            category = cat;
            redItemKind = kind;
            gearRarity = rarity;
            goldAmount = gold;
            killerOwnerId = ownerId;
            ownerLockRemaining = lockSeconds;

            _startPos = start + Vector3.up * 1.6f;
            target.y = SampleGroundY(target) + 0.42f;
            _targetPos = target;
            _arcDuration = cat == WorldDropCategory.DragonGoldCoin ? Random.Range(0.55f, 0.85f) : 0.80f;
            _arcHeight = cat == WorldDropCategory.DragonGoldCoin ? Random.Range(2.2f, 4.2f) : 3.6f;
            transform.position = _startPos;

            BuildVisual();
        }

        private void OnEnable()
        {
            if (!ActiveDrops.Contains(this)) ActiveDrops.Add(this);
        }

        private void OnDisable()
        {
            ActiveDrops.Remove(this);
        }

        private float SampleGroundY(Vector3 pos)
        {
            if (Physics.Raycast(new Vector3(pos.x, pos.y + 18f, pos.z), Vector3.down, out RaycastHit hit, 45f))
                return hit.point.y;
            return 2.0f;
        }

        private static Material _sharedGoldGlowMat;
        private static Material _sharedRedGemMat;
        private static Material _sharedRedEquipMat;
        private static Material _sharedGreenEquipMat;
        private static Material _sharedBlueEquipMat;
        private static Material _sharedPurpleEquipMat;
        private static Material _sharedOrangeEquipMat;

        private void BuildVisual()
        {
            _visualRoot = new GameObject("Visual").transform;
            _visualRoot.SetParent(transform, false);

            if (category == WorldDropCategory.DragonGoldCoin)
            {
                // Đồng Xu Vàng hình Con Rồng NẰM BẸT TRÊN MẶT ĐẤT (có thân đồng xu vàng kim mỏng 3D + mặt trên dán ảnh PNG tách nền trong suốt!)
                float randomYaw = Random.Range(0f, 360f);
                float tiltX = Random.Range(-4f, 4f);
                float tiltZ = Random.Range(-4f, 4f);

                var coinRoot = new GameObject("GoldCoinFlat").transform;
                coinRoot.SetParent(_visualRoot, false);
                coinRoot.localPosition = new Vector3(0f, -0.31f, 0f);
                coinRoot.localRotation = Quaternion.Euler(tiltX, randomYaw, tiltZ);

                // Thân đồng xu 3D bằng vàng kim mỏng nằm ngang tạo độ dày cạnh thật
                var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(body.GetComponent<Collider>());
                body.name = "CoinBody3D";
                body.transform.SetParent(coinRoot, false);
                body.transform.localPosition = Vector3.zero;
                body.transform.localScale = new Vector3(0.76f, 0.032f, 0.76f);
                Shader safeLit = ResolveSafeLitShader(body.GetComponent<Renderer>());
                if (_sharedGoldGlowMat == null)
                    _sharedGoldGlowMat = CreateGlowMat(safeLit, new Color(1.0f, 0.84f, 0.20f), new Color(1.0f, 0.72f, 0.10f) * 1.15f, 0.85f, 0.88f);
                body.GetComponent<Renderer>().sharedMaterial = _sharedGoldGlowMat;

                // Mặt trên đồng xu: ảnh PNG đồng xu rồng đã tách nền tròn xoe nằm phẳng ngay sát mặt trên thân xu
                var face = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(face.GetComponent<Collider>());
                face.name = "GoldCoinTopFace";
                face.transform.SetParent(coinRoot, false);
                face.transform.localPosition = new Vector3(0f, 0.036f, 0f);
                face.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                face.transform.localScale = Vector3.one * 0.94f;
                face.GetComponent<Renderer>().sharedMaterial = GetOrCreateTransparentIconMat("gold_coin", RedLootInventory.GetGoldCoinIcon());

                // Không gán _iconCardTr để đồng xu luôn NẰM NGANG trên mặt đất thay vì dựng đứng theo Camera!
                _iconCardTr = null;
                _beamTr = null;

                CreateFloatingLabel($"+{goldAmount:N0} {GameSettingsManager.L("Vàng", "Gold")}", new Color(1.0f, 0.90f, 0.28f), 0.45f, 0.056f);
            }
            else if (category == WorldDropCategory.RedDiamond)
            {
                // Hiển thị rõ Xích Long Pháp Châu (Crimson Dragon Orb — nguyên liệu chế tạo & nâng cấp Đồ Đỏ!)
                BuildLootIconCard(
                    "CrimsonOrbMatCard",
                    RedLootInventory.GetIcon(RedItemKind.RedDiamond),
                    "crimson_dragon_orb",
                    1.26f,
                    out Shader safeLit);

                var halo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(halo.GetComponent<Collider>());
                halo.transform.SetParent(transform, false);
                halo.transform.localPosition = new Vector3(0f, -0.35f, 0f);
                halo.transform.localScale = new Vector3(1.18f, 0.022f, 1.18f);
                if (_sharedRedGemMat == null)
                    _sharedRedGemMat = CreateGlowMat(safeLit, new Color(1.0f, 0.24f, 0.14f), new Color(1.0f, 0.20f, 0.12f) * 1.8f, 0.2f, 0.9f);
                halo.GetComponent<Renderer>().sharedMaterial = _sharedRedGemMat;
                _beamTr = halo.transform;

                CreateFloatingLabel(GameSettingsManager.L("🔥 XÍCH LONG PHÁP CHÂU (x1)", "🔥 CRIMSON DRAGON ORB (x1)"), new Color(1.0f, 0.48f, 0.26f), 1.48f, 0.082f);
            }
            else
            {
                // Trang Bị 5 bậc phẩm chất: Hiển thị rõ ảnh PNG đã chuyển đúng tông màu + vòng hào quang & cột sáng theo bậc!
                BuildLootIconCard(
                    $"EquipCard_{redItemKind}_{gearRarity}",
                    RedLootInventory.GetIcon(redItemKind, gearRarity),
                    $"eq_{redItemKind}_{(int)gearRarity}",
                    1.58f,
                    out Shader safeLit);

                var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(ring.GetComponent<Collider>());
                ring.transform.SetParent(transform, false);
                ring.transform.localPosition = new Vector3(0f, -0.36f, 0f);
                ring.transform.localScale = new Vector3(2.05f, 0.025f, 2.05f);

                Color rCol = RedLootInventory.GetRarityColor(gearRarity);
                Material ringMat;
                if (gearRarity == GearRarity.Green)
                {
                    if (_sharedGreenEquipMat == null)
                        _sharedGreenEquipMat = CreateGlowMat(safeLit, rCol, rCol * 1.9f, 0.25f, 0.90f);
                    ringMat = _sharedGreenEquipMat;
                }
                else if (gearRarity == GearRarity.Blue)
                {
                    if (_sharedBlueEquipMat == null)
                        _sharedBlueEquipMat = CreateGlowMat(safeLit, rCol, rCol * 2.0f, 0.25f, 0.92f);
                    ringMat = _sharedBlueEquipMat;
                }
                else if (gearRarity == GearRarity.Purple)
                {
                    if (_sharedPurpleEquipMat == null)
                        _sharedPurpleEquipMat = CreateGlowMat(safeLit, rCol, rCol * 2.15f, 0.25f, 0.92f);
                    ringMat = _sharedPurpleEquipMat;
                }
                else if (gearRarity == GearRarity.Orange)
                {
                    if (_sharedOrangeEquipMat == null)
                        _sharedOrangeEquipMat = CreateGlowMat(safeLit, rCol, rCol * 2.3f, 0.25f, 0.94f);
                    ringMat = _sharedOrangeEquipMat;
                }
                else
                {
                    if (_sharedRedEquipMat == null)
                        _sharedRedEquipMat = CreateGlowMat(safeLit, new Color(1.0f, 0.22f, 0.10f), new Color(1.0f, 0.28f, 0.08f) * 2.2f, 0.25f, 0.92f);
                    ringMat = _sharedRedEquipMat;
                }
                ring.GetComponent<Renderer>().sharedMaterial = ringMat;
                _beamTr = ring.transform;

                // Cột tia sáng mảnh màu Xanh Lá / Xanh Dương / Tím / Cam / Đỏ chiếu lên trời để nhận biết phẩm chất từ xa!
                var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(beam.GetComponent<Collider>());
                beam.name = "RarityBeam";
                beam.transform.SetParent(transform, false);
                float beamH = gearRarity switch
                {
                    GearRarity.Green => 2.2f,
                    GearRarity.Blue => 2.8f,
                    GearRarity.Purple => 3.3f,
                    GearRarity.Orange => 3.8f,
                    _ => 4.4f
                };
                beam.transform.localPosition = new Vector3(0f, beamH * 0.5f - 0.3f, 0f);
                beam.transform.localScale = new Vector3(0.18f, beamH * 0.5f, 0.18f);
                beam.GetComponent<Renderer>().sharedMaterial = CreateSafeBeamMat(safeLit, new Color(rCol.r, rCol.g, rCol.b, 0.44f));

                CreateFloatingLabel(BuildRedEquipLabelText(), rCol, 1.72f, 0.088f);
            }
        }

        private GameObject BuildLootIconCard(string name, Texture2D iconTex, string cacheKey, float cardSize, out Shader safeLit)
        {
            var cardRoot = new GameObject(name);
            cardRoot.transform.SetParent(_visualRoot, false);
            cardRoot.transform.localPosition = new Vector3(0f, cardSize * 0.44f, 0f);
            _iconCardTr = cardRoot.transform;

            // Tấm ảnh Icon PNG đã tách nền trong suốt (không gắn khung vuông đặc che phía sau!)
            var face = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(face.GetComponent<Collider>());
            face.name = "IconFace";
            face.transform.SetParent(cardRoot.transform, false);
            face.transform.localPosition = Vector3.zero;
            face.transform.localScale = Vector3.one * cardSize;
            safeLit = ResolveSafeLitShader(face.GetComponent<Renderer>());
            face.GetComponent<Renderer>().sharedMaterial = GetOrCreateTransparentIconMat(cacheKey, iconTex);
            return cardRoot;
        }

        private static Material GetOrCreateTransparentIconMat(string cacheKey, Texture2D iconTex)
        {
            if (!_iconMatCache.TryGetValue(cacheKey, out Material iconMat) || iconMat == null)
            {
                // Dùng Sprites/Default (có sẵn trên URP, hỗ trợ Alpha trong suốt mượt 100%, giữ nguyên màu gốc sắc nét, không bao giờ tím Magenta!)
                Shader sh = Shader.Find("Sprites/Default")
                         ?? Shader.Find("Universal Render Pipeline/Unlit")
                         ?? Shader.Find("Universal Render Pipeline/Lit");
                iconMat = new Material(sh);
                iconMat.color = Color.white;
                if (iconMat.HasProperty("_BaseColor")) iconMat.SetColor("_BaseColor", Color.white);
                if (iconMat.HasProperty("_Surface"))
                {
                    iconMat.SetFloat("_Surface", 1f); // Transparent
                    iconMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    iconMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    iconMat.SetInt("_ZWrite", 0);
                    iconMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                }
                if (iconTex != null)
                {
                    iconMat.mainTexture = iconTex;
                    if (iconMat.HasProperty("_BaseMap")) iconMat.SetTexture("_BaseMap", iconTex);
                }
                _iconMatCache[cacheKey] = iconMat;
            }
            return iconMat;
        }

        private void CreateFloatingLabel(string text, Color col, float yOffset = 1.55f, float charSize = 0.085f)
        {
            var lblObj = new GameObject("DropLabel");
            lblObj.transform.SetParent(transform, false);
            lblObj.transform.localPosition = new Vector3(0f, yOffset, 0f);
            _labelMesh = lblObj.AddComponent<TextMesh>();
            _labelMesh.text = text;
            _labelMesh.fontSize = 42;
            _labelMesh.characterSize = charSize;
            _labelMesh.anchor = TextAnchor.MiddleCenter;
            _labelMesh.alignment = TextAlignment.Center;
            _labelMesh.color = col;
            _labelMesh.fontStyle = FontStyle.Bold;
        }

        private static Shader ResolveSafeLitShader(Renderer fallbackRenderer)
        {
            // Ưu tiên Shader URP chuẩn trước — tuyệt đối không lấy "Standard" Built-in từ Primitive (gây tím Magenta trong URP!)
            Shader sh = Shader.Find("Universal Render Pipeline/Lit")
                     ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                     ?? Shader.Find("Universal Render Pipeline/Unlit")
                     ?? Shader.Find("Shaderwing/VoxelWorldLit");
            if (sh != null && sh.name != "Hidden/InternalErrorShader")
                return sh;

            if (fallbackRenderer != null && fallbackRenderer.sharedMaterial != null && fallbackRenderer.sharedMaterial.shader != null)
            {
                string n = fallbackRenderer.sharedMaterial.shader.name;
                if (!string.IsNullOrEmpty(n) && n != "Hidden/InternalErrorShader" && n != "Standard")
                    return fallbackRenderer.sharedMaterial.shader;
            }
            return Shader.Find("Sprites/Default");
        }

        private string BuildRedEquipLabelText()
        {
            string itemName = RedLootInventory.GetItemName(redItemKind, gearRarity);
            string prefix = gearRarity == GearRarity.Red ? "★ " : $"[{RedLootInventory.GetRarityTag(gearRarity)}] ";
            if (ownerLockRemaining > 0.01f && !string.IsNullOrEmpty(killerOwnerId))
            {
                return $"{prefix}{itemName}\n[{GameSettingsManager.L("Bảo vệ kết liễu", "Killer Lock")}: {Mathf.CeilToInt(ownerLockRemaining)}s]";
            }
            return gearRarity == GearRarity.Red
                ? $"{prefix}{itemName}\n[{GameSettingsManager.L("TỰ DO NHẶT", "FREE LOOT")}]"
                : $"{prefix}{itemName}";
        }

        private static Material CreateGlowMat(Shader sh, Color baseCol, Color emCol, float metallic, float smoothness)
        {
            var m = new Material(sh);
            m.enableInstancing = true;
            m.SetColor("_BaseColor", baseCol);
            m.color = baseCol;
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emCol);
            return m;
        }

        private static Material CreateSafeBeamMat(Shader safeLitFallback, Color col)
        {
            // Dùng URP/Unlit trong suốt chuẩn (đã kiểm chứng trên URP 17.4.0) để tạo cột sáng đỏ-vàng mềm mại, tuyệt đối không bị tím Magenta!
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit != null && unlit.name != "Hidden/InternalErrorShader")
            {
                var mat = new Material(unlit);
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
                mat.color = col;
                return mat;
            }
            return CreateGlowMat(safeLitFallback, col, new Color(col.r, col.g, col.b) * 2.2f, 0.25f, 0.92f);
        }

        public bool CanBePickedUpBy(string collectorId)
        {
            if (_collected) return false;
            if (category != WorldDropCategory.RedEquipment) return true; // Vàng & Kim Cương Đỏ ai nhặt cũng được!
            if (ownerLockRemaining <= 0f || string.IsNullOrEmpty(killerOwnerId)) return true; // Hết 60s tự do nhặt!
            return collectorId == killerOwnerId;
        }

        private static Camera _cachedMainCam;

        private void Update()
        {
            if (_collected) return;

            // Vật phẩm rơi luôn chuyển động theo thời gian thực (unscaledDeltaTime), tuyệt đối không bao giờ bị làm chậm bởi Hit-Stop / Slow-Motion!
            float udt = Mathf.Min(0.05f, Time.unscaledDeltaTime);

            lifetimeRemaining -= udt;
            if (lifetimeRemaining <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            if (ownerLockRemaining > 0f)
            {
                ownerLockRemaining = Mathf.Max(0f, ownerLockRemaining - udt);
                if (_labelMesh != null && category == WorldDropCategory.RedEquipment)
                    _labelMesh.text = BuildRedEquipLabelText();
            }

            if (!_landed)
            {
                _arcTimer += udt;
                float u = Mathf.Clamp01(_arcTimer / Mathf.Max(0.05f, _arcDuration));
                Vector3 pos = Vector3.Lerp(_startPos, _targetPos, u);
                pos.y += Mathf.Sin(u * Mathf.PI) * _arcHeight;
                transform.position = pos;
                if (u >= 1f) _landed = true;
            }
            else if (_visualRoot != null)
            {
                if (category == WorldDropCategory.DragonGoldCoin)
                    _visualRoot.localPosition = Vector3.zero; // Đồng xu nằm yên trên mặt đất, không bay lơ lửng
                else
                    _visualRoot.localPosition = new Vector3(0f, Mathf.Sin(Time.unscaledTime * 3.6f) * 0.14f, 0f);
            }

            if (_cachedMainCam == null)
                _cachedMainCam = Camera.main;
            if (_cachedMainCam != null)
            {
                Quaternion lookCam = Quaternion.LookRotation(transform.position - _cachedMainCam.transform.position);
                if (_iconCardTr != null)
                    _iconCardTr.rotation = lookCam;
                if (_labelMesh != null)
                    _labelMesh.transform.rotation = lookCam;
            }

            if (_playerTr == null)
            {
                var pObj = GameObject.FindWithTag("Player");
                if (pObj != null)
                {
                    _playerTr = pObj.transform;
                    _playerStats = pObj.GetComponent<PlayerStats>();
                }
                return;
            }

            if (!_landed) return;

            Vector3 toPlayer = (_playerTr.position + Vector3.up * 0.9f) - transform.position;
            float dist = toPlayer.magnitude;
            float magnetRange = category == WorldDropCategory.DragonGoldCoin ? 5.2f : 3.2f;

            if (dist <= magnetRange && CanBePickedUpBy(LocalPlayerId))
            {
                // Hút mượt về phía người chơi ở tốc độ thời gian thực
                transform.position = Vector3.MoveTowards(transform.position, _playerTr.position + Vector3.up * 0.9f, 16f * udt);
                if (dist <= 1.25f)
                {
                    CollectByLocalPlayer();
                }
            }
        }

        private void CollectByLocalPlayer()
        {
            if (_collected) return;
            _collected = true;

            if (_playerStats != null)
            {
                if (category == WorldDropCategory.DragonGoldCoin)
                {
                    _playerStats.goldCoins += goldAmount;
                    _playerStats.SaveUpgrades();
                    ProceduralSfxManager.PlayCoinPickup();
                    QuestProgressSystem.NotifyLootCollected("GoldCoin", 1);
                }
                else if (category == WorldDropCategory.RedDiamond)
                {
                    RedLootInventory.AddRedDiamonds(1);
                    ProceduralSfxManager.PlayRedLootDrop();
                    _playerStats.NotifyNewWardrobeItem($"{RedLootInventory.GetItemName(RedItemKind.RedDiamond)} (x{RedLootInventory.RedDiamondCount})");
                    QuestProgressSystem.NotifyLootCollected("RedDiamond", 1);
                }
                else if (category == WorldDropCategory.RedEquipment)
                {
                    var added = RedLootInventory.AddEquipment(redItemKind, gearRarity);
                    ProceduralSfxManager.PlayRedLootDrop();
                    _playerStats.NotifyNewWardrobeItem(added != null ? RedLootInventory.GetItemDisplayName(added) : RedLootInventory.GetItemName(redItemKind, gearRarity));
                    QuestProgressSystem.NotifyLootCollected("RedEquipment", 1);
                }
            }

            Destroy(gameObject);
        }
    }
}
