using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(CapsuleCollider2D))]
public sealed class PlayerController2D : MonoBehaviour
{
    [SerializeField] private InputActionAsset inputActions;
    [SerializeField, Min(0.1f)] private float movementSpeed = 6f;
    [SerializeField, Min(0.1f)] private float acceleration = 70f;
    [SerializeField, Min(0.1f)] private float deceleration = 100f;
    [SerializeField, Min(0.1f)] private float jumpSpeed = 13.634515f;
    [SerializeField, Min(0f)] private float coyoteTime = 0.12f;
    [SerializeField] private LayerMask groundLayers;
    [SerializeField, Min(0.001f)] private float groundCheckDistance = 0.06f;
    [SerializeField, Min(0f)] private float knockbackDuration = 0.15f;
    [SerializeField, Min(0.1f)] private float landingDustMinSpeed = 2f;
    [SerializeField, Min(0.02f)] private float footstepInterval = 0.24f;
    [SerializeField] private bool introControlled;

    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[8];
    private readonly ContactPoint2D[] landingContacts = new ContactPoint2D[8];
    private Rigidbody2D body;
    private CapsuleCollider2D bodyCollider;
    private MovingPlatform2D supportingPlatform;
    private ContactFilter2D groundFilter;
    private InputActionAsset runtimeActions;
    private InputAction moveAction;
    private InputAction jumpAction;
    private float horizontalInput;
    private bool jumpRequested;
    private bool jumpAvailable;
    private bool gameplayPaused;
    private bool menuInputSuspended;
    private bool restoreMoveAction;
    private bool restoreJumpAction;
    private double coyoteUntil = double.NegativeInfinity;
    private double knockbackUntil = double.NegativeInfinity;
    private bool airborneForLanding;
    private float landingDescentSpeed;
    private Rigidbody2D previousFootstepSupport;
    private float previousFootstepX;
    private float previousSupportX;
    private float footstepElapsed;
    private bool hasFootstepSample;
    private bool scriptedCinematicPose;
    private Vector2 cinematicVelocity;

    public Vector2 Velocity => scriptedCinematicPose ? cinematicVelocity : body.linearVelocity;
    public InputAction JumpAction => jumpAction;
    public Vector2 PrePhysicsVelocity { get; private set; }
    public float JumpSpeed => jumpSpeed;
    public bool IsGrounded { get; private set; }
    public Vector2 PreviousFootPosition { get; private set; }
    public Vector2 FootPosition => new Vector2(bodyCollider.bounds.center.x, bodyCollider.bounds.min.y);
    public event Action<Vector2> GroundJumped;
    public event Action<Vector2> Landed;

    internal bool IsIntroControlled => introControlled;
    internal bool BossCinematicLocked { get; private set; }

    internal void SetIntroInput(float movement, bool jump = false)
    {
        if (!introControlled)
            return;

        horizontalInput = movement;
        jumpRequested = jump;
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<CapsuleCollider2D>();
        PreviousFootPosition = FootPosition;
        groundFilter = new ContactFilter2D { useTriggers = false };
        groundFilter.SetLayerMask(groundLayers);
        if (introControlled)
            return;

        runtimeActions = Instantiate(inputActions);
        moveAction = runtimeActions.FindAction("Player/Move", true);
        jumpAction = runtimeActions.FindAction("Player/Jump", true);
    }

    private void OnEnable()
    {
        knockbackUntil = double.NegativeInfinity;
        horizontalInput = 0f;
        jumpRequested = false;
        jumpAvailable = false;
        coyoteUntil = double.NegativeInfinity;
        if (introControlled)
            return;

        jumpAction.performed += RequestJump;
        if (!menuInputSuspended)
        {
            moveAction.Enable();
            if (restoreJumpAction)
                RestoreJumpWhenReleased();
            else
                jumpAction.Enable();
        }
    }

    private void OnDisable()
    {
        knockbackUntil = double.NegativeInfinity;
        if (!introControlled)
        {
            jumpAction.performed -= RequestJump;
            moveAction.Disable();
            jumpAction.Disable();
        }
        horizontalInput = 0f;
        jumpRequested = false;
        IsGrounded = false;
        jumpAvailable = false;
        coyoteUntil = double.NegativeInfinity;
        airborneForLanding = false;
        ResetFootsteps();
        body.linearVelocity = new Vector2(0f, body.linearVelocity.y);
    }

    private void OnDestroy()
    {
        if (runtimeActions != null)
            Destroy(runtimeActions);
    }

