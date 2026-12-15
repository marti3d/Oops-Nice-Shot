using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using Random = UnityEngine.Random;

public sealed class LevelAudio : MonoBehaviour
{
    private const float GroundNormalY = .25f;
    private const int Voices = 8;

    [Serializable]
    public sealed class RollSurface
    {
        [Tooltip("Only for the Inspector list.")]
        public string name;
        [Tooltip("Tags of the collider (or of its Rigidbody's object) that use this surface.")]
        public string[] tags = Array.Empty<string>();
        [Tooltip("Rolling loop. Volume and Pitch are the values at Max Speed.")]
        public AudioCue roll = new(.6f, loop: true, randomStart: true, fadeInTime: .05f, fadeOutTime: .12f);
        [Tooltip("Below this ball speed (m/s) the rolling sound is silent.")]
        [Min(0f)] public float minSpeed = .15f;
        [Tooltip("Ball speed (m/s) at which volume and pitch reach their maximum.")]
        [Min(.01f)] public float maxSpeed = 10f;
        [Tooltip("Volume multiplier at Min Speed (it rises to 1 at Max Speed).")]
        [Range(0f, 1f)] public float volumeAtMinSpeed = .15f;
        [Tooltip("Pitch multiplier at Min Speed.")]
        [Range(.1f, 3f)] public float pitchAtMinSpeed = .8f;
        [Tooltip("Pitch multiplier at Max Speed.")]
        [Range(.1f, 3f)] public float pitchAtMaxSpeed = 1.2f;
        [Tooltip("How volume and pitch go from Min to Max Speed (x: speed 0-1, y: amount 0-1).")]
        public AnimationCurve response = AnimationCurve.Linear(0f, 0f, 1f, 1f);
    }

    [Serializable]
    public sealed class ImpactSound
    {
        public AudioCue sound = new(.8f, pitchVariation: .08f, minInterval: .08f);
        [Tooltip("Impact speed along the contact normal (m/s) below which nothing plays.")]
        [Min(0f)] public float minImpactSpeed = .6f;
        [Tooltip("Impact speed (m/s) at which the sound reaches full volume.")]
        [Min(.01f)] public float maxImpactSpeed = 8f;
        [Tooltip("Volume multiplier of the softest audible impact (1 for the strongest).")]
        [Range(0f, 1f)] public float volumeAtMinImpact = .2f;
        [Tooltip("Pitch multiplier added at the strongest impact. 0.1 = 10% higher.")]
        [Range(0f, 1f)] public float pitchBoostAtMaxImpact = .1f;

        internal void Play(AudioVoices voices, float impactSpeed)
        {
            if (impactSpeed < minImpactSpeed)
                return;
            float t = Mathf.InverseLerp(minImpactSpeed, maxImpactSpeed, impactSpeed);
            voices.Play(sound, Mathf.Lerp(volumeAtMinImpact, 1f, t), 1f + pitchBoostAtMaxImpact * t);
        }
    }

    [MiniGolfFoldout("References")]
    [Tooltip("Shot controller on the ball (required).")]
    [SerializeField] private GolfShotController shot;
    [Tooltip("Placement controller on the Main Camera (required, for respawn events).")]
    [SerializeField] private ObjectGizmoController gizmo;
    [Tooltip("Victory trigger of the hole. Without it there is no hole or victory sound.")]
    [SerializeField] private GolfHoleVictory victory;
    [Tooltip("Fan of the level. Without it there is no airflow sound.")]
    [SerializeField] private GolfFan fan;
    [Tooltip("Water object; its Y is the water level for the splash. Without it every fall plays Out Of Bounds.")]
    [SerializeField] private Transform waterSurface;
    [Tooltip("SFX channel of MainMixer. If empty, it is looked up by name in Resources/MainMixer.")]
    [SerializeField] private AudioMixerGroup sfxGroup;

