using UnityEngine;

internal sealed class LevelAudioObjectContacts : MonoBehaviour
{
    internal LevelAudio Owner { get; set; }
    internal float ArmedUntil { get; set; } = float.NegativeInfinity;

    private void OnCollisionEnter(Collision collision)
    {
        if (Owner && Time.time <= ArmedUntil)
            Owner.OnObjectCollision(this, collision);
    }
}