    private void Update()
    {
        if (introControlled || gameplayPaused || menuInputSuspended || BossCinematicLocked)
            return;

        if (restoreJumpAction)
            RestoreJumpWhenReleased();

        horizontalInput = Mathf.Clamp(moveAction.ReadValue<Vector2>().x, -1f, 1f);
    }

    private void FixedUpdate()
    {
        if (gameplayPaused || scriptedCinematicPose)
            return;

        PreviousFootPosition = FootPosition;
        var wasGrounded = IsGrounded;
        IsGrounded = CheckGrounded(out var ground);
        if (IsGrounded)
        {
            jumpAvailable = true;
        }
        else if (wasGrounded && jumpAvailable)
        {
            coyoteUntil = Time.fixedTimeAsDouble + coyoteTime;
        }
        var velocity = body.linearVelocity;
        var landed = ObserveLanding(ground, velocity.y);
        var jumped = false;
        var jumpedFromGround = false;
        var isKnockedBack = Time.fixedTimeAsDouble < knockbackUntil;
        if (IsGrounded && supportingPlatform != null && !isKnockedBack)
            velocity.y = supportingPlatform.Velocity.y;
        if (!isKnockedBack)
        {
            var targetSpeed = horizontalInput * movementSpeed;
            var speedChange = Mathf.Abs(targetSpeed) > 0.01f ? acceleration : deceleration;
            velocity.x = Mathf.MoveTowards(velocity.x, targetSpeed, speedChange * Time.fixedDeltaTime);
        }

        if (!isKnockedBack && jumpRequested && jumpAvailable && (IsGrounded || Time.fixedTimeAsDouble < coyoteUntil))
        {
            jumped = true;
            jumpedFromGround = IsGrounded;
            velocity.y = jumpSpeed;
            IsGrounded = false;
            jumpAvailable = false;
            coyoteUntil = double.NegativeInfinity;
        }

        jumpRequested = false;
        body.linearVelocity = velocity;
        PrePhysicsVelocity = velocity;

        if (landed)
        {
            Landed?.Invoke(PreviousFootPosition);
            AudioManager.Instance?.PlaySFX(SoundId.PlayerLand);
        }
        if (jumpedFromGround)
            GroundJumped?.Invoke(PreviousFootPosition);
        if (jumped)
            AudioManager.Instance?.PlaySFX(SoundId.PlayerJump);

        UpdateFootsteps(ground, isKnockedBack);
    }

    public void Bounce()
    {
        knockbackUntil = double.NegativeInfinity;
        body.linearVelocity = new Vector2(PrePhysicsVelocity.x, jumpSpeed);
        ResetJumpState();
    }

    public void ApplyKnockback(Vector2 velocity)
    {
        if (velocity == Vector2.zero)
            return;

        body.linearVelocity = velocity;
        knockbackUntil = Time.fixedTimeAsDouble + knockbackDuration;
        ResetJumpState();
    }

    private void ResetJumpState()
    {
        jumpRequested = false;
        IsGrounded = false;
        jumpAvailable = false;
        coyoteUntil = double.NegativeInfinity;
        supportingPlatform = null;
        airborneForLanding = false;
        ResetFootsteps();
    }

    public void SetGameplayPaused(bool paused)
    {
        gameplayPaused = paused;
        horizontalInput = 0f;
        ResetJumpState();
    }

    internal void LockForBossCinematic()
    {
        BossCinematicLocked = true;
        SetMenuInputSuspended(true);
        knockbackUntil = double.NegativeInfinity;
        ResetJumpState();
    }

    internal void SetBossWalkInput(float movement) => horizontalInput = movement;

    internal void SetBossCinematicPose(Vector2 position, Vector2 velocity, bool grounded)
    {
        if (!scriptedCinematicPose)
        {
            body.linearVelocity = Vector2.zero;
            body.bodyType = RigidbodyType2D.Kinematic;
            scriptedCinematicPose = true;
        }

        body.position = position;
        IsGrounded = grounded;
        cinematicVelocity = velocity;
    }

    internal void UnlockBossCinematic(bool restoreInput = true)
    {
        if (scriptedCinematicPose)
        {
            body.bodyType = RigidbodyType2D.Dynamic;
            body.linearVelocity = Vector2.zero;
            scriptedCinematicPose = false;
        }

        BossCinematicLocked = false;
        ResetJumpState();
        if (restoreInput)
            SetMenuInputSuspended(false);
    }

    internal void RecoverFromBossPit(Vector2 position)
    {
        body.linearVelocity = Vector2.zero;
        body.position = position;
        knockbackUntil = double.NegativeInfinity;
        ResetJumpState();
    }

