using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

public sealed class TutorialPanel : MonoBehaviour
{
    private sealed class Slot
    {
        public RectTransform Frame;
        public Image Picture;
        public RawImage VideoImage;
        public VideoPlayer Player;
        public RenderTexture Texture;
        public float RetryAt;
    }

    [MiniGolfFoldout("Content")]
    [Tooltip("Pages shown by Open() and on start. Optional when another script opens the panel with its own pages.")]
    [SerializeField] private TutorialSequence sequence;
    [Tooltip("Open the tutorial when the scene starts.")]
    [SerializeField] private bool showOnStart = true;

    [MiniGolfFoldout("Panel")]
    [Tooltip("Full-screen panel with the tutorial card. Its Graphic blocks clicks to whatever is behind. " +
             "Keep this component outside the panel.")]
    [SerializeField] private GameObject panel;
    [Tooltip("The card. It is resized per page: texts are anchored to its top, buttons to its bottom.")]
    [SerializeField] private RectTransform card;
    [Tooltip("Card size for Two Slots / Three Slots pages.")]
    [SerializeField] private Vector2 cardSize = new Vector2(1200f, 760f);
    [Tooltip("Card size for One Large pages (the prefab uses the same size as the other pages).")]
    [SerializeField] private Vector2 largeCardSize = new Vector2(1200f, 760f);
    [Tooltip("Text above the media.")]
    [SerializeField] private TMP_Text topText;
    [Tooltip("Text below the media.")]
    [SerializeField] private TMP_Text bottomText;
    [Tooltip("Optional \"2 / 8\" page counter.")]
    [SerializeField] private TMP_Text pageCounter;

    [MiniGolfFoldout("Media Slots")]
    [Tooltip("Row that lays out the small frames. Hidden frames leave the row, so two or three frames share its width.")]
    [SerializeField] private RectTransform pictureRow;
    [Tooltip("Small frames, left to right (three). Each holds a mask with a Picture (Image) and a Video (RawImage).")]
    [SerializeField] private RectTransform[] frames = new RectTransform[TutorialPage.MaxPictures];
    [Tooltip("Picture Image of each small frame. Its parent is the mask that crops it.")]
    [SerializeField] private Image[] pictures = new Image[TutorialPage.MaxPictures];
    [Tooltip("Video RawImage of each small frame, with a VideoPlayer on the same object. Same mask as the picture.")]
    [SerializeField] private RawImage[] videos = new RawImage[TutorialPage.MaxPictures];
    [Tooltip("The big frame used by One Large pages.")]
    [SerializeField] private RectTransform largeFrame;
    [Tooltip("Picture Image of the big frame.")]
    [SerializeField] private Image largePicture;
    [Tooltip("Video RawImage of the big frame, with a VideoPlayer on the same object.")]
    [SerializeField] private RawImage largeVideo;
    [Tooltip("Rim sprite of the small frames on Two Slots pages (drawn at that exact size).")]
    [SerializeField] private Sprite halfFrameRim;
    [Tooltip("Mask sprite of the small frames on Two Slots pages.")]
    [SerializeField] private Sprite halfFrameFace;
    [Tooltip("Rim sprite of the small frames on Three Slots pages (drawn at that exact size).")]
    [SerializeField] private Sprite thirdFrameRim;
    [Tooltip("Mask sprite of the small frames on Three Slots pages.")]
    [SerializeField] private Sprite thirdFrameFace;

    [MiniGolfFoldout("Navigation")]
    [Tooltip("Back button (left). OnClick must call TutorialPanel.PreviousPage. Hidden on the first page.")]
    [SerializeField] private Button previousButton;
    [Tooltip("Optional Skip button, shown instead of Back on the first page. OnClick must call TutorialPanel.Close.")]
    [SerializeField] private Button skipButton;
    [Tooltip("Next button (right). OnClick must call TutorialPanel.NextPage. Hidden on the last page.")]
    [SerializeField] private Button nextButton;
    [Tooltip("Play button, shown instead of Next on the last page. OnClick must call TutorialPanel.Close.")]
    [SerializeField] private Button continueButton;
    [Tooltip("Left/Right arrow keys also turn the pages.")]
    [SerializeField] private bool arrowKeys = true;

    [MiniGolfFoldout("Gameplay")]
    [Tooltip("The scene's camera controller. Camera input is suspended while the tutorial is open.")]
    [SerializeField] private CameraController cameraController;
    [Tooltip("The scene's Object Gizmo Controller, on Main Camera. Paused while the tutorial is open.")]
    [SerializeField] private ObjectGizmoController gizmoController;

    private readonly Slot[] rowSlots = new Slot[TutorialPage.MaxPictures];
    private Slot largeSlot;
    private bool open;
    private int pageIndex;
    private TutorialSequence shown;

    public bool IsOpen => open;
    public event System.Action Closed;

