using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;

[DefaultExecutionOrder(-50)]
[DisallowMultipleComponent]
public sealed class IntroSequenceController : MonoBehaviour
{
    private enum Stage
    {
        Entrance, Coin, EnemyApproach, EnemyJump, SpikeApproach, SpikeJump,
        ExitFollowing, ExitStatic, Objective, Transition
    }

    private const string GameplayScenePath = "Assets/_Project/Scenes/Phase1.unity";
    private const float ObjectiveHold = 2f;
    private const float FadeDuration = 2f;
    private const float SequenceTimeout = 24f;

    [SerializeField] private PlayerController2D player;
    [SerializeField] private SpriteRenderer playerSprite;
    [SerializeField] private Collectible2D coin;
    [SerializeField] private EnemyInteraction2D enemy;
    [SerializeField] private Collider2D spikes;
    [SerializeField] private Camera introCamera;
    [SerializeField] private float enemyJumpX;
    [SerializeField] private float spikeJumpX;
    [SerializeField] private float finalCameraX;
    [SerializeField] private float cameraHalfWidth = 8f;
    [SerializeField] private TextMeshProUGUI instructionText;
    [SerializeField] private Font instructionSourceFont;
    [SerializeField] private CanvasGroup fadeOverlay;

    private TMP_FontAsset instructionFont;
    private TMP_FontAsset punctuationFont;
    private Rigidbody2D playerBody;
    private CapsuleCollider2D playerCollider;
    private Stage stage;
    private float entranceCameraX;
    private double startedAt;
    private double objectiveShownAt;

    private void Awake()
    {
        Time.timeScale = 1f;
    }

    private void Start()
    {
        if (player == null || !player.IsIntroControlled || playerSprite == null || coin == null
            || enemy == null || spikes == null || introCamera == null || instructionText == null || fadeOverlay == null)
        {
            BeginTransition("The scene is missing a reference or the player is not set to intro control.");
            return;
        }

        playerBody = player.GetComponent<Rigidbody2D>();
        playerCollider = player.GetComponent<CapsuleCollider2D>();
        entranceCameraX = introCamera.transform.position.x;
        instructionText.text = string.Empty;
        fadeOverlay.alpha = 0f;
        if (!PrepareInstructionFont())
        {
            BeginTransition("The Kenney font could not render the objective punctuation.");
            return;
        }
        startedAt = Time.unscaledTimeAsDouble;
        player.SetIntroInput(1f);
    }

    private bool PrepareInstructionFont()
    {
        var bitmap = instructionText.font;
        if (bitmap == null)
            return false;
        if (bitmap.HasCharacter('!'))
            return true;
        if (instructionSourceFont == null)
            return false;

        // The corrected bitmap contains the menu glyphs. Take the missing glyph
        // from the same Kenney typeface without editing the shared menu atlas.
        punctuationFont = TMP_FontAsset.CreateFontAsset(instructionSourceFont, Mathf.RoundToInt(bitmap.faceInfo.pointSize),
            2, GlyphRenderMode.RASTER, 64, 64, AtlasPopulationMode.Dynamic, false);
        if (punctuationFont == null || !punctuationFont.TryAddCharacters("!"))
            return false;

        punctuationFont.atlasTexture.filterMode = FilterMode.Point;
        instructionFont = Instantiate(bitmap);
        instructionFont.fallbackFontAssetTable = new List<TMP_FontAsset> { punctuationFont };
        instructionText.font = instructionFont;
        return true;
    }

    private void OnDestroy()
    {
        if (instructionFont != null)
        {
            // TMP destroys the textures and material assigned to a font asset.
            // This clone only borrowed them from the shared bitmap.
            instructionFont.atlasTextures = null;
            instructionFont.material = null;
            Destroy(instructionFont);
        }
        if (punctuationFont != null)
            Destroy(punctuationFont);
    }

