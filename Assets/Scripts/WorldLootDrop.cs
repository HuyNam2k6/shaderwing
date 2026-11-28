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
            _sharedGoldCoinMat = null;
            _sharedGoldGlowMat = null;
            _sharedRedGemMat = null;
            _sharedRedEquipMat = null;
            _sharedRedBeamMat = null;
        }

        public static WorldLootDrop SpawnGoldCoin(Vector3 origin, Vector3 landOffset, int goldValue)
        {
            var go = new GameObject($"Drop_DragonGoldCoin_{goldValue}");
            go.hideFlags = HideFlags.DontSave;
            var drop = go.AddComponent<WorldLootDrop>();
            drop.Init(WorldDropCategory.DragonGoldCoin, RedItemKind.RedDiamond, goldValue, origin, origin + landOffset, "", 0f);
            return drop;
        }

        public static WorldLootDrop SpawnRedDiamond(Vector3 origin, Vector3 landOffset)
        {
            var go = new GameObject("Drop_RedDiamond");
            go.hideFlags = HideFlags.DontSave;
            var drop = go.AddComponent<WorldLootDrop>();
            // Kim Cương Đỏ ai nhanh tay nhặt cũng được (ownerLock = 0)
            drop.Init(WorldDropCategory.RedDiamond, RedItemKind.RedDiamond, 0, origin, origin + landOffset, "", 0f);
            return drop;
        }

        public static WorldLootDrop SpawnRedEquipment(Vector3 origin, Vector3 landOffset, RedItemKind equipKind, string killerId)
        {
            var go = new GameObject($"Drop_RedEquip_{equipKind}");
            go.hideFlags = HideFlags.DontSave;
            var drop = go.AddComponent<WorldLootDrop>();
            // Trang bị Đỏ: khóa 60 giây cho người kết liễu, sau 60s ai nhanh tay nhất nhặt được!
            drop.Init(WorldDropCategory.RedEquipment, equipKind, 0, origin, origin + landOffset, killerId, 60f);
            return drop;
        }

        private void Init(WorldDropCategory cat, RedItemKind kind, int gold, Vector3 start, Vector3 target, string ownerId, float lockSeconds)
        {
            category = cat;
            redItemKind = kind;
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

        private static Material _sharedGoldCoinMat;
        private static Material _sharedGoldGlowMat;
        private static Material _sharedRedGemMat;
        private static Material _sharedRedEquipMat;
        private static Material _sharedRedBeamMat;

        private void BuildVisual()
        {
            _visualRoot = new GameObject("Visual").transform;
            _visualRoot.SetParent(transform, false);

            if (category == WorldDropCategory.DragonGoldCoin)
            {
                // Hiển thị rõ Đồng Xu Vàng hình Con Rồng (ảnh icon thật luôn hướng Camera + khung viền vàng kim!)
                var quad = BuildLootIconCard(
                    "GoldCoinCard",
                    RedLootInventory.GetGoldCoinIcon(),
                    "gold_coin",
                    0.92f,
                    new Color(1.0f, 0.84f, 0.16f),
                    out Shader safeLit);

                // Đĩa hào quang vàng nhỏ dưới đất
                var halo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(halo.GetComponent<Collider>());
                halo.transform.SetParent(transform, false);
                halo.transform.localPosition = new Vector3(0f, -0.34f, 0f);
                halo.transform.localScale = new Vector3(0.88f, 0.02f, 0.88f);
                if (_sharedGoldGlowMat == null)
                    _sharedGoldGlowMat = CreateGlowMat(safeLit, new Color(1.0f, 0.86f, 0.24f), new Color(1.0f, 0.72f, 0.12f) * 1.5f, 0.2f, 0.9f);
                halo.GetComponent<Renderer>().sharedMaterial = _sharedGoldGlowMat;
                _beamTr = halo.transform;

                CreateFloatingLabel($"+{goldAmount:N0} {GameSettingsManager.L("Vàng", "Gold")}", new Color(1.0f, 0.90f, 0.28f), 1.05f, 0.062f);
            }
            else if (category == WorldDropCategory.RedDiamond)
            {
                // Hiển thị rõ Viên Kim Cương Đỏ Đột Phá (ảnh icon thật + viền đỏ ruby + đĩa hào quang dưới đất, không gắn cột trụ thô!)
                BuildLootIconCard(
                    "RedDiamondCard",
                    RedLootInventory.GetIcon(RedItemKind.RedDiamond),
                    "red_diamond",
                    1.15f,
                    new Color(1.0f, 0.16f, 0.20f),
                    out Shader safeLit);

                var halo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(halo.GetComponent<Collider>());
                halo.transform.SetParent(transform, false);
                halo.transform.localPosition = new Vector3(0f, -0.35f, 0f);
                halo.transform.localScale = new Vector3(1.22f, 0.025f, 1.22f);
                if (_sharedRedGemMat == null)
                    _sharedRedGemMat = CreateGlowMat(safeLit, new Color(1.0f, 0.18f, 0.22f), new Color(1.0f, 0.14f, 0.16f) * 1.8f, 0.2f, 0.9f);
                halo.GetComponent<Renderer>().sharedMaterial = _sharedRedGemMat;
                _beamTr = halo.transform;

                CreateFloatingLabel(GameSettingsManager.L("◆ KIM CƯƠNG ĐỎ (x1)", "◆ RED DIAMOND (x1)"), new Color(1.0f, 0.36f, 0.38f), 1.48f, 0.082f);
            }
            else
            {
                // Trang Bị Đỏ Hiếm: Hiển thị rõ ảnh thật đúng món đồ + khung đỏ-vàng + 2 vòng hào quang rực trên đất (bỏ hẳn cột trụ thẳng đứng!)
                BuildLootIconCard(
                    $"RedEquipCard_{redItemKind}",
                    RedLootInventory.GetIcon(redItemKind),
                    $"red_{redItemKind}",
                    1.48f,
                    new Color(1.0f, 0.18f, 0.12f),
                    out Shader safeLit);

                var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(ring.GetComponent<Collider>());
                ring.transform.SetParent(transform, false);
                ring.transform.localPosition = new Vector3(0f, -0.36f, 0f);
                ring.transform.localScale = new Vector3(2.15f, 0.025f, 2.15f);
                if (_sharedRedEquipMat == null)
                    _sharedRedEquipMat = CreateGlowMat(safeLit, new Color(1.0f, 0.22f, 0.10f), new Color(1.0f, 0.28f, 0.08f) * 2.0f, 0.25f, 0.92f);
                ring.GetComponent<Renderer>().sharedMaterial = _sharedRedEquipMat;
                _beamTr = ring.transform;

                CreateFloatingLabel(BuildRedEquipLabelText(), new Color(1.0f, 0.30f, 0.24f), 1.72f, 0.088f);
            }
        }

        private GameObject BuildLootIconCard(string name, Texture2D iconTex, string cacheKey, float cardSize, Color frameColor, out Shader safeLit)
        {
            var cardRoot = new GameObject(name);
            cardRoot.transform.SetParent(_visualRoot, false);
            cardRoot.transform.localPosition = new Vector3(0f, cardSize * 0.42f, 0f);
            _iconCardTr = cardRoot.transform;

            // Khung viền phát sáng sau ảnh icon (tạo viền Đỏ / Vàng sắc nét)
            var frame = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(frame.GetComponent<Collider>());
            frame.name = "IconFrame";
            frame.transform.SetParent(cardRoot.transform, false);
            frame.transform.localPosition = new Vector3(0f, 0f, 0.02f);
            frame.transform.localScale = Vector3.one * (cardSize * 1.12f);
            safeLit = ResolveSafeLitShader(frame.GetComponent<Renderer>());
            var frameMat = CreateGlowMat(safeLit, frameColor, frameColor * 1.6f, 0.2f, 0.9f);
            frame.GetComponent<Renderer>().sharedMaterial = frameMat;

            // Tấm ảnh Icon thật của vật phẩm
            var face = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(face.GetComponent<Collider>());
            face.name = "IconFace";
            face.transform.SetParent(cardRoot.transform, false);
            face.transform.localPosition = Vector3.zero;
            face.transform.localScale = Vector3.one * cardSize;

            if (!_iconMatCache.TryGetValue(cacheKey, out Material iconMat) || iconMat == null)
            {
                // Dùng trực tiếp URP/Lit có BaseMap + EmissionMap để ảnh Icon luôn sáng rõ 100%, tuyệt đối không bao giờ bị tím Magenta trên URP!
                iconMat = new Material(safeLit);
                iconMat.SetColor("_BaseColor", Color.white);
                iconMat.color = Color.white;
                iconMat.SetFloat("_Metallic", 0f);
                iconMat.SetFloat("_Smoothness", 0.1f);
                if (iconTex != null)
                {
                    iconMat.mainTexture = iconTex;
                    if (iconMat.HasProperty("_BaseMap")) iconMat.SetTexture("_BaseMap", iconTex);
                    iconMat.EnableKeyword("_EMISSION");
                    if (iconMat.HasProperty("_EmissionMap")) iconMat.SetTexture("_EmissionMap", iconTex);
                    iconMat.SetColor("_EmissionColor", Color.white * 0.92f);
                }
                _iconMatCache[cacheKey] = iconMat;
            }
            face.GetComponent<Renderer>().sharedMaterial = iconMat;
            return cardRoot;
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
            string itemName = RedLootInventory.GetItemName(redItemKind);
            if (ownerLockRemaining > 0.01f && !string.IsNullOrEmpty(killerOwnerId))
            {
                return $"★ {itemName}\n[{GameSettingsManager.L("Bảo vệ kết liễu", "Killer Lock")}: {Mathf.CeilToInt(ownerLockRemaining)}s]";
            }
            return $"★ {itemName}\n[{GameSettingsManager.L("TỰ DO NHẶT", "FREE LOOT")}]";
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

        private void Update()
        {
            if (_collected) return;

            lifetimeRemaining -= Time.deltaTime;
            if (lifetimeRemaining <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            if (ownerLockRemaining > 0f)
            {
                ownerLockRemaining = Mathf.Max(0f, ownerLockRemaining - Time.deltaTime);
                if (_labelMesh != null && category == WorldDropCategory.RedEquipment)
                    _labelMesh.text = BuildRedEquipLabelText();
            }

            if (!_landed)
            {
                _arcTimer += Time.deltaTime;
                float u = Mathf.Clamp01(_arcTimer / Mathf.Max(0.05f, _arcDuration));
                Vector3 pos = Vector3.Lerp(_startPos, _targetPos, u);
                pos.y += Mathf.Sin(u * Mathf.PI) * _arcHeight;
                transform.position = pos;
                if (u >= 1f) _landed = true;
            }
            else if (_visualRoot != null)
            {
                _visualRoot.localPosition = new Vector3(0f, Mathf.Sin(Time.time * 3.6f) * 0.14f, 0f);
            }

            if (Camera.main != null)
            {
                Quaternion lookCam = Quaternion.LookRotation(transform.position - Camera.main.transform.position);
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
                // Hút mượt về phía người chơi khi chạy lại gần
                transform.position = Vector3.MoveTowards(transform.position, _playerTr.position + Vector3.up * 0.9f, 16f * Time.deltaTime);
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
                    ProceduralSfxManager.PlayCoinPickup();
                }
                else if (category == WorldDropCategory.RedDiamond)
                {
                    RedLootInventory.AddRedDiamonds(1);
                    ProceduralSfxManager.PlayRedLootDrop();
                    _playerStats.NotifyNewWardrobeItem($"{RedLootInventory.GetItemName(RedItemKind.RedDiamond)} (x{RedLootInventory.RedDiamondCount})");
                }
                else if (category == WorldDropCategory.RedEquipment)
                {
                    RedLootInventory.AddEquipment(redItemKind);
                    ProceduralSfxManager.PlayRedLootDrop();
                    _playerStats.NotifyNewWardrobeItem($"★ {RedLootInventory.GetItemName(redItemKind)}");
                }
            }

            Destroy(gameObject);
        }
    }
}
