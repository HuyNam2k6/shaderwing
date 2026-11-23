using System.Collections;
using UnityEngine;

namespace Shaderwing
{
    /// <summary>
    /// Triệu hồi Quỷ Thức Tỉnh (Susanoo) bán trong suốt rực lửa:
    /// - Chuyển động toàn thân trên: xoay thân, nhún vai, quay cổ/đầu và chém chéo hình dấu X (trái trước -> phải sau).
    /// - VFX vệt chém lửa đỏ-cam rực rỡ (không bị cháy trắng) mờ dần trong 0.5s đi sau lưỡi kiếm.
    /// </summary>
    public class SusanooController : MonoBehaviour
    {
        public bool IsActive { get; private set; }

        private GameObject _susanooRoot;
        private Transform _upperBodyPivot;
        private Transform _headPivot;
        private Transform _leftArmPivot;
        private Transform _rightArmPivot;
        private Transform _leftBladeTip;
        private Transform _rightBladeTip;
        private float _activeTimer;

        private Coroutine _comboCo;
        private Coroutine _leftSwingCo;
        private Coroutine _rightSwingCo;
        private Shader _unlitShader;
        private Shader _particleShader;

        public void Activate(float duration = 15f)
        {
            if (_susanooRoot == null)
                BuildSusanooMesh();

            _susanooRoot.SetActive(true);
            IsActive = true;
            _activeTimer = duration;
        }

        private void Update()
        {
            if (!IsActive) return;

            _activeTimer -= Time.deltaTime;
            if (_activeTimer <= 0f)
            {
                IsActive = false;
                if (_susanooRoot != null) _susanooRoot.SetActive(false);
                return;
            }

            if (_susanooRoot != null)
            {
                // Thân Susanoo bay lơ lửng nhấp nhô lên xuống rõ ràng, uy nghi
                float bob = Mathf.Sin(Time.time * 2.4f) * 0.38f;
                _susanooRoot.transform.localPosition = new Vector3(0f, 0.72f + bob, -1.15f);
            }
        }

        public void SwingLeftSword()
        {
            if (!IsActive || _leftArmPivot == null) return;
            if (_leftSwingCo != null) StopCoroutine(_leftSwingCo);
            _leftSwingCo = StartCoroutine(SwingRoutine(_leftArmPivot, _leftBladeTip, -1f));
        }

        public void SwingRightSword()
        {
            if (!IsActive || _rightArmPivot == null) return;
            if (_rightSwingCo != null) StopCoroutine(_rightSwingCo);
            _rightSwingCo = StartCoroutine(SwingRoutine(_rightArmPivot, _rightBladeTip, 1f));
        }

        /// <summary>
        /// Chém 2 tay hình dấu X: tay trái chém chéo trước, 0.16s sau tay phải chém chéo bồi theo (xoay cả thân, vai và cổ/đầu).
        /// </summary>
        public void SwingLeftThenRightCombo()
        {
            if (!IsActive) return;
            if (_comboCo != null) StopCoroutine(_comboCo);
            _comboCo = StartCoroutine(LeftThenRightRoutine());
        }

        // Giữ tương thích với AsuraPlayerController cũ
        public void SwingCrossSwords()
        {
            SwingLeftThenRightCombo();
        }

        private IEnumerator LeftThenRightRoutine()
        {
            SwingLeftSword();
            yield return new WaitForSeconds(0.16f);
            SwingRightSword();
        }

        private IEnumerator SwingRoutine(Transform arm, Transform bladeTip, float sideDir)
        {
            // Chém chéo tạo hình dấu X kết hợp xoay thân trên, nhún vai & quay cổ/đầu theo hướng chém:
            // sideDir = -1 (tay trái): giơ cao bên trái -> quét chéo sang dưới-phải (\)
            // sideDir = +1 (tay phải): giơ cao bên phải -> quét chéo sang dưới-trái (/)
            float dur = 0.26f;
            float elapsed = 0f;
            float vfxAccum = 0f;

            Quaternion armStart = Quaternion.Euler(-52f, sideDir * 48f, -sideDir * 38f);
            Quaternion armEnd = Quaternion.Euler(44f, -sideDir * 72f, sideDir * 38f);

            Quaternion bodyStart = Quaternion.Euler(-6f, sideDir * 18f, -sideDir * 6f);
            Quaternion bodyEnd = Quaternion.Euler(12f, -sideDir * 24f, sideDir * 6f);

            Quaternion headStart = Quaternion.Euler(-4f, sideDir * 10f, 0f);
            Quaternion headEnd = Quaternion.Euler(8f, -sideDir * 14f, 0f);

            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                float ease = 1f - Mathf.Pow(1f - t, 3f);

                arm.localRotation = Quaternion.Slerp(armStart, armEnd, ease);
                if (_upperBodyPivot != null)
                    _upperBodyPivot.localRotation = Quaternion.Slerp(bodyStart, bodyEnd, ease);
                if (_headPivot != null)
                    _headPivot.localRotation = Quaternion.Slerp(headStart, headEnd, ease);

                vfxAccum += Time.deltaTime;
                if (bladeTip != null && vfxAccum >= 0.024f)
                {
                    vfxAccum = 0f;
                    Quaternion slashTilt = transform.rotation * Quaternion.Euler(0f, 0f, sideDir * 45f);
                    StartCoroutine(SpawnFadingSlashVFX(bladeTip.position, slashTilt, 0.5f));
                }

                yield return null;
            }

