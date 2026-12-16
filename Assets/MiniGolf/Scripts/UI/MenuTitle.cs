using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[RequireComponent(typeof(TMP_Text))]
public sealed class MenuTitle : MonoBehaviour
{
    [MiniGolfFoldout("Intro")]
    [Tooltip("Optional ball that rolls in and knocks the first word. Child of this text, anchored at its centre.")]
    [SerializeField] private RectTransform ball;
    [Tooltip("Seconds before the first letter drops (unscaled).")]
    [SerializeField] private float startDelay = .25f;
    [Tooltip("Seconds between the letters of the first word dropping in.")]
    [SerializeField] private float dropStagger = .075f;
    [Tooltip("Height the first word's letters drop from, in canvas pixels.")]
    [SerializeField] private float dropHeight = 300f;
    [Tooltip("Seconds the ball takes to roll in to the first letter.")]
    [SerializeField] private float rollTime = .5f;
    [Tooltip("Seconds between the remaining letters popping in after the knock.")]
    [SerializeField] private float popStagger = .045f;

    [MiniGolfFoldout("Idle")]
    [Tooltip("Height of the gentle wave once the intro is over, in canvas pixels.")]
    [SerializeField] private float waveHeight = 4f;
    [Tooltip("Wave cycles per second.")]
    [SerializeField] private float waveSpeed = .5f;
    [Tooltip("Upward speed given to a letter when the cursor touches it.")]
    [SerializeField] private float hopStrength = 520f;

    private const float BallGravity = 2600f;

    private static bool introPlayed;

    private TMP_Text text;
    private TMP_MeshInfo[] cached;
    private UISpring[] offsetX, offsetY, rotation, scale;
    private float[] appearAt;
    private int count;
    private int split;
    private float clock;
    private float rollStart, impactAt, introEnd;
    private bool impacted;
    private int hovered = -1;
    private Vector2 ballStart, ballImpact, ballVelocity;
    private float ballRadius;
    private Shadow[] ballShadows;
    private Vector2[] ballShadowOffsets;
    private bool ready;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => introPlayed = false;

    private void Awake() => text = GetComponent<TMP_Text>();

