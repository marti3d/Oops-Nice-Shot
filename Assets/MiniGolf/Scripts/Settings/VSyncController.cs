using UnityEngine;

public class VSyncController : MonoBehaviour
{
    private void Awake()
    {
        QualitySettings.vSyncCount = 1;

        Application.targetFrameRate = -1;
    }
}
