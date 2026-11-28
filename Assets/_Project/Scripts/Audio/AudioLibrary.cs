using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Jump 'n' Pixel/Audio Library")]
public sealed class AudioLibrary : ScriptableObject
{
    [Serializable]
    public struct MusicEntry
    {
        public MusicId id;
        public AudioClip clip;
        [Range(0f, 1f)] public float gain;
        public bool loop;
    }

    [Serializable]
    public struct SoundEntry
    {
        public SoundId id;
        public AudioClip clip;
        [Range(0f, 1f)] public float gain;
        public Vector2 pitchRange;
        [Min(0f)] public float cooldown;
        public SoundCategory category;
        public SoundPriority priority;
    }

    [SerializeField] private MusicEntry[] music = Array.Empty<MusicEntry>();
    [SerializeField] private SoundEntry[] sounds = Array.Empty<SoundEntry>();

    private Dictionary<MusicId, MusicEntry> musicById;
    private Dictionary<SoundId, SoundEntry> soundById;

    internal void BuildLookup()
    {
        musicById = new Dictionary<MusicId, MusicEntry>(music.Length);
        foreach (var entry in music)
            if (!musicById.TryAdd(entry.id, entry))
                Debug.LogError($"Duplicate music ID {entry.id} in {name}.", this);

        soundById = new Dictionary<SoundId, SoundEntry>(sounds.Length);
        foreach (var entry in sounds)
            if (!soundById.TryAdd(entry.id, entry))
                Debug.LogError($"Duplicate sound ID {entry.id} in {name}.", this);
    }

    internal bool TryGetMusic(MusicId id, out MusicEntry entry) => musicById.TryGetValue(id, out entry);
    internal bool TryGetSound(SoundId id, out SoundEntry entry) => soundById.TryGetValue(id, out entry);

    private void OnValidate() => BuildLookup();
}