    private void FixedUpdate()
    {
        if (stage >= Stage.Objective)
            return;

        float x = playerBody.position.x;
        switch (stage)
        {
            case Stage.Entrance when x >= entranceCameraX:
                Show(Stage.Coin, "COLLECT COINS");
                break;

            case Stage.Coin when x >= enemyJumpX - 3f:
                if (coin.IsCollected)
                    Show(Stage.EnemyApproach, "JUMP ON ENEMIES");
                else
                    BeginTransition("The player missed the coin.");
                break;

            case Stage.EnemyApproach when x >= enemyJumpX && player.IsGrounded:
                player.SetIntroInput(1f, true);
                stage = Stage.EnemyJump;
                break;

            case Stage.EnemyJump:
                if (enemy.IsDefeated && player.IsGrounded)
                    Show(Stage.SpikeApproach, "OVERCOME OBSTACLES");
                else if (!enemy.IsDefeated && x > enemy.transform.position.x + 1f)
                    BeginTransition("The player missed the enemy stomp.");
                break;

            case Stage.SpikeApproach when x >= spikeJumpX && player.IsGrounded:
                player.SetIntroInput(1f, true);
                stage = Stage.SpikeJump;
                break;

            case Stage.SpikeJump:
                if (spikes.IsTouching(playerCollider))
                    BeginTransition("The player touched the spike trap.");
                else if (player.IsGrounded && playerCollider.bounds.min.x > spikes.bounds.max.x)
                    Show(Stage.ExitFollowing, string.Empty);
                break;
        }
    }

    private void LateUpdate()
    {
        double now = Time.unscaledTimeAsDouble;
        if (stage == Stage.Transition)
            return;
        if (stage == Stage.Objective)
        {
            if (now - objectiveShownAt >= ObjectiveHold)
                BeginTransition();
            return;
        }
        if (now - startedAt >= SequenceTimeout)
        {
            BeginTransition($"The sequence timed out during {stage}.");
            return;
        }

        if (stage > Stage.Entrance && stage < Stage.ExitStatic)
            FollowPlayer();

        if (stage == Stage.ExitStatic && playerSprite.bounds.min.x > finalCameraX + cameraHalfWidth)
        {
            player.SetIntroInput(0f);
            instructionText.rectTransform.anchoredPosition = Vector2.zero;
            Show(Stage.Objective, "REACH THE END\nBEFORE TIME RUNS OUT!");
            objectiveShownAt = now;
        }
    }

    private void FollowPlayer()
    {
        var position = introCamera.transform.position;
        float pixelsPerUnit = Mathf.Max(1f, introCamera.pixelHeight / (introCamera.orthographicSize * 2f));
        float targetX = player.transform.position.x;
        position.x = Mathf.Clamp(Mathf.Round(targetX * pixelsPerUnit) / pixelsPerUnit, entranceCameraX, finalCameraX);
        if (stage == Stage.ExitFollowing && targetX >= finalCameraX)
        {
            position.x = finalCameraX;
            stage = Stage.ExitStatic;
        }
        introCamera.transform.position = position;
    }

    private void Show(Stage next, string text)
    {
        stage = next;
        instructionText.text = text;
    }

    private void BeginTransition(string failure = null)
    {
        stage = Stage.Transition;
        if (failure != null)
        {
            Debug.LogError($"Intro sequence interrupted. {failure} Loading Phase1.", this);
            if (instructionText != null)
                instructionText.text = string.Empty;
        }

        if (player != null)
            player.SetIntroInput(0f);
        Time.timeScale = 1f;
        if (Application.CanStreamedLevelBeLoaded(GameplayScenePath))
            StartCoroutine(LoadGameplay());
        else
            Debug.LogError($"The intro destination is missing from the build: {GameplayScenePath}", this);
    }

    private IEnumerator LoadGameplay()
    {
        if (fadeOverlay != null)
            yield return MenuFade.FadeAndLoad(fadeOverlay, FadeDuration, GameplayScenePath, this);
        else
            yield return SceneManager.LoadSceneAsync(GameplayScenePath, LoadSceneMode.Single);
    }
}