    private void OnEnable() => TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged);

    private void OnDisable()
    {
        TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged);
        if (ready)
            text.ForceMeshUpdate();
    }

    private void Start()
    {
        text.ForceMeshUpdate();
        cached = text.textInfo.CopyMeshInfoVertexData();
        count = text.textInfo.characterCount;
        offsetX = NewSprings(0f);
        offsetY = NewSprings(0f);
        rotation = NewSprings(0f);
        scale = NewSprings(1f);
        appearAt = new float[count];

        split = count;
        for (int i = 0; i < count; i++)
            if (char.IsWhiteSpace(text.textInfo.characterInfo[i].character))
            {
                split = i + 1;
                break;
            }

        bool quick = introPlayed;
        introPlayed = true;
        float landed = startDelay + Mathf.Max(0, split - 1) * dropStagger + .45f;
        rollStart = landed;
        impactAt = ball && !quick ? landed + rollTime : landed;
        for (int i = 0; i < count; i++)
        {
            if (quick)
            {
                appearAt[i] = .1f + i * popStagger;
                offsetY[i].Reset(-30f);
                scale[i].Reset(0f);
                impacted = true;
            }
            else if (i < split)
            {
                appearAt[i] = startDelay + i * dropStagger;
                offsetY[i].Reset(dropHeight);
            }
            else
            {
                appearAt[i] = impactAt + .08f + (i - split) * popStagger;
                offsetY[i].Reset(-30f);
                scale[i].Reset(0f);
            }
        }
        introEnd = (count > 0 ? appearAt[count - 1] : 0f) + .8f;

        if (ball && quick)
            ball.gameObject.SetActive(false);
        else if (ball && count > 0)
        {
            TMP_CharacterInfo first = text.textInfo.characterInfo[0];
            ballRadius = ball.rect.height * .5f * ball.localScale.y;
            float y = first.baseLine + ballRadius;
            ballImpact = new Vector2(first.bottomLeft.x - ballRadius * .8f, y);
            ballStart = new Vector2(ballImpact.x - 900f, y);
            ball.anchoredPosition = ballStart;
            ball.gameObject.SetActive(false);
            ballShadows = ball.GetComponentsInChildren<Shadow>(true);
            ballShadowOffsets = new Vector2[ballShadows.Length];
            for (int i = 0; i < ballShadows.Length; i++)
                ballShadowOffsets[i] = ballShadows[i].effectDistance;
        }
        ready = true;
        ApplyVertices();
    }

    private UISpring[] NewSprings(float value)
    {
        var springs = new UISpring[count];
        for (int i = 0; i < count; i++)
            springs[i] = new UISpring(value);
        return springs;
    }

    private void OnTextChanged(Object changed)
    {
        if (ready && changed == text && text.textInfo.characterCount == count)
            cached = text.textInfo.CopyMeshInfoVertexData();
    }

    private void Update()
    {
        if (!ready)
            return;
        float dt = UISpring.DeltaTime;
        clock += dt;

        UpdateBall(dt);
        UpdateHover();

        float wave = waveHeight * Mathf.SmoothStep(0f, 1f, (clock - introEnd) / 1.5f);
        for (int i = 0; i < count; i++)
        {
            if (clock < appearAt[i])
                continue;
            float waveOffset = wave * Mathf.Sin((clock * waveSpeed * 2f * Mathf.PI) - i * .45f);
            offsetY[i].Step(waveOffset, dt, 3.2f, .32f);
            offsetX[i].Step(0f, dt, 2.4f, .3f);
            rotation[i].Step(0f, dt, 2.2f, .22f);
            scale[i].Step(1f, dt, 4.5f, .38f);
        }
        ApplyVertices();
    }

    private void UpdateBall(float dt)
    {
        if (!ball)
        {
            if (!impacted && clock >= impactAt)
                Knock();
            return;
        }

        if (!impacted)
        {
            if (clock < rollStart)
                return;
            float t = Mathf.Clamp01((clock - rollStart) / Mathf.Max(.01f, rollTime));
            if (!ball.gameObject.activeSelf)
                ball.gameObject.SetActive(true);
            Vector2 previous = ball.anchoredPosition;
            ball.anchoredPosition = Vector2.Lerp(ballStart, ballImpact, t * (.6f + .4f * t));
            Spin(ball.anchoredPosition.x - previous.x);
            if (t >= 1f)
            {
                GameAudio.PlayTitleBallHit();
                Knock();
                ballVelocity = new Vector2(-330f, 560f);
            }
            return;
        }

        if (!ball.gameObject.activeSelf)
            return;
        ballVelocity.y -= BallGravity * dt;
        ball.anchoredPosition += ballVelocity * dt;
        Spin(ballVelocity.x * dt);
        if (ball.anchoredPosition.y < ballImpact.y - 1500f)
            ball.gameObject.SetActive(false);
    }

    private void Spin(float distance)
    {
        if (ballRadius <= 0f)
            return;
        ball.localRotation *= Quaternion.Euler(0f, 0f, -distance / ballRadius * Mathf.Rad2Deg);
        if (ballShadows == null)
            return;
        Quaternion undo = Quaternion.Inverse(ball.localRotation);
        for (int i = 0; i < ballShadows.Length; i++)
            if (ballShadows[i])
                ballShadows[i].effectDistance = undo * ballShadowOffsets[i];
    }

    private void Knock()
    {
        impacted = true;
        for (int i = 0; i < split && i < count; i++)
        {
            float falloff = Mathf.Pow(.72f, i);
            offsetX[i].Velocity += 300f * falloff;
            offsetY[i].Velocity += 160f * falloff;
            rotation[i].Velocity -= 300f * falloff;
        }
    }

    private void UpdateHover()
    {
        if (clock < introEnd - .5f || Mouse.current == null)
        {
            hovered = -1;
            return;
        }
        var canvas = text.canvas;
        Camera camera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        int index = -1;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(text.rectTransform, Mouse.current.position.ReadValue(), camera, out Vector2 local))
        {
            TMP_CharacterInfo[] infos = text.textInfo.characterInfo;
            for (int i = 0; i < count; i++)
            {
                if (!infos[i].isVisible)
                    continue;
                if (local.x >= infos[i].bottomLeft.x && local.x <= infos[i].topRight.x &&
                    local.y >= infos[i].descender && local.y <= infos[i].ascender)
                {
                    index = i;
                    break;
                }
            }
        }
        if (index >= 0 && index != hovered)
        {
            offsetY[index].Velocity += hopStrength;
            rotation[index].Velocity += Random.Range(-90f, 90f);
            if (index > 0)
                offsetY[index - 1].Velocity += hopStrength * .35f;
            if (index + 1 < count)
                offsetY[index + 1].Velocity += hopStrength * .35f;
        }
        hovered = index;
    }

    private void ApplyVertices()
    {
        TMP_TextInfo info = text.textInfo;
        if (cached == null || info.characterCount != count)
            return;
        for (int i = 0; i < count; i++)
        {
            TMP_CharacterInfo character = info.characterInfo[i];
            if (!character.isVisible)
                continue;
            int material = character.materialReferenceIndex;
            int vertex = character.vertexIndex;
            Vector3[] source = cached[material].vertices;
            Vector3[] target = info.meshInfo[material].vertices;

            bool shown = clock >= appearAt[i];
            float s = shown ? Mathf.Max(0f, scale[i].Value) : 0f;
            var pivot = new Vector3((source[vertex].x + source[vertex + 2].x) * .5f, character.baseLine, 0f);
            Matrix4x4 matrix = Matrix4x4.TRS(pivot + new Vector3(offsetX[i].Value, offsetY[i].Value, 0f),
                                             Quaternion.Euler(0f, 0f, rotation[i].Value), new Vector3(s, s, 1f));
            for (int k = 0; k < 4; k++)
                target[vertex + k] = matrix.MultiplyPoint3x4(source[vertex + k] - pivot);
        }
        text.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices);
    }
}
