using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class AudioOptionsController : MonoBehaviour
{
    [Serializable]
    private sealed class VolumeRow
    {
        private const int SliderSteps = 20;

        [SerializeField] private Slider slider;
        [SerializeField] private TMP_Text percentage;
        [SerializeField] private Image fill;
        [SerializeField] private GameObject focusFrame;
        [SerializeField] private OptionsMuteButton muteButton;

        private float lastSteps;
        private float? pendingNavigationStart;
        private float pointerStart;
        private bool pointerSelected;
        private bool pointerActive;

        public Slider Slider => slider;

        public void Bind(MenuButton returnButton, Action onNavigate, Action<AudioManager, float> setVolume,
            Func<AudioManager, bool> getMuted, Action<AudioManager, bool> setMuted)
        {
            slider.onValueChanged.AddListener(steps =>
            {
                if (!pointerActive)
                    pendingNavigationStart ??= lastSteps;

                lastSteps = steps;
                float volume = steps / SliderSteps;
                UpdatePercentage(volume);
                if (AudioManager.Instance is { } audio)
                    setVolume(audio, volume);
            });
            muteButton.onClick.AddListener(() =>
            {
                if (AudioManager.Instance is not { } audio)
                    return;

                setMuted(audio, !getMuted(audio));
                SetMutedVisual(getMuted(audio));
                audio.PlaySFX(SoundId.MenuConfirm);
            });

            var sliderEvents = slider.gameObject.AddComponent<EventTrigger>();
            AddTrigger(sliderEvents, EventTriggerType.Select, data =>
            {
                focusFrame.SetActive(true);
                if (data is PointerEventData { button: PointerEventData.InputButton.Left })
                    pointerSelected = true;
                else
                    onNavigate();
            });
            AddTrigger(sliderEvents, EventTriggerType.Deselect, _ => focusFrame.SetActive(false));
            AddTrigger(sliderEvents, EventTriggerType.Cancel, returnButton.OnCancel);
            AddTrigger(sliderEvents, EventTriggerType.PointerDown, OnPointerDown);
            AddTrigger(sliderEvents, EventTriggerType.BeginDrag, data =>
            {
                if (pointerActive && pointerSelected && data is PointerEventData { button: PointerEventData.InputButton.Left })
                {
                    onNavigate();
                    pointerSelected = false;
                }
            });
            AddTrigger(sliderEvents, EventTriggerType.PointerUp, data =>
            {
                if (!pointerActive || data is not PointerEventData { button: PointerEventData.InputButton.Left })
                    return;

                pointerActive = false;
                if (pointerStart != slider.value || pointerSelected)
                    onNavigate();
                pointerSelected = false;
            });

            var muteEvents = muteButton.gameObject.AddComponent<EventTrigger>();
            AddTrigger(muteEvents, EventTriggerType.Select, _ => onNavigate());
            AddTrigger(muteEvents, EventTriggerType.Cancel, returnButton.OnCancel);
        }

        public void Refresh(float volume, bool muted)
        {
            slider.SetValueWithoutNotify(Mathf.RoundToInt(volume * SliderSteps));
            lastSteps = slider.value;
            UpdatePercentage(volume);
            SetMutedVisual(muted);
            focusFrame.SetActive(false);
            pendingNavigationStart = null;
            pointerActive = false;
            pointerSelected = false;
        }

        private void OnPointerDown(BaseEventData data)
        {
            if (data is not PointerEventData { button: PointerEventData.InputButton.Left })
                return;

            // Slider.OnPointerDown can change the value before this observer runs.
            pointerStart = pendingNavigationStart ?? slider.value;
            pendingNavigationStart = null;
            pointerActive = true;
        }

        public bool TakePendingNavigation()
        {
            bool changed = pendingNavigationStart is { } start && start != slider.value;
            pendingNavigationStart = null;
            return changed;
        }

        private void UpdatePercentage(float volume) => percentage.SetText("{0}%", Mathf.RoundToInt(volume * 100f));

        private void SetMutedVisual(bool muted)
        {
            muteButton.SetMuted(muted);
            fill.color = muted ? new Color32(153, 153, 153, 255) : Color.white;
        }
    }

    [SerializeField] private VolumeRow master;
    [SerializeField] private VolumeRow music;
    [SerializeField] private VolumeRow sfx;
    [SerializeField] private MenuButton returnButton;

    private EventSystem eventSystem;
    private InputSystemUIInputModule inputModule;
    private InputActionReference previousMove;
    private InputActionReference optionsMove;
    private bool previousDeselect;
    private bool navigationFeedbackEnabled;

    private void Awake()
    {
        master.Bind(returnButton, PlayNavigation, (audio, value) => audio.SetMasterVolume(value),
            audio => audio.GetMasterMuted(), (audio, value) => audio.SetMasterMuted(value));
        music.Bind(returnButton, PlayNavigation, (audio, value) => audio.SetMusicVolume(value),
            audio => audio.GetMusicMuted(), (audio, value) => audio.SetMusicMuted(value));
        sfx.Bind(returnButton, PlayNavigation, (audio, value) => audio.SetSFXVolume(value),
            audio => audio.GetSFXMuted(), (audio, value) => audio.SetSFXMuted(value));

        var returnEvents = returnButton.gameObject.AddComponent<EventTrigger>();
        AddTrigger(returnEvents, EventTriggerType.Select, data =>
        {
            // MenuButton already plays feedback for selection by pointer movement.
            if (data is AxisEventData or PointerEventData)
                PlayNavigation();
        });
    }

    private void OnEnable()
    {
        if (AudioManager.Instance is not { } audio)
            return;

        master.Refresh(audio.GetMasterVolume(), audio.GetMasterMuted());
        music.Refresh(audio.GetMusicVolume(), audio.GetMusicMuted());
        sfx.Refresh(audio.GetSFXVolume(), audio.GetSFXMuted());
    }

    private void LateUpdate()
    {
        if (master.TakePendingNavigation() | music.TakePendingNavigation() | sfx.TakePendingNavigation())
            PlayNavigation();
    }

    private void PlayNavigation()
    {
        if (navigationFeedbackEnabled)
            AudioManager.Instance?.PlaySFX(SoundId.MenuNavigate);
    }

    public void SelectInitial(EventSystem system)
    {
        eventSystem = system;
        inputModule = system.currentInputModule as InputSystemUIInputModule;
        if (inputModule != null)
        {
            previousMove = inputModule.move;
            previousDeselect = inputModule.deselectOnBackgroundClick;
            if (optionsMove == null)
                optionsMove = InputActionReference.Create(previousMove.action.actionMap.FindAction("OptionsNavigate", true));
            inputModule.move = optionsMove;
            inputModule.deselectOnBackgroundClick = false;
        }

        navigationFeedbackEnabled = false;
        system.SetSelectedGameObject(master.Slider.gameObject);
        navigationFeedbackEnabled = true;
    }

    private void OnDisable()
    {
        navigationFeedbackEnabled = false;
        AudioManager.Instance?.SaveUserSettings();

        if (eventSystem != null && eventSystem.currentSelectedGameObject != null
            && eventSystem.currentSelectedGameObject.transform.IsChildOf(transform))
            eventSystem.SetSelectedGameObject(null);

        if (inputModule != null)
        {
            inputModule.move = previousMove;
            inputModule.deselectOnBackgroundClick = previousDeselect;
        }

        eventSystem = null;
        inputModule = null;
    }

    private void OnDestroy()
    {
        if (optionsMove != null)
            Destroy(optionsMove);
    }

    private static void AddTrigger(EventTrigger trigger, EventTriggerType type, UnityEngine.Events.UnityAction<BaseEventData> action)
    {
        var entry = new EventTrigger.Entry { eventID = type };
        entry.callback.AddListener(action);
        trigger.triggers.Add(entry);
    }
}
