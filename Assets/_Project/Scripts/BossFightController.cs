using System;
using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(SpriteRenderer))]
public sealed class BossFightController : MonoBehaviour
{
    public enum FightState
    {
        Dormant, OpeningCutscene, Phase1Charge, Phase1Vulnerable, TransitionToPhase2,
        Phase2Jump, Phase2Vulnerable, TransitionToPhase3, Phase3Vulnerable,
        DefeatCutscene, Completed, GameOver, Phase1Ready
    }

    private const float LetterboxDuration = 0.5f;
    private const float MusicFadeDuration = 2f;
    private const float JumpLandingHold = 0.18f;
    private static readonly WaitForFixedUpdate PhysicsStep = new WaitForFixedUpdate();

    [Header("Scene")]
    [SerializeField] private BossArena2D arena;
    [SerializeField] private PlayerController2D player;
    [SerializeField] private LevelRun run;
    [SerializeField] private PlayerCameraFollow2D cameraFollow;
    [SerializeField] private CameraShake2D cameraShake;
    [SerializeField] private BossLetterbox letterbox;
    [SerializeField] private GameObject speechBubble;
    [SerializeField] private ParticleSystem activationBurst;
    [Header("Boss sprite frames")]
    [SerializeField] private Sprite idleAlternate;
    [SerializeField] private Sprite chargeSprite;
    [SerializeField] private Sprite jumpSprite;
    [SerializeField] private Color neutral = Color.white;
    [SerializeField] private Color hostile = new Color32(255, 51, 51, 255);
    [SerializeField] private Color freed = new Color32(166, 255, 166, 255);
    [SerializeField, Min(0.05f)] private float blinkInterval = 0.25f;
    [Header("Combat")]
    [SerializeField, Min(0f)] private float initialReactionTime = 1.5f;
    [SerializeField, Min(0.1f)] private float openingStandOff = 7.375f;
    [SerializeField, Min(0.1f)] private float chargeSpeed = 7.5f;
    [SerializeField, Min(2)] private int chargeTraversalCount = 4;
    [SerializeField, Min(0.1f)] private float vulnerableSeconds = 5f;
    [SerializeField] private float chargeLeftX = 193.875f;
    [SerializeField] private float jumpLeftX = 195.75f;
    [SerializeField] private float phase3RightX = 219f;
    [SerializeField, Min(0.1f)] private float jumpHeight = 3.25f;
    [SerializeField, Min(0.1f)] private float jumpDuration = 1.25f;
    [SerializeField, Min(1)] private int jumpTraversalCount = 3;
    [Header("Cinematics")]
    [SerializeField, Min(0f)] private float openingActivationHold = 0.75f;
    [SerializeField, Min(0.02f)] private float cameraPanDuration = 1.5f;
    [SerializeField, Min(0.02f)] private float firstKnockbackDuration = 1.25f;
    [SerializeField, Min(0.02f)] private float secondKnockbackDuration = 0.55f;
    [SerializeField, Min(0.02f)] private float finalKnockbackDuration = 0.85f;
    [SerializeField, Min(0.02f)] private float platformRiseDuration = 1.05f;
    [SerializeField, Min(0.02f)] private float platformDropDuration = 1.6f;
    [SerializeField, Min(0f)] private float impactShakePixels = 3f;
    [SerializeField, Min(0f)] private float impactShakeDuration = 0.25f;
    [SerializeField, Min(0.1f)] private float transformationDuration = 3f;
    [SerializeField, Min(1)] private int transformationHops = 3;

    private Rigidbody2D body;
    private BoxCollider2D hitbox;
    private SpriteRenderer sprite;
    private Sprite idleSprite;
    private Rigidbody2D playerBody;
    private PlayerHealth2D health;
    private float chargeRightX;
    private float bossFootOffset;
    private float playerFootOffset;
    private double stateStarted;
    private float stateTime;
    private float movementTime;
    private Vector2 jumpStart;
    private Vector2 jumpEnd;
    private int legsRemaining;
    private int jumpStation;
    private int jumpDirection;
    private bool movingRight;
    private bool contactDamaged;

