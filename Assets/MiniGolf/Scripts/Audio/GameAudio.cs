using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class GameAudio : MonoBehaviour
{
    private const string ResourcePath = "GameAudio";
    private const int ClickVoices = 4;

    [Serializable]
    public sealed class MusicTrack
    {
        [Tooltip("Only for the Inspector list.")]
        public string name;
        [Tooltip("Scene names (as in the Build Profile) that play this track.")]
        public string[] scenes = Array.Empty<string>();
        [Tooltip("Music settings. Fade In / Fade Out Time are the crossfade when switching to / from this track.")]
        public AudioCue music = new(.6f, loop: true, fadeInTime: 1.5f, fadeOutTime: 1.5f);
    }

    [MiniGolfFoldout("Mixer")]
    [Tooltip("Music channel of MainMixer. If empty, it is looked up by name in Resources/MainMixer.")]
    [SerializeField] private AudioMixerGroup musicGroup;
    [Tooltip("SFX channel of MainMixer. If empty, it is looked up by name in Resources/MainMixer.")]
    [SerializeField] private AudioMixerGroup sfxGroup;

    [MiniGolfFoldout("Music")]
    [Tooltip("One entry per piece of music. A scene listed in no entry fades the music out.")]
    [SerializeField] private MusicTrack[] tracks = Array.Empty<MusicTrack>();

    [MiniGolfFoldout("Buttons")]
    [Tooltip("Played when any Button is clicked, including buttons restyled or created by code.")]
    [SerializeField] private AudioCue buttonClick = new(.8f, pitchVariation: .05f, minInterval: .03f);

    [MiniGolfFoldout("Title")]
    [Tooltip("Played when the ball hits the title at the start of the main menu. Uses the same clips as " +
             "Level Audio's Wall Hit, so it sounds like the ball hitting a wall.")]
    [SerializeField] private AudioCue titleBallHit = new(.8f, pitchVariation: .08f);

    private static GameAudio instance;

    private readonly HashSet<Button> registeredButtons = new();
    private AudioLoop[] musicLoops;
    private int activeLoop;
    private MusicTrack currentTrack;
    private AudioVoices clickVoices;
    private string handledScene;

    public static GameAudio Instance => instance;

    public static void PlayClick()
    {
        if (instance)
            instance.clickVoices.Play(instance.buttonClick);
    }

    public static void PlayTitleBallHit()
    {
        if (instance)
            instance.clickVoices.Play(instance.titleBallHit);
    }

    public static void RegisterButton(Button button)
    {
        if (instance && button && instance.registeredButtons.Add(button))
            button.onClick.AddListener(PlayClick);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void CreateInstance()
    {
        if (instance)
            return;
        var prefab = Resources.Load<GameAudio>(ResourcePath);
        if (!prefab)
        {
            Debug.LogError($"Game Audio: prefab Resources/{ResourcePath} not found. No music or button sounds.");
            return;
        }
        Instantiate(prefab).name = prefab.name;
    }

    private void Awake()
    {
        if (instance && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        AudioMixerGroup music = AudioVoices.ResolveGroup(musicGroup, "Music", this);
        AudioMixerGroup sfx = AudioVoices.ResolveGroup(sfxGroup, "SFX", this);
        musicLoops = new[] { new AudioLoop(gameObject, music, null), new AudioLoop(gameObject, music, null) };
        clickVoices = new AudioVoices(gameObject, sfx, ClickVoices);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void Start()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (handledScene != scene.name)
            OnSceneLoaded(scene, LoadSceneMode.Single);
    }

    private void OnDestroy()
    {
        if (instance != this)
            return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        instance = null;
    }

    private void Update()
    {
        float deltaTime = Time.unscaledDeltaTime;
        for (int i = 0; i < musicLoops.Length; i++)
            musicLoops[i].Update(i == activeLoop && currentTrack != null ? 1f : 0f, 1f, deltaTime);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single)
        {
            handledScene = scene.name;
            PlayTrack(FindTrack(scene.name));
        }
        RegisterButtons(scene);
    }

    private MusicTrack FindTrack(string sceneName)
    {
        foreach (MusicTrack track in tracks)
        {
            if (track?.scenes == null)
                continue;
            foreach (string name in track.scenes)
                if (string.Equals(name?.Trim(), sceneName, StringComparison.Ordinal))
                    return track;
        }
        return null;
    }

    private void PlayTrack(MusicTrack track)
    {
        if (track == currentTrack)
            return;

        AudioLoop active = musicLoops[activeLoop];
        currentTrack = track;
        if (track == null || !track.music.HasClip)
        {
            currentTrack = null;
            return;
        }

        if (active.IsAudible && track.music.Contains(active.Clip))
        {
            active.Cue = track.music;
            return;
        }

        activeLoop = 1 - activeLoop;
        AudioLoop next = musicLoops[activeLoop];
        next.Halt();
        next.Cue = track.music;
    }

    private void RegisterButtons(Scene scene)
    {
        registeredButtons.RemoveWhere(button => !button);
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Button button in root.GetComponentsInChildren<Button>(true))
                RegisterButton(button);
    }
}
