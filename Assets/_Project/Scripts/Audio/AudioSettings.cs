using UnityEngine;

internal sealed class AudioSettings
{
    internal float MasterVolume { get; private set; } = 1f;
    internal float MusicVolume { get; private set; } = 0.35f;
    internal float SFXVolume { get; private set; } = 0.8f;
    internal bool MasterMuted { get; set; }
    internal bool MusicMuted { get; set; }
    internal bool SFXMuted { get; set; }

    internal bool SilenceMusic => MasterMuted || MasterVolume <= 0f || MusicMuted || MusicVolume <= 0f;
    internal bool SilenceSFX => MasterMuted || MasterVolume <= 0f || SFXMuted || SFXVolume <= 0f;

    internal void SetMasterVolume(float value) => MasterVolume = ClampVolume(value, MasterVolume);
    internal void SetMusicVolume(float value) => MusicVolume = ClampVolume(value, MusicVolume);
    internal void SetSFXVolume(float value) => SFXVolume = ClampVolume(value, SFXVolume);

    private static float ClampVolume(float value, float current) => float.IsNaN(value) ? current : Mathf.Clamp01(value);

    internal static float ToDecibels(float volume)
    {
        return volume <= 0f ? -80f : Mathf.Max(-80f, 20f * Mathf.Log10(volume));
    }
}
