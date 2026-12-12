using System;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

public static class GameSettings
{
    public const string MixerResourcePath = "MainMixer";
    public const string MasterVolumeParameter = "MasterVolume";
    public const string MusicVolumeParameter = "MusicVolume";
    public const string SfxVolumeParameter = "SFXVolume";

    private const string MasterVolumeKey = "MiniGolf.MasterVolume";
    private const string MusicVolumeKey = "MiniGolf.MusicVolume";
    private const string SfxVolumeKey = "MiniGolf.SFXVolume";
    private const string CameraProjectionKey = "MiniGolf.CameraProjection";

    private const float SilentDecibels = -80f;
    private const float SilentThreshold = .0001f;

    public static event Action Changed;

    private static AudioMixer mixer;
    private static bool warnedMissingMixer;

    public static float MasterVolume
    {
        get => GetVolume(MasterVolumeKey);
        set => SetVolume(MasterVolumeKey, value);
    }

    public static float MusicVolume
    {
        get => GetVolume(MusicVolumeKey);
        set => SetVolume(MusicVolumeKey, value);
    }

    public static float SfxVolume
    {
        get => GetVolume(SfxVolumeKey);
        set => SetVolume(SfxVolumeKey, value);
    }

    public static bool HasCameraProjection => PlayerPrefs.HasKey(CameraProjectionKey);

    public static CameraController.ProjectionMode CameraProjection
    {
        get => PlayerPrefs.GetInt(CameraProjectionKey, 0) == 1
            ? CameraController.ProjectionMode.Orthographic
            : CameraController.ProjectionMode.Perspective;
        set
        {
            int stored = value == CameraController.ProjectionMode.Orthographic ? 1 : 0;
            if (HasCameraProjection && PlayerPrefs.GetInt(CameraProjectionKey) == stored)
                return;

            PlayerPrefs.SetInt(CameraProjectionKey, stored);
            Changed?.Invoke();
        }
    }

    public static float ToDecibels(float linear) =>
        linear <= SilentThreshold ? SilentDecibels : Mathf.Max(SilentDecibels, 20f * Mathf.Log10(linear));

    public static void Save() => PlayerPrefs.Save();

    public static void ApplyAudio()
    {
        AudioMixer target = Mixer;
        if (!target)
            return;

        SetMixerVolume(target, MasterVolumeParameter, MasterVolume);
        SetMixerVolume(target, MusicVolumeParameter, MusicVolume);
        SetMixerVolume(target, SfxVolumeParameter, SfxVolume);
    }

    private static AudioMixer Mixer
    {
        get
        {
            if (!mixer)
                mixer = Resources.Load<AudioMixer>(MixerResourcePath);
            if (!mixer && !warnedMissingMixer)
            {
                warnedMissingMixer = true;
                Debug.LogError($"Game Settings could not load the AudioMixer at Resources/{MixerResourcePath}. Volume settings are not applied.");
            }
            return mixer;
        }
    }

    private static float GetVolume(string key) => Mathf.Clamp01(PlayerPrefs.GetFloat(key, 1f));

    private static void SetVolume(string key, float value)
    {
        value = Mathf.Clamp01(value);
        if (PlayerPrefs.HasKey(key) && Mathf.Approximately(PlayerPrefs.GetFloat(key), value))
            return;

        PlayerPrefs.SetFloat(key, value);
        ApplyAudio();
        Changed?.Invoke();
    }

    private static void SetMixerVolume(AudioMixer target, string parameter, float linear)
    {
        if (!target.SetFloat(parameter, ToDecibels(linear)))
            Debug.LogError($"Game Settings: exposed parameter '{parameter}' was not found on '{target.name}'.", target);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Changed = null;
        mixer = null;
        warnedMissingMixer = false;
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        ApplyAudio();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplyAudio();
        ApplyAudioNextFrame();
    }

    private static async void ApplyAudioNextFrame()
    {
        await Awaitable.NextFrameAsync();
        if (Application.isPlaying)
            ApplyAudio();
    }
}