    public void SetMenuInputSuspended(bool suspended)
    {
        if (introControlled || menuInputSuspended == suspended)
            return;

        menuInputSuspended = suspended;
        jumpRequested = false;
        horizontalInput = 0f;
        ResetFootsteps();
        if (suspended)
        {
            restoreMoveAction = moveAction.enabled;
            restoreJumpAction |= jumpAction.enabled;
            moveAction.Disable();
            jumpAction.Disable();
        }
        else if (isActiveAndEnabled)
        {
            if (restoreMoveAction)
                moveAction.Enable();
            if (restoreJumpAction)
                RestoreJumpWhenReleased();
        }
    }

    private void RestoreJumpWhenReleased()
    {
        foreach (var control in jumpAction.controls)
        {
            if (control is ButtonControl button && button.isPressed)
            {
                restoreJumpAction = true;
                return;
            }
        }

        restoreJumpAction = false;
        jumpAction.Enable();
    }

    private void RequestJump(InputAction.CallbackContext context)
    {
        if (!gameplayPaused && !menuInputSuspended && !BossCinematicLocked)
            jumpRequested = true;
    }

    private void UpdateFootsteps(Collider2D ground, bool isKnockedBack)
    {
        var audio = AudioManager.Instance;
        if (audio == null || !audio.GameplayAudible || !IsGrounded || (menuInputSuspended && !BossCinematicLocked)
            || isKnockedBack || Mathf.Abs(horizontalInput) < 0.1f)
        {
            ResetFootsteps();
            return;
        }

        var support = ground.attachedRigidbody;
        var supportX = support != null ? support.position.x : 0f;
        var playerX = body.position.x;
        var relativeDelta = (playerX - previousFootstepX) - (supportX - previousSupportX);
        var moving = hasFootstepSample && support == previousFootstepSupport
            && relativeDelta * Mathf.Sign(horizontalInput) > 0.15f * Time.fixedDeltaTime;
        previousFootstepSupport = support;
        previousFootstepX = playerX;
        previousSupportX = supportX;
        hasFootstepSample = true;

        footstepElapsed = moving ? footstepElapsed + Time.fixedDeltaTime : 0f;
        if (footstepElapsed >= footstepInterval)
        {
            audio.PlaySFX(SoundId.PlayerFootstep);
            footstepElapsed = 0f;
        }
    }

    private void ResetFootsteps()
    {
        hasFootstepSample = false;
        footstepElapsed = 0f;
        previousFootstepSupport = null;
    }

    private bool ObserveLanding(Collider2D ground, float verticalSpeed)
    {
        if (ground == null)
        {
            airborneForLanding = true;
            landingDescentSpeed = 0f;
            return false;
        }

        if (!airborneForLanding)
            return false;

        // Keep the approach speed while the ground probe is near the platform. The
        // solver or platform follow may have already changed the current velocity.
        var supportSpeed = supportingPlatform != null ? supportingPlatform.Velocity.y : 0f;
        var descentSpeed = supportSpeed - Mathf.Min(verticalSpeed, PrePhysicsVelocity.y);
        landingDescentSpeed = Mathf.Max(landingDescentSpeed, descentSpeed);
        var count = bodyCollider.GetContacts(groundFilter, landingContacts);
        for (var i = 0; i < count; i++)
        {
            var contact = landingContacts[i];
            if (contact.collider != ground || contact.normal.y < 0.7f)
                continue;

            airborneForLanding = false;
            return landingDescentSpeed >= landingDustMinSpeed;
        }

        return false;
    }

    private bool CheckGrounded(out Collider2D ground)
    {
        ground = null;
        var previousPlatform = supportingPlatform;
        supportingPlatform = null;
        var count = bodyCollider.Cast(Vector2.down, groundFilter, groundHits, groundCheckDistance);
        var footHeight = bodyCollider.bounds.min.y + groundCheckDistance;

        for (var i = 0; i < count; i++)
        {
            var hit = groundHits[i];
            if (hit.normal.y < 0.7f || hit.point.y > footHeight)
                continue;

            var platform = hit.rigidbody != null ? hit.rigidbody.GetComponent<MovingPlatform2D>() : null;
            var supportVelocity = platform != null ? platform.Velocity.y : 0f;
            if (body.linearVelocity.y - supportVelocity > 0.1f
                && !(IsGrounded && platform != null && platform == previousPlatform))
                continue;

            supportingPlatform = platform;
            ground = hit.collider;
            return true;
        }

        return false;
    }
}
