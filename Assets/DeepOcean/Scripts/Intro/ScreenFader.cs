using System.Collections;
using UnityEngine;

/// Fades a black full-screen CanvasGroup in/out (used when moving from helicopter to submarine).
public class ScreenFader : MonoBehaviour
{
    public CanvasGroup group;
    public float duration = 1f;

    public IEnumerator FadeTo(float target)
    {
        float start = group.alpha;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            group.alpha = Mathf.Lerp(start, target, t / duration);
            yield return null;
        }
        group.alpha = target;
    }
}
