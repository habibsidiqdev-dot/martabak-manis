using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Runtime controller for the automatically generated Credits scene.
/// After the credits finish (or are skipped), it loads the configured next scene.
/// </summary>
public sealed class CreditsSceneController : MonoBehaviour
{
    [Header("Scrolling credits")]
    [SerializeField] private RectTransform viewport;
    [SerializeField] private RectTransform creditsRect;
    [SerializeField] private TMP_Text creditsText;
    [SerializeField] private CanvasGroup creditsGroup;

    [Header("Fixed header")]
    [SerializeField] private CanvasGroup thankYouGroup;

    [Header("Timing")]
    [SerializeField, Min(1f)] private float scrollSpeed = 55f;
    [SerializeField, Min(0.05f)] private float fadeDuration = 1.1f;

    [Header("Optional audio")]
    [SerializeField] private AudioSource creditsMusic;

    [Header("Navigation")]
    [SerializeField] private string nextSceneName = "Prototype";

    private bool isFinishing;
    private Coroutine scrollRoutine;

    private void Start()
    {
        if (viewport == null || creditsRect == null || creditsText == null ||
            creditsGroup == null || thankYouGroup == null)
        {
            Debug.LogError("[Credits] Missing references. Rebuild the scene with Tools > Credits > Build Credits Scene.", this);
            enabled = false;
            return;
        }

        if (string.IsNullOrWhiteSpace(nextSceneName) || !Application.CanStreamedLevelBeLoaded(nextSceneName))
        {
            Debug.LogError("[Credits] Destination scene '" + nextSceneName +
                           "' cannot be loaded. Add the Prototype scene to the active Build Profile Scene List and check its exact name.", this);
            enabled = false;
            return;
        }

        creditsGroup.alpha = 0f;
        thankYouGroup.alpha = 0f;

        if (creditsMusic != null && creditsMusic.clip != null)
            creditsMusic.Play();

        scrollRoutine = StartCoroutine(ScrollCredits());
    }

    private IEnumerator ScrollCredits()
    {
        // Let the Canvas calculate its final layout before measuring the TMP text.
        yield return null;
        Canvas.ForceUpdateCanvases();
        creditsText.ForceMeshUpdate();

        float width = Mathf.Max(100f, creditsRect.rect.width);
        float contentHeight = creditsText.GetPreferredValues(creditsText.text, width, 0f).y;
        contentHeight = Mathf.Max(contentHeight, creditsText.preferredHeight) + 70f;
        creditsRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, contentHeight);
        Canvas.ForceUpdateCanvases();

        float startY = -contentHeight - 40f;
        float endY = viewport.rect.height + 40f;
        float x = creditsRect.anchoredPosition.x;
        creditsRect.anchoredPosition = new Vector2(x, startY);

        float distance = endY - startY;
        float duration = distance / Mathf.Max(1f, scrollSpeed);
        float elapsed = 0f;

        while (elapsed < duration && !isFinishing)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float y = Mathf.Lerp(startY, endY, t);
            creditsRect.anchoredPosition = new Vector2(x, y);

            float fadeIn = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, fadeDuration));
            creditsGroup.alpha = fadeIn;
            thankYouGroup.alpha = fadeIn;
            yield return null;
        }

        if (!isFinishing)
            yield return FinishCredits();
    }

    private IEnumerator FinishCredits()
    {
        if (isFinishing)
            yield break;

        isFinishing = true;


        // Fade out both the scrolling credits and the fixed header, then load Prototype.
        yield return FadeCanvasGroup(creditsGroup, creditsGroup != null ? creditsGroup.alpha : 0f, 0f);
        yield return FadeCanvasGroup(thankYouGroup, thankYouGroup != null ? thankYouGroup.alpha : 0f, 0f);

        if (creditsMusic != null && creditsMusic.isPlaying)
            creditsMusic.Stop();

        SceneManager.LoadScene(nextSceneName, LoadSceneMode.Single);
    }

    private IEnumerator FadeCanvasGroup(CanvasGroup group, float from, float to)
    {
        if (group == null)
            yield break;

        float elapsed = 0f;
        float duration = Mathf.Max(0.05f, fadeDuration);
        group.alpha = from;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            group.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }

        group.alpha = to;
    }
}
