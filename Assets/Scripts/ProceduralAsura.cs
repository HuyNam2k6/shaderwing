using UnityEngine;
using UnityEngine.InputSystem;

namespace Shaderwing.Procedural
{
    /// <summary>
    /// Dựng nhân vật Hệ Tu La (Asura) + Quỷ Susanoo 100% bằng code (Cube + URP Emission).
    /// Gắn script này vào 1 Empty GameObject trong Scene rồi bấm Play.
    /// Nhấn Space để bật/tắt Susanoo.
    /// </summary>
    public class ProceduralAsura : MonoBehaviour
    {
        [Header("Susanoo")]
        public bool showSusanoo = true;

        private Transform _leftArmPivot;
        private Transform _rightArmPivot;
        private Transform _susanooRoot;
        private Transform _susanooLeftArm;
        private Transform _susanooRightArm;

        private Material _bodyMat;
        private Material _skinMat;
        private Material _fistGlowMat;
        private Material _susanooMat;
        private Material _susanooEyeMat;
        private Material _swordGlowMat;

        private void Start()
        {
            InitMaterials();
            BuildAsura();
            BuildSusanoo();
            _susanooRoot.gameObject.SetActive(showSusanoo);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.spaceKey.wasPressedThisFrame)
            {
                showSusanoo = !showSusanoo;
                if (_susanooRoot != null)
                    _susanooRoot.gameObject.SetActive(showSusanoo);
            }

            // Idle breathing nhẹ
            float breath = Mathf.Sin(Time.time * 2.5f) * 0.03f;
            if (_leftArmPivot != null)
                _leftArmPivot.localRotation = Quaternion.Euler(breath * 120f, 0f, -8f);
            if (_rightArmPivot != null)
                _rightArmPivot.localRotation = Quaternion.Euler(-breath * 120f, 0f, 8f);

            if (_susanooRoot != null && _susanooRoot.gameObject.activeSelf)
            {
                _susanooRoot.localPosition = new Vector3(0f, 1.4f + Mathf.Sin(Time.time * 2f) * 0.08f, -0.9f);
            }
        }

        private void InitMaterials()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");

