using UnityEngine;
using UnityEngine.InputSystem;

namespace OnlyUp
{
    [RequireComponent(typeof(CharacterController))]
    public class OnlyUpPlayerController : MonoBehaviour
    {
        [Header("References")]
        public Transform cameraTransform;
        public Transform visualRoot;

        [Header("Movement")]
        public float walkSpeed = 12.5f;
        public float sprintSpeed = 22.0f;
        public float groundAcceleration = 40f;
        public float airAcceleration = 24f;
        public float rotationSmoothSpeed = 14f;

        [Header("Jump & Gravity")]
        public float gravity = 19.0f;
        public float jumpSpeed = 16.5f;
        public float jumpForwardBoost = 1.38f;
        public float jumpCutMultiplier = 0.55f;
        public float coyoteTime = 0.16f;
        public float jumpBufferTime = 0.16f;
        public float terminalFallSpeed = -42f;

        [Header("Ledge Climb (Mantle)")]
        public bool enableLedgeClimb = true;
        public float ledgeCheckDistance = 0.80f;
        public float ledgeMinHeight = 0.50f;
        public float ledgeMaxHeight = 2.25f;
        public float ledgeClimbDuration = 0.22f;
        public LayerMask climbableLayers = ~0;

        private CharacterController _cc;
        private Vector3 _horizontalVelocity;
        private float _verticalVelocity;
        private float _coyoteTimer;
        private float _jumpBufferTimer;
        private bool _isGrounded;
        private bool _wasGrounded;
        private bool _jumpHeld;
        private bool _isLaunched;

        // Ledge climb state
        private bool _isClimbing;
        private float _climbElapsed;
        private Vector3 _climbStartPos;
        private Vector3 _climbMidPos;
        private Vector3 _climbEndPos;

        // Moving / rotating platform carry
        private Transform _groundTransform;
        private MovingPlatform _activeMovingPlatform;
        private RotatingPlatform _activeRotatingPlatform;

        // Subtle procedural visual feedback
        private Vector3 _visualBaseLocalPos;
        private Vector3 _visualBaseLocalScale = Vector3.one;
        private float _bobPhase;

