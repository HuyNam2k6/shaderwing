using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Shaderwing.Procedural;

namespace Shaderwing
{
    /// <summary>
    /// Hệ thống VFX 3D đa lớp (100% Procedural Mesh + PBR + Additive Shader) cho 3 Chiêu Thứ 3:
    /// - Kiếm Thánh (1A): THIÊN KIẾM GIÁNG THẾ (Kiếm trận Bát Quái + Cự Kiếm 22m rơi từ trời + 12 Tiểu Kiếm cắm vòng tròn)
    /// - Long Tộc   (2B): HỎA LONG THIÊN VẪN (Long Ấn Thiên Không + 4 Thiên Thạch Hỏa Long + 1 Đại Long Châu nổ dung nham)
    /// - Tu La      (3A): TU LA ĐỊA NGỤC TRẢO (Ma Trận Hắc Hỏa + 6 Xiềng Xích trói chân + Song Thủ Quỷ Thần khổng lồ vỗ sập nổ Huyết Lôi)
    /// </summary>
    public class ThirdSkillVfxSystem : MonoBehaviour
    {
        private static Mesh _ringMesh;
        private static Mesh _octagramMesh;
        private static Mesh _helixMesh;
        private static Mesh _bladeMesh;
        private static Mesh _meteorMesh;
        private static Mesh _shardMesh;
        private static Mesh _boltMesh;
        private static Mesh _curvedTalonMesh;

        private static Shader _litShader;
        private static Shader _unlitShader;

        // Vòng tâm ngắm 3D trên mặt đất khi kéo Joystick Skill 3 hoặc giữ phím ';' + rê chuột
        private GameObject _reticleRoot;
        private Transform _reticleOuter;
        private Transform _reticleOcta;
        private Transform _reticleDisc;
        private Transform _reticlePin;
        private Material _reticleRingMat;
        private Material _reticleDiscMat;

        private void OnDestroy()
        {
            if (_reticleRoot != null) Destroy(_reticleRoot);
            if (_reticleRingMat != null) Destroy(_reticleRingMat);
            if (_reticleDiscMat != null) Destroy(_reticleDiscMat);
        }

        public void UpdateTargetReticle(bool active, Vector3 worldPos, Color col, float radius = 8.5f)
        {
            if (!active)
            {
                if (_reticleRoot != null && _reticleRoot.activeSelf)
                    _reticleRoot.SetActive(false);
                return;
            }

            EnsureAssets();
            if (_reticleRoot == null)
            {
                _reticleRoot = new GameObject("ThirdSkill_TargetReticle");
                _reticleRingMat = CreateAdditiveMat(col, 3160);
                _reticleDiscMat = CreateAlphaMat(new Color(col.r, col.g, col.b, 0.22f), 3080);

                _reticleOuter = SpawnMeshPart("ReticleOuter", _reticleRoot.transform, _ringMesh, _reticleRingMat, new Vector3(0f, 0.20f, 0f), Quaternion.identity, Vector3.one * radius).transform;
                _reticleOcta = SpawnMeshPart("ReticleOcta", _reticleRoot.transform, _octagramMesh, _reticleRingMat, new Vector3(0f, 0.23f, 0f), Quaternion.identity, Vector3.one * (radius * 0.88f)).transform;
                _reticleDisc = SpawnPrimitivePart("ReticleDisc", _reticleRoot.transform, PrimitiveType.Cylinder, _reticleDiscMat, new Vector3(0f, 0.14f, 0f), Quaternion.identity, new Vector3(radius * 1.95f, 0.03f, radius * 1.95f)).transform;
                _reticlePin = SpawnPrimitivePart("ReticlePin", _reticleRoot.transform, PrimitiveType.Cylinder, _reticleRingMat, new Vector3(0f, 2.2f, 0f), Quaternion.identity, new Vector3(0.22f, 2.2f, 0.22f)).transform;
            }

            if (!_reticleRoot.activeSelf) _reticleRoot.SetActive(true);
            _reticleRoot.transform.position = worldPos;
            _reticleOuter.localScale = Vector3.one * radius;
            _reticleOcta.localScale = Vector3.one * (radius * 0.88f);
            _reticleDisc.localScale = new Vector3(radius * 1.95f, 0.03f, radius * 1.95f);

            float pulse = 0.86f + 0.14f * Mathf.Sin(Time.time * 8f);
            SetMatColor(_reticleRingMat, new Color(col.r, col.g, col.b, 0.94f * pulse));
            SetMatColor(_reticleDiscMat, new Color(col.r, col.g, col.b, 0.20f * pulse));

            _reticleOuter.Rotate(0f, 75f * Time.deltaTime, 0f);
            _reticleOcta.Rotate(0f, -110f * Time.deltaTime, 0f);
        }

        private static void EnsureAssets()
        {
            if (_litShader == null) _litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (_unlitShader == null) _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");

            if (_ringMesh == null) _ringMesh = SanitizeMeshForPbr(BuildHollowRingMesh(0.80f, 48));
            if (_octagramMesh == null) _octagramMesh = SanitizeMeshForPbr(BuildOctagramMesh(1.0f, 0.44f, 0.045f));
            if (_helixMesh == null) _helixMesh = SanitizeMeshForPbr(BuildHelixRibbonMesh(1.0f, 1.0f, 2.25f, 0.16f, 56));
            if (_bladeMesh == null) _bladeMesh = SanitizeMeshForPbr(BuildDiamondSwordBladeMesh());
            if (_meteorMesh == null) _meteorMesh = SanitizeMeshForPbr(BuildCraggyMeteorMesh(16, 12));
            if (_shardMesh == null) _shardMesh = SanitizeMeshForPbr(BuildCrystalShardMesh());
            if (_boltMesh == null) _boltMesh = SanitizeMeshForPbr(BuildZigZagBoltMesh(10, 0.32f, 0.14f));
            if (_curvedTalonMesh == null) _curvedTalonMesh = SanitizeMeshForPbr(BuildCurvedTalonMesh(10, 8));
        }

        private static Mesh SanitizeMeshForPbr(Mesh mesh)
        {
            if (mesh == null) return null;
            var verts = mesh.vertices;
            int n = verts.Length;
            if (mesh.uv == null || mesh.uv.Length != n)
            {
                var uvs = new Vector2[n];
                for (int i = 0; i < n; i++)
                {
                    Vector3 v = verts[i];
                    uvs[i] = new Vector2(v.x + v.z * 0.5f, v.y + v.z * 0.5f);
                }
                mesh.uv = uvs;
            }
            var norms = mesh.normals;
            if (norms == null || norms.Length != n) { mesh.RecalculateNormals(); norms = mesh.normals; }
            for (int i = 0; i < n; i++)
            {
                Vector3 nm = norms[i];
                norms[i] = (float.IsNaN(nm.x) || float.IsNaN(nm.y) || float.IsNaN(nm.z) || nm.sqrMagnitude < 0.0001f)
                    ? Vector3.up : nm.normalized;
            }
            mesh.normals = norms;

            mesh.RecalculateTangents();
            var tangs = mesh.tangents;
            if (tangs == null || tangs.Length != n) tangs = new Vector4[n];
            for (int i = 0; i < n; i++)
            {
                Vector4 tg = tangs[i];
                float lenSq = tg.x * tg.x + tg.y * tg.y + tg.z * tg.z;
                if (float.IsNaN(lenSq) || float.IsInfinity(lenSq) || lenSq < 0.0001f)
                {
                    Vector3 nm = norms[i];
                    Vector3 refAxis = Mathf.Abs(nm.y) < 0.9f ? Vector3.up : Vector3.right;
                    Vector3 ortho = Vector3.Cross(refAxis, nm).normalized;
                    tangs[i] = new Vector4(ortho.x, ortho.y, ortho.z, 1f);
                }
                else
                {
                    float inv = 1f / Mathf.Sqrt(lenSq);
                    tangs[i] = new Vector4(tg.x * inv, tg.y * inv, tg.z * inv, tg.w < 0f ? -1f : 1f);
                }
            }
            mesh.tangents = tangs;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Material CreateAdditiveMat(Color col, int queue = 3100)
        {
            var mat = new Material(_unlitShader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f); // Additive
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.One);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", (float)CullMode.Off);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = queue;
            return mat;
        }

