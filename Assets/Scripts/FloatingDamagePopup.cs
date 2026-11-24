using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shaderwing
{
    /// <summary>
    /// Hiển thị số sát thương nổi 3D (Billboard) kích thước lớn sắc nét bằng Object Pool (tối đa 40 popup):
    /// - Sát thương thường / Đốt: màu Vàng rực + viền đen 4 hướng.
    /// - Chí Mạng (Bạo kích kiểu Liên Quân): số Đỏ rực + biểu tượng ngôi sao nổ 8 cánh đỏ-cam & tia sét vàng sát bên trái + chớp nổ tia sáng.
    /// </summary>
    public class FloatingDamagePopup : MonoBehaviour
    {
        private const int MaxActivePopups = 40;
        private const float NormalCharSize = 0.115f;
        private const float CritCharSize = 0.145f;

        private static FloatingDamagePopup _instance;
        private static Font _sharedFont;
        private static Mesh _critBurstMesh;
        private static Mesh _critBoltMesh;
        private static Material _sharedAlphaMat;
        private static Material _sharedAddMat;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticPopupManager()
        {
            _instance = null;
            _sharedFont = null;
            _critBurstMesh = null;
            _critBoltMesh = null;
            _sharedAlphaMat = null;
            _sharedAddMat = null;
        }

        private class PopupEntry
        {
            public GameObject Root;
            public TextMesh MainText;
            public TextMesh[] OutlineTexts;
            public GameObject CritIconRoot;
            public MeshRenderer CritIconOutlineMr;
            public MeshRenderer CritIconOuterMr;
            public MeshRenderer CritIconBoltMr;
            public Transform CritFlashTr;
            public MeshRenderer CritFlashMr;
            public Vector3 BasePos;
            public Vector3 Velocity;
            public float Elapsed;
            public float Duration;
            public float BaseScale;
            public bool IsCrit;
            public bool IsDotTick;
            public Color MainColor;
            public Color ShadowColor;
        }

        private readonly List<PopupEntry> _active = new List<PopupEntry>(MaxActivePopups);
        private readonly Stack<PopupEntry> _pool = new Stack<PopupEntry>(MaxActivePopups);
        private Camera _cachedCam;
        private MaterialPropertyBlock _mpb;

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
            for (int i = 0; i < _active.Count; i++)
            {
                if (_active[i] != null && _active[i].Root != null)
                    Destroy(_active[i].Root);
            }
            _active.Clear();

            while (_pool.Count > 0)
            {
                var entry = _pool.Pop();
                if (entry != null && entry.Root != null)
                    Destroy(entry.Root);
            }

            if (_instance == this)
                _instance = null;
        }

        private void SpawnPopupInternal(Vector3 worldPos, float damage, bool isCrit, bool isDotTick)
        {
            EnsureSharedPopupAssets();
            if (_cachedCam == null)
                _cachedCam = Camera.main;
            if (_mpb == null)
                _mpb = new MaterialPropertyBlock();

            PopupEntry entry;
            if (_active.Count >= MaxActivePopups)
            {
                // Thu hồi popup cũ nhất đang hoạt động để tái sử dụng ngay (giữ ngân sách cố định <= 40)
                entry = _active[0];
                _active.RemoveAt(0);
            }
            else if (_pool.Count > 0)
            {
                entry = _pool.Pop();
            }
            else
            {
                entry = CreatePopupEntry();
            }

            if (entry == null || entry.Root == null) return;

            Vector3 camRight = _cachedCam != null ? _cachedCam.transform.right : Vector3.right;
            Vector3 camFwd = _cachedCam != null ? _cachedCam.transform.forward : Vector3.forward;

            Vector3 spawnPos = worldPos
                + camRight * Random.Range(-1.15f, 1.15f)
                + Vector3.up * (0.55f + Random.Range(-0.10f, 0.35f))
                - camFwd * 0.95f;

            int dmgInt = Mathf.Max(1, Mathf.RoundToInt(damage));
            string numStr = dmgInt.ToString();

            float charSize = isCrit ? CritCharSize : NormalCharSize;
            entry.MainText.characterSize = charSize;
            entry.MainText.text = numStr;
            if (entry.OutlineTexts != null)
            {
                for (int i = 0; i < entry.OutlineTexts.Length; i++)
                {
                    if (entry.OutlineTexts[i] == null) continue;
                    entry.OutlineTexts[i].characterSize = charSize;
                    entry.OutlineTexts[i].text = numStr;
                }
            }

            entry.IsCrit = isCrit;
            entry.IsDotTick = isDotTick;
            entry.Elapsed = 0f;
            entry.BasePos = spawnPos;

            if (isCrit)
            {
                entry.MainColor = new Color(1.0f, 0.16f, 0.12f, 1.0f);
                entry.ShadowColor = new Color(0.18f, 0.01f, 0.01f, 0.98f);
                entry.Duration = 1.15f;
                entry.BaseScale = 1.35f;
                entry.Velocity = new Vector3(Random.Range(-0.55f, 0.55f), 3.8f, 0f);

                if (entry.CritIconRoot != null)
                {
                    entry.CritIconRoot.SetActive(true);
                    entry.CritIconRoot.transform.localPosition = new Vector3(-(numStr.Length * 0.28f + 0.44f), 0.02f, -0.01f);
                    entry.CritIconRoot.transform.localScale = Vector3.one;
                    entry.CritIconRoot.transform.localRotation = Quaternion.identity;
                    SetColorBlock(entry.CritIconOutlineMr, _mpb, new Color(0.12f, 0.01f, 0.01f, 0.98f));
                    SetColorBlock(entry.CritIconOuterMr, _mpb, new Color(1.0f, 0.22f, 0.06f, 0.98f));
                    SetColorBlock(entry.CritIconBoltMr, _mpb, new Color(1.0f, 0.96f, 0.38f, 1.0f));
                }

                if (entry.CritFlashTr != null)
                {
                    entry.CritFlashTr.gameObject.SetActive(true);
                    entry.CritFlashTr.localScale = Vector3.one * 0.60f;
                    SetColorBlock(entry.CritFlashMr, _mpb, new Color(1.0f, 0.46f, 0.12f, 0.90f));
                }
            }
            else
            {
                entry.MainColor = isDotTick
                    ? new Color(1.0f, 0.78f, 0.22f, 1.0f)
                    : new Color(1.0f, 0.92f, 0.14f, 1.0f);
                entry.ShadowColor = new Color(0.05f, 0.03f, 0.01f, 0.96f);
                entry.Duration = isDotTick ? 0.72f : 0.95f;
                entry.BaseScale = isDotTick ? 0.82f : 1.00f;
                entry.Velocity = new Vector3(Random.Range(-0.45f, 0.45f), isDotTick ? 2.3f : 3.0f, 0f);

                if (entry.CritIconRoot != null)
                    entry.CritIconRoot.SetActive(false);
                if (entry.CritFlashTr != null)
                    entry.CritFlashTr.gameObject.SetActive(false);
            }

            entry.MainText.color = entry.MainColor;
            if (entry.OutlineTexts != null)
            {
                for (int i = 0; i < entry.OutlineTexts.Length; i++)
                {
                    if (entry.OutlineTexts[i] != null)
                        entry.OutlineTexts[i].color = entry.ShadowColor;
                }
            }

            float distScale = _cachedCam != null
                ? Mathf.Clamp(Vector3.Distance(_cachedCam.transform.position, spawnPos) / 13.5f, 0.92f, 1.85f)
                : 1.0f;
            entry.Root.transform.position = spawnPos;
            entry.Root.transform.localScale = Vector3.one * (entry.BaseScale * (isCrit ? 0.50f : 0.60f) * distScale);
            if (_cachedCam != null)
                entry.Root.transform.rotation = _cachedCam.transform.rotation;

            entry.Root.SetActive(true);
            _active.Add(entry);
        }

        private void LateUpdate()
        {
            if (_active.Count == 0) return;

            if (_cachedCam == null)
                _cachedCam = Camera.main;
            if (_mpb == null)
                _mpb = new MaterialPropertyBlock();

            float dt = Time.deltaTime;
            Quaternion camRot = _cachedCam != null ? _cachedCam.transform.rotation : Quaternion.identity;
            Vector3 camPos = _cachedCam != null ? _cachedCam.transform.position : Vector3.zero;
            bool hasCam = _cachedCam != null;

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var entry = _active[i];
                if (entry == null || entry.Root == null)
                {
                    _active.RemoveAt(i);
                    continue;
                }

                entry.Elapsed += dt;
                if (entry.Elapsed >= entry.Duration)
                {
                    entry.Root.SetActive(false);
                    _active.RemoveAt(i);
                    _pool.Push(entry);
                    continue;
                }

                float gravity = entry.IsCrit ? -2.4f : -2.2f;
                entry.Velocity.y += gravity * dt;
                entry.BasePos += entry.Velocity * dt;

                Vector3 displayPos = entry.BasePos;
                if (entry.IsCrit && entry.Elapsed < 0.10f)
                {
                    float shakeAmt = 0.06f * (1f - entry.Elapsed / 0.10f);
                    displayPos += new Vector3(
                        Random.Range(-shakeAmt, shakeAmt),
                        Random.Range(-shakeAmt, shakeAmt),
                        0f);
                }

                entry.Root.transform.position = displayPos;
                if (hasCam)
                    entry.Root.transform.rotation = camRot;

                float scale;
                if (entry.IsCrit)
                {
                    if (entry.Elapsed < 0.075f)
                        scale = Mathf.Lerp(0.50f, 1.85f, entry.Elapsed / 0.075f);
                    else if (entry.Elapsed < 0.15f)
                        scale = Mathf.Lerp(1.85f, 1.35f, (entry.Elapsed - 0.075f) / 0.075f);
                    else
                        scale = entry.BaseScale;
                }
                else
                {
                    if (entry.Elapsed < 0.065f)
                        scale = entry.BaseScale * Mathf.Lerp(0.60f, 1.24f, entry.Elapsed / 0.065f);
                    else if (entry.Elapsed < 0.13f)
                        scale = entry.BaseScale * Mathf.Lerp(1.24f, 1.00f, (entry.Elapsed - 0.065f) / 0.065f);
                    else
                        scale = entry.BaseScale;
                }

                float distScale = hasCam
                    ? Mathf.Clamp(Vector3.Distance(camPos, displayPos) / 13.5f, 0.92f, 1.85f)
                    : 1.0f;
                entry.Root.transform.localScale = Vector3.one * (scale * distScale);

                float fadeStart = entry.IsCrit ? 0.68f : 0.65f;
                float r = entry.Elapsed / entry.Duration;
                float alpha = r < fadeStart ? 1f : Mathf.Clamp01(1f - (r - fadeStart) / (1f - fadeStart));

                Color mc = entry.MainColor;
                mc.a *= alpha;
                entry.MainText.color = mc;

                Color sc = entry.ShadowColor;
                sc.a *= alpha;
                if (entry.OutlineTexts != null)
                {
                    for (int o = 0; o < entry.OutlineTexts.Length; o++)
                    {
                        if (entry.OutlineTexts[o] != null)
                            entry.OutlineTexts[o].color = sc;
                    }
                }

                if (entry.IsCrit)
                {
                    if (entry.CritIconRoot != null)
                    {
                        float iconPulse = entry.Elapsed < 0.14f
                            ? (1.0f + 0.22f * Mathf.Sin((entry.Elapsed / 0.14f) * Mathf.PI))
                            : 1.0f;
                        entry.CritIconRoot.transform.localScale = Vector3.one * iconPulse;
                        entry.CritIconRoot.transform.localRotation = entry.Elapsed < 0.14f
                            ? Quaternion.Euler(0f, 0f, Mathf.Sin(entry.Elapsed * 90f) * 8f)
                            : Quaternion.identity;

                        SetColorBlock(entry.CritIconOutlineMr, _mpb, new Color(0.12f, 0.01f, 0.01f, 0.98f * alpha));
                        SetColorBlock(entry.CritIconOuterMr, _mpb, new Color(1.0f, 0.22f, 0.06f, 0.98f * alpha));
                        SetColorBlock(entry.CritIconBoltMr, _mpb, new Color(1.0f, 0.96f, 0.38f, alpha));
                    }

                    if (entry.CritFlashTr != null && entry.CritFlashTr.gameObject.activeSelf)
                    {
                        if (entry.Elapsed <= 0.18f)
                        {
                            float fr = Mathf.Clamp01(entry.Elapsed / 0.18f);
                            float fs = Mathf.Lerp(0.60f, 1.85f, 1f - (1f - fr) * (1f - fr));
                            entry.CritFlashTr.localScale = Vector3.one * fs;
                            SetColorBlock(entry.CritFlashMr, _mpb, new Color(1.0f, 0.46f, 0.12f, 0.90f * (1f - fr * fr)));
                        }
                        else
                        {
                            entry.CritFlashTr.gameObject.SetActive(false);
                        }
                    }
                }
            }
        }

        private PopupEntry CreatePopupEntry()
        {
            var root = new GameObject("DamagePopupItem");
            root.transform.SetParent(transform, false);
            root.SetActive(false);

            var mainTm = CreatePopupTextMesh("MainText", root.transform, Vector3.zero, 64, NormalCharSize);

            Vector3[] outlineOffsets =
            {
                new Vector3(-0.055f,  0.055f, 0.030f),
                new Vector3( 0.055f,  0.055f, 0.030f),
                new Vector3(-0.055f, -0.055f, 0.030f),
                new Vector3( 0.055f, -0.055f, 0.030f)
            };
            var outlines = new TextMesh[outlineOffsets.Length];
            for (int i = 0; i < outlineOffsets.Length; i++)
                outlines[i] = CreatePopupTextMesh($"Outline_{i}", root.transform, outlineOffsets[i], 64, NormalCharSize);

            // Cụm biểu tượng Chí Mạng kiểu Liên Quân: ngôi sao nổ 8 cánh đỏ-cam viền đen + lõi tia sét vàng
            var critIconRoot = new GameObject("CritBurstIcon");
            critIconRoot.transform.SetParent(root.transform, false);
            critIconRoot.transform.localPosition = new Vector3(-1.0f, 0.02f, -0.01f);
            critIconRoot.SetActive(false);

            var outlineMr = CreateMeshObj("IconOutline", critIconRoot.transform, new Vector3(0f, 0f, 0.025f), 0.44f, _critBurstMesh, _sharedAlphaMat);
            var outerMr = CreateMeshObj("IconOuter", critIconRoot.transform, Vector3.zero, 0.37f, _critBurstMesh, _sharedAlphaMat);
            var boltMr = CreateMeshObj("IconBolt", critIconRoot.transform, new Vector3(0f, 0f, -0.015f), 0.34f, _critBoltMesh, _sharedAddMat);

            // Chớp nổ tia sáng phía sau cụm số khi vừa nhảy Chí Mạng
            var flashMr = CreateMeshObj("CritBackFlash", root.transform, new Vector3(0f, 0f, 0.048f), 0.60f, _critBurstMesh, _sharedAddMat);
            flashMr.gameObject.SetActive(false);

            return new PopupEntry
            {
                Root = root,
                MainText = mainTm,
                OutlineTexts = outlines,
                CritIconRoot = critIconRoot,
                CritIconOutlineMr = outlineMr,
                CritIconOuterMr = outerMr,
                CritIconBoltMr = boltMr,
                CritFlashTr = flashMr.transform,
                CritFlashMr = flashMr
            };
        }

        private static TextMesh CreatePopupTextMesh(string name, Transform parent, Vector3 localPos, int fontSize, float charSize)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            var tm = go.AddComponent<TextMesh>();
            if (_sharedFont != null)
                tm.font = _sharedFont;
            tm.fontSize = fontSize;
            tm.characterSize = charSize;
            tm.fontStyle = FontStyle.Bold;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;

            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            return tm;
        }

        private static MeshRenderer CreateMeshObj(string name, Transform parent, Vector3 localPos, float scale, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return mr;
        }

        private static void SetColorBlock(Renderer r, MaterialPropertyBlock mpb, Color col)
        {
            if (r == null) return;
            mpb.SetColor(BaseColorId, col);
            mpb.SetColor(ColorId, col);
            r.SetPropertyBlock(mpb);
        }

        private static void EnsureSharedPopupAssets()
        {
            if (_sharedFont == null)
                _sharedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            if (_critBurstMesh == null)
                _critBurstMesh = BuildCritBurstStarMesh();

            if (_critBoltMesh == null)
                _critBoltMesh = BuildCritBoltMesh();

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (_sharedAlphaMat == null)
                _sharedAlphaMat = CreateSharedUnlitMat(unlit, false);
            if (_sharedAddMat == null)
                _sharedAddMat = CreateSharedUnlitMat(unlit, true);
        }

        private static Mesh BuildCritBurstStarMesh()
        {
            const int points = 8;
            const int perimCount = points * 2;
            var verts = new Vector3[perimCount + 1];
            var tris = new int[perimCount * 3];

            verts[0] = Vector3.zero;
            for (int i = 0; i < perimCount; i++)
            {
                float ang = (i / (float)perimCount) * Mathf.PI * 2f + 0.14f;
                float r;
                if (i % 2 == 0)
                {
                    // Xen kẽ cánh chính dài & cánh phụ cho hiệu ứng gai nổ bạo kích sống động
                    r = (i % 4 == 0) ? 1.06f : 0.88f;
                }
                else
                {
                    r = 0.42f;
                }
                verts[1 + i] = new Vector3(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r, 0f);
            }

            int ti = 0;
            for (int i = 0; i < perimCount; i++)
            {
                int next = (i + 1) % perimCount;
                tris[ti++] = 0;
                tris[ti++] = 1 + i;
                tris[ti++] = 1 + next;
            }

            return CreateValidatedMesh("CritBurstStarMesh", verts, tris);
        }

        private static Mesh BuildCritBoltMesh()
        {
            var verts = new Vector3[]
            {
                new Vector3( 0.28f,  0.92f, 0f), // 0: Đỉnh trên
                new Vector3(-0.44f, -0.06f, 0f), // 1: Góc gãy trái
                new Vector3(-0.02f, -0.06f, 0f), // 2: Eo dưới-trái
                new Vector3(-0.28f, -0.92f, 0f), // 3: Đỉnh dưới
                new Vector3( 0.44f,  0.06f, 0f), // 4: Góc gãy phải
                new Vector3( 0.02f,  0.06f, 0f)  // 5: Eo trên-phải
            };

            var tris = new int[]
            {
                0, 1, 5,
                1, 2, 5,
                5, 2, 4,
                2, 3, 4
            };

            return CreateValidatedMesh("CritBoltMesh", verts, tris);
        }

        private static Mesh CreateValidatedMesh(string meshName, Vector3[] verts, int[] tris)
        {
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                if (float.IsNaN(v.x) || float.IsInfinity(v.x) ||
                    float.IsNaN(v.y) || float.IsInfinity(v.y) ||
                    float.IsNaN(v.z) || float.IsInfinity(v.z))
                {
                    verts[i] = Vector3.zero;
                }
            }

            var mesh = new Mesh { name = meshName };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Material CreateSharedUnlitMat(Shader shader, bool additive)
        {
            var mat = new Material(shader);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetInt("_Cull", (int)CullMode.Off);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent + (additive ? 1 : 0);
            mat.SetColor(BaseColorId, Color.white);
            mat.color = Color.white;
            return mat;
        }
    }
}
