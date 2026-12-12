using System;
using UnityEngine;
using UnityEngine.Video;

[Serializable]
public sealed class TutorialPicture
{
    public enum MediaType
    {
        Image,
        Video
    }

    [Tooltip("Image: shows the Sprite. Video: plays the Video Clip in a loop, muted (convert GIFs to MP4 or WebM).")]
    [SerializeField] private MediaType type = MediaType.Image;

    [Tooltip("Image shown in the frame. Any size or aspect: it is scaled to cover the frame and cropped.")]
    [SerializeField] private Sprite sprite;

    [Tooltip("Video played in the frame (MP4 H.264 or WebM VP8). Any size or aspect: it is scaled to cover the frame and cropped.")]
    [SerializeField] private VideoClip video;

    [Tooltip("Flat colour shown while no image or video is assigned (and while a video loads).")]
    [SerializeField] private Color placeholderColor = new Color(0.75f, 0.85f, 0.95f, 1f);

    [Tooltip("Extra zoom over the cover fit. 1 = the media just covers the frame.")]
    [Min(1f)]
    [SerializeField] private float zoom = 1f;

    [Tooltip("Which part of the media stays visible when it is cropped (0,0 = bottom left, 0.5,0.5 = centre, 1,1 = top right).")]
    [SerializeField] private Vector2 focus = new Vector2(0.5f, 0.5f);

    public MediaType Type => type;
    public Sprite Sprite => sprite;
    public VideoClip Video => video;
    public bool HasVideo => type == MediaType.Video && video;
    public bool HasImage => type == MediaType.Image && sprite;
    public Color PlaceholderColor => placeholderColor;
    public float Zoom => Mathf.Max(1f, zoom);
    public Vector2 Focus => new Vector2(Mathf.Clamp01(focus.x), Mathf.Clamp01(focus.y));
}
