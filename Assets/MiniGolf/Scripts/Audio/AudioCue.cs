using System;
using UnityEngine;
using UnityEngine.Serialization;
using Random = UnityEngine.Random;

[Serializable]
public sealed class AudioCue
{
    [Tooltip("Clips for this sound. One is chosen at random every time it starts. Empty = silent, no error.")]
    [SerializeField] private AudioClip[] clips = Array.Empty<AudioClip>();
    [Tooltip("Base volume (0-1), before the Music/SFX mixer channel.")]
    [SerializeField, Range(0f, 1f)] private float volume = 1f;
    [Tooltip("Random volume reduction each time it starts. 0.2 = between 80% and 100% of Volume.")]
    [SerializeField, Range(0f, 1f)] private float volumeVariation;
    [Tooltip("Base pitch. 1 = original, 2 = one octave up, 0.5 = one octave down.")]
    [SerializeField, Range(.1f, 3f)] private float pitch = 1f;
    [Tooltip("Random pitch change (+/-) each time it starts. 0.05 = between 0.95 and 1.05 of Pitch.")]
    [SerializeField, Range(0f, 1f)] private float pitchVariation;
    [Tooltip("Repeat the clip seamlessly. Off: when the clip ends, another random clip starts while the sound is still wanted (loop sounds and music only).")]
    [SerializeField] private bool loop;
    [Tooltip("Loop sounds and music: start at a random point of the clip so repeats do not sound identical.")]
    [SerializeField] private bool randomStart;
    [Tooltip("Loop sounds and music: seconds to fade in when the sound starts (music: crossfade in). 0 = instant.")]
    [SerializeField, Min(0f)] private float fadeInTime = .1f;
    [Tooltip("Loop sounds and music: seconds to fade out when the sound is no longer wanted (music: crossfade out). 0 = instant.")]
    [FormerlySerializedAs("fadeTime")]
    [SerializeField, Min(0f)] private float fadeOutTime = .25f;
    [Tooltip("Loop sounds: once started, keep sounding at least this many seconds even if its condition ends " +
             "(e.g. the ball leaves the fan airflow). 0 = follow the condition exactly.")]
    [SerializeField, Min(0f)] private float minDuration;
    [Tooltip("Loop sounds: 0 = normal seamless loop. Above 0, the clip is played as overlapping copies instead: a new " +
             "copy (new random clip, pitch and variation) starts when the newest one reaches this fraction of its length. " +
             "0.5 = a new copy every half clip. Breaks up short, repetitive loops.")]
    [SerializeField, Range(0f, .95f)] private float layerRestartAt;
    [Tooltip("Loop sounds with Layer Restart At: fraction of each copy faded in at its start and out at its end, " +
             "so copies blend without clicks.")]
    [SerializeField, Range(0f, .5f)] private float layerEdgeFade = .2f;
    [Tooltip("One-shot sounds: always play the whole clip. While it is still sounding, new plays of this sound are " +
             "ignored and its voice is never reused by other sounds.")]
    [SerializeField] private bool playWholeClip;
    [Tooltip("One-shot sounds: minimum seconds between two plays. Requests in between are ignored.")]
    [SerializeField, Min(0f)] private float minInterval;

    [NonSerialized] private float lastPlayTime = float.NegativeInfinity;
    [NonSerialized] private float busyUntil = float.NegativeInfinity;

    public AudioCue() { }

    public AudioCue(float volume, float pitchVariation = 0f, bool loop = false, bool randomStart = false,
        float fadeInTime = .1f, float fadeOutTime = .25f, float minInterval = 0f, float volumeVariation = 0f,
        float minDuration = 0f, bool playWholeClip = false, float layerRestartAt = 0f)
    {
        this.layerRestartAt = layerRestartAt;
        this.volume = volume;
        this.pitchVariation = pitchVariation;
        this.loop = loop;
        this.randomStart = randomStart;
        this.fadeInTime = fadeInTime;
        this.fadeOutTime = fadeOutTime;
        this.minInterval = minInterval;
        this.volumeVariation = volumeVariation;
        this.minDuration = minDuration;
        this.playWholeClip = playWholeClip;
    }

    public float Volume => volume;
    public float Pitch => pitch;
    public bool Loop => loop;
    public bool RandomStart => randomStart;
    public float FadeInTime => fadeInTime;
    public float FadeOutTime => fadeOutTime;
    public float MinDuration => minDuration;
    public bool PlayWholeClip => playWholeClip;
    public float LayerRestartAt => layerRestartAt;
    public float LayerEdgeFade => layerEdgeFade;

    public bool HasClip
    {
        get
        {
            if (clips == null)
                return false;
            foreach (AudioClip clip in clips)
                if (clip)
                    return true;
            return false;
        }
    }

    public bool Contains(AudioClip clip)
    {
        if (!clip || clips == null)
            return false;
        return Array.IndexOf(clips, clip) >= 0;
    }

    public AudioClip PickClip()
    {
        if (clips == null || clips.Length == 0)
            return null;

        int start = Random.Range(0, clips.Length);
        for (int i = 0; i < clips.Length; i++)
        {
            AudioClip clip = clips[(start + i) % clips.Length];
            if (clip)
                return clip;
        }
        return null;
    }

    public float NextVolume() => volume * (1f - Random.value * volumeVariation);

    public float NextPitch() => Mathf.Max(.01f, pitch * (1f + Random.Range(-pitchVariation, pitchVariation)));

    public bool TryStartInterval(float now)
    {
        if (now - lastPlayTime < minInterval || (playWholeClip && now < busyUntil))
            return false;
        lastPlayTime = now;
        return true;
    }

    public void MarkPlaying(float now, AudioClip clip, float actualPitch) =>
        busyUntil = clip ? now + clip.length / Mathf.Max(.01f, Mathf.Abs(actualPitch)) : now;
}
