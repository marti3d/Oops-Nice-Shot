using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class OptionsMenu : MonoBehaviour
{
    private const string PerspectiveLabel = "Perspective";
    private const string OrthographicLabel = "Orthographic";

    [MiniGolfFoldout("Panel")]
    [Tooltip("Full-screen panel with the options card. Its Graphic blocks clicks to whatever is behind. " +
             "Keep this component outside the panel.")]
    [SerializeField] private GameObject optionsPanel;
    [Tooltip("Darken the screen behind the card. Turn off where another panel already dims it " +
             "(the pause panel in levels). Clicks are blocked either way.")]
    [SerializeField] private bool dimBackground = true;
    [Tooltip("Escape closes the panel, like Back.")]
    [SerializeField] private bool closeWithEscape = true;

    [MiniGolfFoldout("Volume")]
    [Tooltip("Slider from 0 to 1. OnValueChanged must call OptionsMenu.SetMasterVolume (dynamic float).")]
    [SerializeField] private Slider masterSlider;
    [Tooltip("Slider from 0 to 1. OnValueChanged must call OptionsMenu.SetMusicVolume (dynamic float).")]
    [SerializeField] private Slider musicSlider;
    [Tooltip("Slider from 0 to 1. OnValueChanged must call OptionsMenu.SetSfxVolume (dynamic float).")]
    [SerializeField] private Slider sfxSlider;
    [Tooltip("Optional percentage readouts next to each slider.")]
    [SerializeField] private TMP_Text masterValueLabel, musicValueLabel, sfxValueLabel;

    [MiniGolfFoldout("Camera")]
    [Tooltip("Label of the projection button. OnClick must call OptionsMenu.ToggleCameraProjection.")]
    [SerializeField] private TMP_Text cameraProjectionLabel;

    private bool open;
    private int escapeCloseFrame = -1;

    public bool IsOpen => open;

    public bool ClosedByEscapeThisFrame => escapeCloseFrame == Time.frameCount;

    private void Awake()
    {
        if (!optionsPanel || !masterSlider || !musicSlider || !sfxSlider || !cameraProjectionLabel)
        {
            Debug.LogError("Options Menu needs the panel, the three volume sliders and the camera projection label.", this);
            if (optionsPanel)
                optionsPanel.SetActive(false);
            enabled = false;
            return;
        }

        optionsPanel.SetActive(false);
        if (!dimBackground && optionsPanel.TryGetComponent(out Graphic dim))
        {
            Color clear = dim.color;
            clear.a = 0f;
            dim.color = clear;
        }
    }

    private void Update()
    {
        if (open && closeWithEscape && Keyboard.current != null &&
            Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            escapeCloseFrame = Time.frameCount;
            Close();
        }
    }

    public void Open()
    {
        if (!isActiveAndEnabled || open)
            return;

        open = true;
        Refresh();
        optionsPanel.SetActive(true);
    }

    public void Close()
    {
        if (!open)
            return;

        open = false;
        GameSettings.Save();
        if (optionsPanel)
            optionsPanel.SetActive(false);
    }

    public void SetMasterVolume(float value)
    {
        GameSettings.MasterVolume = value;
        SetPercent(masterValueLabel, GameSettings.MasterVolume);
    }

    public void SetMusicVolume(float value)
    {
        GameSettings.MusicVolume = value;
        SetPercent(musicValueLabel, GameSettings.MusicVolume);
    }

    public void SetSfxVolume(float value)
    {
        GameSettings.SfxVolume = value;
        SetPercent(sfxValueLabel, GameSettings.SfxVolume);
    }

    public void ToggleCameraProjection()
    {
        GameSettings.CameraProjection = GameSettings.CameraProjection == CameraController.ProjectionMode.Perspective
            ? CameraController.ProjectionMode.Orthographic
            : CameraController.ProjectionMode.Perspective;
        RefreshCameraLabel();
    }

    private void OnDisable()
    {
        if (open)
            Close();
    }

    private void Refresh()
    {
        masterSlider.SetValueWithoutNotify(GameSettings.MasterVolume);
        musicSlider.SetValueWithoutNotify(GameSettings.MusicVolume);
        sfxSlider.SetValueWithoutNotify(GameSettings.SfxVolume);
        SetPercent(masterValueLabel, GameSettings.MasterVolume);
        SetPercent(musicValueLabel, GameSettings.MusicVolume);
        SetPercent(sfxValueLabel, GameSettings.SfxVolume);
        RefreshCameraLabel();
    }

    private void RefreshCameraLabel() =>
        cameraProjectionLabel.text = GameSettings.CameraProjection == CameraController.ProjectionMode.Orthographic
            ? OrthographicLabel
            : PerspectiveLabel;

    private static void SetPercent(TMP_Text label, float value)
    {
        if (label)
            label.text = $"{Mathf.RoundToInt(value * 100f)}%";
    }
}
