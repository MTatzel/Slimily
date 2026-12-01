using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class TurnBannerUI : MonoBehaviour
{
    public static TurnBannerUI Instance { get; private set; }

    [Header("UI-Komponenten")]
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private TextMeshProUGUI bannerText;
    [SerializeField] private Image bannerImage;

    [Header("Design-Farben")]
    [SerializeField] private Color enemyTurnColor = new Color(0.9f, 0.25f, 0.2f);
    [SerializeField] private Color playerTurnColor = new Color(0.2f, 0.8f, 0.4f);

    private Coroutine activeBannerRoutine;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }

        if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.blocksRaycasts = false;
        }
    }

    public void ShowBanner(string message, bool isEnemyTurn, float duration = 1.2f)
    {
        ShowBanner(message, isEnemyTurn ? enemyTurnColor : playerTurnColor, duration);
    }

    public void ShowBanner(string message, Color customColor, float duration = 1.2f)
    {
        if (activeBannerRoutine != null)
        {
            StopCoroutine(activeBannerRoutine);
        }
        activeBannerRoutine = StartCoroutine(ShowBannerWithColorRoutine(message, customColor, duration));
    }

    public IEnumerator ShowBannerRoutine(string message, bool isEnemyTurn, float duration = 1.0f)
    {
        yield return ShowBannerWithColorRoutine(message, isEnemyTurn ? enemyTurnColor : playerTurnColor, duration);
    }

    private IEnumerator ShowBannerWithColorRoutine(string message, Color color, float duration)
    {
        if (bannerText != null)
        {
            bannerText.text = message;
            bannerText.color = color;
        }
        if (bannerImage != null)
        {
            bannerImage.color = color;
        }

        yield return StartCoroutine(FadeCanvasGroup(0f, 1f, 0.2f));
        yield return new WaitForSeconds(duration);
        yield return StartCoroutine(FadeCanvasGroup(1f, 0f, 0.2f));
        activeBannerRoutine = null;
    }

    private IEnumerator FadeCanvasGroup(float from, float to, float time)
    {
        if (canvasGroup == null) yield break;
        float elapsed = 0f;
        while (elapsed < time)
        {
            elapsed += Time.deltaTime;
            canvasGroup.alpha = Mathf.Lerp(from, to, elapsed / time);
            yield return null;
        }
        canvasGroup.alpha = to;
    }
}