    [MiniGolfFoldout("Ball")]
    [Tooltip("Played when a shot starts.")]
    [SerializeField] private AudioCue shoot = new(.9f, pitchVariation: .06f);
    [Tooltip("Rolling sound per surface, matched by tag.")]
    [SerializeField] private RollSurface[] surfaces = Array.Empty<RollSurface>();
    [Tooltip("Surface used when the collider's tag matches no entry (index in Surfaces).")]
    [SerializeField, Min(0)] private int fallbackSurface;
    [Tooltip("Seconds without ground contact before the ball counts as airborne (rolling goes silent).")]
    [SerializeField, Min(0f)] private float airborneDelay = .08f;
    [Tooltip("Played when the ball hits a wall (a contact steeper than Wall Max Normal Y).")]
    [SerializeField] private ImpactSound wallHit = new();
    [Tooltip("Contacts whose normal points up less than this (0 = vertical wall, 1 = flat floor) are walls.")]
    [SerializeField, Range(0f, 1f)] private float wallMaxNormalY = .5f;

    [MiniGolfFoldout("Obstacles")]
    [Tooltip("Played when the spring starts compressing under the ball (GolfShotController.SpringTriggered), " +
             "scaled by the ball speed along the spring axis.")]
    [SerializeField] private ImpactSound springHit = new()
    {
        sound = new AudioCue(.9f, pitchVariation: .05f, minInterval: .15f, playWholeClip: true),
        minImpactSpeed = .3f, maxImpactSpeed = 10f
    };
    [Tooltip("Loop while the ball is inside the fan airflow during a shot.")]
    [SerializeField] private AudioCue fanAir = new(.6f, loop: true, randomStart: true, fadeInTime: .05f, fadeOutTime: .3f, minDuration: .4f);
    [Tooltip("Played when an object is picked up (selected for placement).")]
    [SerializeField] private AudioCue objectPickup = new(.5f, pitchVariation: .06f, minInterval: .1f);
    [Tooltip("Played once when a placed object first touches something after being released, scaled by the " +
             "impact speed. Min Impact Speed 0 = it always plays, at least at Volume At Min Impact.")]
    [SerializeField] private ImpactSound objectLand = new()
    {
        sound = new AudioCue(.6f, pitchVariation: .08f, minInterval: .05f),
        minImpactSpeed = 0f, maxImpactSpeed = 4f, volumeAtMinImpact = .4f, pitchBoostAtMaxImpact = .1f
    };
    [Tooltip("Seconds after the release during which the object's first contact counts as its landing.")]
    [SerializeField, Min(0f)] private float objectLandWindow = 2f;

    [MiniGolfFoldout("Events")]
    [Tooltip("Played when the ball falls below the water surface.")]
    [SerializeField] private AudioCue waterSplash = new(.9f, pitchVariation: .05f, minInterval: .5f);
    [Tooltip("Played when the ball respawns without having fallen into the water (touched an invalid surface).")]
    [SerializeField] private AudioCue outOfBounds = new(.8f, minInterval: .5f);
    [Tooltip("Played when the ball drops into the cup.")]
    [SerializeField] private AudioCue holeDrop = new(1f);
    [Tooltip("Victory jingle, Victory Delay seconds after the hole sound.")]
    [SerializeField] private AudioCue victorySound = new(.9f);
    [Tooltip("Seconds between the hole sound and the victory jingle. Keep it equal to VictoryMenu's Show Delay " +
             "so the panel appears with the jingle.")]
    [SerializeField, Min(0f)] private float victoryDelay = 1f;
    [Tooltip("Off in the tutorial stages: they move on to the next stage instead of celebrating.")]
    [SerializeField] private bool playVictoryJingle = true;

