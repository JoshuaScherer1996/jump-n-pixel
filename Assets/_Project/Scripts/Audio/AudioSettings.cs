using UnityEngine;

internal sealed class AudioSettings
{
    private const string MasterVolumeKey = "Audio.MasterVolume";
    private const string MusicVolumeKey = "Audio.MusicVolume";
    private const string SFXVolumeKey = "Audio.SFXVolume";
    private const string MasterMutedKey = "Audio.MasterMuted";
    private const string MusicMutedKey = "Audio.MusicMuted";
    private const string SFXMutedKey = "Audio.SFXMuted";

    private float masterVolume = 1f;
    private float musicVolume = 0.35f;
    private float sfxVolume = 0.8f;
    private bool masterMuted;
    private bool musicMuted;
    private bool sfxMuted;
    private bool dirty;

    internal float MasterVolume => masterVolume;
    internal float MusicVolume => musicVolume;
    internal float SFXVolume => sfxVolume;
    internal bool MasterMuted => masterMuted;
    internal bool MusicMuted => musicMuted;
    internal bool SFXMuted => sfxMuted;

    internal bool SilenceMusic => MasterMuted || MasterVolume <= 0f || MusicMuted || MusicVolume <= 0f;
    internal bool SilenceSFX => MasterMuted || MasterVolume <= 0f || SFXMuted || SFXVolume <= 0f;

    // Called once by the persistent AudioManager, before any sources start.
    internal void Load()
    {
        masterVolume = ReadVolume(MasterVolumeKey, masterVolume);
        musicVolume = ReadVolume(MusicVolumeKey, musicVolume);
        sfxVolume = ReadVolume(SFXVolumeKey, sfxVolume);
        masterMuted = PlayerPrefs.GetInt(MasterMutedKey, 0) == 1;
        musicMuted = PlayerPrefs.GetInt(MusicMutedKey, 0) == 1;
        sfxMuted = PlayerPrefs.GetInt(SFXMutedKey, 0) == 1;
    }

    internal void SaveIfDirty()
    {
        if (!dirty)
            return;

        PlayerPrefs.Save();
        dirty = false;
    }

    internal bool SetMasterVolume(float value) => SetVolume(ref masterVolume, MasterVolumeKey, value);
    internal bool SetMusicVolume(float value) => SetVolume(ref musicVolume, MusicVolumeKey, value);
    internal bool SetSFXVolume(float value) => SetVolume(ref sfxVolume, SFXVolumeKey, value);
    internal bool SetMasterMuted(bool value) => SetMuted(ref masterMuted, MasterMutedKey, value);
    internal bool SetMusicMuted(bool value) => SetMuted(ref musicMuted, MusicMutedKey, value);
    internal bool SetSFXMuted(bool value) => SetMuted(ref sfxMuted, SFXMutedKey, value);

    private static float ReadVolume(string key, float fallback)
    {
        var value = PlayerPrefs.GetFloat(key, fallback);
        return IsFinite(value) ? Mathf.Clamp01(value) : fallback;
    }

    private bool SetVolume(ref float current, string key, float value)
    {
        if (!IsFinite(value))
            return false;

        value = Mathf.Clamp01(value);
        if (current == value)
            return false;

        current = value;
        PlayerPrefs.SetFloat(key, value);
        dirty = true;
        return true;
    }

    private bool SetMuted(ref bool current, string key, bool value)
    {
        if (current == value)
            return false;

        current = value;
        PlayerPrefs.SetInt(key, value ? 1 : 0);
        dirty = true;
        return true;
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    internal static float ToDecibels(float volume)
    {
        return volume <= 0f ? -80f : Mathf.Max(-80f, 20f * Mathf.Log10(volume));
    }
}
