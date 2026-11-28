using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[RequireComponent(typeof(ScrollRect))]
public sealed class CreditsScrollNavigation : MonoBehaviour
{
    private const float NavigationSpeed = 85f;
    private const float WheelStep = 24f;
    private ScrollRect scroll;
    private InputAction move;
    private float verticalNavigation;

    private void Awake()
    {
        scroll = GetComponent<ScrollRect>();
    }

    private void OnEnable()
    {
        scroll.StopMovement();
        scroll.content.anchoredPosition = Vector2.zero;

        if (EventSystem.current?.currentInputModule is InputSystemUIInputModule inputModule)
            move = inputModule.move?.action;

        if (move != null)
        {
            move.performed += ReadNavigation;
            move.canceled += ReadNavigation;
        }
    }

    private void OnDisable()
    {
        if (move != null)
        {
            move.performed -= ReadNavigation;
            move.canceled -= ReadNavigation;
            move = null;
        }

        verticalNavigation = 0f;
    }

    private void ReadNavigation(InputAction.CallbackContext context)
    {
        verticalNavigation = context.ReadValue<Vector2>().y;
    }

    private void Update()
    {
        float distance = scroll.content.rect.height - scroll.viewport.rect.height;
        if (distance <= 0f)
            return;

        float offset = verticalNavigation * NavigationSpeed * Time.unscaledDeltaTime;

        // The shared menu input module has no wheel action. Handle it inside this viewport.
        if (Mouse.current is { } mouse
            && RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport, mouse.position.ReadValue()))
        {
            offset += mouse.scroll.ReadValue().y * WheelStep;
        }

        if (!Mathf.Approximately(offset, 0f))
            scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + offset / distance);
    }
}
