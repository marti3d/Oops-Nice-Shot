using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

internal sealed class AudioLoop
{
    private const int MaxLayers = 4;

    private sealed class Layer
    {
        public AudioSource source;
        public float volume;
        public float pitch;
        public float progress;
        public bool active;
    }

    private readonly GameObject host;
    private readonly AudioMixerGroup group;
    private readonly List<Layer> layers = new();
    private Layer newest;
    private float level;
    private bool paused;
    private bool wanted;
    private float holdUntil = float.NegativeInfinity;
    private float holdTarget;

    internal AudioLoop(GameObject host, AudioMixerGroup group, AudioCue cue)
    {
        this.host = host;
        this.group = group;
        Cue = cue;
        layers.Add(CreateLayer());
    }

    internal AudioCue Cue { get; set; }
    internal AudioClip Clip => newest != null && newest.active ? newest.source.clip : null;
    internal bool IsAudible => newest != null && newest.active && level > 0f;
    private bool Layered => Cue != null && Cue.LayerRestartAt > 0f;

    internal void Update(float target, float pitchScale, float deltaTime, bool pause = false)
    {
        if (Cue == null)
            return;

        if (pause)
        {
            if (!paused)
                foreach (Layer layer in layers)
                    if (layer.active)
                        layer.source.Pause();
            paused = true;
            return;
        }
        if (paused)
        {
            foreach (Layer layer in layers)
                if (layer.active)
                    layer.source.UnPause();
            paused = false;
        }

        target = Mathf.Clamp01(target);
        float now = Time.unscaledTime;
        if (target > 0f)
        {
            if (!wanted)
                holdUntil = now + Cue.MinDuration;
            holdTarget = target;
        }
        wanted = target > 0f;
        if (target <= 0f && now < holdUntil)
            target = holdTarget;

        float fade = target >= level ? Cue.FadeInTime : Cue.FadeOutTime;
        level = fade <= 0f ? target : Mathf.MoveTowards(level, target, deltaTime / fade);

        AdvanceLayers(deltaTime);
        bool anyActive = AnyActive();
        if (target > 0f && (!anyActive || (Layered && newest.progress >= Cue.LayerRestartAt)))
            anyActive |= StartLayer();

        if (anyActive && level <= 0f && target <= 0f)
        {
            Halt();
            return;
        }

        float edge = Cue.LayerEdgeFade;
        foreach (Layer layer in layers)
        {
            if (!layer.active)
                continue;
            float envelope = 1f;
            if (Layered && edge > 0f)
                envelope = Mathf.Clamp01(Mathf.Min(layer.progress, 1f - layer.progress) / edge);
            layer.source.volume = layer.volume * level * envelope;
            layer.source.pitch = Mathf.Max(.01f, layer.pitch * pitchScale);
        }
    }

    internal void Halt()
    {
        foreach (Layer layer in layers)
        {
            if (layer.source)
            {
                layer.source.Stop();
                layer.source.volume = 0f;
            }
            layer.active = false;
        }
        level = 0f;
        paused = wanted = false;
        holdUntil = float.NegativeInfinity;
    }

    private void AdvanceLayers(float deltaTime)
    {
        foreach (Layer layer in layers)
        {
            if (!layer.active)
                continue;
            AudioClip clip = layer.source.clip;
            if (Layered || !layer.source.loop)
                layer.progress += clip ? deltaTime * layer.source.pitch / Mathf.Max(.01f, clip.length) : 1f;

            bool ended = layer.progress >= 1f ||
                (!layer.source.loop && !layer.source.isPlaying && Application.isFocused);
            if (ended)
            {
                layer.source.Stop();
                layer.source.volume = 0f;
                layer.active = false;
            }
        }
    }

    private bool AnyActive()
    {
        foreach (Layer layer in layers)
            if (layer.active)
                return true;
        return false;
    }

    private bool StartLayer()
    {
        AudioClip clip = Cue.PickClip();
        if (!clip)
            return false;

        Layer layer = FreeLayer();
        AudioSource source = layer.source;
        source.clip = clip;
        source.loop = !Layered && Cue.Loop;
        layer.pitch = Cue.NextPitch();
        layer.volume = Cue.NextVolume();
        layer.progress = 0f;
        source.pitch = layer.pitch;
        source.volume = 0f;
        source.time = !Layered && Cue.RandomStart && clip.length > .1f ? Random.Range(0f, clip.length * .95f) : 0f;
        if (!Layered && !source.loop && source.time > 0f)
            layer.progress = source.time / clip.length;
        source.Play();
        layer.active = true;
        newest = layer;
        return true;
    }

    private Layer FreeLayer()
    {
        foreach (Layer layer in layers)
            if (!layer.active)
                return layer;
        if (layers.Count < MaxLayers)
        {
            Layer created = CreateLayer();
            layers.Add(created);
            return created;
        }
        Layer oldest = layers[0];
        foreach (Layer layer in layers)
            if (layer.progress > oldest.progress)
                oldest = layer;
        oldest.source.Stop();
        oldest.active = false;
        return oldest;
    }

    private Layer CreateLayer() => new() { source = AudioVoices.CreateSource(host, group) };
}