    private void Awake()
    {
        if (!IsSetupValid())
        {
            Debug.LogError("Tutorial Panel needs the panel, the card, both texts, the picture row, " +
                           "three frames with a picture and a video (RawImage + VideoPlayer) each, the large frame " +
                           "with its picture and video, and the three navigation buttons.", this);
            if (panel)
                panel.SetActive(false);
            enabled = false;
            return;
        }

        for (int i = 0; i < rowSlots.Length; i++)
            rowSlots[i] = CreateSlot(frames[i], pictures[i], videos[i]);
        largeSlot = CreateSlot(largeFrame, largePicture, largeVideo);

        panel.SetActive(false);
    }

    private void Start()
    {
        if (showOnStart && sequence)
            Open();
    }

    private void Update()
    {
        if (!open)
            return;

        ResumeStalledVideos();

        if (!arrowKeys || Keyboard.current == null)
            return;

        if (Keyboard.current.rightArrowKey.wasPressedThisFrame)
            NextPage();
        else if (Keyboard.current.leftArrowKey.wasPressedThisFrame)
            PreviousPage();
    }

    public void Open() => Open(sequence);

    // Shows the given pages instead of the default sequence (the tutorial stages open one per object).
    public void Open(TutorialSequence pages)
    {
        if (!isActiveAndEnabled || open || !pages || pages.PageCount == 0)
            return;

        shown = pages;

        open = true;
        if (cameraController)
            cameraController.SetPauseInputBlocked(true);
        if (gizmoController)
            gizmoController.SetPaused(true);

        pageIndex = 0;
        panel.SetActive(true);
        ShowPage();
    }

    public void Close()
    {
        if (!open)
            return;

        open = false;
        StopVideos();
        ReleaseTextures();
        if (gizmoController)
            gizmoController.SetPaused(false);
        if (cameraController)
            cameraController.SetPauseInputBlocked(false);
        if (panel)
            panel.SetActive(false);
        Closed?.Invoke();
    }

    public void NextPage()
    {
        if (open && pageIndex < shown.PageCount - 1)
        {
            pageIndex++;
            ShowPage();
        }
    }

    public void PreviousPage()
    {
        if (open && pageIndex > 0)
        {
            pageIndex--;
            ShowPage();
        }
    }

    private void OnDisable()
    {
        if (open)
            Close();
    }

    private void OnDestroy() => ReleaseTextures();

    private void ShowPage()
    {
        TutorialPage page = shown.GetPage(pageIndex);
        if (page == null)
        {
            Debug.LogError($"Tutorial page {pageIndex} is empty.", shown);
            Close();
            return;
        }

        int last = shown.PageCount - 1;
        topText.text = page.TopText;
        bottomText.text = page.BottomText;
        if (pageCounter)
            pageCounter.text = $"{pageIndex + 1} / {shown.PageCount}";

        previousButton.gameObject.SetActive(pageIndex > 0);
        if (skipButton)
            skipButton.gameObject.SetActive(pageIndex == 0);
        nextButton.gameObject.SetActive(pageIndex < last);
        continueButton.gameObject.SetActive(pageIndex == last);

        StopVideos();
        card.sizeDelta = page.IsLarge ? largeCardSize : cardSize;
        pictureRow.gameObject.SetActive(!page.IsLarge);
        largeFrame.gameObject.SetActive(page.IsLarge);

        int count = page.PictureCount;
        for (int i = 0; i < rowSlots.Length; i++)
        {
            rowSlots[i].Frame.gameObject.SetActive(!page.IsLarge && i < count);
            SetFrameSprites(rowSlots[i], count == 2);
        }

        if (!page.IsLarge)
            LayoutRebuilder.ForceRebuildLayoutImmediate(pictureRow);
        if (page.IsLarge)
            ApplyMedia(largeSlot, page.GetPicture(0));
        else
            for (int i = 0; i < count; i++)
                ApplyMedia(rowSlots[i], page.GetPicture(i));
    }

    private void SetFrameSprites(Slot slot, bool half)
    {
        Sprite rim = half ? halfFrameRim : thirdFrameRim;
        Sprite face = half ? halfFrameFace : thirdFrameFace;
        if (rim && slot.Frame.TryGetComponent(out Image rimImage))
            rimImage.sprite = rim;
        if (face && slot.Picture.rectTransform.parent.TryGetComponent(out Image maskImage))
            maskImage.sprite = face;
    }