    [MiniGolfFoldout("Ambience")]
    [Tooltip("Continuous wind loop.")]
    [SerializeField] private AudioCue wind = new(.35f, loop: true, randomStart: true, fadeInTime: 2f, fadeOutTime: 2f);
    [Tooltip("Bird calls. Each time, a random part of a random clip plays, faded with Fade In / Fade Out Time.")]
    [SerializeField] private AudioCue birds = new(.5f, pitchVariation: .05f, fadeInTime: .8f, fadeOutTime: .8f);
    [Tooltip("Minimum seconds of silence between bird calls.")]
    [SerializeField, Min(0f)] private float birdMinInterval = 8f;
    [Tooltip("Maximum seconds of silence between bird calls.")]
    [SerializeField, Min(0f)] private float birdMaxInterval = 20f;
    [Tooltip("Minimum seconds of the clip played each time. Set both lengths to 0 to play whole clips.")]
    [SerializeField, Min(0f)] private float birdMinLength = 4f;
    [Tooltip("Maximum seconds of the clip played each time.")]
    [SerializeField, Min(0f)] private float birdMaxLength = 10f;
    [Tooltip("Random left/right position of each bird call (0 = centre, 1 = fully left or right).")]
    [SerializeField, Range(0f, 1f)] private float birdPanRange = .5f;

    [MiniGolfFoldout("Pause")]
    [Tooltip("Pause the rolling and fan loops while the game is paused.")]
    [SerializeField] private bool pauseGameplayLoops = true;
    [Tooltip("Keep wind and birds playing while the game is paused.")]
    [SerializeField] private bool ambienceDuringPause = true;

    private readonly Dictionary<Collider, int> surfaceCache = new();
    private readonly Dictionary<Rigidbody, LevelAudioObjectContacts> objectRelays = new();
    private Rigidbody ball;
    private LevelAudioBallContacts relay;
    private AudioVoices voices;
    private AudioLoop[] rollLoops;
    private AudioLoop fanLoop, windLoop;
    private AudioSource birdSource;
    private bool birdsPaused, birdActive;
    private float birdNext, birdStart, birdEnd, birdVolume;
    private Collider groundCollider;
    private float lastGroundTime = float.NegativeInfinity;
    private bool wasShooting, splashed;
    private float previousBallY;
    private float victoryAt = -1f;

    private void Awake()
    {
        if (!shot || !gizmo)
        {
            Debug.LogError("Level Audio needs the Shot controller and the Gizmo controller.", this);
            enabled = false;
            return;
        }

        ball = shot.GetComponent<Rigidbody>();
        AudioMixerGroup group = AudioVoices.ResolveGroup(sfxGroup, "SFX", this);
        voices = new AudioVoices(gameObject, group, Voices);
        rollLoops = new AudioLoop[surfaces.Length];
        for (int i = 0; i < surfaces.Length; i++)
            rollLoops[i] = new AudioLoop(gameObject, group, surfaces[i]?.roll);
        fanLoop = new AudioLoop(gameObject, group, fanAir);
        windLoop = new AudioLoop(gameObject, group, wind);
        birdSource = AudioVoices.CreateSource(gameObject, group);
        relay = ball.gameObject.AddComponent<LevelAudioBallContacts>();
        relay.Owner = this;
    }

    private void OnEnable()
    {
        if (!ball)
            return;
        gizmo.BodyRespawned += OnBodyRespawned;
        gizmo.ObjectPicked += OnObjectPicked;
        gizmo.ObjectReleased += OnObjectReleased;
        shot.SpringTriggered += OnSpringTriggered;
        if (victory)
            victory.Won += OnWon;
    }

    private void OnDisable()
    {
        if (!ball)
            return;
        if (gizmo)
        {
            gizmo.BodyRespawned -= OnBodyRespawned;
            gizmo.ObjectPicked -= OnObjectPicked;
            gizmo.ObjectReleased -= OnObjectReleased;
        }
        if (shot)
            shot.SpringTriggered -= OnSpringTriggered;
        if (victory)
            victory.Won -= OnWon;
    }

    private void OnDestroy()
    {
        if (relay)
            Destroy(relay);
        foreach (LevelAudioObjectContacts objectRelay in objectRelays.Values)
            if (objectRelay)
                Destroy(objectRelay);
        objectRelays.Clear();
    }

    private void Start()
    {
        previousBallY = ball.worldCenterOfMass.y;
        birdNext = Time.unscaledTime + Random.Range(birdMinInterval, birdMaxInterval) * .5f;
    }

