using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Shaderwing
{
    /// <summary>
    /// Phase 1 Core Controller for Hệ Tu La (Asura):
    /// - Procedural Voxel Character + Walk/Punch Animation
    /// - Mobile Virtual Joystick + Action Buttons (also supports Keyboard/Mouse in Editor)
    /// - 3-Hit Punch Combo + Thiên Thạch Giáng Thế (Meteor Drop) + Quỷ Thức Tỉnh (Susanoo)
    /// </summary>
    [RequireComponent(typeof(PlayerStats))]
    [RequireComponent(typeof(SusanooController))]
    public class AsuraPlayerController : MonoBehaviour
    {
        [Header("Movement")]
        public float moveSpeed = 6f;
        public float jumpForce = 8f;
        public float gravity = -20f;

        [Header("Skill Costs (Nội năng)")]
        public float meteorEnergyCost = 35f;
        public float susanooEnergyCost = 80f;

        private VoxelMapGenerator mapGen;
        private PlayerStats stats;
        private SusanooController susanoo;

        private Transform leftArmPivot, rightArmPivot, leftLegPivot, rightLegPivot;
        private Transform camTransform;

        private float verticalVelocity = 0f;
        private bool isGrounded = false;
        private bool isBusyInSkill = false;
        private float walkTime = 0f;
        private int comboStep = 0;
        private float lastPunchTime = 0f;

        // Mobile Virtual Joystick state
        private Vector2 joystickInput = Vector2.zero;
        private bool isDraggingJoystick = false;
        private Texture2D circleTex;
        private GUIStyle _btnStyle;
        private float camYaw = 0f;
        private float camPitch = 22f;

        private void Start()
        {
            stats = GetComponent<PlayerStats>();
            susanoo = GetComponent<SusanooController>();

            // Generate Voxel Map
            GameObject mapObj = new GameObject("MapManager");
            mapGen = mapObj.AddComponent<VoxelMapGenerator>();
            mapGen.Generate();

            // Place player at center
            float startX = mapGen.mapSize / 2f;
            float startZ = mapGen.mapSize / 2f;
            transform.position = new Vector3(startX, mapGen.GetGroundY(startX, startZ) + 1f, startZ);

            BuildCharacterMesh();
            SetupCamera();
        }

        private void Update()
        {
            HandleKeyboardShortcuts();
            HandleMovement();
            HandleCamera();
        }

        private void HandleKeyboardShortcuts()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.jKey.wasPressedThisFrame) TriggerPunch();
                if (kb.kKey.wasPressedThisFrame) TriggerMeteorDrop();
                if (kb.lKey.wasPressedThisFrame) TriggerSusanoo();
                if (kb.spaceKey.wasPressedThisFrame) TriggerJump();

                if (kb.qKey.isPressed) camYaw -= 90f * Time.deltaTime;
                if (kb.eKey.isPressed) camYaw += 90f * Time.deltaTime;
            }

            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                camYaw += delta.x * 0.28f;
                camPitch = Mathf.Clamp(camPitch - delta.y * 0.24f, 5f, 65f);
            }
        }

        private void HandleMovement()
        {
            if (isBusyInSkill) return;

            float h = joystickInput.x;
            float v = joystickInput.y;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
            }

            Vector3 forward = Quaternion.Euler(0, camYaw, 0) * Vector3.forward;
            Vector3 right = Quaternion.Euler(0, camYaw, 0) * Vector3.right;
            Vector3 moveDir = (forward * v + right * h);
            if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

            Vector3 pos = transform.position;
            pos += moveDir * moveSpeed * Time.deltaTime;
            pos.x = Mathf.Clamp(pos.x, 1f, mapGen.mapSize - 2f);
            pos.z = Mathf.Clamp(pos.z, 1f, mapGen.mapSize - 2f);

            if (moveDir.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(moveDir);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 12f * Time.deltaTime);
            }

            verticalVelocity += gravity * Time.deltaTime;
            pos.y += verticalVelocity * Time.deltaTime;

            float groundY = mapGen.GetGroundY(pos.x, pos.z);
            if (pos.y <= groundY)
            {
                pos.y = groundY;
                verticalVelocity = 0f;
                isGrounded = true;
            }
            else
            {
                isGrounded = false;
            }

            transform.position = pos;

            // Procedural Walk Animation
            if (moveDir.sqrMagnitude > 0.05f && isGrounded)
            {
                walkTime += Time.deltaTime * 11f;
                float angle = Mathf.Sin(walkTime) * 42f;
                leftLegPivot.localRotation = Quaternion.Euler(-angle, 0, 0);
                rightLegPivot.localRotation = Quaternion.Euler(angle, 0, 0);
                if (Time.time - lastPunchTime > 0.3f)
                {
                    leftArmPivot.localRotation = Quaternion.Euler(angle, 0, 0);
                    rightArmPivot.localRotation = Quaternion.Euler(-angle, 0, 0);
                }
            }
            else
            {
                leftLegPivot.localRotation = Quaternion.identity;
                rightLegPivot.localRotation = Quaternion.identity;
                if (Time.time - lastPunchTime > 0.3f)
                {
                    leftArmPivot.localRotation = Quaternion.identity;
                    rightArmPivot.localRotation = Quaternion.identity;
                }
            }
        }

        private void HandleCamera()
        {
            if (camTransform == null) return;
            Quaternion rot = Quaternion.Euler(camPitch, camYaw, 0);
            Vector3 target = transform.position + Vector3.up * 1.6f;
            camTransform.position = target - (rot * Vector3.forward * 7.5f);
            camTransform.LookAt(target);
        }

        // ==========================================================
        // ACTIONS & SKILLS
        // ==========================================================
        public void TriggerJump()
        {
            if (isGrounded && !isBusyInSkill)
            {
                verticalVelocity = jumpForce;
                isGrounded = false;
            }
        }

        public void TriggerPunch()
        {
            if (isBusyInSkill) return;
            lastPunchTime = Time.time;
            comboStep = (comboStep % 3) + 1;

            if (comboStep == 1)
            {
                StartCoroutine(PunchRoutine(leftArmPivot));
                susanoo.SwingLeftSword();
            }
            else if (comboStep == 2)
            {
                StartCoroutine(PunchRoutine(rightArmPivot));
                susanoo.SwingRightSword();
            }
            else
            {
                StartCoroutine(PunchRoutine(leftArmPivot));
                StartCoroutine(PunchRoutine(rightArmPivot));
                susanoo.SwingCrossSwords();
            }
        }

        public void TriggerMeteorDrop()
        {
            if (isBusyInSkill) return;
            if (!stats.TrySpendEnergy(meteorEnergyCost)) return;
            StartCoroutine(MeteorDropRoutine());
        }

        public void TriggerSusanoo()
        {
            if (susanoo.IsActive) return;
            if (!stats.TrySpendEnergy(susanooEnergyCost)) return;
            susanoo.Activate(15f);
        }

        private IEnumerator PunchRoutine(Transform arm)
        {
            float t = 0f;
            while (t < 0.2f)
            {
                t += Time.deltaTime;
                float ang = Mathf.Sin((t / 0.2f) * Mathf.PI) * -95f;
                arm.localRotation = Quaternion.Euler(ang, 0, 0);
                yield return null;
            }
            arm.localRotation = Quaternion.identity;
        }

        private IEnumerator MeteorDropRoutine()
        {
            isBusyInSkill = true;
            Vector3 startPos = transform.position;
            Vector3 targetGround = startPos + transform.forward * 5f;
            targetGround.y = mapGen.GetGroundY(targetGround.x, targetGround.z);

            // 1. Leap high into the sky
            float leapTime = 0.45f;
            float elapsed = 0f;
            while (elapsed < leapTime)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / leapTime;
                transform.position = Vector3.Lerp(startPos, startPos + Vector3.up * 7f, Mathf.Sin(t * Mathf.PI * 0.5f));
                yield return null;
            }

            // 2. Spawn & Part Clouds high above
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material cloudMat = new Material(urpLit) { color = new Color(0.92f, 0.94f, 0.98f) };
            GameObject cloudL = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject cloudR = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cloudL.transform.position = targetGround + new Vector3(-1.5f, 14f, 0f);
            cloudR.transform.position = targetGround + new Vector3(1.5f, 14f, 0f);
            cloudL.transform.localScale = new Vector3(4f, 1.2f, 4f);
            cloudR.transform.localScale = new Vector3(4f, 1.2f, 4f);
            cloudL.GetComponent<Renderer>().material = cloudMat;
            cloudR.GetComponent<Renderer>().material = cloudMat;
            Destroy(cloudL.GetComponent<Collider>());
            Destroy(cloudR.GetComponent<Collider>());

            // 3. Spawn Giant Fiery Meteor
            GameObject meteor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            meteor.transform.position = targetGround + Vector3.up * 16f;
            meteor.transform.localScale = Vector3.one * 3.2f;
            Material meteorMat = new Material(urpLit) { color = new Color(1f, 0.3f, 0.05f) };
            meteorMat.EnableKeyword("_EMISSION");
            meteorMat.SetColor("_EmissionColor", new Color(1f, 0.35f, 0.05f) * 3f);
            meteor.GetComponent<Renderer>().material = meteorMat;
            Destroy(meteor.GetComponent<Collider>());

            // Drop meteor & part clouds simultaneously
            float dropTime = 0.55f;
            elapsed = 0f;
            Vector3 skyPos = transform.position;
            while (elapsed < dropTime)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / dropTime;
                meteor.transform.position = Vector3.Lerp(targetGround + Vector3.up * 16f, targetGround + Vector3.up * 1f, t * t);
                meteor.transform.Rotate(Vector3.one * 180f * Time.deltaTime);

                cloudL.transform.position += Vector3.left * 6f * Time.deltaTime;
                cloudR.transform.position += Vector3.right * 6f * Time.deltaTime;

                // Player lands back down
                transform.position = Vector3.Lerp(skyPos, startPos, t);
                yield return null;
            }

            // 4. Impact Explosion (Voxel sparks)
            Destroy(meteor);
            Destroy(cloudL);
            Destroy(cloudR);
            SpawnExplosionSparks(targetGround + Vector3.up * 0.5f, meteorMat);

            isBusyInSkill = false;
        }

        private void SpawnExplosionSparks(Vector3 center, Material mat)
        {
            for (int i = 0; i < 16; i++)
            {
                GameObject spark = GameObject.CreatePrimitive(PrimitiveType.Cube);
                spark.transform.position = center;
                spark.transform.localScale = Vector3.one * 0.45f;
                spark.GetComponent<Renderer>().material = mat;
                Destroy(spark.GetComponent<Collider>());
                Rigidbody rb = spark.AddComponent<Rigidbody>();
                rb.AddForce(new Vector3(Random.Range(-1f, 1f), Random.Range(0.5f, 1.5f), Random.Range(-1f, 1f)) * 8f, ForceMode.Impulse);
                Destroy(spark, 1.2f);
            }
        }

        // ==========================================================
        // MOBILE ON-SCREEN CONTROLS (OnGUI)
        // ==========================================================
        private void OnGUI()
        {
            if (circleTex == null) circleTex = CreateCircleTexture(64);
            if (_btnStyle == null)
            {
                _btnStyle = new GUIStyle(GUI.skin.button)
                {
                    fontSize = 15,
                    fontStyle = FontStyle.Bold
                };
            }

            float sw = Screen.width;
            float sh = Screen.height;

            // Smooth Circular Virtual Joystick on bottom-left
            Vector2 joyCenter = new Vector2(130f, sh - 130f);
            float joyRadius = 65f;
            float knobRadius = 26f;

            Event e = Event.current;
            Vector2 mousePos = e.mousePosition;

            if (e.type == EventType.MouseDown && Vector2.Distance(mousePos, joyCenter) <= joyRadius * 1.4f)
            {
                isDraggingJoystick = true;
            }
            else if (e.type == EventType.MouseUp)
            {
                isDraggingJoystick = false;
                joystickInput = Vector2.zero;
            }

            Vector2 knobPos = joyCenter;
            if (isDraggingJoystick)
            {
                Vector2 delta = mousePos - joyCenter;
                if (delta.magnitude > joyRadius)
                    delta = delta.normalized * joyRadius;

                knobPos = joyCenter + delta;
                joystickInput = new Vector2(delta.x / joyRadius, -delta.y / joyRadius);
            }

            // Draw outer ring & inner knob
            GUI.color = new Color(1f, 1f, 1f, 0.25f);
            GUI.DrawTexture(new Rect(joyCenter.x - joyRadius, joyCenter.y - joyRadius, joyRadius * 2f, joyRadius * 2f), circleTex);
            GUI.color = new Color(1f, 1f, 1f, 0.75f);
            GUI.DrawTexture(new Rect(knobPos.x - knobRadius, knobPos.y - knobRadius, knobRadius * 2f, knobRadius * 2f), circleTex);
            GUI.color = Color.white;

            // Action Buttons on bottom-right (Jump placed behind/above Attack to leave room for skills)
            if (GUI.Button(new Rect(sw - 135, sh - 115, 110, 85), "ĐẤM (J)", _btnStyle)) TriggerPunch();
            if (GUI.Button(new Rect(sw - 115, sh - 205, 90, 65), "NHẢY", _btnStyle)) TriggerJump();
            if (GUI.Button(new Rect(sw - 255, sh - 115, 105, 75), "THIÊN THẠCH\n(K)", _btnStyle)) TriggerMeteorDrop();
            if (GUI.Button(new Rect(sw - 255, sh - 205, 105, 75), "QUỶ THỨC\nTỈNH (L)", _btnStyle)) TriggerSusanoo();
        }

        private Texture2D CreateCircleTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float r = size / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(r, r));
                    tex.SetPixel(x, y, dist <= r ? Color.white : Color.clear);
                }
            }
            tex.Apply();
            return tex;
        }

        // ==========================================================
        // PROCEDURAL CHARACTER BUILDER
        // ==========================================================
        private void BuildCharacterMesh()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material skinMat = new Material(urpLit) { color = new Color(0.87f, 0.68f, 0.52f) };
            Material clothMat = new Material(urpLit) { color = new Color(0.15f, 0.16f, 0.22f) };
            Material beltMat = new Material(urpLit) { color = new Color(0.75f, 0.15f, 0.18f) };

            leftLegPivot = CreateLimb("LeftLeg", new Vector3(-0.14f, 0.75f, 0), new Vector3(0.24f, 0.75f, 0.24f), clothMat);
            rightLegPivot = CreateLimb("RightLeg", new Vector3(0.14f, 0.75f, 0), new Vector3(0.24f, 0.75f, 0.24f), clothMat);

            CreateBox("Torso", transform, new Vector3(0, 1.125f, 0), new Vector3(0.52f, 0.75f, 0.28f), clothMat);
            CreateBox("Belt", transform, new Vector3(0, 0.82f, 0), new Vector3(0.54f, 0.14f, 0.30f), beltMat);

            leftArmPivot = CreateLimb("LeftArm", new Vector3(-0.38f, 1.5f, 0), new Vector3(0.22f, 0.75f, 0.22f), skinMat);
            rightArmPivot = CreateLimb("RightArm", new Vector3(0.38f, 1.5f, 0), new Vector3(0.22f, 0.75f, 0.22f), skinMat);

            CreateBox("Head", transform, new Vector3(0, 1.75f, 0), new Vector3(0.5f, 0.5f, 0.5f), skinMat);
            CreateBox("Hair", transform, new Vector3(0, 1.98f, 0), new Vector3(0.54f, 0.18f, 0.54f), clothMat);
        }

        private Transform CreateLimb(string name, Vector3 pivotPos, Vector3 size, Material mat)
        {
            GameObject pivot = new GameObject(name + "Pivot");
            pivot.transform.parent = transform;
            pivot.transform.localPosition = pivotPos;
            CreateBox(name, pivot.transform, new Vector3(0, -size.y / 2f, 0), size, mat);
            return pivot.transform;
        }

        private void CreateBox(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.parent = parent;
            box.transform.localPosition = localPos;
            box.transform.localScale = scale;
            box.GetComponent<Renderer>().material = mat;
            Destroy(box.GetComponent<Collider>());
        }

        private void SetupCamera()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                GameObject camObj = new GameObject("Main Camera");
                cam = camObj.AddComponent<Camera>();
                camObj.tag = "MainCamera";
            }
            camTransform = cam.transform;
        }
    }
}
