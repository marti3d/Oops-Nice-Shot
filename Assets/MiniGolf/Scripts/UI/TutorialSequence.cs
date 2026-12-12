using UnityEngine;

[CreateAssetMenu(fileName = "TutorialSequence", menuName = "MiniGolf/Tutorial Sequence")]
public sealed class TutorialSequence : ScriptableObject
{
    [Tooltip("Pages in the order they are shown. Drag to reorder.")]
    [SerializeField] private TutorialPage[] pages = new TutorialPage[0];

    public int PageCount => pages != null ? pages.Length : 0;

    public TutorialPage GetPage(int index) =>
        pages != null && index >= 0 && index < pages.Length ? pages[index] : null;

    private void OnValidate()
    {
        if (pages == null)
            return;

        foreach (TutorialPage page in pages)
            page?.Validate();
    }
}
