using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class OptionsMuteButton : Button, IPointerMoveHandler
{
    [SerializeField] private Image fill;
    [SerializeField] private TMP_Text label;
    [SerializeField] private GameObject focusFrame;

    public bool Muted { get; private set; }

    public void OnPointerMove(PointerEventData eventData)
    {
        if (eventData.IsPointerMoving() && IsActive() && IsInteractable())
            Select();
    }

    public void SetMuted(bool muted)
    {
        Muted = muted;
        label.text = muted ? "UNMUTE" : "MUTE";
        DoStateTransition(currentSelectionState, true);
    }

    protected override void DoStateTransition(SelectionState state, bool instant)
    {
        if (fill == null || label == null || focusFrame == null)
            return;

        bool pressed = state == SelectionState.Pressed;
        fill.color = pressed ? new Color32(153, 153, 153, 255) : Muted ? Color.white : Color.black;
        label.color = pressed || Muted ? Color.black : Color.white;
        focusFrame.SetActive(state == SelectionState.Selected || pressed);
    }
}
