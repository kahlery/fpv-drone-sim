using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;

// Touch-friendly virtual joystick. Tapping/dragging anywhere inside the
// background jumps the handle to that point; each axis can independently
// spring back to a rest value on release (used to make the throttle stick
// hold its position like a real transmitter while yaw/pitch/roll recenter).
//
// With dynamicOrigin enabled, this component instead sits on a large
// invisible touch zone (its own RectTransform) - on touch-down, the
// background (and its child handle) jump to spawn centered on the touch
// point, clamped so the stick stays fully inside that zone. It stays put
// (fully visible) after release, then after returnDelay seconds eases
// back to defaultPosition at fadedAlpha - an idle "home" state - unless
// touched again first. Used for a floating stick that can appear anywhere
// the player first touches within an area of the screen.
[RequireComponent(typeof(RectTransform))]
public class Joystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    public RectTransform background;
    public RectTransform handle;
    public bool recenterX = true;
    public bool recenterY = true;
    public Vector2 restValue = Vector2.zero;

    [Header("Dynamic (floating) origin")]
    public bool dynamicOrigin = false;
    public CanvasGroup visibilityGroup;
    public Vector2 defaultPosition = Vector2.zero;
    public float returnDelay = 1f;
    [Range(0f, 1f)] public float fadedAlpha = 0.35f;

    public Vector2 Value { get; private set; }
    public bool IsBeingDragged { get; private set; }

    RectTransform rect;
    Coroutine returnRoutine;

    void Awake()
    {
        rect = background != null ? background : (RectTransform)transform;
        SetValue(restValue);
        if (dynamicOrigin) ResetToDefault();
    }

    void OnEnable()
    {
        SetValue(restValue);
        if (dynamicOrigin) ResetToDefault();
    }

    void OnDisable()
    {
        if (returnRoutine != null) StopCoroutine(returnRoutine);
        returnRoutine = null;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (returnRoutine != null)
        {
            StopCoroutine(returnRoutine);
            returnRoutine = null;
        }

        IsBeingDragged = true;
        if (dynamicOrigin)
        {
            SpawnAtTouch(eventData);
            SetVisible(1f);
        }
        OnDrag(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        Camera cam = eventData.pressEventCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position, cam, out Vector2 localPoint))
            return;

        float halfWidth = rect.rect.width * 0.5f;
        float halfHeight = rect.rect.height * 0.5f;
        if (halfWidth <= 0f || halfHeight <= 0f) return;

        Vector2 normalized = new Vector2(localPoint.x / halfWidth, localPoint.y / halfHeight);
        normalized = Vector2.ClampMagnitude(normalized, 1f);
        SetValue(normalized);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        IsBeingDragged = false;
        Vector2 v = Value;
        if (recenterX) v.x = restValue.x;
        if (recenterY) v.y = restValue.y;
        SetValue(v);

        if (dynamicOrigin)
            returnRoutine = StartCoroutine(ReturnToDefaultAfterDelay());
    }

    IEnumerator ReturnToDefaultAfterDelay()
    {
        yield return new WaitForSeconds(returnDelay);
        ResetToDefault();
        returnRoutine = null;
    }

    // Snaps the stick back to its idle "home" spot, faded, ready for the
    // next touch to spawn it somewhere new.
    void ResetToDefault()
    {
        if (background != null) background.anchoredPosition = defaultPosition;
        SetVisible(fadedAlpha);
    }

    // Moves the background (and the handle parented to it) so it's
    // centered on the touch point, clamped to stay fully inside this
    // component's own RectTransform (the touch zone).
    void SpawnAtTouch(PointerEventData eventData)
    {
        if (background == null) return;
        RectTransform zone = (RectTransform)transform;
        Camera cam = eventData.pressEventCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(zone, eventData.position, cam, out Vector2 localPoint))
            return;

        float halfWidth = background.rect.width * 0.5f;
        float halfHeight = background.rect.height * 0.5f;
        Rect bounds = zone.rect;
        localPoint.x = Mathf.Clamp(localPoint.x, bounds.xMin + halfWidth, bounds.xMax - halfWidth);
        localPoint.y = Mathf.Clamp(localPoint.y, bounds.yMin + halfHeight, bounds.yMax - halfHeight);

        background.anchoredPosition = localPoint;
    }

    void SetVisible(float alpha)
    {
        if (visibilityGroup != null) visibilityGroup.alpha = alpha;
    }

    void SetValue(Vector2 v)
    {
        Value = v;
        if (handle == null) return;
        float halfWidth = rect.rect.width * 0.5f;
        float halfHeight = rect.rect.height * 0.5f;
        handle.anchoredPosition = new Vector2(v.x * halfWidth, v.y * halfHeight);
    }
}