        public bool IsGrounded => _isGrounded;
        public bool IsClimbing => _isClimbing;
        public float CurrentSpeed => _horizontalVelocity.magnitude;
        public float VerticalSpeed => _verticalVelocity;

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }
            if (visualRoot != null)
            {
                _visualBaseLocalPos = visualRoot.localPosition;
                _visualBaseLocalScale = visualRoot.localScale;
            }
        }

        private void Update()
        {
            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_isClimbing)
            {
                UpdateLedgeClimb(dt);
                UpdateVisualFeedback(dt, false);
                return;
            }

            ReadInput(out Vector2 moveInput, out bool sprintHeld, out bool jumpPressed, out bool jumpReleased);

            if (jumpPressed)
            {
                _jumpBufferTimer = jumpBufferTime;
            }
            else
            {
                _jumpBufferTimer = Mathf.Max(0f, _jumpBufferTimer - dt);
            }

            // Apply motion from any moving/rotating platform we stood on last frame
            ApplyPlatformCarry(dt);

            // Coyote time tracking
            if (_isGrounded)
            {
                _coyoteTimer = coyoteTime;
            }
            else
            {
                _coyoteTimer = Mathf.Max(0f, _coyoteTimer - dt);
            }

            // Camera-relative movement direction
            Vector3 moveDir = ComputeCameraRelativeDirection(moveInput);
            float baseSpeed = moveDir.sqrMagnitude > 0.001f ? (sprintHeld ? sprintSpeed : walkSpeed) : 0f;
            float airMult = _isGrounded ? 1f : Mathf.Max(1f, jumpForwardBoost);
            Vector3 targetHorizontal = moveDir * (baseSpeed * airMult);
            if (_isGrounded)
            {
                _isLaunched = false;
                _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetHorizontal, groundAcceleration * dt);
            }
            else if (_isLaunched)
            {
                // Preserve BouncePad forward flight momentum when keys released; allow smooth mid-air steering when pressing WASD
                if (moveDir.sqrMagnitude > 0.001f)
                {
                    float keepSpeed = Mathf.Max(_horizontalVelocity.magnitude, baseSpeed * airMult);
                    _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, moveDir * keepSpeed, airAcceleration * 0.55f * dt);
                }
            }
            else
            {
                _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetHorizontal, airAcceleration * dt);
            }

            // Rotate character toward move direction
            if (moveDir.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(moveDir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSmoothSpeed * dt);
            }

            // Execute buffered jump if within coyote window
            if (_jumpBufferTimer > 0f && _coyoteTimer > 0f)
            {
                _verticalVelocity = jumpSpeed;
                if (moveDir.sqrMagnitude > 0.001f && jumpForwardBoost > 1f)
                {
                    float boosted = Mathf.Max(_horizontalVelocity.magnitude, baseSpeed) * jumpForwardBoost;
                    _horizontalVelocity = moveDir * boosted;
                }
                _jumpBufferTimer = 0f;
                _coyoteTimer = 0f;
                _isGrounded = false;
                ClearPlatformCarry();
            }

            // Variable jump height cut when releasing jump early
            if (jumpReleased && _verticalVelocity > 0f)
            {
                _verticalVelocity *= jumpCutMultiplier;
            }

            // Apply gravity
            if (_isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2.5f;
            }
            else
            {
                _verticalVelocity = Mathf.Max(terminalFallSpeed, _verticalVelocity - gravity * dt);
            }

            // Clear ground platform before Move (re-populated in OnControllerColliderHit)
            _groundTransform = null;
            _activeMovingPlatform = null;
            _activeRotatingPlatform = null;

            Vector3 frameDisplacement = (_horizontalVelocity + Vector3.up * _verticalVelocity) * dt;
            CollisionFlags flags = _cc.Move(frameDisplacement);

            _wasGrounded = _isGrounded;
            _isGrounded = (flags & CollisionFlags.Below) != 0 || _cc.isGrounded;

            if ((flags & CollisionFlags.Above) != 0 && _verticalVelocity > 0f)
            {
                _verticalVelocity = 0f;
            }

            // Try ledge climb when airborne and pressing forward or holding jump
            if (enableLedgeClimb && !_isGrounded && (_jumpHeld || moveInput.sqrMagnitude > 0.05f))
            {
                TryStartLedgeClimb(moveDir.sqrMagnitude > 0.05f ? moveDir : transform.forward);
            }

            UpdateVisualFeedback(dt, sprintHeld);
        }

        private void ReadInput(out Vector2 move, out bool sprint, out bool jumpPressed, out bool jumpReleased)
        {
            move = Vector2.zero;
            sprint = false;
            jumpPressed = false;
            jumpReleased = false;

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;

                sprint = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                jumpPressed = kb.spaceKey.wasPressedThisFrame;
                jumpReleased = kb.spaceKey.wasReleasedThisFrame;
                _jumpHeld = kb.spaceKey.isPressed;
            }

            var pad = Gamepad.current;
            if (pad != null)
            {
                Vector2 stick = pad.leftStick.ReadValue();
                if (stick.sqrMagnitude > 0.04f) move = stick;
                if (pad.leftStickButton.isPressed || pad.rightTrigger.ReadValue() > 0.3f) sprint = true;
                if (pad.buttonSouth.wasPressedThisFrame) jumpPressed = true;
                if (pad.buttonSouth.wasReleasedThisFrame) jumpReleased = true;
                if (pad.buttonSouth.isPressed) _jumpHeld = true;
            }

            if (move.sqrMagnitude > 1f) move.Normalize();
        }

        private Vector3 ComputeCameraRelativeDirection(Vector2 input)
        {
            if (input.sqrMagnitude < 0.001f) return Vector3.zero;

            Vector3 camForward = cameraTransform != null ? cameraTransform.forward : Vector3.forward;
            Vector3 camRight = cameraTransform != null ? cameraTransform.right : Vector3.right;
            camForward.y = 0f;
            camRight.y = 0f;
            camForward.Normalize();
            camRight.Normalize();

            Vector3 dir = camForward * input.y + camRight * input.x;
            return dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.zero;
        }

        private void ApplyPlatformCarry(float dt)
        {
            if (!_isGrounded) return;

            if (_activeMovingPlatform != null)
            {
                Vector3 delta = _activeMovingPlatform.LastFrameDelta;
                if (delta.sqrMagnitude > 1e-10f)
                {
                    _cc.Move(delta);
                }
            }

            if (_activeRotatingPlatform != null)
            {
                Vector3 delta = _activeRotatingPlatform.ComputePointDelta(transform.position);
                if (delta.sqrMagnitude > 1e-10f)
                {
                    _cc.Move(delta);
                }
                float yawDelta = _activeRotatingPlatform.LastFrameYawDelta;
                if (Mathf.Abs(yawDelta) > 0.0001f)
                {
                    transform.Rotate(0f, yawDelta, 0f, Space.World);
                }
            }
        }

        private void ClearPlatformCarry()
        {
            _groundTransform = null;
            _activeMovingPlatform = null;
            _activeRotatingPlatform = null;
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.normal.y > 0.55f)
            {
                _groundTransform = hit.collider.transform;
                _activeMovingPlatform = hit.collider.GetComponentInParent<MovingPlatform>();
                _activeRotatingPlatform = hit.collider.GetComponentInParent<RotatingPlatform>();
            }
        }

        private void TryStartLedgeClimb(Vector3 checkDir)
        {
            // Only grab ledges when near peak of jump or falling gently
            if (_verticalVelocity > jumpSpeed * 0.55f || _verticalVelocity < -16f) return;

            checkDir.y = 0f;
            if (checkDir.sqrMagnitude < 0.01f) return;
            checkDir.Normalize();

            Vector3 feetPos = transform.position;
            Vector3 chestOrigin = feetPos + Vector3.up * ledgeMinHeight;

            // 1. Check wall directly in front at chest height
            if (!Physics.Raycast(chestOrigin, checkDir, out RaycastHit wallHit, ledgeCheckDistance, climbableLayers, QueryTriggerInteraction.Ignore))
            {
                return;
            }

            // Only mantle mostly vertical faces
            if (Mathf.Abs(wallHit.normal.y) > 0.35f) return;

            // 2. Raycast downward from above the ledge to find the walkable top surface
            Vector3 probeTop = wallHit.point - wallHit.normal * 0.35f + Vector3.up * (ledgeMaxHeight - ledgeMinHeight + 0.3f);
            float downDist = ledgeMaxHeight - ledgeMinHeight + 0.35f;
            if (!Physics.Raycast(probeTop, Vector3.down, out RaycastHit topHit, downDist, climbableLayers, QueryTriggerInteraction.Ignore))
            {
                return;
            }

            // Must be reasonably flat surface
            if (topHit.normal.y < 0.65f) return;

            float ledgeDeltaY = topHit.point.y - feetPos.y;
            if (ledgeDeltaY < ledgeMinHeight || ledgeDeltaY > ledgeMaxHeight) return;

            // 3. Verify headroom at target landing spot
            Vector3 targetPos = topHit.point + Vector3.up * 0.04f;
            Vector3 capBottom = targetPos + Vector3.up * (_cc.radius + 0.08f);
            Vector3 capTop = targetPos + Vector3.up * (_cc.height - _cc.radius);
            if (Physics.CheckCapsule(capBottom, capTop, _cc.radius * 0.85f, climbableLayers, QueryTriggerInteraction.Ignore))
            {
                return;
            }

            // Start smooth mantle arc
            _isClimbing = true;
            _climbElapsed = 0f;
            _climbStartPos = transform.position;
            _climbMidPos = new Vector3(_climbStartPos.x, targetPos.y + 0.15f, _climbStartPos.z);
            _climbEndPos = targetPos;
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            ClearPlatformCarry();
        }

        private void UpdateLedgeClimb(float dt)
        {
            _climbElapsed += dt;
            float t = Mathf.Clamp01(_climbElapsed / ledgeClimbDuration);
            float smooth = t * t * (3f - 2f * t);

            // Quadratic Bezier: up first, then forward onto the roof/platform
            Vector3 a = Vector3.Lerp(_climbStartPos, _climbMidPos, smooth);
            Vector3 b = Vector3.Lerp(_climbMidPos, _climbEndPos, smooth);
            Vector3 nextPos = Vector3.Lerp(a, b, smooth);

            _cc.enabled = false;
            transform.position = nextPos;
            _cc.enabled = true;

            if (t >= 1f)
            {
                _isClimbing = false;
                _isGrounded = true;
                _verticalVelocity = -1f;
            }
        }

        private void UpdateVisualFeedback(float dt, bool sprintHeld)
        {
            if (visualRoot == null) return;

            // Running bob
            float speed = _horizontalVelocity.magnitude;
            if (_isGrounded && speed > 0.3f && !_isClimbing)
            {
                float freq = sprintHeld ? 13f : 9.5f;
                _bobPhase += dt * freq;
                float bobY = Mathf.Abs(Mathf.Sin(_bobPhase)) * 0.07f;
                visualRoot.localPosition = Vector3.Lerp(visualRoot.localPosition, _visualBaseLocalPos + Vector3.up * bobY, 18f * dt);
            }
            else
            {
                visualRoot.localPosition = Vector3.Lerp(visualRoot.localPosition, _visualBaseLocalPos, 14f * dt);
            }

            // Subtle jump / land squash-stretch
            Vector3 targetScale = _visualBaseLocalScale;
            if (!_isGrounded && !_isClimbing)
            {
                float stretch = Mathf.Clamp(_verticalVelocity * 0.012f, -0.08f, 0.1f);
                targetScale = new Vector3(
                    _visualBaseLocalScale.x * (1f - stretch * 0.5f),
                    _visualBaseLocalScale.y * (1f + stretch),
                    _visualBaseLocalScale.z * (1f - stretch * 0.5f)
                );
            }
            else if (_isGrounded && !_wasGrounded)
            {
                targetScale = new Vector3(_visualBaseLocalScale.x * 1.12f, _visualBaseLocalScale.y * 0.86f, _visualBaseLocalScale.z * 1.12f);
            }

            visualRoot.localScale = Vector3.Lerp(visualRoot.localScale, targetScale, 15f * dt);
        }

        public void Launch(Vector3 launchVelocity)
        {
            _isClimbing = false;
            _isGrounded = false;
            _isLaunched = true;
            _coyoteTimer = 0f;
            _jumpBufferTimer = 0f;
            ClearPlatformCarry();

            _horizontalVelocity = new Vector3(launchVelocity.x, 0f, launchVelocity.z) + _horizontalVelocity * 0.35f;
            _verticalVelocity = launchVelocity.y;
        }

        public void TeleportTo(Vector3 position, Quaternion rotation)
        {
            _isClimbing = false;
            _isLaunched = false;
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _coyoteTimer = 0f;
            _jumpBufferTimer = 0f;
            ClearPlatformCarry();

            _cc.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            _cc.enabled = true;
        }
    }
}