    private void ApplyMedia(Slot slot, TutorialPicture media)
    {
        Image picture = slot.Picture;
        Vector2 maskSize = ((RectTransform)picture.rectTransform.parent).rect.size;

        if (media != null && media.HasImage)
        {
            picture.sprite = media.Sprite;
            picture.color = Color.white;
            picture.type = Image.Type.Simple;
            picture.preserveAspect = false;
            CoverFit(picture.rectTransform, maskSize, media.Sprite.rect.size, media);
            return;
        }

        picture.sprite = null;
        picture.color = media != null ? media.PlaceholderColor : Color.gray;
        Fill(picture.rectTransform);

        if (media == null || !media.HasVideo)
            return;

        VideoClip clip = media.Video;
        int width = Mathf.Max(1, (int)clip.width);
        int height = Mathf.Max(1, (int)clip.height);
        if (!slot.Texture || slot.Texture.width != width || slot.Texture.height != height)
        {
            ReleaseTexture(slot);
            slot.Texture = new RenderTexture(width, height, 0) { name = "Tutorial Video" };
        }

        slot.VideoImage.texture = slot.Texture;
        slot.VideoImage.color = Color.white;
        slot.VideoImage.enabled = false;
        slot.VideoImage.gameObject.SetActive(true);
        CoverFit(slot.VideoImage.rectTransform, maskSize, new Vector2(width, height), media);

        slot.Player.targetTexture = slot.Texture;
        slot.Player.clip = clip;
        slot.Player.Play();
        slot.RetryAt = Time.unscaledTime + StallRetryDelay;
    }

    private static void CoverFit(RectTransform rect, Vector2 maskSize, Vector2 contentSize, TutorialPicture media)
    {
        float scale = Mathf.Max(maskSize.x / contentSize.x, maskSize.y / contentSize.y) * media.Zoom;
        Vector2 size = contentSize * scale;
        Vector2 overflow = size - maskSize;
        Vector2 focus = media.Focus;

        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = new Vector2((0.5f - focus.x) * overflow.x, (0.5f - focus.y) * overflow.y);
    }

    private static void Fill(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = Vector2.zero;
    }

    private Slot CreateSlot(RectTransform frame, Image picture, RawImage videoImage)
    {
        var slot = new Slot
        {
            Frame = frame,
            Picture = picture,
            VideoImage = videoImage,
            Player = videoImage.GetComponent<VideoPlayer>()
        };

        VideoPlayer player = slot.Player;
        player.playOnAwake = false;
        player.source = VideoSource.VideoClip;
        player.renderMode = VideoRenderMode.RenderTexture;
        player.isLooping = true;
        player.audioOutputMode = VideoAudioOutputMode.None;
        player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
        player.skipOnDrop = true;
        player.waitForFirstFrame = true;
        player.started += _ => slot.VideoImage.enabled = true;

        videoImage.raycastTarget = false;
        videoImage.gameObject.SetActive(false);
        return slot;
    }

    private const float StallRetryDelay = .5f;

    // A Play() can be dropped (e.g. the player gets paused while the app is in the background),
    // leaving the clip prepared on its first frame and the video hidden. Start it again, but not every
    // frame: a Play() while the player is still starting restarts it, so it would never get going.
    private void ResumeStalledVideos()
    {
        foreach (Slot slot in AllSlots())
        {
            if (slot == null || !slot.Player.clip || !slot.VideoImage.gameObject.activeInHierarchy ||
                Time.unscaledTime < slot.RetryAt)
                continue;
            if (slot.Player.isPrepared && !slot.Player.isPlaying)
                slot.Player.Play();
            slot.RetryAt = Time.unscaledTime + StallRetryDelay;
        }
    }

    private void StopVideos()
    {
        foreach (Slot slot in AllSlots())
        {
            if (slot == null)
                continue;
            if (slot.Player.isPlaying || slot.Player.isPrepared)
                slot.Player.Stop();
            slot.Player.clip = null;
            slot.VideoImage.gameObject.SetActive(false);
        }
    }

    private void ReleaseTextures()
    {
        foreach (Slot slot in AllSlots())
            if (slot != null)
                ReleaseTexture(slot);
    }

    private static void ReleaseTexture(Slot slot)
    {
        if (!slot.Texture)
            return;

        if (slot.Player)
            slot.Player.targetTexture = null;
        if (slot.VideoImage)
            slot.VideoImage.texture = null;
        slot.Texture.Release();
        Destroy(slot.Texture);
        slot.Texture = null;
    }

    private System.Collections.Generic.IEnumerable<Slot> AllSlots()
    {
        foreach (Slot slot in rowSlots)
            yield return slot;
        yield return largeSlot;
    }

    private bool IsSetupValid()
    {
        if (!panel || !card || !topText || !bottomText || !pictureRow ||
            !largeFrame || !IsMediaValid(largePicture, largeVideo) ||
            !previousButton || !nextButton || !continueButton)
            return false;

        if (frames == null || pictures == null || videos == null ||
            frames.Length != TutorialPage.MaxPictures || pictures.Length != TutorialPage.MaxPictures ||
            videos.Length != TutorialPage.MaxPictures)
            return false;

        for (int i = 0; i < TutorialPage.MaxPictures; i++)
        {
            if (!frames[i] || !IsMediaValid(pictures[i], videos[i]))
                return false;
        }

        return true;
    }

    private static bool IsMediaValid(Image picture, RawImage video) =>
        picture && video && picture.rectTransform.parent is RectTransform &&
        video.rectTransform.parent == picture.rectTransform.parent && video.GetComponent<VideoPlayer>();
}