            // Thu thân, cổ/đầu, vai & tay về tư thế thủ mượt mà
            float ret = 0f;
            while (ret < 0.22f)
            {
                ret += Time.deltaTime;
                float rt = ret / 0.22f;
                arm.localRotation = Quaternion.Slerp(armEnd, Quaternion.identity, rt);
                if (_upperBodyPivot != null)
                    _upperBodyPivot.localRotation = Quaternion.Slerp(_upperBodyPivot.localRotation, Quaternion.identity, rt);
                if (_headPivot != null)
                    _headPivot.localRotation = Quaternion.Slerp(_headPivot.localRotation, Quaternion.identity, rt);
                yield return null;
            }

            arm.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            if (_headPivot != null) _headPivot.localRotation = Quaternion.identity;
        }

        private IEnumerator SpawnFadingSlashVFX(Vector3 pos, Quaternion rot, float lifetime)
        {
            if (_unlitShader == null)
                _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");

            var trail = GameObject.CreatePrimitive(PrimitiveType.Cube);
            trail.name = "SusanooSlashVFX";
            trail.transform.position = pos;
            trail.transform.rotation = rot;
            Destroy(trail.GetComponent<Collider>());

            // Dùng màu đỏ-cam lửa đậm đà (không bị cháy trắng khi gặp Bloom)
            var mat = CreateTransparentUnlitMat(_unlitShader, new Color(1.0f, 0.26f, 0.05f, 0.72f));
            var mr = trail.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var spark = GameObject.CreatePrimitive(PrimitiveType.Cube);
            spark.name = "SusanooSlashSpark";
            spark.transform.position = pos + Random.insideUnitSphere * 0.35f;
            Destroy(spark.GetComponent<Collider>());
            var sparkMr = spark.GetComponent<MeshRenderer>();
            sparkMr.sharedMaterial = mat;
            sparkMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Vector3 startScale = new Vector3(1.9f, 0.14f, 0.55f);
            Vector3 endScale = new Vector3(0.40f, 0.04f, 0.12f);
            Vector3 sparkDrift = new Vector3(Random.Range(-1.1f, 1.1f), Random.Range(0.7f, 2.0f), Random.Range(-1.1f, 1.1f));

            float t = 0f;
            while (t < lifetime && trail != null)
            {
                t += Time.deltaTime;
                float ratio = Mathf.Clamp01(t / lifetime);
                float alpha = (1f - ratio) * 0.72f;
                Color c = Color.Lerp(new Color(1.0f, 0.32f, 0.06f, alpha), new Color(0.85f, 0.08f, 0.02f, 0f), ratio);
                mat.SetColor("_BaseColor", c);
                mat.color = c;

                trail.transform.localScale = Vector3.Lerp(startScale, endScale, ratio);
                if (spark != null)
                {
                    spark.transform.position += sparkDrift * Time.deltaTime;
                    spark.transform.localScale = Vector3.one * Mathf.Lerp(0.22f, 0.03f, ratio);
                }
                yield return null;
            }

            if (trail != null) Destroy(trail);
            if (spark != null) Destroy(spark);
            if (mat != null) Destroy(mat);
        }

