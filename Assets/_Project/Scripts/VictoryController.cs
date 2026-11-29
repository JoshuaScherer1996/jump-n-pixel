using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class VictoryController : MonoBehaviour
{
    private enum VictoryState
    {
        Inactive, FinalHold, GreenTransition, TitleReveal, ResultReveal, ConvertingTime,
        FinalScore, ButtonReveal, AwaitingInput, ReturningToMainMenu
    }

    public readonly struct VictoryResult
    {
        public int InitialScore { get; }
        public int RemainingSeconds { get; }
        public long FinalScore { get; }

        internal VictoryResult(int score, int remainingSeconds)
        {
            InitialScore = Math.Max(0, score);
            RemainingSeconds = Math.Max(0, remainingSeconds);
            FinalScore = (long)InitialScore + RemainingSeconds;
        }
    }

    [SerializeField] private BossFightController boss;
    [SerializeField] private PlayerHealth2D playerHealth;
    [SerializeField] private LevelRun levelRun;
    [SerializeField] private LevelScore levelScore;
    [SerializeField] private EventSystem eventSystem;
    [SerializeField] private InputSystemUIInputModule inputModule;
    [SerializeField] private GraphicRaycaster victoryCanvas;
    [SerializeField] private Image greenOverlay;
    [SerializeField] private GameObject title;
    [SerializeField] private GameObject resultPanel;
    [SerializeField] private TMP_Text scoreValue;
    [SerializeField] private TMP_Text timeMinutes;
    [SerializeField] private TMP_Text timeSeconds;
    [SerializeField] private MenuButton mainMenuButton;
    [SerializeField] private CanvasGroup fadeOverlay;

    [SerializeField, Min(0f)] private float finalHoldDuration = 2f;
    [SerializeField, Min(0f)] private float wipeDuration = 2f;
    [SerializeField, Min(0f)] private float revealInterval = 0.5f;
    [SerializeField, Min(1f)] private float pointsPerSecond = 40f;
    [SerializeField, Range(1f, 20f)] private float counterTicksPerSecond = 18f;
    [SerializeField, Min(0f)] private float fadeDuration = 2f;
    [SerializeField] private string mainMenuScenePath = "Assets/_Project/Scenes/MainMenu.unity";

    private VictoryState state;
    private InputActionReference submit;
    private InputActionReference click;
    private bool deselectOnBackgroundClick;
    private float previousTimeScale;

    public VictoryResult? Result { get; private set; }

    private void Awake()
    {
        submit = inputModule.submit;
        click = inputModule.leftClick;
        deselectOnBackgroundClick = inputModule.deselectOnBackgroundClick;
        victoryCanvas.gameObject.SetActive(false);
    }

    private void OnEnable()
    {
        boss.BossFightCompleted += BeginVictory;
        mainMenuButton.onClick.AddListener(ReturnToMainMenu);
    }

    private void OnDisable()
    {
        if (boss != null)
            boss.BossFightCompleted -= BeginVictory;
        if (mainMenuButton != null)
            mainMenuButton.onClick.RemoveListener(ReturnToMainMenu);

        if (state == VictoryState.Inactive)
            return;

        StopAllCoroutines();
        AudioManager.Instance?.StopVictoryCounter();
        LockMenuInput();
    }

    private void OnDestroy()
    {
        if (Result.HasValue)
            Time.timeScale = previousTimeScale;
    }

    private void BeginVictory()
    {
        // Game Over is accepted on death. The completed boss retains its cinematic
        // protections, including the player's death guard and the run timer lock.
        if (state != VictoryState.Inactive || boss.State != BossFightController.FightState.Completed
            || playerHealth.CurrentHealth <= 0)
            return;

        state = VictoryState.FinalHold;
        Result = new VictoryResult(levelScore.Score, levelRun.DisplayedSeconds);
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        LockMenuInput();
        StartCoroutine(Reveal(Result.Value));
    }

    private IEnumerator Reveal(VictoryResult result)
    {
        yield return WaitForStage(finalHoldDuration);

        state = VictoryState.GreenTransition;
        SetWipeProgress(0f);
        victoryCanvas.gameObject.SetActive(true);
        var audio = AudioManager.Instance;
        var startedAt = Time.unscaledTimeAsDouble;
        while (Time.unscaledTimeAsDouble - startedAt < wipeDuration)
        {
            var progress = (float)((Time.unscaledTimeAsDouble - startedAt) / wipeDuration);
            SetWipeProgress(progress);
            audio?.SetMusicFadeProgress(progress);
            yield return null;
        }

        SetWipeProgress(1f);
        audio?.SetMusicFadeProgress(1f);
        audio?.StopMusic();
        audio?.CancelMusicFade();
        state = VictoryState.TitleReveal;
        title.SetActive(true);
        audio?.PlayMusic(MusicId.Victory);
        PlayRevealSound();
        yield return WaitForStage(revealInterval);

        state = VictoryState.ResultReveal;
        SetDisplayedResult(result, 0);
        resultPanel.SetActive(true);
        PlayRevealSound();
        yield return WaitForStage(revealInterval);

        if (result.RemainingSeconds > 0)
            yield return ConvertTime(result);

        state = VictoryState.FinalScore;
        audio?.StopVictoryCounter();
        audio?.PlaySFX(SoundId.MenuConfirm);
        yield return WaitForStage(revealInterval);

        state = VictoryState.ButtonReveal;
        mainMenuButton.gameObject.SetActive(true);
        PlayRevealSound();
        yield return WaitForStage(revealInterval);

        UnlockMenuInput();
        PlayRevealSound();
    }

    private IEnumerator ConvertTime(VictoryResult result)
    {
        state = VictoryState.ConvertingTime;
        var startedAt = Time.unscaledTimeAsDouble;
        var nextTick = startedAt;
        var converted = 0;
        var tickInterval = 1d / counterTicksPerSecond;

        while (converted < result.RemainingSeconds)
        {
            yield return null;
            var now = Time.unscaledTimeAsDouble;
            var due = (int)Math.Min(result.RemainingSeconds, Math.Floor((now - startedAt) * pointsPerSecond));
            if (due == converted)
                continue;

            converted = due;
            SetDisplayedResult(result, converted);
            if (converted < result.RemainingSeconds && now >= nextTick)
            {
                AudioManager.Instance?.PlayVictoryCounterTick();
                nextTick = now + tickInterval;
            }
        }
    }

    private void SetDisplayedResult(VictoryResult result, int converted)
    {
        int seconds = result.RemainingSeconds - converted;
        scoreValue.text = (result.FinalScore - seconds).ToString("D6");
        timeMinutes.text = (seconds / 60).ToString("00");
        timeSeconds.text = (seconds % 60).ToString("00");
    }

    private static IEnumerator WaitForStage(float duration)
    {
        var deadline = Time.unscaledTimeAsDouble + duration;
        while (Time.unscaledTimeAsDouble < deadline)
            yield return null;
    }

    private void SetWipeProgress(float progress)
        => greenOverlay.rectTransform.anchorMin = new Vector2(0f, 1f - progress);

    private static void PlayRevealSound() => AudioManager.Instance?.PlaySFX(SoundId.GameOverInputUnlock);

    private void Update()
    {
        if (state == VictoryState.AwaitingInput)
            ArmConfirmations();
    }

    private void UnlockMenuInput()
    {
        state = VictoryState.AwaitingInput;
        mainMenuButton.interactable = true;
        victoryCanvas.enabled = true;
        inputModule.deselectOnBackgroundClick = false;
        inputModule.submit = null;
        inputModule.leftClick = null;
        ArmConfirmations();
        inputModule.enabled = true;
        eventSystem.SetSelectedGameObject(mainMenuButton.gameObject);
    }

    private void ArmConfirmations()
    {
        if (inputModule.submit == null && CanArm(submit))
            inputModule.submit = submit;
        if (inputModule.leftClick == null && CanArm(click))
            inputModule.leftClick = click;
    }

    private static bool CanArm(InputActionReference reference)
    {
        var action = reference.action;
        if (action.WasPerformedThisFrame())
            return false;

        foreach (var control in action.controls)
            if (control is ButtonControl button && (button.isPressed || button.wasPressedThisFrame))
                return false;

        return true;
    }

    private void LockMenuInput()
    {
        if (inputModule != null)
        {
            inputModule.enabled = false;
            inputModule.submit = submit;
            inputModule.leftClick = click;
            inputModule.deselectOnBackgroundClick = deselectOnBackgroundClick;
        }
        if (victoryCanvas != null)
            victoryCanvas.enabled = false;
        if (mainMenuButton != null)
            mainMenuButton.interactable = false;
        if (eventSystem != null)
            eventSystem.SetSelectedGameObject(null);
    }

    private void ReturnToMainMenu()
    {
        if (state != VictoryState.AwaitingInput)
            return;

        if (!Application.CanStreamedLevelBeLoaded(mainMenuScenePath))
        {
            Debug.LogError($"The main menu scene is missing from the build: {mainMenuScenePath}", this);
            return;
        }

        state = VictoryState.ReturningToMainMenu;
        AudioManager.Instance?.PlaySFX(SoundId.MenuConfirm);
        LockMenuInput();
        fadeOverlay.blocksRaycasts = true;
        StartCoroutine(FadeAndLoad());
    }

    private IEnumerator FadeAndLoad()
    {
        yield return MenuFade.FadeAndLoad(fadeOverlay, fadeDuration, mainMenuScenePath, this);
        UnlockMenuInput();
    }
}
