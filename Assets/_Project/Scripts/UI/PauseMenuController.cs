using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PauseMenuController : MonoBehaviour
{
    private enum MenuState { Playing, Paused, Options, ReturningToMainMenu, GameOver }

    [SerializeField] private PlayerController2D player;
    [SerializeField] private CameraShake2D cameraShake;
    [SerializeField] private InputActionReference pauseAction;
    [SerializeField] private EventSystem eventSystem;
    [SerializeField] private InputSystemUIInputModule inputModule;
    [SerializeField] private GameObject pauseMenuCanvas;
    [SerializeField] private GameObject pauseMenuPanel;
    [SerializeField] private GameObject optionsPanel;
    [SerializeField] private GameObject hudTimer;
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button optionsButton;
    [SerializeField] private Button optionsBackButton;
    [SerializeField] private CanvasGroup fadeOverlay;
    [SerializeField, Min(0f)] private float fadeDuration = 2f;
    [SerializeField] private string mainMenuScenePath = "Assets/_Project/Scenes/MainMenu.unity";

    private MenuState state;
    private float previousTimeScale;
    private int lastMenuActionFrame = -1;
    private bool restoreHudTimer;

    private void OnEnable()
    {
        pauseAction.action.performed += OnPause;
        pauseAction.action.Enable();
    }

    private void OnDisable()
    {
        pauseAction.action.performed -= OnPause;
        pauseAction.action.Disable();
        StopAllCoroutines();
        if (state != MenuState.Playing && state != MenuState.GameOver)
        {
            if (state == MenuState.ReturningToMainMenu)
                AudioManager.Instance?.CancelMusicFade();
            CloseMenu();
        }
    }

    private void OnDestroy()
    {
        if (state == MenuState.GameOver)
            Time.timeScale = previousTimeScale;
    }

    internal void BeginGameOver()
    {
        SetOptionsTimerHidden(false);
        previousTimeScale = Time.timeScale;
        state = MenuState.GameOver;
        Time.timeScale = 0f;
        player.SetGameplayPaused(true);
        player.SetMenuInputSuspended(true);
        cameraShake.SetMenuPaused(true);
    }

    private void OnPause(InputAction.CallbackContext context)
    {
        if (state == MenuState.Playing)
        {
            if (!AcceptMenuAction(MenuState.Playing) || Time.timeScale <= 0f)
                return;

            previousTimeScale = Time.timeScale;
            player.SetMenuInputSuspended(true);
            cameraShake.SetMenuPaused(true);
            Time.timeScale = 0f;
            state = MenuState.Paused;
            AudioManager.Instance?.SetPaused(true);
            AudioManager.Instance?.PlaySFX(SoundId.PauseOpen);
            pauseMenuCanvas.SetActive(true);
            inputModule.enabled = true;
            ShowPanel(false, resumeButton);
        }
        else
        {
            BackOrResume();
        }
    }

    public void Resume()
    {
        if (AcceptMenuAction(MenuState.Paused))
        {
            CloseMenu();
            AudioManager.Instance?.PlaySFX(SoundId.PauseClose);
        }
    }

    public void OpenOptions()
    {
        if (!AcceptMenuAction(MenuState.Paused))
            return;

        state = MenuState.Options;
        AudioManager.Instance?.PlaySFX(SoundId.MenuConfirm);
        ShowPanel(true, optionsBackButton);
    }

    public void BackOrResume()
    {
        if (state == MenuState.Paused)
        {
            Resume();
        }
        else if (AcceptMenuAction(MenuState.Options))
        {
            state = MenuState.Paused;
            AudioManager.Instance?.PlaySFX(SoundId.MenuBack);
            ShowPanel(false, optionsButton);
        }
    }

    public void BackToMainMenu()
    {
        if (!AcceptMenuAction(MenuState.Paused))
            return;

        if (!Application.CanStreamedLevelBeLoaded(mainMenuScenePath))
        {
            Debug.LogError($"The main menu scene is missing from the build: {mainMenuScenePath}", this);
            return;
        }

        state = MenuState.ReturningToMainMenu;
        AudioManager.Instance?.PlaySFX(SoundId.MenuConfirm);
        inputModule.enabled = false;
        fadeOverlay.blocksRaycasts = true;
        StartCoroutine(FadeAndLoad());
    }

    private bool AcceptMenuAction(MenuState expectedState)
    {
        if (player.BossCinematicLocked || state != expectedState || lastMenuActionFrame == Time.frameCount)
            return false;

        lastMenuActionFrame = Time.frameCount;
        return true;
    }

    private void ShowPanel(bool showOptions, Button selection)
    {
        eventSystem.SetSelectedGameObject(null);
        pauseMenuPanel.SetActive(!showOptions);
        optionsPanel.SetActive(showOptions);
        SetOptionsTimerHidden(showOptions);
        if (showOptions && optionsPanel.TryGetComponent<AudioOptionsController>(out var options))
            options.SelectInitial(eventSystem);
        else
            eventSystem.SetSelectedGameObject(selection.gameObject);
    }

    private void CloseMenu()
    {
        SetOptionsTimerHidden(false);
        state = MenuState.Playing;
        AudioManager.Instance?.SetPaused(false);
        if (eventSystem != null)
            eventSystem.SetSelectedGameObject(null);
        if (inputModule != null)
            inputModule.enabled = false;
        if (fadeOverlay != null)
        {
            fadeOverlay.alpha = 0f;
            fadeOverlay.blocksRaycasts = false;
        }
        if (pauseMenuCanvas != null)
            pauseMenuCanvas.SetActive(false);
        if (player != null)
            player.SetMenuInputSuspended(false);
        if (cameraShake != null)
            cameraShake.SetMenuPaused(false);
        Time.timeScale = previousTimeScale;
    }

    private void SetOptionsTimerHidden(bool hide)
    {
        if (hudTimer == null)
            return;

        // The HUD timer occupies the same space as the shared OPTIONS title.
        if (hide && hudTimer.activeSelf)
        {
            restoreHudTimer = true;
            hudTimer.SetActive(false);
        }
        else if (!hide && restoreHudTimer)
        {
            restoreHudTimer = false;
            hudTimer.SetActive(true);
        }
    }

    private IEnumerator FadeAndLoad()
    {
        yield return MenuFade.FadeAndLoad(fadeOverlay, fadeDuration, mainMenuScenePath, this);
        state = MenuState.Paused;
        inputModule.enabled = true;
        ShowPanel(false, resumeButton);
    }
}