    private void Update()
    {
        bool paused = Time.timeScale <= 0f;
        bool pauseLoops = paused && pauseGameplayLoops;
        bool pauseAmbience = paused && !ambienceDuringPause;
        float now = Time.unscaledTime;
        float deltaTime = Time.unscaledDeltaTime;

        bool shooting = shot.IsShooting;
        if (shooting && !wasShooting)
            voices.Play(shoot);
        wasShooting = shooting;

        UpdateRolling(deltaTime, pauseLoops);
        bool inAirflow = shooting && fan && fan.isActiveAndEnabled && fan.Contains(ball.worldCenterOfMass, fan.Airflow);
        fanLoop.Update(inAirflow ? 1f : 0f, 1f, deltaTime, pauseLoops);
        UpdateWater();

        if (victoryAt >= 0f && now >= victoryAt)
        {
            victoryAt = -1f;
            voices.Play(victorySound);
        }

        windLoop.Update(1f, 1f, deltaTime, pauseAmbience);
        UpdateBirds(now, pauseAmbience);
    }

    internal void OnBallCollision(Collision collision, bool entered)
    {
        int count = collision.contactCount;
        if (count == 0)
            return;

        Vector3 normal = Vector3.zero;
        float highest = -1f;
        for (int i = 0; i < count; i++)
        {
            Vector3 contactNormal = collision.GetContact(i).normal;
            normal += contactNormal;
            highest = Mathf.Max(highest, contactNormal.y);
        }
        normal.Normalize();

        if (highest > GroundNormalY)
        {
            lastGroundTime = Time.time;
            groundCollider = collision.collider;
        }
        if (!entered)
            return;

        if (collision.rigidbody && collision.rigidbody.TryGetComponent(out GolfSpring spring) &&
            collision.collider == spring.Surface)
            return;
        if (normal.y < wallMaxNormalY)
            wallHit.Play(voices, Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal)));
    }

    private void OnSpringTriggered(float impactSpeed) => springHit.Play(voices, impactSpeed);

    private void OnObjectPicked(Rigidbody body)
    {
        if (objectRelays.TryGetValue(body, out LevelAudioObjectContacts objectRelay) && objectRelay)
            objectRelay.ArmedUntil = float.NegativeInfinity;
        voices.Play(objectPickup);
    }

    private void OnObjectReleased(Rigidbody body)
    {
        if (!body || body == ball)
            return;
        if (!objectRelays.TryGetValue(body, out LevelAudioObjectContacts objectRelay) || !objectRelay)
        {
            objectRelay = body.gameObject.AddComponent<LevelAudioObjectContacts>();
            objectRelay.Owner = this;
            objectRelays[body] = objectRelay;
        }
        objectRelay.ArmedUntil = Time.time + objectLandWindow;
    }

    internal void OnObjectCollision(LevelAudioObjectContacts objectRelay, Collision collision)
    {
        if (collision.rigidbody == ball || collision.contactCount == 0)
            return;
        objectRelay.ArmedUntil = float.NegativeInfinity;

        Vector3 normal = Vector3.zero;
        for (int i = 0; i < collision.contactCount; i++)
            normal += collision.GetContact(i).normal;
        normal.Normalize();
        objectLand.Play(voices, Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal)));
    }

    private void UpdateRolling(float deltaTime, bool pause)
    {
        int active = -1;
        float speed = 0f;
        if (Time.time - lastGroundTime <= airborneDelay && !ball.isKinematic)
        {
            speed = ball.linearVelocity.magnitude;
            active = SurfaceIndex(groundCollider);
        }

        for (int i = 0; i < rollLoops.Length; i++)
        {
            RollSurface surface = surfaces[i];
            float target = 0f, pitch = 1f;
            if (i == active && surface != null && speed >= surface.minSpeed)
            {
                float t = Mathf.InverseLerp(surface.minSpeed, surface.maxSpeed, speed);
                t = Mathf.Clamp01(surface.response != null && surface.response.length > 0 ? surface.response.Evaluate(t) : t);
                target = Mathf.Lerp(surface.volumeAtMinSpeed, 1f, t);
                pitch = Mathf.Lerp(surface.pitchAtMinSpeed, surface.pitchAtMaxSpeed, t);
            }
            rollLoops[i].Update(target, pitch, deltaTime, pause);
        }
    }

    private int SurfaceIndex(Collider collider)
    {
        if (!collider)
            return -1;
        if (surfaceCache.TryGetValue(collider, out int index))
            return index;

        index = FindSurface(collider.gameObject.tag);
        if (index < 0 && collider.attachedRigidbody)
            index = FindSurface(collider.attachedRigidbody.gameObject.tag);
        if (index < 0 && fallbackSurface < surfaces.Length)
            index = fallbackSurface;
        surfaceCache[collider] = index;
        return index;
    }

    private int FindSurface(string tag)
    {
        for (int i = 0; i < surfaces.Length; i++)
        {
            string[] tags = surfaces[i]?.tags;
            if (tags == null)
                continue;
            foreach (string candidate in tags)
                if (!string.IsNullOrEmpty(candidate) && candidate.Trim() == tag)
                    return i;
        }
        return -1;
    }

    private void UpdateWater()
    {
        float y = ball.worldCenterOfMass.y;
        if (waterSurface && !splashed && previousBallY >= waterSurface.position.y && y < waterSurface.position.y)
        {
            splashed = true;
            voices.Play(waterSplash);
        }
        previousBallY = y;
    }

    private void OnBodyRespawned(Rigidbody body)
    {
        if (body != ball)
        {
            if (body && objectRelays.TryGetValue(body, out LevelAudioObjectContacts objectRelay) && objectRelay)
                objectRelay.ArmedUntil = float.NegativeInfinity;
            return;
        }
        if (!splashed)
            voices.Play(outOfBounds);
        splashed = false;
        lastGroundTime = float.NegativeInfinity;
        previousBallY = ball.worldCenterOfMass.y;
    }

    private void OnWon()
    {
        voices.Play(holeDrop);
        if (playVictoryJingle)
            victoryAt = Time.unscaledTime + victoryDelay;
    }

    private void UpdateBirds(float now, bool pause)
    {
        if (pause)
        {
            if (birdActive && !birdsPaused)
            {
                birdSource.Pause();
                birdsPaused = true;
            }
            return;
        }
        if (birdsPaused)
        {
            birdSource.UnPause();
            birdsPaused = false;
        }

        if (birdActive)
        {
            float fadeIn = Mathf.Clamp01((now - birdStart) / Mathf.Max(.0001f, birds.FadeInTime));
            float fadeOut = Mathf.Clamp01((birdEnd - now) / Mathf.Max(.0001f, birds.FadeOutTime));
            float envelope = Mathf.Min(fadeIn, fadeOut);
            birdSource.volume = birdVolume * envelope;
            if (now >= birdEnd)
            {
                birdSource.Stop();
                birdActive = false;
            }
            return;
        }
        if (now < birdNext)
            return;

        float silence = Random.Range(Mathf.Min(birdMinInterval, birdMaxInterval), Mathf.Max(birdMinInterval, birdMaxInterval));
        AudioClip clip = birds.PickClip();
        if (!clip)
        {
            birdNext = now + Mathf.Max(1f, silence);
            return;
        }

        float length = Random.Range(Mathf.Min(birdMinLength, birdMaxLength), Mathf.Max(birdMinLength, birdMaxLength));
        float offset = 0f;
        if (length <= 0f || length >= clip.length)
            length = clip.length;
        else
            offset = Random.Range(0f, clip.length - length);

        birdSource.clip = clip;
        birdSource.loop = false;
        birdSource.pitch = birds.NextPitch();
        birdSource.panStereo = Random.Range(-birdPanRange, birdPanRange);
        birdSource.volume = 0f;
        birdSource.time = offset;
        birdSource.Play();
        birdActive = true;
        birdVolume = birds.NextVolume();
        birdStart = now;
        birdEnd = now + length / birdSource.pitch;
        birdNext = birdEnd + silence;
    }
}