        private void BuildSusanooMesh()
        {
            _susanooRoot = new GameObject("SusanooDemon");
            _susanooRoot.transform.SetParent(transform, false);
            _susanooRoot.transform.localPosition = new Vector3(0f, 0.55f, -1.15f);
            _susanooRoot.transform.localRotation = Quaternion.identity;

            // Pivot thân trên để xoay cả thân, vai và cổ khi vung kiếm
            var upperGo = new GameObject("UpperBodyPivot");
            upperGo.transform.SetParent(_susanooRoot.transform, false);
            upperGo.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            _upperBodyPivot = upperGo.transform;

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? _unlitShader;

            // Màu Susanoo đậm đà, rực lửa rõ nét hơn nhưng vẫn giữ độ trong suốt bán linh thể
            Material auraRedMat = CreateTransparentUnlitMat(_unlitShader, new Color(0.92f, 0.12f, 0.08f, 0.52f));
            Material darkCrimsonMat = CreateTransparentUnlitMat(_unlitShader, new Color(0.48f, 0.04f, 0.06f, 0.64f));
            Material ribGlowMat = CreateTransparentUnlitMat(_unlitShader, new Color(1.0f, 0.32f, 0.14f, 0.78f));

            Material hornGoldMat = CreateOpaqueEmissiveMat(urpLit, new Color(1.0f, 0.84f, 0.44f), new Color(1.1f, 0.75f, 0.20f));
            Material eyeYellowMat = CreateOpaqueEmissiveMat(urpLit, new Color(1.0f, 0.95f, 0.28f), new Color(2.8f, 2.1f, 0.25f));
            Material bladeFireMat = CreateOpaqueEmissiveMat(urpLit, new Color(1.0f, 0.76f, 0.32f), new Color(2.6f, 1.1f, 0.20f));
            Material guardRedMat = CreateOpaqueEmissiveMat(urpLit, new Color(0.68f, 0.12f, 0.12f), new Color(0.8f, 0.12f, 0.08f));

            // Thân chính gắn vào _upperBodyPivot
            CreateBox("Torso", _upperBodyPivot, new Vector3(0f, 0.8f, 0f), new Vector3(2.2f, 2.5f, 1.35f), auraRedMat);

            // 6 thanh xương sườn phát sáng 2 bên hông
            for (int i = 0; i < 3; i++)
            {
                float ry = 0.05f + i * 0.52f;
                CreateBox($"Rib_L_{i}", _upperBodyPivot, new Vector3(-1.32f, ry, 0.1f), new Vector3(0.55f, 0.24f, 0.36f), ribGlowMat);
                CreateBox($"Rib_R_{i}", _upperBodyPivot, new Vector3(1.32f, ry, 0.1f), new Vector3(0.55f, 0.24f, 0.36f), ribGlowMat);
            }

            // Pivot cổ/đầu riêng để xoay theo hướng chém
            var headPivotGo = new GameObject("HeadNeckPivot");
            headPivotGo.transform.SetParent(_upperBodyPivot, false);
            headPivotGo.transform.localPosition = new Vector3(0f, 2.15f, 0f);
            _headPivot = headPivotGo.transform;

            CreateBox("Head", _headPivot, new Vector3(0f, 0.50f, 0f), new Vector3(1.35f, 1.3f, 1.3f), auraRedMat);
            CreateBox("Brow_L", _headPivot, new Vector3(-0.34f, 0.77f, 0.66f), new Vector3(0.36f, 0.12f, 0.12f), darkCrimsonMat);
            CreateBox("Brow_R", _headPivot, new Vector3(0.34f, 0.77f, 0.66f), new Vector3(0.36f, 0.12f, 0.12f), darkCrimsonMat);
            CreateBox("Eye_L", _headPivot, new Vector3(-0.34f, 0.57f, 0.66f), new Vector3(0.28f, 0.18f, 0.08f), eyeYellowMat);
            CreateBox("Eye_R", _headPivot, new Vector3(0.34f, 0.57f, 0.66f), new Vector3(0.28f, 0.18f, 0.08f), eyeYellowMat);
            CreateBox("Fang_L", _headPivot, new Vector3(-0.24f, 0.07f, 0.66f), new Vector3(0.14f, 0.22f, 0.12f), hornGoldMat);
            CreateBox("Fang_R", _headPivot, new Vector3(0.24f, 0.07f, 0.66f), new Vector3(0.14f, 0.22f, 0.12f), hornGoldMat);

            // 2 Sừng vàng 2 đốt gắn vào đầu
            CreateBox("HornBase_L", _headPivot, new Vector3(-0.55f, 1.40f, 0f), new Vector3(0.28f, 0.65f, 0.28f), hornGoldMat);
            CreateBox("HornTip_L", _headPivot, new Vector3(-0.68f, 1.90f, 0f), new Vector3(0.22f, 0.65f, 0.22f), hornGoldMat);
            CreateBox("HornBase_R", _headPivot, new Vector3(0.55f, 1.40f, 0f), new Vector3(0.28f, 0.65f, 0.28f), hornGoldMat);
            CreateBox("HornTip_R", _headPivot, new Vector3(0.68f, 1.90f, 0f), new Vector3(0.22f, 0.65f, 0.22f), hornGoldMat);

            // Tay trái & Tay phải (BAO GỒM CẢ GIÁP VAI để vai chuyển động theo cánh tay khi vung kiếm!)
            _leftArmPivot = CreateShoulderArmWithSword("LeftArm", new Vector3(-1.68f, 1.75f, 0.15f), darkCrimsonMat, auraRedMat, ribGlowMat, guardRedMat, bladeFireMat, out _leftBladeTip);
            _rightArmPivot = CreateShoulderArmWithSword("RightArm", new Vector3(1.68f, 1.75f, 0.15f), darkCrimsonMat, auraRedMat, ribGlowMat, guardRedMat, bladeFireMat, out _rightBladeTip);

            // Hạt lửa đỏ-cam bay xung quanh Susanoo
            CreateEmberAuraParticles(_susanooRoot.transform);
        }

