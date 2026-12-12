using UnityEngine;
using UnityEngine.Audio;

internal sealed class AudioVoices
{
    private readonly AudioSource[] sources;
    private readonly float[] protectedUntil;
    private int next;

    internal AudioVoices(GameObject host, AudioMixerGroup group, int count)
    {
        sources = new AudioSource[Mathf.Max(1, count)];
        protectedUntil = new float[sources.Length];
        for (int i = 0; i < sources.Length; i++)
            sources[i] = CreateSource(host, group);
    }

    internal void Play(AudioCue cue, float volumeScale = 1f, float pitchScale = 1f, float pan = 0f)
    {
        if (cue == null || volumeScale <= 0f)
            return;
        AudioClip clip = cue.PickClip();
        if (!clip || !cue.TryStartInterval(Time.unscaledTime))
            return;

        float now = Time.unscaledTime;
        int index = FreeSource(now);
        AudioSource source = sources[index];
        source.clip = clip;
        source.volume = Mathf.Clamp01(cue.NextVolume() * volumeScale);
        source.pitch = cue.NextPitch() * pitchScale;
        source.panStereo = Mathf.Clamp(pan, -1f, 1f);
        source.loop = false;
        source.Play();
        cue.MarkPlaying(now, clip, source.pitch);
        protectedUntil[index] = cue.PlayWholeClip ? now + clip.length / Mathf.Max(.01f, source.pitch) : 0f;
    }

    private int FreeSource(float now)
    {
        for (int i = 0; i < sources.Length; i++)
        {
            int index = (next + i) % sources.Length;
            if (!sources[index].isPlaying && now >= protectedUntil[index])
            {
                next = (index + 1) % sources.Length;
                return index;
            }
        }
        for (int i = 0; i < sources.Length; i++)
        {
            int index = (next + i) % sources.Length;
            if (now >= protectedUntil[index])
            {
                next = (index + 1) % sources.Length;
                return index;
            }
        }
        int oldest = next;
        next = (next + 1) % sources.Length;
        return oldest;
    }

    internal static AudioSource CreateSource(GameObject host, AudioMixerGroup group)
    {
        var source = host.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.outputAudioMixerGroup = group;
        return source;
    }

    internal static AudioMixerGroup ResolveGroup(AudioMixerGroup assigned, string groupName, Object context)
    {
        if (assigned)
            return assigned;

        var mixer = Resources.Load<AudioMixer>(GameSettings.MixerResourcePath);
        if (mixer)
        {
            foreach (AudioMixerGroup group in mixer.FindMatchingGroups(groupName))
                if (group.name == groupName)
                    return group;
        }
        Debug.LogWarning($"No '{groupName}' mixer group found; its sounds will ignore the {groupName} volume slider.", context);
        return null;
    }
}
