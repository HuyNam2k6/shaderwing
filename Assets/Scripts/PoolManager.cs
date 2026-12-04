using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shaderwing
{
    /// <summary>
    /// Interface cho các component cần nhận callback khi được lấy ra hoặc trả về pool (Zero-GC).
    /// </summary>
    public interface IPoolable
    {
        void OnSpawned();
        void OnDespawned();
    }

    /// <summary>
    /// Object Pool tổng quát cho các class C# thuần (không phải GameObject/Component),
    /// tối ưu Zero-GC cho FloatingDamagePopup, dữ liệu projectile hoặc node VFX.
    /// </summary>
    public sealed class ClassPool<T> where T : class, new()
    {
        private readonly Stack<T> _pool;
        private readonly Func<T> _factory;
        private readonly Action<T> _onRent;
        private readonly Action<T> _onReturn;
        private readonly int _maxCapacity;
        private int _activeCount;

        public int ActiveCount => _activeCount;
        public int PooledCount => _pool.Count;

        public ClassPool(
            int initialCapacity = 32,
            int maxCapacity = 512,
            Func<T> factory = null,
            Action<T> onRent = null,
            Action<T> onReturn = null)
        {
            int cap = Mathf.Max(0, initialCapacity);
            _pool = new Stack<T>(cap);
            _maxCapacity = Mathf.Max(1, maxCapacity);
            _factory = factory;
            _onRent = onRent;
            _onReturn = onReturn;
        }

        /// <summary>
        /// Tạo sẵn count instance đưa vào pool để tránh spike khi runtime.
        /// </summary>
        public void Prewarm(int count)
        {
            int target = Mathf.Min(count, _maxCapacity);
            while (_pool.Count < target)
            {
                T item = _factory != null ? _factory() : new T();
                _pool.Push(item);
            }
        }

        /// <summary>
        /// Lấy một instance từ pool (hoặc tạo mới nếu pool rỗng).
        /// </summary>
        public T Rent()
        {
            T item = _pool.Count > 0
                ? _pool.Pop()
                : (_factory != null ? _factory() : new T());

            _activeCount++;
            _onRent?.Invoke(item);
            return item;
        }

        /// <summary>
        /// Trả instance về pool. Bỏ qua nếu null hoặc pool đã đạt giới hạn maxCapacity.
        /// </summary>
        public void Return(T item)
        {
            if (item == null) return;

            if (_activeCount > 0)
                _activeCount--;

            _onReturn?.Invoke(item);

            if (_pool.Count < _maxCapacity)
                _pool.Push(item);
        }

        /// <summary>
        /// Xóa toàn bộ instance đang nằm trong pool.
        /// </summary>
        public void Clear()
        {
            _pool.Clear();
            _activeCount = 0;
        }
    }

    /// <summary>
    /// Component gắn kèm trên các GameObject VFX procedural để cache sẵn MeshRenderer
    /// và MaterialPropertyBlock, tránh cấp phát bộ nhớ khi spawn/despawn liên tục.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PooledVfxInstance : MonoBehaviour, IPoolable
    {
        private MeshRenderer[] _renderers;
        private MaterialPropertyBlock[] _blocks;
        private ParticleSystem[] _particles;
        private Vector3 _initialLocalScale = Vector3.one;
        private bool _cached;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            EnsureCached();
        }

        public void EnsureCached()
        {
            if (_cached) return;
            _cached = true;
            _initialLocalScale = transform.localScale;
            _renderers = GetComponentsInChildren<MeshRenderer>(true);
            _blocks = new MaterialPropertyBlock[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                _blocks[i] = new MaterialPropertyBlock();
            }
            _particles = GetComponentsInChildren<ParticleSystem>(true);
        }

        public void ApplyVisualProperties(Color baseColor, Color emissionColor, float emissionIntensity = 1f)
        {
            EnsureCached();
            Color hdrEmission = emissionColor * Mathf.Max(0f, emissionIntensity);

            for (int i = 0; i < _renderers.Length; i++)
            {
                MeshRenderer r = _renderers[i];
                if (r == null) continue;

                MaterialPropertyBlock mpb = _blocks[i];
                mpb.SetColor(BaseColorId, baseColor);
                mpb.SetColor(ColorId, baseColor);
                mpb.SetColor(EmissionColorId, hdrEmission);
                r.SetPropertyBlock(mpb);
            }
        }

        public void ApplyFloatProperty(int propertyId, float value)
        {
            EnsureCached();
            for (int i = 0; i < _renderers.Length; i++)
            {
                MeshRenderer r = _renderers[i];
                if (r == null) continue;

                MaterialPropertyBlock mpb = _blocks[i];
                mpb.SetFloat(propertyId, value);
                r.SetPropertyBlock(mpb);
            }
        }

        public void OnSpawned()
        {
            EnsureCached();
            if (_particles != null)
            {
                for (int i = 0; i < _particles.Length; i++)
                {
                    ParticleSystem ps = _particles[i];
                    if (ps == null) continue;
                    ps.Clear(true);
                    ps.Play(true);
                }
            }
        }

        public void OnDespawned()
        {
            EnsureCached();
            transform.localScale = _initialLocalScale;

            if (_particles != null)
            {
                for (int i = 0; i < _particles.Length; i++)
                {
                    ParticleSystem ps = _particles[i];
                    if (ps == null) continue;
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }

            if (_renderers != null)
            {
                for (int i = 0; i < _renderers.Length; i++)
                {
                    MeshRenderer r = _renderers[i];
                    if (r == null) continue;
                    _blocks[i].Clear();
                    r.SetPropertyBlock(_blocks[i]);
                }
            }
        }
    }

    /// <summary>
    /// Helper chuyên biệt cho VFX cầu lửa và hạt procedural:
    /// tái sử dụng MeshRenderer + MaterialPropertyBlock và tự động hẹn giờ trả về PoolManager (Zero-GC).
    /// </summary>
    public static class PooledVfxHelper
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static MaterialPropertyBlock _sharedScratchBlock;
        private static readonly List<MeshRenderer> _rendererScratch = new List<MeshRenderer>(16);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _sharedScratchBlock = null;
            _rendererScratch.Clear();
        }

        /// <summary>
        /// Spawn VFX từ PoolManager và tự động DespawnDelayed nếu lifetime > 0.
        /// </summary>
        public static GameObject SpawnVfx(
            string poolKey,
            Vector3 position,
            Quaternion rotation,
            float lifetime,
            Func<GameObject> factory = null)
        {
            GameObject go = PoolManager.Instance.Spawn(poolKey, position, rotation, factory);
            if (go != null && lifetime > 0f)
            {
                PoolManager.Instance.DespawnDelayed(poolKey, go, lifetime);
            }
            return go;
        }

        /// <summary>
        /// Spawn VFX cầu lửa / hạt procedural, áp dụng scale và màu HDR qua MaterialPropertyBlock
        /// (không tạo Material mới), sau đó tự động trả về pool sau lifetime giây.
        /// </summary>
        public static GameObject SpawnFireballVfx(
            string poolKey,
            Vector3 position,
            Quaternion rotation,
            Color baseColor,
            Color emissionColor,
            float emissionIntensity,
            float uniformScale,
            float lifetime,
            Func<GameObject> factory = null)
        {
            GameObject go = PoolManager.Instance.Spawn(poolKey, position, rotation, factory);
            if (go == null) return null;

            if (uniformScale > 0f)
            {
                go.transform.localScale = new Vector3(uniformScale, uniformScale, uniformScale);
            }

            if (go.TryGetComponent(out PooledVfxInstance vfxInstance))
            {
                vfxInstance.ApplyVisualProperties(baseColor, emissionColor, emissionIntensity);
            }
            else
            {
                ApplyColorAndEmissionToHierarchy(go, baseColor, emissionColor, emissionIntensity);
            }

            if (lifetime > 0f)
            {
                PoolManager.Instance.DespawnDelayed(poolKey, go, lifetime);
            }

            return go;
        }

        /// <summary>
        /// Áp dụng màu và HDR Emission lên một Renderer bằng MaterialPropertyBlock tái sử dụng.
        /// </summary>
        public static void ApplyColorAndEmission(
            Renderer renderer,
            MaterialPropertyBlock mpb,
            Color baseColor,
            Color emissionColor,
            float emissionIntensity = 1f)
        {
            if (renderer == null) return;
            if (mpb == null)
            {
                _sharedScratchBlock ??= new MaterialPropertyBlock();
                mpb = _sharedScratchBlock;
            }

            mpb.SetColor(BaseColorId, baseColor);
            mpb.SetColor(ColorId, baseColor);
            mpb.SetColor(EmissionColorId, emissionColor * Mathf.Max(0f, emissionIntensity));
            renderer.SetPropertyBlock(mpb);
        }

        /// <summary>
        /// Áp dụng giá trị float bất kỳ lên Renderer bằng MaterialPropertyBlock.
        /// </summary>
        public static void ApplyFloat(Renderer renderer, MaterialPropertyBlock mpb, int propertyId, float value)
        {
            if (renderer == null) return;
            if (mpb == null)
            {
                _sharedScratchBlock ??= new MaterialPropertyBlock();
                mpb = _sharedScratchBlock;
            }

            mpb.SetFloat(propertyId, value);
            renderer.SetPropertyBlock(mpb);
        }

        /// <summary>
        /// Cấu hình MeshRenderer dùng sharedMaterial (không nhân bản Material) và tắt shadow thừa cho VFX.
        /// </summary>
        public static void ConfigureRendererForVfx(MeshRenderer renderer, Material sharedMaterial, bool castShadows = false)
        {
            if (renderer == null) return;
            if (sharedMaterial != null)
                renderer.sharedMaterial = sharedMaterial;

            renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>
        /// Tạo 1 Material URP Lit dùng chung cho factory của pool (độ nhám hợp lý, hỗ trợ HDR Emission, tránh cảm giác nhựa).
        /// </summary>
        public static Material CreateSharedVfxMaterial(
            string materialName,
            Color baseColor,
            Color emissionColor,
            float metallic = 0.05f,
            float smoothness = 0.25f)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (shader == null)
                shader = Shader.Find("Standard");

            var mat = new Material(shader)
            {
                name = string.IsNullOrEmpty(materialName) ? "SharedPooledVfxMat" : materialName
            };

            if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, baseColor);
            if (mat.HasProperty(ColorId)) mat.SetColor(ColorId, baseColor);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty(EmissionColorId))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor(EmissionColorId, emissionColor);
            }

            return mat;
        }

        private static void ApplyColorAndEmissionToHierarchy(
            GameObject root,
            Color baseColor,
            Color emissionColor,
            float emissionIntensity)
        {
            _sharedScratchBlock ??= new MaterialPropertyBlock();
            _rendererScratch.Clear();
            root.GetComponentsInChildren(true, _rendererScratch);

            Color hdrEmission = emissionColor * Mathf.Max(0f, emissionIntensity);
            for (int i = 0; i < _rendererScratch.Count; i++)
            {
                MeshRenderer r = _rendererScratch[i];
                if (r == null) continue;
                _sharedScratchBlock.Clear();
                _sharedScratchBlock.SetColor(BaseColorId, baseColor);
                _sharedScratchBlock.SetColor(ColorId, baseColor);
                _sharedScratchBlock.SetColor(EmissionColorId, hdrEmission);
                r.SetPropertyBlock(_sharedScratchBlock);
            }

            _rendererScratch.Clear();
        }
    }

    /// <summary>
    /// Quản lý Object Pool tập trung cho GameObject / VFX (Zero-GC trong Spawn, Despawn và Update).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PoolManager : MonoBehaviour
    {
        private sealed class PoolBucket
        {
            public readonly int KeyHash;
            public readonly Stack<GameObject> Inactive = new Stack<GameObject>(32);
            public Func<GameObject> Factory;
            public int ActiveCount;

            public PoolBucket(int keyHash, Func<GameObject> factory)
            {
                KeyHash = keyHash;
                Factory = factory;
            }
        }

        private struct DelayedDespawnEntry
        {
            public int PoolKeyHash;
            public int InstanceId;
            public GameObject Target;
            public float RemainingSeconds;
        }

        private static PoolManager _instance;
        private static bool _isQuitting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticPoolManager()
        {
            _instance = null;
            _isQuitting = false;
        }

        public static bool HasInstance => _instance != null && !_isQuitting;

        public static PoolManager Instance
        {
            get
            {
                if (_isQuitting) return null;

                if (_instance == null)
                {
                    var go = new GameObject("__PoolManager");
                    DontDestroyOnLoad(go);
                    _instance = go.AddComponent<PoolManager>();
                }
                return _instance;
            }
        }

        private readonly Dictionary<int, PoolBucket> _buckets = new Dictionary<int, PoolBucket>(32);
        private readonly Dictionary<int, int> _activeInstanceToPool = new Dictionary<int, int>(256);
        private readonly List<DelayedDespawnEntry> _delayedDespawns = new List<DelayedDespawnEntry>(64);
        private readonly List<IPoolable> _poolableScratch = new List<IPoolable>(16);

        private Transform _poolRoot;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            if (transform.parent == null)
                DontDestroyOnLoad(gameObject);

            _poolRoot = transform;
        }

        private void OnApplicationQuit()
        {
            _isQuitting = true;
        }

        private void OnDestroy()
        {
            _buckets.Clear();
            _activeInstanceToPool.Clear();
            _delayedDespawns.Clear();
            _poolableScratch.Clear();

            if (_instance == this)
                _instance = null;
        }

        private void Update()
        {
            int count = _delayedDespawns.Count;
            if (count == 0) return;

            float dt = Time.deltaTime;
            for (int i = count - 1; i >= 0; i--)
            {
                DelayedDespawnEntry entry = _delayedDespawns[i];
                entry.RemainingSeconds -= dt;

                if (entry.RemainingSeconds <= 0f)
                {
                    int lastIndex = _delayedDespawns.Count - 1;
                    _delayedDespawns[i] = _delayedDespawns[lastIndex];
                    _delayedDespawns.RemoveAt(lastIndex);

                    if (entry.Target != null)
                    {
                        DespawnInternal(entry.PoolKeyHash, entry.Target);
                    }
                }
                else
                {
                    _delayedDespawns[i] = entry;
                }
            }
        }

        /// <summary>
        /// Tính hash 32-bit FNV-1a ổn định, không cấp phát bộ nhớ cho poolKey.
        /// </summary>
        public static int ComputePoolKeyHash(string poolKey)
        {
            if (string.IsNullOrEmpty(poolKey)) return 0;

            unchecked
            {
                const uint fnvOffsetBasis = 2166136261u;
                const uint fnvPrime = 16777619u;
                uint hash = fnvOffsetBasis;
                for (int i = 0; i < poolKey.Length; i++)
                {
                    hash ^= poolKey[i];
                    hash *= fnvPrime;
                }
                return (int)hash;
            }
        }

        /// <summary>
        /// Tạo sẵn count GameObject cho poolKey để tránh giật khung hình khi spawn lần đầu.
        /// </summary>
        public void Prewarm(string poolKey, Func<GameObject> factory, int count)
        {
            if (string.IsNullOrEmpty(poolKey) || factory == null || count <= 0) return;

            int keyHash = ComputePoolKeyHash(poolKey);
            PoolBucket bucket = GetOrCreateBucket(keyHash, factory);

            while (bucket.Inactive.Count < count)
            {
                GameObject obj = factory();
                if (obj == null) break;

                obj.SetActive(false);
                if (_poolRoot != null)
                    obj.transform.SetParent(_poolRoot, false);

                bucket.Inactive.Push(obj);
            }
        }

        /// <summary>
        /// Lấy GameObject từ pool theo poolKey tại vị trí và góc xoay chỉ định.
        /// </summary>
        public GameObject Spawn(string poolKey, Vector3 position, Quaternion rotation, Func<GameObject> factory = null)
        {
            if (string.IsNullOrEmpty(poolKey)) return null;

            int keyHash = ComputePoolKeyHash(poolKey);
            PoolBucket bucket = GetOrCreateBucket(keyHash, factory);

            GameObject obj = null;
            while (bucket.Inactive.Count > 0)
            {
                GameObject candidate = bucket.Inactive.Pop();
                if (candidate != null)
                {
                    obj = candidate;
                    break;
                }
            }

            if (obj == null)
            {
                Func<GameObject> activeFactory = factory ?? bucket.Factory;
                if (activeFactory == null) return null;

                obj = activeFactory();
                if (obj == null) return null;
            }

            Transform tr = obj.transform;
            if (tr.parent == _poolRoot)
                tr.SetParent(null, false);

            tr.SetPositionAndRotation(position, rotation);
            obj.SetActive(true);

            int instanceId = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
            _activeInstanceToPool[instanceId] = keyHash;
            bucket.ActiveCount++;

            NotifyPoolables(obj, spawned: true);
            return obj;
        }

        /// <summary>
        /// Trả GameObject về pool ngay lập tức (Zero-GC, chống double-despawn).
        /// </summary>
        public void Despawn(string poolKey, GameObject obj)
        {
            if (obj == null || string.IsNullOrEmpty(poolKey)) return;

            int keyHash = ComputePoolKeyHash(poolKey);
            CancelDelayedDespawn(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj));
            DespawnInternal(keyHash, obj);
        }

        /// <summary>
        /// Trả GameObject về pool mà không cần truyền lại poolKey (tra cứu qua instanceID).
        /// </summary>
        public void Despawn(GameObject obj)
        {
            if (obj == null) return;

            int instanceId = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
            CancelDelayedDespawn(instanceId);

            if (_activeInstanceToPool.TryGetValue(instanceId, out int keyHash))
            {
                DespawnInternal(keyHash, obj);
            }
            else
            {
                obj.SetActive(false);
            }
        }

        /// <summary>
        /// Hẹn giờ trả GameObject về pool trong Update() (không tạo Coroutine, Zero-GC).
        /// </summary>
        public void DespawnDelayed(string poolKey, GameObject obj, float delaySeconds)
        {
            if (obj == null || string.IsNullOrEmpty(poolKey)) return;

            if (delaySeconds <= 0f)
            {
                Despawn(poolKey, obj);
                return;
            }

            int keyHash = ComputePoolKeyHash(poolKey);
            int instanceId = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);

            // Cập nhật nếu đã có timer cho object này để tránh trùng lặp
            for (int i = 0; i < _delayedDespawns.Count; i++)
            {
                DelayedDespawnEntry existing = _delayedDespawns[i];
                if (existing.InstanceId == instanceId)
                {
                    existing.PoolKeyHash = keyHash;
                    existing.Target = obj;
                    existing.RemainingSeconds = delaySeconds;
                    _delayedDespawns[i] = existing;
                    return;
                }
            }

            _delayedDespawns.Add(new DelayedDespawnEntry
            {
                PoolKeyHash = keyHash,
                InstanceId = instanceId,
                Target = obj,
                RemainingSeconds = delaySeconds
            });
        }

        /// <summary>
        /// Lấy thống kê số lượng object đang active và đang nằm chờ trong pool.
        /// </summary>
        public void GetPoolStats(string poolKey, out int active, out int pooled)
        {
            if (string.IsNullOrEmpty(poolKey))
            {
                active = 0;
                pooled = 0;
                return;
            }

            int keyHash = ComputePoolKeyHash(poolKey);
            if (_buckets.TryGetValue(keyHash, out PoolBucket bucket))
            {
                active = bucket.ActiveCount;
                pooled = bucket.Inactive.Count;
            }
            else
            {
                active = 0;
                pooled = 0;
            }
        }

        /// <summary>
        /// Xóa và hủy toàn bộ GameObject đang chờ trong một pool cụ thể.
        /// </summary>
        public void ClearPool(string poolKey)
        {
            if (string.IsNullOrEmpty(poolKey)) return;

            int keyHash = ComputePoolKeyHash(poolKey);
            if (!_buckets.TryGetValue(keyHash, out PoolBucket bucket)) return;

            while (bucket.Inactive.Count > 0)
            {
                GameObject obj = bucket.Inactive.Pop();
                if (obj != null)
                    Destroy(obj);
            }

            bucket.ActiveCount = 0;
        }

        /// <summary>
        /// Xóa toàn bộ các pool và hủy các GameObject đang chờ.
        /// </summary>
        public void ClearAllPools()
        {
            foreach (KeyValuePair<int, PoolBucket> kvp in _buckets)
            {
                PoolBucket bucket = kvp.Value;
                while (bucket.Inactive.Count > 0)
                {
                    GameObject obj = bucket.Inactive.Pop();
                    if (obj != null)
                        Destroy(obj);
                }
                bucket.ActiveCount = 0;
            }

            _buckets.Clear();
            _activeInstanceToPool.Clear();
            _delayedDespawns.Clear();
        }

        private PoolBucket GetOrCreateBucket(int keyHash, Func<GameObject> factory)
        {
            if (!_buckets.TryGetValue(keyHash, out PoolBucket bucket))
            {
                bucket = new PoolBucket(keyHash, factory);
                _buckets.Add(keyHash, bucket);
            }
            else if (factory != null && bucket.Factory == null)
            {
                bucket.Factory = factory;
            }

            return bucket;
        }

        private void DespawnInternal(int keyHash, GameObject obj)
        {
            if (obj == null) return;

            int instanceId = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
            if (!_activeInstanceToPool.Remove(instanceId))
            {
                // Đã despawn trước đó hoặc không thuộc quản lý active của pool
                if (obj.activeSelf)
                    obj.SetActive(false);
                return;
            }

            if (_buckets.TryGetValue(keyHash, out PoolBucket bucket))
            {
                if (bucket.ActiveCount > 0)
                    bucket.ActiveCount--;

                NotifyPoolables(obj, spawned: false);

                obj.SetActive(false);
                if (_poolRoot != null)
                    obj.transform.SetParent(_poolRoot, false);

                bucket.Inactive.Push(obj);
            }
            else
            {
                NotifyPoolables(obj, spawned: false);
                obj.SetActive(false);
            }
        }

        private void CancelDelayedDespawn(int instanceId)
        {
            for (int i = _delayedDespawns.Count - 1; i >= 0; i--)
            {
                if (_delayedDespawns[i].InstanceId == instanceId)
                {
                    int lastIndex = _delayedDespawns.Count - 1;
                    _delayedDespawns[i] = _delayedDespawns[lastIndex];
                    _delayedDespawns.RemoveAt(lastIndex);
                    return;
                }
            }
        }

        private void NotifyPoolables(GameObject obj, bool spawned)
        {
            _poolableScratch.Clear();
            obj.GetComponentsInChildren(true, _poolableScratch);

            for (int i = 0; i < _poolableScratch.Count; i++)
            {
                IPoolable poolable = _poolableScratch[i];
                if (poolable == null) continue;

                if (spawned)
                    poolable.OnSpawned();
                else
                    poolable.OnDespawned();
            }

            _poolableScratch.Clear();
        }
    }
}
