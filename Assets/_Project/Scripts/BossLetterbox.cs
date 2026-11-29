using UnityEngine;

[DisallowMultipleComponent]
public sealed class BossLetterbox : MonoBehaviour
{
    [SerializeField] private RectTransform top;
    [SerializeField] private RectTransform bottom;
    [SerializeField, Range(0.01f, 0.3f)] private float barHeight = 0.1f;

    private void Awake() => SetVisibleAmount(0f);

    internal void SetVisibleAmount(float amount)
    {
        gameObject.SetActive(amount > 0f);
        var height = barHeight * Mathf.SmoothStep(0f, 1f, amount);
        top.anchorMin = new Vector2(0f, 1f - height);
        bottom.anchorMax = new Vector2(1f, height);
    }
}
