using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class AudioManager : MonoBehaviour
{
    private const float PauseDucking = 0.30f;

    [SerializeField] private AudioLibrary library;
    [SerializeField] private AudioMixer mixer;
    [SerializeField] private AudioMixerGroup musicGroup;
    [SerializeField] private AudioMixerGroup gameplayGroup;
    [SerializeField] private AudioMixerGroup uiGroup;
    [SerializeField] private AudioMixerGroup deathSequenceGroup;

    private readonly AudioSettings settings = new AudioSettings();
    private readonly Dictionary<SoundId, double> nextPlayback = new Dictionary<SoundId, double>();
    private AudioSource music;
    private AudioSource[] gameplayVoices;
    private AudioSource[] uiVoices;
    private AudioSource[] deathVoices;
    private AudioSource victoryCounterVoice;
    private MusicId? currentMusic;
    private Scene? playbackScene;
    private bool started;
    private bool mixReady;
    private bool sceneUsesGameplaySounds;
    private bool paused;
    private bool dead;
    private bool fading;
    private bool gameplaySfxDuringFade;
    private float musicClipGain;
    private float fadeGain = 1f;

    public static AudioManager Instance { get; private set; }

    internal bool GameplayAudible => sceneUsesGameplaySounds && !paused && !dead
        && (!fading || gameplaySfxDuringFade) && Time.timeScale > 0f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetInstance() => Instance = null;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        settings.Load();
        if (library != null)
            library.BuildLookup();
        else
            Debug.LogError("AudioManager requires an Audio Library.", this);

        music = CreateSource(musicGroup);
        music.priority = 32;
        gameplayVoices = CreatePool(gameplayGroup, 5);
        uiVoices = CreatePool(uiGroup, 3);
        deathVoices = CreatePool(deathSequenceGroup, 5);
        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
    }

    private void Start()
    {
        started = true;
        // Unity applies exposed mixer values reliably from Start onward.
        ApplyUserMix();
        BeginScene(SceneManager.GetActiveScene());
    }

    private void OnDestroy()
    {
        if (Instance != this)
            return;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        Instance = null;
    }

    internal void SaveUserSettings() => settings.SaveIfDirty();

    private void OnApplicationQuit() => SaveUserSettings();

    private void OnApplicationPause(bool isPaused)
    {
        if (isPaused)
            SaveUserSettings();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
            SaveUserSettings();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (started && mode == LoadSceneMode.Single)
            BeginScene(scene);
    }

    private void OnSceneUnloaded(Scene scene)
    {
        if (scene != playbackScene)
            return;

        SaveUserSettings();
        playbackScene = null;
        sceneUsesGameplaySounds = false;
        StopScenePlayback();
    }

    private void BeginScene(Scene scene)
    {
        StopScenePlayback();
        playbackScene = scene;
        sceneUsesGameplaySounds = scene.name == "Phase1" || scene.name == "Intro";
        paused = false;
        dead = false;
        fading = false;
        gameplaySfxDuringFade = false;
        fadeGain = 1f;

        if (scene.name == "Phase1")
            PlayMusic(MusicId.Level);
        else if (scene.name == "Intro")
            PlayMusic(MusicId.Intro);
        else if (scene.name == "MainMenu")
            PlayMusic(MusicId.MainMenu);
    }

    private void StopScenePlayback()
    {
        StopMusic();
        StopVictoryCounter();
        StopVoices(gameplayVoices);
        StopVoices(uiVoices);
        StopVoices(deathVoices);
        nextPlayback.Clear();
    }

    public void PlayMusic(MusicId id)
    {
        if (!mixReady || library == null || !library.TryGetMusic(id, out var entry) || entry.clip == null
            || (currentMusic == id && music.isPlaying))
            return;

        music.Stop();
        music.clip = entry.clip;
        music.loop = entry.loop;
        musicClipGain = Mathf.Clamp01(entry.gain);
        currentMusic = id;
        ApplyMusicGain();
        music.Play();
    }

    public void StopMusic()
    {
        music.Stop();
        music.clip = null;
        currentMusic = null;
    }

    public void PlaySFX(SoundId id)
    {
        if (!mixReady || settings.SilenceSFX || library == null || !library.TryGetSound(id, out var entry) || entry.clip == null)
            return;

        if ((entry.category == SoundCategory.Gameplay && !GameplayAudible)
            || (id == SoundId.MenuNavigate && fading))
            return;

        var now = Time.unscaledTimeAsDouble;
        if (nextPlayback.TryGetValue(id, out var next) && now < next)
            return;

        var voices = entry.category switch
        {
            SoundCategory.Gameplay => gameplayVoices,
            SoundCategory.UI => uiVoices,
            SoundCategory.DeathSequence => deathVoices,
            _ => null
        };
        if (voices == null)
            return;

        var priority = 128 - 32 * (int)entry.priority;
        var voice = FindVoice(voices, priority);
        if (voice == null)
            return;

        var pitch = entry.pitchRange;
        voice.clip = entry.clip;
        voice.pitch = Mathf.Clamp(pitch.x == pitch.y ? pitch.x : Random.Range(pitch.x, pitch.y), 0.01f, 3f);
        voice.volume = Mathf.Clamp01(entry.gain);
        voice.priority = priority;
        voice.Play();
        if (entry.cooldown > 0f)
            nextPlayback[id] = now + entry.cooldown;
    }

    internal void PlayVictoryCounterTick()
    {
        if (!mixReady || settings.SilenceSFX || library == null
            || !library.TryGetSound(SoundId.MenuNavigate, out var entry) || entry.clip == null)
            return;

        if (victoryCounterVoice == null)
            victoryCounterVoice = CreateSource(uiGroup);
        if (victoryCounterVoice.isPlaying)
            return;

        victoryCounterVoice.clip = entry.clip;
        victoryCounterVoice.volume = entry.gain;
        victoryCounterVoice.mute = settings.SilenceSFX;
        victoryCounterVoice.Play();
    }

    internal void StopVictoryCounter()
    {
        if (victoryCounterVoice == null)
            return;

        victoryCounterVoice.Stop();
        victoryCounterVoice.clip = null;
    }

    internal void SetPaused(bool value)
    {
        if (paused == value)
            return;

        paused = value;
        if (paused)
            StopVoices(gameplayVoices);
        ApplyMusicGain();
    }

    internal void BeginDeath()
    {
        if (dead)
            return;

        dead = true;
        StopMusic();
        StopVoices(gameplayVoices);
        PlaySFX(SoundId.PlayerDeath);
    }

    internal void SetMusicFadeProgress(float progress, bool keepGameplaySfx = false)
    {
        if (!fading && !keepGameplaySfx)
            StopVoices(gameplayVoices);
        fading = true;
        gameplaySfxDuringFade = keepGameplaySfx;
        fadeGain = 1f - Mathf.Clamp01(progress);
        ApplyMusicGain();
    }

    internal void CancelMusicFade()
    {
        fading = false;
        gameplaySfxDuringFade = false;
        fadeGain = 1f;
        ApplyMusicGain();
    }

    public float GetMasterVolume() => settings.MasterVolume;
    public float GetMusicVolume() => settings.MusicVolume;
    public float GetSFXVolume() => settings.SFXVolume;
    public bool GetMasterMuted() => settings.MasterMuted;
    public bool GetMusicMuted() => settings.MusicMuted;
    public bool GetSFXMuted() => settings.SFXMuted;

    public void SetMasterVolume(float value) { if (settings.SetMasterVolume(value)) ApplyUserMix(); }
    public void SetMusicVolume(float value) { if (settings.SetMusicVolume(value)) ApplyUserMix(); }
    public void SetSFXVolume(float value) { if (settings.SetSFXVolume(value)) ApplyUserMix(); }
    public void SetMasterMuted(bool value) { if (settings.SetMasterMuted(value)) ApplyUserMix(); }
    public void SetMusicMuted(bool value) { if (settings.SetMusicMuted(value)) ApplyUserMix(); }
    public void SetSFXMuted(bool value) { if (settings.SetSFXMuted(value)) ApplyUserMix(); }

    private void ApplyUserMix()
    {
        if (!started)
            return;

        // Apply all three parameters before allowing playback, even if one fails.
        bool masterApplied = SetMixerVolume("MasterVolume", settings.MasterMuted ? 0f : settings.MasterVolume);
        bool musicApplied = SetMixerVolume("MusicVolume", settings.MusicMuted ? 0f : settings.MusicVolume);
        bool sfxApplied = SetMixerVolume("SFXVolume", settings.SFXMuted ? 0f : settings.SFXVolume);
        music.mute = settings.SilenceMusic;
        SetVoiceMute(gameplayVoices, settings.SilenceSFX);
        SetVoiceMute(uiVoices, settings.SilenceSFX);
        SetVoiceMute(deathVoices, settings.SilenceSFX);
        if (victoryCounterVoice != null)
            victoryCounterVoice.mute = settings.SilenceSFX;
        mixReady = masterApplied && musicApplied && sfxApplied;
    }

    private bool SetMixerVolume(string parameter, float volume)
    {
        if (mixer != null && mixer.SetFloat(parameter, AudioSettings.ToDecibels(volume)))
            return true;

        Debug.LogError($"Could not set the exposed audio mixer parameter {parameter}.", this);
        return false;
    }

    private void ApplyMusicGain() => music.volume = musicClipGain * (paused ? PauseDucking : 1f) * fadeGain;

    private AudioSource CreateSource(AudioMixerGroup group)
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.outputAudioMixerGroup = group;
        return source;
    }

    private AudioSource[] CreatePool(AudioMixerGroup group, int count)
    {
        var pool = new AudioSource[count];
        for (var i = 0; i < count; i++)
            pool[i] = CreateSource(group);
        return pool;
    }

    private static AudioSource FindVoice(AudioSource[] pool, int priority)
    {
        AudioSource replaceable = null;
        foreach (var voice in pool)
        {
            if (!voice.isPlaying)
                return voice;
            // Unity's lower numeric priority is more important. Keep equal-priority voices playing.
            if (voice.priority > priority && (replaceable == null || voice.priority > replaceable.priority))
                replaceable = voice;
        }

        if (replaceable != null)
            replaceable.Stop();
        return replaceable;
    }

    private static void StopVoices(AudioSource[] pool)
    {
        foreach (var voice in pool)
        {
            voice.Stop();
            voice.clip = null;
        }
    }

    private static void SetVoiceMute(AudioSource[] pool, bool muted)
    {
        foreach (var voice in pool)
            voice.mute = muted;
    }
}