        private Transform CreateShoulderArmWithSword(string name, Vector3 pivotPos, Material shoulderMat, Material armMat, Material fistMat, Material guardMat, Material bladeMat, out Transform bladeTip)
        {
            GameObject pivot = new GameObject(name + "ShoulderPivot");
            pivot.transform.SetParent(_upperBodyPivot, false);
            pivot.transform.localPosition = pivotPos;

            // Giáp vai + Lõi lửa đỉnh vai gắn trực tiếp vào Pivot -> vai cử động theo từng cú chém!
            CreateBox("Shoulder", pivot.transform, new Vector3(0f, 0.05f, -0.10f), new Vector3(1.15f, 1.05f, 1.15f), shoulderMat);
            CreateBox("ShoulderCore", pivot.transform, new Vector3(0f, 0.50f, -0.10f), new Vector3(0.45f, 0.45f, 0.45f), fistMat);

            // Cánh tay + Nắm đấm + Kiếm lửa
            CreateBox("Arm", pivot.transform, new Vector3(0f, -0.95f, 0.10f), new Vector3(0.62f, 1.55f, 0.62f), armMat);
            CreateBox("Fist", pivot.transform, new Vector3(0f, -1.85f, 0.30f), new Vector3(0.82f, 0.72f, 0.82f), fistMat);
            CreateBox("Guard", pivot.transform, new Vector3(0f, -1.85f, 0.80f), new Vector3(0.75f, 0.24f, 0.20f), guardMat);
            CreateBox("Blade", pivot.transform, new Vector3(0f, -1.85f, 2.30f), new Vector3(0.22f, 0.24f, 2.95f), bladeMat);

            var tipGo = new GameObject(name + "BladeTip");
            tipGo.transform.SetParent(pivot.transform, false);
            tipGo.transform.localPosition = new Vector3(0f, -1.85f, 3.15f);
            bladeTip = tipGo.transform;

            return pivot.transform;
        }

        private void CreateEmberAuraParticles(Transform parent)
        {
            var go = new GameObject("SusanooEmbersVFX");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 2.4f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.20f);
            main.maxParticles = 110;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.28f, 0.10f, 0.95f),
                new Color(1.0f, 0.76f, 0.22f, 0.95f));

            var emission = ps.emission;
            emission.rateOverTime = 42f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(4.8f, 5.0f, 3.4f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            vel.y = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            var mat = CreateTransparentUnlitMat(_particleShader, new Color(1.0f, 0.45f, 0.15f, 0.95f));
            psr.sharedMaterial = mat;
        }

        private Material CreateTransparentUnlitMat(Shader shader, Color color)
        {
            var mat = new Material(shader);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            mat.SetColor("_BaseColor", color);
            mat.color = color;
            return mat;
        }

        private Material CreateOpaqueEmissiveMat(Shader shader, Color baseColor, Color emission)
        {
            var mat = new Material(shader);
            mat.SetColor("_BaseColor", baseColor);
            mat.color = baseColor;
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission);
            return mat;
        }

        private void CreateBox(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPos;
            box.transform.localScale = scale;
            Destroy(box.GetComponent<Collider>());
            var mr = box.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
