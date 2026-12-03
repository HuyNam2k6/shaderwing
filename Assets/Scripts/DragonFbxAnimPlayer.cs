using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Shaderwing
{
    /// <summary>
    /// Bộ nạp & phát Animation FBX chuẩn xác cho Boss Rồng và 2 Model Chiêu Thức:
    /// - Tự động ẩn toàn bộ các khối hộp phụ trợ (hitbox, ob_hitbox*, ob_heetbox*, mount) xuất từ Blockbench/ModelEngine.
    /// - Tự động đo vị trí xương đầu (h_head / neck) so với xương đuôi (tail) để xoay đầu Rồng hướng chuẩn 100% theo +Z!
    /// - Ưu tiên chạy Legacy Animation gốc (0 PlayableGraph) và tự giải phóng PlayableGraph trong cả OnDisable / Application.quitting
    ///   để không bao giờ báo cảnh báo "PlayableGraph was not destroyed" ngay cả khi Boss ẩn ban ngày.
    /// </summary>
    public class DragonFbxAnimPlayer : MonoBehaviour
    {
        private static readonly List<DragonFbxAnimPlayer> ActivePlayers = new List<DragonFbxAnimPlayer>();
        private static bool _quitHookRegistered;

        private readonly Dictionary<string, AnimationClip> _clips = new Dictionary<string, AnimationClip>();
        private string _resourcePath = "";
        private PlayableGraph _graph;
        private AnimationMixerPlayable _mixer;
        private AnimationClipPlayable _curPlayable;
        private AnimationClipPlayable _prevPlayable;
        private bool _graphValid;
        private bool _useLegacy;
        private Animation _legacyAnim;

        private string _currentClipName = "";
        private bool _currentLoop = true;
        private float _blendTimer = 1f;
        private float _blendDuration = 0.15f;
        private float _curClipTime;
        private float _curClipLength = 1f;

        public string CurrentClipName => _currentClipName;
        public bool HasAnyClip => _clips.Count > 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            DestroyAllActiveGraphs();
            ActivePlayers.Clear();
            _quitHookRegistered = false;
        }

        private static void EnsureQuitHook()
        {
            if (_quitHookRegistered) return;
            _quitHookRegistered = true;
            Application.quitting += DestroyAllActiveGraphs;
        }

        private static void DestroyAllActiveGraphs()
        {
            for (int i = ActivePlayers.Count - 1; i >= 0; i--)
            {
                if (ActivePlayers[i] != null)
                    ActivePlayers[i].ReleaseGraph();
            }
        }

        public static GameObject SpawnFbxModel(
            string fbxResourcePath,
            string textureResourcePath,
            Transform parent,
            float uniformScale,
            bool enableAlphaClip,
            Color? emissionTint,
            out DragonFbxAnimPlayer animPlayer,
            bool autoAlignHeadForward = false)
        {
            EnsureQuitHook();
            animPlayer = null;
            GameObject prefab = Resources.Load<GameObject>(fbxResourcePath);
            if (prefab == null) return null;

            // Khi cần căn hướng đầu về +Z: tạo Pivot cha bọc ngoài inst!
            // RẤT QUAN TRỌNG: Trong ecdragonearthboss.fbx, bone2 là root duy nhất (preserveHierarchy: 0) nên Unity gắn Animation
            // trực tiếp lên inst và mỗi frame AnimationCurve của bone2 sẽ GHI ĐÈ inst.localRotation về (0,0,0)!
            // Đặt góc xoay 180° lên alignPivot (cha của inst) đảm bảo Animation KHÔNG BAO GIỜ ghi đè làm Rồng quay ngược đuôi!
            Transform spawnParent = parent;
            Transform alignPivot = null;
            if (autoAlignHeadForward && parent != null)
            {
                var pivotGo = new GameObject(prefab.name + "_AlignPivot");
                pivotGo.hideFlags = HideFlags.DontSave;
                pivotGo.transform.SetParent(parent, false);
                pivotGo.transform.localPosition = Vector3.zero;
                pivotGo.transform.localRotation = Quaternion.identity;
                pivotGo.transform.localScale = Vector3.one;
                alignPivot = pivotGo.transform;
                spawnParent = alignPivot;
            }

            GameObject inst = Instantiate(prefab, spawnParent, false);
            inst.name = prefab.name + "_Runtime";
            inst.hideFlags = HideFlags.DontSave;
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one * (uniformScale > 0.001f ? uniformScale : 1f);

            // Gỡ mọi collider thừa từ FBX
            var cols = inst.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++) Destroy(cols[i]);

            // Tự động căn hướng đầu Rồng (h_head / h_mouth) nhìn thẳng về +Z của parent thông qua alignPivot!
            if (autoAlignHeadForward && parent != null && alignPivot != null)
            {
                AlignDragonHeadForward(alignPivot, inst.transform, parent);
            }

            // Gắn vật liệu URP/Lit chuẩn texture PNG (cả _BaseMap lẫn _EmissionMap dịu + Render 2 mặt)
            Texture2D tex = !string.IsNullOrEmpty(textureResourcePath) ? Resources.Load<Texture2D>(textureResourcePath) : null;
            if (tex != null)
            {
                tex.filterMode = FilterMode.Point;
            }

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = new Material(urpLit);
            mat.hideFlags = HideFlags.DontSave;
            if (tex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
                if (mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap", tex);
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.08f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.28f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);

            if (enableAlphaClip)
            {
                if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 1f);
                if (mat.HasProperty("_Cutoff")) mat.SetFloat("_Cutoff", 0.35f);
                mat.EnableKeyword("_ALPHATEST_ON");
            }
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emissionTint ?? new Color(0.28f, 0.26f, 0.25f));
            }

            // Ẩn toàn bộ Renderer của các khối phụ trợ tàng hình (hitbox, ob_hitbox*, ob_heetbox*, mount)
            var renderers = inst.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (IsHelperHitboxNode(renderers[i].transform, inst.transform))
                {
                    renderers[i].enabled = false;
                    continue;
                }

                int slotCount = Mathf.Max(1, renderers[i].sharedMaterials.Length);
                var mats = new Material[slotCount];
                for (int m = 0; m < slotCount; m++) mats[m] = mat;
                renderers[i].sharedMaterials = mats;
                renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                renderers[i].receiveShadows = true;
            }

            // Tự động vá đoạn thân đuôi bị thiếu trong file FBX gốc (khoảng trống giữa tail/cube_7 -> tail2 -> tail3/cube_8)
            if (autoAlignHeadForward)
            {
                RepairMissingDragonTailSegments(inst.transform, mat);
            }

            animPlayer = inst.AddComponent<DragonFbxAnimPlayer>();
            if (!ActivePlayers.Contains(animPlayer)) ActivePlayers.Add(animPlayer);
            animPlayer.Initialize(fbxResourcePath);
            return inst;
        }

        private static bool IsHelperHitboxNode(Transform tr, Transform stopRoot)
        {
            Transform cur = tr;
            while (cur != null && cur != stopRoot)
            {
                string n = cur.name.ToLowerInvariant();
                if (n.Contains("hitbox") || n.Contains("heetbox") || n == "mount" || n.StartsWith("ob_h"))
                    return true;
                cur = cur.parent;
            }
            return false;
        }

        private static void AlignDragonHeadForward(Transform alignPivot, Transform modelRoot, Transform parent)
        {
            Transform headTr = null;
            Transform tailTr = null;
            var all = modelRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                string n = all[i].name.ToLowerInvariant();
                if (n == "h_head" || n == "h_mouth" || (headTr == null && n.StartsWith("neck")))
                    headTr = all[i];
                if (n == "tail4" || n == "tail3" || (tailTr == null && n == "tail"))
                    tailTr = all[i];
            }

            if (headTr != null && tailTr != null)
            {
                Vector3 localHead = parent.InverseTransformPoint(headTr.position);
                Vector3 localTail = parent.InverseTransformPoint(tailTr.position);
                Vector3 dir = localHead - localTail;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.001f)
                {
                    float currentYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                    // Đưa về bội số 90 độ gần nhất (Blockbench luôn xuất theo trục 0 / 90 / 180 / -90)
                    float snappedOffset = -Mathf.Round(currentYaw / 90f) * 90f;
                    alignPivot.localRotation = Quaternion.Euler(0f, snappedOffset, 0f);

                    // Kiểm chứng lại hướng đầu sau khi xoay: đảm bảo tuyệt đối đầu Rồng luôn hướng về +Z của parent
                    Vector3 verifyDir = parent.InverseTransformPoint(headTr.position) - parent.InverseTransformPoint(tailTr.position);
                    verifyDir.y = 0f;
                    if (verifyDir.z < 0f)
                        alignPivot.localRotation = Quaternion.Euler(0f, snappedOffset + 180f, 0f);
                    return;
                }
            }

            // Mặc định Blockbench xuất mặt trước hướng -Z -> xoay 180 độ trên alignPivot
            alignPivot.localRotation = Quaternion.Euler(0f, 180f, 0f);
        }

        /// <summary>
        /// Trong file FBX gốc ecdragonearthboss.fbx, xương tail2 không có khối thân nối giữa tail/cube_7 và tail3/cube_8
        /// (chỉ có các vảy gai lơ lửng). Hàm này ghép thêm 2 đoạn thân đuôi nối khít trực tiếp vào xương tail và tail2
        /// bằng đúng mesh vảy đuôi gốc (cube_8) và vật liệu dragonearthmored.png để đuôi liền mạch & uốn lượn tự nhiên.
        /// </summary>
        private static void RepairMissingDragonTailSegments(Transform modelRoot, Material mat)
        {
            Transform tail1 = null, tail2 = null, tail3 = null;
            MeshFilter cube7Mf = null, cube8Mf = null;

            var all = modelRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                string n = all[i].name.ToLowerInvariant();
                if (n == "tail") tail1 = all[i];
                else if (n == "tail2") tail2 = all[i];
                else if (n == "tail3") tail3 = all[i];
                else if (n == "cube_7") cube7Mf = all[i].GetComponent<MeshFilter>();
                else if (n == "cube_8") cube8Mf = all[i].GetComponent<MeshFilter>();
            }

            if (tail1 == null || tail2 == null || tail3 == null || cube8Mf == null || cube8Mf.sharedMesh == null)
                return;

            Mesh srcMesh = cube8Mf.sharedMesh;
            Bounds mb = srcMesh.bounds;
            if (mb.size.z < 0.001f || mb.size.x < 0.001f || mb.size.y < 0.001f)
                return;

            // Đo kích thước tiết diện thực tế của cube_7 (đầu đuôi) và cube_8 (đuôi sau) để chuyển tiếp thon mượt
            float w1 = cube7Mf != null && cube7Mf.sharedMesh != null ? cube7Mf.sharedMesh.bounds.size.x : mb.size.x * 2.4f;
            float h1 = cube7Mf != null && cube7Mf.sharedMesh != null ? cube7Mf.sharedMesh.bounds.size.y : mb.size.y * 1.9f;
            float w3 = mb.size.x;
            float h3 = mb.size.y;
            float wMid = Mathf.Lerp(w1, w3, 0.48f);
            float hMid = Mathf.Lerp(h1, h3, 0.48f);

            // Đoạn nối 1 (gắn vào xương tail): nối từ cuối cube_7 tới khớp tail2
            Vector3 c7EndLocal = Vector3.zero;
            if (cube7Mf != null && cube7Mf.sharedMesh != null)
            {
                Bounds b7 = cube7Mf.sharedMesh.bounds;
                c7EndLocal = cube7Mf.transform.localPosition + new Vector3(b7.center.x, b7.center.y, b7.max.z - b7.size.z * 0.08f);
            }
            Vector3 t2InT1 = tail2.localPosition;
            CreateTailBridgeSegment("TailBridge_1", tail1, srcMesh, mat, c7EndLocal, t2InT1, w1 * 0.86f, h1 * 0.86f);

            // Đoạn nối 2 (gắn vào xương tail2): nối từ khớp tail2 tới khớp tail3/cube_8
            Vector3 t3InT2 = tail3.localPosition;
            CreateTailBridgeSegment("TailBridge_2", tail2, srcMesh, mat, Vector3.zero, t3InT2, wMid, hMid);
        }

        private static void CreateTailBridgeSegment(
            string name,
            Transform parentBone,
            Mesh srcMesh,
            Material mat,
            Vector3 localStart,
            Vector3 localEnd,
            float targetWidth,
            float targetHeight)
        {
            Vector3 span = localEnd - localStart;
            float len = span.magnitude;
            if (len < 0.05f) return;

            Bounds mb = srcMesh.bounds;
            float sx = targetWidth / Mathf.Max(0.001f, mb.size.x);
            float sy = targetHeight / Mathf.Max(0.001f, mb.size.y);
            // Kéo dài thêm 8% để hai đầu ăn khớp vào nhau không bao giờ hở khe khi vẫy đuôi mạnh
            float sz = (len * 1.08f) / Mathf.Max(0.001f, mb.size.z);

            var go = new GameObject(name);
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(parentBone, false);

            Quaternion rot = Quaternion.LookRotation(span.normalized, Vector3.up);
            go.transform.localRotation = rot;
            go.transform.localScale = new Vector3(sx, sy, sz);

            // Căn sao cho tâm của mesh nằm đúng trung điểm (localStart -> localEnd)
            Vector3 mid = (localStart + localEnd) * 0.5f;
            Vector3 scaledCenter = Vector3.Scale(mb.center, go.transform.localScale);
            go.transform.localPosition = mid - (rot * scaledCenter);

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = srcMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;
        }

        public void Initialize(string fbxResourcePath)
        {
            _resourcePath = fbxResourcePath;
            _clips.Clear();
            bool anyLegacy = false;

            // 1. Lấy clip có sẵn trong component Animation (nếu FBX import chế độ Legacy)
            _legacyAnim = GetComponent<Animation>();
            if (_legacyAnim == null) _legacyAnim = GetComponentInChildren<Animation>();
            if (_legacyAnim != null)
            {
                foreach (AnimationState st in _legacyAnim)
                {
                    if (st == null || st.clip == null) continue;
                    string k = NormalizeClipName(st.name);
                    if (string.IsNullOrEmpty(k) || k.StartsWith("__preview")) continue;
                    _clips[k] = st.clip;
                    anyLegacy = true;
                }
            }

            // 2. Quét thêm toàn bộ sub-asset AnimationClip trong Resources
            AnimationClip[] allClips = Resources.LoadAll<AnimationClip>(fbxResourcePath);
            if (allClips != null)
            {
                for (int i = 0; i < allClips.Length; i++)
                {
                    var clip = allClips[i];
                    if (clip == null) continue;
                    string key = NormalizeClipName(clip.name);
                    if (string.IsNullOrEmpty(key) || key.StartsWith("__preview")) continue;
                    _clips[key] = clip;
                    if (clip.legacy) anyLegacy = true;
                }
            }

            if (_clips.Count == 0) return;

            if (anyLegacy)
            {
                _useLegacy = true;
                if (_legacyAnim == null) _legacyAnim = gameObject.AddComponent<Animation>();
                _legacyAnim.cullingType = AnimationCullingType.AlwaysAnimate;
                foreach (var kv in _clips)
                {
                    if (_legacyAnim.GetClip(kv.Key) == null)
                        _legacyAnim.AddClip(kv.Value, kv.Key);
                }
                return;
            }

            if (gameObject.activeInHierarchy)
                EnsurePlayableGraphCreated();
        }

        private void EnsurePlayableGraphCreated()
        {
            if (_useLegacy || _graphValid || _clips.Count == 0) return;

            Animator animator = GetComponent<Animator>();
            if (animator == null) animator = gameObject.AddComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            _graph = PlayableGraph.Create(gameObject.name + "_Graph");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            _mixer = AnimationMixerPlayable.Create(_graph, 2);
            var output = AnimationPlayableOutput.Create(_graph, "Animation", animator);
            output.SetSourcePlayable(_mixer);
            _graph.Play();
            _graphValid = true;
        }

        public void ReleaseGraph()
        {
            if (_graphValid)
            {
                if (_graph.IsValid()) _graph.Destroy();
                _graphValid = false;
                _curPlayable = default;
                _prevPlayable = default;
            }
        }

        private void OnEnable()
        {
            if (!ActivePlayers.Contains(this)) ActivePlayers.Add(this);
            if (!_useLegacy && !_graphValid && _clips.Count > 0)
            {
                EnsurePlayableGraphCreated();
                if (!string.IsNullOrEmpty(_currentClipName))
                {
                    string resume = _currentClipName;
                    _currentClipName = "";
                    Play(resume, _currentLoop, 0.05f, 1f);
                }
            }
        }

        private void OnDisable()
        {
            // Giải phóng ngay khi Boss bị ẩn (_bodyRoot.SetActive(false)) để không bao giờ rò rỉ PlayableGraph!
            ReleaseGraph();
        }

        private void OnDestroy()
        {
            ReleaseGraph();
            ActivePlayers.Remove(this);
        }

        public float Play(string clipName, bool loop = true, float fadeSec = 0.16f, float speed = 1f)
        {
            string key = NormalizeClipName(clipName);
            if (!_clips.TryGetValue(key, out AnimationClip clip))
            {
                foreach (var kv in _clips)
                {
                    if (kv.Key.EndsWith(key) || kv.Key.Contains(key))
                    {
                        clip = kv.Value;
                        key = kv.Key;
                        break;
                    }
                }
            }
            if (clip == null) return 0.6f;

            if (loop && _currentLoop && _currentClipName == key)
                return Mathf.Max(0.1f, clip.length / Mathf.Max(0.1f, speed));

            _currentClipName = key;
            _currentLoop = loop;
            _curClipTime = 0f;
            _curClipLength = Mathf.Max(0.1f, clip.length);

            if (_useLegacy && _legacyAnim != null)
            {
                var st = _legacyAnim[key];
                if (st != null)
                {
                    st.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;
                    st.speed = speed;
                }
                _legacyAnim.CrossFade(key, fadeSec);
                return _curClipLength / Mathf.Max(0.1f, speed);
            }

            if (gameObject.activeInHierarchy && !_graphValid)
                EnsurePlayableGraphCreated();
            if (!_graphValid) return _curClipLength;

            if (_prevPlayable.IsValid())
            {
                _graph.Disconnect(_mixer, 1);
                _prevPlayable.Destroy();
            }
            if (_curPlayable.IsValid())
            {
                _graph.Disconnect(_mixer, 0);
                _prevPlayable = _curPlayable;
                _graph.Connect(_prevPlayable, 0, _mixer, 1);
            }

            _curPlayable = AnimationClipPlayable.Create(_graph, clip);
            _curPlayable.SetSpeed(speed);
            _curPlayable.SetTime(0.0);
            _graph.Connect(_curPlayable, 0, _mixer, 0);

            if (_prevPlayable.IsValid() && fadeSec > 0.01f)
            {
                _blendDuration = fadeSec;
                _blendTimer = 0f;
                _mixer.SetInputWeight(0, 0f);
                _mixer.SetInputWeight(1, 1f);
            }
            else
            {
                _blendTimer = 1f;
                _mixer.SetInputWeight(0, 1f);
                _mixer.SetInputWeight(1, 0f);
            }

            return _curClipLength / Mathf.Max(0.1f, speed);
        }

        private void Update()
        {
            if (!_graphValid) return;

            if (_blendTimer < 1f)
            {
                _blendTimer += Time.deltaTime / Mathf.Max(0.01f, _blendDuration);
                float w = Mathf.Clamp01(_blendTimer);
                _mixer.SetInputWeight(0, w);
                _mixer.SetInputWeight(1, 1f - w);
                if (w >= 1f && _prevPlayable.IsValid())
                {
                    _graph.Disconnect(_mixer, 1);
                    _prevPlayable.Destroy();
                }
            }

            if (_curPlayable.IsValid())
            {
                float spd = (float)_curPlayable.GetSpeed();
                _curClipTime += Time.deltaTime * spd;
                if (_currentLoop)
                {
                    if (_curClipTime >= _curClipLength)
                    {
                        _curClipTime %= _curClipLength;
                        _curPlayable.SetTime(_curClipTime);
                    }
                }
                else if (_curClipTime >= _curClipLength)
                {
                    _curPlayable.SetTime(_curClipLength);
                }
            }
        }

        private static string NormalizeClipName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim().ToLowerInvariant();
            int pipe = s.LastIndexOf('|');
            if (pipe >= 0 && pipe < s.Length - 1) s = s.Substring(pipe + 1);
            return s;
        }
    }
}
