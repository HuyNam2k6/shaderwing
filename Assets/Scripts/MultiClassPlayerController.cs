using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Shaderwing
{
    public enum HeroClass
    {
        TuLa,       // Hệ Tu La (Asura - Đánh tay + Thiên Thạch + Susanoo)
        KiemThanh,  // Hệ Kiếm Thánh (Blade Master - Kiếm phát sáng + Thập Tự Trảm + Thiên Kiếm Trận)
        LongToc     // Hệ Long Tộc (Dragonkin - Sừng & Cánh Rồng + Cầu Lửa + 3 Rồng Hộ Vệ)
    }

    /// <summary>
    /// Nhân vật Player 3 Hệ (Tu La / Kiếm Thánh / Long Tộc) dùng New Input System & Raycast Ground Check.
    /// Nhấn R để đổi hệ và đổi toàn bộ ngoại hình nhân vật ngay lập tức.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(PlayerStats))]
    [RequireComponent(typeof(SusanooController))]
    public class MultiClassPlayerController : MonoBehaviour
    {
        [Header("Hệ hiện tại (Nhấn R để đổi)")]
        public HeroClass currentClass = HeroClass.TuLa;

        [Header("Di chuyển & Vật lý Raycast")]
        public float moveSpeed = 9f;
        public float jumpForce = 10f;
        public float gravity = -24f;
        public float cameraDistance = 13.5f;
        public float cameraHeight = 3.0f;
        public float mobileFieldOfView = 68f;

        private const string BodyContainerName = "__PlayerVisualBody";

        private PlayerStats _stats;
        private SusanooController _susanoo;
        private Transform _bodyRoot;
        private Transform _upperBodyPivot, _headPivot;
        private Transform _leftArmPivot, _rightArmPivot, _leftLegPivot, _rightLegPivot;
        private GameObject _handSwordRoot;
        private Transform _camTransform;

        private float _verticalVelocity;
        private bool _isGrounded;
        private bool _isBusyInSkill;
        private float _walkTime;
        private int _comboStep;
        private float _lastAttackTime;
        private float _camYaw;
        private float _camPitch = 24f;
        private float _switchBannerTimer;
        private string _statusBannerText;
        private float _statusBannerTimer;

        private bool _overrideCameraActive;
        private bool _isChannelingMeteor;
        private bool _isRidingDragon;
        private float _meteorChargeTime;
        private float _meteorCurrentDamage;
        private float _shakeTimer;
        private float _shakeMagnitude;

        private class GuardianDragonAgent
        {
            public GameObject Root;
            public Transform[] Segments;
            public ProceduralEnemy Target;
            public bool IsBiting;
            public bool DidDealDamage;
            public float BiteTimer;
            public float AttackCooldown;
            public Vector3 BiteStartPos;
        }

        [Header("Mobile Joystick & HUD")]
        public bool showMobileControls = true;

        private Vector2 _joystickInput;
        private bool _isDraggingJoystickMouse;
        private int _joystickTouchId = -1;
        private int _cameraTouchId = -1;
        private bool _isSkillBtnHeld;
        private bool _skillBtnPressedThisFrame;
        private bool _sprintToggle;
        private bool _pointerUsedByUI;
        private Texture2D _circleTex;
        private Texture2D _ringTex;

        private readonly List<GuardianDragonAgent> _guardianDragons = new List<GuardianDragonAgent>();
        private float _dragonUltTimer;

        private void OnEnable()
        {
            BuildCharacterForClass(currentClass);
        }

        private void Start()
        {
            if (!Application.isPlaying) return;
            _stats = GetComponent<PlayerStats>();
            _susanoo = GetComponent<SusanooController>();
            if (Camera.main != null)
            {
                _camTransform = Camera.main.transform;
                Camera.main.fieldOfView = mobileFieldOfView;
            }
            BuildCharacterForClass(currentClass);
            InitMobileHUDTextures();
            SnapToGround();
        }

        private void Update()
        {
            if (!Application.isPlaying) return;

            if (_switchBannerTimer > 0f)
                _switchBannerTimer -= Time.deltaTime;
            if (_statusBannerTimer > 0f)
                _statusBannerTimer -= Time.deltaTime;

            _skillBtnPressedThisFrame = false;
            _pointerUsedByUI = false;

            UpdateOrbitDragons();
            if (showMobileControls) UpdateMobileControlsInput();
            HandleInput();
            HandleMovementAndRaycastPhysics();
            HandleCamera();
        }

        private void HandleInput()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (kb != null)
            {
                if (kb.rKey.wasPressedThisFrame)
                    CycleHeroClass();

                if (kb.spaceKey.wasPressedThisFrame)
                    TriggerJump();

                if (kb.jKey.wasPressedThisFrame)
                    TriggerBasicAttack();

                if (kb.kKey.wasPressedThisFrame)
                    TriggerSkill();

                if (kb.lKey.wasPressedThisFrame)
                    TriggerUltimate();

                if (kb.qKey.isPressed) _camYaw -= 100f * Time.deltaTime;
                if (kb.eKey.isPressed) _camYaw += 100f * Time.deltaTime;
            }

            if (mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame && !_pointerUsedByUI)
                    TriggerBasicAttack();

                if (mouse.rightButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _camYaw += delta.x * 0.28f;
                    _camPitch = Mathf.Clamp(_camPitch - delta.y * 0.24f, -45f, 82f);
                }

                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                    cameraDistance = Mathf.Clamp(cameraDistance - scrollY * 0.015f, 5f, 28f);
            }
        }

        private void TriggerJump()
        {
            if (_isGrounded && !_isBusyInSkill)
            {
                _verticalVelocity = jumpForce;
                _isGrounded = false;
            }
        }

        public void CycleHeroClass()
        {
            int next = ((int)currentClass + 1) % 3;
            currentClass = (HeroClass)next;
            _comboStep = 0;
            _switchBannerTimer = 2.5f;
            BuildCharacterForClass(currentClass);
            SpawnSwitchFlashVFX();
        }

        private void HandleMovementAndRaycastPhysics()
        {
            if (_isBusyInSkill) return;

            var kb = Keyboard.current;
            float h = _joystickInput.x;
            float v = _joystickInput.y;
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
            }

            Vector3 forward = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
            Vector3 right = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;
            Vector3 moveDir = forward * v + right * h;
            bool isMoving = moveDir.sqrMagnitude > 0.001f;
            if (isMoving) moveDir.Normalize();

            Vector3 pos = transform.position;
            if (isMoving)
            {
                // Sub-step + tách trục X/Z bằng Raycast đa tia (chống xuyên cây Anh Đào, cột nhà, vách đá & trượt mượt dọc tường)
                bool sprinting = _sprintToggle || (kb != null && kb.leftShiftKey.isPressed);
                float curSpeed = sprinting ? moveSpeed * 1.65f : moveSpeed;
                Vector3 totalMove = moveDir * (curSpeed * Time.deltaTime);

                int subSteps = Mathf.Max(1, Mathf.CeilToInt(totalMove.magnitude / 0.40f));
                Vector3 stepMove = totalMove / subSteps;

                for (int s = 0; s < subSteps; s++)
                {
                    if (Mathf.Abs(stepMove.x) > 0.0001f)
                    {
                        Vector3 dirX = new Vector3(Mathf.Sign(stepMove.x), 0f, 0f);
                        float distX = Mathf.Abs(stepMove.x);
                        if (CanMoveHorizontal(pos, dirX, distX))
                            pos.x += stepMove.x;
                    }
                    if (Mathf.Abs(stepMove.z) > 0.0001f)
                    {
                        Vector3 dirZ = new Vector3(0f, 0f, Mathf.Sign(stepMove.z));
                        float distZ = Mathf.Abs(stepMove.z);
                        if (CanMoveHorizontal(pos, dirZ, distZ))
                            pos.z += stepMove.z;
                    }
                }

                Quaternion targetRot = Quaternion.LookRotation(moveDir);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 14f * Time.deltaTime);

                // Animation chạy
                _walkTime += Time.deltaTime * 11f;
                float swing = Mathf.Sin(_walkTime) * 38f;
                if (_leftLegPivot != null) _leftLegPivot.localRotation = Quaternion.Euler(swing, 0f, 0f);
                if (_rightLegPivot != null) _rightLegPivot.localRotation = Quaternion.Euler(-swing, 0f, 0f);
                if (Time.time - _lastAttackTime > 0.35f)
                {
                    if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-swing * 0.7f, 0f, -6f);
                    if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(swing * 0.7f, 0f, 6f);
                }
            }
            else
            {
                float breath = Mathf.Sin(Time.time * 2.5f) * 4f;
                if (_leftLegPivot != null) _leftLegPivot.localRotation = Quaternion.Slerp(_leftLegPivot.localRotation, Quaternion.identity, 10f * Time.deltaTime);
                if (_rightLegPivot != null) _rightLegPivot.localRotation = Quaternion.Slerp(_rightLegPivot.localRotation, Quaternion.identity, 10f * Time.deltaTime);
                if (Time.time - _lastAttackTime > 0.35f)
                {
                    if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(breath, 0f, -6f);
                    if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-breath, 0f, 6f);
                }
            }

            // Kiểm tra trần nhà bằng Raycast khi nhảy lên (không đâm xuyên mái chòi / hang / cầu)
            if (_verticalVelocity > 0f && Physics.Raycast(pos + Vector3.up * 1.75f, Vector3.up, 0.55f))
                _verticalVelocity = 0f;

            // Trọng lực & Ground Check bằng Raycast (theo GDD Mục 5)
            _verticalVelocity += gravity * Time.deltaTime;
            pos.y += _verticalVelocity * Time.deltaTime;

            float groundRayDist = 1.15f + Mathf.Max(0.45f, -_verticalVelocity * Time.deltaTime + 0.35f);
            if (Physics.Raycast(new Vector3(pos.x, pos.y + 1.15f, pos.z), Vector3.down, out RaycastHit hit, groundRayDist))
            {
                if (_verticalVelocity <= 0f && pos.y <= hit.point.y + 0.12f && hit.point.y <= pos.y + 1.15f)
                {
                    pos.y = hit.point.y;
                    _verticalVelocity = 0f;
                    _isGrounded = true;
                }
            }
            else
            {
                _isGrounded = false;
                if (pos.y < -25f) // Rơi khỏi đảo -> hồi sinh về quảng trường trung tâm (tránh gốc cây Anh Đào)
                {
                    pos = new Vector3(0f, 3f, -18f);
                    _verticalVelocity = 0f;
                }
            }

            transform.position = pos;
        }

        private bool CanMoveHorizontal(Vector3 currentPos, Vector3 dir, float dist)
        {
            float castDist = dist + 0.48f;
            Vector3 sideDir = Vector3.Cross(Vector3.up, dir);
            float[] heights = { 1.18f, 1.65f, 2.05f };
            float[] sideOffsets = { -0.36f, 0f, 0.36f };

            // Lưới Raycast 3 độ cao × 3 bề ngang -> chặn chắc chắn thân cây, cột nhà, vách đá & tường cao
            for (int hi = 0; hi < heights.Length; hi++)
            {
                for (int si = 0; si < sideOffsets.Length; si++)
                {
                    Vector3 origin = currentPos + Vector3.up * heights[hi] + sideDir * sideOffsets[si];
                    if (Physics.Raycast(origin, dir, castDist))
                        return false;
                }
            }

            // Kiểm tra độ cao bậc thềm tại vị trí tiếp theo (chỉ cho phép bước bậc <= 1.12m)
            Vector3 nextPos = currentPos + dir * dist;
            if (Physics.Raycast(new Vector3(nextPos.x, currentPos.y + 1.35f, nextPos.z), Vector3.down, out RaycastHit stepHit, 1.35f))
            {
                if (stepHit.point.y > currentPos.y + 1.12f)
                    return false;
            }

            // Kiểm tra tia ngang tầm đầu gối/eo (0.55m): nếu đụng vật cản mà đỉnh không phải bậc <= 1.12m thì chặn
            if (Physics.Raycast(currentPos + Vector3.up * 0.55f, dir, castDist))
            {
                if (!Physics.Raycast(new Vector3(nextPos.x, currentPos.y + 1.25f, nextPos.z), Vector3.down, out RaycastHit lowHit, 1.30f) ||
                    lowHit.point.y > currentPos.y + 1.12f)
                {
                    return false;
                }
            }

            return true;
        }

        private void SnapToGround()
        {
            Vector3 pos = transform.position;
            if (Physics.Raycast(new Vector3(pos.x, pos.y + 10f, pos.z), Vector3.down, out RaycastHit hit, 30f))
            {
                pos.y = hit.point.y;
                transform.position = pos;
            }
        }

        private void TriggerCameraShake(float duration, float magnitude)
        {
            _shakeTimer = Mathf.Max(_shakeTimer, duration);
            _shakeMagnitude = Mathf.Max(_shakeMagnitude, magnitude);
        }

        private void HandleCamera()
        {
            if (_camTransform == null || _overrideCameraActive) return;
            Vector3 pivot = transform.position + Vector3.up * cameraHeight;
            Quaternion rot = Quaternion.Euler(_camPitch, _camYaw, 0f);
            Vector3 targetPos = pivot + rot * new Vector3(0f, 0f, -cameraDistance);
            Vector3 finalPos = Vector3.Lerp(_camTransform.position, targetPos, 12f * Time.deltaTime);

            if (_shakeTimer > 0f)
            {
                _shakeTimer -= Time.deltaTime;
                finalPos += Random.insideUnitSphere * _shakeMagnitude * Mathf.Clamp01(_shakeTimer * 2.5f);
            }

            _camTransform.position = finalPos;
            _camTransform.LookAt(pivot);
        }

        #region Combat & Skills (3 Hệ)

        private void TriggerBasicAttack()
        {
            if (_isBusyInSkill || Time.time - _lastAttackTime < 0.28f) return;
            _lastAttackTime = Time.time;
            _comboStep = (_comboStep % 3) + 1;

            switch (currentClass)
            {
                case HeroClass.TuLa:
                    if (_susanoo != null && _susanoo.IsActive)
                    {
                        // Khi bật Susanoo: Player đứng xem Susanoo chém chéo hình dấu X (trái trước -> phải sau), Player KHÔNG tự đấm
                        _susanoo.SwingLeftThenRightCombo();
                        DamageEnemiesInRadius(transform.position + transform.forward * 3.8f, 4.5f, 45f);
                    }
                    else
                    {
                        StartCoroutine(PunchRoutine(_comboStep));
                        DamageEnemiesInRadius(transform.position + transform.forward * 1.8f, 2.4f, 20f);
                    }
                    break;

                case HeroClass.KiemThanh:
                    StartCoroutine(SwordSlashRoutine(_comboStep));
                    DamageEnemiesInRadius(transform.position + transform.forward * 2.2f, 3.0f, 26f);
                    break;

                case HeroClass.LongToc:
                    StartCoroutine(DragonFireballRoutine());
                    break;
            }
        }

        private void TriggerSkill()
        {
            if (_isBusyInSkill) return;

            if (currentClass == HeroClass.TuLa)
            {
                // Thiên Thạch Giáng Thế: kiểm tra đủ năng lượng rồi tụ 2s (di chuyển/nhảy sẽ hủy chiêu không mất năng lượng)
                if (_stats != null && _stats.currentEnergy < 25f) return;
                StartCoroutine(AsuraMeteorDropRoutine());
                return;
            }

            if (_stats != null && !_stats.TrySpendEnergy(25f)) return;

            switch (currentClass)
            {
                case HeroClass.KiemThanh: StartCoroutine(VanKiemQuyTongRoutine()); break;
                case HeroClass.LongToc: StartCoroutine(DragonDiveRoutine()); break;
            }
        }

        private void TriggerUltimate()
        {
            if (_isBusyInSkill) return;
            if (_stats != null && !_stats.TrySpendEnergy(50f)) return;

            switch (currentClass)
            {
                case HeroClass.TuLa:
                    if (_susanoo != null) _susanoo.Activate(15f);
                    break;
                case HeroClass.KiemThanh:
                    StartCoroutine(BladeCrossSlashRoutine());
                    break;
                case HeroClass.LongToc:
                    SpawnThreeGuardianDragons(15f);
                    break;
            }
        }

        private IEnumerator PunchRoutine(int step)
        {
            Transform arm = (step % 2 == 1) ? _leftArmPivot : _rightArmPivot;
            float t = 0f;
            while (t < 0.18f)
            {
                t += Time.deltaTime;
                if (arm != null) arm.localRotation = Quaternion.Euler(-Mathf.Sin((t / 0.18f) * Mathf.PI) * 105f, 0f, 0f);
                yield return null;
            }
        }

        private IEnumerator SwordSlashRoutine(int step)
        {
            // Hướng kiếm, vai, thân trên và cổ/đầu xoay mượt khớp 100% với góc VFX vệt chém:
            // Step 1: Chém chéo từ trên-phải -> dưới-trái (/)
            // Step 2: Chém chéo ngược từ trên-trái -> dưới-phải (\)
            // Step 3: Chém ngang xoay thân rộng màu tím (—)
            Quaternion armStart, armEnd, bodyStart, bodyEnd, headStart, headEnd;
            float vfxAngleZ;
            Color slashCol;

            if (step == 1)
            {
                armStart = Quaternion.Euler(-125f, 38f, 28f);
                armEnd = Quaternion.Euler(35f, -52f, -34f);
                bodyStart = Quaternion.Euler(-6f, 24f, 5f);
                bodyEnd = Quaternion.Euler(10f, -28f, -6f);
                headStart = Quaternion.Euler(0f, 12f, 0f);
                headEnd = Quaternion.Euler(4f, -14f, 0f);
                vfxAngleZ = -38f;
                slashCol = new Color(0.28f, 0.72f, 1.0f);
            }
            else if (step == 2)
            {
                armStart = Quaternion.Euler(-115f, -55f, -35f);
                armEnd = Quaternion.Euler(35f, 48f, 32f);
                bodyStart = Quaternion.Euler(-6f, -26f, -5f);
                bodyEnd = Quaternion.Euler(10f, 26f, 6f);
                headStart = Quaternion.Euler(0f, -14f, 0f);
                headEnd = Quaternion.Euler(4f, 14f, 0f);
                vfxAngleZ = 38f;
                slashCol = new Color(0.45f, 0.55f, 1.0f);
            }
            else
            {
                armStart = Quaternion.Euler(-78f, 75f, 65f);
                armEnd = Quaternion.Euler(-78f, -75f, -65f);
                bodyStart = Quaternion.Euler(0f, 34f, 0f);
                bodyEnd = Quaternion.Euler(8f, -38f, 0f);
                headStart = Quaternion.Euler(0f, 16f, 0f);
                headEnd = Quaternion.Euler(0f, -18f, 0f);
                vfxAngleZ = 0f;
                slashCol = new Color(0.76f, 0.25f, 1.0f);
            }

            float dur = 0.22f;
            float t = 0f;
            bool spawnedVfx = false;
            while (t < dur)
            {
                t += Time.deltaTime;
                float ratio = Mathf.Clamp01(t / dur);
                float ease = 1f - Mathf.Pow(1f - ratio, 3f);

                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(armStart, armEnd, ease);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(bodyStart, bodyEnd, ease);
                if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(headStart, headEnd, ease);

                if (!spawnedVfx && ratio >= 0.28f)
                {
                    spawnedVfx = true;
                    SpawnSlashArcVFX(
                        transform.position + transform.forward * 1.75f + Vector3.up * 1.25f,
                        transform.rotation * Quaternion.Euler(0f, 0f, vfxAngleZ),
                        slashCol,
                        step == 3 ? 3.2f : 2.4f);
                }
                yield return null;
            }

            // Thu người, cổ, vai & kiếm về tư thế thủ mượt mà
            float ret = 0f;
            while (ret < 0.16f)
            {
                ret += Time.deltaTime;
                float rt = ret / 0.16f;
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(armEnd, Quaternion.identity, rt);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(bodyEnd, Quaternion.identity, rt);
                if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(headEnd, Quaternion.identity, rt);
                yield return null;
            }
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            if (_headPivot != null) _headPivot.localRotation = Quaternion.identity;
        }

        private IEnumerator DragonFireballRoutine()
        {
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            GameObject fb = CreateEmissivePrimitive(PrimitiveType.Sphere, "DragonFireball",
                transform.position + transform.forward * 1.2f + Vector3.up * 1.3f, Vector3.one * 0.65f,
                new Color(1f, 0.45f, 0.1f), new Color(3.5f, 1.4f, 0.2f));
            Vector3 dir = transform.forward;
            float t = 0f;
            while (t < 1.0f && fb != null)
            {
                t += Time.deltaTime;
                fb.transform.position += dir * 22f * Time.deltaTime;
                yield return null;
            }
            if (fb != null) Destroy(fb);
        }

        private IEnumerator AsuraMeteorDropRoutine()
        {
            // Chiêu K Hệ Tu La: GIỮ [K] tụ lực Thiên Thạch + hiện vùng ĐỎ chọn hướng ném -> giữ càng lâu dame & phạm vi càng to!
            _isBusyInSkill = true;
            _isChannelingMeteor = true;
            _meteorChargeTime = 0f;

            float maxCharge = 3.0f;
            Vector3 aimPos = transform.position + transform.forward * 10f;
            if (Physics.Raycast(aimPos + Vector3.up * 20f, Vector3.down, out RaycastHit initHit, 50f))
                aimPos = initHit.point;

            GameObject chargeOrb = CreateEmissivePrimitive(PrimitiveType.Sphere, "MeteorChargeOrb",
                transform.position + Vector3.up * 2.8f, Vector3.one * 0.4f,
                new Color(1f, 0.35f, 0.08f), new Color(3.6f, 1.1f, 0.2f));

            GameObject redZone = BuildRedTargetZone(aimPos, 4.5f);

            // Chờ 1 frame đầu để bắt đúng trạng thái đang giữ phím K
            yield return null;

            while (true)
            {
                var kb = Keyboard.current;
                bool holdingK = (kb != null && kb.kKey.isPressed) || _isSkillBtnHeld;
                if (!holdingK && _meteorChargeTime >= 0.15f) break;
                if (_meteorChargeTime >= 3.5f) break;

                _meteorChargeTime += Time.deltaTime;
                float chargeRatio = Mathf.Clamp01(_meteorChargeTime / maxCharge);
                float currentRadius = Mathf.Lerp(4.5f, 11.5f, chargeRatio);
                _meteorCurrentDamage = Mathf.Lerp(55f, 220f, chargeRatio);

                // Player giơ 2 tay tụ lực thiên thạch
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(_leftArmPivot.localRotation, Quaternion.Euler(-165f, 0f, -15f), 12f * Time.deltaTime);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(_rightArmPivot.localRotation, Quaternion.Euler(-165f, 0f, 15f), 12f * Time.deltaTime);

                // Dùng Joystick hoặc WASD / Mũi tên để di chuyển VÙNG ĐỎ chọn vị trí ném
                float h = _joystickInput.x;
                float v = _joystickInput.y;
                if (kb != null)
                {
                    if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                    if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                    if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                    if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
                }

                Vector3 camFwd = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
                Vector3 camRight = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;
                Vector3 aimMove = camFwd * v + camRight * h;
                if (aimMove.sqrMagnitude > 0.001f)
                {
                    aimMove.Normalize();
                    aimPos += aimMove * 22f * Time.deltaTime;
                }
                else
                {
                    // Tự động hướng nhẹ theo góc camera nếu người chơi chỉ xoay camera
                    Vector3 flatOffset = aimPos - transform.position;
                    flatOffset.y = 0f;
                    float dist = Mathf.Clamp(flatOffset.magnitude, 6f, 26f);
                    aimPos = Vector3.Lerp(aimPos, transform.position + camFwd * dist, 3.5f * Time.deltaTime);
                }

                // Giới hạn khoảng cách ném tối đa 28 block và bám sát mặt đất
                Vector3 toAim = aimPos - transform.position;
                toAim.y = 0f;
                if (toAim.magnitude > 28f)
                    aimPos = transform.position + toAim.normalized * 28f;

                if (Physics.Raycast(aimPos + Vector3.up * 20f, Vector3.down, out RaycastHit aimHit, 50f))
                    aimPos = aimHit.point;

                // Quay nhân vật hướng về vùng đỏ
                if (toAim.sqrMagnitude > 0.05f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toAim.normalized), 12f * Time.deltaTime);

                if (redZone != null)
                {
                    redZone.transform.position = aimPos + Vector3.up * 0.14f;
                    redZone.transform.localScale = new Vector3(currentRadius, 1f, currentRadius);
                    redZone.transform.Rotate(0f, 55f * Time.deltaTime, 0f);
                }

                if (chargeOrb != null)
                {
                    float orbS = Mathf.Lerp(0.4f, 1.9f, chargeRatio);
                    chargeOrb.transform.localScale = Vector3.one * orbS;
                    chargeOrb.transform.position = transform.position + Vector3.up * (2.6f + orbS * 0.5f);
                }

                yield return null;
            }

            // Thả phím K -> Ném Thiên Thạch khổng lồ vào đúng tâm Vùng Đỏ!
            if (_stats != null) _stats.TrySpendEnergy(25f);
            if (chargeOrb != null) Destroy(chargeOrb);
            _isChannelingMeteor = false;

            float finalRatio = Mathf.Clamp01(_meteorChargeTime / maxCharge);
            float finalRadius = Mathf.Lerp(4.5f, 11.5f, finalRatio);
            float finalDamage = Mathf.Lerp(55f, 220f, finalRatio);
            float meteorSize = Mathf.Lerp(3.2f, 7.6f, finalRatio);

            Vector3 spawnSky = aimPos + Vector3.up * 28f - transform.forward * 6f;
            GameObject meteor = BuildVolcanicMeteor(spawnSky, meteorSize);

            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-45f, 0f, 0f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-45f, 0f, 0f);

            float dropDur = 0.58f;
            float t = 0f;
            while (t < dropDur)
            {
                t += Time.deltaTime;
                float ease = (t / dropDur) * (t / dropDur);
                if (meteor != null)
                {
                    meteor.transform.position = Vector3.Lerp(spawnSky, aimPos + Vector3.up * (meteorSize * 0.35f), ease);
                    meteor.transform.Rotate(210f * Time.deltaTime, 150f * Time.deltaTime, 90f * Time.deltaTime);
                }
                yield return null;
            }

            if (meteor != null) Destroy(meteor);
            if (redZone != null) Destroy(redZone);

            // Vụ nổ Thiên Thạch + Rung màn hình + Gây sát thương tỉ lệ theo thời gian tụ lực!
            TriggerCameraShake(0.45f, Mathf.Lerp(0.45f, 1.15f, finalRatio));
            SpawnExplosionVFX(aimPos + Vector3.up * 0.6f, new Color(1f, 0.32f, 0.05f), finalRadius * 1.25f);
            DamageEnemiesInRadius(aimPos, finalRadius, finalDamage);

            _statusBannerText = $"THIÊN THẠCH NỔ! ({Mathf.RoundToInt(finalDamage)} DAME)";
            _statusBannerTimer = 1.6f;

            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            _isBusyInSkill = false;
        }

        private IEnumerator BladeCrossSlashRoutine()
        {
            // Chiêu L: Thập Tự Trảm — chém 2 nhát chéo mượt (/, \) tạo dấu X rồi phóng luồng kiếm khí hình dấu X bay đi!
            _isBusyInSkill = true;

            // Nhát 1: Chém chéo phải -> trái (/)
            yield return StartCoroutine(SwordSlashRoutine(1));
            // Nhát 2: Chém chéo trái -> phải (\)
            yield return StartCoroutine(SwordSlashRoutine(2));

            // Phóng luồng kiếm khí dấu X bay về phía trước
            Vector3 origin = transform.position + transform.forward * 1.8f + Vector3.up * 1.35f;
            var crossRoot = new GameObject("BladeCrossWave");
            crossRoot.transform.position = origin;
            crossRoot.transform.rotation = transform.rotation;

            GameObject s1 = CreateEmissivePrimitive(PrimitiveType.Cube, "Cross1", origin, new Vector3(4.2f, 0.24f, 0.9f), new Color(0.72f, 0.22f, 1f), new Color(2.2f, 0.5f, 3.4f));
            GameObject s2 = CreateEmissivePrimitive(PrimitiveType.Cube, "Cross2", origin, new Vector3(0.24f, 4.2f, 0.9f), new Color(0.35f, 0.78f, 1f), new Color(0.7f, 1.8f, 3.2f));
            s1.transform.SetParent(crossRoot.transform, true);
            s2.transform.SetParent(crossRoot.transform, true);
            s1.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            s2.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            AddAuraLight(crossRoot.transform, new Color(0.68f, 0.35f, 1.0f), 14f, 18f);
            AddTrailEmbers(crossRoot.transform, new Color(0.75f, 0.35f, 1.0f), new Color(0.35f, 0.85f, 1.0f), 1.4f);

            _isBusyInSkill = false; // Cho phép người chơi di chuyển ngay sau khi chém xong dấu X

            Vector3 dir = transform.forward;
            float t = 0f;
            float dmgTick = 0f;
            while (t < 0.75f && crossRoot != null)
            {
                t += Time.deltaTime;
                dmgTick += Time.deltaTime;
                crossRoot.transform.position += dir * 26f * Time.deltaTime;
                if (dmgTick >= 0.12f)
                {
                    dmgTick = 0f;
                    DamageEnemiesInRadius(crossRoot.transform.position, 3.8f, 38f);
                }
                yield return null;
            }
            if (crossRoot != null) Destroy(crossRoot);
        }

        private IEnumerator DragonDiveRoutine()
        {
            // Skill K Hệ Long Tộc: LONG THẦN XUNG KÍCH — Triệu hồi RỒNG PHƯƠNG ĐÔNG uốn lượn bay lên trời!
            // 1. Cưỡi Rồng Phương Đông vút lên trời
            // 2. Dùng WASD điều khiển hướng bay tự do (thân Rồng 10 đốt uốn lượn mềm mại như rồng thần Á Đông)
            // 3. Thả nút di chuyển HOẶC nhấn [K] lần nữa -> Lao thẳng xuống đất nổ tung rung màn hình & gây sát thương!
            _isBusyInSkill = true;
            _isRidingDragon = true;

            Vector3 start = transform.position;
            Vector3 flyDir = transform.forward;
            Vector3 skyStart = start + Vector3.up * 12.5f + flyDir * 3.0f;

            GameObject mountDragon = BuildEasternDragon("MountEasternDragon", start, transform.rotation, 1.25f, true, out Transform[] dragonSegments);
            GameObject dropZone = BuildRedTargetZone(start, 7.5f);

            // Giai đoạn 1: Cưỡi Rồng Phương Đông uốn lượn bay vút lên trời (0.55s)
            float climbDur = 0.55f;
            float t = 0f;
            while (t < climbDur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / climbDur);
                float ease = 1f - Mathf.Pow(1f - r, 2f);
                Vector3 dPos = Vector3.Lerp(start, skyStart, ease);

                if (mountDragon != null)
                {
                    mountDragon.transform.position = dPos;
                    mountDragon.transform.rotation = Quaternion.LookRotation(flyDir) * Quaternion.Euler(-34f * (1f - r * 0.6f), 0f, 0f);
                    AnimateEasternDragon(dragonSegments, 9.5f, 0.42f);
                }

                transform.position = dPos + Vector3.up * 0.85f;
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-35f, 0f, -25f);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-35f, 0f, 25f);

                if (dropZone != null && Physics.Raycast(dPos, Vector3.down, out RaycastHit gHit, 45f))
                    dropZone.transform.position = gHit.point + Vector3.up * 0.14f;

                yield return null;
            }

            // Giai đoạn 2: Điều khiển hướng bay tự do trên trời (WASD) — thả nút di chuyển hoặc bấm [K] lại để LAO XUỐNG!
            Vector3 dragonPos = skyStart;
            float flyTime = 0f;
            float maxFlyTime = 6.0f;
            float idleNoMoveTimer = 0f;
            bool hasSteered = false;

            while (flyTime < maxFlyTime)
            {
                flyTime += Time.deltaTime;
                var kb = Keyboard.current;

                if ((kb != null && kb.kKey.wasPressedThisFrame) || _skillBtnPressedThisFrame)
                    break;

                float h = _joystickInput.x;
                float v = _joystickInput.y;
                if (kb != null)
                {
                    if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                    if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                    if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                    if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
                }

                Vector3 camFwd = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
                Vector3 camRight = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;
                Vector3 moveInput = camFwd * v + camRight * h;

                if (moveInput.sqrMagnitude > 0.001f)
                {
                    hasSteered = true;
                    idleNoMoveTimer = 0f;
                    moveInput.Normalize();
                    flyDir = Vector3.Slerp(flyDir, moveInput, 10f * Time.deltaTime).normalized;
                    dragonPos += flyDir * 19f * Time.deltaTime;
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flyDir), 10f * Time.deltaTime);
                }
                else
                {
                    idleNoMoveTimer += Time.deltaTime;
                    if ((hasSteered && idleNoMoveTimer >= 0.25f) || (!hasSteered && idleNoMoveTimer >= 1.1f))
                        break;
                }

                if (mountDragon != null)
                {
                    mountDragon.transform.position = dragonPos + Vector3.up * (Mathf.Sin(Time.time * 4f) * 0.25f);
                    mountDragon.transform.rotation = Quaternion.LookRotation(flyDir);
                    AnimateEasternDragon(dragonSegments, 8.5f, 0.45f);
                }

                transform.position = dragonPos + Vector3.up * 0.85f;

                if (dropZone != null && Physics.Raycast(dragonPos + flyDir * 3f + Vector3.up * 5f, Vector3.down, out RaycastHit aimG, 55f))
                {
                    dropZone.transform.position = aimG.point + Vector3.up * 0.14f;
                    dropZone.transform.Rotate(0f, 70f * Time.deltaTime, 0f);
                }

                yield return null;
            }

            _isRidingDragon = false;

            // Giai đoạn 3: Rồng Phương Đông chúc đầu lao thẳng xuống mặt đất!
            Vector3 diveStart = dragonPos;
            Vector3 land = diveStart + flyDir * 4.0f;
            if (Physics.Raycast(land + Vector3.up * 10f, Vector3.down, out RaycastHit landHit, 60f))
                land = landHit.point;
            else
                land.y = 0f;

            float diveDur = 0.36f;
            t = 0f;
            while (t < diveDur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / diveDur);
                float ease = r * r;
                Vector3 curPos = Vector3.Lerp(diveStart, land + Vector3.up * 0.5f, ease);

                if (mountDragon != null)
                {
                    mountDragon.transform.position = curPos;
                    Vector3 diveVec = (land - diveStart).normalized;
                    if (diveVec.sqrMagnitude > 0.001f)
                        mountDragon.transform.rotation = Quaternion.LookRotation(diveVec);
                    AnimateEasternDragon(dragonSegments, 14f, 0.25f);
                }

                transform.position = curPos + Vector3.up * 0.85f;
                yield return null;
            }

            if (mountDragon != null) Destroy(mountDragon);
            if (dropZone != null) Destroy(dropZone);

            transform.position = land;
            SnapToGround();
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;

            // Vụ nổ cực lớn + Rung màn hình mạnh + Gây sát thương diện rộng + 6 ảo ảnh Rồng Phương Đông!
            TriggerCameraShake(0.50f, 0.95f);
            SpawnExplosionVFX(land + Vector3.up * 0.7f, new Color(1f, 0.45f, 0.08f), 11.0f);
            DamageEnemiesInRadius(land, 10.5f, 120f);

            _statusBannerText = "LONG THẦN XUNG KÍCH! (120 DAME)";
            _statusBannerTimer = 1.6f;

            for (int i = 0; i < 6; i++)
            {
                float ang = i * 60f * Mathf.Deg2Rad;
                Vector3 offset = new Vector3(Mathf.Cos(ang) * 4.8f, 0f, Mathf.Sin(ang) * 4.8f);
                StartCoroutine(DropPhantomDragonRoutine(land + offset));
            }

            _isBusyInSkill = false;
        }

        private IEnumerator DropPhantomDragonRoutine(Vector3 impactPos)
        {
            Vector3 startPos = impactPos + Vector3.up * 15f + new Vector3(Random.Range(-1.5f, 1.5f), 0f, Random.Range(-1.5f, 1.5f));
            GameObject phantom = BuildEasternDragon("PhantomEasternDragon", startPos, Quaternion.LookRotation((impactPos - startPos).normalized), 0.62f, false, out Transform[] segs);
            float dur = 0.38f;
            float t = 0f;
            while (t < dur && phantom != null)
            {
                t += Time.deltaTime;
                phantom.transform.position = Vector3.Lerp(startPos, impactPos + Vector3.up * 0.4f, t / dur);
                AnimateEasternDragon(segs, 14f, 0.3f);
                yield return null;
            }
            if (phantom != null) Destroy(phantom);
            SpawnFlashVFX(impactPos + Vector3.up * 0.4f, new Color(1f, 0.55f, 0.1f), 3.0f);
        }

        /// <summary>
        /// Dựng Rồng Phương Đông (Long Thần Á Đông) uy nghi:
        /// - Đầu rồng dài, mũi/mõm rõ, mắt vàng rực, sừng hươu vàng 2 nhánh, 2 râu rồng uốn lượn, bờm lửa quanh cổ
        /// - Thân dài 10 đốt uốn lượn mềm mại, vây lưng vàng dọc sống lưng, 4 chân vuốt, đuôi lửa & hạt lửa/mây bay theo!
        /// </summary>
        private GameObject BuildEasternDragon(string name, Vector3 pos, Quaternion rot, float scale, bool withRichVfx, out Transform[] bodySegments)
        {
            var root = new GameObject(name);
            root.transform.position = pos;
            root.transform.rotation = rot;
            root.transform.localScale = Vector3.one * scale;

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material scaleCrimson = MakeMat(urpLit, new Color(0.86f, 0.16f, 0.10f), new Color(0.95f, 0.18f, 0.05f), 0.55f, 0.62f);
            Material bellyGold = MakeMat(urpLit, new Color(1.0f, 0.80f, 0.22f), new Color(1.4f, 0.9f, 0.18f), 0.72f, 0.70f);
            Material maneFlame = MakeMat(urpLit, new Color(1.0f, 0.42f, 0.08f), new Color(2.6f, 0.9f, 0.12f), 0.1f, 0.4f);
            Material eyeBright = MakeMat(urpLit, new Color(1.0f, 0.96f, 0.35f), new Color(3.6f, 2.8f, 0.35f), 0f, 0.6f);

            // ĐẦU RỒNG PHƯƠNG ĐÔNG (đặt ở phía trước z = +2.4)
            var headRoot = new GameObject("EasternDragonHead").transform;
            headRoot.SetParent(root.transform, false);
            headRoot.localPosition = new Vector3(0f, 0.35f, 2.2f);

            MakePart("Skull", headRoot, new Vector3(0f, 0.1f, 0f), new Vector3(0.92f, 0.78f, 1.10f), scaleCrimson);
            MakePart("UpperSnout", headRoot, new Vector3(0f, 0.04f, 0.88f), new Vector3(0.68f, 0.42f, 0.88f), scaleCrimson);
            MakePart("LowerJaw", headRoot, new Vector3(0f, -0.26f, 0.75f), new Vector3(0.56f, 0.20f, 0.78f), bellyGold);
            // Mắt vàng rực + Lông mày rồng uy nghi
            MakePart("Eye_L", headRoot, new Vector3(-0.42f, 0.24f, 0.45f), new Vector3(0.16f, 0.16f, 0.18f), eyeBright);
            MakePart("Eye_R", headRoot, new Vector3(0.42f, 0.24f, 0.45f), new Vector3(0.16f, 0.16f, 0.18f), eyeBright);
            MakePart("Brow_L", headRoot, new Vector3(-0.40f, 0.42f, 0.35f), new Vector3(0.24f, 0.10f, 0.45f), bellyGold);
            MakePart("Brow_R", headRoot, new Vector3(0.40f, 0.42f, 0.35f), new Vector3(0.24f, 0.10f, 0.45f), bellyGold);
            // Sừng hươu Rồng Phương Đông (2 nhánh mỗi bên hướng ra sau-lên)
            var hL1 = MakePart("AntlerL1", headRoot, new Vector3(-0.32f, 0.72f, -0.28f), new Vector3(0.14f, 0.78f, 0.14f), bellyGold);
            hL1.transform.localRotation = Quaternion.Euler(-38f, 0f, 18f);
            var hL2 = MakePart("AntlerL2", headRoot, new Vector3(-0.54f, 0.96f, -0.58f), new Vector3(0.10f, 0.50f, 0.10f), bellyGold);
            hL2.transform.localRotation = Quaternion.Euler(-20f, 0f, 40f);
            var hR1 = MakePart("AntlerR1", headRoot, new Vector3(0.32f, 0.72f, -0.28f), new Vector3(0.14f, 0.78f, 0.14f), bellyGold);
            hR1.transform.localRotation = Quaternion.Euler(-38f, 0f, -18f);
            var hR2 = MakePart("AntlerR2", headRoot, new Vector3(0.54f, 0.96f, -0.58f), new Vector3(0.10f, 0.50f, 0.10f), bellyGold);
            hR2.transform.localRotation = Quaternion.Euler(-20f, 0f, -40f);
            // 2 Râu Rồng vàng dài uốn lượn từ 2 bên mép
            var wL = MakePart("Whisker_L", headRoot, new Vector3(-0.62f, -0.08f, 0.95f), new Vector3(0.85f, 0.08f, 0.08f), bellyGold);
            wL.transform.localRotation = Quaternion.Euler(0f, 35f, -14f);
            var wR = MakePart("Whisker_R", headRoot, new Vector3(0.62f, -0.08f, 0.95f), new Vector3(0.85f, 0.08f, 0.08f), bellyGold);
            wR.transform.localRotation = Quaternion.Euler(0f, -35f, 14f);
            // Bờm lửa quanh cổ rồng
            for (int m = 0; m < 6; m++)
            {
                float a = m * 60f * Mathf.Deg2Rad;
                var mane = MakePart($"Mane_{m}", headRoot, new Vector3(Mathf.Cos(a) * 0.56f, Mathf.Sin(a) * 0.52f, -0.58f), new Vector3(0.26f, 0.26f, 0.65f), maneFlame);
                mane.transform.localRotation = Quaternion.Euler(Mathf.Sin(a) * 20f, -Mathf.Cos(a) * 20f, 0f);
            }

            // THÂN RỒNG PHƯƠNG ĐÔNG DÀI 10 ĐỐT UỐN LƯỢN + VÂY LƯNG VÀNG + 4 CHÂN VUỐT + ĐUÔI LỬA
            int segCount = 10;
            bodySegments = new Transform[segCount];
            for (int i = 0; i < segCount; i++)
            {
                float t = i / (float)(segCount - 1);
                float segSize = Mathf.Lerp(0.88f, 0.28f, t);
                var seg = new GameObject($"DragonSeg_{i}").transform;
                seg.SetParent(root.transform, false);
                seg.localPosition = new Vector3(0f, 0.15f - t * 0.15f, 1.3f - i * 0.85f);

                MakePart("Body", seg, Vector3.zero, new Vector3(segSize, segSize * 0.92f, 0.98f), scaleCrimson);
                MakePart("Belly", seg, new Vector3(0f, -segSize * 0.42f, 0f), new Vector3(segSize * 0.72f, segSize * 0.22f, 0.94f), bellyGold);
                // Vây lưng vàng dọc sống lưng
                MakePart("DorsalFin", seg, new Vector3(0f, segSize * 0.62f, 0f), new Vector3(0.12f, segSize * 0.55f, 0.55f), maneFlame);

                // 4 chân vuốt đặc trưng của Rồng Phương Đông ở đốt 1 và đốt 5
                if (i == 1 || i == 5)
                {
                    MakePart("Leg_L", seg, new Vector3(-segSize * 0.68f, -segSize * 0.45f, 0f), new Vector3(0.24f, 0.65f, 0.24f), scaleCrimson);
                    MakePart("Claw_L", seg, new Vector3(-segSize * 0.68f, -segSize * 0.80f, 0.14f), new Vector3(0.32f, 0.16f, 0.36f), bellyGold);
                    MakePart("Leg_R", seg, new Vector3(segSize * 0.68f, -segSize * 0.45f, 0f), new Vector3(0.24f, 0.65f, 0.24f), scaleCrimson);
                    MakePart("Claw_R", seg, new Vector3(segSize * 0.68f, -segSize * 0.80f, 0.14f), new Vector3(0.32f, 0.16f, 0.36f), bellyGold);
                }

                // Chùm đuôi lửa ở đốt cuối
                if (i == segCount - 1)
                    MakePart("TailPlume", seg, new Vector3(0f, 0.08f, -0.75f), new Vector3(0.55f, 0.55f, 1.25f), maneFlame);

                bodySegments[i] = seg;
            }

            if (withRichVfx)
            {
                AddAuraLight(root.transform, new Color(1.0f, 0.58f, 0.18f), 18f, 24f);
                AddTrailEmbers(root.transform, new Color(1.0f, 0.45f, 0.10f), new Color(1.0f, 0.85f, 0.28f), 2.2f);
            }

            return root;
        }

        private void AnimateEasternDragon(Transform[] segments, float waveSpeed, float waveAmp)
        {
            if (segments == null) return;
            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i] == null) continue;
                float phase = Time.time * waveSpeed - i * 0.68f;
                float amp = waveAmp * (0.35f + (i / (float)segments.Length) * 0.95f);
                float xOff = Mathf.Sin(phase) * amp;
                float yOff = Mathf.Cos(phase * 0.8f) * (amp * 0.55f);
                Vector3 p = segments[i].localPosition;
                segments[i].localPosition = new Vector3(xOff, yOff, p.z);
                segments[i].localRotation = Quaternion.Euler(Mathf.Sin(phase * 0.8f) * 14f, Mathf.Cos(phase) * 22f, 0f);
            }
        }

        private GameObject BuildVolcanicMeteor(Vector3 pos, float size)
        {
            var root = new GameObject("VolcanicMeteor");
            root.transform.position = pos;

            // Lõi dung nham nóng rực bên trong
            var core = CreateEmissivePrimitive(PrimitiveType.Sphere, "MagmaCore", pos, Vector3.one * size,
                new Color(1.0f, 0.30f, 0.05f), new Color(4.2f, 1.2f, 0.15f));
            core.transform.SetParent(root.transform, true);

            // Các tảng đá núi lửa đen vỡ xung quanh lõi để trông chân thật thay vì quả cầu trơn
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material rockMat = MakeMat(urpLit, new Color(0.18f, 0.14f, 0.14f), new Color(0.25f, 0.05f, 0.02f), 0.15f, 0.25f);
            Vector3[] dirs = {
                new Vector3(1,0,0), new Vector3(-1,0,0), new Vector3(0,1,0),
                new Vector3(0,-1,0), new Vector3(0,0,1), new Vector3(0,0,-1),
                new Vector3(0.7f,0.7f,0), new Vector3(-0.7f,-0.7f,0.4f)
            };
            for (int i = 0; i < dirs.Length; i++)
            {
                var chunk = MakePart($"RockCrust_{i}", root.transform, dirs[i].normalized * (size * 0.36f), Vector3.one * (size * 0.46f), rockMat);
                chunk.transform.localRotation = Quaternion.Euler(i * 37f, i * 53f, i * 29f);
            }

            AddAuraLight(root.transform, new Color(1.0f, 0.40f, 0.10f), size * 4.5f, 45f);
            AddTrailEmbers(root.transform, new Color(1.0f, 0.32f, 0.05f), new Color(1.0f, 0.78f, 0.18f), size * 0.55f);
            return root;
        }

        private void AddAuraLight(Transform parent, Color color, float range, float intensity)
        {
            var go = new GameObject("SkillAuraLight");
            go.transform.SetParent(parent, false);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
        }

        private void AddTrailEmbers(Transform parent, Color colA, Color colB, float radius)
        {
            var go = new GameObject("SkillTrailVFX");
            go.transform.SetParent(parent, false);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
            main.maxParticles = 120;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(colA, colB);

            var emission = ps.emission;
            emission.rateOverTime = 55f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            var mat = MakeTransparentMat(pShader, new Color(colA.r, colA.g, colA.b, 0.9f));
            psr.sharedMaterial = mat;
        }

        private IEnumerator VanKiemQuyTongRoutine()
        {
            // Chiêu K: VẠN KIẾM QUY TÔNG — Nhân vật vứt thanh kiếm lên trời đúng vị trí tạo Ấn -> Ấn bung ra & mưa kiếm rơi liên tục 3 giây!
            _isBusyInSkill = true;
            _statusBannerText = "VẠN KIẾM QUY TÔNG!";
            _statusBannerTimer = 2.2f;

            Vector3 groundCenter = transform.position + transform.forward * 7.5f;
            if (Physics.Raycast(groundCenter + Vector3.up * 15f, Vector3.down, out RaycastHit hit, 40f))
                groundCenter = hit.point;

            Vector3 sealPos = groundCenter + Vector3.up * 8.6f;

            // 1. Animation vung tay ném kiếm lên trời
            Vector3 handPos = transform.position + transform.right * 0.5f + Vector3.up * 1.6f;
            if (_handSwordRoot != null) _handSwordRoot.SetActive(false);

            var thrownSword = new GameObject("ThrownSwordToSeal");
            thrownSword.transform.position = handPos;
            var tBlade = CreateEmissivePrimitive(PrimitiveType.Cube, "TBlade", handPos, new Vector3(0.16f, 2.2f, 0.16f), new Color(0.75f, 0.28f, 1.0f), new Color(2.4f, 0.7f, 3.6f));
            var tGuard = CreateEmissivePrimitive(PrimitiveType.Cube, "TGuard", handPos - Vector3.up * 0.85f, new Vector3(0.55f, 0.14f, 0.18f), new Color(1f, 0.82f, 0.25f), new Color(2.0f, 1.5f, 0.3f));
            tBlade.transform.SetParent(thrownSword.transform, true);
            tGuard.transform.SetParent(thrownSword.transform, true);

            float throwDur = 0.38f;
            float tt = 0f;
            while (tt < throwDur)
            {
                tt += Time.deltaTime;
                float r = Mathf.Clamp01(tt / throwDur);
                float ease = 1f - Mathf.Pow(1f - r, 2f);

                // Tay & thân trên vung ngược lên trời theo cú ném kiếm
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(Quaternion.Euler(-40f, 0f, 0f), Quaternion.Euler(-168f, 0f, 15f), ease);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(-14f, -12f, 0f), ease);
                if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(-28f, 0f, 0f), ease);

                if (thrownSword != null)
                {
                    thrownSword.transform.position = Vector3.Lerp(handPos, sealPos, ease) + Vector3.up * (Mathf.Sin(r * Mathf.PI) * 1.2f);
                    thrownSword.transform.Rotate(780f * Time.deltaTime, 320f * Time.deltaTime, 0f);
                }
                yield return null;
            }
            if (thrownSword != null) Destroy(thrownSword);

            // Trả tay/thân/đầu về bình thường và hiện lại kiếm trên tay để người chơi di chuyển tự do trong lúc mưa kiếm rơi
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            if (_headPivot != null) _headPivot.localRotation = Quaternion.identity;
            if (_handSwordRoot != null) _handSwordRoot.SetActive(true);
            _isBusyInSkill = false;

            // 2. Ấn Pháp Trận bung mở ra ngay tại nơi thanh kiếm vừa bay tới!
            GameObject sealRoot = BuildSwordSeal(sealPos);
            sealRoot.transform.localScale = Vector3.one * 0.12f;

            float duration = 3.0f;
            float elapsed = 0f;
            float spawnTimer = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                spawnTimer += Time.deltaTime;

                if (sealRoot != null)
                {
                    // Bung ấn mượt trong 0.25s đầu rồi xoay liên tục
                    if (elapsed < 0.25f)
                        sealRoot.transform.localScale = Vector3.one * Mathf.Lerp(0.12f, 1f, elapsed / 0.25f);
                    else
                        sealRoot.transform.localScale = Vector3.one;

                    sealRoot.transform.Rotate(0f, 85f * Time.deltaTime, 0f);
                }

                // Sinh kiếm năng lượng rơi liên tục xuống từ trong Ấn trong suốt 3 giây
                if (spawnTimer >= 0.085f)
                {
                    spawnTimer = 0f;
                    Vector2 rnd = Random.insideUnitCircle * 5.2f;
                    Vector3 spawnPos = sealPos + new Vector3(rnd.x, -0.4f, rnd.y);
                    Vector3 landPos = groundCenter + new Vector3(rnd.x, 0.2f, rnd.y);
                    StartCoroutine(DropSingleEnergySword(spawnPos, landPos));
                }

                yield return null;
            }

            // Thu nhỏ và biến mất Ấn Pháp Trận mượt mà
            float fade = 0f;
            while (fade < 0.35f && sealRoot != null)
            {
                fade += Time.deltaTime;
                sealRoot.transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.01f, fade / 0.35f);
                sealRoot.transform.Rotate(0f, 160f * Time.deltaTime, 0f);
                yield return null;
            }
            if (sealRoot != null) Destroy(sealRoot);
        }

        private GameObject BuildSwordSeal(Vector3 pos)
        {
            var root = new GameObject("VanKiemSeal");
            root.transform.position = pos;

            Color ringCol = new Color(0.75f, 0.28f, 1.0f);
            Color goldCol = new Color(1.0f, 0.82f, 0.28f);

            // Vòng tròn Ấn lớn ngoài (12 cạnh phát sáng tím)
            int segs = 12;
            float outerR = 5.6f;
            for (int i = 0; i < segs; i++)
            {
                float ang = i * (360f / segs) * Mathf.Deg2Rad;
                Vector3 p = pos + new Vector3(Mathf.Cos(ang) * outerR, 0f, Mathf.Sin(ang) * outerR);
                var seg = CreateEmissivePrimitive(PrimitiveType.Cube, $"OuterSeg_{i}", p, new Vector3(3.1f, 0.14f, 0.32f), ringCol, ringCol * 2.4f);
                seg.transform.SetParent(root.transform, true);
                seg.transform.LookAt(pos);
                seg.transform.Rotate(0f, 90f, 0f);
            }

            // 2 hình vuông lồng nhau tạo ấn bát giác vàng bên trong
            for (int k = 0; k < 2; k++)
            {
                float rotY = k * 45f;
                for (int s = 0; s < 4; s++)
                {
                    float a = (s * 90f + rotY) * Mathf.Deg2Rad;
                    Vector3 p = pos + new Vector3(Mathf.Cos(a) * 3.4f, 0.05f, Mathf.Sin(a) * 3.4f);
                    var bar = CreateEmissivePrimitive(PrimitiveType.Cube, $"InnerBar_{k}_{s}", p, new Vector3(6.8f, 0.12f, 0.22f), goldCol, goldCol * 2.2f);
                    bar.transform.SetParent(root.transform, true);
                    bar.transform.rotation = Quaternion.Euler(0f, s * 90f + rotY, 0f);
                }
            }

            // Lõi ấn phát sáng ở giữa + Ánh sáng PointLight & Hạt năng lượng tím-vàng
            var core = CreateEmissivePrimitive(PrimitiveType.Cube, "SealCore", pos, new Vector3(1.6f, 0.16f, 1.6f), ringCol, ringCol * 2.8f);
            core.transform.SetParent(root.transform, true);
            core.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            AddAuraLight(root.transform, new Color(0.75f, 0.32f, 1.0f), 18f, 22f);
            AddTrailEmbers(root.transform, ringCol, goldCol, 4.5f);

            return root;
        }

        private IEnumerator DropSingleEnergySword(Vector3 startPos, Vector3 endPos)
        {
            Color bladeCol = (Random.value > 0.35f) ? new Color(0.68f, 0.28f, 1.0f) : new Color(0.30f, 0.80f, 1.0f);
            var sword = new GameObject("FallingEnergySword");
            sword.transform.position = startPos;

            var blade = CreateEmissivePrimitive(PrimitiveType.Cube, "Blade", startPos, new Vector3(0.20f, 2.8f, 0.20f), bladeCol, bladeCol * 2.4f);
            var guard = CreateEmissivePrimitive(PrimitiveType.Cube, "Guard", startPos + Vector3.up * 1.15f, new Vector3(0.75f, 0.16f, 0.22f), new Color(1f, 0.82f, 0.25f), new Color(2.0f, 1.5f, 0.3f));
            blade.transform.SetParent(sword.transform, true);
            guard.transform.SetParent(sword.transform, true);

            float dropDur = 0.32f;
            float t = 0f;
            while (t < dropDur && sword != null)
            {
                t += Time.deltaTime;
                float ease = t * t / (dropDur * dropDur);
                sword.transform.position = Vector3.Lerp(startPos, endPos + Vector3.up * 1.1f, ease);
                yield return null;
            }

            // Cắm xuống đất 0.45s rồi biến mất
            DamageEnemiesInRadius(endPos, 2.5f, 18f);
            yield return new WaitForSeconds(0.45f);
            if (sword != null) Destroy(sword);
        }

        private void DamageEnemiesInRadius(Vector3 center, float radius, float damage)
        {
            var enemies = FindObjectsByType<ProceduralEnemy>();
            float r2 = radius * radius;
            foreach (var e in enemies)
            {
                if (e == null) continue;
                Vector3 diff = e.transform.position - center;
                diff.y = 0f;
                if (diff.sqrMagnitude <= r2)
                    e.TakeDamage(damage);
            }
        }

        private void SpawnThreeGuardianDragons(float duration)
        {
            ClearOrbitDragons();
            _dragonUltTimer = duration;
            for (int i = 0; i < 3; i++)
            {
                var d = BuildEasternDragon($"GuardianEasternDragon_{i}",
                    transform.position + Vector3.up * 3f, transform.rotation, 0.54f, false, out Transform[] segs);
                _guardianDragons.Add(new GuardianDragonAgent
                {
                    Root = d,
                    Segments = segs,
                    AttackCooldown = i * 0.35f // Xoay vòng tấn công lệch nhịp cho đẹp mắt
                });
            }
        }

        private void UpdateOrbitDragons()
        {
            if (_guardianDragons.Count == 0) return;
            _dragonUltTimer -= Time.deltaTime;
            if (_dragonUltTimer <= 0f)
            {
                ClearOrbitDragons();
                return;
            }

            // Quét các quái vật còn sống đến gần trong phạm vi 13 block quanh Player
            var allEnemies = FindObjectsByType<ProceduralEnemy>();

            for (int i = 0; i < _guardianDragons.Count; i++)
            {
                var gd = _guardianDragons[i];
                if (gd.Root == null) continue;

                if (gd.AttackCooldown > 0f) gd.AttackCooldown -= Time.deltaTime;

                float ang = Time.time * 2.4f + i * (Mathf.PI * 2f / 3f);
                Vector3 orbitPos = transform.position + new Vector3(
                    Mathf.Cos(ang) * 4.5f,
                    2.8f + Mathf.Sin(Time.time * 4f + i) * 0.55f,
                    Mathf.Sin(ang) * 4.5f);

                // Nếu chưa đang lao cắn & hết hồi chiêu -> tìm quái đến gần để quay ra lao tới cắn!
                if (!gd.IsBiting && gd.AttackCooldown <= 0f)
                {
                    ProceduralEnemy nearest = null;
                    float bestDistSq = 13.5f * 13.5f;
                    foreach (var e in allEnemies)
                    {
                        if (e == null || e.IsDead) continue;
                        float dSq = (e.transform.position - transform.position).sqrMagnitude;
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            nearest = e;
                        }
                    }

                    if (nearest != null)
                    {
                        gd.Target = nearest;
                        gd.IsBiting = true;
                        gd.DidDealDamage = false;
                        gd.BiteTimer = 0f;
                        gd.BiteStartPos = gd.Root.transform.position;
                    }
                }

                if (gd.IsBiting)
                {
                    gd.BiteTimer += Time.deltaTime;
                    Vector3 targetPos = (gd.Target != null && !gd.Target.IsDead)
                        ? gd.Target.transform.position + Vector3.up * 1.3f
                        : orbitPos;

                    if (gd.BiteTimer < 0.28f)
                    {
                        // Giai đoạn 1: Quay đầu lao vút tới cắn mục tiêu!
                        float r = gd.BiteTimer / 0.28f;
                        float ease = r * r;
                        Vector3 nextPos = Vector3.Lerp(gd.BiteStartPos, targetPos, ease);
                        Vector3 lookDir = targetPos - gd.Root.transform.position;
                        if (lookDir.sqrMagnitude > 0.001f)
                            gd.Root.transform.rotation = Quaternion.Slerp(gd.Root.transform.rotation, Quaternion.LookRotation(lookDir.normalized), 22f * Time.deltaTime);
                        gd.Root.transform.position = nextPos;
                        AnimateEasternDragon(gd.Segments, 18f, 0.45f);
                    }
                    else
                    {
                        // Chạm mục tiêu -> Cắn gây sát thương + lóe tia lửa vàng-đỏ!
                        if (!gd.DidDealDamage)
                        {
                            gd.DidDealDamage = true;
                            if (gd.Target != null && !gd.Target.IsDead)
                            {
                                gd.Target.TakeDamage(35f);
                                SpawnFlashVFX(targetPos, new Color(1.0f, 0.45f, 0.12f), 2.2f);
                            }
                        }

                        // Giai đoạn 2: Lượn vòng quay về bay hộ vệ quanh Player
                        float backR = Mathf.Clamp01((gd.BiteTimer - 0.28f) / 0.34f);
                        Vector3 nextPos = Vector3.Lerp(targetPos, orbitPos, backR);
                        Vector3 backDir = orbitPos - gd.Root.transform.position;
                        if (backDir.sqrMagnitude > 0.001f)
                            gd.Root.transform.rotation = Quaternion.Slerp(gd.Root.transform.rotation, Quaternion.LookRotation(backDir.normalized), 16f * Time.deltaTime);
                        gd.Root.transform.position = nextPos;
                        AnimateEasternDragon(gd.Segments, 12f, 0.38f);

                        if (backR >= 1f)
                        {
                            gd.IsBiting = false;
                            gd.Target = null;
                            gd.AttackCooldown = 1.25f;
                        }
                    }
                }
                else
                {
                    // Bay lượn hộ vệ bình thường quanh Player
                    gd.Root.transform.position = Vector3.Lerp(gd.Root.transform.position, orbitPos, 10f * Time.deltaTime);
                    Vector3 tangentTarget = transform.position + new Vector3(Mathf.Cos(ang + 0.25f) * 4.5f, 2.8f, Mathf.Sin(ang + 0.25f) * 4.5f);
                    Vector3 lookDir = tangentTarget - gd.Root.transform.position;
                    if (lookDir.sqrMagnitude > 0.001f)
                        gd.Root.transform.rotation = Quaternion.Slerp(gd.Root.transform.rotation, Quaternion.LookRotation(lookDir.normalized), 12f * Time.deltaTime);
                    AnimateEasternDragon(gd.Segments, 9.0f, 0.35f);
                }
            }
        }

        private void ClearOrbitDragons()
        {
            foreach (var gd in _guardianDragons)
                if (gd != null && gd.Root != null) Destroy(gd.Root);
            _guardianDragons.Clear();
        }

        #endregion

        #region Procedural 3-Class Character Builder

        private void BuildCharacterForClass(HeroClass heroClass)
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i);
                if (c.name == BodyContainerName)
                {
#if UNITY_EDITOR
                    if (UnityEditor.Selection.activeTransform != null && UnityEditor.Selection.activeTransform.IsChildOf(c))
                        UnityEditor.Selection.activeTransform = transform;
#endif
                    if (Application.isPlaying) Destroy(c.gameObject);
                    else DestroyImmediate(c.gameObject);
                }
            }

            _bodyRoot = new GameObject(BodyContainerName).transform;
            _bodyRoot.gameObject.hideFlags = HideFlags.DontSave;
            _bodyRoot.SetParent(transform, false);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material skinMat = MakeMat(urpLit, new Color(0.92f, 0.76f, 0.64f));

            Color armorColor, accentColor, hairColor, glowColor;
            switch (heroClass)
            {
                case HeroClass.KiemThanh:
                    armorColor = new Color(0.92f, 0.94f, 0.98f);
                    accentColor = new Color(0.22f, 0.36f, 0.78f);
                    hairColor = new Color(0.88f, 0.90f, 0.96f);
                    glowColor = new Color(0.70f, 0.25f, 1.0f);
                    break;
                case HeroClass.LongToc:
                    armorColor = new Color(0.82f, 0.22f, 0.12f);
                    accentColor = new Color(0.98f, 0.74f, 0.20f);
                    hairColor = new Color(0.25f, 0.12f, 0.08f);
                    glowColor = new Color(1.0f, 0.55f, 0.10f);
                    break;
                default: // TuLa
                    armorColor = new Color(0.14f, 0.14f, 0.18f);
                    accentColor = new Color(0.75f, 0.10f, 0.12f);
                    hairColor = new Color(0.10f, 0.08f, 0.12f);
                    glowColor = new Color(1.0f, 0.15f, 0.12f);
                    break;
            }

            Material armorMat = MakeMat(urpLit, armorColor, null, 0.55f, 0.58f);
            Material accentMat = MakeMat(urpLit, accentColor, null, 0.72f, 0.68f);
            Material hairMat = MakeMat(urpLit, hairColor, null, 0.05f, 0.28f);
            Material glowMat = MakeMat(urpLit, glowColor, glowColor * 2.8f, 0.2f, 0.7f);

            // Chân trái & phải
            _leftLegPivot = new GameObject("LegPivot_L").transform;
            _leftLegPivot.SetParent(_bodyRoot, false);
            _leftLegPivot.localPosition = new Vector3(-0.18f, 0.80f, 0f);
            MakePart("Leg_L", _leftLegPivot, new Vector3(0f, -0.40f, 0f), new Vector3(0.26f, 0.80f, 0.28f), armorMat);

            _rightLegPivot = new GameObject("LegPivot_R").transform;
            _rightLegPivot.SetParent(_bodyRoot, false);
            _rightLegPivot.localPosition = new Vector3(0.18f, 0.80f, 0f);
            MakePart("Leg_R", _rightLegPivot, new Vector3(0f, -0.40f, 0f), new Vector3(0.26f, 0.80f, 0.28f), armorMat);

            // Pivot thân trên để xoay cả thân, vai, cổ/đầu mượt mà khi chém
            _upperBodyPivot = new GameObject("UpperBodyPivot").transform;
            _upperBodyPivot.SetParent(_bodyRoot, false);
            _upperBodyPivot.localPosition = new Vector3(0f, 0.85f, 0f);

            MakePart("Torso", _upperBodyPivot, new Vector3(0f, 0.33f, 0f), new Vector3(0.66f, 0.76f, 0.36f), armorMat);
            MakePart("Belt", _upperBodyPivot, new Vector3(0f, 0.03f, 0f), new Vector3(0.70f, 0.14f, 0.40f), accentMat);

            // Pivot cổ/đầu riêng gắn vào thân trên
            _headPivot = new GameObject("HeadNeckPivot").transform;
            _headPivot.SetParent(_upperBodyPivot, false);
            _headPivot.localPosition = new Vector3(0f, 0.73f, 0f);

            Material whiteMat = MakeMat(urpLit, new Color(0.98f, 0.98f, 0.99f), null, 0f, 0.35f);
            Material darkPupilMat = MakeMat(urpLit, new Color(0.08f, 0.06f, 0.10f), null, 0f, 0.6f);
            Material noseMat = MakeMat(urpLit, new Color(0.84f, 0.64f, 0.52f), null, 0f, 0.2f);
            Material mouthMat = MakeMat(urpLit, new Color(0.45f, 0.18f, 0.18f), null, 0f, 0.2f);

            Transform head = MakePart("Head", _headPivot, new Vector3(0f, 0.24f, 0f), new Vector3(0.48f, 0.48f, 0.48f), skinMat).transform;
            MakePart("HairTop", head, new Vector3(0f, 0.22f, -0.02f), new Vector3(0.52f, 0.18f, 0.52f), hairMat);
            // Tai trái & Tai phải rõ nét 2 bên đầu
            MakePart("Ear_L", head, new Vector3(-0.26f, 0.01f, -0.01f), new Vector3(0.08f, 0.15f, 0.10f), skinMat);
            MakePart("Ear_R", head, new Vector3(0.26f, 0.01f, -0.01f), new Vector3(0.08f, 0.15f, 0.10f), skinMat);
            // Lông mày
            MakePart("Brow_L", head, new Vector3(-0.12f, 0.11f, 0.245f), new Vector3(0.12f, 0.03f, 0.02f), hairMat);
            MakePart("Brow_R", head, new Vector3(0.12f, 0.11f, 0.245f), new Vector3(0.12f, 0.03f, 0.02f), hairMat);
            // Mắt 3 lớp (nền trắng + mống mắt màu hệ + đồng tử sắc nét)
            MakePart("EyeWhite_L", head, new Vector3(-0.12f, 0.04f, 0.242f), new Vector3(0.12f, 0.085f, 0.02f), whiteMat);
            MakePart("EyeWhite_R", head, new Vector3(0.12f, 0.04f, 0.242f), new Vector3(0.12f, 0.085f, 0.02f), whiteMat);
            MakePart("EyeIris_L", head, new Vector3(-0.12f, 0.04f, 0.250f), new Vector3(0.07f, 0.07f, 0.02f), glowMat);
            MakePart("EyeIris_R", head, new Vector3(0.12f, 0.04f, 0.250f), new Vector3(0.07f, 0.07f, 0.02f), glowMat);
            MakePart("EyePupil_L", head, new Vector3(-0.12f, 0.04f, 0.258f), new Vector3(0.032f, 0.036f, 0.02f), darkPupilMat);
            MakePart("EyePupil_R", head, new Vector3(0.12f, 0.04f, 0.258f), new Vector3(0.032f, 0.036f, 0.02f), darkPupilMat);
            // Mũi & Miệng rõ nét
            MakePart("Nose", head, new Vector3(0f, -0.03f, 0.258f), new Vector3(0.06f, 0.065f, 0.045f), noseMat);
            MakePart("Mouth", head, new Vector3(0f, -0.13f, 0.246f), new Vector3(0.16f, 0.035f, 0.02f), mouthMat);

            // Tay trái & phải (gắn kèm Giáp Vai vào Pivot để vai nhún/xoay mượt theo cánh tay!)
            _leftArmPivot = new GameObject("ArmPivot_L").transform;
            _leftArmPivot.SetParent(_upperBodyPivot, false);
            _leftArmPivot.localPosition = new Vector3(-0.46f, 0.59f, 0f);
            MakePart("Shoulder_L", _leftArmPivot, new Vector3(0f, 0.04f, 0f), new Vector3(0.28f, 0.22f, 0.32f), accentMat);
            MakePart("Arm_L", _leftArmPivot, new Vector3(0f, -0.26f, 0f), new Vector3(0.22f, 0.52f, 0.22f), skinMat);

            _rightArmPivot = new GameObject("ArmPivot_R").transform;
            _rightArmPivot.SetParent(_upperBodyPivot, false);
            _rightArmPivot.localPosition = new Vector3(0.46f, 0.59f, 0f);
            MakePart("Shoulder_R", _rightArmPivot, new Vector3(0f, 0.04f, 0f), new Vector3(0.28f, 0.22f, 0.32f), accentMat);
            MakePart("Arm_R", _rightArmPivot, new Vector3(0f, -0.26f, 0f), new Vector3(0.22f, 0.52f, 0.22f), skinMat);

            // Trang bị & Ngoại hình đặc trưng từng Hệ
            if (heroClass == HeroClass.TuLa)
            {
                MakePart("Fist_L", _leftArmPivot, new Vector3(0f, -0.58f, 0f), new Vector3(0.30f, 0.28f, 0.30f), glowMat);
                MakePart("Fist_R", _rightArmPivot, new Vector3(0f, -0.58f, 0f), new Vector3(0.30f, 0.28f, 0.30f), glowMat);
                MakePart("Scarf", _upperBodyPivot, new Vector3(0f, 0.67f, -0.24f), new Vector3(0.42f, 0.14f, 0.28f), accentMat);
            }
            else if (heroClass == HeroClass.KiemThanh)
            {
                _handSwordRoot = new GameObject("HandSword");
                _handSwordRoot.transform.SetParent(_rightArmPivot, false);
                MakePart("SwordHilt", _handSwordRoot.transform, new Vector3(0f, -0.58f, 0.15f), new Vector3(0.10f, 0.10f, 0.36f), accentMat);
                MakePart("SwordGuard", _handSwordRoot.transform, new Vector3(0f, -0.58f, 0.34f), new Vector3(0.32f, 0.12f, 0.08f), accentMat);
                MakePart("SwordBlade", _handSwordRoot.transform, new Vector3(0f, -0.58f, 1.15f), new Vector3(0.12f, 0.06f, 1.65f), glowMat);
                MakePart("Cape", _upperBodyPivot, new Vector3(0f, 0.20f, -0.24f), new Vector3(0.56f, 0.95f, 0.06f), accentMat);
            }
            else if (heroClass == HeroClass.LongToc)
            {
                MakePart("DragonHorn_L", head, new Vector3(-0.20f, 0.38f, -0.05f), new Vector3(0.10f, 0.38f, 0.10f), accentMat);
                MakePart("DragonHorn_R", head, new Vector3(0.20f, 0.38f, -0.05f), new Vector3(0.10f, 0.38f, 0.10f), accentMat);
                var wL = MakePart("Wing_L", _upperBodyPivot, new Vector3(-0.55f, 0.50f, -0.28f), new Vector3(0.95f, 0.55f, 0.08f), glowMat);
                wL.transform.localRotation = Quaternion.Euler(0, 28, 18);
                var wR = MakePart("Wing_R", _upperBodyPivot, new Vector3(0.55f, 0.50f, -0.28f), new Vector3(0.95f, 0.55f, 0.08f), glowMat);
                wR.transform.localRotation = Quaternion.Euler(0, -28, -18);
                MakePart("FireOrb", _rightArmPivot, new Vector3(0f, -0.62f, 0.12f), new Vector3(0.32f, 0.32f, 0.32f), glowMat);
            }
        }

        private GameObject MakePart(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            var col = go.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        private Material MakeMat(Shader shader, Color baseColor, Color? emission = null, float metallic = 0f, float smoothness = 0.22f)
        {
            var mat = new Material(shader);
            mat.color = baseColor;
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            return mat;
        }

        private GameObject CreateEmissivePrimitive(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Color color, Color emission)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.position = pos;
            go.transform.localScale = scale;
            Destroy(go.GetComponent<Collider>());
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            go.GetComponent<MeshRenderer>().sharedMaterial = MakeMat(s, color, emission);
            return go;
        }

        private void SpawnSwitchFlashVFX()
        {
            Color c = currentClass == HeroClass.TuLa ? new Color(1f, 0.2f, 0.15f)
                    : currentClass == HeroClass.KiemThanh ? new Color(0.7f, 0.3f, 1f)
                    : new Color(1f, 0.65f, 0.15f);
            SpawnFlashVFX(transform.position + Vector3.up * 1.1f, c, 2.8f);
        }

        private GameObject BuildRedTargetZone(Vector3 pos, float initialRadius)
        {
            var root = new GameObject("SkillRedTargetZone");
            root.transform.position = pos + Vector3.up * 0.14f;
            root.transform.localScale = new Vector3(initialRadius, 1f, initialRadius);

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Material fillMat = MakeTransparentMat(unlit, new Color(1.0f, 0.10f, 0.08f, 0.30f));
            Material ringMat = MakeTransparentMat(unlit, new Color(1.0f, 0.18f, 0.10f, 0.88f));

            // Đĩa đỏ bán trong suốt bên trong (Cylinder dẹt)
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "RedFillDisc";
            disc.transform.SetParent(root.transform, false);
            disc.transform.localScale = new Vector3(2f, 0.03f, 2f);
            Destroy(disc.GetComponent<Collider>());
            var dmr = disc.GetComponent<MeshRenderer>();
            dmr.sharedMaterial = fillMat;
            dmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Vòng viền đỏ rực 16 cạnh quanh chu vi
            int segs = 16;
            for (int i = 0; i < segs; i++)
            {
                float ang = i * (360f / segs) * Mathf.Deg2Rad;
                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = $"RedRing_{i}";
                seg.transform.SetParent(root.transform, false);
                seg.transform.localPosition = new Vector3(Mathf.Cos(ang), 0.06f, Mathf.Sin(ang));
                seg.transform.localScale = new Vector3(0.45f, 0.06f, 0.08f);
                seg.transform.localRotation = Quaternion.Euler(0f, -(i * (360f / segs)) + 90f, 0f);
                Destroy(seg.GetComponent<Collider>());
                var smr = seg.GetComponent<MeshRenderer>();
                smr.sharedMaterial = ringMat;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            return root;
        }

        private Material MakeTransparentMat(Shader shader, Color color)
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

        private void SpawnExplosionVFX(Vector3 pos, Color col, float maxRadius)
        {
            StartCoroutine(ExplosionShockwaveRoutine(pos, col, maxRadius));
        }

        private IEnumerator ExplosionShockwaveRoutine(Vector3 pos, Color col, float maxRadius)
        {
            // Quả cầu lửa trung tâm + Vòng sóng xung kích lan rộng + 14 mảnh lửa văng tung tóe
            StartCoroutine(FlashSphereRoutine(pos, col, maxRadius * 0.72f));

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var ringMat = MakeTransparentMat(unlit, new Color(col.r, col.g, col.b, 0.85f));
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "ExplosionShockwave";
            ring.transform.position = pos;
            ring.transform.localScale = new Vector3(1f, 0.14f, 1f);
            Destroy(ring.GetComponent<Collider>());
            ring.GetComponent<MeshRenderer>().sharedMaterial = ringMat;

            var sparks = new List<(Transform tr, Vector3 vel)>();
            for (int i = 0; i < 14; i++)
            {
                var sp = CreateEmissivePrimitive(PrimitiveType.Cube, $"ExpSpark_{i}", pos, Vector3.one * 0.55f, col, col * 3.2f);
                Vector3 dir = new Vector3(Random.Range(-1f, 1f), Random.Range(0.4f, 1.5f), Random.Range(-1f, 1f)).normalized;
                sparks.Add((sp.transform, dir * Random.Range(10f, 18f)));
            }

            float dur = 0.48f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                float curR = Mathf.Lerp(1.5f, maxRadius * 2f, 1f - Mathf.Pow(1f - r, 2f));
                if (ring != null) ring.transform.localScale = new Vector3(curR, 0.16f * (1f - r), curR);

                Color c = new Color(col.r, col.g, col.b, (1f - r) * 0.85f);
                ringMat.SetColor("_BaseColor", c);
                ringMat.color = c;

                for (int i = 0; i < sparks.Count; i++)
                {
                    if (sparks[i].tr == null) continue;
                    sparks[i].tr.position += sparks[i].vel * Time.deltaTime;
                    sparks[i].tr.localScale = Vector3.one * Mathf.Lerp(0.55f, 0.05f, r);
                    sparks[i].tr.Rotate(320f * Time.deltaTime, 240f * Time.deltaTime, 0f);
                }
                yield return null;
            }

            if (ring != null) Destroy(ring);
            if (ringMat != null) Destroy(ringMat);
            foreach (var s in sparks) if (s.tr != null) Destroy(s.tr.gameObject);
        }

        private void SpawnFlashVFX(Vector3 pos, Color col, float maxScale)
        {
            StartCoroutine(FlashSphereRoutine(pos, col, maxScale));
        }

        private IEnumerator FlashSphereRoutine(Vector3 pos, Color col, float maxScale)
        {
            var go = CreateEmissivePrimitive(PrimitiveType.Sphere, "FlashVFX", pos, Vector3.one * 0.3f, col, col * 3f);
            float t = 0f;
            while (t < 0.25f)
            {
                t += Time.deltaTime;
                float s = Mathf.Lerp(0.3f, maxScale, t / 0.25f);
                go.transform.localScale = Vector3.one * s;
                yield return null;
            }
            Destroy(go);
        }

        private void SpawnSlashArcVFX(Vector3 pos, Quaternion rot, Color col, float scale)
        {
            StartCoroutine(SlashArcRoutine(pos, rot, col, scale));
        }

        private IEnumerator SlashArcRoutine(Vector3 pos, Quaternion rot, Color col, float scale)
        {
            var go = CreateEmissivePrimitive(PrimitiveType.Cube, "SlashVFX", pos, new Vector3(scale, 0.14f, 0.65f), col, col * 3.5f);
            go.transform.rotation = rot;
            yield return new WaitForSeconds(0.14f);
            Destroy(go);
        }

        #endregion

        #region Mobile Virtual Joystick 360° & Action Buttons HUD (Multi-Touch + Mouse)

        private void InitMobileHUDTextures()
        {
            if (_circleTex == null) _circleTex = CreateCircleTexture(128, false);
            if (_ringTex == null) _ringTex = CreateCircleTexture(128, true);
        }

        private Texture2D CreateCircleTexture(int size, bool hollowRing)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = size * 0.5f;
            float outerR = half - 2f;
            float innerR = hollowRing ? outerR * 0.84f : 0f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half + 0.5f;
                    float dy = y - half + 0.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = 0f;
                    if (!hollowRing)
                        a = Mathf.Clamp01(outerR - d);
                    else
                        a = Mathf.Clamp01(outerR - d) * Mathf.Clamp01(d - innerR);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }

        private void GetMobileLayout(
            out float uiScale,
            out Vector2 joyCenter, out float joyRadius,
            out Vector2 atkCenter, out float atkR,
            out Vector2 jumpCenter, out float jumpR,
            out Vector2 skillCenter, out float skillR,
            out Vector2 ultCenter, out float ultR,
            out Vector2 sprintCenter, out float sprintR,
            out Rect switchClassRect)
        {
            float sw = Screen.width;
            float sh = Screen.height;
            uiScale = Mathf.Clamp(sh / 720f, 0.72f, 1.45f);

            // Góc dưới trái: Joystick tròn 360° + nút Chạy nhanh phía trên
            joyRadius = 78f * uiScale;
            joyCenter = new Vector2(125f * uiScale, sh - 125f * uiScale);

            sprintR = 27f * uiScale;
            sprintCenter = new Vector2(125f * uiScale, sh - 245f * uiScale);

            // Góc dưới phải theo đúng bố cục GDD Mục 3:
            // - Nút Đấm/Chém lớn nhất ở tầm ngón cái
            // - Nút Nhảy đặt phía trên/sau nút Đấm
            // - Nút Skill & Ultimate vòng cung rộng rãi bên trong
            atkR = 54f * uiScale;
            atkCenter = new Vector2(sw - 102f * uiScale, sh - 104f * uiScale);

            jumpR = 37f * uiScale;
            jumpCenter = new Vector2(sw - 84f * uiScale, sh - 222f * uiScale);

            skillR = 44f * uiScale;
            skillCenter = new Vector2(sw - 228f * uiScale, sh - 102f * uiScale);

            ultR = 42f * uiScale;
            ultCenter = new Vector2(sw - 198f * uiScale, sh - 208f * uiScale);

            // Nút Đổi Hệ gọn gàng phía trên phải (ngay dưới nút Sự kiện)
            switchClassRect = new Rect(sw - 142f * uiScale, 92f * uiScale, 120f * uiScale, 36f * uiScale);
        }

        private void UpdateMobileControlsInput()
        {
            GetMobileLayout(
                out _,
                out Vector2 joyCenter, out float joyR,
                out Vector2 atkCenter, out float atkR,
                out Vector2 jumpCenter, out float jumpR,
                out Vector2 skillCenter, out float skillR,
                out Vector2 ultCenter, out float ultR,
                out Vector2 sprintCenter, out float sprintR,
                out Rect switchRect);

            bool anySkillHeld = false;
            bool touchHandledJoy = false;

            // 1. Xử lý Multi-Touch thật trên điện thoại (tay trái giữ Joystick + tay phải bấm Skill/Đánh/Xoay cam cùng lúc!)
            var touchScreen = Touchscreen.current;
            if (touchScreen != null)
            {
                bool foundJoyTouch = false;
                bool foundCamTouch = false;

                foreach (var touch in touchScreen.touches)
                {
                    if (!touch.press.isPressed) continue;
                    int id = touch.touchId.ReadValue();
                    Vector2 rawPos = touch.position.ReadValue();
                    Vector2 guiPos = new Vector2(rawPos.x, Screen.height - rawPos.y);
                    bool justBegan = touch.press.wasPressedThisFrame;

                    // Kiểm tra chạm vào các nút bên phải / nút Đổi Hệ / nút Chạy nhanh
                    if (Vector2.Distance(guiPos, atkCenter) <= atkR * 1.15f)
                    {
                        _pointerUsedByUI = true;
                        if (justBegan) TriggerBasicAttack();
                        continue;
                    }
                    if (Vector2.Distance(guiPos, jumpCenter) <= jumpR * 1.15f)
                    {
                        _pointerUsedByUI = true;
                        if (justBegan) TriggerJump();
                        continue;
                    }
                    if (Vector2.Distance(guiPos, skillCenter) <= skillR * 1.15f)
                    {
                        _pointerUsedByUI = true;
                        anySkillHeld = true;
                        if (justBegan)
                        {
                            _skillBtnPressedThisFrame = true;
                            TriggerSkill();
                        }
                        continue;
                    }
                    if (Vector2.Distance(guiPos, ultCenter) <= ultR * 1.15f)
                    {
                        _pointerUsedByUI = true;
                        if (justBegan) TriggerUltimate();
                        continue;
                    }
                    if (Vector2.Distance(guiPos, sprintCenter) <= sprintR * 1.25f)
                    {
                        _pointerUsedByUI = true;
                        if (justBegan) _sprintToggle = !_sprintToggle;
                        continue;
                    }
                    if (switchRect.Contains(guiPos))
                    {
                        _pointerUsedByUI = true;
                        if (justBegan) CycleHeroClass();
                        continue;
                    }

                    // Joystick góc dưới trái
                    if ((_joystickTouchId == id) || (_joystickTouchId == -1 && justBegan && Vector2.Distance(guiPos, joyCenter) <= joyR * 1.45f))
                    {
                        _joystickTouchId = id;
                        foundJoyTouch = true;
                        touchHandledJoy = true;
                        _pointerUsedByUI = true;
                        Vector2 diff = guiPos - joyCenter;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, joyR) / joyR;
                        _joystickInput = new Vector2(clamped.x, -clamped.y);
                        continue;
                    }

                    // Vuốt vùng trống nửa phải màn hình -> Xoay camera tự do
                    if ((_cameraTouchId == id) || (_cameraTouchId == -1 && rawPos.x > Screen.width * 0.42f))
                    {
                        _cameraTouchId = id;
                        foundCamTouch = true;
                        Vector2 delta = touch.delta.ReadValue();
                        _camYaw += delta.x * 0.28f;
                        _camPitch = Mathf.Clamp(_camPitch - delta.y * 0.24f, -45f, 82f);
                    }
                }

                if (!foundJoyTouch) _joystickTouchId = -1;
                if (!foundCamTouch) _cameraTouchId = -1;
            }

            // 2. Hỗ trợ chuột trong Unity Game View / Device Simulator để test Joystick & các nút dễ dàng trên PC
            var mouse = Mouse.current;
            if (mouse != null && !touchHandledJoy)
            {
                Vector2 rawMouse = mouse.position.ReadValue();
                Vector2 guiMouse = new Vector2(rawMouse.x, Screen.height - rawMouse.y);
                bool down = mouse.leftButton.wasPressedThisFrame;
                bool held = mouse.leftButton.isPressed;

                if (down)
                {
                    if (Vector2.Distance(guiMouse, joyCenter) <= joyR * 1.35f)
                    {
                        _isDraggingJoystickMouse = true;
                        _pointerUsedByUI = true;
                    }
                    else if (Vector2.Distance(guiMouse, atkCenter) <= atkR * 1.1f)
                    {
                        _pointerUsedByUI = true;
                        TriggerBasicAttack();
                    }
                    else if (Vector2.Distance(guiMouse, jumpCenter) <= jumpR * 1.1f)
                    {
                        _pointerUsedByUI = true;
                        TriggerJump();
                    }
                    else if (Vector2.Distance(guiMouse, skillCenter) <= skillR * 1.1f)
                    {
                        _pointerUsedByUI = true;
                        _skillBtnPressedThisFrame = true;
                        anySkillHeld = true;
                        TriggerSkill();
                    }
                    else if (Vector2.Distance(guiMouse, ultCenter) <= ultR * 1.1f)
                    {
                        _pointerUsedByUI = true;
                        TriggerUltimate();
                    }
                    else if (Vector2.Distance(guiMouse, sprintCenter) <= sprintR * 1.2f)
                    {
                        _pointerUsedByUI = true;
                        _sprintToggle = !_sprintToggle;
                    }
                    else if (switchRect.Contains(guiMouse))
                    {
                        _pointerUsedByUI = true;
                        CycleHeroClass();
                    }
                }

                if (held)
                {
                    if (_isDraggingJoystickMouse)
                    {
                        _pointerUsedByUI = true;
                        Vector2 diff = guiMouse - joyCenter;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, joyR) / joyR;
                        _joystickInput = new Vector2(clamped.x, -clamped.y);
                    }
                    else if (Vector2.Distance(guiMouse, skillCenter) <= skillR * 1.25f)
                    {
                        _pointerUsedByUI = true;
                        anySkillHeld = true;
                    }
                }
                else
                {
                    _isDraggingJoystickMouse = false;
                    _joystickInput = Vector2.zero;
                }
            }
            else if (!touchHandledJoy && !_isDraggingJoystickMouse)
            {
                _joystickInput = Vector2.zero;
            }

            _isSkillBtnHeld = anySkillHeld;
        }

        private void DrawMobileControlsHUD()
        {
            if (!showMobileControls) return;
            InitMobileHUDTextures();

            GetMobileLayout(
                out float uiScale,
                out Vector2 joyCenter, out float joyR,
                out Vector2 atkCenter, out float atkR,
                out Vector2 jumpCenter, out float jumpR,
                out Vector2 skillCenter, out float skillR,
                out Vector2 ultCenter, out float ultR,
                out Vector2 sprintCenter, out float sprintR,
                out Rect switchRect);

            // 1. Vẽ Joystick tròn 360° góc dưới trái
            DrawCircle(joyCenter, joyR, new Color(0.08f, 0.10f, 0.14f, 0.42f));
            DrawRing(joyCenter, joyR, new Color(1f, 0.92f, 0.72f, 0.65f));
            Vector2 knobPos = joyCenter + new Vector2(_joystickInput.x, -_joystickInput.y) * (joyR * 0.62f);
            DrawCircle(knobPos, 32f * uiScale, new Color(1f, 0.95f, 0.85f, 0.85f));
            DrawRing(knobPos, 32f * uiScale, new Color(1f, 0.65f, 0.25f, 0.95f));

            // 2. Nút Chạy nhanh phía trên Joystick
            Color sprintFill = _sprintToggle ? new Color(1f, 0.68f, 0.12f, 0.82f) : new Color(0.12f, 0.14f, 0.20f, 0.58f);
            DrawActionCircleButton(sprintCenter, sprintR, sprintFill, new Color(1f, 0.85f, 0.4f, 0.9f), _sprintToggle ? "NHANH\nON" : "CHẠY\nNHANH", Mathf.RoundToInt(10 * uiScale));

            // 3. Các nút chiến đấu góc dưới phải (tên tự đổi theo Hệ nhân vật!)
            string atkLabel = currentClass == HeroClass.TuLa ? "ĐẤM" : (currentClass == HeroClass.KiemThanh ? "CHÉM" : "CẦU\nLỬA");
            string skillLabel = currentClass == HeroClass.TuLa ? "THIÊN\nTHẠCH" : (currentClass == HeroClass.KiemThanh ? "VẠN\nKIẾM" : "CƯỠI\nRỒNG");
            string ultLabel = currentClass == HeroClass.TuLa ? "SUSANOO" : (currentClass == HeroClass.KiemThanh ? "THẬP\nTỰ X" : "3 RỒNG");

            DrawActionCircleButton(atkCenter, atkR, new Color(0.88f, 0.24f, 0.18f, 0.78f), new Color(1f, 0.72f, 0.45f, 0.95f), atkLabel, Mathf.RoundToInt(16 * uiScale));
            DrawActionCircleButton(jumpCenter, jumpR, new Color(0.18f, 0.62f, 0.78f, 0.74f), new Color(0.70f, 0.95f, 1f, 0.95f), "NHẢY", Mathf.RoundToInt(13 * uiScale));
            DrawActionCircleButton(skillCenter, skillR, new Color(0.95f, 0.52f, 0.12f, 0.78f), new Color(1f, 0.88f, 0.35f, 0.95f), skillLabel, Mathf.RoundToInt(12 * uiScale));
            DrawActionCircleButton(ultCenter, ultR, new Color(0.58f, 0.18f, 0.88f, 0.80f), new Color(1f, 0.55f, 0.95f, 0.95f), ultLabel, Mathf.RoundToInt(12 * uiScale));

            // 4. Nút Đổi Hệ gọn gàng phía trên phải
            GUI.color = new Color(0.15f, 0.12f, 0.25f, 0.82f);
            GUI.Box(switchRect, "");
            GUIStyle swStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(13 * uiScale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            GUI.color = new Color(1f, 0.88f, 0.35f);
            GUI.Label(switchRect, "ĐỔI HỆ (R)", swStyle);
            GUI.color = Color.white;
        }

        private void DrawCircle(Vector2 center, float radius, Color col)
        {
            if (_circleTex == null) return;
            GUI.color = col;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), _circleTex);
            GUI.color = Color.white;
        }

        private void DrawRing(Vector2 center, float radius, Color col)
        {
            if (_ringTex == null) return;
            GUI.color = col;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), _ringTex);
            GUI.color = Color.white;
        }

        private void DrawActionCircleButton(Vector2 center, float radius, Color fillCol, Color rimCol, string label, int fontSize)
        {
            DrawCircle(center, radius, fillCol);
            DrawRing(center, radius, rimCol);
            GUIStyle style = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(10, fontSize),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            GUI.color = Color.white;
            GUI.Label(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), label, style);
        }

        #endregion

        private string GetCurrentZoneLabel(Vector3 pos)
        {
            float dist = Mathf.Sqrt(pos.x * pos.x + pos.z * pos.z);
            if (dist <= 44f) return "KHU TRUNG TÂM — Quảng trường Anh Đào (80×80m)";
            if (pos.x < -55f && pos.z < 55f) return "RỪNG QUÁI — Bãi Bông Hoa Phun Lửa (120×120m)";
            if (pos.z < -40f && pos.x > -50f && pos.x < 30f && pos.z > -125f) return "KHU HỒ & SÔNG (80×100m)";
            if (pos.z < -40f && pos.x >= 20f) return "BÃI QUÁI CẤP THẤP — Đất Đỏ & Skeleton (100×120m)";
            if (pos.z >= 55f && pos.x < 25f) return "KHU NÚI & HANG TUYẾT — Hang Rồng (100×100m)";
            if (pos.z >= 45f && pos.x >= 25f) return "KHU QUÁI MẠNH / BOSS — Quỷ 1 Sừng & Vòm Đá (100×100m)";
            return "ĐẠI LỤC SHADERWING (512×512m)";
        }

        private void OnGUI()
        {
            if (!Application.isPlaying) return;

            string className = currentClass == HeroClass.TuLa ? "HỆ TU LA (ASURA — Đánh tay)"
                             : currentClass == HeroClass.KiemThanh ? "HỆ KIẾM THÁNH (BLADE MASTER — Cầm kiếm)"
                             : "HỆ LONG TỘC (DRAGONKIN — Phép Rồng)";

            GUIStyle boxStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };

            GUI.color = new Color(0f, 0f, 0f, 0.65f);
            GUI.Box(new Rect(Screen.width * 0.5f - 230f, 16f, 460f, 54f), "");
            GUI.color = Color.white;
            GUI.Label(new Rect(Screen.width * 0.5f - 230f, 16f, 460f, 28f), className, boxStyle);

            GUIStyle hintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleCenter
            };
            string skillHint = currentClass == HeroClass.TuLa
                ? "[R] Đổi Hệ | [J/Click] Đánh | [Giữ K] Thiên Thạch (Vùng đỏ) | [L] Susanoo"
                : currentClass == HeroClass.KiemThanh
                ? "[R] Đổi Hệ | [J/Click] Chém 3 hướng | [K] Vạn Kiếm Quy Tông (3s) | [L] Thập Tự Trảm (Dấu X)"
                : "[R] Đổi Hệ | [J/Click] Cầu Lửa | [K] Cưỡi Rồng (WASD bay, Thả/K lao xuống) | [L] 3 Rồng Hộ Vệ";

            GUI.Label(new Rect(Screen.width * 0.5f - 310f, 42f, 620f, 24f), skillHint, hintStyle);

            // Hiển thị tên Khu vực hiện tại & Tọa độ trên đại lục 512 × 512 m
            string zoneName = GetCurrentZoneLabel(transform.position);
            GUIStyle zoneStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            GUI.color = new Color(0f, 0f, 0f, 0.62f);
            GUI.Box(new Rect(Screen.width * 0.5f - 210f, 74f, 420f, 26f), "");
            GUI.color = new Color(1f, 0.92f, 0.58f);
            GUI.Label(new Rect(Screen.width * 0.5f - 210f, 74f, 420f, 26f),
                $"{zoneName}  ({Mathf.RoundToInt(transform.position.x)}m, {Mathf.RoundToInt(transform.position.z)}m) | [Shift] Chạy nhanh", zoneStyle);
            GUI.color = Color.white;

            if (_isChannelingMeteor)
            {
                GUIStyle chStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 19,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                GUI.color = new Color(1f, 0.42f, 0.15f);
                GUI.Label(new Rect(Screen.width * 0.5f - 340f, Screen.height * 0.76f, 680f, 36f),
                    $"GIỮ [K] TỤ THIÊN THẠCH: {_meteorChargeTime:0.0}s | DAME: {Mathf.RoundToInt(_meteorCurrentDamage)} (WASD/Cam chọn vùng đỏ, thả [K] để NÉM!)", chStyle);
                GUI.color = Color.white;
            }
            else if (_isRidingDragon)
            {
                GUIStyle drStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 19,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                GUI.color = new Color(1f, 0.72f, 0.18f);
                GUI.Label(new Rect(Screen.width * 0.5f - 340f, Screen.height * 0.76f, 680f, 36f),
                    "ĐANG CƯỠI RỒNG — [WASD] Điều khiển hướng bay | Thả di chuyển hoặc bấm [K] để LAO XUỐNG!", drStyle);
                GUI.color = Color.white;
            }
            else if (_statusBannerTimer > 0f && !string.IsNullOrEmpty(_statusBannerText))
            {
                GUIStyle stStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 22,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                GUI.color = new Color(1f, 0.35f, 0.25f);
                GUI.Label(new Rect(Screen.width * 0.5f - 250f, Screen.height * 0.76f, 500f, 36f),
                    _statusBannerText, stStyle);
                GUI.color = Color.white;
            }

            if (_switchBannerTimer > 0f)
            {
                GUIStyle bannerStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 24,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                GUI.color = new Color(1f, 0.88f, 0.35f);
                GUI.Label(new Rect(Screen.width * 0.5f - 250f, Screen.height * 0.22f, 500f, 40f),
                    $"ĐÃ ĐỔI SANG: {className}", bannerStyle);
                GUI.color = Color.white;
            }

            // Vẽ Joystick tròn 360° & cụm nút chiến đấu Mobile
            DrawMobileControlsHUD();
        }
    }
}
