using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class MenuFade
{
    internal static IEnumerator FadeAndLoad(CanvasGroup overlay, float duration, string scenePath, Object context)
    {
        double start = Time.unscaledTimeAsDouble;
        while (Time.unscaledTimeAsDouble - start < duration)
        {
            float t = Mathf.Clamp01((float)((Time.unscaledTimeAsDouble - start) / duration));
            overlay.alpha = t * t * (3f - 2f * t);
            AudioManager.Instance?.SetMusicFadeProgress(overlay.alpha);
            yield return null;
        }

        overlay.alpha = 1f;
        AudioManager.Instance?.SetMusicFadeProgress(overlay.alpha);
        // Render a black frame before loading the next scene.
        yield return null;

        AsyncOperation load = null;
        string error = null;
        try
        {
            load = SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Single);
        }
        catch (System.Exception exception)
        {
            error = exception.Message;
        }

        if (load != null)
        {
            yield return load;
            yield return null;
        }

        // Only a failed single-scene load leaves the calling controller alive.
        Debug.LogError($"Could not load scene {scenePath}. {error}", context);
        AudioManager.Instance?.CancelMusicFade();
        overlay.alpha = 0f;
        overlay.blocksRaycasts = false;
    }
}