        private static Material CreateAlphaMat(Color col, int queue = 3050)
        {
            var mat = new Material(_unlitShader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", (float)CullMode.Off);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = queue;
            return mat;
        }

        private static Material CreatePbrMat(Color baseCol, Color emissionCol, PbrSurfaceKind kind, float metallic, float smoothness, float tile = 2f)
        {
            var mat = new Material(_litShader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseCol);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseCol);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emissionCol.maxColorComponent > 0.01f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emissionCol);
            }
            ProceduralPbrTextures.ApplySmartPbr(mat, kind, metallic, smoothness, emissionCol.maxColorComponent > 0.5f, 0.75f, tile);
            return mat;
        }

        private static GameObject SpawnMeshPart(string name, Transform parent, Mesh mesh, Material mat, Vector3 localPos, Quaternion localRot, Vector3 localScale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        private static GameObject SpawnPrimitivePart(string name, Transform parent, PrimitiveType type, Material mat, Vector3 localPos, Quaternion localRot, Vector3 localScale, bool castShadow = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            var mr = go.GetComponent<Renderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            return go;
        }

        private static Light SpawnTempLight(Transform parent, Vector3 localPos, Color col, float intensity, float range)
        {
            var go = new GameObject("VfxLight");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            return l;
        }

        private static void SetMatColor(Material mat, Color c)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
        }

        private static Vector3 SnapToGround(Vector3 pos, float fallbackY)
        {
            if (Physics.Raycast(pos + Vector3.up * 18f, Vector3.down, out RaycastHit hit, 50f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return hit.point;
            pos.y = fallbackY;
            return pos;
        }

        public Vector3 ResolveTargetCenter(Vector3 origin, Vector3 dir, float defaultRange, float autoLockRadius = 5.5f)
        {
            Vector3 flatDir = Vector3.ProjectOnPlane(dir, Vector3.up);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
            flatDir.Normalize();

            Vector3 desired = origin + flatDir * defaultRange;
            ProceduralEnemy best = null;
            float bestScore = float.MaxValue;
            foreach (var e in ProceduralEnemy.ActiveEnemies)
            {
                if (e == null || e.IsDead) continue;
                Vector3 toE = Vector3.ProjectOnPlane(e.transform.position - origin, Vector3.up);
                float dist = toE.magnitude;
                if (dist > defaultRange + 7f || dist < 1.5f) continue;
                float dot = Vector3.Dot(toE.normalized, flatDir);
                if (dot < 0.55f) continue;
                float distToDesired = Vector3.Distance(e.transform.position, desired);
                if (distToDesired <= autoLockRadius && distToDesired < bestScore)
                {
                    bestScore = distToDesired;
                    best = e;
                }
            }

            Vector3 target = best != null ? best.transform.position : desired;
            return SnapToGround(target, origin.y);
        }

        // =================================================================================================
        // 1B (NÂNG CẤP). HỆ KIẾM THÁNH: NGŨ ẢNH TRẢM TRẬN
        // Từ chỗ đang đứng tách ra 5 Ảo Ảnh chạy chém quanh 5 đỉnh ngôi sao 5 cánh,
        // rơi vào trạng thái MIỄN CHỌN LÀM MỤC TIÊU (Untargetable), xong trở về đúng vị trí bắt đầu!
        // =================================================================================================
        public Coroutine CastFiveShadowUntargetableSlash(
            Transform casterRoot,
            GameObject casterVisualRoot,
            PlayerStats stats,
            Vector3 exactCenter,
            float dmgMult,
            System.Action onFinished)
        {
            EnsureAssets();
            Vector3 startPos = casterRoot != null ? casterRoot.position : exactCenter;
            Vector3 center = SnapToGround(exactCenter, startPos.y);
            return StartCoroutine(FiveShadowSlashRoutine(casterRoot, casterVisualRoot, stats, startPos, center, dmgMult, onFinished));
        }

        private IEnumerator FiveShadowSlashRoutine(
            Transform casterRoot,
            GameObject casterVisualRoot,
            PlayerStats stats,
            Vector3 startPos,
            Vector3 center,
            float dmgMult,
            System.Action onFinished)
        {
            // Bật trạng thái Miễn Chọn Làm Mục Tiêu & ẩn thân nhân vật thật
            if (stats != null) stats.isUntargetable = true;
            if (casterVisualRoot != null) casterVisualRoot.SetActive(false);

            var root = new GameObject("VFX_NguAnhTramTran");
            root.transform.position = center;
            var mats = new List<Material>();

            bool isRedBlade = RedLootInventory.HasEquippedRedWeapon(HeroClass.KiemThanh);
            Color cyanGlow = isRedBlade ? new Color(0.98f, 0.14f, 0.08f, 0.96f) : new Color(0.26f, 0.86f, 1.0f, 0.95f);
            Color iceWhite = isRedBlade ? new Color(1.0f, 0.84f, 0.24f, 0.98f) : new Color(0.92f, 0.99f, 1.0f, 0.98f);
            Color royalBlue = isRedBlade ? new Color(0.82f, 0.06f, 0.10f, 0.94f) : new Color(0.24f, 0.48f, 1.0f, 0.92f);

            var matRing = CreateAdditiveMat(cyanGlow, 3100); mats.Add(matRing);
            var matOcta = CreateAdditiveMat(iceWhite, 3108); mats.Add(matOcta);
            var matReturnMark = CreateAdditiveMat(isRedBlade ? new Color(1.0f, 0.34f, 0.10f, 0.92f) : new Color(0.42f, 0.94f, 1.0f, 0.90f), 3112); mats.Add(matReturnMark);
            var matSlashLine = CreateAdditiveMat(isRedBlade ? new Color(1.0f, 0.22f, 0.08f, 0.96f) : new Color(0.55f, 0.95f, 1.0f, 0.96f), 3125); mats.Add(matSlashLine);
            var matSlashCore = CreateAdditiveMat(iceWhite, 3132); mats.Add(matSlashCore);
            var matShadowBody = CreateAdditiveMat(isRedBlade ? new Color(0.92f, 0.12f, 0.08f, 0.88f) : new Color(0.32f, 0.82f, 1.0f, 0.86f), 3118); mats.Add(matShadowBody);
            var matShadowSword = CreateAdditiveMat(iceWhite, 3122); mats.Add(matShadowSword);
            var matWave1 = CreateAdditiveMat(iceWhite, 3136); mats.Add(matWave1);
            var matWave2 = CreateAdditiveMat(royalBlue, 3138); mats.Add(matWave2);

            // Ấn Ký Trở Về tại đúng vị trí bắt đầu của nhân vật
            Vector3 localStart = startPos - center;
            var returnRing = SpawnMeshPart("ReturnMarkRing", root.transform, _ringMesh, matReturnMark, localStart + new Vector3(0f, 0.18f, 0f), Quaternion.identity, Vector3.one * 1.9f);
            var returnOcta = SpawnMeshPart("ReturnMarkOcta", root.transform, _octagramMesh, matReturnMark, localStart + new Vector3(0f, 0.22f, 0f), Quaternion.identity, Vector3.one * 1.6f);

            float radius = 8.4f;
            var outerRing = SpawnMeshPart("StarOuterRing", root.transform, _ringMesh, matRing, new Vector3(0f, 0.16f, 0f), Quaternion.identity, Vector3.one * 0.5f);
            var innerOcta = SpawnMeshPart("StarInnerOcta", root.transform, _octagramMesh, matOcta, new Vector3(0f, 0.20f, 0f), Quaternion.identity, Vector3.one * 0.4f);
            var light = SpawnTempLight(root.transform, new Vector3(0f, 2.8f, 0f), isRedBlade ? new Color(1.0f, 0.24f, 0.08f) : new Color(0.32f, 0.86f, 1.0f), 18f, 28f);

            // 5 đỉnh ngôi sao 5 cánh quanh tâm
            Vector3[] starPts = new Vector3[5];
            for (int i = 0; i < 5; i++)
            {
                float ang = i * Mathf.PI * 2f / 5f - Mathf.PI * 0.5f;
                starPts[i] = new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
            }

            // Tách 5 Ảo Ảnh Kiếm Khách 3D xuất phát từ chính chỗ nhân vật đang đứng!
            var clones = new List<Transform>(5);
            for (int i = 0; i < 5; i++)
            {
                var clone = BuildSwordShadowClone($"SwordClone_{i}", root.transform, matShadowBody, matShadowSword);
                clone.transform.localPosition = localStart;
                Vector3 outDir = starPts[i] - localStart;
                if (outDir.sqrMagnitude > 0.01f)
                    clone.transform.localRotation = Quaternion.LookRotation(outDir.normalized, Vector3.up);
                clones.Add(clone.transform);
            }

            // === GIAI ĐOẠN 1: TÁCH 5 ẢO ẢNH TỪ CHỖ ĐỨNG BUNG TỎA RA 5 ĐỈNH NGÔI SAO (0.24s) ===
            float splitDur = 0.24f;
            for (float t = 0f; t < splitDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / splitDur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                outerRing.transform.localScale = Vector3.one * Mathf.Lerp(0.8f, radius + 0.8f, ease);
                innerOcta.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, radius * 0.85f, ease);
                outerRing.transform.Rotate(0f, 140f * Time.deltaTime, 0f);
                innerOcta.transform.Rotate(0f, -170f * Time.deltaTime, 0f);
                returnRing.transform.Rotate(0f, -160f * Time.deltaTime, 0f);
                returnOcta.transform.Rotate(0f, 200f * Time.deltaTime, 0f);

                for (int i = 0; i < 5; i++)
                {
                    clones[i].localPosition = Vector3.Lerp(localStart, starPts[i], ease);
                }

                // Khóa chậm & gom nhẹ quái vào vùng sao 5 cánh
                foreach (var e in ProceduralEnemy.ActiveEnemies)
                {
                    if (e == null || e.IsDead) continue;
                    Vector3 delta = Vector3.ProjectOnPlane(center - e.transform.position, Vector3.up);
                    if (delta.magnitude <= radius + 1.5f)
                    {
                        if (delta.magnitude > 1.5f) e.transform.position += delta.normalized * (6.5f * Time.deltaTime);
                        e.ApplyStun(0.40f);
                    }
                }
                yield return null;
            }

            // === GIAI ĐOẠN 2: CẢ 5 ẢO ẢNH ĐỒNG LOẠT CHẠY QUANH 5 ĐỈNH NGÔI SAO 5 CÁNH & CHÉM LIÊN HOÀN (0.72s) ===
            int[] starOrder = { 0, 2, 4, 1, 3, 0 };
            for (int step = 0; step < 5; step++)
            {
                Vector3 a = starPts[starOrder[step]] + Vector3.up * 1.15f;
                Vector3 b = starPts[starOrder[step + 1]] + Vector3.up * 1.15f;
                Vector3 segDir = b - a;
                float segLen = segDir.magnitude;
                Quaternion segRot = Quaternion.LookRotation(segDir.normalized, Vector3.up);

                // Vệt kiếm khí 2 lớp sắc nét vẽ cạnh Ngôi Sao 5 Cánh
                var beamHolder = new GameObject($"StarSlash_{step}");
                beamHolder.transform.SetParent(root.transform, false);
                beamHolder.transform.localPosition = (a + b) * 0.5f;
                beamHolder.transform.localRotation = segRot;
                SpawnPrimitivePart("SlashOuter", beamHolder.transform, PrimitiveType.Cube, matSlashLine, Vector3.zero, Quaternion.identity, new Vector3(0.42f, 0.14f, segLen));
                SpawnPrimitivePart("SlashCore", beamHolder.transform, PrimitiveType.Cube, matSlashCore, Vector3.zero, Quaternion.identity, new Vector3(0.16f, 0.22f, segLen));
                SpawnMeshPart("SlashArc", beamHolder.transform, _bladeMesh, matSlashLine, new Vector3(0f, 0f, -segLen * 0.5f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.85f, segLen, 0.28f));

                // Cả 5 ảo ảnh cùng xoay chạy sang đỉnh kế tiếp trên quỹ đạo ngôi sao!
                float dashTime = 0.13f;
                for (float dt = 0f; dt < dashTime; dt += Time.deltaTime)
                {
                    float u = Mathf.Clamp01(dt / dashTime);
                    for (int c = 0; c < 5; c++)
                    {
                        int fromIdx = (c + step * 2) % 5;
                        int toIdx = (fromIdx + 2) % 5;
                        Vector3 pFrom = starPts[fromIdx];
                        Vector3 pTo = starPts[toIdx];
                        clones[c].localPosition = Vector3.Lerp(pFrom, pTo, u);
                        Vector3 dRun = pTo - pFrom;
                        if (dRun.sqrMagnitude > 0.01f)
                            clones[c].localRotation = Quaternion.LookRotation(dRun.normalized, Vector3.up);
                    }
                    outerRing.transform.Rotate(0f, 165f * Time.deltaTime, 0f);
                    innerOcta.transform.Rotate(0f, -210f * Time.deltaTime, 0f);
                    returnRing.transform.Rotate(0f, -160f * Time.deltaTime, 0f);
                    yield return null;
                }

                // Mỗi nhịp chém mồi gây sát thương + khắc Kiếm Ấn (nhường sát thương tối thượng cho nhát chém cuối của Bóng Kiếm Thánh!)
                light.intensity = 44f;
                foreach (var e in ProceduralEnemy.ActiveEnemies)
                {
                    if (e == null || e.IsDead) continue;
                    if (Vector3.Distance(e.transform.position, center) <= radius + 1.3f)
                    {
                        e.TakeDamage(28f * dmgMult);
                        e.ApplyStun(0.50f);
                        e.ApplySwordMark(4.5f, 15f * dmgMult, 1);
                    }
                }
            }

            // === GIAI ĐOẠN 3: 5 ẢO ẢNH HỘI TỤ -> HỢP THỂ THÀNH 1 BÓNG KIẾM THÁNH KHỔNG LỒ CHÉM PHÁT KẾT LIỄU! ===
            Vector3[] convergeFrom = new Vector3[5];
            for (int i = 0; i < 5; i++) convergeFrom[i] = clones[i].localPosition;

            float convDur = 0.14f;
            for (float t = 0f; t < convDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / convDur);
                float ease = u * u;
                for (int i = 0; i < 5; i++)
                {
                    clones[i].localPosition = Vector3.Lerp(convergeFrom[i], Vector3.zero, ease);
                    Vector3 toC = Vector3.zero - convergeFrom[i];
                    if (toC.sqrMagnitude > 0.01f) clones[i].localRotation = Quaternion.LookRotation(toC.normalized, Vector3.up);
                }
                yield return null;
            }
            for (int i = 0; i < 5; i++) clones[i].gameObject.SetActive(false);

            // Hiện Bóng Kiếm Thánh Khổng Lồ (scale 4.6x, cầm Đại Kiếm ánh sáng 11m!) đứng sừng sững sau tâm ngắm hướng về mục tiêu
            Vector3 finDir = Vector3.ProjectOnPlane(center - startPos, Vector3.up);
            if (finDir.sqrMagnitude < 0.01f) finDir = Vector3.forward;
            finDir.Normalize();
            Quaternion finRot = Quaternion.LookRotation(finDir, Vector3.up);

            var giantShadow = BuildGiantFinisherShadow("GiantSwordSaintShadow", root.transform, matShadowBody, matShadowSword, out Transform giantArmPivot);
            giantShadow.transform.localPosition = -finDir * 4.2f;
            giantShadow.transform.localRotation = finRot;
            giantShadow.transform.localScale = Vector3.one * 0.2f;

            // Nhịp 2 tay giơ Đại Kiếm chếch lên vai phải lấy đà chém chéo (0.20s)
            float raiseDur = 0.20f;
            Quaternion poseReady = Quaternion.Euler(-46f, 66f, -38f);
            Quaternion poseFinish = Quaternion.Euler(26f, -72f, -38f);
            for (float t = 0f; t < raiseDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / raiseDur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                giantShadow.transform.localScale = Vector3.one * Mathf.Lerp(0.4f, 4.6f, ease);
                giantArmPivot.localRotation = Quaternion.Slerp(Quaternion.Euler(-15f, 20f, -20f), poseReady, ease);
                light.intensity = Mathf.Lerp(44f, 75f, ease);
                yield return null;
            }

            // Nhịp 2 TAY VUNG CHÉM CHÉO 1 PHÁT DUY NHẤT XÉ TOẠC NGÔI SAO 5 CÁNH! (0.13s)
            float slashDownDur = 0.13f;
            Quaternion diagSlashRot = finRot * Quaternion.Euler(0f, 34f, -36f);
            var slashArcCore = SpawnPrimitivePart("FinisherDiagSlashCore", root.transform, PrimitiveType.Cube, matSlashCore,
                new Vector3(0f, 3.2f, 0f), diagSlashRot, new Vector3(0.4f, 0.35f, 1.5f));
            var slashArcOuter = SpawnMeshPart("FinisherDiagSlashOuter", root.transform, _bladeMesh, matSlashLine,
                new Vector3(0f, 3.2f, 0f), diagSlashRot * Quaternion.Euler(90f, 0f, 0f), new Vector3(1.6f, 1.0f, 0.45f));

            for (float t = 0f; t < slashDownDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / slashDownDur);
                float slam = u * u * u;
                giantArmPivot.localRotation = Quaternion.Slerp(poseReady, poseFinish, slam);
                float curLen = Mathf.Lerp(2f, 22.5f, slam);
                slashArcCore.transform.localScale = new Vector3(Mathf.Lerp(0.5f, 1.45f, slam), 0.35f, curLen);
                slashArcOuter.transform.localPosition = new Vector3(0f, 3.2f, 0f) - (diagSlashRot * Vector3.forward) * (curLen * 0.5f);
                slashArcOuter.transform.localScale = new Vector3(Mathf.Lerp(1.2f, 3.8f, slam), curLen, 0.55f);
                yield return null;
            }

            // Vụ nổ kiếm khí từ nhát chém chéo KẾT LIỄU — PHÁT DAME TO NHẤT của toàn bộ chiêu Ngũ Ảnh Trảm!
            light.intensity = 92f;
            light.range = 38f;
            foreach (var e in ProceduralEnemy.ActiveEnemies)
            {
                if (e == null || e.IsDead) continue;
                if (Vector3.Distance(e.transform.position, center) <= radius + 2.6f)
                {
                    e.TakeDamage(215f * dmgMult, false, true);
                    e.ApplyStun(1.85f);
                    e.ApplySwordMark(5.5f, 20f * dmgMult, 2);
                }
            }

            Quaternion groundDiagRot = finRot * Quaternion.Euler(0f, 34f, 0f);
            var groundCleaver = SpawnPrimitivePart("GroundSwordCleave", root.transform, PrimitiveType.Cube, matSlashCore,
                new Vector3(0f, 0.26f, 0f), groundDiagRot, new Vector3(1.45f, 0.22f, 20.5f));
            var groundCleaverGlow = SpawnPrimitivePart("GroundSwordCleaveGlow", root.transform, PrimitiveType.Cube, matSlashLine,
                new Vector3(0f, 0.20f, 0f), groundDiagRot, new Vector3(3.30f, 0.16f, 21.5f));
            var wave1 = SpawnMeshPart("StarWave1", root.transform, _ringMesh, matWave1, new Vector3(0f, 0.50f, 0f), Quaternion.identity, Vector3.one * 1.5f);
            var wave2 = SpawnMeshPart("StarWave2", root.transform, _ringMesh, matWave2, new Vector3(0f, 1.15f, 0f), Quaternion.identity, Vector3.one * 1.2f);

            var shards = new List<(Transform tr, Vector3 vel)>(16);
            for (int i = 0; i < 16; i++)
            {
                float ang = i * Mathf.PI * 2f / 16f;
                Vector3 v = new Vector3(Mathf.Cos(ang), Random.Range(0.75f, 1.65f), Mathf.Sin(ang)).normalized * Random.Range(11f, 19f);
                var sh = SpawnMeshPart($"StarShard_{i}", root.transform, _shardMesh, matSlashLine, Vector3.up * 1.0f, Quaternion.LookRotation(v), new Vector3(0.34f, 0.34f, 1.95f));
                shards.Add((sh.transform, v));
            }

            // === GIAI ĐOẠN 4: BÓNG KHỔNG LỒ TAN THÀNH TIA SÁNG -> HIỆN HÌNH NHÂN VẬT VỀ CHỖ CŨ & THOÁT MIỄN CHỌN ===
            float returnDur = 0.24f;
            bool restoredCaster = false;
            float p3Dur = 0.78f;
            for (float t = 0f; t < p3Dur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / p3Dur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                float a = 1f - u;

                if (t < returnDur)
                {
                    float ru = Mathf.Clamp01(t / returnDur);
                    giantShadow.transform.localScale = Vector3.one * Mathf.Lerp(4.6f, 0.2f, ru * ru);
                    giantShadow.transform.localPosition = Vector3.Lerp(-finDir * 4.2f, localStart, ru * ru);
                }
                else if (!restoredCaster)
                {
                    restoredCaster = true;
                    giantShadow.SetActive(false);
                    if (casterRoot != null) casterRoot.position = startPos;
                    if (casterVisualRoot != null) casterVisualRoot.SetActive(true);
                    if (stats != null) stats.isUntargetable = false;
                    onFinished?.Invoke();
                }

                wave1.transform.localScale = Vector3.one * Mathf.Lerp(1.5f, 16.5f, ease);
                wave2.transform.localScale = Vector3.one * Mathf.Lerp(1.2f, 13.5f, ease);
                slashArcCore.transform.localScale = new Vector3(Mathf.Lerp(1.45f, 0.08f, u), 0.35f * a, 22.5f);
                slashArcOuter.transform.localScale = new Vector3(Mathf.Lerp(3.8f, 0.15f, u), 22.5f, 0.55f * a);
                groundCleaver.transform.localScale = new Vector3(Mathf.Lerp(1.45f, 0.1f, u), 0.22f, 20.5f);
                groundCleaverGlow.transform.localScale = new Vector3(Mathf.Lerp(3.30f, 0.2f, u), 0.16f, 21.5f);

                for (int i = 0; i < shards.Count; i++)
                {
                    var s = shards[i];
                    s.vel += Vector3.down * 25f * Time.deltaTime;
                    s.tr.localPosition += s.vel * Time.deltaTime;
                    s.tr.localScale = Vector3.Lerp(new Vector3(0.34f, 0.34f, 1.95f), Vector3.zero, u);
                    shards[i] = s;
                }

                SetMatColor(matWave1, new Color(iceWhite.r, iceWhite.g, iceWhite.b, 0.98f * a));
                SetMatColor(matWave2, new Color(royalBlue.r, royalBlue.g, royalBlue.b, 0.92f * a));
                SetMatColor(matSlashLine, new Color(0.55f, 0.95f, 1f, 0.96f * a));
                SetMatColor(matSlashCore, new Color(iceWhite.r, iceWhite.g, iceWhite.b, 0.98f * a));
                SetMatColor(matRing, new Color(cyanGlow.r, cyanGlow.g, cyanGlow.b, 0.95f * a));
                SetMatColor(matOcta, new Color(iceWhite.r, iceWhite.g, iceWhite.b, 0.98f * a));
                SetMatColor(matReturnMark, new Color(0.42f, 0.94f, 1f, 0.90f * a));
                SetMatColor(matShadowBody, new Color(0.32f, 0.82f, 1f, 0.86f * a));
                light.intensity = 92f * a * a;
                outerRing.transform.Rotate(0f, 90f * Time.deltaTime, 0f);
                yield return null;
            }

            if (!restoredCaster)
            {
                if (casterRoot != null) casterRoot.position = startPos;
                if (casterVisualRoot != null) casterVisualRoot.SetActive(true);
                if (stats != null) stats.isUntargetable = false;
                onFinished?.Invoke();
            }

            CleanupVfx(root, mats);
        }

        private GameObject BuildGiantFinisherShadow(string name, Transform parent, Material bodyMat, Material swordMat, out Transform armPivot)
        {
            var giant = new GameObject(name);
            giant.transform.SetParent(parent, false);

            // Thân hình Bóng Kiếm Thánh oai vệ (khi scale 4.6x sẽ cao ~9.5m sừng sững!)
            SpawnPrimitivePart("Torso", giant.transform, PrimitiveType.Cube, bodyMat, new Vector3(0f, 1.32f, 0f), Quaternion.identity, new Vector3(0.68f, 0.92f, 0.38f));
            SpawnPrimitivePart("ShoulderL", giant.transform, PrimitiveType.Cube, swordMat, new Vector3(-0.46f, 1.72f, 0f), Quaternion.Euler(0f, 0f, 16f), new Vector3(0.32f, 0.22f, 0.42f));
            SpawnPrimitivePart("ShoulderR", giant.transform, PrimitiveType.Cube, swordMat, new Vector3(0.46f, 1.72f, 0f), Quaternion.Euler(0f, 0f, -16f), new Vector3(0.32f, 0.22f, 0.42f));
            SpawnPrimitivePart("Head", giant.transform, PrimitiveType.Cube, bodyMat, new Vector3(0f, 2.02f, 0f), Quaternion.identity, new Vector3(0.46f, 0.46f, 0.46f));
            SpawnPrimitivePart("Cape", giant.transform, PrimitiveType.Cube, bodyMat, new Vector3(0f, 1.15f, -0.26f), Quaternion.Euler(14f, 0f, 0f), new Vector3(0.86f, 1.35f, 0.10f));
            SpawnPrimitivePart("LegL", giant.transform, PrimitiveType.Cube, bodyMat, new Vector3(-0.22f, 0.48f, -0.10f), Quaternion.Euler(-14f, 0f, 0f), new Vector3(0.26f, 0.90f, 0.28f));
            SpawnPrimitivePart("LegR", giant.transform, PrimitiveType.Cube, bodyMat, new Vector3(0.22f, 0.48f, 0.14f), Quaternion.Euler(18f, 0f, 0f), new Vector3(0.26f, 0.90f, 0.28f));

            // Trục trung tâm ngực cho CẢ 2 TAY cùng nắm chặt chuôi thanh Đại Kiếm Ánh Sáng vung chém chéo!
            var pivotObj = new GameObject("GiantTwoHandSwordPivot");
            pivotObj.transform.SetParent(giant.transform, false);
            pivotObj.transform.localPosition = new Vector3(0f, 1.56f, 0.14f);
            armPivot = pivotObj.transform;

            // 2 cánh tay vươn chụm về phía trước cùng giữ chuôi kiếm
            SpawnPrimitivePart("ArmR", armPivot, PrimitiveType.Cube, bodyMat, new Vector3(0.24f, -0.06f, 0.42f), Quaternion.Euler(74f, -24f, 0f), new Vector3(0.20f, 0.82f, 0.20f));
            SpawnPrimitivePart("ArmL", armPivot, PrimitiveType.Cube, bodyMat, new Vector3(-0.24f, -0.06f, 0.42f), Quaternion.Euler(74f, 24f, 0f), new Vector3(0.20f, 0.82f, 0.20f));
            // Chuôi kiếm + Chắn tay + Lưỡi Đại Kiếm Ánh Sáng dài ~13m khi scale 4.6x
            SpawnPrimitivePart("GiantHilt", armPivot, PrimitiveType.Cylinder, bodyMat, new Vector3(0f, -0.08f, 0.72f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.11f, 0.34f, 0.11f));
            SpawnPrimitivePart("GiantGuard", armPivot, PrimitiveType.Cube, swordMat, new Vector3(0f, -0.08f, 0.96f), Quaternion.identity, new Vector3(0.76f, 0.14f, 0.18f));
            SpawnMeshPart("GiantFinisherBlade", armPivot, _bladeMesh, swordMat, new Vector3(0f, -0.08f, 3.85f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0.42f, 2.90f, 0.18f));

            return giant;
        }

        private GameObject BuildSwordShadowClone(string name, Transform parent, Material bodyMat, Material swordMat)
        {
            var clone = new GameObject(name);
            clone.transform.SetParent(parent, false);
            // Dáng kiếm khách ánh sáng 3D (đầu + thân + 2 chân bước tấn công + tay vung kiếm phát sáng)
            SpawnPrimitivePart("Torso", clone.transform, PrimitiveType.Cube, bodyMat, new Vector3(0f, 1.25f, 0f), Quaternion.Euler(14f, 0f, 0f), new Vector3(0.56f, 0.78f, 0.32f));
            SpawnPrimitivePart("Head", clone.transform, PrimitiveType.Cube, bodyMat, new Vector3(0f, 1.85f, 0.08f), Quaternion.identity, new Vector3(0.42f, 0.42f, 0.42f));
            SpawnPrimitivePart("LegL", clone.transform, PrimitiveType.Cube, bodyMat, new Vector3(-0.18f, 0.48f, -0.15f), Quaternion.Euler(-22f, 0f, 0f), new Vector3(0.22f, 0.78f, 0.24f));
            SpawnPrimitivePart("LegR", clone.transform, PrimitiveType.Cube, bodyMat, new Vector3(0.18f, 0.48f, 0.18f), Quaternion.Euler(24f, 0f, 0f), new Vector3(0.22f, 0.78f, 0.24f));
            SpawnPrimitivePart("ArmR", clone.transform, PrimitiveType.Cube, bodyMat, new Vector3(0.42f, 1.35f, 0.22f), Quaternion.Euler(-55f, 0f, -15f), new Vector3(0.18f, 0.68f, 0.18f));
            // Lưỡi kiếm ánh sáng vươn ra trước
            SpawnMeshPart("CloneSword", clone.transform, _bladeMesh, swordMat, new Vector3(0.45f, 1.25f, 2.35f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0.26f, 2.25f, 0.12f));
            return clone;
        }

        // =================================================================================================
        // 1A. HỆ KIẾM THÁNH: THIÊN KIẾM GIÁNG THẾ (VẪN GIỮ SẴN ĐỂ CHUYỂN ĐỔI NHANH KHI CẦN)
        // =================================================================================================
        public Coroutine CastHeavenlySwordDescent(Vector3 exactCenter, float dmgMult)
        {
            EnsureAssets();
            Vector3 center = SnapToGround(exactCenter, exactCenter.y);
            return StartCoroutine(HeavenlySwordRoutine(center, dmgMult));
        }

        private IEnumerator HeavenlySwordRoutine(Vector3 center, float dmgMult)
        {
            var root = new GameObject("VFX_ThienKiemGiangThe");
            root.transform.position = center;
            var createdMats = new List<Material>();

            // --- Vật liệu sắc nét nhiều lớp ---
            Color cyanGlow = new Color(0.28f, 0.85f, 1.0f, 0.92f);
            Color iceWhite = new Color(0.88f, 0.98f, 1.0f, 0.95f);
            Color goldTrim = new Color(1.0f, 0.84f, 0.30f, 1.0f);

            var matOuterRing = CreateAdditiveMat(cyanGlow, 3100); createdMats.Add(matOuterRing);
            var matOcta = CreateAdditiveMat(iceWhite, 3110); createdMats.Add(matOcta);
            var matInnerRing = CreateAdditiveMat(new Color(0.45f, 0.92f, 1.0f, 0.90f), 3115); createdMats.Add(matInnerRing);
            var matSkyPortal = CreateAdditiveMat(new Color(0.38f, 0.88f, 1.0f, 0.85f), 3120); createdMats.Add(matSkyPortal);
            var matBeam = CreateAdditiveMat(new Color(0.55f, 0.92f, 1.0f, 0.42f), 3105); createdMats.Add(matBeam);
            var matHelix1 = CreateAdditiveMat(new Color(0.32f, 0.88f, 1.0f, 0.85f), 3125); createdMats.Add(matHelix1);
            var matHelix2 = CreateAdditiveMat(new Color(0.92f, 0.99f, 1.0f, 0.88f), 3128); createdMats.Add(matHelix2);
            var matWave1 = CreateAdditiveMat(iceWhite, 3130); createdMats.Add(matWave1);
            var matWave2 = CreateAdditiveMat(cyanGlow, 3132); createdMats.Add(matWave2);

            var matBladePbr = CreatePbrMat(new Color(0.78f, 0.94f, 1.0f), new Color(0.35f, 0.82f, 1.0f) * 1.9f, PbrSurfaceKind.ForgedMetal, 0.85f, 0.92f, 2f); createdMats.Add(matBladePbr);
            var matBladeCore = CreateAdditiveMat(new Color(0.95f, 1.0f, 1.0f, 0.96f), 3140); createdMats.Add(matBladeCore);
            var matGuardPbr = CreatePbrMat(goldTrim, goldTrim * 1.1f, PbrSurfaceKind.ForgedMetal, 0.9f, 0.88f, 1.5f); createdMats.Add(matGuardPbr);
            var matHandlePbr = CreatePbrMat(new Color(0.10f, 0.16f, 0.34f), new Color(0.12f, 0.35f, 0.85f) * 0.6f, PbrSurfaceKind.WovenCloth, 0.2f, 0.45f, 2f); createdMats.Add(matHandlePbr);

            // 1. Kiếm Trận Bát Quái trên mặt đất + Cổng Thiên Kiếm trên trời
            var outerRing = SpawnMeshPart("OuterRing", root.transform, _ringMesh, matOuterRing, new Vector3(0f, 0.14f, 0f), Quaternion.identity, Vector3.one * 0.1f);
            var octagram = SpawnMeshPart("Octagram", root.transform, _octagramMesh, matOcta, new Vector3(0f, 0.18f, 0f), Quaternion.identity, Vector3.one * 0.1f);
            var innerRing = SpawnMeshPart("InnerRing", root.transform, _ringMesh, matInnerRing, new Vector3(0f, 0.22f, 0f), Quaternion.identity, Vector3.one * 0.1f);
            var skyPortal = SpawnMeshPart("SkyPortal", root.transform, _ringMesh, matSkyPortal, new Vector3(0f, 27f, 0f), Quaternion.identity, Vector3.one * 0.1f);
            var skyOcta = SpawnMeshPart("SkyOcta", root.transform, _octagramMesh, matOcta, new Vector3(0f, 26.8f, 0f), Quaternion.identity, Vector3.one * 0.1f);
            var lightBeam = SpawnPrimitivePart("SkyBeam", root.transform, PrimitiveType.Cylinder, matBeam, new Vector3(0f, 13.5f, 0f), Quaternion.identity, new Vector3(0.4f, 13.5f, 0.4f));

            var light = SpawnTempLight(root.transform, new Vector3(0f, 3.2f, 0f), new Color(0.35f, 0.88f, 1.0f), 12f, 24f);

            // === GIAI ĐOẠN 1: KHAI KIẾM TRẬN & HÚT QUÁI VÀO TÂM (0.42s) ===
            float p1Dur = 0.42f;
            for (float t = 0f; t < p1Dur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / p1Dur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                outerRing.transform.localScale = Vector3.one * Mathf.Lerp(0.5f, 8.8f, ease);
                octagram.transform.localScale = Vector3.one * Mathf.Lerp(0.4f, 7.8f, ease);
                innerRing.transform.localScale = Vector3.one * Mathf.Lerp(0.3f, 4.4f, ease);
                skyPortal.transform.localScale = Vector3.one * Mathf.Lerp(0.5f, 9.5f, ease);
                skyOcta.transform.localScale = Vector3.one * Mathf.Lerp(0.4f, 8.2f, ease);
                lightBeam.transform.localScale = new Vector3(Mathf.Lerp(0.5f, 2.4f, ease), 13.5f, Mathf.Lerp(0.5f, 2.4f, ease));

                outerRing.transform.Rotate(0f, 95f * Time.deltaTime, 0f);
                octagram.transform.Rotate(0f, -140f * Time.deltaTime, 0f);
                innerRing.transform.Rotate(0f, 180f * Time.deltaTime, 0f);
                skyPortal.transform.Rotate(0f, -120f * Time.deltaTime, 0f);
                skyOcta.transform.Rotate(0f, 160f * Time.deltaTime, 0f);
                light.intensity = Mathf.Lerp(8f, 28f, ease);

                // Hút nhẹ quái trong vùng về tâm Kiếm Trận
                foreach (var e in ProceduralEnemy.ActiveEnemies)
                {
                    if (e == null || e.IsDead) continue;
                    Vector3 delta = Vector3.ProjectOnPlane(center - e.transform.position, Vector3.up);
                    float d = delta.magnitude;
                    if (d > 1.2f && d <= 10.5f)
                        e.transform.position += delta.normalized * (8.5f * Time.deltaTime);
                }
                yield return null;
            }

            // === GIAI ĐOẠN 2: DỰNG THANH CỰ KIẾM 22M & GIÁNG THẲNG TỪ TRỜI XUỐNG (0.20s) ===
            var giantSword = BuildProceduralSword("GiantHeavenlySword", root.transform, matBladePbr, matBladeCore, matGuardPbr, matHandlePbr, 22.0f, 2.35f);
            // Xoay ngược mũi kiếm cắm thẳng xuống đất (y=0 ở mũi kiếm)
            giantSword.transform.localRotation = Quaternion.Euler(180f, 0f, 0f);
            giantSword.transform.localPosition = new Vector3(0f, 36f, 0f);

            var helix1 = SpawnMeshPart("SwordHelix1", giantSword.transform, _helixMesh, matHelix1, new Vector3(0f, 1.5f, 0f), Quaternion.identity, new Vector3(2.4f, 17f, 2.4f));
            var helix2 = SpawnMeshPart("SwordHelix2", giantSword.transform, _helixMesh, matHelix2, new Vector3(0f, 1.5f, 0f), Quaternion.Euler(0f, 180f, 0f), new Vector3(1.85f, 17f, 1.85f));

            float p2Dur = 0.20f;
            for (float t = 0f; t < p2Dur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / p2Dur);
                float fallEase = u * u * u; // Lao tăng tốc cực mạnh
                giantSword.transform.localPosition = new Vector3(0f, Mathf.Lerp(36f, -1.6f, fallEase), 0f);
                helix1.transform.Rotate(0f, 540f * Time.deltaTime, 0f);
                helix2.transform.Rotate(0f, -540f * Time.deltaTime, 0f);
                octagram.transform.Rotate(0f, -260f * Time.deltaTime, 0f);
                yield return null;
            }
            giantSword.transform.localPosition = new Vector3(0f, -1.6f, 0f);
            lightBeam.SetActive(false);

            // === GIAI ĐOẠN 3: BÙNG NỔ SÓNG KIẾM KHÍ 3 TẦNG + 12 TIỂU KIẾM CẮM VÒNG TRÒN ===
            var wave1 = SpawnMeshPart("ImpactWave1", root.transform, _ringMesh, matWave1, new Vector3(0f, 0.45f, 0f), Quaternion.identity, Vector3.one * 1.5f);
            var wave2 = SpawnMeshPart("ImpactWave2", root.transform, _ringMesh, matWave2, new Vector3(0f, 1.15f, 0f), Quaternion.identity, Vector3.one * 1.2f);
            var impactPillar = SpawnPrimitivePart("ImpactPillar", root.transform, PrimitiveType.Cylinder, matWave1, new Vector3(0f, 9f, 0f), Quaternion.identity, new Vector3(3.4f, 9f, 3.4f));

            // 12 Thanh Tiểu Kiếm cắm vòng tròn bán kính 6.8m quanh Cự Kiếm
            var miniSwords = new List<Transform>(12);
            for (int i = 0; i < 12; i++)
            {
                float ang = i * Mathf.PI * 2f / 12f;
                Vector3 dirOut = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                var ms = BuildProceduralSword($"MiniSword_{i}", root.transform, matBladePbr, matBladeCore, matGuardPbr, matHandlePbr, 4.6f, 0.56f);
                ms.transform.localPosition = dirOut * 6.8f + Vector3.up * 5.2f;
                Quaternion lookOut = Quaternion.LookRotation(dirOut, Vector3.up);
                ms.transform.localRotation = lookOut * Quaternion.Euler(198f, 0f, 0f);
                miniSwords.Add(ms.transform);
            }

            // 16 mảnh pha lê kiếm khí bắn tóe quanh tâm
            var shards = new List<(Transform tr, Vector3 vel)>(16);
            for (int i = 0; i < 16; i++)
            {
                float ang = i * Mathf.PI * 2f / 16f + Random.Range(-0.12f, 0.12f);
                Vector3 v = new Vector3(Mathf.Cos(ang), Random.Range(0.75f, 1.55f), Mathf.Sin(ang)).normalized * Random.Range(10f, 17f);
                var sh = SpawnMeshPart($"Shard_{i}", root.transform, _shardMesh, matWave2, Vector3.up * 0.8f, Quaternion.LookRotation(v), new Vector3(0.32f, 0.32f, 1.75f));
                shards.Add((sh.transform, v));
            }

            // Gây sát thương chính + Choáng + Khắc Kiếm Ấn
            light.intensity = 68f;
            light.range = 34f;
            foreach (var e in ProceduralEnemy.ActiveEnemies)
            {
                if (e == null || e.IsDead) continue;
                if (Vector3.Distance(e.transform.position, center) <= 10.8f)
                {
                    e.TakeDamage(150f * dmgMult, false, true);
                    e.ApplyStun(1.45f);
                    e.ApplySwordMark(5.0f, 12f * dmgMult, 2);
                }
            }

            float p3Dur = 1.45f;
            bool secondPulseDone = false;
            for (float t = 0f; t < p3Dur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / p3Dur);

                // Sóng kiếm khí bung rộng 16.5m rồi tan
                float waveU = Mathf.Clamp01(t / 0.55f);
                float waveEase = 1f - Mathf.Pow(1f - waveU, 3f);
                wave1.transform.localScale = Vector3.one * Mathf.Lerp(1.5f, 16.5f, waveEase);
                wave2.transform.localScale = Vector3.one * Mathf.Lerp(1.2f, 13.5f, waveEase);
                SetMatColor(matWave1, new Color(iceWhite.r, iceWhite.g, iceWhite.b, (1f - waveU) * 0.95f));
                SetMatColor(matWave2, new Color(cyanGlow.r, cyanGlow.g, cyanGlow.b, (1f - waveU) * 0.85f));

                float pillarU = Mathf.Clamp01(t / 0.35f);
                impactPillar.transform.localScale = new Vector3(Mathf.Lerp(3.6f, 0.2f, pillarU), 9.5f, Mathf.Lerp(3.6f, 0.2f, pillarU));
                if (pillarU >= 1f && impactPillar.activeSelf) impactPillar.SetActive(false);

                // 12 Tiểu Kiếm cắm phập xuống đất trong 0.14s đầu
                float msU = Mathf.Clamp01(t / 0.14f);
                for (int i = 0; i < miniSwords.Count; i++)
                {
                    Vector3 lp = miniSwords[i].localPosition;
                    lp.y = Mathf.Lerp(5.2f, -0.35f, msU * msU);
                    miniSwords[i].localPosition = lp;
                }

                // Mảnh pha lê bay & chịu trọng lực
                for (int i = 0; i < shards.Count; i++)
                {
                    var item = shards[i];
                    item.vel += Vector3.down * 24f * Time.deltaTime;
                    item.tr.localPosition += item.vel * Time.deltaTime;
                    if (item.vel.sqrMagnitude > 0.1f)
                        item.tr.localRotation = Quaternion.LookRotation(item.vel);
                    item.tr.localScale = Vector3.Lerp(new Vector3(0.32f, 0.32f, 1.75f), Vector3.zero, u);
                    shards[i] = item;
                }

                // Quay pháp trận + dải xoắn
                outerRing.transform.Rotate(0f, 65f * Time.deltaTime, 0f);
                octagram.transform.Rotate(0f, -90f * Time.deltaTime, 0f);
                helix1.transform.Rotate(0f, 260f * Time.deltaTime, 0f);
                helix2.transform.Rotate(0f, -260f * Time.deltaTime, 0f);

                // Dư chấn bùng vỡ kiếm khí ở giây 1.05s
                if (!secondPulseDone && t >= 1.05f)
                {
                    secondPulseDone = true;
                    foreach (var e in ProceduralEnemy.ActiveEnemies)
                    {
                        if (e == null || e.IsDead) continue;
                        if (Vector3.Distance(e.transform.position, center) <= 9.2f)
                            e.TakeDamage(68f * dmgMult);
                    }
                }

                // Mờ dần cuối chiêu
                float fade = u > 0.72f ? Mathf.InverseLerp(1f, 0.72f, u) : 1f;
                SetMatColor(matOuterRing, new Color(cyanGlow.r, cyanGlow.g, cyanGlow.b, 0.92f * fade));
                SetMatColor(matOcta, new Color(iceWhite.r, iceWhite.g, iceWhite.b, 0.95f * fade));
                SetMatColor(matInnerRing, new Color(0.45f, 0.92f, 1f, 0.90f * fade));
                SetMatColor(matSkyPortal, new Color(0.38f, 0.88f, 1f, 0.85f * (1f - u)));
                SetMatColor(matHelix1, new Color(0.32f, 0.88f, 1f, 0.85f * fade));
                SetMatColor(matHelix2, new Color(0.92f, 0.99f, 1f, 0.88f * fade));
                light.intensity = Mathf.Lerp(68f, 0f, u);
                if (u > 0.78f)
                {
                    float shrink = Mathf.InverseLerp(1f, 0.78f, u);
                    giantSword.transform.localScale = new Vector3(shrink, 1f, shrink);
                }

                yield return null;
            }

            CleanupVfx(root, createdMats);
        }

        private GameObject BuildProceduralSword(string name, Transform parent, Material bladeMat, Material coreMat, Material guardMat, Material handleMat, float totalHeight, float bladeWidth)
        {
            var sword = new GameObject(name);
            sword.transform.SetParent(parent, false);

            float bladeH = totalHeight * 0.76f;
            float guardY = bladeH;
            float handleH = totalHeight * 0.19f;

            // Lưỡi kiếm 3D hình kim cương vát sắc (mũi tại y=0, gốc tại y=bladeH)
            SpawnMeshPart("BladeMesh", sword.transform, _bladeMesh, bladeMat, Vector3.zero, Quaternion.identity, new Vector3(bladeWidth, bladeH, bladeWidth * 0.34f));
            // Lõi kiếm khí phát sáng dọc sống kiếm
            SpawnMeshPart("BladeCore", sword.transform, _bladeMesh, coreMat, Vector3.zero, Quaternion.identity, new Vector3(bladeWidth * 0.42f, bladeH * 0.96f, bladeWidth * 0.46f));

            // Chắn tay cánh hạc 3 khối góc cạnh mạ vàng
            SpawnPrimitivePart("GuardCenter", sword.transform, PrimitiveType.Cube, guardMat, new Vector3(0f, guardY, 0f), Quaternion.identity, new Vector3(bladeWidth * 2.35f, totalHeight * 0.036f, bladeWidth * 0.62f));
            SpawnPrimitivePart("GuardWingL", sword.transform, PrimitiveType.Cube, guardMat, new Vector3(-bladeWidth * 1.15f, guardY - totalHeight * 0.018f, 0f), Quaternion.Euler(0f, 0f, 24f), new Vector3(bladeWidth * 0.95f, totalHeight * 0.025f, bladeWidth * 0.45f));
            SpawnPrimitivePart("GuardWingR", sword.transform, PrimitiveType.Cube, guardMat, new Vector3(bladeWidth * 1.15f, guardY - totalHeight * 0.018f, 0f), Quaternion.Euler(0f, 0f, -24f), new Vector3(bladeWidth * 0.95f, totalHeight * 0.025f, bladeWidth * 0.45f));

            // Chuôi kiếm + đầu chuôi ngọc sáng
            SpawnPrimitivePart("Handle", sword.transform, PrimitiveType.Cylinder, handleMat, new Vector3(0f, guardY + handleH * 0.5f, 0f), Quaternion.identity, new Vector3(bladeWidth * 0.36f, handleH * 0.5f, bladeWidth * 0.36f));
            SpawnPrimitivePart("Pommel", sword.transform, PrimitiveType.Sphere, coreMat, new Vector3(0f, guardY + handleH + totalHeight * 0.025f, 0f), Quaternion.identity, Vector3.one * (bladeWidth * 0.58f));

            return sword;
        }

        // =================================================================================================
        // 2C. HỆ LONG TỘC: LONG TRẢO XÉ ĐẤT (VUỐT RỒNG KHỔNG LỒ CÀO 3 VẾT NỨT DUNG NHAM 16M + PHUN TRÀO CỘT LỬA)
        // =================================================================================================
        public Coroutine CastDragonClawGroundRend(Vector3 exactTargetPos, Vector3 dir, float dmgMult)
        {
            EnsureAssets();
            Vector3 center = SnapToGround(exactTargetPos, exactTargetPos.y);
            Vector3 flatDir = Vector3.ProjectOnPlane(dir, Vector3.up);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
            return StartCoroutine(DragonClawGroundRendRoutine(center, flatDir.normalized, dmgMult));
        }

        private IEnumerator DragonClawGroundRendRoutine(Vector3 center, Vector3 forwardDir, float dmgMult)
        {
            var root = new GameObject("VFX_LongTraoXeDat");
            root.transform.position = center;
            root.transform.rotation = Quaternion.LookRotation(forwardDir, Vector3.up);
            var mats = new List<Material>();

            Color lavaRed = new Color(1.0f, 0.24f, 0.06f, 0.96f);
            Color solarGold = new Color(1.0f, 0.84f, 0.22f, 0.96f);
            Color hotWhite = new Color(1.0f, 0.96f, 0.72f, 0.98f);

            var matScalePbr = CreatePbrMat(new Color(0.75f, 0.12f, 0.06f), new Color(1.0f, 0.25f, 0.05f) * 1.6f, PbrSurfaceKind.DragonScale, 0.35f, 0.65f, 2f); mats.Add(matScalePbr);
            var matGoldPbr = CreatePbrMat(new Color(0.95f, 0.74f, 0.16f), new Color(1.0f, 0.76f, 0.18f) * 1.3f, PbrSurfaceKind.ForgedMetal, 0.85f, 0.85f, 1.5f); mats.Add(matGoldPbr);
            var matClawFire = CreateAdditiveMat(solarGold, 3130); mats.Add(matClawFire);
            var matCrackChar = CreateAlphaMat(new Color(0.06f, 0.02f, 0.02f, 0.92f), 3050); mats.Add(matCrackChar);
            var matCrackLava = CreateAdditiveMat(lavaRed, 3115); mats.Add(matCrackLava);
            var matCrackCore = CreateAdditiveMat(hotWhite, 3122); mats.Add(matCrackCore);
            var matEruptFire = CreateAdditiveMat(new Color(1.0f, 0.42f, 0.08f, 0.92f), 3128); mats.Add(matEruptFire);
            var matEruptGold = CreateAdditiveMat(solarGold, 3134); mats.Add(matEruptGold);
            var matSmoke = CreateAlphaMat(new Color(0.08f, 0.03f, 0.03f, 0.76f), 3060); mats.Add(matSmoke);

            float rendLen = 16.0f;
            float[] laneX = { -2.4f, 0f, 2.4f };

            // Dựng 2 Chân Rồng Đông Phương 3D cào chéo chữ X (-24° và +24°) tạo 6 vết nứt dung nham giao nhau rực cháy!
            var slashGroupR = new GameObject("DragonSlashRight");
            slashGroupR.transform.SetParent(root.transform, false);
            slashGroupR.transform.localRotation = Quaternion.Euler(0f, -24f, 0f);

            var slashGroupL = new GameObject("DragonSlashLeft");
            slashGroupL.transform.SetParent(root.transform, false);
            slashGroupL.transform.localRotation = Quaternion.Euler(0f, 24f, 0f);

            var clawLegR = BuildGiantDragonClaw("GiantDragonLeg_Right", slashGroupR.transform, matScalePbr, matGoldPbr, matClawFire, matEruptFire);
            var clawLegL = BuildGiantDragonClaw("GiantDragonLeg_Left", slashGroupL.transform, matScalePbr, matGoldPbr, matClawFire, matEruptFire);
            clawLegR.transform.localPosition = new Vector3(0.6f, 11.5f, -rendLen * 0.5f - 4.0f);
            clawLegR.transform.localRotation = Quaternion.Euler(-30f, 0f, -8f);
            clawLegL.transform.localPosition = new Vector3(-0.6f, 11.5f, -rendLen * 0.5f - 4.0f);
            clawLegL.transform.localRotation = Quaternion.Euler(-30f, 0f, 8f);
            clawLegL.SetActive(false);

            // 6 Rãnh nứt dung nham (3 rãnh của Chân Phải + 3 rãnh của Chân Trái tạo chữ X khổng lồ)
            var crackChars = new Transform[6];
            var crackLavas = new Transform[6];
            var crackCores = new Transform[6];
            for (int g = 0; g < 2; g++)
            {
                Transform parentG = g == 0 ? slashGroupR.transform : slashGroupL.transform;
                float yBoost = g * 0.02f;
                for (int i = 0; i < 3; i++)
                {
                    int idx = g * 3 + i;
                    float zStart = -rendLen * 0.5f;
                    crackChars[idx] = SpawnPrimitivePart($"CrackChar_{idx}", parentG, PrimitiveType.Cube, matCrackChar, new Vector3(laneX[i], 0.08f + yBoost, zStart), Quaternion.identity, new Vector3(1.50f, 0.08f, 0.01f)).transform;
                    crackLavas[idx] = SpawnPrimitivePart($"CrackLava_{idx}", parentG, PrimitiveType.Cube, matCrackLava, new Vector3(laneX[i], 0.14f + yBoost, zStart), Quaternion.identity, new Vector3(0.86f, 0.10f, 0.01f)).transform;
                    crackCores[idx] = SpawnPrimitivePart($"CrackCore_{idx}", parentG, PrimitiveType.Cube, matCrackCore, new Vector3(laneX[i], 0.19f + yBoost, zStart), Quaternion.identity, new Vector3(0.32f, 0.10f, 0.01f)).transform;
                }
            }

            var light = SpawnTempLight(root.transform, new Vector3(0f, 3.2f, 0f), new Color(1f, 0.48f, 0.12f), 28f, 32f);

            // === GIAI ĐOẠN 1: 2 CHÂN RỒNG LẦN LƯỢT BỔ CÀO CHÉO CHỮ X (Chân Phải trước, Chân Trái nối tiếp sau 0.16s!) ===
            var hitR = new HashSet<ProceduralEnemy>();
            var hitL = new HashSet<ProceduralEnemy>();
            float totalSwipeDur = 0.56f;
            float leftStartDelay = 0.16f;
            float legDur = 0.38f;

            void AnimateLegSwipe(Transform legTr, Transform groupTr, int crackOffset, float localT, float rollSign, HashSet<ProceduralEnemy> hitSet)
            {
                if (localT < 0f) return;
                if (!legTr.gameObject.activeSelf && localT < legDur) legTr.gameObject.SetActive(true);
                if (localT >= legDur)
                {
                    if (legTr.gameObject.activeSelf) legTr.gameObject.SetActive(false);
                    return;
                }

                float windupT = 0.11f;
                if (localT < windupT)
                {
                    float wu = Mathf.Clamp01(localT / windupT);
                    float ease = 1f - Mathf.Pow(1f - wu, 2f);
                    legTr.localPosition = new Vector3(rollSign * 0.4f, Mathf.Lerp(11.5f, 5.8f, ease), Mathf.Lerp(-rendLen * 0.5f - 4.0f, -rendLen * 0.5f - 1.0f, ease));
                    legTr.localRotation = Quaternion.Euler(Mathf.Lerp(-30f, 18f, ease), 0f, rollSign * -10f);
                }
                else
                {
                    float su = Mathf.Clamp01((localT - windupT) / (legDur - windupT));
                    float ease = 1f - Mathf.Pow(1f - su, 2.2f);
                    float curZ = Mathf.Lerp(-rendLen * 0.5f, rendLen * 0.5f, ease);
                    float curLen = Mathf.Max(0.2f, curZ + rendLen * 0.5f);

                    float clawY = su < 0.72f ? Mathf.Lerp(2.5f, 1.85f, su / 0.72f) : Mathf.Lerp(1.85f, 5.6f, (su - 0.72f) / 0.28f);
                    float pitch = su < 0.72f ? Mathf.Lerp(22f, 6f, su / 0.72f) : Mathf.Lerp(6f, -34f, (su - 0.72f) / 0.28f);
                    legTr.localPosition = new Vector3(0f, clawY, curZ);
                    legTr.localRotation = Quaternion.Euler(pitch, 0f, rollSign * -8f);

                    float yBoost = (crackOffset > 0 ? 0.02f : 0f);
                    for (int i = 0; i < 3; i++)
                    {
                        int idx = crackOffset + i;
                        float midZ = -rendLen * 0.5f + curLen * 0.5f;
                        crackChars[idx].localPosition = new Vector3(laneX[i], 0.08f + yBoost, midZ);
                        crackChars[idx].localScale = new Vector3(1.58f, 0.08f, curLen);
                        crackLavas[idx].localPosition = new Vector3(laneX[i], 0.14f + yBoost, midZ);
                        crackLavas[idx].localScale = new Vector3(0.90f, 0.10f, curLen);
                        crackCores[idx].localPosition = new Vector3(laneX[i], 0.19f + yBoost, midZ);
                        crackCores[idx].localScale = new Vector3(0.35f, 0.10f, curLen);
                    }

                    Vector3 worldClaw = groupTr.TransformPoint(new Vector3(0f, 0f, curZ));
                    foreach (var e in ProceduralEnemy.ActiveEnemies)
                    {
                        if (e == null || e.IsDead || hitSet.Contains(e)) continue;
                        if (Vector3.Distance(e.transform.position, worldClaw) <= 5.4f)
                        {
                            hitSet.Add(e);
                            e.TakeDamage(62f * dmgMult);
                            e.ApplyStun(0.55f);
                            e.ApplyBurn(3.5f, 10f * dmgMult);
                        }
                    }
                }
            }

            for (float t = 0f; t < totalSwipeDur; t += Time.deltaTime)
            {
                AnimateLegSwipe(clawLegR.transform, slashGroupR.transform, 0, t, 1f, hitR);
                AnimateLegSwipe(clawLegL.transform, slashGroupL.transform, 3, t - leftStartDelay, -1f, hitL);
                yield return null;
            }

            clawLegR.SetActive(false);
            clawLegL.SetActive(false);

            // Tích tụ năng lượng trên cả 6 vết nứt chữ X (0.26s)
            float chargeDur = 0.26f;
            for (float t = 0f; t < chargeDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / chargeDur);
                float pulse = 1.0f + Mathf.Sin(u * Mathf.PI * 5f) * 0.22f;
                for (int i = 0; i < 6; i++)
                {
                    crackLavas[i].localScale = new Vector3(0.92f * pulse, 0.12f, rendLen);
                    crackCores[i].localScale = new Vector3(0.42f * pulse, 0.14f, rendLen);
                }
                SetMatColor(matCrackLava, Color.Lerp(lavaRed, solarGold, u));
                light.intensity = Mathf.Lerp(28f, 70f, u);
                yield return null;
            }

            // === GIAI ĐOẠN 3: 6 VẾT NỨT CHỮ X PHUN TRÀO GAI NHAM THẠCH TRỒI ĐẤT + LƯỠI LỬA PHỤT THẲNG + ĐÁ DUNG NHAM VĂNG (KHÔNG XOÁY TRÒN!) ===
            var matVolcanicRock = CreatePbrMat(new Color(0.10f, 0.04f, 0.04f), new Color(1.0f, 0.28f, 0.04f) * 1.9f, PbrSurfaceKind.RoughStone, 0.2f, 0.35f, 2f); mats.Add(matVolcanicRock);

            var rockSpikes = new List<(Transform tr, float delay, Vector3 targetScale)>(20);
            var flameBlades = new List<(Transform tr, float delay, Vector3 targetScale)>(18);
            var magmaBolts = new List<Transform>(8);
            var rockChunks = new List<(Transform tr, Vector3 vel, Vector3 spin)>(18);

            for (int g = 0; g < 2; g++)
            {
                Transform parentG = g == 0 ? slashGroupR.transform : slashGroupL.transform;
                for (int step = 0; step < 5; step++)
                {
                    float zPos = Mathf.Lerp(-rendLen * 0.44f, rendLen * 0.44f, step / 4f);
                    float delay = step * 0.045f + g * 0.04f;

                    // Gai đá nham thạch đen rực lửa đâm vọt xéo từ kẽ nứt đất lên (2 bên rãnh)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float xOff = side * 2.35f;
                        float spikeH = Random.Range(4.2f, 7.6f);
                        Quaternion tilt = Quaternion.Euler(Random.Range(-18f, 18f), Random.Range(0f, 360f), side * Random.Range(-22f, -8f));
                        var sp = SpawnMeshPart($"MagmaSpike_{g}_{step}_{side}", parentG, _shardMesh, matVolcanicRock,
                            new Vector3(xOff, -0.3f, zPos), tilt * Quaternion.Euler(-90f, 0f, 0f), new Vector3(1.1f, 1.1f, 0.1f));
                        rockSpikes.Add((sp.transform, delay, new Vector3(Random.Range(0.95f, 1.45f), Random.Range(0.95f, 1.45f), spikeH)));
                    }

                    // Lưỡi lửa dung nham sắc nhọn phụt thẳng đứng lên trời dọc theo vết nứt (không xoay tròn!)
                    float fH = Random.Range(8.5f, 12.8f);
                    var fb = SpawnMeshPart($"FlameJet_{g}_{step}", parentG, _bladeMesh, ((step + g) % 2 == 0 ? matEruptGold : matEruptFire),
                        new Vector3(Random.Range(-0.9f, 0.9f), 0.1f, zPos), Quaternion.Euler(180f, Random.Range(0f, 180f), 0f), new Vector3(2.2f, 0.1f, 0.8f));
                    flameBlades.Add((fb.transform, delay, new Vector3(Random.Range(1.8f, 2.8f), fH, Random.Range(0.8f, 1.4f))));
                }
            }

            // Tâm giao nhau chữ X: Cụm đại gai nham thạch + lưỡi lửa lõi trắng-vàng bùng cao 15m!
            for (int c = 0; c < 4; c++)
            {
                float ang = c * 90f + 45f;
                var cf = SpawnMeshPart($"CenterFlameBlade_{c}", root.transform, _bladeMesh, c % 2 == 0 ? matCrackCore : matEruptGold,
                    new Vector3(0f, 0.15f, 0f), Quaternion.Euler(180f, ang, 0f), new Vector3(3.4f, 0.2f, 1.2f));
                flameBlades.Add((cf.transform, 0.02f, new Vector3(3.6f, 14.8f, 1.3f)));
            }

            // 8 tia lửa nứt zic-zac giật thẳng từ kẽ nứt chữ X lên trời
            for (int i = 0; i < 8; i++)
            {
                float ang = i * Mathf.PI * 2f / 8f;
                var b = SpawnMeshPart($"MagmaCrackBolt_{i}", root.transform, _boltMesh, (i & 1) == 0 ? matEruptGold : matCrackLava,
                    new Vector3(Mathf.Cos(ang) * 2.4f, 0.2f, Mathf.Sin(ang) * 2.4f),
                    Quaternion.Euler(Random.Range(-18f, 18f), ang * Mathf.Rad2Deg, Random.Range(-18f, 18f)),
                    new Vector3(0.85f, Random.Range(9f, 13.5f), 0.85f));
                magmaBolts.Add(b.transform);
            }

            // 18 tảng đá dung nham & mảnh lửa vỡ đất văng tung tóe theo quỹ đạo parabol
            for (int i = 0; i < 18; i++)
            {
                float ang = i * Mathf.PI * 2f / 18f + Random.Range(-0.15f, 0.15f);
                Vector3 v = new Vector3(Mathf.Cos(ang) * Random.Range(4.5f, 10.5f), Random.Range(11f, 19f), Mathf.Sin(ang) * Random.Range(4.5f, 10.5f));
                bool isRock = (i % 3 != 0);
                var chunk = SpawnMeshPart($"LavaDebris_{i}", root.transform, isRock ? _meteorMesh : _shardMesh,
                    isRock ? matVolcanicRock : matEruptGold,
                    new Vector3(Random.Range(-3.5f, 3.5f), 0.5f, Random.Range(-4.5f, 4.5f)),
                    Random.rotation,
                    Vector3.one * (isRock ? Random.Range(0.42f, 0.88f) : 0.48f));
                rockChunks.Add((chunk.transform, v, new Vector3(Random.Range(-260f, 260f), Random.Range(-260f, 260f), Random.Range(-260f, 260f))));
            }

            // Chỉ 1 làn sóng chấn động mặt đất nhẹ gọn ở tâm giao nhau + khói tro đen bốc thẳng
            var centerShock = SpawnMeshPart("CenterGroundShock", root.transform, _ringMesh, matEruptGold, new Vector3(0f, 0.35f, 0f), Quaternion.identity, Vector3.one * 1.2f);
            var smokes = new List<(Transform tr, Vector3 vel)>(8);
            for (int i = 0; i < 8; i++)
            {
                float ang = i * Mathf.PI * 2f / 8f;
                var sm = SpawnMeshPart($"RendSmoke_{i}", root.transform, _meteorMesh, matSmoke, new Vector3(Mathf.Cos(ang) * 2.8f, 1.2f, Mathf.Sin(ang) * 3.2f), Random.rotation, Vector3.one * 1.5f);
                smokes.Add((sm.transform, new Vector3(Mathf.Cos(ang) * 1.8f, Random.Range(5.0f, 8.2f), Mathf.Sin(ang) * 1.8f)));
            }

            // Sát thương phun trào chí mạng toàn bộ vùng chữ X!
            light.intensity = 88f;
            light.range = 38f;
            foreach (var e in ProceduralEnemy.ActiveEnemies)
            {
                if (e == null || e.IsDead) continue;
                if (Vector3.Distance(e.transform.position, center) <= 10.2f)
                {
                    e.TakeDamage(275f * dmgMult, false, true);
                    e.ApplyBurn(4.5f, 18f * dmgMult);
                    e.ApplyStun(1.50f);
                }
            }

            float eruptDur = 1.05f;
            for (float t = 0f; t < eruptDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / eruptDur);
                float a = 1f - u;
                float easeAll = 1f - Mathf.Pow(1f - u, 3f);

                // Gai đá nham thạch đâm trồi lên cực gắt rồi chìm dần ở cuối
                for (int i = 0; i < rockSpikes.Count; i++)
                {
                    var sp = rockSpikes[i];
                    float lt = Mathf.Max(0f, t - sp.delay);
                    float lu = Mathf.Clamp01(lt / 0.16f);
                    float pop = 1f - Mathf.Pow(1f - lu, 3f);
                    float sink = u > 0.68f ? Mathf.InverseLerp(1f, 0.68f, u) : 1f;
                    sp.tr.localScale = new Vector3(sp.targetScale.x * sink, sp.targetScale.y * sink, sp.targetScale.z * pop * sink);
                }

                // Lưỡi lửa phụt vọt thẳng đứng lên cao rồi thu hẹp tắt dần (không xoay tròn!)
                for (int i = 0; i < flameBlades.Count; i++)
                {
                    var fb = flameBlades[i];
                    float lt = Mathf.Max(0f, t - fb.delay);
                    float lu = Mathf.Clamp01(lt / 0.20f);
                    float burst = 1f - Mathf.Pow(1f - lu, 3f);
                    float fadeOut = u > 0.45f ? Mathf.InverseLerp(1f, 0.45f, u) : 1f;
                    float curH = fb.targetScale.y * burst;
                    fb.tr.localPosition = new Vector3(fb.tr.localPosition.x, curH, fb.tr.localPosition.z);
                    fb.tr.localScale = new Vector3(fb.targetScale.x * fadeOut, curH, fb.targetScale.z * fadeOut);
                }

                // Tia lửa nứt chớp tắt nhanh trong 0.42s đầu
                float boltScale = Mathf.Clamp01(1f - t / 0.42f);
                for (int i = 0; i < magmaBolts.Count; i++)
                    magmaBolts[i].localScale = new Vector3(0.85f * boltScale, magmaBolts[i].localScale.y, 0.85f * boltScale);

                // Tảng đá nham thạch văng lên rơi xuống tự nhiên
                for (int i = 0; i < rockChunks.Count; i++)
                {
                    var d = rockChunks[i];
                    d.vel += Vector3.down * 30f * Time.deltaTime;
                    d.tr.localPosition += d.vel * Time.deltaTime;
                    d.tr.Rotate(d.spin * Time.deltaTime);
                    if (u > 0.65f) d.tr.localScale *= Mathf.Max(0.85f, 1f - 3f * Time.deltaTime);
                    rockChunks[i] = d;
                }

                centerShock.transform.localScale = Vector3.one * Mathf.Lerp(1.2f, 13.5f, easeAll);

                for (int i = 0; i < smokes.Count; i++)
                {
                    var sm = smokes[i];
                    sm.tr.localPosition += sm.vel * (1f - u * 0.5f) * Time.deltaTime;
                    sm.tr.localScale = Vector3.one * Mathf.Lerp(1.5f, 4.4f, u);
                }

                SetMatColor(matEruptFire, new Color(1.0f, 0.42f, 0.08f, 0.92f * a));
                SetMatColor(matEruptGold, new Color(solarGold.r, solarGold.g, solarGold.b, 0.96f * a));
                SetMatColor(matCrackChar, new Color(0.06f, 0.02f, 0.02f, 0.92f * a));
                SetMatColor(matCrackLava, new Color(solarGold.r, solarGold.g, solarGold.b, 0.95f * a));
                SetMatColor(matCrackCore, new Color(hotWhite.r, hotWhite.g, hotWhite.b, 0.98f * a));
                SetMatColor(matSmoke, new Color(0.08f, 0.03f, 0.03f, 0.72f * a));
                light.intensity = 88f * a * a;
                yield return null;
            }

            CleanupVfx(root, mats);
        }

        private GameObject BuildGiantDragonClaw(string name, Transform parent, Material scaleMat, Material goldMat, Material fireClawMat, Material maneFireMat)
        {
            var leg = new GameObject(name);
            leg.transform.SetParent(parent, false);

            // 1. ĐÙI / BẮP CHÂN RỒNG TRÊN (Vạm vỡ nghiêng về phía sau trên cao)
            var upperLeg = new GameObject("DragonUpperLeg");
            upperLeg.transform.SetParent(leg.transform, false);
            upperLeg.transform.localPosition = new Vector3(0f, 7.6f, -5.8f);
            upperLeg.transform.localRotation = Quaternion.Euler(34f, 0f, 0f);
            SpawnPrimitivePart("ThighMuscle", upperLeg.transform, PrimitiveType.Capsule, scaleMat, Vector3.zero, Quaternion.identity, new Vector3(3.1f, 3.8f, 3.3f), true);
            SpawnPrimitivePart("ThighScaleRidge", upperLeg.transform, PrimitiveType.Cube, goldMat, new Vector3(0f, 0.2f, -1.55f), Quaternion.identity, new Vector3(1.1f, 5.2f, 0.65f), true);
            // 3 Gai sống chân rồng dọc bắp đùi
            for (int s = 0; s < 3; s++)
                SpawnMeshPart($"ThighSpike_{s}", upperLeg.transform, _curvedTalonMesh, goldMat, new Vector3(0f, 1.8f - s * 1.7f, -1.65f), Quaternion.Euler(-135f, 0f, 0f), new Vector3(0.42f, 0.42f, 1.35f));

            // 2. KHỚP KHUỶU CHÂN RỒNG + GAI KHUỶU CONG NGƯỢC & BỜM LỬA RỒNG
            Vector3 elbowPos = new Vector3(0f, 5.0f, -3.7f);
            SpawnPrimitivePart("ElbowJoint", leg.transform, PrimitiveType.Sphere, scaleMat, elbowPos, Quaternion.identity, new Vector3(3.05f, 2.85f, 3.15f), true);
            SpawnPrimitivePart("ElbowArmorPlate", leg.transform, PrimitiveType.Sphere, goldMat, elbowPos + new Vector3(0f, 0.2f, -1.1f), Quaternion.identity, new Vector3(2.2f, 2.1f, 1.3f), true);
            // Gai khuỷu rồng cong ngược uy lực + 3 chùm bờm lửa phất phía sau
            SpawnMeshPart("ElbowSpur", leg.transform, _curvedTalonMesh, fireClawMat, elbowPos + new Vector3(0f, 0.1f, -1.5f), Quaternion.Euler(-145f, 0f, 0f), new Vector3(0.75f, 0.75f, 2.65f));
            SpawnMeshPart("ElbowManeL", leg.transform, _shardMesh, maneFireMat, elbowPos + new Vector3(-1.1f, 0.4f, -1.8f), Quaternion.Euler(-28f, -18f, 0f), new Vector3(0.55f, 0.55f, 3.2f));
            SpawnMeshPart("ElbowManeC", leg.transform, _shardMesh, fireClawMat, elbowPos + new Vector3(0f, 0.7f, -2.1f), Quaternion.Euler(-20f, 0f, 0f), new Vector3(0.65f, 0.65f, 3.8f));
            SpawnMeshPart("ElbowManeR", leg.transform, _shardMesh, maneFireMat, elbowPos + new Vector3(1.1f, 0.4f, -1.8f), Quaternion.Euler(-28f, 18f, 0f), new Vector3(0.55f, 0.55f, 3.2f));

            // 3. CẲNG CHÂN RỒNG (Cơ bắp thuôn vươn tới bàn chân + vòng vảy vàng cổ chân + dải lửa xoắn)
            var forearm = new GameObject("DragonForearm");
            forearm.transform.SetParent(leg.transform, false);
            forearm.transform.localPosition = new Vector3(0f, 2.95f, -2.05f);
            forearm.transform.localRotation = Quaternion.Euler(42f, 0f, 0f);
            SpawnPrimitivePart("ForearmCore", forearm.transform, PrimitiveType.Capsule, scaleMat, Vector3.zero, Quaternion.identity, new Vector3(2.55f, 3.2f, 2.65f), true);
            SpawnPrimitivePart("ForearmBelt1", forearm.transform, PrimitiveType.Cylinder, goldMat, new Vector3(0f, -1.35f, 0f), Quaternion.identity, new Vector3(2.85f, 0.36f, 2.95f), true);
            SpawnPrimitivePart("ForearmBelt2", forearm.transform, PrimitiveType.Cylinder, goldMat, new Vector3(0f, 0.55f, 0f), Quaternion.identity, new Vector3(2.75f, 0.28f, 2.85f), true);
            SpawnMeshPart("ForearmFlameHelix", forearm.transform, _helixMesh, maneFireMat, new Vector3(0f, -2.2f, 0f), Quaternion.identity, new Vector3(1.95f, 4.6f, 1.95f));

            // 4. BÀN CHÂN RỒNG (Mu bàn chân cơ bắp tròn rộng + 3 lớp giáp vảy vàng)
            SpawnPrimitivePart("PawPalm", leg.transform, PrimitiveType.Sphere, scaleMat, new Vector3(0f, 1.15f, -0.35f), Quaternion.identity, new Vector3(4.85f, 2.15f, 3.35f), true);
            SpawnPrimitivePart("PawArmorTop", leg.transform, PrimitiveType.Cube, goldMat, new Vector3(0f, 2.02f, -0.55f), Quaternion.Euler(14f, 0f, 0f), new Vector3(3.8f, 0.45f, 2.4f), true);
            SpawnPrimitivePart("PawPadUnder", leg.transform, PrimitiveType.Sphere, maneFireMat, new Vector3(0f, 0.35f, -0.35f), Quaternion.identity, new Vector3(3.6f, 0.65f, 2.4f));

            // 5. BA NGÓN CHÂN RỒNG TRƯỚC (Mỗi ngón 3 đốt gồ ghề khớp vảy vàng + Móng Vuốt Cong Lưỡi Liềm dài 3.9m!)
            float[] toeX = { -2.25f, 0f, 2.25f };
            float[] toeYaw = { -14f, 0f, 14f };
            float[] toeScale = { 0.94f, 1.12f, 0.94f };
            for (int i = 0; i < 3; i++)
            {
                float sc = toeScale[i];
                var toe = new GameObject($"DragonToe_{i}");
                toe.transform.SetParent(leg.transform, false);
                toe.transform.localPosition = new Vector3(toeX[i], 1.10f, 0.75f);
                toe.transform.localRotation = Quaternion.Euler(12f, toeYaw[i], 0f);

                // Đốt 1 (gốc ngón to khỏe)
                SpawnPrimitivePart("Phalanx1", toe.transform, PrimitiveType.Capsule, scaleMat, new Vector3(0f, -0.05f, 0.75f * sc), Quaternion.Euler(90f, 0f, 0f), new Vector3(1.12f * sc, 1.05f * sc, 1.08f * sc), true);
                SpawnPrimitivePart("Knuckle1", toe.transform, PrimitiveType.Sphere, goldMat, new Vector3(0f, 0.15f, 1.45f * sc), Quaternion.identity, new Vector3(1.25f * sc, 1.05f * sc, 1.15f * sc), true);

                // Đốt 2 (uốn chúi xuống mặt đất)
                var midJoint = new GameObject("MidJoint");
                midJoint.transform.SetParent(toe.transform, false);
                midJoint.transform.localPosition = new Vector3(0f, 0.05f, 1.48f * sc);
                midJoint.transform.localRotation = Quaternion.Euler(26f, 0f, 0f);
                SpawnPrimitivePart("Phalanx2", midJoint.transform, PrimitiveType.Capsule, scaleMat, new Vector3(0f, 0f, 0.72f * sc), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.92f * sc, 0.92f * sc, 0.92f * sc), true);
                SpawnPrimitivePart("Knuckle2", midJoint.transform, PrimitiveType.Sphere, goldMat, new Vector3(0f, 0.10f, 1.38f * sc), Quaternion.identity, new Vector3(1.02f * sc, 0.92f * sc, 0.98f * sc), true);

                // Móng Vuốt Rồng Cong Lưỡi Liềm 2 lớp (Lõi vàng kim PBR + Viền lửa rồng phát sáng sắc nhọn!)
                SpawnMeshPart("TalonCore", midJoint.transform, _curvedTalonMesh, goldMat, new Vector3(0f, 0.02f, 1.38f * sc), Quaternion.Euler(14f, 0f, 0f), new Vector3(0.76f * sc, 0.85f * sc, 3.65f * sc));
                SpawnMeshPart("TalonFireEdge", midJoint.transform, _curvedTalonMesh, fireClawMat, new Vector3(0f, -0.04f, 1.42f * sc), Quaternion.Euler(16f, 0f, 0f), new Vector3(0.94f * sc, 1.02f * sc, 3.95f * sc));
            }

            // 6. NGÓN CỰA SAU (Dewclaw đặc trưng chân rồng, mọc ngược phía sau cổ chân)
            var dewclaw = new GameObject("DragonDewclaw");
            dewclaw.transform.SetParent(leg.transform, false);
            dewclaw.transform.localPosition = new Vector3(0f, 1.15f, -1.75f);
            dewclaw.transform.localRotation = Quaternion.Euler(24f, 180f, 0f);
            SpawnPrimitivePart("DewSeg", dewclaw.transform, PrimitiveType.Capsule, scaleMat, new Vector3(0f, 0f, 0.55f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.85f, 0.78f, 0.85f), true);
            SpawnMeshPart("DewTalon", dewclaw.transform, _curvedTalonMesh, fireClawMat, new Vector3(0f, 0f, 1.05f), Quaternion.Euler(18f, 0f, 0f), new Vector3(0.58f, 0.65f, 2.25f));

            return leg;
        }

        // =================================================================================================
        // 2A. HỆ LONG TỘC: SONG LONG PHÁ THIÊN (VẪN GIỮ SẴN ĐỂ CHUYỂN ĐỔI NHANH KHI CẦN)
        // =================================================================================================
        public Coroutine CastTwinDragonBreakSky(Vector3 startPos, Vector3 exactTargetPos, float dmgMult)
        {
            EnsureAssets();
            Vector3 target = SnapToGround(exactTargetPos, startPos.y);
            return StartCoroutine(TwinDragonBreakSkyRoutine(startPos + Vector3.up * 1.4f, target + Vector3.up * 1.4f, dmgMult));
        }

        private IEnumerator TwinDragonBreakSkyRoutine(Vector3 startPos, Vector3 endPos, float dmgMult)
        {
            var root = new GameObject("VFX_SongLongPhaThien");
            root.transform.position = startPos;
            var mats = new List<Material>();

            Vector3 travel = endPos - startPos;
            float dist = Mathf.Clamp(travel.magnitude, 11f, 25f);
            Vector3 fwd = travel.sqrMagnitude > 0.01f ? travel.normalized : transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            if (right.sqrMagnitude < 0.01f) right = Vector3.right;
            Vector3 up = Vector3.Cross(fwd, right).normalized;
            Vector3 actualEnd = startPos + fwd * dist;

            Color redCol = new Color(1.0f, 0.20f, 0.08f, 0.96f);
            Color goldCol = new Color(1.0f, 0.82f, 0.18f, 0.96f);

            var matRedScale = CreatePbrMat(new Color(0.85f, 0.14f, 0.06f), redCol * 2.2f, PbrSurfaceKind.DragonScale, 0.35f, 0.65f, 2f); mats.Add(matRedScale);
            var matGoldScale = CreatePbrMat(new Color(0.95f, 0.72f, 0.14f), goldCol * 2.1f, PbrSurfaceKind.DragonScale, 0.65f, 0.80f, 2f); mats.Add(matGoldScale);
            var matRedGlow = CreateAdditiveMat(redCol, 3125); mats.Add(matRedGlow);
            var matGoldGlow = CreateAdditiveMat(goldCol, 3128); mats.Add(matGoldGlow);
            var matWhiteCore = CreateAdditiveMat(new Color(1.0f, 0.96f, 0.80f, 0.98f), 3135); mats.Add(matWhiteCore);

            // Cổng Long Ấn sau lưng nhân vật lúc xuất chiêu
            var launchRing = SpawnMeshPart("LaunchRing", root.transform, _ringMesh, matRedGlow, Vector3.zero, Quaternion.LookRotation(fwd) * Quaternion.Euler(90f, 0f, 0f), Vector3.one * 3.8f);
            var launchOcta = SpawnMeshPart("LaunchOcta", root.transform, _octagramMesh, matGoldGlow, fwd * 0.2f, Quaternion.LookRotation(fwd) * Quaternion.Euler(90f, 0f, 0f), Vector3.one * 3.4f);

            // Dựng 2 con Rồng Đông Phương 12 đốt (Hỏa Long Đỏ + Hoàng Kim Long)
            const int segCount = 12;
            Transform[] redSegs = BuildEnergyDragonSegments("RedDragon", root.transform, matRedScale, matGoldGlow, segCount);
            Transform[] goldSegs = BuildEnergyDragonSegments("GoldDragon", root.transform, matGoldScale, matRedGlow, segCount);
            var flightLight = SpawnTempLight(root.transform, Vector3.zero, new Color(1f, 0.52f, 0.14f), 34f, 22f);

            var hitAlongPath = new HashSet<ProceduralEnemy>();
            float flightDur = Mathf.Clamp(dist / 28f, 0.42f, 0.82f);

            // === GIAI ĐOẠN 1: SONG LONG XOẮN KÉP DNA LAO VÚT XUYÊN TỚI TÂM NGẮM ===
            for (float t = 0f; t < flightDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / flightDur);
                float headDist = u * dist;
                float helixR = Mathf.Sin(u * Mathf.PI) * 2.25f + 0.45f; // Phình rộng ở giữa, chụm đầu ở đích!

                for (int i = 0; i < segCount; i++)
                {
                    float segDist = Mathf.Max(0f, headDist - i * 0.88f);
                    float phase = segDist * 0.55f - t * 9.5f;
                    float rLocal = helixR * Mathf.Lerp(1.0f, 0.55f, i / (float)segCount);

                    Vector3 basePos = startPos + fwd * segDist;
                    Vector3 offset1 = (right * Mathf.Cos(phase) + up * Mathf.Sin(phase)) * rLocal;
                    Vector3 offset2 = -offset1;

                    Vector3 p1 = basePos + offset1;
                    Vector3 p2 = basePos + offset2;
                    redSegs[i].position = p1;
                    goldSegs[i].position = p2;

                    Vector3 tangent1 = fwd + (-right * Mathf.Sin(phase) + up * Mathf.Cos(phase)) * (rLocal * 0.55f);
                    Vector3 tangent2 = fwd - (-right * Mathf.Sin(phase) + up * Mathf.Cos(phase)) * (rLocal * 0.55f);
                    redSegs[i].rotation = Quaternion.LookRotation(tangent1.normalized, Vector3.up);
                    goldSegs[i].rotation = Quaternion.LookRotation(tangent2.normalized, Vector3.up);
                }

                Vector3 headCenter = startPos + fwd * headDist;
                flightLight.transform.position = headCenter;
                launchRing.transform.Rotate(0f, 0f, 220f * Time.deltaTime);
                launchOcta.transform.Rotate(0f, 0f, -260f * Time.deltaTime);

                // Cuốn đẩy & thiêu đốt quái dọc đường bay Song Long
                foreach (var e in ProceduralEnemy.ActiveEnemies)
                {
                    if (e == null || e.IsDead || hitAlongPath.Contains(e)) continue;
                    if (Vector3.Distance(e.transform.position, headCenter) <= 4.8f)
                    {
                        hitAlongPath.Add(e);
                        e.TakeDamage(95f * dmgMult);
                        e.ApplyBurn(4.0f, 12f * dmgMult);
                        e.transform.position += fwd * 2.2f;
                    }
                }
                yield return null;
            }

            for (int i = 0; i < segCount; i++)
            {
                redSegs[i].gameObject.SetActive(false);
                goldSegs[i].gameObject.SetActive(false);
            }
            launchRing.SetActive(false);
            launchOcta.SetActive(false);

            // === GIAI ĐOẠN 2: SONG LONG CHỤM ĐẦU NỔ BÙNG QUẢ CẦU LONG HỎA SONG SẮC ĐỎ–VÀNG ===
            Vector3 impactCenter = SnapToGround(actualEnd, endPos.y);
            foreach (var e in ProceduralEnemy.ActiveEnemies)
            {
                if (e == null || e.IsDead) continue;
                if (Vector3.Distance(e.transform.position, impactCenter) <= 10.5f)
                {
                    e.TakeDamage(280f * dmgMult, false, true);
                    e.ApplyBurn(4.5f, 18f * dmgMult);
                    e.ApplyStun(1.40f);
                    Vector3 push = Vector3.ProjectOnPlane(e.transform.position - impactCenter, Vector3.up).normalized;
                    if (push.sqrMagnitude > 0.01f) e.transform.position += push * 2.6f;
                }
            }

            Vector3 localImpact = impactCenter - startPos;
            var orbCore = SpawnPrimitivePart("TwinDragonCore", root.transform, PrimitiveType.Sphere, matWhiteCore, localImpact + Vector3.up * 1.6f, Quaternion.identity, Vector3.one * 2.0f);
            var orbOuter = SpawnPrimitivePart("TwinDragonFireOrb", root.transform, PrimitiveType.Sphere, matRedGlow, localImpact + Vector3.up * 1.6f, Quaternion.identity, Vector3.one * 3.0f);
            var waveRed = SpawnMeshPart("TwinWaveRed", root.transform, _ringMesh, matRedGlow, localImpact + Vector3.up * 0.45f, Quaternion.identity, Vector3.one * 1.5f);
            var waveGold = SpawnMeshPart("TwinWaveGold", root.transform, _ringMesh, matGoldGlow, localImpact + Vector3.up * 1.35f, Quaternion.identity, Vector3.one * 1.2f);
            var helixFire = SpawnMeshPart("TwinHelixPillar", root.transform, _helixMesh, matGoldGlow, localImpact + Vector3.up * 0.2f, Quaternion.identity, new Vector3(3.0f, 12f, 3.0f));

            var sparks = new List<(Transform tr, Vector3 vel)>(16);
            for (int i = 0; i < 16; i++)
            {
                float ang = i * Mathf.PI * 2f / 16f;
                Vector3 v = new Vector3(Mathf.Cos(ang), Random.Range(0.7f, 1.6f), Mathf.Sin(ang)).normalized * Random.Range(12f, 20f);
                var sh = SpawnMeshPart($"DragonSpark_{i}", root.transform, _shardMesh, (i & 1) == 0 ? matRedGlow : matGoldGlow, localImpact + Vector3.up * 1.5f, Quaternion.LookRotation(v), new Vector3(0.42f, 0.42f, 2.0f));
                sparks.Add((sh.transform, v));
            }

            flightLight.transform.position = impactCenter + Vector3.up * 2.5f;
            flightLight.intensity = 82f;
            flightLight.range = 36f;

            float expDur = 0.88f;
            for (float t = 0f; t < expDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / expDur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                float a = 1f - u;

                orbCore.transform.localScale = Vector3.one * Mathf.Lerp(2.5f, 8.8f, ease);
                orbOuter.transform.localScale = Vector3.one * Mathf.Lerp(3.5f, 12.2f, ease);
                waveRed.transform.localScale = Vector3.one * Mathf.Lerp(1.5f, 17.5f, ease);
                waveGold.transform.localScale = Vector3.one * Mathf.Lerp(1.2f, 14.2f, ease);
                helixFire.transform.Rotate(0f, 440f * Time.deltaTime, 0f);
                helixFire.transform.localScale = new Vector3(Mathf.Lerp(3.0f, 6.2f, ease), Mathf.Lerp(10f, 16.5f, ease), Mathf.Lerp(3.0f, 6.2f, ease));

                for (int i = 0; i < sparks.Count; i++)
                {
                    var s = sparks[i];
                    s.vel += Vector3.down * 25f * Time.deltaTime;
                    s.tr.localPosition += s.vel * Time.deltaTime;
                    s.tr.localScale = Vector3.Lerp(new Vector3(0.42f, 0.42f, 2.0f), Vector3.zero, u);
                    sparks[i] = s;
                }

                SetMatColor(matWhiteCore, new Color(1f, 0.96f, 0.80f, 0.98f * a * a));
                SetMatColor(matRedGlow, new Color(redCol.r, redCol.g, redCol.b, 0.96f * a));
                SetMatColor(matGoldGlow, new Color(goldCol.r, goldCol.g, goldCol.b, 0.96f * a));
                flightLight.intensity = 82f * a * a;
                yield return null;
            }

            CleanupVfx(root, mats);
        }

        private Transform[] BuildEnergyDragonSegments(string prefix, Transform parent, Material scaleMat, Material accentMat, int count)
        {
            var segs = new Transform[count];
            for (int i = 0; i < count; i++)
            {
                var seg = new GameObject($"{prefix}_Seg{i}");
                seg.transform.SetParent(parent, false);
                float t = i / (float)(count - 1);
                float r = Mathf.Lerp(1.05f, 0.24f, t);

                if (i == 0)
                {
                    // Đầu rồng 3D có mõm, 2 sừng & 2 mắt phát sáng
                    SpawnPrimitivePart("Skull", seg.transform, PrimitiveType.Cube, scaleMat, Vector3.zero, Quaternion.identity, new Vector3(1.15f, 0.95f, 1.55f));
                    SpawnPrimitivePart("Snout", seg.transform, PrimitiveType.Cube, scaleMat, new Vector3(0f, -0.10f, 1.05f), Quaternion.identity, new Vector3(0.76f, 0.56f, 0.95f));
                    SpawnMeshPart("HornL", seg.transform, _shardMesh, accentMat, new Vector3(-0.42f, 0.52f, -0.25f), Quaternion.Euler(-38f, -15f, 0f), new Vector3(0.24f, 0.24f, 1.35f));
                    SpawnMeshPart("HornR", seg.transform, _shardMesh, accentMat, new Vector3(0.42f, 0.52f, -0.25f), Quaternion.Euler(-38f, 15f, 0f), new Vector3(0.24f, 0.24f, 1.35f));
                    SpawnPrimitivePart("EyeL", seg.transform, PrimitiveType.Sphere, accentMat, new Vector3(-0.48f, 0.16f, 0.45f), Quaternion.identity, Vector3.one * 0.26f);
                    SpawnPrimitivePart("EyeR", seg.transform, PrimitiveType.Sphere, accentMat, new Vector3(0.48f, 0.16f, 0.45f), Quaternion.identity, Vector3.one * 0.26f);
                }
                else
                {
                    SpawnPrimitivePart("Body", seg.transform, PrimitiveType.Sphere, scaleMat, Vector3.zero, Quaternion.identity, new Vector3(r * 1.15f, r * 1.05f, r * 1.45f));
                    if ((i & 1) == 1)
                        SpawnMeshPart("SpineFin", seg.transform, _shardMesh, accentMat, new Vector3(0f, r * 0.55f, 0f), Quaternion.Euler(-70f, 0f, 0f), new Vector3(0.18f, 0.18f, r * 1.05f));
                }
                segs[i] = seg.transform;
            }
            return segs;
        }

        // =================================================================================================
        // 2B. HỆ LONG TỘC: HỎA LONG THIÊN VẪN (VẪN GIỮ SẴN ĐỂ CHUYỂN ĐỔI NHANH KHI CẦN)
        // =================================================================================================
        public Coroutine CastFireDragonMeteorShower(Vector3 exactCenter, float dmgMult)
        {
            EnsureAssets();
            Vector3 center = SnapToGround(exactCenter, exactCenter.y);
            return StartCoroutine(FireDragonMeteorRoutine(center, dmgMult));
        }

        private IEnumerator FireDragonMeteorRoutine(Vector3 center, float dmgMult)
        {
            var root = new GameObject("VFX_HoaLongThienVan");
            root.transform.position = center;
            var createdMats = new List<Material>();

            Color lavaRed = new Color(1.0f, 0.24f, 0.06f, 0.95f);
            Color solarGold = new Color(1.0f, 0.80f, 0.20f, 0.94f);

            var matSkyRing = CreateAdditiveMat(lavaRed, 3100); createdMats.Add(matSkyRing);
            var matSkyOcta = CreateAdditiveMat(solarGold, 3110); createdMats.Add(matSkyOcta);
            var matGroundWarn = CreateAdditiveMat(new Color(1.0f, 0.32f, 0.08f, 0.78f), 3105); createdMats.Add(matGroundWarn);
            var matGroundInner = CreateAdditiveMat(new Color(1.0f, 0.72f, 0.16f, 0.70f), 3108); createdMats.Add(matGroundInner);

            // Long Ấn Thiên Không rực cháy ở độ cao +26m + Vòng Dung Nham dưới đất
            var skyRing = SpawnMeshPart("DragonSkyRing", root.transform, _ringMesh, matSkyRing, new Vector3(0f, 26f, 0f), Quaternion.identity, Vector3.one * 0.5f);
            var skyOcta = SpawnMeshPart("DragonSkyOcta", root.transform, _octagramMesh, matSkyOcta, new Vector3(0f, 25.7f, 0f), Quaternion.identity, Vector3.one * 0.4f);
            var groundRing = SpawnMeshPart("LavaTargetRing", root.transform, _ringMesh, matGroundWarn, new Vector3(0f, 0.16f, 0f), Quaternion.identity, Vector3.one * 0.5f);
            var groundOcta = SpawnMeshPart("LavaTargetOcta", root.transform, _octagramMesh, matGroundInner, new Vector3(0f, 0.20f, 0f), Quaternion.identity, Vector3.one * 0.4f);
            var ambientLight = SpawnTempLight(root.transform, new Vector3(0f, 5f, 0f), new Color(1f, 0.45f, 0.12f), 14f, 26f);

            // Mở Long Ấn (0.28s)
            float openDur = 0.28f;
            for (float t = 0f; t < openDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / openDur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                skyRing.transform.localScale = Vector3.one * Mathf.Lerp(1f, 13.5f, ease);
                skyOcta.transform.localScale = Vector3.one * Mathf.Lerp(0.8f, 12.0f, ease);
                groundRing.transform.localScale = Vector3.one * Mathf.Lerp(0.8f, 9.5f, ease);
                groundOcta.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 8.2f, ease);
                skyRing.transform.Rotate(0f, 110f * Time.deltaTime, 0f);
                skyOcta.transform.Rotate(0f, -150f * Time.deltaTime, 0f);
                groundRing.transform.Rotate(0f, -80f * Time.deltaTime, 0f);
                yield return null;
            }

            // Phóng 4 Thiên Thạch Hỏa Long vòng quanh + 1 Đại Thiên Thạch Long Châu chính tâm
            Vector3[] offsets =
            {
                new Vector3(-4.2f, 0f, -2.8f),
                new Vector3(4.4f, 0f, -2.2f),
                new Vector3(-3.4f, 0f, 3.8f),
                new Vector3(3.8f, 0f, 3.5f),
                Vector3.zero
            };

            for (int i = 0; i < offsets.Length; i++)
            {
                bool isMega = (i == offsets.Length - 1);
                Vector3 dropGround = SnapToGround(center + offsets[i], center.y);
                StartCoroutine(SingleMeteorStrikeRoutine(dropGround, isMega, dmgMult));

                float wait = isMega ? 0.95f : 0.23f;
                for (float w = 0f; w < wait; w += Time.deltaTime)
                {
                    skyRing.transform.Rotate(0f, 90f * Time.deltaTime, 0f);
                    skyOcta.transform.Rotate(0f, -135f * Time.deltaTime, 0f);
                    groundRing.transform.Rotate(0f, -65f * Time.deltaTime, 0f);
                    groundOcta.transform.Rotate(0f, 85f * Time.deltaTime, 0f);
                    yield return null;
                }
            }

            // Tan dần Long Ấn Thiên Không
            float fadeDur = 0.55f;
            for (float t = 0f; t < fadeDur; t += Time.deltaTime)
            {
                float a = 1f - Mathf.Clamp01(t / fadeDur);
                SetMatColor(matSkyRing, new Color(lavaRed.r, lavaRed.g, lavaRed.b, 0.95f * a));
                SetMatColor(matSkyOcta, new Color(solarGold.r, solarGold.g, solarGold.b, 0.94f * a));
                SetMatColor(matGroundWarn, new Color(1f, 0.32f, 0.08f, 0.78f * a));
                SetMatColor(matGroundInner, new Color(1f, 0.72f, 0.16f, 0.70f * a));
                ambientLight.intensity = 14f * a;
                skyRing.transform.Rotate(0f, 80f * Time.deltaTime, 0f);
                skyOcta.transform.Rotate(0f, -110f * Time.deltaTime, 0f);
                yield return null;
            }

            CleanupVfx(root, createdMats);
        }

        private IEnumerator SingleMeteorStrikeRoutine(Vector3 impactPos, bool isMega, float dmgMult)
        {
            var mRoot = new GameObject(isMega ? "VFX_MegaDragonMeteor" : "VFX_DragonMeteor");
            mRoot.transform.position = impactPos;
            var mats = new List<Material>();

            float scale = isMega ? 2.65f : 1.25f;
            Vector3 startOffset = new Vector3(Random.Range(-5.5f, 5.5f), isMega ? 31f : 27f, Random.Range(-5.5f, 5.5f));
            Vector3 startPos = impactPos + startOffset;
            Vector3 fallDir = (impactPos - startPos).normalized;

            var matRock = CreatePbrMat(new Color(0.14f, 0.06f, 0.04f), new Color(1.0f, 0.30f, 0.04f) * (isMega ? 2.6f : 1.8f), PbrSurfaceKind.RoughStone, 0.25f, 0.35f, 2f); mats.Add(matRock);
            var matAura = CreateAdditiveMat(new Color(1.0f, 0.44f, 0.08f, 0.82f), 3120); mats.Add(matAura);
            var matTail = CreateAdditiveMat(new Color(1.0f, 0.72f, 0.16f, 0.85f), 3125); mats.Add(matTail);
            var matWave = CreateAdditiveMat(new Color(1.0f, 0.32f, 0.06f, 0.95f), 3130); mats.Add(matWave);
            var matCore = CreateAdditiveMat(new Color(1.0f, 0.92f, 0.55f, 0.95f), 3135); mats.Add(matCore);
            var matSmoke = CreateAlphaMat(new Color(0.08f, 0.04f, 0.04f, 0.75f), 3055); mats.Add(matSmoke);

            var meteorObj = new GameObject("MeteorBody");
            meteorObj.transform.SetParent(mRoot.transform, false);
            meteorObj.transform.position = startPos;
            meteorObj.transform.rotation = Quaternion.LookRotation(fallDir);

            // Lõi thiên thạch lồi lõm + vỏ cầu lửa + đuôi lửa xoắn ốc dài
            var rockPart = SpawnMeshPart("RockCore", meteorObj.transform, _meteorMesh, matRock, Vector3.zero, Quaternion.identity, Vector3.one * scale);
            SpawnPrimitivePart("FireShell", meteorObj.transform, PrimitiveType.Sphere, matAura, Vector3.zero, Quaternion.identity, Vector3.one * (scale * 2.35f));
            var tail1 = SpawnMeshPart("FireTailHelix", meteorObj.transform, _helixMesh, matTail, new Vector3(0f, 0f, -scale * 0.4f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(scale * 1.15f, scale * 5.2f, scale * 1.15f));

            // Giai đoạn lao xuống
            float fallDur = isMega ? 0.38f : 0.28f;
            for (float t = 0f; t < fallDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / fallDur);
                meteorObj.transform.position = Vector3.Lerp(startPos, impactPos + Vector3.up * (scale * 0.4f), u * u);
                rockPart.transform.Rotate(240f * Time.deltaTime, 320f * Time.deltaTime, 180f * Time.deltaTime);
                tail1.transform.Rotate(0f, 480f * Time.deltaTime, 0f);
                yield return null;
            }

            meteorObj.SetActive(false);

            // === BÙNG NỔ DUNG NHAM & CỘT LỬA ===
            float blastR = isMega ? 11.2f : 6.2f;
            float dmg = (isMega ? 142f : 58f) * dmgMult;
            foreach (var e in ProceduralEnemy.ActiveEnemies)
            {
                if (e == null || e.IsDead) continue;
                float d = Vector3.Distance(e.transform.position, impactPos);
                if (d <= blastR)
                {
                    e.TakeDamage(dmg, false, isMega);
                    e.ApplyBurn(4.2f, (isMega ? 18f : 10f) * dmgMult);
                    if (isMega)
                    {
                        e.ApplyStun(1.25f);
                        Vector3 push = Vector3.ProjectOnPlane(e.transform.position - impactPos, Vector3.up).normalized;
                        if (push.sqrMagnitude > 0.01f) e.transform.position += push * 2.8f;
                    }
                }
            }

            var blastLight = SpawnTempLight(mRoot.transform, Vector3.up * 2.5f, new Color(1f, 0.42f, 0.08f), isMega ? 75f : 34f, isMega ? 32f : 18f);
            var waveRing = SpawnMeshPart("LavaWave", mRoot.transform, _ringMesh, matWave, new Vector3(0f, 0.35f, 0f), Quaternion.identity, Vector3.one * scale);
            var fireCore = SpawnPrimitivePart("BlastCore", mRoot.transform, PrimitiveType.Sphere, matCore, new Vector3(0f, scale * 0.7f, 0f), Quaternion.identity, Vector3.one * scale);
            var firePillar = SpawnMeshPart("FireHelixPillar", mRoot.transform, _helixMesh, matTail, new Vector3(0f, 0.2f, 0f), Quaternion.identity, new Vector3(scale * 1.4f, scale * 4.5f, scale * 1.4f));
            var smokeCloud = SpawnMeshPart("SmokeDome", mRoot.transform, _meteorMesh, matSmoke, new Vector3(0f, scale * 1.1f, 0f), Quaternion.identity, Vector3.one * (scale * 1.6f));

            int shardCount = isMega ? 16 : 8;
            var debris = new List<(Transform tr, Vector3 vel)>(shardCount);
            for (int i = 0; i < shardCount; i++)
            {
                float ang = i * Mathf.PI * 2f / shardCount + Random.Range(-0.18f, 0.18f);
                Vector3 v = new Vector3(Mathf.Cos(ang), Random.Range(0.9f, 1.8f), Mathf.Sin(ang)).normalized * Random.Range(isMega ? 12f : 7f, isMega ? 20f : 12f);
                var sh = SpawnMeshPart($"LavaShard_{i}", mRoot.transform, _shardMesh, matWave, Vector3.up * 0.6f, Quaternion.LookRotation(v), Vector3.one * (isMega ? 0.65f : 0.38f));
                debris.Add((sh.transform, v));
            }

            float expDur = isMega ? 0.95f : 0.62f;
            for (float t = 0f; t < expDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / expDur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);

                waveRing.transform.localScale = Vector3.one * Mathf.Lerp(scale, isMega ? 17.5f : 8.5f, ease);
                fireCore.transform.localScale = Vector3.one * Mathf.Lerp(scale * 2.2f, isMega ? 9.5f : 4.8f, ease);
                firePillar.transform.localScale = new Vector3(Mathf.Lerp(scale * 1.5f, scale * 3.1f, ease), Mathf.Lerp(scale * 3.5f, isMega ? 15.5f : 8.5f, ease), Mathf.Lerp(scale * 1.5f, scale * 3.1f, ease));
                firePillar.transform.Rotate(0f, 320f * Time.deltaTime, 0f);
                smokeCloud.transform.localPosition = new Vector3(0f, Mathf.Lerp(scale * 0.9f, isMega ? 7.5f : 4.2f, ease), 0f);
                smokeCloud.transform.localScale = Vector3.one * Mathf.Lerp(scale * 1.4f, isMega ? 6.5f : 3.2f, ease);

                for (int i = 0; i < debris.Count; i++)
                {
                    var d = debris[i];
                    d.vel += Vector3.down * 28f * Time.deltaTime;
                    d.tr.localPosition += d.vel * Time.deltaTime;
                    d.tr.localScale = Vector3.one * ((isMega ? 0.65f : 0.38f) * (1f - u));
                    debris[i] = d;
                }

                float a = 1f - u;
                SetMatColor(matWave, new Color(1f, 0.32f, 0.06f, 0.95f * a));
                SetMatColor(matCore, new Color(1f, 0.92f, 0.55f, 0.95f * a * a));
                SetMatColor(matTail, new Color(1f, 0.72f, 0.16f, 0.85f * a));
                SetMatColor(matSmoke, new Color(0.08f, 0.04f, 0.04f, 0.72f * a));
                blastLight.intensity = (isMega ? 75f : 34f) * a * a;
                yield return null;
            }

            CleanupVfx(mRoot, mats);
        }

        // =================================================================================================
        // 3A. HỆ TU LA: TU LA ĐỊA NGỤC TRẢO (MA TRẬN HẮC HỎA + XIỀNG XÍCH + SONG THỦ QUỶ THẦN VỖ SẬP)
        // =================================================================================================
        public Coroutine CastAsuraInfernalClaws(Vector3 exactCenter, Vector3 dir, float dmgMult)
        {
            EnsureAssets();
            Vector3 center = SnapToGround(exactCenter, exactCenter.y);
            Vector3 flatDir = Vector3.ProjectOnPlane(dir, Vector3.up);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
            return StartCoroutine(AsuraInfernalClawsRoutine(center, flatDir.normalized, dmgMult));
        }

        private IEnumerator AsuraInfernalClawsRoutine(Vector3 center, Vector3 forwardDir, float dmgMult)
        {
            var root = new GameObject("VFX_TuLaDiaNgucTrao");
            root.transform.position = center;
            root.transform.rotation = Quaternion.LookRotation(forwardDir, Vector3.up);
            var mats = new List<Material>();

            Color bloodRed = new Color(0.95f, 0.12f, 0.18f, 0.95f);
            Color abyssPurple = new Color(0.68f, 0.16f, 1.0f, 0.92f);

            var matPitCore = CreateAlphaMat(new Color(0.04f, 0.01f, 0.06f, 0.90f), 3040); mats.Add(matPitCore);
            var matOuterRing = CreateAdditiveMat(bloodRed, 3105); mats.Add(matOuterRing);
            var matOcta = CreateAdditiveMat(abyssPurple, 3110); mats.Add(matOcta);
            var matChain = CreateAdditiveMat(new Color(1.0f, 0.24f, 0.30f, 0.92f), 3115); mats.Add(matChain);
            var matLightning = CreateAdditiveMat(new Color(1.0f, 0.30f, 0.45f, 0.98f), 3130); mats.Add(matLightning);
            var matShockWave = CreateAdditiveMat(bloodRed, 3125); mats.Add(matShockWave);
            var matShockWave2 = CreateAdditiveMat(abyssPurple, 3128); mats.Add(matShockWave2);
            var matGoldWave = CreateAdditiveMat(new Color(1.0f, 0.84f, 0.22f, 0.98f), 3134); mats.Add(matGoldWave);
            var matGoldSpark = CreateAdditiveMat(new Color(1.0f, 0.90f, 0.34f, 0.98f), 3136); mats.Add(matGoldSpark);
            var matSmoke = CreateAlphaMat(new Color(0.06f, 0.02f, 0.09f, 0.80f), 3060); mats.Add(matSmoke);

            var matHandSkin = CreatePbrMat(new Color(0.09f, 0.04f, 0.12f), new Color(0.55f, 0.06f, 0.25f) * 1.15f, PbrSurfaceKind.RoughStone, 0.35f, 0.48f, 2.5f); mats.Add(matHandSkin);
            var matHandArmor = CreatePbrMat(new Color(0.24f, 0.04f, 0.08f), new Color(1.0f, 0.14f, 0.18f) * 1.75f, PbrSurfaceKind.ForgedMetal, 0.82f, 0.78f, 2f); mats.Add(matHandArmor);
            var matClawGlow = CreateAdditiveMat(new Color(1.0f, 0.28f, 0.22f, 0.96f), 3140); mats.Add(matClawGlow);

            // 1. Ma Trận Hắc Hỏa + 6 Xiềng Xích Năng Lượng trói chân
            var pitDisc = SpawnPrimitivePart("AbyssPit", root.transform, PrimitiveType.Cylinder, matPitCore, new Vector3(0f, 0.08f, 0f), Quaternion.identity, new Vector3(0.5f, 0.04f, 0.5f));
            var outerRing = SpawnMeshPart("AsuraOuterRing", root.transform, _ringMesh, matOuterRing, new Vector3(0f, 0.16f, 0f), Quaternion.identity, Vector3.one * 0.5f);
            var octagram = SpawnMeshPart("AsuraOcta", root.transform, _octagramMesh, matOcta, new Vector3(0f, 0.20f, 0f), Quaternion.identity, Vector3.one * 0.4f);

            var chains = new List<Transform>(6);
            for (int i = 0; i < 6; i++)
            {
                float ang = i * Mathf.PI * 2f / 6f;
                Vector3 dirOut = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                var ch = SpawnMeshPart($"Chain_{i}", root.transform, _boltMesh, matChain, dirOut * 4.2f + Vector3.up * 0.85f, Quaternion.LookRotation(-dirOut) * Quaternion.Euler(90f, 0f, 0f), new Vector3(0.55f, 0.1f, 0.55f));
                chains.Add(ch.transform);
            }

            var light = SpawnTempLight(root.transform, new Vector3(0f, 3.5f, 0f), new Color(0.95f, 0.16f, 0.35f), 16f, 26f);

            // === GIAI ĐOẠN 1: MA TRẬN MỞ & XIỀNG XÍCH TRÓI CHÂN (0.34s) ===
            float p1Dur = 0.34f;
            for (float t = 0f; t < p1Dur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / p1Dur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                pitDisc.transform.localScale = new Vector3(Mathf.Lerp(0.5f, 15.5f, ease), 0.04f, Mathf.Lerp(0.5f, 15.5f, ease));
                outerRing.transform.localScale = Vector3.one * Mathf.Lerp(0.5f, 8.8f, ease);
                octagram.transform.localScale = Vector3.one * Mathf.Lerp(0.4f, 7.9f, ease);
                outerRing.transform.Rotate(0f, -120f * Time.deltaTime, 0f);
                octagram.transform.Rotate(0f, 175f * Time.deltaTime, 0f);

                for (int i = 0; i < chains.Count; i++)
                    chains[i].localScale = new Vector3(0.55f, Mathf.Lerp(0.2f, 5.2f, ease), 0.55f);

                // Gom nhẹ & giữ chân quái vào giữa 2 bàn tay
                foreach (var e in ProceduralEnemy.ActiveEnemies)
                {
                    if (e == null || e.IsDead) continue;
                    Vector3 delta = Vector3.ProjectOnPlane(center - e.transform.position, Vector3.up);
                    float d = delta.magnitude;
                    if (d <= 9.6f)
                    {
                        if (d > 1.4f) e.transform.position += delta.normalized * (9.5f * Time.deltaTime);
                        e.ApplyStun(0.45f);
                    }
                }
                yield return null;
            }

            // === GIAI ĐOẠN 2: ĐẠI QUỶ THẦN ĐỊA NGỤC KHỔNG LỒ TRỒI LÊN TỪ VỰC THẲM & BÓP NGHIẾN MỤC TIÊU! ===
            var matDemonEye = CreateAdditiveMat(new Color(1.0f, 0.88f, 0.24f, 1.0f), 3145); mats.Add(matDemonEye);
            var demonRig = BuildColossalAbyssDemon(
                "ColossalAbyssDemon", root.transform,
                matHandSkin, matHandArmor, matClawGlow, matDemonEye, matOuterRing,
                out Transform torsoPivot, out Transform headPivot, out Transform jawPivot,
                out Transform leftShoulder, out Transform rightShoulder,
                out Transform leftElbow, out Transform rightElbow,
                out List<Transform> leftFingerJoints, out List<Transform> rightFingerJoints);

            void SetHandCurl(List<Transform> joints, float sideSign, float curl01)
            {
                // curl01: 0 = xòe rộng bàn tay dọa nạt, 1 = bóp quặp nghiến chặt!
                float inward = -sideSign;
                float angBase = Mathf.Lerp(18f, -68f, curl01) * inward;
                float angTip = Mathf.Lerp(10f, -78f, curl01) * inward;
                for (int i = 0; i < joints.Count; i++)
                {
                    bool isTip = (i % 2 == 1);
                    joints[i].localRotation = Quaternion.Euler(0f, 0f, isTip ? angTip : angBase);
                }
            }

            // Quỷ Thần phá vực trồi lên phía sau tâm trận, dang rộng 2 cánh tay khổng lồ & há miệng gầm vang (0.30s)
            float riseDur = 0.30f;
            for (float t = 0f; t < riseDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / riseDur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);

                demonRig.transform.localPosition = new Vector3(0f, Mathf.Lerp(-10.5f, 0.2f, ease), -4.9f);
                torsoPivot.localRotation = Quaternion.Euler(Mathf.Lerp(18f, -12f, ease), 0f, 0f);
                headPivot.localRotation = Quaternion.Euler(Mathf.Lerp(10f, -16f, ease), 0f, 0f);
                jawPivot.localRotation = Quaternion.Euler(Mathf.Lerp(4f, 34f, ease), 0f, 0f); // Há rộng hàm nanh gầm!

                // Dang rộng 2 cánh tay khổng lồ ôm lấy toàn bộ Ma Trận
                leftShoulder.localRotation = Quaternion.Euler(-18f, Mathf.Lerp(-15f, -52f, ease), Mathf.Lerp(-10f, -26f, ease));
                rightShoulder.localRotation = Quaternion.Euler(-18f, Mathf.Lerp(15f, 52f, ease), Mathf.Lerp(10f, 26f, ease));
                leftElbow.localRotation = Quaternion.Euler(0f, Mathf.Lerp(15f, 34f, ease), 0f);
                rightElbow.localRotation = Quaternion.Euler(0f, Mathf.Lerp(-15f, -34f, ease), 0f);
                SetHandCurl(leftFingerJoints, -1f, 0f);
                SetHandCurl(rightFingerJoints, 1f, 0f);

                outerRing.transform.Rotate(0f, -110f * Time.deltaTime, 0f);
                octagram.transform.Rotate(0f, 160f * Time.deltaTime, 0f);
                yield return null;
            }

            // Nhịp gồng uy áp (0.10s) rồi CHỒM TỚI BÓP NGHIẾN CHẶT MỤC TIÊU BẰNG CẢ 2 BÀN TAY QUỶ! (0.15s)
            yield return new WaitForSeconds(0.10f);

            float crushDur = 0.15f;
            for (float t = 0f; t < crushDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / crushDur);
                float slam = u * u * u;

                torsoPivot.localRotation = Quaternion.Euler(Mathf.Lerp(-12f, 22f, slam), 0f, 0f);
                headPivot.localRotation = Quaternion.Euler(Mathf.Lerp(-16f, 14f, slam), 0f, 0f);
                jawPivot.localRotation = Quaternion.Euler(Mathf.Lerp(34f, 6f, slam), 0f, 0f);

                // Hai cánh tay quặp mạnh về chính giữa tâm Ma Trận (0, 2.0, 0) & 10 ngón vuốt bóp nghiến chặt!
                leftShoulder.localRotation = Quaternion.Euler(Mathf.Lerp(-18f, 8f, slam), Mathf.Lerp(-52f, 26f, slam), Mathf.Lerp(-26f, 8f, slam));
                rightShoulder.localRotation = Quaternion.Euler(Mathf.Lerp(-18f, 8f, slam), Mathf.Lerp(52f, -26f, slam), Mathf.Lerp(26f, -8f, slam));
                leftElbow.localRotation = Quaternion.Euler(0f, Mathf.Lerp(34f, 44f, slam), 0f);
                rightElbow.localRotation = Quaternion.Euler(0f, Mathf.Lerp(-34f, -44f, slam), 0f);
                SetHandCurl(leftFingerJoints, -1f, slam);
                SetHandCurl(rightFingerJoints, 1f, slam);
                yield return null;
            }

            // === GIAI ĐOẠN 3: NỔ VÒNG TRÒN VÀNG + HUYẾT LÔI + 6 TIA SÉT ZIC-ZAC + KHÓI ĐEN CUỘN BỐC ===
            light.intensity = 84f;
            light.range = 36f;
            foreach (var e in ProceduralEnemy.ActiveEnemies)
            {
                if (e == null || e.IsDead) continue;
                if (Vector3.Distance(e.transform.position, center) <= 10.2f)
                {
                    e.TakeDamage(175f * dmgMult, false, true);
                    e.ApplyStun(1.85f);
                }
            }

            var shock1 = SpawnMeshPart("BloodShock1", root.transform, _ringMesh, matShockWave, new Vector3(0f, 1.8f, 0f), Quaternion.identity, Vector3.one * 1.5f);
            var shock2 = SpawnMeshPart("AbyssShock2", root.transform, _ringMesh, matShockWave2, new Vector3(0f, 3.2f, 0f), Quaternion.identity, Vector3.one * 1.2f);
            // Vòng tròn xung kích màu vàng kim bung tròn sắc nét ngay tâm bóp nghiến!
            var goldCircleGround = SpawnMeshPart("GoldClapRingGround", root.transform, _ringMesh, matGoldWave, new Vector3(0f, 0.65f, 0f), Quaternion.identity, Vector3.one * 1.1f);
            var goldCircleVert = SpawnMeshPart("GoldClapRingVertical", root.transform, _ringMesh, matGoldWave, new Vector3(0f, 2.5f, 0f), Quaternion.Euler(0f, 0f, 90f), Vector3.one * 1.0f);

            // 18 tia sáng & mảnh năng lượng màu vàng văng tỏa 360° lúc Đại Quỷ bóp nát!
            var goldSparks = new List<(Transform tr, Vector3 vel)>(18);
            for (int i = 0; i < 18; i++)
            {
                float ang = i * Mathf.PI * 2f / 18f + Random.Range(-0.10f, 0.10f);
                Vector3 v = new Vector3(Mathf.Cos(ang), Random.Range(0.45f, 1.45f), Mathf.Sin(ang)).normalized * Random.Range(11f, 19f);
                var sp = SpawnMeshPart($"GoldClapSpark_{i}", root.transform, _shardMesh, matGoldSpark, new Vector3(0f, 2.4f, 0f), Quaternion.LookRotation(v), new Vector3(0.28f, 0.28f, 1.75f));
                goldSparks.Add((sp.transform, v));
            }

            var bolts = new List<Transform>(6);
            for (int i = 0; i < 6; i++)
            {
                float ang = i * Mathf.PI * 2f / 6f + 0.25f;
                var b = SpawnMeshPart($"BloodBolt_{i}", root.transform, _boltMesh, matLightning,
                    new Vector3(Mathf.Cos(ang) * 1.6f, 0.5f, Mathf.Sin(ang) * 1.6f),
                    Quaternion.Euler(Random.Range(-24f, 24f), ang * Mathf.Rad2Deg, Random.Range(-24f, 24f)),
                    new Vector3(1.1f, 12.5f, 1.1f));
                bolts.Add(b.transform);
            }

            var smokes = new List<(Transform tr, Vector3 vel)>(10);
            for (int i = 0; i < 10; i++)
            {
                float ang = i * Mathf.PI * 2f / 10f;
                Vector3 v = new Vector3(Mathf.Cos(ang) * 4.5f, Random.Range(3.5f, 7.5f), Mathf.Sin(ang) * 4.5f);
                var sm = SpawnMeshPart($"AbyssSmoke_{i}", root.transform, _meteorMesh, matSmoke,
                    new Vector3(Mathf.Cos(ang) * 1.4f, 2.2f, Mathf.Sin(ang) * 1.4f), Random.rotation, Vector3.one * 1.4f);
                smokes.Add((sm.transform, v));
            }

            float p3Dur = 1.08f;
            for (float t = 0f; t < p3Dur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / p3Dur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);

                shock1.transform.localScale = Vector3.one * Mathf.Lerp(1.5f, 16.5f, ease);
                shock2.transform.localScale = Vector3.one * Mathf.Lerp(1.2f, 13.8f, ease);
                goldCircleGround.transform.localScale = Vector3.one * Mathf.Lerp(1.1f, 14.8f, ease);
                goldCircleVert.transform.localScale = Vector3.one * Mathf.Lerp(1.0f, 11.5f, ease);
                SetMatColor(matShockWave, new Color(bloodRed.r, bloodRed.g, bloodRed.b, (1f - u) * 0.95f));
                SetMatColor(matShockWave2, new Color(abyssPurple.r, abyssPurple.g, abyssPurple.b, (1f - u) * 0.90f));
                SetMatColor(matGoldWave, new Color(1.0f, 0.84f, 0.22f, (1f - u) * 0.98f));
                SetMatColor(matGoldSpark, new Color(1.0f, 0.90f, 0.34f, (1f - u) * 0.98f));

                for (int i = 0; i < goldSparks.Count; i++)
                {
                    var gs = goldSparks[i];
                    gs.vel += Vector3.down * 24f * Time.deltaTime;
                    gs.tr.localPosition += gs.vel * Time.deltaTime;
                    if (gs.vel.sqrMagnitude > 0.1f)
                        gs.tr.localRotation = Quaternion.LookRotation(gs.vel);
                    gs.tr.localScale = Vector3.Lerp(new Vector3(0.28f, 0.28f, 1.75f), Vector3.zero, u);
                    goldSparks[i] = gs;
                }

                // Rung siết nhẹ bàn tay quỷ khi đang bóp chặt rồi lặn chìm xuống vực thẳm ở nửa sau!
                if (u <= 0.42f)
                {
                    float squeeze = 0.92f + 0.08f * Mathf.Sin(t * 48f);
                    SetHandCurl(leftFingerJoints, -1f, squeeze);
                    SetHandCurl(rightFingerJoints, 1f, squeeze);
                }
                else
                {
                    float sinkU = Mathf.InverseLerp(0.42f, 1f, u);
                    demonRig.transform.localPosition = new Vector3(0f, Mathf.Lerp(0.2f, -12.5f, sinkU * sinkU), -4.9f);
                }

                float boltA = Mathf.Clamp01(1f - t / 0.42f);
                SetMatColor(matLightning, new Color(1f, 0.30f, 0.45f, boltA));
                for (int i = 0; i < bolts.Count; i++)
                    bolts[i].Rotate(0f, 420f * Time.deltaTime, 0f);

                for (int i = 0; i < smokes.Count; i++)
                {
                    var s = smokes[i];
                    s.tr.localPosition += s.vel * (1f - u * 0.6f) * Time.deltaTime;
                    s.tr.localScale = Vector3.one * Mathf.Lerp(1.4f, 4.4f, ease);
                }
                SetMatColor(matSmoke, new Color(0.06f, 0.02f, 0.09f, 0.78f * (1f - u)));

                float fade = 1f - u;
                SetMatColor(matPitCore, new Color(0.04f, 0.01f, 0.06f, 0.90f * fade));
                SetMatColor(matOuterRing, new Color(bloodRed.r, bloodRed.g, bloodRed.b, 0.95f * fade));
                SetMatColor(matOcta, new Color(abyssPurple.r, abyssPurple.g, abyssPurple.b, 0.92f * fade));
                SetMatColor(matChain, new Color(1f, 0.24f, 0.30f, 0.92f * fade));
                light.intensity = 84f * fade * fade;
                outerRing.transform.Rotate(0f, -70f * Time.deltaTime, 0f);
                octagram.transform.Rotate(0f, 95f * Time.deltaTime, 0f);
                yield return null;
            }

            CleanupVfx(root, mats);
        }

        private GameObject BuildColossalAbyssDemon(
            string name, Transform parent,
            Material skinMat, Material armorMat, Material clawMat, Material eyeMat, Material auraMat,
            out Transform torsoPivot, out Transform headPivot, out Transform jawPivot,
            out Transform leftShoulder, out Transform rightShoulder,
            out Transform leftElbow, out Transform rightElbow,
            out List<Transform> leftFingerJoints, out List<Transform> rightFingerJoints)
        {
            var demon = new GameObject(name);
            demon.transform.SetParent(parent, false);

            var torsoGo = new GameObject("DemonTorsoPivot");
            torsoGo.transform.SetParent(demon.transform, false);
            torsoGo.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            torsoPivot = torsoGo.transform;

            // 1. THÂN ĐẠI QUỶ KHỔNG LỒ (Lồng ngực cơ bắp đen obsidian, Lõi tim Địa Ngục rực cháy, Gai xương sườn & Giáp lưng)
            SpawnPrimitivePart("Waist", torsoPivot, PrimitiveType.Cylinder, skinMat, new Vector3(0f, 1.2f, 0f), Quaternion.identity, new Vector3(3.6f, 1.8f, 2.5f), true);
            SpawnPrimitivePart("ChestUpper", torsoPivot, PrimitiveType.Sphere, skinMat, new Vector3(0f, 4.1f, 0.2f), Quaternion.identity, new Vector3(6.2f, 4.4f, 3.9f), true);
            SpawnPrimitivePart("SternumArmor", torsoPivot, PrimitiveType.Cube, armorMat, new Vector3(0f, 4.2f, 1.85f), Quaternion.Euler(-8f, 0f, 45f), new Vector3(1.65f, 1.65f, 0.65f), true);
            SpawnPrimitivePart("AbyssHeart", torsoPivot, PrimitiveType.Sphere, clawMat, new Vector3(0f, 4.2f, 2.05f), Quaternion.identity, new Vector3(1.15f, 1.15f, 0.55f));

            // 6 Gai xương sườn quỷ + 5 Gai sống lưng khổng lồ
            for (int r = 0; r < 3; r++)
            {
                float ry = 2.6f + r * 0.95f;
                SpawnMeshPart($"DemonRibL_{r}", torsoPivot, _curvedTalonMesh, armorMat, new Vector3(-2.4f, ry, 1.15f), Quaternion.Euler(10f, 58f, -15f), new Vector3(0.55f, 0.55f, 1.95f));
                SpawnMeshPart($"DemonRibR_{r}", torsoPivot, _curvedTalonMesh, armorMat, new Vector3(2.4f, ry, 1.15f), Quaternion.Euler(10f, -58f, 15f), new Vector3(0.55f, 0.55f, 1.95f));
                SpawnMeshPart($"BackSpike_{r}", torsoPivot, _curvedTalonMesh, clawMat, new Vector3(0f, 3.0f + r * 1.35f, -1.65f), Quaternion.Euler(-135f, 0f, 0f), new Vector3(0.68f, 0.68f, 2.45f));
            }

            // 2. ĐẦU ĐẠI QUỶ DỮ TỢN (4 Sừng cong khổng lồ, 3 Mắt quỷ sáng rực, Hàm nanh gầm mở khớp động!)
            var headGo = new GameObject("DemonHeadPivot");
            headGo.transform.SetParent(torsoPivot, false);
            headGo.transform.localPosition = new Vector3(0f, 6.55f, 0.55f);
            headPivot = headGo.transform;

            SpawnPrimitivePart("Skull", headPivot, PrimitiveType.Sphere, skinMat, new Vector3(0f, 1.15f, 0f), Quaternion.identity, new Vector3(2.85f, 2.65f, 2.95f), true);
            SpawnPrimitivePart("CrownPlate", headPivot, PrimitiveType.Cube, armorMat, new Vector3(0f, 1.95f, 0.95f), Quaternion.Euler(-18f, 0f, 0f), new Vector3(1.85f, 0.68f, 1.15f), true);
            // 2 Đại Sừng Quỷ Vương cong vút sang 2 bên hướng tới trước + 2 Sừng Hoàng Đế trên đỉnh
            SpawnMeshPart("KingHornL", headPivot, _curvedTalonMesh, armorMat, new Vector3(-1.05f, 1.85f, 0.25f), Quaternion.Euler(-48f, -52f, -25f), new Vector3(0.85f, 0.85f, 3.85f));
            SpawnMeshPart("KingHornR", headPivot, _curvedTalonMesh, armorMat, new Vector3(1.05f, 1.85f, 0.25f), Quaternion.Euler(-48f, 52f, 25f), new Vector3(0.85f, 0.85f, 3.85f));
            SpawnMeshPart("CrownHornL", headPivot, _curvedTalonMesh, clawMat, new Vector3(-0.52f, 2.25f, 0.55f), Quaternion.Euler(-72f, -18f, 0f), new Vector3(0.52f, 0.52f, 2.45f));
            SpawnMeshPart("CrownHornR", headPivot, _curvedTalonMesh, clawMat, new Vector3(0.52f, 2.25f, 0.55f), Quaternion.Euler(-72f, 18f, 0f), new Vector3(0.52f, 0.52f, 2.45f));

            // 3 Con mắt Quỷ Thần phát sáng rực rỡ + Chân mày xếch dữ tợn
            SpawnPrimitivePart("EyeL", headPivot, PrimitiveType.Cube, eyeMat, new Vector3(-0.62f, 1.32f, 1.34f), Quaternion.Euler(0f, -16f, -18f), new Vector3(0.68f, 0.24f, 0.18f));
            SpawnPrimitivePart("EyeR", headPivot, PrimitiveType.Cube, eyeMat, new Vector3(0.62f, 1.32f, 1.34f), Quaternion.Euler(0f, 16f, 18f), new Vector3(0.68f, 0.24f, 0.18f));
            SpawnPrimitivePart("ThirdEye", headPivot, PrimitiveType.Cube, clawMat, new Vector3(0f, 1.78f, 1.38f), Quaternion.Euler(0f, 0f, 45f), new Vector3(0.36f, 0.36f, 0.18f));
            // Nanh hàm trên
            for (int f = -2; f <= 2; f++)
            {
                if (f == 0) continue;
                SpawnMeshPart($"UpperFang_{f}", headPivot, _shardMesh, eyeMat, new Vector3(f * 0.32f, 0.58f, 1.35f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.18f, 0.18f, Mathf.Abs(f) == 2 ? 0.65f : 0.44f));
            }
            // Bờm Hắc Hỏa sau đầu
            for (int m = -2; m <= 2; m++)
                SpawnMeshPart($"DemonMane_{m}", headPivot, _bladeMesh, auraMat, new Vector3(m * 0.45f, 1.45f, -1.25f), Quaternion.Euler(-120f, m * 15f, 0f), new Vector3(0.75f, 2.8f, 0.45f));

            // Hàm dưới có khớp mở gầm vang
            var jawGo = new GameObject("DemonJawPivot");
            jawGo.transform.SetParent(headPivot, false);
            jawGo.transform.localPosition = new Vector3(0f, 0.55f, 0.35f);
            jawPivot = jawGo.transform;
            SpawnPrimitivePart("LowerJaw", jawPivot, PrimitiveType.Cube, skinMat, new Vector3(0f, -0.22f, 0.68f), Quaternion.identity, new Vector3(1.58f, 0.52f, 1.35f), true);
            SpawnPrimitivePart("MawFire", jawPivot, PrimitiveType.Sphere, clawMat, new Vector3(0f, 0.08f, 0.55f), Quaternion.identity, new Vector3(1.15f, 0.38f, 0.95f));
            for (int f = -2; f <= 2; f++)
            {
                if (f == 0) continue;
                SpawnMeshPart($"LowerFang_{f}", jawPivot, _curvedTalonMesh, eyeMat, new Vector3(f * 0.34f, 0.05f, 1.25f), Quaternion.Euler(-80f, 0f, 0f), new Vector3(0.20f, 0.20f, Mathf.Abs(f) == 2 ? 0.72f : 0.48f));
            }

            // 3. HAI CÁNH TAY QUỶ KHỔNG LỒ VƯƠN RA TRƯỚC + BÀN TAY 5 NGÓN VUỐT CO BÓP ĐỘNG!
            leftFingerJoints = new List<Transform>(8);
            rightFingerJoints = new List<Transform>(8);
            leftShoulder = BuildColossalDemonArm("Left", -1f, torsoPivot, skinMat, armorMat, clawMat, out leftElbow, leftFingerJoints);
            rightShoulder = BuildColossalDemonArm("Right", 1f, torsoPivot, skinMat, armorMat, clawMat, out rightElbow, rightFingerJoints);

            return demon;
        }

        private Transform BuildColossalDemonArm(
            string sideName, float sideSign, Transform torsoPivot,
            Material skinMat, Material armorMat, Material clawMat,
            out Transform elbowPivot, List<Transform> fingerJoints)
        {
            var shoulderGo = new GameObject($"DemonShoulder_{sideName}");
            shoulderGo.transform.SetParent(torsoPivot, false);
            shoulderGo.transform.localPosition = new Vector3(sideSign * 3.35f, 5.15f, 0.35f);

            // Giáp vai gai quỷ 3 sừng cong vút
            SpawnPrimitivePart("Pauldron", shoulderGo.transform, PrimitiveType.Sphere, armorMat, new Vector3(sideSign * 0.55f, 0.35f, 0f), Quaternion.identity, new Vector3(2.45f, 2.05f, 2.45f), true);
            SpawnMeshPart("ShoulderSpike1", shoulderGo.transform, _curvedTalonMesh, clawMat, new Vector3(sideSign * 1.15f, 0.95f, 0f), Quaternion.Euler(-55f, sideSign * 85f, 0f), new Vector3(0.58f, 0.58f, 2.25f));
            SpawnMeshPart("ShoulderSpike2", shoulderGo.transform, _curvedTalonMesh, armorMat, new Vector3(sideSign * 0.85f, 1.25f, -0.45f), Quaternion.Euler(-68f, sideSign * 115f, 0f), new Vector3(0.46f, 0.46f, 1.85f));

            // Bắp tay trên vươn ra trước (+Z)
            SpawnPrimitivePart("UpperArm", shoulderGo.transform, PrimitiveType.Capsule, skinMat, new Vector3(sideSign * 0.35f, -0.35f, 1.85f), Quaternion.Euler(82f, sideSign * 8f, 0f), new Vector3(1.85f, 2.15f, 1.85f), true);

            // Khớp Khuỷu tay -> Cẳng tay -> Bàn tay 5 ngón vuốt sắc nhọn (giữ trọn chất đẹp của bàn tay Địa Ngục Trảo!)
            var elbowGo = new GameObject($"DemonElbow_{sideName}");
            elbowGo.transform.SetParent(shoulderGo.transform, false);
            elbowGo.transform.localPosition = new Vector3(sideSign * 0.55f, -0.65f, 3.65f);
            elbowPivot = elbowGo.transform;

            SpawnPrimitivePart("ElbowJoint", elbowPivot, PrimitiveType.Sphere, armorMat, Vector3.zero, Quaternion.identity, Vector3.one * 1.95f, true);
            SpawnMeshPart("ElbowSpur", elbowPivot, _curvedTalonMesh, clawMat, new Vector3(sideSign * 0.65f, 0f, -0.55f), Quaternion.Euler(-25f, sideSign * 145f, 0f), new Vector3(0.55f, 0.55f, 2.15f));
            SpawnPrimitivePart("Forearm", elbowPivot, PrimitiveType.Capsule, skinMat, new Vector3(0f, -0.15f, 1.85f), Quaternion.Euler(86f, 0f, 0f), new Vector3(1.68f, 2.05f, 1.78f), true);
            SpawnPrimitivePart("WristShackle", elbowPivot, PrimitiveType.Cube, armorMat, new Vector3(0f, -0.22f, 3.25f), Quaternion.identity, new Vector3(2.05f, 2.45f, 0.78f), true);

            // Bàn tay Quỷ vươn về phía trước (+Z), lòng bàn tay hướng vào giữa (-sideSign) để BÓP NGHIẾN!
            var hand = new GameObject($"DemonHand_{sideName}");
            hand.transform.SetParent(elbowPivot, false);
            hand.transform.localPosition = new Vector3(0f, -0.25f, 3.65f);
            // Xoay cho trục +Y của bàn tay hướng thẳng ra +Z (phía trước), lòng bàn tay hướng vào tâm!
            hand.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            float inward = -sideSign;
            SpawnPrimitivePart("Palm", hand.transform, PrimitiveType.Cube, skinMat, new Vector3(0f, 1.55f, 0f), Quaternion.identity, new Vector3(1.25f, 2.95f, 3.65f), true);
            SpawnPrimitivePart("BackArmor", hand.transform, PrimitiveType.Cube, armorMat, new Vector3(sideSign * 0.52f, 1.60f, 0f), Quaternion.identity, new Vector3(0.48f, 2.35f, 3.05f), true);

            float[] zOffsets = { -1.32f, -0.44f, 0.44f, 1.32f };
            float[] lengths = { 2.35f, 2.85f, 2.75f, 2.15f };
            for (int i = 0; i < 4; i++)
            {
                var fingerBase = new GameObject($"Finger_{i}");
                fingerBase.transform.SetParent(hand.transform, false);
                fingerBase.transform.localPosition = new Vector3(0f, 2.95f, zOffsets[i]);
                fingerBase.transform.localRotation = Quaternion.Euler(0f, 0f, inward * -22f);
                fingerJoints.Add(fingerBase.transform);

                float seg1 = lengths[i] * 0.55f;
                float seg2 = lengths[i] * 0.48f;
                SpawnPrimitivePart("Seg1", fingerBase.transform, PrimitiveType.Capsule, skinMat, new Vector3(0f, seg1 * 0.5f, 0f), Quaternion.identity, new Vector3(0.62f, seg1 * 0.58f, 0.64f), true);
                SpawnPrimitivePart("Knuckle", fingerBase.transform, PrimitiveType.Sphere, armorMat, new Vector3(0f, seg1, 0f), Quaternion.identity, Vector3.one * 0.74f);

                var tipPivot = new GameObject("TipPivot");
                tipPivot.transform.SetParent(fingerBase.transform, false);
                tipPivot.transform.localPosition = new Vector3(0f, seg1, 0f);
                tipPivot.transform.localRotation = Quaternion.Euler(0f, 0f, inward * -32f);
                fingerJoints.Add(tipPivot.transform);

                SpawnPrimitivePart("Seg2", tipPivot.transform, PrimitiveType.Capsule, skinMat, new Vector3(0f, seg2 * 0.5f, 0f), Quaternion.identity, new Vector3(0.50f, seg2 * 0.58f, 0.52f), true);
                SpawnMeshPart("Claw", tipPivot.transform, _curvedTalonMesh, clawMat, new Vector3(0f, seg2, 0f), Quaternion.Euler(-90f, sideSign * 90f, 0f), new Vector3(0.42f, 0.46f, 1.85f));
            }

            // Ngón cái Quỷ khóa mặt trên khi bóp nghiến
            var thumb = new GameObject("Thumb");
            thumb.transform.SetParent(hand.transform, false);
            thumb.transform.localPosition = new Vector3(inward * 0.35f, 1.35f, -1.95f);
            thumb.transform.localRotation = Quaternion.Euler(-38f, 0f, inward * -32f);
            SpawnPrimitivePart("ThumbSeg", thumb.transform, PrimitiveType.Capsule, skinMat, new Vector3(0f, 0.95f, 0f), Quaternion.identity, new Vector3(0.68f, 1.05f, 0.68f), true);
            SpawnMeshPart("ThumbClaw", thumb.transform, _curvedTalonMesh, clawMat, new Vector3(0f, 1.85f, 0f), Quaternion.Euler(-90f, sideSign * 90f, 0f), new Vector3(0.45f, 0.48f, 1.65f));

            return shoulderGo.transform;
        }

        private static void CleanupVfx(GameObject root, List<Material> mats)
        {
            if (root != null) Destroy(root);
            if (mats != null)
            {
                for (int i = 0; i < mats.Count; i++)
                    if (mats[i] != null) Destroy(mats[i]);
            }
        }

        // =================================================================================================
        // PROCEDURAL MESH BUILDERS (SẮC NÉT, KHÔNG THÔ, TÁI SỬ DỤNG)
        // =================================================================================================
        private static Mesh BuildHollowRingMesh(float innerRatio, int segments)
        {
            var mesh = new Mesh { name = "ThirdSkill_HollowRing" };
            var verts = new Vector3[(segments + 1) * 2];
            var uvs = new Vector2[verts.Length];
            var tris = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float ang = t * Mathf.PI * 2f;
                float c = Mathf.Cos(ang);
                float s = Mathf.Sin(ang);
                verts[i * 2] = new Vector3(c * innerRatio, 0f, s * innerRatio);
                verts[i * 2 + 1] = new Vector3(c, 0f, s);
                uvs[i * 2] = new Vector2(t, 0f);
                uvs[i * 2 + 1] = new Vector2(t, 1f);
                if (i < segments)
                {
                    int b = i * 2;
                    int ti = i * 6;
                    tris[ti] = b; tris[ti + 1] = b + 1; tris[ti + 2] = b + 2;
                    tris[ti + 3] = b + 2; tris[ti + 4] = b + 1; tris[ti + 5] = b + 3;
                }
            }
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Mesh BuildOctagramMesh(float outerR, float innerR, float halfThickness)
        {
            // Hai hình vuông đan chéo tạo pháp trận Bát Quái 8 cánh sắc nét
            var mesh = new Mesh { name = "ThirdSkill_Octagram" };
            var verts = new List<Vector3>();
            var tris = new List<int>();

            void AddQuadLine(Vector3 a, Vector3 b)
            {
                Vector3 dir = (b - a).normalized;
                Vector3 perp = new Vector3(-dir.z, 0f, dir.x) * halfThickness;
                int idx = verts.Count;
                verts.Add(a - perp); verts.Add(a + perp);
                verts.Add(b + perp); verts.Add(b - perp);
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }

            for (int sq = 0; sq < 2; sq++)
            {
                float rot = sq * Mathf.PI * 0.25f;
                Vector3[] corners = new Vector3[4];
                for (int i = 0; i < 4; i++)
                {
                    float a = rot + i * Mathf.PI * 0.5f;
                    corners[i] = new Vector3(Mathf.Cos(a) * outerR, 0f, Mathf.Sin(a) * outerR);
                }
                for (int i = 0; i < 4; i++)
                    AddQuadLine(corners[i], corners[(i + 1) % 4]);
            }

            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f;
                Vector3 pIn = new Vector3(Mathf.Cos(a) * innerR, 0f, Mathf.Sin(a) * innerR);
                Vector3 pOut = new Vector3(Mathf.Cos(a) * outerR, 0f, Mathf.Sin(a) * outerR);
                AddQuadLine(pIn, pOut);
            }

            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Mesh BuildHelixRibbonMesh(float radius, float height, float turns, float ribbonWidth, int steps)
        {
            var mesh = new Mesh { name = "ThirdSkill_HelixRibbon" };
            var verts = new Vector3[(steps + 1) * 2];
            var tris = new int[steps * 6];
            for (int i = 0; i <= steps; i++)
            {
                float u = i / (float)steps;
                float ang = u * turns * Mathf.PI * 2f;
                float r = radius * Mathf.Lerp(1.0f, 0.55f, u);
                float w = ribbonWidth * Mathf.Sin(u * Mathf.PI);
                Vector3 p = new Vector3(Mathf.Cos(ang) * r, u * height, Mathf.Sin(ang) * r);
                verts[i * 2] = p + Vector3.up * w;
                verts[i * 2 + 1] = p - Vector3.up * w;
                if (i < steps)
                {
                    int b = i * 2;
                    int ti = i * 6;
                    tris[ti] = b; tris[ti + 1] = b + 2; tris[ti + 2] = b + 1;
                    tris[ti + 3] = b + 1; tris[ti + 4] = b + 2; tris[ti + 5] = b + 3;
                }
            }
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Mesh BuildDiamondSwordBladeMesh()
        {
            // Lưỡi kiếm vát 4 mặt hình kim cương: mũi nhọn tại y=0, vai kiếm tại y=0.22..1.0
            var mesh = new Mesh { name = "ThirdSkill_SwordBlade" };
            Vector3 tip = new Vector3(0f, 0f, 0f);
            Vector3 mL = new Vector3(-0.5f, 0.22f, 0f);
            Vector3 mR = new Vector3(0.5f, 0.22f, 0f);
            Vector3 mF = new Vector3(0f, 0.22f, 0.5f);
            Vector3 mB = new Vector3(0f, 0.22f, -0.5f);
            Vector3 tL = new Vector3(-0.42f, 1.0f, 0f);
            Vector3 tR = new Vector3(0.42f, 1.0f, 0f);
            Vector3 tF = new Vector3(0f, 1.0f, 0.45f);
            Vector3 tB = new Vector3(0f, 1.0f, -0.45f);

            var verts = new Vector3[] { tip, mL, mR, mF, mB, tL, tR, tF, tB };
            var tris = new int[]
            {
                // Mũi nhọn 4 mặt
                0, 3, 1,  0, 2, 3,  0, 4, 2,  0, 1, 4,
                // Thân lưỡi kiếm 4 mặt vát sắc
                1, 3, 7,  1, 7, 5,
                3, 2, 6,  3, 6, 7,
                2, 4, 8,  2, 8, 6,
                4, 1, 5,  4, 5, 8,
                // Đỉnh gốc lưỡi
                5, 7, 6,  5, 6, 8
            };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Mesh BuildCraggyMeteorMesh(int lonSegments, int latSegments)
        {
            var mesh = new Mesh { name = "ThirdSkill_CraggyMeteor" };
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            for (int y = 0; y <= latSegments; y++)
            {
                float v = y / (float)latSegments;
                float phi = v * Mathf.PI;
                for (int x = 0; x <= lonSegments; x++)
                {
                    float u = x / (float)lonSegments;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
                    float n = Mathf.PerlinNoise(dir.x * 2.1f + 3.7f, dir.z * 2.1f + dir.y * 1.8f + 5.1f);
                    float r = 0.78f + n * 0.42f;
                    verts.Add(dir * r);
                    uvs.Add(new Vector2(u, v));
                }
            }

            int stride = lonSegments + 1;
            for (int y = 0; y < latSegments; y++)
            {
                for (int x = 0; x < lonSegments; x++)
                {
                    int i0 = y * stride + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Mesh BuildCrystalShardMesh()
        {
            var mesh = new Mesh { name = "ThirdSkill_CrystalShard" };
            var verts = new Vector3[]
            {
                new Vector3(0f, 0f, 1.0f),
                new Vector3(-0.5f, 0f, 0.25f),
                new Vector3(0.5f, 0f, 0.25f),
                new Vector3(0f, 0.5f, 0.25f),
                new Vector3(0f, -0.5f, 0.25f),
                new Vector3(0f, 0f, 0f)
            };
            var tris = new int[]
            {
                0, 1, 3,  0, 3, 2,  0, 2, 4,  0, 4, 1,
                5, 3, 1,  5, 2, 3,  5, 4, 2,  5, 1, 4
            };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Mesh BuildZigZagBoltMesh(int segments, float jitter, float width)
        {
            var mesh = new Mesh { name = "ThirdSkill_ZigZagBolt" };
            var verts = new Vector3[(segments + 1) * 4];
            var tris = new int[segments * 12];
            var rng = new System.Random(1337);

            for (int i = 0; i <= segments; i++)
            {
                float u = i / (float)segments;
                float jx = (i == 0 || i == segments) ? 0f : ((float)rng.NextDouble() * 2f - 1f) * jitter;
                float jz = (i == 0 || i == segments) ? 0f : ((float)rng.NextDouble() * 2f - 1f) * jitter;
                float w = width * Mathf.Lerp(1.1f, 0.45f, u);
                Vector3 c = new Vector3(jx, u, jz);
                verts[i * 4 + 0] = c + new Vector3(-w, 0f, 0f);
                verts[i * 4 + 1] = c + new Vector3(w, 0f, 0f);
                verts[i * 4 + 2] = c + new Vector3(0f, 0f, -w);
                verts[i * 4 + 3] = c + new Vector3(0f, 0f, w);

                if (i < segments)
                {
                    int b = i * 4;
                    int ti = i * 12;
                    // Dải mặt phẳng X
                    tris[ti + 0] = b + 0; tris[ti + 1] = b + 4; tris[ti + 2] = b + 1;
                    tris[ti + 3] = b + 1; tris[ti + 4] = b + 4; tris[ti + 5] = b + 5;
                    // Dải mặt phẳng Z chéo góc (nhìn 360° không bị mỏng!)
                    tris[ti + 6] = b + 2; tris[ti + 7] = b + 6; tris[ti + 8] = b + 3;
                    tris[ti + 9] = b + 3; tris[ti + 10] = b + 6; tris[ti + 11] = b + 7;
                }
            }
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Mesh BuildCurvedTalonMesh(int lengthSteps, int radialSegments)
        {
            // Móng vuốt rồng uốn cong lưỡi liềm (gốc tại z=0, vươn tới z=1 và uốn cong chúc xuống -Y, nhọn hoắt ở đầu!)
            var mesh = new Mesh { name = "ThirdSkill_CurvedTalon" };
            var verts = new List<Vector3>();
            var tris = new List<int>();

            for (int i = 0; i <= lengthSteps; i++)
            {
                float u = i / (float)lengthSteps;
                // Đường cong móng vuốt rồng tự nhiên: tiến ra +Z và cong quặp xuống -Y
                float z = Mathf.Sin(u * Mathf.PI * 0.54f) * 1.0f;
                float y = -Mathf.Pow(u, 1.85f) * 0.62f;
                Vector3 center = new Vector3(0f, y, z);

                // Thu nhỏ dần về mũi nhọn hoắt (u=1 -> radius=0)
                float taper = Mathf.Pow(1f - u, 0.85f);
                float rx = 0.34f * taper;
                float ry = 0.46f * taper;

                // Pháp tuyến đường cong để tiết diện luôn vuông góc với thân móng
                float dz = Mathf.Cos(u * Mathf.PI * 0.54f) * (Mathf.PI * 0.54f);
                float dy = -1.85f * Mathf.Pow(Mathf.Max(0.001f, u), 0.85f) * 0.62f;
                Vector3 tang = new Vector3(0f, dy, dz).normalized;
                Vector3 upDir = Vector3.Cross(tang, Vector3.right).normalized;

                for (int r = 0; r < radialSegments; r++)
                {
                    float ang = r * Mathf.PI * 2f / radialSegments;
                    float ca = Mathf.Cos(ang);
                    float sa = Mathf.Sin(ang);
                    // Tạo cạnh sống sắc ở mặt dưới & trên móng vuốt
                    float sharpY = sa * ry * (sa < 0f ? 1.25f : 1.0f);
                    Vector3 offset = Vector3.right * (ca * rx) + upDir * sharpY;
                    verts.Add(center + offset);
                }
            }

            for (int i = 0; i < lengthSteps; i++)
            {
                int rowA = i * radialSegments;
                int rowB = (i + 1) * radialSegments;
                for (int r = 0; r < radialSegments; r++)
                {
                    int rn = (r + 1) % radialSegments;
                    tris.Add(rowA + r); tris.Add(rowB + r); tris.Add(rowA + rn);
                    tris.Add(rowA + rn); tris.Add(rowB + r); tris.Add(rowB + rn);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
