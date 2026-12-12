using UnityEngine;

internal sealed class LevelAudioBallContacts : MonoBehaviour
{
    internal LevelAudio Owner { get; set; }

    private void OnCollisionEnter(Collision collision)
    {
        if (Owner)
            Owner.OnBallCollision(collision, true);
    }

    private void OnCollisionStay(Collision collision)
    {
        if (Owner)
            Owner.OnBallCollision(collision, false);
    }
}