            _bodyMat = CreateMat(urpLit, new Color(0.15f, 0.15f, 0.18f), Color.black, 0f);
            _skinMat = CreateMat(urpLit, new Color(0.85f, 0.7f, 0.58f), Color.black, 0f);
            _fistGlowMat = CreateMat(urpLit, new Color(0.9f, 0.1f, 0.1f), new Color(2.5f, 0.2f, 0.1f), 0f);
            _susanooMat = CreateMat(urpLit, new Color(0.85f, 0.08f, 0.08f, 0.45f), new Color(1.4f, 0.1f, 0.1f), 0.45f, true);
            _susanooEyeMat = CreateMat(urpLit, Color.yellow, new Color(3f, 2.2f, 0.2f), 0f);
            _swordGlowMat = CreateMat(urpLit, new Color(1f, 0.35f, 0.1f), new Color(3f, 0.8f, 0.15f), 0f);
        }

        private Material CreateMat(Shader shader, Color baseColor, Color emission, float alpha, bool transparent = false)
        {
            var mat = new Material(shader);
            mat.color = baseColor;
            if (emission != Color.black)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission);
            }
            if (transparent)
            {
                mat.SetFloat("_Surface", 1f); // URP Transparent
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = 3000;
            }
            return mat;
        }

        private void BuildAsura()
        {
            var root = new GameObject("Asura_Body").transform;
            root.SetParent(transform, false);

            // Chân
            CreateCube("Leg_L", root, new Vector3(-0.18f, 0.4f, 0f), new Vector3(0.26f, 0.8f, 0.28f), _bodyMat);
            CreateCube("Leg_R", root, new Vector3(0.18f, 0.4f, 0f), new Vector3(0.26f, 0.8f, 0.28f), _bodyMat);

            // Thân
            CreateCube("Torso", root, new Vector3(0f, 1.15f, 0f), new Vector3(0.65f, 0.75f, 0.35f), _bodyMat);

            // Đầu + Mắt
            var head = CreateCube("Head", root, new Vector3(0f, 1.78f, 0f), new Vector3(0.45f, 0.45f, 0.45f), _skinMat).transform;
            CreateCube("Eye_L", head, new Vector3(-0.1f, 0.04f, 0.23f), new Vector3(0.08f, 0.05f, 0.02f), _fistGlowMat);
            CreateCube("Eye_R", head, new Vector3(0.1f, 0.04f, 0.23f), new Vector3(0.08f, 0.05f, 0.02f), _fistGlowMat);

            // Tay trái + Nắm đấm phát sáng
            _leftArmPivot = new GameObject("ArmPivot_L").transform;
            _leftArmPivot.SetParent(root, false);
            _leftArmPivot.localPosition = new Vector3(-0.46f, 1.45f, 0f);
            CreateCube("Arm_L", _leftArmPivot, new Vector3(0f, -0.25f, 0f), new Vector3(0.22f, 0.5f, 0.22f), _skinMat);
            CreateCube("Fist_L", _leftArmPivot, new Vector3(0f, -0.58f, 0f), new Vector3(0.28f, 0.26f, 0.28f), _fistGlowMat);

            // Tay phải + Nắm đấm phát sáng
            _rightArmPivot = new GameObject("ArmPivot_R").transform;
            _rightArmPivot.SetParent(root, false);
            _rightArmPivot.localPosition = new Vector3(0.46f, 1.45f, 0f);
            CreateCube("Arm_R", _rightArmPivot, new Vector3(0f, -0.25f, 0f), new Vector3(0.22f, 0.5f, 0.22f), _skinMat);
            CreateCube("Fist_R", _rightArmPivot, new Vector3(0f, -0.58f, 0f), new Vector3(0.28f, 0.26f, 0.28f), _fistGlowMat);
        }

        private void BuildSusanoo()
        {
            _susanooRoot = new GameObject("Susanoo_Root").transform;
            _susanooRoot.SetParent(transform, false);
            _susanooRoot.localPosition = new Vector3(0f, 1.4f, -0.9f);

            // Thân Quỷ
            CreateCube("S_Torso", _susanooRoot, new Vector3(0f, 0.8f, 0f), new Vector3(1.8f, 1.8f, 1.0f), _susanooMat);

            // Đầu Quỷ + 2 Sừng + Mắt
            var sHead = CreateCube("S_Head", _susanooRoot, new Vector3(0f, 2.2f, 0.1f), new Vector3(1.0f, 1.0f, 1.0f), _susanooMat).transform;
            CreateCube("S_Horn_L", sHead, new Vector3(-0.35f, 0.7f, 0.1f), new Vector3(0.18f, 0.6f, 0.18f), _swordGlowMat);
            CreateCube("S_Horn_R", sHead, new Vector3(0.35f, 0.7f, 0.1f), new Vector3(0.18f, 0.6f, 0.18f), _swordGlowMat);
            CreateCube("S_Eye_L", sHead, new Vector3(-0.22f, 0.1f, 0.51f), new Vector3(0.2f, 0.1f, 0.04f), _susanooEyeMat);
            CreateCube("S_Eye_R", sHead, new Vector3(0.22f, 0.1f, 0.51f), new Vector3(0.2f, 0.1f, 0.04f), _susanooEyeMat);

            // Tay trái + Kiếm 1
            _susanooLeftArm = new GameObject("S_ArmPivot_L").transform;
            _susanooLeftArm.SetParent(_susanooRoot, false);
            _susanooLeftArm.localPosition = new Vector3(-1.25f, 1.4f, 0.2f);
            CreateCube("S_Arm_L", _susanooLeftArm, new Vector3(0f, -0.6f, 0.3f), new Vector3(0.5f, 1.4f, 0.5f), _susanooMat);
            CreateCube("S_Sword_L", _susanooLeftArm, new Vector3(0f, -1.2f, 1.4f), new Vector3(0.14f, 0.28f, 2.4f), _swordGlowMat);

            // Tay phải + Kiếm 2
            _susanooRightArm = new GameObject("S_ArmPivot_R").transform;
            _susanooRightArm.SetParent(_susanooRoot, false);
            _susanooRightArm.localPosition = new Vector3(1.25f, 1.4f, 0.2f);
            CreateCube("S_Arm_R", _susanooRightArm, new Vector3(0f, -0.6f, 0.3f), new Vector3(0.5f, 1.4f, 0.5f), _susanooMat);
            CreateCube("S_Sword_R", _susanooRightArm, new Vector3(0f, -1.2f, 1.4f), new Vector3(0.14f, 0.28f, 2.4f), _swordGlowMat);
        }

        private GameObject CreateCube(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;

            // Bỏ Collider để tránh va chạm vật lý thừa
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            var renderer = go.GetComponent<Renderer>();
            if (renderer != null && mat != null)
                renderer.sharedMaterial = mat;

            return go;
        }
    }
}
