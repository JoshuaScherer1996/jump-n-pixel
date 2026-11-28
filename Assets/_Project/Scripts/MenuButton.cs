using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MenuButton : Button, IPointerMoveHandler, ICancelHandler
{
    [SerializeField] private Image fill;
    [SerializeField] private TMP_Text label;
    [SerializeField] private UnityEvent onCancel = new UnityEvent();

    public void OnPointerMove(PointerEventData eventData)
    {
        if (!eventData.IsPointerMoving() || !IsActive() || !IsInteractable())
            return;

        var previous = eventData.selectedObject;
        Select();
        PlayNavigationOnChange(eventData, previous);
    }

    public override void OnMove(AxisEventData eventData)
    {
        var previous = eventData.selectedObject;
        base.OnMove(eventData);
        PlayNavigationOnChange(eventData, previous);
    }

    private static void PlayNavigationOnChange(BaseEventData eventData, GameObject previous)
    {
        var selected = eventData.selectedObject;
        if (selected != previous && selected != null
            && selected.TryGetComponent<MenuButton>(out var button) && button.IsActive() && button.IsInteractable())
            AudioManager.Instance?.PlaySFX(SoundId.MenuNavigate);
    }

    public void OnCancel(BaseEventData eventData)
    {
        onCancel.Invoke();
        eventData.Use();
    }

    protected override void DoStateTransition(SelectionState state, bool instant)
    {
        if (fill == null || label == null)
            return;

        // The EventSystem owns focus. Pointer highlight alone should not invert a second button.
        bool inverted = state == SelectionState.Selected || state == SelectionState.Pressed;
        fill.color = state == SelectionState.Pressed
            ? new Color32(153, 153, 153, 255)
            : inverted ? Color.white : Color.black;
        label.color = inverted ? Color.black : Color.white;
    }
}
