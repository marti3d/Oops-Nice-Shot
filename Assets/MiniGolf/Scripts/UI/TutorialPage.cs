using System;
using UnityEngine;

[Serializable]
public sealed class TutorialPage
{
    public const int MaxPictures = 3;

    public enum PageLayout
    {
        [InspectorName("One Large (image or video)")]
        OneLarge = 1,
        [InspectorName("Two Slots")]
        TwoImages = 2,
        [InspectorName("Three Slots")]
        ThreeImages = 3
    }

    [Tooltip("Two Slots / Three Slots: a row of small frames. One Large: a single big frame on a bigger card, " +
             "best for videos that need detail. Uses the first slots; the rest are ignored.")]
    [SerializeField] private PageLayout layout = PageLayout.TwoImages;

    [Tooltip("Text above the pictures.")]
    [TextArea(2, 4)]
    [SerializeField] private string topText;

    [Tooltip("Text below the pictures.")]
    [TextArea(2, 4)]
    [SerializeField] private string bottomText;

    [Tooltip("Media slots, left to right. Always three; layouts with fewer slots ignore the rest.")]
    [SerializeField] private TutorialPicture[] pictures = new TutorialPicture[MaxPictures];

    public PageLayout Layout => layout;
    public bool IsLarge => layout == PageLayout.OneLarge;
    public int PictureCount => layout == PageLayout.ThreeImages ? 3 : layout == PageLayout.OneLarge ? 1 : 2;
    public string TopText => topText;
    public string BottomText => bottomText;

    public TutorialPicture GetPicture(int index) =>
        pictures != null && index >= 0 && index < pictures.Length ? pictures[index] : null;

    internal void Validate()
    {
        if (pictures == null || pictures.Length != MaxPictures)
            Array.Resize(ref pictures, MaxPictures);
        for (int i = 0; i < pictures.Length; i++)
            pictures[i] ??= new TutorialPicture();
    }
}