    public FightState State { get; private set; }
    public event Action BossFightCompleted;

    private bool IsVulnerable => State is FightState.Phase1Vulnerable
        or FightState.Phase2Vulnerable or FightState.Phase3Vulnerable;
    private bool IsCombat => IsVulnerable || State is FightState.Phase1Ready or FightState.Phase1Charge or FightState.Phase2Jump;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        hitbox = GetComponent<BoxCollider2D>();
        sprite = GetComponent<SpriteRenderer>();
        idleSprite = sprite.sprite;
        playerBody = player.GetComponent<Rigidbody2D>();
        health = player.GetComponent<PlayerHealth2D>();
        health.Died += StopForGameOver;
        chargeRightX = body.position.x;
        bossFootOffset = hitbox.size.y * 0.5f - hitbox.offset.y;
        hitbox.enabled = false;
        SetState(FightState.Dormant);
    }

    private void OnDestroy()
    {
        if (health != null)
            health.Died -= StopForGameOver;
    }

    internal bool TryStart(Rigidbody2D entrant)
    {
        if (State != FightState.Dormant || entrant != playerBody || Time.timeScale == 0f || health.CurrentHealth == 0)
            return false;

        LockCinematic(FightState.OpeningCutscene);
        StartCoroutine(OpenFight());
        return true;
    }

    private void FixedUpdate()
    {
        stateTime = (float)(Time.fixedTimeAsDouble - stateStarted);
        switch (State)
        {
            case FightState.Dormant:
            case FightState.Completed:
                ShowIdle();
                break;
            case FightState.Phase1Ready:
                ShowIdle();
                if (stateTime >= initialReactionTime)
                    StartCharge();
                break;
            case FightState.Phase1Charge:
                UpdateCharge();
                break;
            case FightState.Phase2Jump:
                UpdateJumps();
                break;
            case FightState.Phase1Vulnerable:
            case FightState.Phase2Vulnerable:
            case FightState.Phase3Vulnerable:
                UpdateVulnerability();
                break;
        }
    }

    private void OnCollisionEnter2D(Collision2D collision) => Interact(collision);
    private void OnCollisionStay2D(Collision2D collision) => Interact(collision);

    private void OnCollisionExit2D(Collision2D collision)
    {
        if (collision.rigidbody == playerBody)
            contactDamaged = false;
    }

    private void Interact(Collision2D collision)
    {
        if (!IsCombat || collision.rigidbody != playerBody || health.CurrentHealth == 0 || Time.timeScale == 0f)
            return;

        if (IsVulnerable && EnemyInteraction2D.CanStomp(collision, player, hitbox.bounds))
        {
            var next = State switch
            {
                FightState.Phase1Vulnerable => FightState.TransitionToPhase2,
                FightState.Phase2Vulnerable => FightState.TransitionToPhase3,
                _ => FightState.DefeatCutscene
            };
            LockCinematic(next);
            StartCoroutine(PlayStompCinematic(next));
            return;
        }

        if (!contactDamaged)
        {
            var direction = playerBody.position.x < body.position.x ? -1f : 1f;
            contactDamaged = health.TryTakeDamage(1, new Vector2(direction * 4f, 3.5f));
        }
    }

    private void LockCinematic(FightState state)
    {
        SetState(state);
        hitbox.enabled = false;
        player.LockForBossCinematic();
        health.BossCinematicProtected = true;
        run.BossCinematicLocked = true;
        playerFootOffset = playerBody.position.y - player.FootPosition.y;
    }

    private void ReleaseCinematic()
    {
        contactDamaged = false;
        hitbox.enabled = true;
        player.UnlockBossCinematic();
        health.BossCinematicProtected = false;
        run.BossCinematicLocked = false;
    }

    private void StopForGameOver(Vector3 position)
    {
        if (State == FightState.Dormant)
            return;

        StopAllCoroutines();
        if (State == FightState.OpeningCutscene)
            AudioManager.Instance?.CancelMusicFade();
        hitbox.enabled = false;
        SetState(FightState.GameOver);
        letterbox.SetVisibleAmount(0f);
        health.BossCinematicProtected = false;
        run.BossCinematicLocked = false;
        if (player.BossCinematicLocked)
            player.UnlockBossCinematic(restoreInput: false);
    }

    private IEnumerator OpenFight()
    {
        var audio = AudioManager.Instance;
        var stopX = chargeRightX - openingStandOff;
        var elapsed = 0f;
        while (elapsed < MusicFadeDuration || playerBody.position.x < stopX - 0.06f || !player.IsGrounded)
        {
            elapsed += Time.deltaTime;
            letterbox.SetVisibleAmount(Mathf.Clamp01(elapsed / LetterboxDuration));
            audio?.SetMusicFadeProgress(elapsed / MusicFadeDuration, keepGameplaySfx: true);
            player.SetBossWalkInput(Mathf.Clamp01((stopX - playerBody.position.x) * 2.5f));
            ShowIdle();
            yield return null;
        }

        player.SetBossWalkInput(0f);
        audio?.StopMusic();
        audio?.CancelMusicFade();
        Activate();
        yield return new WaitForSeconds(openingActivationHold);
        cameraFollow.BeginBossView(arena.CameraFraming);
        yield return Animate(cameraPanDuration, cameraFollow.SetBossViewProgress);
        yield return Animate(LetterboxDuration, t => letterbox.SetVisibleAmount(1f - t));
        SetState(FightState.Phase1Ready);
        ReleaseCinematic();
        audio?.PlayMusic(MusicId.BossBattle);
    }

    private IEnumerator PlayStompCinematic(FightState next)
    {
        AudioManager.Instance?.PlaySFX(SoundId.PlayerDamage);
        sprite.color = neutral;
        sprite.sprite = idleSprite;

        // Hold the exact contact pose while the bars slide in.
        yield return PhysicsStep;
        player.SetBossCinematicPose(playerBody.position, Vector2.zero, false);
        yield return Animate(LetterboxDuration, letterbox.SetVisibleAmount);

        if (next == FightState.DefeatCutscene)
        {
            var center = arena.LowStand(1);
            yield return KnockPlayerTo(center.x, center.y, finalKnockbackDuration, 1.65f);
            arena.RetireLowHazards();
            yield return TransformBoss();
            SetState(FightState.Completed);
            speechBubble.SetActive(true);
            BossFightCompleted?.Invoke();
            yield break;
        }

        if (next == FightState.TransitionToPhase2)
        {
            yield return KnockPlayerTo(arena.PlatformX(0), arena.FloorY, firstKnockbackDuration, 2.15f);
            yield return BossHop(BossOn(chargeRightX, arena.FloorY), 0.85f, 2.65f);
            AudioManager.Instance?.PlaySFX(SoundId.GameOverButtonImpact);
            cameraShake.BeginShake(impactShakeDuration, impactShakePixels);
            yield return AnimatePhysics(platformRiseDuration, t =>
            {
                var surface = Mathf.SmoothStep(arena.FloorY, arena.RaisedSurface, t);
                arena.SetPlatforms(surface, 0f);
                SetPlayerStanding(arena.PlatformX(0), surface);
                body.position = BossOn(chargeRightX, surface);
            });
            arena.EnableRaisedSpikes();
            Activate();
            yield return Animate(LetterboxDuration, t => letterbox.SetVisibleAmount(1f - t));
            StartJumps(false);
        }
        else
        {
            yield return KnockPlayerTo(arena.PlatformX(0), arena.RaisedSurface, secondKnockbackDuration, 0.95f);
            arena.DisarmRaisedSpikes();
            var takeoff = body.position;
            var landing = BossOn(phase3RightX, arena.LowStand(2).y);
            BeginHop();
            yield return AnimatePhysics(platformDropDuration, t =>
            {
                var drop = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.13f, 0.85f, t));
                arena.SetPlatforms(arena.RaisedSurface, drop);
                var stand = arena.PlatformPosition(0);
                SetPlayerStanding(stand.x, stand.y);
                body.position = Arc(takeoff, landing, t, 2.35f);
            });
            arena.RevealLowHazards();
            sprite.sprite = idleSprite;
            yield return Animate(LetterboxDuration, t =>
            {
                letterbox.SetVisibleAmount(1f - t);
                SetBlink(t * LetterboxDuration);
            });
            SetState(FightState.Phase3Vulnerable);
        }

        ReleaseCinematic();
    }

    private void StartCharge()
    {
        SetState(FightState.Phase1Charge);
        movingRight = false;
        // The cinematic lift starts on the right, so the final charge has to end there.
        legsRemaining = chargeTraversalCount + chargeTraversalCount % 2;
    }

    private void UpdateCharge()
    {
        var goal = movingRight ? chargeRightX : chargeLeftX;
        if (Mathf.Abs(body.position.x - goal) <= 0.001f)
        {
            if (--legsRemaining == 0)
            {
                SetState(FightState.Phase1Vulnerable);
                return;
            }

            movingRight = !movingRight;
            goal = movingRight ? chargeRightX : chargeLeftX;
        }

        var x = Mathf.MoveTowards(body.position.x, goal, chargeSpeed * Time.fixedDeltaTime);
        body.MovePosition(BossOn(x, arena.FloorY));
        sprite.sprite = Mathf.FloorToInt(stateTime * 12f) % 2 == 0 ? chargeSprite : idleSprite;
        sprite.flipX = movingRight;
    }

    private void StartJumps(bool retry)
    {
        SetState(FightState.Phase2Jump);
        // Round up to the parity that returns to the stomp setup on the left.
        var needsReturn = (jumpTraversalCount % 2 == 0) != retry;
        legsRemaining = (jumpTraversalCount + (needsReturn ? 1 : 0)) * 2;
        jumpStation = retry ? 0 : 2;
        jumpDirection = retry ? 1 : -1;
        PrepareJump();
    }

    private void PrepareJump()
    {
        jumpStart = body.position;
        jumpStation += jumpDirection;
        var x = jumpStation switch
        {
            0 => jumpLeftX,
            1 => arena.PlatformX(1),
            _ => chargeRightX
        };
        jumpEnd = BossOn(x, arena.RaisedSurface);
        if (jumpStation != 1)
            jumpDirection = -jumpDirection;
        movementTime = -JumpLandingHold;
        sprite.flipX = jumpEnd.x > jumpStart.x;
    }

    private void UpdateJumps()
    {
        if (movementTime >= jumpDuration)
        {
            if (--legsRemaining == 0)
            {
                SetState(FightState.Phase2Vulnerable);
                return;
            }

            PrepareJump();
        }

        var previousTime = movementTime;
        movementTime = Mathf.Min(jumpDuration, movementTime + Time.fixedDeltaTime);
        if (movementTime < 0f)
        {
            ShowIdle();
            return;
        }

        if (previousTime < 0f)
            BeginHop();
        body.MovePosition(Arc(jumpStart, jumpEnd, movementTime / jumpDuration, jumpHeight));
    }

    private void UpdateVulnerability()
    {
        if (State != FightState.Phase3Vulnerable && stateTime >= vulnerableSeconds)
        {
            Activate();
            if (State == FightState.Phase1Vulnerable)
                StartCharge();
            else
                StartJumps(true);
            return;
        }

        SetBlink(stateTime);
        ShowIdle();
    }

    private void Activate()
    {
        sprite.color = hostile;
        AudioManager.Instance?.PlaySFX(SoundId.MenuConfirm);
        var burst = Instantiate(activationBurst, body.position, Quaternion.identity);
        var particles = burst.main;
        var colors = new Gradient { mode = GradientMode.Fixed };
        colors.SetKeys(
            new[] { new GradientColorKey(neutral, 0f), new GradientColorKey(hostile, 0.5f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        particles.startColor = new ParticleSystem.MinMaxGradient(colors) { mode = ParticleSystemGradientMode.RandomColor };
        particles.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.28f);
        burst.Play();
    }

    private IEnumerator TransformBoss()
    {
        var hopDuration = transformationDuration / transformationHops;
        var origin = body.position;
        var blinkElapsed = 0f;
        var red = false;
        for (var hop = 0; hop < transformationHops; hop++)
        {
            BeginHop();
            var hopIndex = hop;
            yield return AnimatePhysics(hopDuration, t =>
            {
                var interval = Mathf.Lerp(0.35f, 0.10f, (hopIndex + t) / transformationHops);
                blinkElapsed += Time.fixedDeltaTime;
                if (blinkElapsed >= interval)
                {
                    blinkElapsed -= interval;
                    red = !red;
                    sprite.color = red ? hostile : neutral;
                }

                body.position = Arc(origin, origin, t, 0.75f);
            });
        }

        sprite.color = freed;
        AudioManager.Instance?.PlaySFX(SoundId.ShieldPickup);
    }

    private IEnumerator BossHop(Vector2 target, float duration, float height)
    {
        var origin = body.position;
        BeginHop();
        yield return AnimatePhysics(duration, t => body.position = Arc(origin, target, t, height));
        sprite.sprite = idleSprite;
    }

    private void BeginHop()
    {
        sprite.sprite = jumpSprite;
        AudioManager.Instance?.PlaySFX(SoundId.PlayerJump);
    }

    private IEnumerator KnockPlayerTo(float x, float surface, float duration, float height)
    {
        var origin = playerBody.position;
        var goal = PlayerOn(x, surface);
        yield return AnimatePhysics(duration, t =>
        {
            var next = Arc(origin, goal, t, height);
            var velocity = (next - playerBody.position) / Time.fixedDeltaTime;
            player.SetBossCinematicPose(next, t < 1f ? velocity : Vector2.zero, t >= 1f);
        });
    }

    private Vector2 BossOn(float x, float surface) => new Vector2(x, surface + bossFootOffset);
    private Vector2 PlayerOn(float x, float surface) => new Vector2(x, surface + playerFootOffset + 0.005f);

    private void SetPlayerStanding(float x, float surface)
        => player.SetBossCinematicPose(PlayerOn(x, surface), Vector2.zero, true);

    private void SetState(FightState state)
    {
        State = state;
        stateStarted = Time.fixedTimeAsDouble;
        stateTime = 0f;
        sprite.sprite = idleSprite;
    }

    private void SetBlink(float elapsed)
        => sprite.color = Mathf.FloorToInt(elapsed / blinkInterval) % 2 == 0 ? hostile : neutral;

    private void ShowIdle()
        => sprite.sprite = Mathf.FloorToInt(stateTime * 2f) % 2 == 0 ? idleSprite : idleAlternate;

    private static Vector2 Arc(Vector2 start, Vector2 end, float t, float height)
        => Vector2.Lerp(start, end, t) + Vector2.up * (4f * height * t * (1f - t));

    private static IEnumerator Animate(float duration, Action<float> setProgress)
    {
        var start = Time.time;
        float progress;
        do
        {
            progress = Mathf.Clamp01((Time.time - start) / duration);
            setProgress(progress);
            if (progress < 1f)
                yield return null;
        } while (progress < 1f);
    }

    private static IEnumerator AnimatePhysics(float duration, Action<float> setProgress)
    {
        var elapsed = 0f;
        while (elapsed < duration)
        {
            yield return PhysicsStep;
            elapsed += Time.fixedDeltaTime;
            setProgress(Mathf.Clamp01(elapsed / duration));
        }
    }
}
