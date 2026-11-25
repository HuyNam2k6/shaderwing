using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Shaderwing.Procedural;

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
        public float jumpPowerMultiplier = 1.28f;
        public int maxJumps = 5;
        public float gravity = -24f;
        public float cameraDistance = 13.5f;
        public float cameraHeight = 3.0f;
        public float mobileFieldOfView = 68f;

        private const string BodyContainerName = "__PlayerVisualBody";
        private static readonly string[] JumpBtnLabels = { "NHẢY", "NHẢY\n2/5", "NHẢY\n3/5", "KHÔNG\nBỘ 4/5", "KHÔNG\nBỘ 5/5" };

        private PlayerStats _stats;
        private SusanooController _susanoo;
        private BladeMasterController _bladeMaster;
        private AirStepAndClassVfx _classVfx;
        private Transform _bodyRoot;
        private Transform _upperBodyPivot, _headPivot;
        private Transform _leftArmPivot, _rightArmPivot, _leftLegPivot, _rightLegPivot;
        private GameObject _handSwordRoot;
        private Transform _camTransform;

        private float _verticalVelocity;
        private bool _isGrounded;
        private bool _isBusyInSkill;
        private int _jumpCount;
        private float _skyWalkKickTimer;
        private int _skyWalkKickSide;
        private float _walkTime;
        private int _comboStep;
        private float _lastAttackTime;
        private int _susanooSlashStep;
        private float _lastSusanooSlashTime = -10f;
        private float _lastSusanooFlameTime = -10f;
        private int _susanooFlameTriggeredFrame = -1;
        private float _lastBladeSlashTime = -10f;
        private float _lastJudgementCutTime = -10f;
        private int _bladeComboTriggeredFrame = -1;
        private float _lastAsuraPunchTime = -10f;
        private float _lastAsuraBurstTime = -10f;
        private int _asuraComboTriggeredFrame = -1;
        private float _lastDragonAttackTime = -10f;
        private float _lastDragonBreathTime = -10f;
        private int _dragonComboTriggeredFrame = -1;
        private int _guardianFireIndex;
        private float _camYaw;
        private float _camPitch = 24f;
        private float _switchBannerTimer;
        private string _statusBannerText;
        private float _statusBannerTimer;

        private bool _overrideCameraActive;
        private bool _isChannelingMeteor;
        private bool _isChannelingVanKiem;
        private bool _isRidingDragon;
        private float _meteorChargeTime;
        private float _meteorCurrentDamage;
        private Coroutine _meteorCoroutine;
        private GameObject _meteorChargeOrb;
        private GameObject _meteorRedZone;
        private float _vanKiemChargeTime;
        private Coroutine _vanKiemAimCoroutine;
        private GameObject _vanKiemTargetZone;
        private bool _isAimingDragonBarrage;
        private bool _isDragonBarrageLaunching;
        private float _dragonBarrageCooldown;
        private Vector3 _dragonBarrageAimPos;
        private GameObject _dragonBarrageReticle;
        private float _shakeTimer;
        private float _shakeMagnitude;

        private class GuardianDragonAgent
        {
            public PooledDragon Pooled;
            public GameObject Root;
            public Transform[] Segments;
            public ProceduralEnemy Target;
            public bool IsBiting;
            public bool DidDealDamage;
            public float BiteTimer;
            public float AttackCooldown;
            public Vector3 BiteStartPos;
        }

        private class PooledDragon
        {
            public GameObject Root;
            public Transform[] Segments;
            public Light AuraLight;
            public ParticleSystem TrailPs;
            public bool LightActive;
            public bool TrailActive;
        }

        private class BudgetToken : MonoBehaviour
        {
            public bool CountLight;
            public bool CountTrail;

            private void OnDestroy()
            {
                if (CountLight) _activeAuraLights = Mathf.Max(0, _activeAuraLights - 1);
                if (CountTrail) _activeTrailSystems = Mathf.Max(0, _activeTrailSystems - 1);
            }
        }

        public static readonly List<MultiClassPlayerController> ActivePlayers = new List<MultiClassPlayerController>();
        private static readonly Dictionary<string, Material> _sharedMatCache = new Dictionary<string, Material>();
        private static readonly Stack<PooledDragon> _dragonPool = new Stack<PooledDragon>();
        private static Mesh _dragonHeadMesh;
        private static Material[] _dragonHeadMats;
        private static Mesh[] _dragonSegMeshes;
        private static Material[][] _dragonSegMats;
        private static Material _sharedEmberParticleMat;

        private static int _activeAuraLights;
        private static int _activeTrailSystems;
        private static int _activePhantomDragons;
        private static int _activeExplosions;

        private const int MaxActiveAuraLights = 6;
        private const int MaxActiveTrailSystems = 12;
        private const int MaxActivePhantomDragons = 18;
        private const int MaxActiveExplosions = 8;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticDragonAndVfxPools()
        {
            ActivePlayers.Clear();
            _sharedMatCache.Clear();
            _dragonPool.Clear();
            _dragonHeadMesh = null;
            _dragonHeadMats = null;
            _dragonSegMeshes = null;
            _dragonSegMats = null;
            _sharedEmberParticleMat = null;
            _activeAuraLights = 0;
            _activeTrailSystems = 0;
            _activePhantomDragons = 0;
            _activeExplosions = 0;
        }

        [Header("Mobile Joystick & HUD")]
        public bool showMobileControls = true;

        private Vector2 _joystickInput;
        private bool _isDraggingJoystickMouse;
        private int _joystickTouchId = -1;
        private int _cameraTouchId = -1;
        private int _atkTouchId = -1;
        private int _skillTouchId = -1;
        private int _ultTouchId = -1;
        private bool _isDraggingAtkMouse;
        private bool _isDraggingSkillMouse;
        private bool _isDraggingUltMouse;
        private bool _atkDragMoved;
        private Vector2 _atkAimInput;
        private Vector2 _skillAimInput;
        private Vector2 _ultAimInput;
        private bool _isSkillBtnHeld;
        private bool _skillBtnPressedThisFrame;
        private bool _isAttackBtnHeld;
        private bool _sprintToggle;
        private bool _pointerUsedByUI;
        private Texture2D _circleTex;
        private Texture2D _ringTex;

        private readonly List<GuardianDragonAgent> _guardianDragons = new List<GuardianDragonAgent>();
        private PooledDragon _activeMountDragon;
        private float _dragonUltTimer;

        private void ResetMobileDragInputs()
        {
            _joystickTouchId = -1;
            _cameraTouchId = -1;
            _atkTouchId = -1;
            _skillTouchId = -1;
            _ultTouchId = -1;
            _isDraggingJoystickMouse = false;
            _isDraggingAtkMouse = false;
            _isDraggingSkillMouse = false;
            _isDraggingUltMouse = false;
            _atkDragMoved = false;
            _atkAimInput = Vector2.zero;
            _skillAimInput = Vector2.zero;
            _ultAimInput = Vector2.zero;
            _isAttackBtnHeld = false;
            _isSkillBtnHeld = false;
            if (_classVfx != null)
                _classVfx.UpdateAimIndicator(false, transform.position, transform.forward, Color.white);
        }

        private void OnEnable()
        {
            if (Application.isPlaying && !ActivePlayers.Contains(this))
                ActivePlayers.Add(this);
            BuildCharacterForClass(currentClass);
            if (Application.isPlaying && _bladeMaster != null)
                _bladeMaster.SetEquippedVisible(currentClass == HeroClass.KiemThanh && _bladeMaster.IsDomainActive);
        }

        private void OnDisable()
        {
            ActivePlayers.Remove(this);
            ResetMobileDragInputs();
            if (_bladeMaster != null) _bladeMaster.SetEquippedVisible(false);
            if (_isChannelingVanKiem) CancelVanKiemAiming();
            ClearOrbitDragons();
            if (_activeMountDragon != null)
            {
                ReleaseEasternDragon(_activeMountDragon);
                _activeMountDragon = null;
            }
        }

        private AirStepAndClassVfx EnsureClassVfx()
        {
            if (_classVfx == null)
                _classVfx = GetComponent<AirStepAndClassVfx>() ?? gameObject.AddComponent<AirStepAndClassVfx>();
            return _classVfx;
        }

        private void Start()
        {
            if (!Application.isPlaying) return;
            _stats = GetComponent<PlayerStats>();
            _susanoo = GetComponent<SusanooController>();
            _bladeMaster = GetComponent<BladeMasterController>() ?? gameObject.AddComponent<BladeMasterController>();
            _classVfx = GetComponent<AirStepAndClassVfx>() ?? gameObject.AddComponent<AirStepAndClassVfx>();
            if (Camera.main != null)
            {
                _camTransform = Camera.main.transform;
                Camera.main.fieldOfView = mobileFieldOfView;
            }
            BuildCharacterForClass(currentClass);
            _bladeMaster.SetEquippedVisible(false);
            InitMobileHUDTextures();
            SnapToGround();
        }

        private void Update()
        {
            if (!Application.isPlaying) return;

            if (_switchBannerTimer > 0f)
                _switchBannerTimer -= Time.deltaTime;

            if (currentClass == HeroClass.KiemThanh && _handSwordRoot != null)
            {
                bool showHandSword = _bladeMaster == null || !_bladeMaster.IsDomainActive;
                if (_handSwordRoot.activeSelf != showHandSword)
                    _handSwordRoot.SetActive(showHandSword);
            }
            if (_statusBannerTimer > 0f)
                _statusBannerTimer -= Time.deltaTime;

            if (IsSusanooActive() && _stats != null)
                _stats.GainEnergy(3.5f * Time.deltaTime);

            _skillBtnPressedThisFrame = false;
            _pointerUsedByUI = false;

            UpdateOrbitDragons();
            if (showMobileControls) UpdateMobileControlsInput();
            UpdateLiveSkillAimVisuals();
            HandleInput();
            HandleMovementAndRaycastPhysics();
            HandleCamera();
        }

        private bool TryGetWorldDirFromStick(Vector2 stick, out Vector3 worldDir)
        {
            if (stick.sqrMagnitude < 0.04f)
            {
                worldDir = Vector3.zero;
                return false;
            }
            Vector3 camFwd = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
            Vector3 camRight = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;
            worldDir = camFwd * stick.y + camRight * stick.x;
            worldDir.y = 0f;
            if (worldDir.sqrMagnitude < 0.001f)
                return false;
            worldDir.Normalize();
            return true;
        }

        private Vector3 ResolveSkillAimDirection(Vector2 primaryStick)
        {
            if (TryGetWorldDirFromStick(primaryStick, out Vector3 primaryDir))
                return primaryDir;
            if (TryGetWorldDirFromStick(_joystickInput, out Vector3 moveDir))
                return moveDir;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            return fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
        }

        private Vector3 GetKeyboardMoveOrForwardDir()
        {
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
            if (TryGetWorldDirFromStick(new Vector2(h, v), out Vector3 moveDir))
                return moveDir;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            return fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
        }

        private void FaceDirectionImmediate(Vector3 flatDir)
        {
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(flatDir.normalized);
        }

        private void UpdateLiveSkillAimVisuals()
        {
            Color col = currentClass == HeroClass.TuLa ? new Color(1.0f, 0.24f, 0.12f)
                      : currentClass == HeroClass.KiemThanh ? ((_ultTouchId != -1 || _isDraggingUltMouse || (_bladeMaster != null && _bladeMaster.IsDomainActive))
                            ? new Color(0.78f, 0.92f, 1.0f)
                            : new Color(0.38f, 0.78f, 1.0f))
                      : new Color(1.0f, 0.62f, 0.12f);

            if (_ultTouchId != -1 || _isDraggingUltMouse)
            {
                Vector3 dir = TryGetWorldDirFromStick(_ultAimInput, out Vector3 ultDir) ? ultDir : ResolveSkillAimDirection(Vector2.zero);
                if (dir.sqrMagnitude > 0.001f && !_isBusyInSkill)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 22f * Time.deltaTime);
                EnsureClassVfx().UpdateAimIndicator(true, transform.position, dir, col, 8.5f);
                return;
            }

            if ((_skillTouchId != -1 || _isDraggingSkillMouse) &&
                TryGetWorldDirFromStick(_skillAimInput, out Vector3 skillDir) &&
                !_isChannelingMeteor && !_isChannelingVanKiem && !_isRidingDragon)
            {
                if (!_isBusyInSkill)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(skillDir), 22f * Time.deltaTime);
                EnsureClassVfx().UpdateAimIndicator(true, transform.position, skillDir, col, 7.0f);
                return;
            }

            if ((_atkTouchId != -1 || _isDraggingAtkMouse) && TryGetWorldDirFromStick(_atkAimInput, out Vector3 atkDir))
            {
                if (!_isBusyInSkill)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(atkDir), 22f * Time.deltaTime);
                EnsureClassVfx().UpdateAimIndicator(true, transform.position, atkDir, col, 5.5f);
                return;
            }

            if (_classVfx != null)
                _classVfx.UpdateAimIndicator(false, transform.position, transform.forward, col);
        }

        private void HandleInput()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (kb != null)
            {
                if (kb.rKey.wasPressedThisFrame)
                    CycleHeroClass();

                if (kb.bKey.wasPressedThisFrame)
                    TeleportToDragonBossArena();

                if (kb.spaceKey.wasPressedThisFrame)
                    TriggerJump();

                if (kb.jKey.wasPressedThisFrame)
                    TriggerBasicAttack();

                if (kb.kKey.wasPressedThisFrame)
                    TriggerSkill();

                if (kb.lKey.wasPressedThisFrame)
                {
                    if (currentClass == HeroClass.LongToc && _guardianDragons.Count > 0)
                    {
                        if (_isAimingDragonBarrage)
                            FireDragonBarrageAtCurrentReticle();
                        else if (_dragonBarrageCooldown <= 0f)
                            BeginKeyboardDragonBarrageAim();
                        else
                        {
                            _statusBannerText = $"TAM LONG PHÁO HỒI CHIÊU ({_dragonBarrageCooldown:0.0}s)";
                            _statusBannerTimer = 0.8f;
                        }
                    }
                    else
                    {
                        TriggerUltimate(GetKeyboardMoveOrForwardDir());
                    }
                }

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
            if (_isBusyInSkill) return;

            int jumpCap = Mathf.Max(1, maxJumps);
            float baseJump = jumpForce * Mathf.Max(0.8f, jumpPowerMultiplier);

            if (_isGrounded)
            {
                _jumpCount = 1;
                _verticalVelocity = baseJump;
                _isGrounded = false;
                EnsureClassVfx().SpawnJumpVfx(transform.position, transform.forward, 1);
            }
            else if (_jumpCount < jumpCap)
            {
                _jumpCount = (_jumpCount <= 0) ? 2 : (_jumpCount + 1);
                if (_jumpCount > jumpCap) return;

                float airMul = (_jumpCount == 2) ? 0.96f
                             : (_jumpCount == 3) ? 0.98f
                             : (_jumpCount == 4) ? 1.02f
                             : 1.08f;
                _verticalVelocity = baseJump * airMul;
                _skyWalkKickTimer = 0.24f;
                _skyWalkKickSide = 1 - _skyWalkKickSide;

                EnsureClassVfx().SpawnJumpVfx(transform.position, transform.forward, _jumpCount);
                if (_jumpCount == 4) TriggerCameraShake(0.06f, 0.07f);
                else if (_jumpCount >= 5) TriggerCameraShake(0.09f, 0.12f);
            }
        }

        public void CycleHeroClass()
        {
            if (_isChannelingVanKiem) CancelVanKiemAiming();
            if (_isChannelingMeteor) CancelMeteorChanneling();
            ResetMobileDragInputs();

            int next = ((int)currentClass + 1) % 3;
            currentClass = (HeroClass)next;
            _comboStep = 0;
            _susanooSlashStep = 0;
            _lastSusanooSlashTime = -10f;
            _lastBladeSlashTime = -10f;
            _lastAsuraPunchTime = -10f;
            _lastDragonAttackTime = -10f;
            _switchBannerTimer = 2.5f;
            BuildCharacterForClass(currentClass);
            if (_bladeMaster != null)
                _bladeMaster.SetEquippedVisible(false);
            SpawnSwitchFlashVFX();
        }

        private void HandleMovementAndRaycastPhysics()
        {
            if (_isBusyInSkill) return;

            if (_skyWalkKickTimer > 0f)
                _skyWalkKickTimer = Mathf.Max(0f, _skyWalkKickTimer - Time.deltaTime);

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
                if (currentClass == HeroClass.KiemThanh && _bladeMaster != null && _bladeMaster.IsDomainActive)
                    curSpeed *= 1.25f;
                else if (IsSusanooActive())
                    curSpeed *= 1.10f;
                else if (currentClass == HeroClass.LongToc && _guardianDragons.Count > 0)
                    curSpeed *= 1.15f;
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

            // Đá chân đạp không trung kiểu Không Bộ (Sanji Sky Walk) khi nhảy tầng 2..5
            if (_skyWalkKickTimer > 0f && !_isGrounded)
            {
                float kickProg = 1f - (_skyWalkKickTimer / 0.24f);
                float kickEase = (kickProg < 0.25f)
                    ? Mathf.Lerp(0.38f, 1.0f, kickProg / 0.25f)
                    : Mathf.Clamp01(1f - (kickProg - 0.25f) / 0.75f);
                float leftAng = (_skyWalkKickSide == 0 ? 58f : -48f) * kickEase;
                float rightAng = (_skyWalkKickSide == 0 ? -48f : 58f) * kickEase;
                if (_leftLegPivot != null) _leftLegPivot.localRotation = Quaternion.Slerp(_leftLegPivot.localRotation, Quaternion.Euler(leftAng, 0f, 0f), 26f * Time.deltaTime);
                if (_rightLegPivot != null) _rightLegPivot.localRotation = Quaternion.Slerp(_rightLegPivot.localRotation, Quaternion.Euler(rightAng, 0f, 0f), 26f * Time.deltaTime);
            }

            // Kiểm tra trần nhà bằng Raycast khi nhảy lên (không đâm xuyên mái chòi / hang / cầu)
            if (_verticalVelocity > 0f && Physics.Raycast(pos + Vector3.up * 1.75f, Vector3.up, 0.55f))
                _verticalVelocity = 0f;

            // Trọng lực & Ground Check đa tia chống lọt khe + Cứu hộ voxel khi đứng trên vùng vỡ (theo GDD Mục 5)
            float prevY = pos.y;
            _verticalVelocity += gravity * Time.deltaTime;
            pos.y += _verticalVelocity * Time.deltaTime;

            float castOriginY = Mathf.Max(prevY, pos.y) + 1.25f;
            float groundRayDist = Mathf.Abs(prevY - pos.y) + 1.75f;
            if (TryRaycastGround(pos.x, castOriginY, pos.z, groundRayDist, out RaycastHit hit) &&
                _verticalVelocity <= 0f && pos.y <= hit.point.y + 0.15f && hit.point.y <= Mathf.Max(prevY, pos.y) + 1.20f)
            {
                pos.y = hit.point.y;
                _verticalVelocity = 0f;
                _isGrounded = true;
                _jumpCount = 0;
                _skyWalkKickTimer = 0f;
            }
            else
            {
                _isGrounded = false;
            }

            if (ProceduralSkyIslandMap.ActiveInstance != null &&
                ProceduralSkyIslandMap.ActiveInstance.TryGetSafeFloorY(pos.x, pos.y, pos.z, out float safeY))
            {
                pos.y = safeY;
                _verticalVelocity = 0f;
                _isGrounded = true;
                _jumpCount = 0;
                _skyWalkKickTimer = 0f;
            }
            else if (!_isGrounded && pos.y < -34f) // Rơi khỏi mép ngoài đảo bay -> hồi sinh về quảng trường trung tâm
            {
                pos = new Vector3(0f, 3f, -18f);
                _verticalVelocity = 0f;
                _jumpCount = 0;
                _skyWalkKickTimer = 0f;
            }

            transform.position = pos;
        }

        private bool TryRaycastGround(float x, float originY, float z, float dist, out RaycastHit bestHit)
        {
            bestHit = default;
            if (Physics.Raycast(new Vector3(x, originY, z), Vector3.down, out bestHit, dist) && bestHit.point.y <= originY - 0.1f)
                return true;

            bool found = false;
            float highestY = float.MinValue;
            Vector2[] offsets =
            {
                new Vector2( 0.22f,  0f),
                new Vector2(-0.22f,  0f),
                new Vector2( 0f,  0.22f),
                new Vector2( 0f, -0.22f)
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 origin = new Vector3(x + offsets[i].x, originY, z + offsets[i].y);
                if (Physics.Raycast(origin, Vector3.down, out RaycastHit h, dist) && h.point.y <= originY - 0.1f && h.point.y > highestY)
                {
                    highestY = h.point.y;
                    bestHit = h;
                    found = true;
                }
            }
            return found;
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
            if (TryRaycastGround(pos.x, pos.y + 10f, pos.z, 30f, out RaycastHit hit))
            {
                pos.y = hit.point.y;
                transform.position = pos;
            }
            if (ProceduralSkyIslandMap.ActiveInstance != null &&
                ProceduralSkyIslandMap.ActiveInstance.TryGetSafeFloorY(pos.x, pos.y, pos.z, out float safeY))
            {
                pos.y = safeY;
                transform.position = pos;
            }
            _verticalVelocity = 0f;
            _isGrounded = true;
            _jumpCount = 0;
            _skyWalkKickTimer = 0f;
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

        private bool IsSusanooActive() => currentClass == HeroClass.TuLa && _susanoo != null && _susanoo.IsActive;

        private bool IsSkill1PressedOrHeld()
        {
            var kb = Keyboard.current;
            return (kb != null && kb.kKey.isPressed) || _isSkillBtnHeld;
        }

        private bool IsAttackPressedOrHeld()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            return (kb != null && kb.jKey.isPressed)
                || (mouse != null && mouse.leftButton.isPressed && !_pointerUsedByUI)
                || _isAttackBtnHeld;
        }

        private void CancelMeteorChanneling()
        {
            if (_meteorCoroutine != null)
            {
                StopCoroutine(_meteorCoroutine);
                _meteorCoroutine = null;
            }
            if (_meteorChargeOrb != null)
            {
                Destroy(_meteorChargeOrb);
                _meteorChargeOrb = null;
            }
            if (_meteorRedZone != null)
            {
                Destroy(_meteorRedZone);
                _meteorRedZone = null;
            }
            _isChannelingMeteor = false;
            _meteorChargeTime = 0f;
            _meteorCurrentDamage = 0f;
            _isBusyInSkill = false;
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
        }

        private void CancelVanKiemAiming()
        {
            if (_vanKiemAimCoroutine != null)
            {
                StopCoroutine(_vanKiemAimCoroutine);
                _vanKiemAimCoroutine = null;
            }
            if (_vanKiemTargetZone != null)
            {
                Destroy(_vanKiemTargetZone);
                _vanKiemTargetZone = null;
            }
            _isChannelingVanKiem = false;
            _vanKiemChargeTime = 0f;
            _isBusyInSkill = false;
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            if (_headPivot != null) _headPivot.localRotation = Quaternion.identity;
        }

        private void StepForwardSmooth(float totalDist)
        {
            Vector3 pos = transform.position;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) return;
            fwd.Normalize();

            int subSteps = Mathf.Max(1, Mathf.CeilToInt(totalDist / 0.40f));
            Vector3 stepMove = fwd * (totalDist / subSteps);
            for (int s = 0; s < subSteps; s++)
            {
                if (Mathf.Abs(stepMove.x) > 0.0001f && CanMoveHorizontal(pos, new Vector3(Mathf.Sign(stepMove.x), 0f, 0f), Mathf.Abs(stepMove.x)))
                    pos.x += stepMove.x;
                if (Mathf.Abs(stepMove.z) > 0.0001f && CanMoveHorizontal(pos, new Vector3(0f, 0f, Mathf.Sign(stepMove.z)), Mathf.Abs(stepMove.z)))
                    pos.z += stepMove.z;
            }
            if (_isGrounded && TryRaycastGround(pos.x, pos.y + 1.5f, pos.z, 3.0f, out RaycastHit hit))
                pos.y = hit.point.y;
            transform.position = pos;
        }

        private void TriggerSusanooLongFlameSlash()
        {
            if (_isBusyInSkill || Time.time - _lastSusanooFlameTime < 0.60f) return;
            if (_stats != null && !_stats.TrySpendEnergy(18f))
            {
                _statusBannerText = "KHÔNG ĐỦ NỘI NĂNG (Cần 18)";
                _statusBannerTimer = 1.1f;
                return;
            }

            _lastSusanooFlameTime = Time.time;
            _lastAttackTime = Time.time;
            _susanooFlameTriggeredFrame = Time.frameCount;
            _susanooSlashStep = 0;
            _lastSusanooSlashTime = -10f;

            _susanoo.SwingLongFlameSlash(transform.position + transform.forward * 1.4f, transform.forward);
            TriggerCameraShake(0.32f, 0.42f);
            _statusBannerText = "SUSANOO: HỎA LONG TRẢM! (NGỌN LỬA DÀI)";
            _statusBannerTimer = 1.4f;
        }

        private void TriggerJudgementCut()
        {
            if (_isBusyInSkill || Time.time - _lastJudgementCutTime < 0.75f) return;
            if (_stats != null && !_stats.TrySpendEnergy(20f))
            {
                _statusBannerText = "KHÔNG ĐỦ NỘI NĂNG (Cần 20)";
                _statusBannerTimer = 1.1f;
                return;
            }

            _lastJudgementCutTime = Time.time;
            _lastAttackTime = Time.time;
            _bladeComboTriggeredFrame = Time.frameCount;
            _lastBladeSlashTime = -10f;
            StartCoroutine(JudgementCutDashRoutine());
        }

        private void TriggerAsuraBurstDash()
        {
            if (_isBusyInSkill || Time.time - _lastAsuraBurstTime < 0.75f) return;
            if (_stats != null && !_stats.TrySpendEnergy(18f))
            {
                _statusBannerText = "KHÔNG ĐỦ NỘI NĂNG (Cần 18)";
                _statusBannerTimer = 1.1f;
                return;
            }

            _lastAsuraBurstTime = Time.time;
            _lastAttackTime = Time.time;
            _asuraComboTriggeredFrame = Time.frameCount;
            _lastAsuraPunchTime = -10f;
            StartCoroutine(AsuraBurstDashRoutine());
        }

        private void TriggerDragonBreath()
        {
            if (_isBusyInSkill || Time.time - _lastDragonBreathTime < 0.75f) return;
            if (_stats != null && !_stats.TrySpendEnergy(20f))
            {
                _statusBannerText = "KHÔNG ĐỦ NỘI NĂNG (Cần 20)";
                _statusBannerTimer = 1.1f;
                return;
            }

            _lastDragonBreathTime = Time.time;
            _lastAttackTime = Time.time;
            _dragonComboTriggeredFrame = Time.frameCount;
            _lastDragonAttackTime = -10f;
            StartCoroutine(DragonBreathRoutine());
        }

        private void TriggerBasicAttack(Vector3? explicitAimDir = null)
        {
            if (_susanooFlameTriggeredFrame == Time.frameCount ||
                _bladeComboTriggeredFrame == Time.frameCount ||
                _asuraComboTriggeredFrame == Time.frameCount ||
                _dragonComboTriggeredFrame == Time.frameCount) return;

            Vector3 resolvedAim = (explicitAimDir.HasValue && explicitAimDir.Value.sqrMagnitude > 0.001f)
                ? explicitAimDir.Value.normalized
                : ResolveSkillAimDirection(_atkAimInput);

            if (IsSusanooActive() && ((_isChannelingMeteor && _meteorChargeTime <= 0.55f) || IsSkill1PressedOrHeld()))
            {
                if (_isChannelingMeteor)
                    CancelMeteorChanneling();
                FaceDirectionImmediate(resolvedAim);
                TriggerSusanooLongFlameSlash();
                return;
            }

            if (currentClass == HeroClass.TuLa && !IsSusanooActive() && ((_isChannelingMeteor && _meteorChargeTime <= 0.55f) || IsSkill1PressedOrHeld()))
            {
                if (_isChannelingMeteor)
                    CancelMeteorChanneling();
                FaceDirectionImmediate(resolvedAim);
                TriggerAsuraBurstDash();
                return;
            }

            if (currentClass == HeroClass.KiemThanh && ((_isChannelingVanKiem && _vanKiemChargeTime <= 0.55f) || IsSkill1PressedOrHeld()))
            {
                if (_isChannelingVanKiem)
                    CancelVanKiemAiming();
                FaceDirectionImmediate(resolvedAim);
                TriggerJudgementCut();
                return;
            }

            if (currentClass == HeroClass.LongToc && !_isRidingDragon && IsSkill1PressedOrHeld())
            {
                FaceDirectionImmediate(resolvedAim);
                TriggerDragonBreath();
                return;
            }

            if (_isBusyInSkill || Time.time - _lastAttackTime < 0.26f) return;
            _lastAttackTime = Time.time;

            FaceDirectionImmediate(resolvedAim);

            if ((currentClass == HeroClass.KiemThanh && Time.time - _lastBladeSlashTime > 1.4f) ||
                (currentClass == HeroClass.TuLa && !IsSusanooActive() && Time.time - _lastAsuraPunchTime > 1.4f) ||
                (currentClass == HeroClass.LongToc && Time.time - _lastDragonAttackTime > 1.4f))
            {
                _comboStep = 0;
            }

            _comboStep = (_comboStep % 3) + 1;

            switch (currentClass)
            {
                case HeroClass.TuLa:
                    if (_susanoo != null && _susanoo.IsActive)
                    {
                        // Tam Liên Chiến Thần Trảm (3 nhịp): Chém Trái -> Chém Phải -> Bổ Dọc Xé Đất (Hắc Hỏa)!
                        if (Time.time - _lastSusanooSlashTime > 1.8f)
                            _susanooSlashStep = 0;

                        int susHits = 0;
                        if (_susanooSlashStep == 0)
                        {
                            _susanoo.SwingLeftSword();
                            _susanooSlashStep = 1;
                            _lastSusanooSlashTime = Time.time;
                            TriggerCameraShake(0.10f, 0.14f);
                            susHits = DamageEnemiesInRadius(transform.position + transform.forward * 4.2f - transform.right * 0.6f, 4.8f, 48f, 3.0f, 10f);
                        }
                        else if (_susanooSlashStep == 1)
                        {
                            _susanoo.SwingRightSword();
                            _susanooSlashStep = 2;
                            _lastSusanooSlashTime = Time.time;
                            TriggerCameraShake(0.12f, 0.16f);
                            susHits = DamageEnemiesInRadius(transform.position + transform.forward * 4.2f + transform.right * 0.6f, 4.8f, 52f, 3.5f, 12f);
                        }
                        else
                        {
                            _susanoo.PlayTectonicCleave(transform.forward, TriggerCameraShake, heal => { if (_stats != null) _stats.Heal(heal); });
                            _susanooSlashStep = 0;
                            _lastSusanooSlashTime = Time.time;
                            _statusBannerText = "HẮC HỎA LIỆT ĐỊA!";
                            _statusBannerTimer = 1.1f;
                        }
                        if (susHits > 0 && _stats != null)
                            _stats.Heal(3f);
                    }
                    else
                    {
                        _lastAsuraPunchTime = Time.time;
                        StartCoroutine(PunchRoutine(_comboStep));
                        if (_comboStep == 1)
                        {
                            DamageEnemiesInRadius(transform.position + transform.forward * 2.0f, 2.8f, 26f);
                            EnsureClassVfx().SpawnAsuraPunchVfx(transform.position + transform.forward * 1.4f + Vector3.up * 1.2f, transform.rotation, 1);
                            TriggerCameraShake(0.05f, 0.07f);
                        }
                        else if (_comboStep == 2)
                        {
                            StepForwardSmooth(1.3f);
                            DamageEnemiesInRadius(transform.position + transform.forward * 2.1f, 3.0f, 32f);
                            EnsureClassVfx().SpawnAsuraPunchVfx(transform.position + transform.forward * 1.5f + Vector3.up * 1.25f, transform.rotation, 2);
                            TriggerCameraShake(0.07f, 0.10f);
                        }
                        else
                        {
                            DamageEnemiesInRadius(transform.position + transform.forward * 1.8f, 4.2f, 46f, 3.0f, 10f);
                            EnsureClassVfx().SpawnAsuraPunchVfx(transform.position + transform.forward * 1.8f, transform.rotation, 3);
                            TriggerCameraShake(0.14f, 0.18f);
                        }
                    }
                    break;

                case HeroClass.KiemThanh:
                    _lastBladeSlashTime = Time.time;
                    StartCoroutine(SwordSlashRoutine(_comboStep));
                    if (_bladeMaster == null)
                        _bladeMaster = GetComponent<BladeMasterController>() ?? gameObject.AddComponent<BladeMasterController>();

                    if (_comboStep == 1)
                    {
                        TriggerCameraShake(0.06f, 0.08f);
                        DamageEnemiesInRadius(transform.position + transform.forward * 2.4f, 3.4f, 30f, 0f, 0f, 1);
                    }
                    else if (_comboStep == 2)
                    {
                        StepForwardSmooth(1.6f);
                        TriggerCameraShake(0.08f, 0.10f);
                        DamageEnemiesInRadius(transform.position + transform.forward * 2.5f, 3.6f, 34f, 0f, 0f, 1);
                    }
                    else
                    {
                        TriggerCameraShake(0.14f, 0.18f);
                        DamageEnemiesInRadius(transform.position + transform.forward * 1.4f, 4.6f, 42f, 0f, 0f, 1);
                    }
                    if (_bladeMaster.IsDomainActive)
                    {
                        _bladeMaster.LaunchAttackSpiritSword(_comboStep, transform.position, transform.forward);
                        _bladeMaster.FireSpiritSwordsOnAttack(transform.position + Vector3.up * 1.3f, transform.forward);
                    }
                    break;

                case HeroClass.LongToc:
                    _lastDragonAttackTime = Time.time;
                    StartCoroutine(DragonFireballAttackRoutine(_comboStep));
                    if (_guardianDragons.Count > 0)
                        FireGuardianDragonSupportOrb();
                    break;
            }
        }

        private void TriggerSkill()
        {
            if (_susanooFlameTriggeredFrame == Time.frameCount ||
                _bladeComboTriggeredFrame == Time.frameCount ||
                _asuraComboTriggeredFrame == Time.frameCount ||
                _dragonComboTriggeredFrame == Time.frameCount) return;

            if (IsSusanooActive() && (IsAttackPressedOrHeld() || Time.time - _lastSusanooSlashTime <= 0.85f))
            {
                if (_isChannelingMeteor)
                    CancelMeteorChanneling();
                FaceDirectionImmediate(ResolveSkillAimDirection(_skillAimInput));
                TriggerSusanooLongFlameSlash();
                return;
            }

            if (currentClass == HeroClass.TuLa && !IsSusanooActive() && (IsAttackPressedOrHeld() || Time.time - _lastAsuraPunchTime <= 0.85f))
            {
                if (_isChannelingMeteor)
                    CancelMeteorChanneling();
                FaceDirectionImmediate(ResolveSkillAimDirection(_skillAimInput));
                TriggerAsuraBurstDash();
                return;
            }

            if (currentClass == HeroClass.KiemThanh && (IsAttackPressedOrHeld() || Time.time - _lastBladeSlashTime <= 0.85f))
            {
                if (_isChannelingVanKiem)
                    CancelVanKiemAiming();
                FaceDirectionImmediate(ResolveSkillAimDirection(_skillAimInput));
                TriggerJudgementCut();
                return;
            }

            if (currentClass == HeroClass.LongToc && !_isRidingDragon && (IsAttackPressedOrHeld() || Time.time - _lastDragonAttackTime <= 0.85f))
            {
                FaceDirectionImmediate(ResolveSkillAimDirection(_skillAimInput));
                TriggerDragonBreath();
                return;
            }

            if (_isBusyInSkill) return;
            FaceDirectionImmediate(ResolveSkillAimDirection(_skillAimInput));

            if (currentClass == HeroClass.TuLa)
            {
                // Chỉ trong trạng thái Susanoo mới được dùng Song Thiên Thạch (Giữ K) & Câu Ngọc (Nhấn nhanh K)!
                // Dạng Tu La thường nhấn K sẽ tung Tu La Bộc Phá cận chiến.
                if (!IsSusanooActive())
                {
                    TriggerAsuraBurstDash();
                    return;
                }

                if (_stats != null && _stats.currentEnergy < 25f)
                {
                    _statusBannerText = "KHÔNG ĐỦ NỘI NĂNG (Cần 25)";
                    _statusBannerTimer = 1.1f;
                    return;
                }
                _meteorCoroutine = StartCoroutine(AsuraMeteorDropRoutine());
                return;
            }

            if (currentClass == HeroClass.KiemThanh)
            {
                if (_stats != null && _stats.currentEnergy < 25f)
                {
                    _statusBannerText = "KHÔNG ĐỦ NỘI NĂNG (Cần 25)";
                    _statusBannerTimer = 1.1f;
                    return;
                }
                _vanKiemAimCoroutine = StartCoroutine(VanKiemAimAndCastRoutine());
                return;
            }

            if (_stats != null && !_stats.TrySpendEnergy(25f))
            {
                _statusBannerText = "KHÔNG ĐỦ NỘI NĂNG (Cần 25)";
                _statusBannerTimer = 1.1f;
                return;
            }

            if (currentClass == HeroClass.LongToc)
                StartCoroutine(DragonDiveRoutine());
        }

        private void TriggerUltimate(Vector3? explicitAimDir = null)
        {
            if (_isBusyInSkill) return;

            // Nếu Long Tộc đang có 3 Rồng hoạt động -> thả nút [L] sẽ KHAI HỎA Vụ Nổ Kinh Hồn tại tâm ngắm!
            if (currentClass == HeroClass.LongToc && _guardianDragons.Count > 0)
            {
                if (_dragonBarrageCooldown > 0f)
                {
                    HideDragonBarrageReticle();
                    _statusBannerText = $"TAM LONG PHÁO HỒI CHIÊU ({_dragonBarrageCooldown:0.0}s)";
                    _statusBannerTimer = 0.9f;
                    return;
                }

                if (_isAimingDragonBarrage || _dragonBarrageReticle != null)
                {
                    FireDragonBarrageAtCurrentReticle();
                }
                else
                {
                    Vector3 aimDirQuick = (explicitAimDir.HasValue && explicitAimDir.Value.sqrMagnitude > 0.001f)
                        ? explicitAimDir.Value.normalized
                        : ResolveSkillAimDirection(_ultAimInput);
                    Vector3 targetPt = ComputeDragonBarrageDefaultTarget(aimDirQuick);
                    StartCoroutine(CataclysmicDragonBarrageRoutine(targetPt));
                }
                return;
            }

            if (_stats != null && !_stats.TrySpendEnergy(50f))
            {
                _statusBannerText = "KHÔNG ĐỦ NỘI NĂNG (Cần 50)";
                _statusBannerTimer = 1.1f;
                return;
            }

            Vector3 aimDir = (explicitAimDir.HasValue && explicitAimDir.Value.sqrMagnitude > 0.001f)
                ? explicitAimDir.Value.normalized
                : ResolveSkillAimDirection(_ultAimInput);
            aimDir.y = 0f;
            if (aimDir.sqrMagnitude < 0.001f) aimDir = Vector3.forward;
            aimDir.Normalize();
            FaceDirectionImmediate(aimDir);

            switch (currentClass)
            {
                case HeroClass.TuLa:
                    _susanooSlashStep = 0;
                    _lastSusanooSlashTime = -10f;
                    if (_susanoo != null) _susanoo.Activate(15f);
                    EnsureClassVfx().SpawnSusanooAwakeningWave(transform.position + Vector3.up * 0.2f, aimDir, TriggerCameraShake);
                    _statusBannerText = "SUSANOO THỨC TỈNH! (15s)";
                    _statusBannerTimer = 1.6f;
                    break;
                case HeroClass.KiemThanh:
                    if (_bladeMaster == null)
                        _bladeMaster = GetComponent<BladeMasterController>() ?? gameObject.AddComponent<BladeMasterController>();
                    _bladeMaster.ActivateSwordDomain(15f, aimDir);
                    TriggerCameraShake(0.22f, 0.30f);
                    _statusBannerText = "KIẾM THÁNH GIÁNG LÂM! (BẠCH NGÂN - 15s)";
                    _statusBannerTimer = 1.6f;
                    break;
                case HeroClass.LongToc:
                    SpawnThreeGuardianDragons(18f, aimDir);
                    break;
            }
        }

        private IEnumerator PunchRoutine(int step)
        {
            Quaternion leftTarget = Quaternion.identity;
            Quaternion rightTarget = Quaternion.identity;
            Quaternion bodyTarget = Quaternion.identity;

            if (step == 1)
            {
                leftTarget = Quaternion.Euler(-110f, 18f, 10f);
                rightTarget = Quaternion.Euler(-18f, -10f, 8f);
                bodyTarget = Quaternion.Euler(8f, 24f, 0f);
            }
            else if (step == 2)
            {
                leftTarget = Quaternion.Euler(-18f, 10f, -8f);
                rightTarget = Quaternion.Euler(-120f, -22f, -12f);
                bodyTarget = Quaternion.Euler(10f, -26f, 0f);
            }
            else
            {
                leftTarget = Quaternion.Euler(-135f, -14f, -18f);
                rightTarget = Quaternion.Euler(-135f, 14f, 18f);
                bodyTarget = Quaternion.Euler(-10f, 0f, 0f);
            }

            const float dur = 0.16f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dur);
                float ease = 1f - (1f - r) * (1f - r);

                if (step == 3 && r > 0.55f)
                {
                    float slamR = (r - 0.55f) / 0.45f;
                    if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(leftTarget, Quaternion.Euler(-38f, 12f, -10f), slamR);
                    if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(rightTarget, Quaternion.Euler(-38f, -12f, 10f), slamR);
                    if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(bodyTarget, Quaternion.Euler(18f, 0f, 0f), slamR);
                }
                else
                {
                    if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(Quaternion.identity, leftTarget, ease);
                    if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(Quaternion.identity, rightTarget, ease);
                    if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(Quaternion.identity, bodyTarget, ease);
                }
                yield return null;
            }

            float ret = 0f;
            Quaternion curL = _leftArmPivot != null ? _leftArmPivot.localRotation : Quaternion.identity;
            Quaternion curR = _rightArmPivot != null ? _rightArmPivot.localRotation : Quaternion.identity;
            Quaternion curB = _upperBodyPivot != null ? _upperBodyPivot.localRotation : Quaternion.identity;
            while (ret < 0.12f)
            {
                ret += Time.deltaTime;
                float rt = Mathf.Clamp01(ret / 0.12f);
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(curL, Quaternion.identity, rt);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(curR, Quaternion.identity, rt);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(curB, Quaternion.identity, rt);
                yield return null;
            }
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
        }

        private IEnumerator AsuraBurstDashRoutine()
        {
            _isBusyInSkill = true;
            Vector3 dashStart = transform.position;
            Vector3 dashDir = transform.forward;
            dashDir.y = 0f;
            if (dashDir.sqrMagnitude < 0.001f) dashDir = Vector3.forward;
            dashDir.Normalize();

            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-120f, 18f, -15f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-120f, -18f, 15f);
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Euler(18f, 0f, 0f);

            const float dashDur = 0.14f;
            const float maxDashDist = 8.5f;
            float t = 0f;
            float moved = 0f;

            while (t < dashDur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dashDur);
                float targetMoved = Mathf.Lerp(0f, maxDashDist, 1f - (1f - r) * (1f - r));
                float delta = Mathf.Max(0f, targetMoved - moved);
                moved = targetMoved;

                Vector3 pos = transform.position;
                int subSteps = Mathf.Max(1, Mathf.CeilToInt(delta / 0.45f));
                Vector3 step = dashDir * (delta / subSteps);
                for (int s = 0; s < subSteps; s++)
                {
                    if (Mathf.Abs(step.x) > 0.0001f && CanMoveHorizontal(pos, new Vector3(Mathf.Sign(step.x), 0f, 0f), Mathf.Abs(step.x)))
                        pos.x += step.x;
                    if (Mathf.Abs(step.z) > 0.0001f && CanMoveHorizontal(pos, new Vector3(0f, 0f, Mathf.Sign(step.z)), Mathf.Abs(step.z)))
                        pos.z += step.z;
                }

                if (_isGrounded && TryRaycastGround(pos.x, pos.y + 1.8f, pos.z, 4.5f, out RaycastHit gHit))
                    pos.y = gHit.point.y;
                if (ProceduralSkyIslandMap.ActiveInstance != null &&
                    ProceduralSkyIslandMap.ActiveInstance.TryGetSafeFloorY(pos.x, pos.y, pos.z, out float safeY))
                {
                    pos.y = safeY;
                }
                transform.position = pos;
                yield return null;
            }

            Vector3 dashEnd = transform.position;
            Vector3 slamCenter = dashEnd + dashDir * 1.1f;
            DamageEnemiesInRadius(slamCenter, 4.8f, 95f, 3.5f, 13f);
            EnsureClassVfx().SpawnAsuraBurstDashVfx(dashStart, dashEnd, slamCenter, 4.8f, TriggerCameraShake);

            _statusBannerText = "TU LA BỘC PHÁ! (95 DAME)";
            _statusBannerTimer = 1.4f;

            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            _isBusyInSkill = false;
        }

        private IEnumerator DragonBreathRoutine()
        {
            _isBusyInSkill = true;
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-92f, 22f, 12f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-92f, -22f, -12f);
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Euler(14f, 0f, 0f);

            Vector3 fallbackOrigin = transform.position + transform.forward * 1.3f + Vector3.up * 1.35f;
            EnsureClassVfx().LaunchDragonBreathBeam(transform, fallbackOrigin, transform.forward, TriggerCameraShake);

            _statusBannerText = "LONG TỨC QUÉT NGANG! (120 DAME)";
            _statusBannerTimer = 1.5f;

            yield return new WaitForSeconds(0.28f);

            float ret = 0f;
            while (ret < 0.14f)
            {
                ret += Time.deltaTime;
                float rt = Mathf.Clamp01(ret / 0.14f);
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(_leftArmPivot.localRotation, Quaternion.identity, rt);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(_rightArmPivot.localRotation, Quaternion.identity, rt);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(_upperBodyPivot.localRotation, Quaternion.identity, rt);
                yield return null;
            }
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            _isBusyInSkill = false;
        }

        private IEnumerator SwordSlashRoutine(int step)
        {
            // Tư thế Ngự Kiếm Sư kết kiếm quyết điều khiển Phi Kiếm bay chém:
            // Step 1: Vẩy tay phải điều phi kiếm chém chéo (/)
            // Step 2: Vẩy tay trái điều phi kiếm chém ngược (\) + bước lướt áp sát
            // Step 3: Mở rộng 2 tay bung 2 phi kiếm xoay 360° + phóng lưỡi kiếm bán nguyệt bay 15m
            Quaternion leftStart, leftEnd, rightStart, rightEnd, bodyStart, bodyEnd, headStart, headEnd;
            float vfxAngleZ;
            Color slashCol;

            if (step == 1)
            {
                leftStart = Quaternion.Euler(-20f, 12f, -8f);
                leftEnd = Quaternion.Euler(-14f, 8f, -6f);
                rightStart = Quaternion.Euler(-95f, 32f, 24f);
                rightEnd = Quaternion.Euler(-28f, -46f, -24f);
                bodyStart = Quaternion.Euler(-4f, 20f, 4f);
                bodyEnd = Quaternion.Euler(8f, -24f, -5f);
                headStart = Quaternion.Euler(0f, 10f, 0f);
                headEnd = Quaternion.Euler(2f, -12f, 0f);
                vfxAngleZ = -38f;
                slashCol = new Color(0.28f, 0.72f, 1.0f);
            }
            else if (step == 2)
            {
                leftStart = Quaternion.Euler(-95f, -32f, -24f);
                leftEnd = Quaternion.Euler(-28f, 46f, 24f);
                rightStart = Quaternion.Euler(-20f, -12f, 8f);
                rightEnd = Quaternion.Euler(-14f, -8f, 6f);
                bodyStart = Quaternion.Euler(-4f, -22f, -4f);
                bodyEnd = Quaternion.Euler(8f, 22f, 5f);
                headStart = Quaternion.Euler(0f, -10f, 0f);
                headEnd = Quaternion.Euler(2f, 12f, 0f);
                vfxAngleZ = 38f;
                slashCol = new Color(0.45f, 0.55f, 1.0f);
            }
            else
            {
                leftStart = Quaternion.Euler(-72f, -55f, -55f);
                leftEnd = Quaternion.Euler(-45f, -85f, -72f);
                rightStart = Quaternion.Euler(-72f, 55f, 55f);
                rightEnd = Quaternion.Euler(-45f, 85f, 72f);
                bodyStart = Quaternion.Euler(-8f, 22f, 0f);
                bodyEnd = Quaternion.Euler(10f, -26f, 0f);
                headStart = Quaternion.Euler(0f, 10f, 0f);
                headEnd = Quaternion.Euler(0f, -10f, 0f);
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
                float ease = 1f - Mathf.Pow(Mathf.Max(0f, 1f - ratio), 3f);

                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(leftStart, leftEnd, ease);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(rightStart, rightEnd, ease);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(bodyStart, bodyEnd, ease);
                if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(headStart, headEnd, ease);

                if (!spawnedVfx && ratio >= 0.28f)
                {
                    spawnedVfx = true;
                    if (_bladeMaster != null)
                    {
                        _bladeMaster.SpawnSwordCrescentSlash(step, transform.position, transform.rotation);
                    }
                    else
                    {
                        SpawnSlashArcVFX(
                            transform.position + transform.forward * 1.75f + Vector3.up * 1.25f,
                            transform.rotation * Quaternion.Euler(0f, 0f, vfxAngleZ),
                            slashCol,
                            step == 3 ? 3.2f : 2.4f);
                    }
                }
                yield return null;
            }

            // Thu 2 tay, thân và cổ/đầu về tư thế thủ mượt mà
            float ret = 0f;
            while (ret < 0.16f)
            {
                ret += Time.deltaTime;
                float rt = ret / 0.16f;
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(leftEnd, Quaternion.identity, rt);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(rightEnd, Quaternion.identity, rt);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(bodyEnd, Quaternion.identity, rt);
                if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(headEnd, Quaternion.identity, rt);
                yield return null;
            }
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            if (_headPivot != null) _headPivot.localRotation = Quaternion.identity;
        }

        private Vector3 GetForwardAimDirection(Vector3 origin, float maxRange, out ProceduralEnemy bestTarget)
        {
            Vector3 flatFwd = transform.forward;
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            else flatFwd.Normalize();

            bestTarget = null;
            float bestScore = float.MaxValue;
            float maxRangeSq = maxRange * maxRange;
            var enemies = ProceduralEnemy.ActiveEnemies;

            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                Vector3 toE = (e.transform.position + Vector3.up * 1.15f) - origin;
                float dSq = toE.sqrMagnitude;
                if (dSq > maxRangeSq || dSq < 0.01f) continue;

                Vector3 flatTo = new Vector3(toE.x, 0f, toE.z);
                if (flatTo.sqrMagnitude < 0.01f) continue;
                float dot = Vector3.Dot(flatFwd, flatTo.normalized);
                if (dot < 0.72f) continue;

                float score = dSq * (1.35f - dot);
                if (score < bestScore)
                {
                    bestScore = score;
                    bestTarget = e;
                }
            }

            if (bestTarget != null)
                return ((bestTarget.transform.position + Vector3.up * 1.15f) - origin).normalized;
            return flatFwd;
        }

        private IEnumerator DragonFireballAttackRoutine(int step)
        {
            if (step == 1)
            {
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-98f, 15f, 12f);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Euler(6f, -14f, 0f);
            }
            else if (step == 2)
            {
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-102f, -15f, -12f);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Euler(6f, 14f, 0f);
            }
            else
            {
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-110f, 18f, -12f);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-110f, -18f, 12f);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Euler(10f, 0f, 0f);
            }

            yield return null;

            Vector3 spawnPos = transform.position + transform.forward * 1.4f + Vector3.up * 1.35f;
            Vector3 aimDir = GetForwardAimDirection(spawnPos, 21f, out ProceduralEnemy bestTarget);
            var vfx = EnsureClassVfx();

            if (step == 1)
            {
                vfx.LaunchDragonFireball(spawnPos, aimDir, 24f, 20f, 2.8f, 30f, 3.0f, 10f, 0.72f, bestTarget, null, 0f, TriggerCameraShake);
            }
            else if (step == 2)
            {
                vfx.LaunchDragonFireball(spawnPos, aimDir, 25f, 21f, 3.2f, 36f, 3.5f, 11f, 0.85f, bestTarget, null, 0f, TriggerCameraShake);
            }
            else
            {
                var volleyHits = new HashSet<ProceduralEnemy>();
                float[] angles = { -16f, 0f, 16f };
                for (int i = 0; i < angles.Length; i++)
                {
                    float ang = angles[i];
                    Vector3 fanDir = Quaternion.AngleAxis(ang, Vector3.up) * aimDir;
                    bool isCenter = Mathf.Approximately(ang, 0f);
                    vfx.LaunchDragonFireball(
                        spawnPos,
                        fanDir,
                        24f,
                        20f,
                        isCenter ? 3.5f : 2.6f,
                        isCenter ? 44f : 30f,
                        4.0f,
                        13f,
                        isCenter ? 1.05f : 0.72f,
                        isCenter ? bestTarget : null,
                        volleyHits,
                        14f,
                        TriggerCameraShake);
                }
                TriggerCameraShake(0.11f, 0.14f);
            }

            yield return new WaitForSeconds(0.08f);
            float ret = 0f;
            while (ret < 0.12f)
            {
                ret += Time.deltaTime;
                float rt = Mathf.Clamp01(ret / 0.12f);
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Slerp(_leftArmPivot.localRotation, Quaternion.identity, rt);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(_rightArmPivot.localRotation, Quaternion.identity, rt);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(_upperBodyPivot.localRotation, Quaternion.identity, rt);
                yield return null;
            }
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
        }

        private void FireGuardianDragonSupportOrb()
        {
            if (_guardianDragons.Count == 0) return;

            GuardianDragonAgent chosen = null;
            for (int tries = 0; tries < _guardianDragons.Count; tries++)
            {
                int idx = (_guardianFireIndex + tries) % _guardianDragons.Count;
                var candidate = _guardianDragons[idx];
                if (candidate != null && candidate.Root != null)
                {
                    chosen = candidate;
                    _guardianFireIndex = (idx + 1) % _guardianDragons.Count;
                    break;
                }
            }
            if (chosen == null) return;

            ProceduralEnemy nearest = null;
            float bestDistSq = 20f * 20f;
            var enemies = ProceduralEnemy.ActiveEnemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                float dSq = (e.transform.position - transform.position).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    nearest = e;
                }
            }

            Vector3 spawnPos = chosen.Root.transform.position + chosen.Root.transform.forward * 1.2f;
            Vector3 fireDir = (nearest != null)
                ? ((nearest.transform.position + Vector3.up * 1.15f) - spawnPos).normalized
                : transform.forward;
            if (fireDir.sqrMagnitude < 0.001f) fireDir = transform.forward;

            EnsureClassVfx().LaunchDragonFireball(spawnPos, fireDir, 26f, 22f, 2.6f, 26f, 3.0f, 10f, 0.65f, nearest, null, 0f, TriggerCameraShake);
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
            _meteorChargeOrb = chargeOrb;

            GameObject redZone = BuildRedTargetZone(aimPos, 4.5f);
            _meteorRedZone = redZone;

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

                // Dùng Joystick trái / Joystick Chiêu K hoặc WASD / Mũi tên để di chuyển VÙNG ĐỎ chọn vị trí ném
                float h = _joystickInput.x + _skillAimInput.x;
                float v = _joystickInput.y + _skillAimInput.y;
                if (kb != null)
                {
                    if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                    if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                    if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                    if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
                }
                Vector2 aimStick = new Vector2(h, v);
                if (aimStick.sqrMagnitude > 1f) aimStick.Normalize();

                Vector3 camFwd = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
                Vector3 camRight = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;
                Vector3 aimMove = camFwd * aimStick.y + camRight * aimStick.x;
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

            // Nhấn nhanh [K] (< 0.30s) trong Susanoo -> Bát Xích Quỳnh Câu Ngọc (3 viên Câu Ngọc lửa bám mục tiêu)!
            if (_meteorChargeTime < 0.30f && IsSusanooActive())
            {
                if (chargeOrb != null) Destroy(chargeOrb);
                if (redZone != null) Destroy(redZone);
                _meteorChargeOrb = null;
                _meteorRedZone = null;
                _isChannelingMeteor = false;
                if (_stats != null) _stats.TrySpendEnergy(15f);
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
                _isBusyInSkill = false;
                _meteorCoroutine = null;

                _susanoo.PlayYasakaMagatama(transform.forward, TriggerCameraShake, heal => { if (_stats != null) _stats.Heal(heal); });
                _statusBannerText = "BÁT XÍCH QUỲNH CÂU NGỌC!";
                _statusBannerTimer = 1.5f;
                yield break;
            }

            // Giữ [K] (>= 0.30s) trong Susanoo -> SONG THIÊN THẠCH (Tengai Shinsei — 2 quả rơi nối đuôi nhau đều gây CHOÁNG)!
            if (_stats != null) _stats.TrySpendEnergy(25f);
            if (chargeOrb != null) Destroy(chargeOrb);
            _meteorChargeOrb = null;
            _isChannelingMeteor = false;

            float finalRatio = Mathf.Clamp01(_meteorChargeTime / maxCharge);
            float finalRadius = Mathf.Lerp(5.5f, 11.5f, finalRatio);
            float finalDamage = Mathf.Lerp(65f, 190f, finalRatio);
            float meteorSize = Mathf.Lerp(3.6f, 7.2f, finalRatio);

            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-45f, 0f, 0f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-45f, 0f, 0f);

            // QUẢ THIÊN THẠCH 1 -> Nổ + CHOÁNG 1.1s
            Vector3 spawnSky1 = aimPos + Vector3.up * 28f - transform.forward * 6f;
            GameObject meteor1 = BuildVolcanicMeteor(spawnSky1, meteorSize);
            float dropDur1 = 0.52f;
            float t = 0f;
            while (t < dropDur1)
            {
                t += Time.deltaTime;
                float ease = (t / dropDur1) * (t / dropDur1);
                if (meteor1 != null)
                {
                    meteor1.transform.position = Vector3.Lerp(spawnSky1, aimPos + Vector3.up * (meteorSize * 0.35f), ease);
                    meteor1.transform.Rotate(210f * Time.deltaTime, 150f * Time.deltaTime, 90f * Time.deltaTime);
                }
                yield return null;
            }
            if (meteor1 != null) Destroy(meteor1);

            TriggerCameraShake(0.42f, Mathf.Lerp(0.45f, 0.95f, finalRatio));
            SpawnExplosionVFX(aimPos + Vector3.up * 0.6f, new Color(1f, 0.32f, 0.05f), finalRadius * 1.25f);
            DamageEnemiesInRadius(aimPos, finalRadius, finalDamage, 3.5f, 14f, 0, 1.1f);
            _statusBannerText = "THIÊN THẠCH 1 — CHOÁNG! QUẢ 2 ĐANG GIÁNG XUỐNG!";
            _statusBannerTimer = 1.4f;

            // Cho phép nhân vật tự do di chuyển trong lúc Quả 2 đang rơi xuống bồi!
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            _isBusyInSkill = false;
            _meteorCoroutine = null;

            // QUẢ THIÊN THẠCH 2 (To hơn 1.25x, rơi nối đuôi sau 0.55s) -> Nổ bồi + CHOÁNG 1.3s!
            StartCoroutine(DropSecondSusanooMeteorRoutine(aimPos, redZone, finalRadius * 1.18f, finalDamage * 1.15f, meteorSize * 1.25f, finalRatio));
        }

        private IEnumerator DropSecondSusanooMeteorRoutine(Vector3 aimPos, GameObject redZone, float radius2, float dmg2, float size2, float ratio)
        {
            yield return new WaitForSeconds(0.18f);
            Vector3 spawnSky2 = aimPos + Vector3.up * 34f - transform.forward * 3f;
            GameObject meteor2 = BuildVolcanicMeteor(spawnSky2, size2);
            float dropDur2 = 0.55f;
            float t = 0f;
            while (t < dropDur2)
            {
                t += Time.deltaTime;
                float ease = (t / dropDur2) * (t / dropDur2);
                if (meteor2 != null)
                {
                    meteor2.transform.position = Vector3.Lerp(spawnSky2, aimPos + Vector3.up * (size2 * 0.35f), ease);
                    meteor2.transform.Rotate(-190f * Time.deltaTime, 175f * Time.deltaTime, 120f * Time.deltaTime);
                }
                yield return null;
            }
            if (meteor2 != null) Destroy(meteor2);
            if (redZone != null) Destroy(redZone);
            if (_meteorRedZone == redZone) _meteorRedZone = null;

            TriggerCameraShake(0.55f, Mathf.Lerp(0.60f, 1.30f, ratio));
            SpawnExplosionVFX(aimPos + Vector3.up * 0.7f, new Color(0.85f, 0.14f, 0.55f), radius2 * 1.32f);
            DamageEnemiesInRadius(aimPos, radius2, dmg2, 4.5f, 18f, 0, 1.3f);
            _statusBannerText = "SONG THIÊN THẠCH — HỦY DIỆT & CHOÁNG!";
            _statusBannerTimer = 1.6f;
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

            _activeMountDragon = AcquireEasternDragon("MountEasternDragon", start, transform.rotation, 1.25f, true);
            GameObject mountDragon = _activeMountDragon != null ? _activeMountDragon.Root : null;
            Transform[] dragonSegments = _activeMountDragon != null ? _activeMountDragon.Segments : null;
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

                float h = _joystickInput.x + _skillAimInput.x;
                float v = _joystickInput.y + _skillAimInput.y;
                if (kb != null)
                {
                    if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                    if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                    if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                    if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
                }
                Vector2 flyStick = new Vector2(h, v);
                if (flyStick.sqrMagnitude > 1f) flyStick.Normalize();

                Vector3 camFwd = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
                Vector3 camRight = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;
                Vector3 moveInput = camFwd * flyStick.y + camRight * flyStick.x;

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

            if (_activeMountDragon != null)
            {
                ReleaseEasternDragon(_activeMountDragon);
                _activeMountDragon = null;
            }
            if (dropZone != null) Destroy(dropZone);

            transform.position = land;
            SnapToGround();
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.identity;
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;

            // Vụ nổ cực lớn + Rung màn hình mạnh + Gây sát thương diện rộng + Thiêu đốt + 6 ảo ảnh Rồng Phương Đông!
            TriggerCameraShake(0.50f, 0.95f);
            SpawnExplosionVFX(land + Vector3.up * 0.7f, new Color(1f, 0.45f, 0.08f), 11.0f);
            DamageEnemiesInRadius(land, 10.5f, 120f, 4.0f, 14f);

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
            if (_activePhantomDragons >= MaxActivePhantomDragons)
            {
                DamageEnemiesInRadius(impactPos, 3.4f, 28f, 3.0f, 10f);
                SpawnFlashVFX(impactPos + Vector3.up * 0.4f, new Color(1f, 0.55f, 0.1f), 2.8f);
                if (ProceduralSkyIslandMap.ActiveInstance != null)
                    ProceduralSkyIslandMap.ActiveInstance.CreateTemporaryCrater(impactPos, 2.2f, 3.0f, true);
                yield break;
            }

            _activePhantomDragons++;
            Vector3 startPos = impactPos + Vector3.up * 15f + new Vector3(Random.Range(-1.5f, 1.5f), 0f, Random.Range(-1.5f, 1.5f));
            PooledDragon phantom = AcquireEasternDragon("PhantomEasternDragon", startPos, Quaternion.LookRotation((impactPos - startPos).normalized), 0.62f, false);
            Transform rootTr = phantom != null && phantom.Root != null ? phantom.Root.transform : null;
            Transform[] segs = phantom != null ? phantom.Segments : null;

            float dur = 0.38f;
            float t = 0f;
            while (t < dur && rootTr != null)
            {
                t += Time.deltaTime;
                rootTr.position = Vector3.Lerp(startPos, impactPos + Vector3.up * 0.4f, t / dur);
                AnimateEasternDragon(segs, 14f, 0.3f);
                yield return null;
            }

            if (phantom != null)
                ReleaseEasternDragon(phantom);
            _activePhantomDragons = Mathf.Max(0, _activePhantomDragons - 1);

            DamageEnemiesInRadius(impactPos, 3.4f, 28f, 3.0f, 10f);
            SpawnFlashVFX(impactPos + Vector3.up * 0.4f, new Color(1f, 0.55f, 0.1f), 3.0f);
            if (ProceduralSkyIslandMap.ActiveInstance != null)
                ProceduralSkyIslandMap.ActiveInstance.CreateTemporaryCrater(impactPos, 2.2f, 3.0f, true);
        }

        private static void AddDragonPartCube(List<CombineInstance>[] buckets, int matIdx, Mesh cubeMesh, Vector3 localPos, Vector3 scale, Quaternion rot)
        {
            buckets[matIdx].Add(new CombineInstance
            {
                mesh = cubeMesh,
                transform = Matrix4x4.TRS(localPos, rot, scale)
            });
        }

        private static Mesh BuildCombinedMultiSubmesh(List<CombineInstance>[] buckets, Material[] allMats, string meshName, out Material[] matsOut)
        {
            var subCombines = new List<CombineInstance>();
            var matsList = new List<Material>();
            var tempMeshes = new List<Mesh>();

            for (int m = 0; m < buckets.Length; m++)
            {
                if (buckets[m].Count == 0) continue;
                var subMesh = new Mesh();
                subMesh.CombineMeshes(buckets[m].ToArray(), true, true);
                tempMeshes.Add(subMesh);
                subCombines.Add(new CombineInstance { mesh = subMesh, transform = Matrix4x4.identity });
                matsList.Add(allMats[m]);
            }

            var finalMesh = new Mesh { name = meshName };
            finalMesh.CombineMeshes(subCombines.ToArray(), false, false);
            for (int i = 0; i < tempMeshes.Count; i++)
                DestroyImmediate(tempMeshes[i]);

            matsOut = matsList.ToArray();
            return finalMesh;
        }

        private void EnsureDragonMeshesAndMats()
        {
            if (_dragonHeadMesh != null && _dragonSegMeshes != null) return;

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material scaleCrimson = MakeMat(urpLit, new Color(0.86f, 0.16f, 0.10f), new Color(0.95f, 0.18f, 0.05f), 0.55f, 0.62f);
            Material bellyGold = MakeMat(urpLit, new Color(1.0f, 0.80f, 0.22f), new Color(1.4f, 0.9f, 0.18f), 0.72f, 0.70f);
            Material maneFlame = MakeMat(urpLit, new Color(1.0f, 0.42f, 0.08f), new Color(2.6f, 0.9f, 0.12f), 0.1f, 0.4f);
            Material eyeBright = MakeMat(urpLit, new Color(1.0f, 0.96f, 0.35f), new Color(3.6f, 2.8f, 0.35f), 0f, 0.6f);
            Material[] allMats = { scaleCrimson, bellyGold, maneFlame, eyeBright };

            var tempCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Mesh unitCube = tempCube.GetComponent<MeshFilter>().sharedMesh;
            DestroyImmediate(tempCube);

            // 1. Gộp toàn bộ 19 khối Đầu Rồng (mõm, hàm, mắt, sừng hươu 2 nhánh, râu rồng, bờm lửa 6 hướng) thành 1 Mesh duy nhất!
            var headBuckets = new List<CombineInstance>[4]
            {
                new List<CombineInstance>(), new List<CombineInstance>(), new List<CombineInstance>(), new List<CombineInstance>()
            };
            AddDragonPartCube(headBuckets, 0, unitCube, new Vector3(0f, 0.1f, 0f), new Vector3(0.92f, 0.78f, 1.10f), Quaternion.identity);
            AddDragonPartCube(headBuckets, 0, unitCube, new Vector3(0f, 0.04f, 0.88f), new Vector3(0.68f, 0.42f, 0.88f), Quaternion.identity);
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(0f, -0.26f, 0.75f), new Vector3(0.56f, 0.20f, 0.78f), Quaternion.identity);
            AddDragonPartCube(headBuckets, 3, unitCube, new Vector3(-0.42f, 0.24f, 0.45f), new Vector3(0.16f, 0.16f, 0.18f), Quaternion.identity);
            AddDragonPartCube(headBuckets, 3, unitCube, new Vector3(0.42f, 0.24f, 0.45f), new Vector3(0.16f, 0.16f, 0.18f), Quaternion.identity);
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(-0.40f, 0.42f, 0.35f), new Vector3(0.24f, 0.10f, 0.45f), Quaternion.identity);
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(0.40f, 0.42f, 0.35f), new Vector3(0.24f, 0.10f, 0.45f), Quaternion.identity);
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(-0.32f, 0.72f, -0.28f), new Vector3(0.14f, 0.78f, 0.14f), Quaternion.Euler(-38f, 0f, 18f));
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(-0.54f, 0.96f, -0.58f), new Vector3(0.10f, 0.50f, 0.10f), Quaternion.Euler(-20f, 0f, 40f));
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(0.32f, 0.72f, -0.28f), new Vector3(0.14f, 0.78f, 0.14f), Quaternion.Euler(-38f, 0f, -18f));
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(0.54f, 0.96f, -0.58f), new Vector3(0.10f, 0.50f, 0.10f), Quaternion.Euler(-20f, 0f, -40f));
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(-0.62f, -0.08f, 0.95f), new Vector3(0.85f, 0.08f, 0.08f), Quaternion.Euler(0f, 35f, -14f));
            AddDragonPartCube(headBuckets, 1, unitCube, new Vector3(0.62f, -0.08f, 0.95f), new Vector3(0.85f, 0.08f, 0.08f), Quaternion.Euler(0f, -35f, 14f));
            for (int m = 0; m < 6; m++)
            {
                float a = m * 60f * Mathf.Deg2Rad;
                AddDragonPartCube(headBuckets, 2, unitCube,
                    new Vector3(Mathf.Cos(a) * 0.56f, Mathf.Sin(a) * 0.52f, -0.58f),
                    new Vector3(0.26f, 0.26f, 0.65f),
                    Quaternion.Euler(Mathf.Sin(a) * 20f, -Mathf.Cos(a) * 20f, 0f));
            }
            _dragonHeadMesh = BuildCombinedMultiSubmesh(headBuckets, allMats, "CombinedDragonHeadMesh", out _dragonHeadMats);

            // 2. Gộp từng đốt thân (0..9) thành 1 Mesh mỗi đốt (từ 58 GameObject xuống còn 11 GameObject/Rồng!)
            const int segCount = 10;
            _dragonSegMeshes = new Mesh[segCount];
            _dragonSegMats = new Material[segCount][];
            for (int i = 0; i < segCount; i++)
            {
                float t = i / (float)(segCount - 1);
                float segSize = Mathf.Lerp(0.88f, 0.28f, t);
                var segBuckets = new List<CombineInstance>[4]
                {
                    new List<CombineInstance>(), new List<CombineInstance>(), new List<CombineInstance>(), new List<CombineInstance>()
                };

                AddDragonPartCube(segBuckets, 0, unitCube, Vector3.zero, new Vector3(segSize, segSize * 0.92f, 0.98f), Quaternion.identity);
                AddDragonPartCube(segBuckets, 1, unitCube, new Vector3(0f, -segSize * 0.42f, 0f), new Vector3(segSize * 0.72f, segSize * 0.22f, 0.94f), Quaternion.identity);
                AddDragonPartCube(segBuckets, 2, unitCube, new Vector3(0f, segSize * 0.62f, 0f), new Vector3(0.12f, segSize * 0.55f, 0.55f), Quaternion.identity);

                if (i == 1 || i == 5)
                {
                    AddDragonPartCube(segBuckets, 0, unitCube, new Vector3(-segSize * 0.68f, -segSize * 0.45f, 0f), new Vector3(0.24f, 0.65f, 0.24f), Quaternion.identity);
                    AddDragonPartCube(segBuckets, 1, unitCube, new Vector3(-segSize * 0.68f, -segSize * 0.80f, 0.14f), new Vector3(0.32f, 0.16f, 0.36f), Quaternion.identity);
                    AddDragonPartCube(segBuckets, 0, unitCube, new Vector3(segSize * 0.68f, -segSize * 0.45f, 0f), new Vector3(0.24f, 0.65f, 0.24f), Quaternion.identity);
                    AddDragonPartCube(segBuckets, 1, unitCube, new Vector3(segSize * 0.68f, -segSize * 0.80f, 0.14f), new Vector3(0.32f, 0.16f, 0.36f), Quaternion.identity);
                }

                if (i == segCount - 1)
                    AddDragonPartCube(segBuckets, 2, unitCube, new Vector3(0f, 0.08f, -0.75f), new Vector3(0.55f, 0.55f, 1.25f), Quaternion.identity);

                _dragonSegMeshes[i] = BuildCombinedMultiSubmesh(segBuckets, allMats, $"CombinedDragonSegMesh_{i}", out _dragonSegMats[i]);
            }
        }

        private PooledDragon AcquireEasternDragon(string name, Vector3 pos, Quaternion rot, float scale, bool withRichVfx)
        {
            EnsureDragonMeshesAndMats();

            PooledDragon pd = null;
            while (_dragonPool.Count > 0 && (pd == null || pd.Root == null))
                pd = _dragonPool.Pop();

            if (pd == null || pd.Root == null)
            {
                var root = new GameObject(name);
                var headGo = new GameObject("EasternDragonHead");
                headGo.transform.SetParent(root.transform, false);
                headGo.transform.localPosition = new Vector3(0f, 0.35f, 2.2f);
                headGo.AddComponent<MeshFilter>().sharedMesh = _dragonHeadMesh;
                var hmr = headGo.AddComponent<MeshRenderer>();
                hmr.sharedMaterials = _dragonHeadMats;
                hmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                const int segCount = 10;
                var segs = new Transform[segCount];
                for (int i = 0; i < segCount; i++)
                {
                    float t = i / (float)(segCount - 1);
                    var segGo = new GameObject($"DragonSeg_{i}");
                    segGo.transform.SetParent(root.transform, false);
                    segGo.transform.localPosition = new Vector3(0f, 0.15f - t * 0.15f, 1.3f - i * 0.85f);
                    segGo.AddComponent<MeshFilter>().sharedMesh = _dragonSegMeshes[i];
                    var smr = segGo.AddComponent<MeshRenderer>();
                    smr.sharedMaterials = _dragonSegMats[i];
                    smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    segs[i] = segGo.transform;
                }

                pd = new PooledDragon { Root = root, Segments = segs };
            }

            pd.Root.name = name;
            pd.Root.transform.position = pos;
            pd.Root.transform.rotation = rot;
            pd.Root.transform.localScale = Vector3.one * scale;
            pd.Root.SetActive(true);

            // Reset lại vị trí ban đầu của từng đốt thân trước khi uốn sóng
            for (int i = 0; i < pd.Segments.Length; i++)
            {
                float t = i / (float)(pd.Segments.Length - 1);
                pd.Segments[i].localPosition = new Vector3(0f, 0.15f - t * 0.15f, 1.3f - i * 0.85f);
                pd.Segments[i].localRotation = Quaternion.identity;
            }

            if (withRichVfx)
            {
                if (_activeAuraLights < MaxActiveAuraLights)
                {
                    if (pd.AuraLight == null)
                    {
                        var lGo = new GameObject("DragonAuraLight");
                        lGo.transform.SetParent(pd.Root.transform, false);
                        var l = lGo.AddComponent<Light>();
                        l.type = LightType.Point;
                        l.color = new Color(1.0f, 0.58f, 0.18f);
                        l.range = 18f;
                        l.intensity = 24f;
                        l.shadows = LightShadows.None;
                        pd.AuraLight = l;
                    }
                    pd.AuraLight.enabled = true;
                    pd.LightActive = true;
                    _activeAuraLights++;
                }
                else if (pd.AuraLight != null)
                {
                    pd.AuraLight.enabled = false;
                }

                if (_activeTrailSystems < MaxActiveTrailSystems)
                {
                    if (pd.TrailPs == null)
                        pd.TrailPs = CreatePooledTrailEmbers(pd.Root.transform, new Color(1.0f, 0.45f, 0.10f), new Color(1.0f, 0.85f, 0.28f), 2.2f);
                    if (pd.TrailPs != null)
                    {
                        pd.TrailPs.gameObject.SetActive(true);
                        pd.TrailPs.Clear();
                        pd.TrailPs.Play();
                        pd.TrailActive = true;
                        _activeTrailSystems++;
                    }
                }
                else if (pd.TrailPs != null)
                {
                    pd.TrailPs.gameObject.SetActive(false);
                }
            }
            else
            {
                if (pd.AuraLight != null) pd.AuraLight.enabled = false;
                if (pd.TrailPs != null) pd.TrailPs.gameObject.SetActive(false);
            }

            return pd;
        }

        private void ReleaseEasternDragon(PooledDragon pd)
        {
            if (pd == null) return;

            if (pd.LightActive)
            {
                pd.LightActive = false;
                _activeAuraLights = Mathf.Max(0, _activeAuraLights - 1);
            }
            if (pd.AuraLight != null) pd.AuraLight.enabled = false;

            if (pd.TrailActive)
            {
                pd.TrailActive = false;
                _activeTrailSystems = Mathf.Max(0, _activeTrailSystems - 1);
            }
            if (pd.TrailPs != null)
            {
                pd.TrailPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                pd.TrailPs.gameObject.SetActive(false);
            }

            if (pd.Root == null) return;

            if (_dragonPool.Count < 32)
            {
                pd.Root.SetActive(false);
                _dragonPool.Push(pd);
            }
            else
            {
                Destroy(pd.Root);
            }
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
            if (_activeAuraLights >= MaxActiveAuraLights) return;
            _activeAuraLights++;

            var go = new GameObject("SkillAuraLight");
            go.transform.SetParent(parent, false);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            go.AddComponent<BudgetToken>().CountLight = true;
        }

        private ParticleSystem CreatePooledTrailEmbers(Transform parent, Color colA, Color colB, float radius)
        {
            var go = new GameObject("SkillTrailVFX");
            go.transform.SetParent(parent, false);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.90f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.40f);
            main.maxParticles = 45;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(colA, colB);

            var emission = ps.emission;
            emission.rateOverTime = 24f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            psr.receiveShadows = false;
            if (_sharedEmberParticleMat == null)
            {
                Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                _sharedEmberParticleMat = MakeTransparentMat(pShader, Color.white);
            }
            psr.sharedMaterial = _sharedEmberParticleMat;
            return ps;
        }

        private void AddTrailEmbers(Transform parent, Color colA, Color colB, float radius)
        {
            if (_activeTrailSystems >= MaxActiveTrailSystems) return;
            _activeTrailSystems++;

            var ps = CreatePooledTrailEmbers(parent, colA, colB, radius);
            if (ps != null)
                ps.gameObject.AddComponent<BudgetToken>().CountTrail = true;
        }

        private IEnumerator JudgementCutDashRoutine()
        {
            _isBusyInSkill = true;
            Vector3 dashStart = transform.position;
            Vector3 dashDir = transform.forward;
            dashDir.y = 0f;
            if (dashDir.sqrMagnitude < 0.001f) dashDir = Vector3.forward;
            dashDir.Normalize();

            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-35f, 45f, 15f);
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Euler(16f, -20f, 0f);
            if (_headPivot != null) _headPivot.localRotation = Quaternion.Euler(-6f, 12f, 0f);

            const float dashDur = 0.13f;
            const float maxDashDist = 13f;
            float t = 0f;
            float moved = 0f;

            while (t < dashDur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / dashDur);
                float targetMoved = Mathf.Lerp(0f, maxDashDist, 1f - (1f - r) * (1f - r));
                float delta = Mathf.Max(0f, targetMoved - moved);
                moved = targetMoved;

                Vector3 pos = transform.position;
                int subSteps = Mathf.Max(1, Mathf.CeilToInt(delta / 0.45f));
                Vector3 step = dashDir * (delta / subSteps);
                for (int s = 0; s < subSteps; s++)
                {
                    if (Mathf.Abs(step.x) > 0.0001f && CanMoveHorizontal(pos, new Vector3(Mathf.Sign(step.x), 0f, 0f), Mathf.Abs(step.x)))
                        pos.x += step.x;
                    if (Mathf.Abs(step.z) > 0.0001f && CanMoveHorizontal(pos, new Vector3(0f, 0f, Mathf.Sign(step.z)), Mathf.Abs(step.z)))
                        pos.z += step.z;
                }

                if (_isGrounded && TryRaycastGround(pos.x, pos.y + 1.8f, pos.z, 4.5f, out RaycastHit gHit))
                    pos.y = gHit.point.y;
                if (ProceduralSkyIslandMap.ActiveInstance != null &&
                    ProceduralSkyIslandMap.ActiveInstance.TryGetSafeFloorY(pos.x, pos.y, pos.z, out float safeY))
                {
                    pos.y = safeY;
                }
                transform.position = pos;
                yield return null;
            }

            Vector3 dashEnd = transform.position;
            if (_bladeMaster == null)
                _bladeMaster = GetComponent<BladeMasterController>() ?? gameObject.AddComponent<BladeMasterController>();
            _bladeMaster.ExecuteJudgementCut(dashStart, dashEnd, dashDir, TriggerCameraShake);

            _statusBannerText = "THỨ NGUYÊN TRẢM!";
            _statusBannerTimer = 1.4f;

            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            if (_headPivot != null) _headPivot.localRotation = Quaternion.identity;
            _isBusyInSkill = false;
        }

        private IEnumerator VanKiemAimAndCastRoutine()
        {
            _isBusyInSkill = true;
            _isChannelingVanKiem = true;
            _vanKiemChargeTime = 0f;

            if (_bladeMaster == null)
                _bladeMaster = GetComponent<BladeMasterController>() ?? gameObject.AddComponent<BladeMasterController>();

            Vector3 aimPos = transform.position + transform.forward * 8f;
            if (Physics.Raycast(aimPos + Vector3.up * 20f, Vector3.down, out RaycastHit initHit, 50f))
                aimPos = initHit.point;

            _vanKiemTargetZone = _bladeMaster.BuildSwordTargetZone(aimPos, 6.2f);
            yield return null;

            while (true)
            {
                var kb = Keyboard.current;
                bool holdingK = (kb != null && kb.kKey.isPressed) || _isSkillBtnHeld;
                if (!holdingK && _vanKiemChargeTime >= 0.16f) break;
                if (_vanKiemChargeTime >= 2.5f) break;

                _vanKiemChargeTime += Time.deltaTime;

                if (_rightArmPivot != null)
                    _rightArmPivot.localRotation = Quaternion.Slerp(_rightArmPivot.localRotation, Quaternion.Euler(-140f, 0f, 15f), 12f * Time.deltaTime);

                float h = _joystickInput.x + _skillAimInput.x;
                float v = _joystickInput.y + _skillAimInput.y;
                if (kb != null)
                {
                    if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                    if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                    if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                    if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
                }
                Vector2 aimStick = new Vector2(h, v);
                if (aimStick.sqrMagnitude > 1f) aimStick.Normalize();

                Vector3 camFwd = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
                Vector3 camRight = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;
                Vector3 aimMove = camFwd * aimStick.y + camRight * aimStick.x;
                if (aimMove.sqrMagnitude > 0.001f)
                {
                    aimMove.Normalize();
                    aimPos += aimMove * 24f * Time.deltaTime;
                }

                Vector3 toAim = aimPos - transform.position;
                toAim.y = 0f;
                if (toAim.magnitude > 26f)
                    aimPos = transform.position + toAim.normalized * 26f;

                if (Physics.Raycast(aimPos + Vector3.up * 20f, Vector3.down, out RaycastHit aimHit, 50f))
                    aimPos = aimHit.point;

                if (toAim.sqrMagnitude > 0.05f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toAim.normalized), 12f * Time.deltaTime);

                if (_vanKiemTargetZone != null)
                {
                    _vanKiemTargetZone.transform.position = aimPos + Vector3.up * 0.14f;
                    _vanKiemTargetZone.transform.Rotate(0f, 65f * Time.deltaTime, 0f);
                }

                yield return null;
            }

            if (_stats != null) _stats.TrySpendEnergy(25f);
            if (_vanKiemTargetZone != null)
            {
                Destroy(_vanKiemTargetZone);
                _vanKiemTargetZone = null;
            }
            _isChannelingVanKiem = false;

            // Chỉ kiếm quyết phóng 1 thanh Phi Kiếm từ sau lưng lên trời mở ấn (0.22s)
            _bladeMaster.LaunchSkyTossSword(aimPos + Vector3.up * 9.0f);
            float tossT = 0f;
            while (tossT < 0.22f)
            {
                tossT += Time.deltaTime;
                float r = Mathf.Clamp01(tossT / 0.22f);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Slerp(Quaternion.Euler(-45f, 0f, 0f), Quaternion.Euler(-168f, 0f, 15f), r);
                if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(-14f, -10f, 0f), r);
                if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(-24f, 0f, 0f), r);
                yield return null;
            }

            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.identity;
            if (_upperBodyPivot != null) _upperBodyPivot.localRotation = Quaternion.identity;
            if (_headPivot != null) _headPivot.localRotation = Quaternion.identity;
            _isBusyInSkill = false;
            _vanKiemAimCoroutine = null;

            _bladeMaster.LaunchVanKiemQuyTong2(aimPos, TriggerCameraShake);
            _statusBannerText = "VẠN KIẾM QUY TÔNG — CỰ KIẾM GIÁNG THẾ!";
            _statusBannerTimer = 2.0f;
        }

        private int DamageEnemiesInRadius(Vector3 center, float radius, float damage, float burnDuration = 0f, float burnDps = 0f, int swordMarkStacks = 0, float stunDuration = 0f)
        {
            var enemies = ProceduralEnemy.ActiveEnemies;
            int hitCount = 0;
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                var e = enemies[i];
                if (e == null || e.IsDead) continue;
                Vector3 diff = e.transform.position - center;
                diff.y = 0f;
                float effR = radius + (e.IsBoss ? e.HitRadius : 0f);
                if (diff.sqrMagnitude <= effR * effR)
                {
                    e.TakeDamage(damage);
                    hitCount++;
                    if (burnDuration > 0f && burnDps > 0f && !e.IsDead)
                        e.ApplyBurn(burnDuration, burnDps);
                    if (swordMarkStacks > 0 && !e.IsDead)
                        e.ApplySwordMark(4.0f, 9f, swordMarkStacks);
                    if (stunDuration > 0f && !e.IsDead)
                        e.ApplyStun(stunDuration);
                }
            }
            return hitCount;
        }

        private int _bossTeleportIndex;

        public void TeleportToDragonBossArena()
        {
            var positions = EnemyCampSpawner.AllBossArenaPositions;
            var names = EnemyCampSpawner.AllBossDisplayNames;
            int idx = _bossTeleportIndex % positions.Length;
            _bossTeleportIndex = (idx + 1) % positions.Length;

            Vector3 arenaCenter = positions[idx];
            float offsetZ = (idx == 0) ? -18f : -13f;
            Vector3 dest = arenaCenter + new Vector3(0f, 4f, offsetZ);
            if (Physics.Raycast(new Vector3(dest.x, dest.y + 24f, dest.z), Vector3.down, out RaycastHit hit, 60f))
                dest.y = hit.point.y + 0.08f;

            transform.position = dest;
            _verticalVelocity = 0f;
            _isGrounded = true;
            _jumpCount = 0;
            _skyWalkKickTimer = 0f;

            Vector3 lookBoss = arenaCenter - dest;
            lookBoss.y = 0f;
            if (lookBoss.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(lookBoss.normalized);
                _camYaw = transform.eulerAngles.y;
                _camPitch = 20f;
            }

            if (_stats != null)
            {
                _stats.Heal(_stats.maxHp);
                _stats.GainEnergy(100f);
            }

            _statusBannerText = $"BOSS {idx + 1}/{positions.Length}: {names[idx]}!";
            _statusBannerTimer = 2.4f;
        }

        private void SpawnThreeGuardianDragons(float duration, Vector3? aimDir = null)
        {
            ClearOrbitDragons();
            _dragonUltTimer = duration;
            _guardianFireIndex = 0;
            for (int i = 0; i < 3; i++)
            {
                var pd = AcquireEasternDragon($"GuardianEasternDragon_{i}",
                    transform.position + Vector3.up * 3f, transform.rotation, 0.54f, false);
                _guardianDragons.Add(new GuardianDragonAgent
                {
                    Pooled = pd,
                    Root = pd != null ? pd.Root : null,
                    Segments = pd != null ? pd.Segments : null,
                    AttackCooldown = i * 0.35f // Xoay vòng tấn công lệch nhịp cho đẹp mắt
                });
            }

            Vector3 rawDir = (aimDir.HasValue && aimDir.Value.sqrMagnitude > 0.001f) ? aimDir.Value : transform.forward;
            Vector3 castDir = new Vector3(rawDir.x, 0f, rawDir.z);
            if (castDir.sqrMagnitude < 0.001f) castDir = new Vector3(transform.forward.x, 0f, transform.forward.z);
            castDir = castDir.sqrMagnitude > 0.001f ? castDir.normalized : Vector3.forward;

            var ultVolleyHits = new HashSet<ProceduralEnemy>();
            float[] angles = { -12f, 0f, 12f };
            Vector3 launchOrigin = transform.position + castDir * 1.4f + Vector3.up * 1.55f;
            var vfx = EnsureClassVfx();
            for (int i = 0; i < angles.Length; i++)
            {
                Vector3 fanDir = Quaternion.AngleAxis(angles[i], Vector3.up) * castDir;
                vfx.LaunchDragonFireball(launchOrigin, fanDir, 25f, 22f, 3.2f, 38f, 3.5f, 12f, 0.92f, null, ultVolleyHits, 14f, TriggerCameraShake);
            }

            TriggerCameraShake(0.18f, 0.24f);
            _dragonBarrageCooldown = 0f;
            _statusBannerText = "PHÁO ĐÀI 3 RỒNG! KÉO NÚT [L] CHỌN TÂM BẮN NỔ KINH HỒN!";
            _statusBannerTimer = 2.4f;
        }

        private void UpdateOrbitDragons()
        {
            if (_dragonBarrageCooldown > 0f)
                _dragonBarrageCooldown = Mathf.Max(0f, _dragonBarrageCooldown - Time.deltaTime);

            if (_guardianDragons.Count == 0)
            {
                HideDragonBarrageReticle();
                return;
            }
            if (_isDragonBarrageLaunching)
                return;

            _dragonUltTimer -= Time.deltaTime;
            if (_dragonUltTimer <= 0f)
            {
                ClearOrbitDragons();
                return;
            }

            // Cập nhật Vòng Chọn Tâm Bắn Súng khi kéo nút [L] (Mobile/Chuột) hoặc đang bật ngắm phím [L] trên PC
            bool draggingUlt = currentClass == HeroClass.LongToc && (_ultTouchId != -1 || _isDraggingUltMouse);
            if (draggingUlt && _dragonBarrageCooldown <= 0f)
            {
                UpdateDragonBarrageReticleFromStick(_ultAimInput);
            }
            else if (_isAimingDragonBarrage && currentClass == HeroClass.LongToc)
            {
                UpdateDragonBarrageReticleKeyboard();
            }
            else if (!draggingUlt && !_isAimingDragonBarrage && _dragonBarrageReticle != null)
            {
                HideDragonBarrageReticle();
            }

            bool aimingNow = _dragonBarrageReticle != null && _dragonBarrageReticle.activeSelf;

            // Quét mục tiêu tầm xa 28m cho Pháo Đài 3 Rồng tự động bắn yểm trợ
            var allEnemies = ProceduralEnemy.ActiveEnemies;
            ProceduralEnemy autoTarget = null;
            float bestDistSq = 28f * 28f;
            for (int ei = 0; ei < allEnemies.Count; ei++)
            {
                var e = allEnemies[ei];
                if (e == null || e.IsDead) continue;
                float dSq = (e.transform.position - transform.position).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    autoTarget = e;
                }
            }

            // Đội hình cánh cung Pháo Đài Rồng trên 2 vai & đỉnh đầu người chơi (không lao vào cắn cận chiến nữa!)
            Vector3[] formationOffsets =
            {
                new Vector3(-3.0f, 3.2f, -1.2f),
                new Vector3( 0.0f, 4.4f, -2.0f),
                new Vector3( 3.0f, 3.2f, -1.2f)
            };

            var vfx = EnsureClassVfx();
            for (int i = 0; i < _guardianDragons.Count; i++)
            {
                var gd = _guardianDragons[i];
                if (gd.Root == null) continue;

                if (gd.AttackCooldown > 0f) gd.AttackCooldown -= Time.deltaTime;

                Vector3 localOff = formationOffsets[i % formationOffsets.Length];
                localOff.y += Mathf.Sin(Time.time * 3.4f + i * 2.1f) * 0.38f;
                Vector3 desiredPos = transform.TransformPoint(localOff);

                gd.Root.transform.position = Vector3.Lerp(gd.Root.transform.position, desiredPos, 11f * Time.deltaTime);

                // Xoay đầu Rồng hướng thẳng về Tâm Ngắm (nếu đang ngắm bắn) hoặc Mục Tiêu tầm xa / Hướng nhìn
                Vector3 lookTarget = aimingNow
                    ? (_dragonBarrageAimPos + Vector3.up * 1.0f)
                    : (autoTarget != null ? autoTarget.transform.position + Vector3.up * (autoTarget.IsBoss ? 2.6f : 1.2f) : (transform.position + transform.forward * 18f + Vector3.up * 2.5f));

                Vector3 lookDir = lookTarget - gd.Root.transform.position;
                if (lookDir.sqrMagnitude > 0.001f)
                    gd.Root.transform.rotation = Quaternion.Slerp(gd.Root.transform.rotation, Quaternion.LookRotation(lookDir.normalized), 14f * Time.deltaTime);
                AnimateEasternDragon(gd.Segments, aimingNow ? 14f : 8.5f, aimingNow ? 0.42f : 0.30f);

                // Tự động khai hỏa Long Hỏa Cầu dẫn đường tầm xa 28m luân phiên giữa 3 con Rồng!
                if (!aimingNow && autoTarget != null && gd.AttackCooldown <= 0f)
                {
                    gd.AttackCooldown = 1.15f + i * 0.12f;
                    Vector3 muzzle = gd.Root.transform.position + gd.Root.transform.forward * 1.1f;
                    Vector3 fireDir = (autoTarget.transform.position + Vector3.up * (autoTarget.IsBoss ? 2.4f : 1.1f) - muzzle).normalized;
                    vfx.LaunchDragonFireball(muzzle, fireDir, 30f, 30f, 3.0f, 34f, 3.0f, 11f, 0.85f, autoTarget, null, 0f, TriggerCameraShake);
                }
            }
        }

        private void ClearOrbitDragons()
        {
            _isDragonBarrageLaunching = false;
            HideDragonBarrageReticle();
            for (int i = 0; i < _guardianDragons.Count; i++)
            {
                var gd = _guardianDragons[i];
                if (gd == null) continue;
                if (gd.Pooled != null)
                    ReleaseEasternDragon(gd.Pooled);
                else if (gd.Root != null)
                    Destroy(gd.Root);
            }
            _guardianDragons.Clear();
        }

        private Vector3 ComputeDragonBarrageDefaultTarget(Vector3 aimDir)
        {
            Vector3 flat = new Vector3(aimDir.x, 0f, aimDir.z);
            if (flat.sqrMagnitude < 0.001f) flat = transform.forward;
            flat.Normalize();
            Vector3 pt = transform.position + flat * 24f;
            if (Physics.Raycast(pt + Vector3.up * 28f, Vector3.down, out RaycastHit hit, 70f))
                pt = hit.point;
            return pt;
        }

        private void EnsureDragonBarrageReticle()
        {
            if (_dragonBarrageReticle != null) return;

            var root = new GameObject("__DragonBarrageReticle");
            // Vòng ngoài màu Cam: Phạm vi ảnh hưởng sóng xung kích (bán kính 13m)
            var outer = CreateEmissivePrimitive(PrimitiveType.Cylinder, "OuterShockRing", Vector3.zero,
                new Vector3(26f, 0.06f, 26f), new Color(1.0f, 0.48f, 0.08f, 0.45f), new Color(1.8f, 0.65f, 0.08f));
            outer.transform.SetParent(root.transform, false);

            // Vòng trong màu Đỏ Rực: Tâm nổ trực diện sát thương siêu to (bán kính 5m)
            var inner = CreateEmissivePrimitive(PrimitiveType.Cylinder, "InnerDirectCore", new Vector3(0f, 0.05f, 0f),
                new Vector3(10f, 0.09f, 10f), new Color(1.0f, 0.10f, 0.06f, 0.78f), new Color(3.4f, 0.25f, 0.10f));
            inner.transform.SetParent(root.transform, false);

            // Dấu chữ thập tâm ngắm bắn súng (+ màu Vàng Rực)
            var crossA = CreateEmissivePrimitive(PrimitiveType.Cube, "CrosshairA", new Vector3(0f, 0.14f, 0f),
                new Vector3(0.45f, 0.12f, 12.0f), new Color(1.0f, 0.94f, 0.22f), new Color(3.8f, 3.0f, 0.35f));
            crossA.transform.SetParent(root.transform, false);
            var crossB = CreateEmissivePrimitive(PrimitiveType.Cube, "CrosshairB", new Vector3(0f, 0.14f, 0f),
                new Vector3(12.0f, 0.12f, 0.45f), new Color(1.0f, 0.94f, 0.22f), new Color(3.8f, 3.0f, 0.35f));
            crossB.transform.SetParent(root.transform, false);

            // Cột tia laser định vị từ trên trời chiếu xuống tâm ngắm
            var beam = CreateEmissivePrimitive(PrimitiveType.Cylinder, "TargetBeacon", new Vector3(0f, 9f, 0f),
                new Vector3(0.35f, 18f, 0.35f), new Color(1.0f, 0.35f, 0.12f), new Color(3.6f, 0.9f, 0.15f));
            beam.transform.SetParent(root.transform, false);

            _dragonBarrageReticle = root;
        }

        private void HideDragonBarrageReticle()
        {
            _isAimingDragonBarrage = false;
            if (_dragonBarrageReticle != null)
            {
                Destroy(_dragonBarrageReticle);
                _dragonBarrageReticle = null;
            }
        }

        private void BeginKeyboardDragonBarrageAim()
        {
            _isAimingDragonBarrage = true;
            _dragonBarrageAimPos = ComputeDragonBarrageDefaultTarget(transform.forward);
            EnsureDragonBarrageReticle();
            _dragonBarrageReticle.transform.position = _dragonBarrageAimPos + Vector3.up * 0.12f;
            _statusBannerText = "CHỌN TÂM PHÁO 3 RỒNG (WASD/Cam chọn tâm, bấm [L] để BẮN!)";
            _statusBannerTimer = 2.0f;
        }

        private void UpdateDragonBarrageReticleFromStick(Vector2 stick)
        {
            EnsureDragonBarrageReticle();
            Vector3 camFwd = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
            Vector3 camRight = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;

            Vector3 target;
            if (stick.sqrMagnitude >= 0.02f)
            {
                float mag = Mathf.Clamp01(stick.magnitude);
                Vector3 dir = (camFwd * stick.y + camRight * stick.x).normalized;
                float dist = Mathf.Lerp(8f, 55f, mag);
                target = transform.position + dir * dist;
                FaceDirectionImmediate(dir);
            }
            else
            {
                target = transform.position + transform.forward * 22f;
            }

            if (Physics.Raycast(target + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 75f))
                target = hit.point;

            _dragonBarrageAimPos = target;
            _dragonBarrageReticle.transform.position = target + Vector3.up * 0.14f;
            _dragonBarrageReticle.transform.Rotate(0f, 85f * Time.deltaTime, 0f, Space.Self);
        }

        private void UpdateDragonBarrageReticleKeyboard()
        {
            EnsureDragonBarrageReticle();
            Vector3 camFwd = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward;
            Vector3 camRight = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;

            var kb = Keyboard.current;
            float h = 0f, v = 0f;
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
            }
            Vector3 move = camFwd * v + camRight * h;
            if (move.sqrMagnitude > 0.001f)
                _dragonBarrageAimPos += move.normalized * 36f * Time.deltaTime;
            else
                _dragonBarrageAimPos = Vector3.Lerp(_dragonBarrageAimPos, transform.position + camFwd * 24f, 4f * Time.deltaTime);

            Vector3 toAim = _dragonBarrageAimPos - transform.position;
            toAim.y = 0f;
            if (toAim.magnitude > 55f) _dragonBarrageAimPos = transform.position + toAim.normalized * 55f;
            if (Physics.Raycast(_dragonBarrageAimPos + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 75f))
                _dragonBarrageAimPos = hit.point;

            if (toAim.sqrMagnitude > 0.05f)
                FaceDirectionImmediate(toAim.normalized);

            _dragonBarrageReticle.transform.position = _dragonBarrageAimPos + Vector3.up * 0.14f;
            _dragonBarrageReticle.transform.Rotate(0f, 85f * Time.deltaTime, 0f, Space.Self);
        }

        private void FireDragonBarrageAtCurrentReticle()
        {
            Vector3 firePos = _dragonBarrageAimPos;
            HideDragonBarrageReticle();
            StartCoroutine(CataclysmicDragonBarrageRoutine(firePos));
        }

        /// <summary>
        /// TAM LONG KHÔNG KÍCH -> VỤ NỔ KINH HỒN:
        /// 3 con Rồng bay vút lên bầu trời, nhả 3 Đại Long Hỏa Cầu hội tụ đúng tâm ngắm (tầm xa 55m) rồi biến mất luôn!
        /// - Ăn TRỰC DIỆN (r <= 5m): 260 DAME (100% Chí Mạng) + Choáng 1.0s + Cháy mạnh!
        /// - Ảnh hưởng từ vụ nổ (5m < r <= 13m): 85..145 DAME lan theo khoảng cách + Thiêu đốt!
        /// </summary>
        private IEnumerator CataclysmicDragonBarrageRoutine(Vector3 targetPos)
        {
            if (_isDragonBarrageLaunching) yield break;
            _isDragonBarrageLaunching = true;
            _dragonBarrageCooldown = 1.5f;

            Vector3 toTarget = targetPos - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.05f)
                FaceDirectionImmediate(toTarget.normalized);

            _statusBannerText = "TAM LONG THĂNG THIÊN — VỤ NỔ KINH HỒN!";
            _statusBannerTimer = 2.2f;

            // === PHA 1: Cả 3 con Rồng bay vút lên tầm cao vừa đủ trọn khung hình camera (+8m) xếp hình tam giác hướng đầu xuống tâm ngắm ===
            int count = _guardianDragons.Count;
            Vector3[] ascendStarts = new Vector3[count];
            Vector3[] skySpots = new Vector3[count];
            Vector3 skyCenter = Vector3.Lerp(transform.position, targetPos, 0.24f) + Vector3.up * 8.0f;
            for (int i = 0; i < count; i++)
            {
                ascendStarts[i] = (_guardianDragons[i].Root != null)
                    ? _guardianDragons[i].Root.transform.position
                    : (transform.position + Vector3.up * 3.5f);
                float ang = i * 120f * Mathf.Deg2Rad;
                skySpots[i] = skyCenter + new Vector3(Mathf.Cos(ang) * 4.2f, (i == 1 ? 1.4f : 0f), Mathf.Sin(ang) * 4.2f);
            }

            float ascendDur = 0.42f;
            float at = 0f;
            while (at < ascendDur)
            {
                at += Time.deltaTime;
                float r = Mathf.Clamp01(at / ascendDur);
                float ease = 1f - (1f - r) * (1f - r);
                for (int i = 0; i < count; i++)
                {
                    if (i >= _guardianDragons.Count || _guardianDragons[i].Root == null) continue;
                    var gd = _guardianDragons[i];
                    Vector3 cur = Vector3.Lerp(ascendStarts[i], skySpots[i], ease);
                    gd.Root.transform.position = cur;

                    // Giai đoạn đầu vút lên, nửa sau chĩa thẳng đầu về tâm ngắm để thấy rõ tư thế nhả chiêu!
                    Vector3 lookPt = r < 0.45f ? (skySpots[i] + Vector3.up * 3.5f) : (targetPos + Vector3.up * 0.8f);
                    Vector3 dir = lookPt - cur;
                    if (dir.sqrMagnitude > 0.001f)
                        gd.Root.transform.rotation = Quaternion.Slerp(gd.Root.transform.rotation, Quaternion.LookRotation(dir.normalized), 18f * Time.deltaTime);
                    AnimateEasternDragon(gd.Segments, 16f, 0.46f);
                }
                yield return null;
            }

            // Dừng nhẹ 0.16s trên tầm cao cho người chơi thấy rõ cả 3 con Rồng tụ lửa trước miệng rồi nhả chiêu!
            int orbCount = Mathf.Max(1, count);
            GameObject[] orbs = new GameObject[orbCount];
            Vector3[] starts = new Vector3[orbCount];
            for (int i = 0; i < orbCount; i++)
            {
                Vector3 sPos = (i < _guardianDragons.Count && _guardianDragons[i].Root != null)
                    ? _guardianDragons[i].Root.transform.position + _guardianDragons[i].Root.transform.forward * 1.4f
                    : (skyCenter + Vector3.up * 1.2f);
                starts[i] = sPos;
                orbs[i] = CreateEmissivePrimitive(PrimitiveType.Sphere, $"CataclysmOrb_{i}", sPos,
                    Vector3.one * 0.75f, new Color(1.0f, 0.44f, 0.08f), new Color(4.5f, 1.6f, 0.20f));
            }

            float chargeT = 0f;
            while (chargeT < 0.18f)
            {
                chargeT += Time.deltaTime;
                float cr = chargeT / 0.18f;
                for (int i = 0; i < orbCount; i++)
                {
                    if (i < _guardianDragons.Count && _guardianDragons[i].Root != null)
                    {
                        var gd = _guardianDragons[i];
                        Vector3 aimDir = (targetPos + Vector3.up * 0.8f - gd.Root.transform.position).normalized;
                        gd.Root.transform.rotation = Quaternion.Slerp(gd.Root.transform.rotation, Quaternion.LookRotation(aimDir), 22f * Time.deltaTime);
                        AnimateEasternDragon(gd.Segments, 20f, 0.50f);
                        starts[i] = gd.Root.transform.position + gd.Root.transform.forward * 1.4f;
                        if (orbs[i] != null)
                        {
                            orbs[i].transform.position = starts[i];
                            orbs[i].transform.localScale = Vector3.one * Mathf.Lerp(0.75f, 1.75f, cr);
                        }
                    }
                }
                yield return null;
            }

            for (int i = 0; i < orbCount; i++)
                SpawnFlashVFX(starts[i], new Color(1.0f, 0.72f, 0.18f), 3.6f);

            float travelDur = Mathf.Clamp(Vector3.Distance(skyCenter, targetPos) / 56f, 0.28f, 0.62f);
            float t = 0f;
            while (t < travelDur)
            {
                t += Time.deltaTime;
                float r = Mathf.Clamp01(t / travelDur);
                float ease = r * r;
                for (int i = 0; i < orbs.Length; i++)
                {
                    if (orbs[i] == null) continue;
                    orbs[i].transform.position = Vector3.Lerp(starts[i], targetPos + Vector3.up * 0.8f, ease);
                    orbs[i].transform.localScale = Vector3.one * Mathf.Lerp(1.55f, 2.55f, r);
                }
                for (int i = 0; i < _guardianDragons.Count; i++)
                {
                    if (_guardianDragons[i] != null && _guardianDragons[i].Segments != null)
                        AnimateEasternDragon(_guardianDragons[i].Segments, 12f, 0.35f);
                }
                yield return null;
            }
            for (int i = 0; i < orbs.Length; i++) if (orbs[i] != null) Destroy(orbs[i]);

            // === VỤ NỔ KINH HỒN ===
            TriggerCameraShake(0.65f, 1.35f);
            SpawnExplosionVFX(targetPos + Vector3.up * 0.8f, new Color(1.0f, 0.30f, 0.05f), 14.5f);

            // Tính sát thương 2 vùng: TRỰC DIỆN (r <= 5m) vs ẢNH HƯỞNG TỪ VỤ NỔ (5m < r <= 13m)
            var enemies = ProceduralEnemy.ActiveEnemies;
            for (int ei = enemies.Count - 1; ei >= 0; ei--)
            {
                var e = enemies[ei];
                if (e == null || e.IsDead) continue;
                Vector3 diff = e.transform.position - targetPos;
                diff.y = 0f;
                float dist = diff.magnitude;
                float bossPad = e.IsBoss ? e.HitRadius : 0f;

                if (dist <= 5.0f + bossPad)
                {
                    // ĂN TRỰC DIỆN: Dame siêu to + 100% Chí Mạng + Choáng 1.0s + Thiêu đốt cực mạnh!
                    e.TakeDamage(260f, false, true);
                    if (!e.IsDead)
                    {
                        e.ApplyBurn(5.0f, 22f);
                        e.ApplyStun(1.0f);
                    }
                }
                else if (dist <= 13.0f + bossPad)
                {
                    // ẢNH HƯỞNG TỪ VỤ NỔ: Sát thương lan giảm dần theo khoảng cách (145 -> 85 dmg) + Thiêu đốt!
                    float falloff = 1f - Mathf.Clamp01((dist - (5.0f + bossPad)) / 8.0f);
                    float splashDmg = Mathf.Lerp(85f, 145f, falloff);
                    e.TakeDamage(splashDmg);
                    if (!e.IsDead)
                        e.ApplyBurn(4.0f, 14f);
                }
            }

            // Hiệu ứng Cột Lửa Nấm Hạt Nhân cao 18m + 3 Vòng Sóng Xung Kích quét ngang 13.5m
            var blastRoot = new GameObject("__CataclysmicDragonBlast");
            blastRoot.transform.position = targetPos;

            var coreSphere = CreateEmissivePrimitive(PrimitiveType.Sphere, "BlastCore", Vector3.up * 1.6f,
                Vector3.one * 3.5f, new Color(1.0f, 0.96f, 0.65f), new Color(5.0f, 3.6f, 0.9f));
            coreSphere.transform.SetParent(blastRoot.transform, false);

            var pillar = CreateEmissivePrimitive(PrimitiveType.Cylinder, "MushroomStem", Vector3.up * 7.5f,
                new Vector3(4.2f, 9.0f, 4.2f), new Color(1.0f, 0.34f, 0.06f), new Color(4.4f, 1.2f, 0.14f));
            pillar.transform.SetParent(blastRoot.transform, false);

            var cap = CreateEmissivePrimitive(PrimitiveType.Sphere, "MushroomCap", Vector3.up * 15.5f,
                new Vector3(11.5f, 5.2f, 11.5f), new Color(1.0f, 0.24f, 0.05f), new Color(4.0f, 0.9f, 0.12f));
            cap.transform.SetParent(blastRoot.transform, false);

            var shock1 = CreateEmissivePrimitive(PrimitiveType.Cylinder, "Shockwave1", Vector3.up * 0.45f,
                new Vector3(4f, 0.45f, 4f), new Color(1.0f, 0.56f, 0.10f), new Color(4.2f, 1.8f, 0.2f));
            shock1.transform.SetParent(blastRoot.transform, false);

            var shock2 = CreateEmissivePrimitive(PrimitiveType.Cylinder, "Shockwave2", Vector3.up * 1.15f,
                new Vector3(3f, 0.35f, 3f), new Color(1.0f, 0.22f, 0.06f), new Color(3.8f, 0.7f, 0.12f));
            shock2.transform.SetParent(blastRoot.transform, false);

            float bt = 0f;
            float bDur = 0.95f;
            while (bt < bDur && blastRoot != null)
            {
                bt += Time.deltaTime;
                float r = bt / bDur;
                float inv = 1f - r;

                if (coreSphere != null)
                    coreSphere.transform.localScale = Vector3.one * Mathf.Lerp(3.5f, 11.5f, Mathf.Sin(r * Mathf.PI * 0.5f)) * Mathf.Clamp01(inv * 1.6f);
                if (pillar != null)
                    pillar.transform.localScale = new Vector3(Mathf.Lerp(4.2f, 1.2f, r), Mathf.Lerp(9.0f, 11.5f, r), Mathf.Lerp(4.2f, 1.2f, r));
                if (cap != null)
                {
                    cap.transform.localPosition = Vector3.up * Mathf.Lerp(11.5f, 18.5f, r);
                    cap.transform.localScale = new Vector3(Mathf.Lerp(7.5f, 15.5f, r), Mathf.Lerp(4.2f, 6.2f, r), Mathf.Lerp(7.5f, 15.5f, r)) * Mathf.Clamp01(inv * 1.4f);
                }
                if (shock1 != null)
                {
                    float s1 = Mathf.Lerp(4f, 27f, 1f - inv * inv);
                    shock1.transform.localScale = new Vector3(s1, Mathf.Lerp(0.65f, 0.05f, r), s1);
                }
                if (shock2 != null)
                {
                    float s2 = Mathf.Lerp(3f, 22f, r);
                    shock2.transform.localScale = new Vector3(s2, Mathf.Lerp(0.45f, 0.04f, r), s2);
                }
                for (int i = 0; i < _guardianDragons.Count; i++)
                {
                    if (_guardianDragons[i] != null && _guardianDragons[i].Segments != null)
                        AnimateEasternDragon(_guardianDragons[i].Segments, 10f, 0.30f);
                }
                yield return null;
            }
            if (blastRoot != null) Destroy(blastRoot);

            // Vụ nổ kết thúc -> 3 con Rồng lóe sáng vàng-đỏ rồi biến mất!
            for (int i = 0; i < _guardianDragons.Count; i++)
            {
                if (_guardianDragons[i] != null && _guardianDragons[i].Root != null)
                    SpawnFlashVFX(_guardianDragons[i].Root.transform.position, new Color(1.0f, 0.65f, 0.16f), 4.0f);
            }
            ClearOrbitDragons();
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

            // Pivot cổ/đầu riêng gắn vào thân trên (tất cả chi tiết khuôn mặt gắn vào headRoot có tỷ lệ 1:1 để KHÔNG bị lún vào trong đầu)
            _headPivot = new GameObject("HeadNeckPivot").transform;
            _headPivot.SetParent(_upperBodyPivot, false);
            _headPivot.localPosition = new Vector3(0f, 0.73f, 0f);

            MakePart("Neck", _headPivot, new Vector3(0f, 0.02f, 0f), new Vector3(0.20f, 0.16f, 0.20f), skinMat);

            Transform headRoot = new GameObject("HeadRoot").transform;
            headRoot.SetParent(_headPivot, false);
            headRoot.localPosition = new Vector3(0f, 0.24f, 0f);
            headRoot.localScale = Vector3.one;

            Material whiteMat = MakeMat(urpLit, new Color(0.98f, 0.98f, 0.99f), null, 0f, 0.35f);
            Material darkPupilMat = MakeMat(urpLit, new Color(0.08f, 0.06f, 0.10f), null, 0f, 0.6f);
            Material irisMat = MakeMat(urpLit, glowColor, glowColor * 0.85f, 0.1f, 0.65f);
            Material browMat = (heroClass == HeroClass.KiemThanh)
                ? MakeMat(urpLit, new Color(0.24f, 0.26f, 0.34f), null, 0f, 0.3f)
                : hairMat;
            Material noseMat = MakeMat(urpLit, new Color(0.84f, 0.64f, 0.52f), null, 0f, 0.2f);
            Material mouthMat = MakeMat(urpLit, new Color(0.42f, 0.14f, 0.16f), null, 0f, 0.25f);
            Material lipMat = MakeMat(urpLit, new Color(0.76f, 0.44f, 0.42f), null, 0f, 0.25f);

            MakePart("Head", headRoot, Vector3.zero, new Vector3(0.48f, 0.48f, 0.48f), skinMat);

            // Tóc nhiều lớp chừa thoáng vùng trán & khuôn mặt
            MakePart("HairTop", headRoot, new Vector3(0f, 0.245f, -0.015f), new Vector3(0.52f, 0.13f, 0.52f), hairMat);
            MakePart("HairBack", headRoot, new Vector3(0f, 0.04f, -0.225f), new Vector3(0.51f, 0.42f, 0.10f), hairMat);
            MakePart("HairSide_L", headRoot, new Vector3(-0.242f, 0.10f, -0.06f), new Vector3(0.06f, 0.26f, 0.34f), hairMat);
            MakePart("HairSide_R", headRoot, new Vector3(0.242f, 0.10f, -0.06f), new Vector3(0.06f, 0.26f, 0.34f), hairMat);
            MakePart("HairBang_L", headRoot, new Vector3(-0.14f, 0.208f, 0.246f), new Vector3(0.14f, 0.075f, 0.036f), hairMat);
            MakePart("HairBang_C", headRoot, new Vector3(0f, 0.218f, 0.248f), new Vector3(0.16f, 0.065f, 0.038f), hairMat);
            MakePart("HairBang_R", headRoot, new Vector3(0.14f, 0.208f, 0.246f), new Vector3(0.14f, 0.075f, 0.036f), hairMat);

            // Tai trái & Tai phải có độ sâu rõ nét 2 bên đầu
            MakePart("Ear_L", headRoot, new Vector3(-0.255f, 0.00f, -0.01f), new Vector3(0.075f, 0.145f, 0.095f), skinMat);
            MakePart("Ear_R", headRoot, new Vector3(0.255f, 0.00f, -0.01f), new Vector3(0.075f, 0.145f, 0.095f), skinMat);
            MakePart("EarInner_L", headRoot, new Vector3(-0.280f, 0.00f, 0.005f), new Vector3(0.030f, 0.085f, 0.055f), noseMat);
            MakePart("EarInner_R", headRoot, new Vector3(0.280f, 0.00f, 0.005f), new Vector3(0.030f, 0.085f, 0.055f), noseMat);

            // Lông mày sắc sảo
            var browL = MakePart("Brow_L", headRoot, new Vector3(-0.115f, 0.112f, 0.248f), new Vector3(0.125f, 0.030f, 0.024f), browMat);
            browL.transform.localRotation = Quaternion.Euler(0f, 0f, -9f);
            var browR = MakePart("Brow_R", headRoot, new Vector3(0.115f, 0.112f, 0.248f), new Vector3(0.125f, 0.030f, 0.024f), browMat);
            browR.transform.localRotation = Quaternion.Euler(0f, 0f, 9f);

            // Mắt 5 lớp rõ nét từ mọi góc camera (mi trên + lòng trắng + mống mắt màu hệ + đồng tử + đốm sáng)
            MakePart("Eyelid_L", headRoot, new Vector3(-0.115f, 0.078f, 0.250f), new Vector3(0.128f, 0.022f, 0.024f), darkPupilMat);
            MakePart("Eyelid_R", headRoot, new Vector3(0.115f, 0.078f, 0.250f), new Vector3(0.128f, 0.022f, 0.024f), darkPupilMat);
            MakePart("EyeWhite_L", headRoot, new Vector3(-0.115f, 0.038f, 0.246f), new Vector3(0.120f, 0.082f, 0.020f), whiteMat);
            MakePart("EyeWhite_R", headRoot, new Vector3(0.115f, 0.038f, 0.246f), new Vector3(0.120f, 0.082f, 0.020f), whiteMat);
            MakePart("EyeIris_L", headRoot, new Vector3(-0.115f, 0.036f, 0.254f), new Vector3(0.072f, 0.074f, 0.020f), irisMat);
            MakePart("EyeIris_R", headRoot, new Vector3(0.115f, 0.036f, 0.254f), new Vector3(0.072f, 0.074f, 0.020f), irisMat);
            MakePart("EyePupil_L", headRoot, new Vector3(-0.115f, 0.035f, 0.260f), new Vector3(0.036f, 0.044f, 0.020f), darkPupilMat);
            MakePart("EyePupil_R", headRoot, new Vector3(0.115f, 0.035f, 0.260f), new Vector3(0.036f, 0.044f, 0.020f), darkPupilMat);
            MakePart("EyeSparkle_L", headRoot, new Vector3(-0.095f, 0.056f, 0.265f), new Vector3(0.020f, 0.020f, 0.016f), whiteMat);
            MakePart("EyeSparkle_R", headRoot, new Vector3(0.095f, 0.056f, 0.265f), new Vector3(0.020f, 0.020f, 0.016f), whiteMat);

            // Mũi & Miệng (Môi trên + Môi dưới)
            MakePart("Nose", headRoot, new Vector3(0f, -0.032f, 0.260f), new Vector3(0.058f, 0.072f, 0.048f), noseMat);
            MakePart("Mouth", headRoot, new Vector3(0f, -0.132f, 0.250f), new Vector3(0.155f, 0.036f, 0.024f), mouthMat);
            MakePart("LowerLip", headRoot, new Vector3(0f, -0.156f, 0.247f), new Vector3(0.105f, 0.018f, 0.018f), lipMat);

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
                // Hệ Kiếm Thánh: Bình thường cầm Thiên Lam Kiếm trên tay phải; khi bật [L] Kiếm Vực sẽ bỏ kiếm khỏi tay và mở 6 Phi Kiếm sau lưng!
                MakePart("WristAura_L", _leftArmPivot, new Vector3(0f, -0.50f, 0f), new Vector3(0.27f, 0.08f, 0.27f), glowMat);
                MakePart("WristAura_R", _rightArmPivot, new Vector3(0f, -0.50f, 0f), new Vector3(0.27f, 0.08f, 0.27f), glowMat);
                MakePart("Cape", _upperBodyPivot, new Vector3(0f, 0.20f, -0.24f), new Vector3(0.56f, 0.95f, 0.06f), accentMat);

                _handSwordRoot = new GameObject("HandSword_KiemThanh");
                _handSwordRoot.transform.SetParent(_rightArmPivot, false);
                _handSwordRoot.transform.localPosition = new Vector3(0f, -0.58f, 0.08f);
                _handSwordRoot.transform.localRotation = Quaternion.Euler(82f, 0f, 0f);

                Material hiltMat = MakeMat(urpLit, new Color(0.14f, 0.16f, 0.22f), null, 0.5f, 0.45f);
                Material guardMat = MakeMat(urpLit, new Color(0.85f, 0.92f, 1.0f), new Color(0.35f, 0.65f, 1.0f), 0.85f, 0.80f);
                MakePart("SwordPommel", _handSwordRoot.transform, new Vector3(0f, -0.20f, 0f), new Vector3(0.11f, 0.10f, 0.11f), guardMat);
                MakePart("SwordHilt", _handSwordRoot.transform, new Vector3(0f, -0.05f, 0f), new Vector3(0.08f, 0.28f, 0.08f), hiltMat);
                MakePart("SwordGuard", _handSwordRoot.transform, new Vector3(0f, 0.10f, 0f), new Vector3(0.34f, 0.07f, 0.10f), guardMat);
                MakePart("SwordBladeCore", _handSwordRoot.transform, new Vector3(0f, 0.82f, 0f), new Vector3(0.09f, 1.38f, 0.045f), glowMat);
                MakePart("SwordBladeEdge", _handSwordRoot.transform, new Vector3(0f, 0.84f, 0f), new Vector3(0.14f, 1.32f, 0.025f), accentMat);
                MakePart("SwordTip", _handSwordRoot.transform, new Vector3(0f, 1.56f, 0f), new Vector3(0.06f, 0.18f, 0.03f), glowMat);

                bool showHandSword = _bladeMaster == null || !_bladeMaster.IsDomainActive;
                _handSwordRoot.SetActive(showHandSword);
            }
            else if (heroClass == HeroClass.LongToc)
            {
                var hornL = MakePart("DragonHorn_L", headRoot, new Vector3(-0.17f, 0.34f, -0.02f), new Vector3(0.085f, 0.30f, 0.085f), accentMat);
                hornL.transform.localRotation = Quaternion.Euler(12f, 0f, 18f);
                var hornR = MakePart("DragonHorn_R", headRoot, new Vector3(0.17f, 0.34f, -0.02f), new Vector3(0.085f, 0.30f, 0.085f), accentMat);
                hornR.transform.localRotation = Quaternion.Euler(12f, 0f, -18f);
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
            Color em = emission ?? Color.black;
            string key = string.Concat(
                shader != null ? shader.name : "null", "|",
                Mathf.RoundToInt(baseColor.r * 255f), ",", Mathf.RoundToInt(baseColor.g * 255f), ",",
                Mathf.RoundToInt(baseColor.b * 255f), ",", Mathf.RoundToInt(baseColor.a * 255f), "|",
                emission.HasValue ? "1" : "0", "|",
                Mathf.RoundToInt(em.r * 100f), ",", Mathf.RoundToInt(em.g * 100f), ",", Mathf.RoundToInt(em.b * 100f), "|",
                Mathf.RoundToInt(metallic * 100f), "|", Mathf.RoundToInt(smoothness * 100f));

            if (_sharedMatCache.TryGetValue(key, out Material cached) && cached != null)
                return cached;

            var mat = new Material(shader);
            mat.color = baseColor;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            _sharedMatCache[key] = mat;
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
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = MakeMat(s, color, emission);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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
            if (ProceduralSkyIslandMap.ActiveInstance != null)
            {
                float craterRadius = Mathf.Clamp(maxRadius * 0.56f, 2.8f, 7.2f);
                ProceduralSkyIslandMap.ActiveInstance.CreateTemporaryCrater(pos, craterRadius, 3.0f);
            }
        }

        private IEnumerator ExplosionShockwaveRoutine(Vector3 pos, Color col, float maxRadius)
        {
            if (_activeExplosions >= MaxActiveExplosions) yield break;
            _activeExplosions++;

            // Quả cầu lửa trung tâm + Vòng sóng xung kích lan rộng + tia lửa văng theo ngân sách VFX toàn cục
            StartCoroutine(FlashSphereRoutine(pos, col, maxRadius * 0.72f));

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var ringMat = MakeTransparentMat(unlit, new Color(col.r, col.g, col.b, 0.85f));
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "ExplosionShockwave";
            ring.transform.position = pos;
            ring.transform.localScale = new Vector3(1f, 0.14f, 1f);
            Destroy(ring.GetComponent<Collider>());
            var ringMr = ring.GetComponent<MeshRenderer>();
            ringMr.sharedMaterial = ringMat;
            ringMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ringMr.receiveShadows = false;

            int sparkCount = _activeExplosions <= 2 ? 10 : (_activeExplosions <= 5 ? 5 : 2);
            var sparks = new List<(Transform tr, Vector3 vel)>(sparkCount);
            for (int i = 0; i < sparkCount; i++)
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
            for (int i = 0; i < sparks.Count; i++)
                if (sparks[i].tr != null) Destroy(sparks[i].tr.gameObject);

            _activeExplosions = Mathf.Max(0, _activeExplosions - 1);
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

            ultR = 44f * uiScale;
            ultCenter = new Vector2(sw - 216f * uiScale, sh - 226f * uiScale);

            // Nút Đổi Hệ gọn gàng phía trên phải (ngay dưới nút Sự kiện)
            switchClassRect = new Rect(sw - 142f * uiScale, 92f * uiScale, 120f * uiScale, 36f * uiScale);
        }

        private void UpdateMobileControlsInput()
        {
            GetMobileLayout(
                out float uiScale,
                out Vector2 joyCenter, out float joyR,
                out Vector2 atkCenter, out float atkR,
                out Vector2 jumpCenter, out float jumpR,
                out Vector2 skillCenter, out float skillR,
                out Vector2 ultCenter, out float ultR,
                out Vector2 sprintCenter, out float sprintR,
                out Rect switchRect);

            bool anySkillHeld = false;
            bool anyAtkHeld = false;
            bool triggerAtk = false;
            bool triggerAtkFromRelease = false;
            bool hasAtkReleaseAim = false;
            Vector3 atkReleaseAimDir = Vector3.zero;
            bool triggerSkill = false;
            bool triggerUltFromRelease = false;
            bool hasUltReleaseAim = false;
            Vector3 ultReleaseAimDir = Vector3.zero;
            bool touchHandledJoy = false;

            float atkJoyR = atkR * 1.35f;
            float skillJoyR = skillR * 1.45f;
            float ultJoyR = ultR * 1.55f;

            // 1. Xử lý Multi-Touch thật trên điện thoại (tay trái giữ Joystick + tay phải kéo định hướng J / K / L / Xoay cam cùng lúc!)
            var touchScreen = Touchscreen.current;
            if (touchScreen != null)
            {
                int prevUltTouchId = _ultTouchId;
                int prevAtkTouchId = _atkTouchId;
                bool foundJoyTouch = false;
                bool foundCamTouch = false;
                bool foundUltTouch = false;
                bool foundSkillTouch = false;
                bool foundAtkTouch = false;

                foreach (var touch in touchScreen.touches)
                {
                    if (!touch.press.isPressed) continue;
                    int id = touch.touchId.ReadValue();
                    Vector2 rawPos = touch.position.ReadValue();
                    Vector2 guiPos = new Vector2(rawPos.x, Screen.height - rawPos.y);
                    bool justBegan = touch.press.wasPressedThisFrame;

                    // Ưu tiên touch đã giữ Joystick / Skill / Camera từ trước để kéo trượt ngoài viền không bị rớt
                    if (_joystickTouchId == id)
                    {
                        foundJoyTouch = true;
                        touchHandledJoy = true;
                        _pointerUsedByUI = true;
                        Vector2 diff = guiPos - joyCenter;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, joyR) / joyR;
                        _joystickInput = new Vector2(clamped.x, -clamped.y);
                        continue;
                    }
                    if (_ultTouchId == id)
                    {
                        foundUltTouch = true;
                        _pointerUsedByUI = true;
                        Vector2 diff = guiPos - ultCenter;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, ultJoyR) / ultJoyR;
                        _ultAimInput = new Vector2(clamped.x, -clamped.y);
                        continue;
                    }
                    if (_skillTouchId == id)
                    {
                        foundSkillTouch = true;
                        anySkillHeld = true;
                        _pointerUsedByUI = true;
                        Vector2 diff = guiPos - skillCenter;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, skillJoyR) / skillJoyR;
                        _skillAimInput = new Vector2(clamped.x, -clamped.y);
                        continue;
                    }
                    if (_atkTouchId == id)
                    {
                        foundAtkTouch = true;
                        anyAtkHeld = true;
                        _pointerUsedByUI = true;
                        Vector2 diff = guiPos - atkCenter;
                        if (diff.magnitude > atkR * 0.22f) _atkDragMoved = true;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, atkJoyR) / atkJoyR;
                        _atkAimInput = new Vector2(clamped.x, -clamped.y);
                        continue;
                    }
                    if (_cameraTouchId == id)
                    {
                        foundCamTouch = true;
                        Vector2 delta = touch.delta.ReadValue();
                        _camYaw += delta.x * 0.28f;
                        _camPitch = Mathf.Clamp(_camPitch - delta.y * 0.24f, -45f, 82f);
                        continue;
                    }

                    // Kiểm tra chạm mới vào các nút bên phải / nút Đổi Hệ / nút Chạy nhanh
                    if (Vector2.Distance(guiPos, atkCenter) <= atkR * 1.15f)
                    {
                        _pointerUsedByUI = true;
                        anyAtkHeld = true;
                        if (justBegan && _atkTouchId == -1)
                        {
                            _atkTouchId = id;
                            foundAtkTouch = true;
                            _atkDragMoved = false;
                            Vector2 diff = guiPos - atkCenter;
                            Vector2 clamped = Vector2.ClampMagnitude(diff, atkJoyR) / atkJoyR;
                            _atkAimInput = new Vector2(clamped.x, -clamped.y);
                            triggerAtk = true;
                        }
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
                        if (justBegan && _skillTouchId == -1)
                        {
                            _skillTouchId = id;
                            foundSkillTouch = true;
                            _skillBtnPressedThisFrame = true;
                            Vector2 diff = guiPos - skillCenter;
                            Vector2 clamped = Vector2.ClampMagnitude(diff, skillJoyR) / skillJoyR;
                            _skillAimInput = new Vector2(clamped.x, -clamped.y);
                            triggerSkill = true;
                        }
                        continue;
                    }
                    if (Vector2.Distance(guiPos, ultCenter) <= ultR * 1.15f)
                    {
                        _pointerUsedByUI = true;
                        if (justBegan && _ultTouchId == -1 && !_isBusyInSkill)
                        {
                            bool dragonBarrageMode = currentClass == HeroClass.LongToc && _guardianDragons.Count > 0;
                            if (!dragonBarrageMode && _stats != null && _stats.currentEnergy < 50f)
                            {
                                _statusBannerText = "KHÔNG ĐỦ NỘI NĂNG (Cần 50)";
                                _statusBannerTimer = 1.1f;
                            }
                            else if (dragonBarrageMode && _dragonBarrageCooldown > 0f)
                            {
                                _statusBannerText = $"TAM LONG PHÁO HỒI CHIÊU ({_dragonBarrageCooldown:0.0}s)";
                                _statusBannerTimer = 0.8f;
                            }
                            else
                            {
                                _ultTouchId = id;
                                foundUltTouch = true;
                                Vector2 diff = guiPos - ultCenter;
                                Vector2 clamped = Vector2.ClampMagnitude(diff, ultJoyR) / ultJoyR;
                                _ultAimInput = new Vector2(clamped.x, -clamped.y);
                            }
                        }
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
                    Rect bossTpRect = new Rect(switchRect.x, switchRect.yMax + 8f * uiScale, switchRect.width, switchRect.height);
                    if (bossTpRect.Contains(guiPos))
                    {
                        _pointerUsedByUI = true;
                        if (justBegan) TeleportToDragonBossArena();
                        continue;
                    }

                    // Joystick góc dưới trái
                    if (_joystickTouchId == -1 && justBegan && Vector2.Distance(guiPos, joyCenter) <= joyR * 1.45f)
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
                    if (_cameraTouchId == -1 && rawPos.x > Screen.width * 0.42f)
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
                if (!foundSkillTouch)
                {
                    _skillTouchId = -1;
                    if (!_isDraggingSkillMouse) _skillAimInput = Vector2.zero;
                }
                if (!foundAtkTouch)
                {
                    if (prevAtkTouchId != -1)
                    {
                        if (_atkDragMoved && TryGetWorldDirFromStick(_atkAimInput, out Vector3 relAtkDir))
                        {
                            FaceDirectionImmediate(relAtkDir);
                            atkReleaseAimDir = relAtkDir;
                            hasAtkReleaseAim = true;
                            triggerAtkFromRelease = true;
                        }
                        _atkDragMoved = false;
                    }
                    _atkTouchId = -1;
                    if (!_isDraggingAtkMouse) _atkAimInput = Vector2.zero;
                }
                if (!foundUltTouch)
                {
                    if (prevUltTouchId != -1)
                    {
                        hasUltReleaseAim = TryGetWorldDirFromStick(_ultAimInput, out ultReleaseAimDir);
                        triggerUltFromRelease = true;
                    }
                    _ultTouchId = -1;
                    if (!_isDraggingUltMouse) _ultAimInput = Vector2.zero;
                }
            }

            // 2. Hỗ trợ chuột trong Unity Game View / Device Simulator để test đầy đủ Joystick J / K / L trên PC
            var mouse = Mouse.current;
            bool anyTouchClaimed = _joystickTouchId != -1 || _ultTouchId != -1 || _skillTouchId != -1 || _atkTouchId != -1;
            if (mouse != null && !touchHandledJoy && !anyTouchClaimed)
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
                        _isDraggingAtkMouse = true;
                        _atkDragMoved = false;
                        Vector2 diff = guiMouse - atkCenter;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, atkJoyR) / atkJoyR;
                        _atkAimInput = new Vector2(clamped.x, -clamped.y);
                        anyAtkHeld = true;
                        triggerAtk = true;
                    }
                    else if (Vector2.Distance(guiMouse, jumpCenter) <= jumpR * 1.1f)
                    {
                        _pointerUsedByUI = true;
                        TriggerJump();
                    }
                    else if (Vector2.Distance(guiMouse, skillCenter) <= skillR * 1.1f)
                    {
                        _pointerUsedByUI = true;
                        _isDraggingSkillMouse = true;
                        _skillBtnPressedThisFrame = true;
                        Vector2 diff = guiMouse - skillCenter;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, skillJoyR) / skillJoyR;
                        _skillAimInput = new Vector2(clamped.x, -clamped.y);
                        anySkillHeld = true;
                        triggerSkill = true;
                    }
                    else if (Vector2.Distance(guiMouse, ultCenter) <= ultR * 1.15f)
                    {
                        _pointerUsedByUI = true;
                        if (!_isBusyInSkill)
                        {
                            bool dragonBarrageMode = currentClass == HeroClass.LongToc && _guardianDragons.Count > 0;
                            if (!dragonBarrageMode && _stats != null && _stats.currentEnergy < 50f)
                            {
                                _statusBannerText = "KHÔNG ĐỦ NỘI NĂNG (Cần 50)";
                                _statusBannerTimer = 1.1f;
                            }
                            else if (dragonBarrageMode && _dragonBarrageCooldown > 0f)
                            {
                                _statusBannerText = $"TAM LONG PHÁO HỒI CHIÊU ({_dragonBarrageCooldown:0.0}s)";
                                _statusBannerTimer = 0.8f;
                            }
                            else
                            {
                                _isDraggingUltMouse = true;
                                Vector2 diff = guiMouse - ultCenter;
                                Vector2 clamped = Vector2.ClampMagnitude(diff, ultJoyR) / ultJoyR;
                                _ultAimInput = new Vector2(clamped.x, -clamped.y);
                            }
                        }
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
                    else if (new Rect(switchRect.x, switchRect.yMax + 8f * uiScale, switchRect.width, switchRect.height).Contains(guiMouse))
                    {
                        _pointerUsedByUI = true;
                        TeleportToDragonBossArena();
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
                    else if (_isDraggingUltMouse)
                    {
                        _pointerUsedByUI = true;
                        Vector2 diff = guiMouse - ultCenter;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, ultJoyR) / ultJoyR;
                        _ultAimInput = new Vector2(clamped.x, -clamped.y);
                    }
                    else if (_isDraggingSkillMouse)
                    {
                        _pointerUsedByUI = true;
                        anySkillHeld = true;
                        Vector2 diff = guiMouse - skillCenter;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, skillJoyR) / skillJoyR;
                        _skillAimInput = new Vector2(clamped.x, -clamped.y);
                    }
                    else if (_isDraggingAtkMouse)
                    {
                        _pointerUsedByUI = true;
                        anyAtkHeld = true;
                        Vector2 diff = guiMouse - atkCenter;
                        if (diff.magnitude > atkR * 0.22f) _atkDragMoved = true;
                        Vector2 clamped = Vector2.ClampMagnitude(diff, atkJoyR) / atkJoyR;
                        _atkAimInput = new Vector2(clamped.x, -clamped.y);
                    }
                    else if (Vector2.Distance(guiMouse, atkCenter) <= atkR * 1.25f)
                    {
                        _pointerUsedByUI = true;
                        anyAtkHeld = true;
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

                    if (_isDraggingAtkMouse)
                    {
                        _isDraggingAtkMouse = false;
                        if (_atkDragMoved && TryGetWorldDirFromStick(_atkAimInput, out Vector3 relAtkDir))
                        {
                            FaceDirectionImmediate(relAtkDir);
                            atkReleaseAimDir = relAtkDir;
                            hasAtkReleaseAim = true;
                            triggerAtkFromRelease = true;
                        }
                        _atkDragMoved = false;
                        _atkAimInput = Vector2.zero;
                    }
                    if (_isDraggingSkillMouse)
                    {
                        _isDraggingSkillMouse = false;
                        _skillAimInput = Vector2.zero;
                    }
                    if (_isDraggingUltMouse)
                    {
                        _isDraggingUltMouse = false;
                        hasUltReleaseAim = TryGetWorldDirFromStick(_ultAimInput, out ultReleaseAimDir);
                        _ultAimInput = Vector2.zero;
                        triggerUltFromRelease = true;
                    }
                }
            }
            else if (!touchHandledJoy && !_isDraggingJoystickMouse)
            {
                _joystickInput = Vector2.zero;
            }

            _isAttackBtnHeld = anyAtkHeld;
            _isSkillBtnHeld = anySkillHeld;
            if (triggerAtk) TriggerBasicAttack();
            else if (triggerAtkFromRelease) TriggerBasicAttack(hasAtkReleaseAim ? atkReleaseAimDir : (Vector3?)null);
            if (triggerSkill) TriggerSkill();
            if (triggerUltFromRelease) TriggerUltimate(hasUltReleaseAim ? ultReleaseAimDir : (Vector3?)null);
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

            // 3. Các nút chiến đấu & Skill Joystick góc dưới phải
            bool susanooActive = IsSusanooActive();
            bool domainActive = currentClass == HeroClass.KiemThanh && _bladeMaster != null && _bladeMaster.IsDomainActive;
            bool dragonUltActive = currentClass == HeroClass.LongToc && _guardianDragons.Count > 0;
            bool flameComboReady = susanooActive && (Time.time - _lastSusanooSlashTime <= 0.85f || IsAttackPressedOrHeld());
            bool asuraComboReady = currentClass == HeroClass.TuLa && !susanooActive && (Time.time - _lastAsuraPunchTime <= 0.85f || IsAttackPressedOrHeld());
            bool judgementComboReady = currentClass == HeroClass.KiemThanh && (Time.time - _lastBladeSlashTime <= 0.85f || IsAttackPressedOrHeld());
            bool dragonComboReady = currentClass == HeroClass.LongToc && !_isRidingDragon && (Time.time - _lastDragonAttackTime <= 0.85f || IsAttackPressedOrHeld());

            string atkLabel;
            if (susanooActive)
                atkLabel = (Time.time - _lastSusanooSlashTime > 1.8f || _susanooSlashStep == 0) ? "CHÉM\nTRÁI"
                         : (_susanooSlashStep == 1 ? "CHÉM\nPHẢI" : "XÉ ĐẤT\nHẮC HỎA");
            else if (domainActive)
                atkLabel = "PHI\nKIẾM";
            else if (dragonUltActive)
                atkLabel = "LONG\nHỎA";
            else
                atkLabel = currentClass == HeroClass.TuLa ? "ĐẤM" : (currentClass == HeroClass.KiemThanh ? "CHÉM" : "CẦU\nLỬA");

            string skillLabel = currentClass == HeroClass.TuLa
                ? (susanooActive ? (flameComboReady ? "THẬP TỰ\nCHOÁNG!" : "CÂU NGỌC\nTHIÊN THẠCH") : "BỘC\nPHÁ")
                : currentClass == HeroClass.KiemThanh
                ? (judgementComboReady ? "THỨ\nNGUYÊN!" : "VẠN\nKIẾM")
                : (dragonComboReady ? "LONG\nTỨC!" : "CƯỠI\nRỒNG");
            string ultLabel = currentClass == HeroClass.TuLa ? "SUSANOO"
                            : currentClass == HeroClass.KiemThanh ? "KIẾM\nVỰC"
                            : (dragonUltActive
                                ? (_dragonBarrageCooldown > 0f ? $"PHÁO\n{_dragonBarrageCooldown:0.0}s" : "BẮN\nPHÁO!")
                                : "3 RỒNG");

            bool anyComboReady = flameComboReady || asuraComboReady || judgementComboReady || dragonComboReady;
            Color skillFillCol = (flameComboReady || asuraComboReady || dragonComboReady) ? new Color(1.0f, 0.28f, 0.08f, 0.88f)
                               : judgementComboReady ? new Color(0.24f, 0.56f, 1.0f, 0.90f)
                               : new Color(0.95f, 0.52f, 0.12f, 0.78f);
            Color skillRimCol = anyComboReady
                              ? (judgementComboReady ? new Color(0.65f, 0.96f, 1.0f, 1.0f) : new Color(1f, 0.94f, 0.30f, 1.0f))
                              : new Color(1f, 0.88f, 0.35f, 0.95f);

            int nextJumpIdx = _isGrounded ? 0 : (_jumpCount <= 0 ? 1 : Mathf.Min(_jumpCount, JumpBtnLabels.Length - 1));
            bool airExhausted = !_isGrounded && _jumpCount >= Mathf.Max(1, maxJumps);
            string jumpLabel = JumpBtnLabels[nextJumpIdx];
            Color jumpFillCol = airExhausted ? new Color(0.14f, 0.24f, 0.34f, 0.45f)
                              : (nextJumpIdx >= 3) ? new Color(0.26f, 0.78f, 0.96f, 0.88f)
                              : new Color(0.18f, 0.62f, 0.78f, 0.74f);
            Color jumpRimCol = airExhausted ? new Color(0.55f, 0.68f, 0.78f, 0.55f)
                             : (nextJumpIdx >= 3) ? new Color(0.96f, 0.99f, 1.0f, 1.0f)
                             : new Color(0.70f, 0.95f, 1f, 0.95f);

            Color ultFillCol = currentClass == HeroClass.TuLa ? new Color(0.62f, 0.14f, 0.16f, 0.84f)
                             : currentClass == HeroClass.KiemThanh ? new Color(0.26f, 0.44f, 0.72f, 0.86f)
                             : new Color(0.58f, 0.18f, 0.88f, 0.82f);
            Color ultRimCol = currentClass == HeroClass.TuLa ? new Color(1.0f, 0.48f, 0.22f, 0.98f)
                            : currentClass == HeroClass.KiemThanh ? new Color(0.86f, 0.95f, 1.0f, 0.98f)
                            : new Color(1.0f, 0.78f, 0.28f, 0.98f);

            bool atkDragging = _atkTouchId != -1 || _isDraggingAtkMouse;
            bool skillDragging = _skillTouchId != -1 || _isDraggingSkillMouse;
            bool ultDragging = _ultTouchId != -1 || _isDraggingUltMouse;

            DrawSkillJoystickButton(atkCenter, atkR, _atkAimInput, atkDragging, false, 1.35f,
                new Color(0.88f, 0.24f, 0.18f, 0.78f), new Color(1f, 0.72f, 0.45f, 0.95f),
                atkLabel, Mathf.RoundToInt((susanooActive || domainActive || dragonUltActive ? 13 : 16) * uiScale), uiScale);

            DrawActionCircleButton(jumpCenter, jumpR, jumpFillCol, jumpRimCol, jumpLabel, Mathf.RoundToInt((nextJumpIdx >= 3 ? 11 : 12) * uiScale));

            DrawSkillJoystickButton(skillCenter, skillR, _skillAimInput, skillDragging, false, 1.45f,
                skillFillCol, skillRimCol, skillLabel, Mathf.RoundToInt(12 * uiScale), uiScale);

            DrawSkillJoystickButton(ultCenter, ultR, _ultAimInput, ultDragging, true, 1.55f,
                ultFillCol, ultRimCol, ultLabel, Mathf.RoundToInt(12 * uiScale), uiScale);

            // 4. Nút Đổi Hệ gọn gàng phía trên phải
            GUI.color = new Color(0.15f, 0.12f, 0.25f, 0.82f);
            GUI.Box(switchRect, "");
            _guiSwitchStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(13 * uiScale));
            GUI.color = new Color(1f, 0.88f, 0.35f);
            GUI.Label(switchRect, "ĐỔI HỆ (R)", _guiSwitchStyle);

            // 5. Nút Dịch Chuyển Nhanh tới Đấu Trường Boss Rồng ngay bên dưới nút Đổi Hệ
            Rect bossTpRect = new Rect(switchRect.x, switchRect.yMax + 8f * uiScale, switchRect.width, switchRect.height);
            GUI.color = new Color(0.55f, 0.10f, 0.08f, 0.88f);
            GUI.Box(bossTpRect, "");
            GUI.color = new Color(1f, 0.82f, 0.28f);
            GUI.Label(bossTpRect, "TỚI BOSS (B)", _guiSwitchStyle);
            GUI.color = Color.white;
        }

        private void DrawSkillJoystickButton(
            Vector2 center,
            float radius,
            Vector2 aimInput,
            bool isDragging,
            bool alwaysShowJoystickRim,
            float dragTrackScale,
            Color fillCol,
            Color rimCol,
            string label,
            int fontSize,
            float uiScale)
        {
            if (isDragging || alwaysShowJoystickRim)
            {
                float trackR = isDragging ? radius * dragTrackScale : radius * 1.32f;
                float bgAlpha = isDragging ? 0.34f : 0.16f;
                float ringAlpha = isDragging ? 0.88f : 0.45f;
                DrawCircle(center, trackR, new Color(0.06f, 0.08f, 0.14f, bgAlpha));
                DrawRing(center, trackR, new Color(rimCol.r, rimCol.g, rimCol.b, ringAlpha));

                // 4 vạch định hướng 360° quanh Joystick chiêu
                float tickR = (isDragging ? 3.8f : 2.8f) * uiScale;
                Color tickCol = new Color(rimCol.r, rimCol.g, rimCol.b, isDragging ? 0.90f : 0.50f);
                DrawCircle(center + new Vector2(0f, -trackR * 0.86f), tickR, tickCol);
                DrawCircle(center + new Vector2(0f, trackR * 0.86f), tickR, tickCol);
                DrawCircle(center + new Vector2(-trackR * 0.86f, 0f), tickR, tickCol);
                DrawCircle(center + new Vector2(trackR * 0.86f, 0f), tickR, tickCol);
            }

            Vector2 knobCenter = center;
            if (isDragging)
            {
                float maxKnobOffset = radius * dragTrackScale * 0.62f;
                knobCenter = center + new Vector2(aimInput.x, -aimInput.y) * maxKnobOffset;
                if (aimInput.sqrMagnitude >= 0.04f)
                {
                    for (int s = 1; s <= 3; s++)
                    {
                        Vector2 dotPos = Vector2.Lerp(center, knobCenter, s / 4f);
                        DrawCircle(dotPos, 3.6f * uiScale, new Color(rimCol.r, rimCol.g, rimCol.b, 0.72f));
                    }
                }
            }

            float knobRadius = isDragging ? radius * 0.86f : radius;
            DrawActionCircleButton(knobCenter, knobRadius, fillCol, rimCol, label, fontSize);
        }

        private GUIStyle _guiBoxStyle;
        private GUIStyle _guiHintStyle;
        private GUIStyle _guiZoneStyle;
        private GUIStyle _guiChargeStyle;
        private GUIStyle _guiStatusStyle;
        private GUIStyle _guiBannerStyle;
        private GUIStyle _guiSwitchStyle;
        private GUIStyle _guiActionBtnStyle;

        private void EnsureGuiStyles()
        {
            if (_guiBoxStyle == null)
            {
                _guiBoxStyle = new GUIStyle(GUI.skin.box) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                _guiHintStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleCenter };
                _guiZoneStyle = new GUIStyle(GUI.skin.box) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                _guiChargeStyle = new GUIStyle(GUI.skin.label) { fontSize = 19, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                _guiStatusStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                _guiBannerStyle = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                _guiSwitchStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                _guiActionBtnStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            }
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
            _guiActionBtnStyle.fontSize = Mathf.Max(10, fontSize);
            GUI.color = Color.white;
            GUI.Label(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), label, _guiActionBtnStyle);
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
            if (Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(92f, 116f)) <= 32f)
                return "ĐẤU TRƯỜNG TINH THỂ TÍM — WORLD BOSS: XÍCH DIỄM LONG VƯƠNG";
            if (pos.z >= 45f && pos.x >= 25f) return "KHU QUÁI MẠNH / BOSS — Vòm Đá & Cao Nguyên Đông Bắc (100×100m)";
            return "ĐẠI LỤC SHADERWING (512×512m)";
        }

        private void OnGUI()
        {
            if (!Application.isPlaying) return;
            EnsureGuiStyles();

            string className = currentClass == HeroClass.TuLa ? "HỆ TU LA (ASURA — Đánh tay)"
                             : currentClass == HeroClass.KiemThanh ? "HỆ KIẾM THÁNH (NGỰ KIẾM SƯ — Phi Kiếm)"
                             : "HỆ LONG TỘC (DRAGONKIN — Long Hỏa)";

            bool susanooActive = IsSusanooActive();
            bool domainActive = currentClass == HeroClass.KiemThanh && _bladeMaster != null && _bladeMaster.IsDomainActive;
            float boxW = Mathf.Min(Screen.width - 24f, 760f);
            GUI.color = new Color(0f, 0f, 0f, 0.65f);
            GUI.Box(new Rect(Screen.width * 0.5f - boxW * 0.5f, 16f, boxW, 54f), "");
            GUI.color = Color.white;
            GUI.Label(new Rect(Screen.width * 0.5f - 240f, 16f, 480f, 28f), className, _guiBoxStyle);

            string skillHint = susanooActive
                ? "[SUSANOO — 100% CHÍ MẠNG] [J x3] Trái/Phải/Hắc Hỏa | [J+K] Thập Tự Choáng | [K] Câu Ngọc | [Giữ K] Song Thiên Thạch Choáng"
                : domainActive
                ? "[KIẾM VỰC] [Space x5] Không Bộ | [J] Tam Liên + 2 Phi Kiếm | [Chém+K] Thứ Nguyên Trảm | [Giữ K] Vạn Kiếm"
                : currentClass == HeroClass.TuLa
                ? "[R] Hệ | [B] Tới Boss | [Space x5] Không Bộ | [J] Tam Liên Quyền | [K] Bộc Phá | [L] Susanoo (Mở Thiên Thạch)"
                : currentClass == HeroClass.KiemThanh
                ? "[R] Hệ | [Space x5] Không Bộ | [J] Tam Liên Phi Kiếm | [J+K] Thứ Nguyên Trảm | [Giữ K] Vạn Kiếm | [L] Kiếm Vực"
                : "[R] Hệ | [Space x5] Không Bộ | [J] Tam Liên Long Hỏa | [J+K] Long Tức | [K] Cưỡi Rồng | [L] 3 Rồng";

            GUI.Label(new Rect(Screen.width * 0.5f - boxW * 0.5f, 42f, boxW, 24f), skillHint, _guiHintStyle);

            // Hiển thị tên Khu vực hiện tại & Tọa độ trên đại lục 512 × 512 m
            string zoneName = GetCurrentZoneLabel(transform.position);
            GUI.color = new Color(0f, 0f, 0f, 0.62f);
            GUI.Box(new Rect(Screen.width * 0.5f - 210f, 74f, 420f, 26f), "");
            GUI.color = new Color(1f, 0.92f, 0.58f);
            GUI.Label(new Rect(Screen.width * 0.5f - 210f, 74f, 420f, 26f),
                $"{zoneName}  ({Mathf.RoundToInt(transform.position.x)}m, {Mathf.RoundToInt(transform.position.z)}m) | [Shift] Chạy nhanh", _guiZoneStyle);
            GUI.color = Color.white;

            if (_isChannelingMeteor)
            {
                GUI.color = new Color(1f, 0.42f, 0.15f);
                GUI.Label(new Rect(Screen.width * 0.5f - 340f, Screen.height * 0.76f, 680f, 36f),
                    $"GIỮ [K] TỤ THIÊN THẠCH: {_meteorChargeTime:0.0}s | DAME: {Mathf.RoundToInt(_meteorCurrentDamage)} (WASD/Cam chọn vùng đỏ, thả [K] để NÉM!)", _guiChargeStyle);
                GUI.color = Color.white;
            }
            else if (_isChannelingVanKiem)
            {
                GUI.color = new Color(0.45f, 0.88f, 1f);
                GUI.Label(new Rect(Screen.width * 0.5f - 360f, Screen.height * 0.76f, 720f, 36f),
                    "GIỮ [K] NGẮM VẠN KIẾM + CỰ KIẾM (WASD/Joystick di chuyển ấn, thả [K] để TRIỆU HỒI!)", _guiChargeStyle);
                GUI.color = Color.white;
            }
            else if (_isRidingDragon)
            {
                GUI.color = new Color(1f, 0.72f, 0.18f);
                GUI.Label(new Rect(Screen.width * 0.5f - 340f, Screen.height * 0.76f, 680f, 36f),
                    "ĐANG CƯỠI RỒNG — [WASD] Điều khiển hướng bay | Thả di chuyển hoặc bấm [K] để LAO XUỐNG!", _guiChargeStyle);
                GUI.color = Color.white;
            }
            else if (_statusBannerTimer > 0f && !string.IsNullOrEmpty(_statusBannerText))
            {
                GUI.color = new Color(1f, 0.35f, 0.25f);
                GUI.Label(new Rect(Screen.width * 0.5f - 250f, Screen.height * 0.76f, 500f, 36f),
                    _statusBannerText, _guiStatusStyle);
                GUI.color = Color.white;
            }

            if (_switchBannerTimer > 0f)
            {
                GUI.color = new Color(1f, 0.88f, 0.35f);
                GUI.Label(new Rect(Screen.width * 0.5f - 250f, Screen.height * 0.22f, 500f, 40f),
                    $"ĐÃ ĐỔI SANG: {className}", _guiBannerStyle);
                GUI.color = Color.white;
            }

            // Vẽ Joystick tròn 360° & cụm nút chiến đấu Mobile
            DrawMobileControlsHUD();
        }
    }
}
