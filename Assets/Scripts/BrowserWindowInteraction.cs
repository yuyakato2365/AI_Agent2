/*
using UnityEngine;
using UnityEngine.EventSystems;

public class BrowserWindowDragHandle : MonoBehaviour,
    IPointerDownHandler,
    IBeginDragHandler,
    IDragHandler,
    IEndDragHandler
{
    [Header("Target")]
    [SerializeField]
    private RectTransform windowRoot;

    [SerializeField]
    private RectTransform dragAreaRoot;

    [Header("Options")]
    [SerializeField]
    private bool bringToFrontOnPointerDown = true;

    [SerializeField]
    private bool clampToDragArea = false;

    private Canvas rootCanvas;
    private Camera eventCamera;

    private Vector2 pointerOffset;
    private bool isDragging = false;

    public bool IsDragging => isDragging;

    private void Awake()
    {
        if (windowRoot == null)
        {
            windowRoot = GetComponentInParent<RectTransform>();
        }

        if (dragAreaRoot == null && windowRoot != null && windowRoot.parent is RectTransform parentRect)
        {
            dragAreaRoot = parentRect;
        }

        rootCanvas = GetComponentInParent<Canvas>();

        if (rootCanvas != null)
        {
            if (rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                eventCamera = null;
            }
            else
            {
                eventCamera = rootCanvas.worldCamera;
            }
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (windowRoot == null)
        {
            return;
        }

        if (bringToFrontOnPointerDown)
        {
            windowRoot.SetAsLastSibling();
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (windowRoot == null)
        {
            return;
        }

        isDragging = true;

        if (bringToFrontOnPointerDown)
        {
            windowRoot.SetAsLastSibling();
        }

        var parentRect = windowRoot.parent as RectTransform;
        if (parentRect == null)
        {
            return;
        }

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentRect,
            eventData.position,
            eventCamera,
            out var localPointerPosition))
        {
            pointerOffset = windowRoot.anchoredPosition - localPointerPosition;
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (windowRoot == null)
        {
            return;
        }

        var parentRect = windowRoot.parent as RectTransform;
        if (parentRect == null)
        {
            return;
        }

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentRect,
            eventData.position,
            eventCamera,
            out var localPointerPosition))
        {
            return;
        }

        var targetPosition = localPointerPosition + pointerOffset;

        if (clampToDragArea && dragAreaRoot != null)
        {
            targetPosition = ClampAnchoredPositionToArea(windowRoot, dragAreaRoot, targetPosition);
        }

        windowRoot.anchoredPosition = targetPosition;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        isDragging = false;
    }

    private Vector2 ClampAnchoredPositionToArea(
        RectTransform targetWindow,
        RectTransform area,
        Vector2 desiredAnchoredPosition)
    {
        // ‚Ü‚¸ desiredAnchoredPosition ‚ð‰¼‚É“K—p‚µ‚½‚Æ‚«‚ÌŽl‹÷‚ð area ƒ[ƒJƒ‹À•WŒn‚ÅŒ©‚½‚¢
        var original = targetWindow.anchoredPosition;
        targetWindow.anchoredPosition = desiredAnchoredPosition;

        Vector3[] windowCorners = new Vector3[4];
        Vector3[] areaCorners = new Vector3[4];

        targetWindow.GetWorldCorners(windowCorners);
        area.GetWorldCorners(areaCorners);

        // world -> area local
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);

        for (int i = 0; i < 4; i++)
        {
            Vector2 localPoint = area.InverseTransformPoint(windowCorners[i]);
            min = Vector2.Min(min, localPoint);
            max = Vector2.Max(max, localPoint);
        }

        Vector2 areaMin = area.InverseTransformPoint(areaCorners[0]);
        Vector2 areaMax = area.InverseTransformPoint(areaCorners[2]);

        Vector2 correction = Vector2.zero;

        if (min.x < areaMin.x) correction.x += areaMin.x - min.x;
        if (max.x > areaMax.x) correction.x += areaMax.x - max.x;
        if (min.y < areaMin.y) correction.y += areaMin.y - min.y;
        if (max.y > areaMax.y) correction.y += areaMax.y - max.y;

        targetWindow.anchoredPosition = original;
        return desiredAnchoredPosition + correction;
    }
}
*/

/*
using UnityEngine;
using UnityEngine.EventSystems;

public class BrowserWindowInteraction : MonoBehaviour,
    IPointerDownHandler,
    IBeginDragHandler,
    IDragHandler,
    IEndDragHandler
{
    [Header("References")]
    [SerializeField]
    private RectTransform windowRoot;

    [SerializeField]
    private RectTransform dragAreaRoot;

    [Header("Hover")]
    [SerializeField]
    private bool enableHoverScale = true;

    [SerializeField]
    private float hoverScale = 1.05f;

    [SerializeField]
    private float hoverLerpSpeed = 10f;

    [Header("Drag")]
    [SerializeField]
    private bool bringToFrontOnPointerDown = true;

    [SerializeField]
    private bool clampToDragArea = false;

    [Header("Double Click Expand")]
    [SerializeField]
    private bool enableDoubleClickExpand = true;

    [SerializeField]
    private float doubleClickThreshold = 0.3f;

    [SerializeField]
    private Vector2 expandedSize = new Vector2(1100f, 700f);

    [SerializeField]
    private Vector2 expandedAnchoredPosition = Vector2.zero;

    private Canvas rootCanvas;
    private Camera eventCamera;

    private Vector2 pointerOffset;
    private bool isDragging = false;

    private float lastClickTime = -999f;

    private Vector2 normalAnchoredPosition;
    private Vector2 normalSizeDelta;
    private Vector3 normalScale = Vector3.one;

    private bool isExpanded = false;
    private bool hasStoredNormalState = false;

    private void Awake()
    {
        if (windowRoot == null)
        {
            var parentRect = GetComponentInParent<RectTransform>();
            if (parentRect != null)
            {
                windowRoot = parentRect;
            }
        }

        if (dragAreaRoot == null && windowRoot != null && windowRoot.parent is RectTransform parent)
        {
            dragAreaRoot = parent;
        }

        rootCanvas = GetComponentInParent<Canvas>();

        if (rootCanvas != null)
        {
            eventCamera = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null
                : rootCanvas.worldCamera;
        }

        if (windowRoot != null)
        {
            normalAnchoredPosition = windowRoot.anchoredPosition;
            normalSizeDelta = windowRoot.sizeDelta;
            normalScale = windowRoot.localScale;
            hasStoredNormalState = true;
        }
    }

    private void Update()
    {
        if (windowRoot == null)
        {
            return;
        }

        UpdateHoverScale();
    }

    private void UpdateHoverScale()
    {
        if (!enableHoverScale)
        {
            return;
        }

        if (isExpanded)
        {
            windowRoot.localScale = Vector3.Lerp(
                windowRoot.localScale,
                Vector3.one,
                Time.unscaledDeltaTime * hoverLerpSpeed
            );
            return;
        }

        bool isMouseOverWindow = RectTransformUtility.RectangleContainsScreenPoint(
            windowRoot,
            Input.mousePosition,
            eventCamera
        );

        Vector3 targetScale = isMouseOverWindow
            ? Vector3.one * hoverScale
            : Vector3.one;

        windowRoot.localScale = Vector3.Lerp(
            windowRoot.localScale,
            targetScale,
            Time.unscaledDeltaTime * hoverLerpSpeed
        );
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (windowRoot == null)
        {
            return;
        }

        if (bringToFrontOnPointerDown)
        {
            windowRoot.SetAsLastSibling();
        }

        if (!enableDoubleClickExpand)
        {
            return;
        }

        if (Time.unscaledTime - lastClickTime <= doubleClickThreshold)
        {
            ToggleExpanded();
            lastClickTime = -999f;
        }
        else
        {
            lastClickTime = Time.unscaledTime;
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (windowRoot == null)
        {
            return;
        }

        if (isExpanded)
        {
            return;
        }

        isDragging = true;

        if (bringToFrontOnPointerDown)
        {
            windowRoot.SetAsLastSibling();
        }

        var parentRect = windowRoot.parent as RectTransform;
        if (parentRect == null)
        {
            return;
        }

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentRect,
            eventData.position,
            eventCamera,
            out var localPointerPosition))
        {
            pointerOffset = windowRoot.anchoredPosition - localPointerPosition;
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (windowRoot == null)
        {
            return;
        }

        if (isExpanded)
        {
            return;
        }

        var parentRect = windowRoot.parent as RectTransform;
        if (parentRect == null)
        {
            return;
        }

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentRect,
            eventData.position,
            eventCamera,
            out var localPointerPosition))
        {
            return;
        }

        var targetPosition = localPointerPosition + pointerOffset;

        if (clampToDragArea && dragAreaRoot != null)
        {
            targetPosition = ClampAnchoredPositionToArea(windowRoot, dragAreaRoot, targetPosition);
        }

        windowRoot.anchoredPosition = targetPosition;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        isDragging = false;
    }

    private void ToggleExpanded()
    {
        if (windowRoot == null)
        {
            return;
        }

        if (!hasStoredNormalState)
        {
            normalAnchoredPosition = windowRoot.anchoredPosition;
            normalSizeDelta = windowRoot.sizeDelta;
            normalScale = windowRoot.localScale;
            hasStoredNormalState = true;
        }

        if (!isExpanded)
        {
            // Šg‘å‘O‚Ì’Êíó‘Ô‚ð•Û‘¶
            normalAnchoredPosition = windowRoot.anchoredPosition;
            normalSizeDelta = windowRoot.sizeDelta;
            normalScale = Vector3.one;

            windowRoot.localScale = Vector3.one;
            windowRoot.anchoredPosition = expandedAnchoredPosition;
            windowRoot.sizeDelta = expandedSize;
            isExpanded = true;
        }
        else
        {
            windowRoot.localScale = Vector3.one;
            windowRoot.anchoredPosition = normalAnchoredPosition;
            windowRoot.sizeDelta = normalSizeDelta;
            isExpanded = false;
        }
    }

    private Vector2 ClampAnchoredPositionToArea(
        RectTransform targetWindow,
        RectTransform area,
        Vector2 desiredAnchoredPosition)
    {
        var original = targetWindow.anchoredPosition;
        targetWindow.anchoredPosition = desiredAnchoredPosition;

        Vector3[] windowCorners = new Vector3[4];
        Vector3[] areaCorners = new Vector3[4];

        targetWindow.GetWorldCorners(windowCorners);
        area.GetWorldCorners(areaCorners);

        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);

        for (int i = 0; i < 4; i++)
        {
            Vector2 localPoint = area.InverseTransformPoint(windowCorners[i]);
            min = Vector2.Min(min, localPoint);
            max = Vector2.Max(max, localPoint);
        }

        Vector2 areaMin = area.InverseTransformPoint(areaCorners[0]);
        Vector2 areaMax = area.InverseTransformPoint(areaCorners[2]);

        Vector2 correction = Vector2.zero;

        if (min.x < areaMin.x) correction.x += areaMin.x - min.x;
        if (max.x > areaMax.x) correction.x += areaMax.x - max.x;
        if (min.y < areaMin.y) correction.y += areaMin.y - min.y;
        if (max.y > areaMax.y) correction.y += areaMax.y - max.y;

        targetWindow.anchoredPosition = original;
        return desiredAnchoredPosition + correction;
    }
}

*/

using UnityEngine;
using UnityEngine.EventSystems;

public class BrowserWindowInteraction : MonoBehaviour,
    IPointerDownHandler,
    IPointerClickHandler,
    IPointerEnterHandler,
    IPointerExitHandler,
    IBeginDragHandler,
    IDragHandler,
    IEndDragHandler
{
    [Header("References")]
    [SerializeField]
    private RectTransform windowRoot;

    [SerializeField]
    private RectTransform dragAreaRoot;

    [Header("Hover")]
    [SerializeField]
    private bool enableHoverScale = true;

    [SerializeField]
    private float hoverScaleMultiplier = 1.05f;

    [SerializeField]
    private float hoverLerpSpeed = 10f;

    [Header("Drag")]
    [SerializeField]
    private bool bringToFrontOnPointerDown = true;

    [SerializeField]
    private bool clampToDragArea = false;

    [Header("Double Click Expand")]
    [SerializeField]
    private bool enableDoubleClickExpand = true;

    [SerializeField]
    private float doubleClickThreshold = 0.3f;

    [SerializeField]
    private float expandedScaleMultiplier = 1.35f;

    [SerializeField]
    private Vector2 expandedAnchoredPosition = Vector2.zero;

    [SerializeField]
    private bool moveToExpandedPositionOnExpand = true;

    private Canvas rootCanvas;
    private Camera eventCamera;

    private Vector2 pointerOffset;
    private bool isDragging = false;
    private bool draggedThisClick = false;
    private bool isPointerOver = false;

    private float lastClickTime = -999f;

    private Vector2 normalAnchoredPosition;
    private Vector3 normalScale = Vector3.one;

    private bool isExpanded = false;
    private bool hasStoredNormalState = false;

    public bool IsExpanded => isExpanded;
    public bool IsDragging => isDragging;

    private void Awake()
    {
        if (windowRoot == null)
        {
            Debug.LogWarning("BrowserWindowInteraction: windowRoot is not assigned. Please assign BrowserWindow root RectTransform.");
        }

        if (dragAreaRoot == null && windowRoot != null && windowRoot.parent is RectTransform parent)
        {
            dragAreaRoot = parent;
        }

        rootCanvas = GetComponentInParent<Canvas>();

        if (rootCanvas != null)
        {
            eventCamera = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null
                : rootCanvas.worldCamera;
        }
    }

    private void Start()
    {
        if (windowRoot != null)
        {
            normalAnchoredPosition = windowRoot.anchoredPosition;
            normalScale = windowRoot.localScale;
            hasStoredNormalState = true;
        }
    }

    private void Update()
    {
        if (windowRoot == null)
        {
            return;
        }

        UpdateScale();
    }

    private void UpdateScale()
    {
        Vector3 targetScale = normalScale;

        if (isExpanded)
        {
            targetScale = normalScale * expandedScaleMultiplier;
        }
        else if (enableHoverScale && isPointerOver)
        {
            targetScale = normalScale * hoverScaleMultiplier;
        }

        windowRoot.localScale = Vector3.Lerp(
            windowRoot.localScale,
            targetScale,
            Time.unscaledDeltaTime * hoverLerpSpeed
        );
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        isPointerOver = true;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isPointerOver = false;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (windowRoot == null)
        {
            return;
        }

        if (bringToFrontOnPointerDown)
        {
            windowRoot.SetAsLastSibling();
        }

        draggedThisClick = false;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (windowRoot == null)
        {
            return;
        }

        if (!enableDoubleClickExpand)
        {
            return;
        }

        if (draggedThisClick)
        {
            return;
        }

        if (eventData.button != PointerEventData.InputButton.Left)
        {
            return;
        }

        if (Time.unscaledTime - lastClickTime <= doubleClickThreshold)
        {
            ToggleExpanded();
            lastClickTime = -999f;
        }
        else
        {
            lastClickTime = Time.unscaledTime;
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (windowRoot == null)
        {
            return;
        }

        isDragging = true;
        draggedThisClick = true;

        if (bringToFrontOnPointerDown)
        {
            windowRoot.SetAsLastSibling();
        }

        var parentRect = windowRoot.parent as RectTransform;
        if (parentRect == null)
        {
            return;
        }

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentRect,
            eventData.position,
            eventCamera,
            out var localPointerPosition))
        {
            pointerOffset = windowRoot.anchoredPosition - localPointerPosition;
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (windowRoot == null)
        {
            return;
        }

        var parentRect = windowRoot.parent as RectTransform;
        if (parentRect == null)
        {
            return;
        }

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentRect,
            eventData.position,
            eventCamera,
            out var localPointerPosition))
        {
            return;
        }

        var targetPosition = localPointerPosition + pointerOffset;

        if (clampToDragArea && dragAreaRoot != null)
        {
            targetPosition = ClampAnchoredPositionToArea(windowRoot, dragAreaRoot, targetPosition);
        }

        windowRoot.anchoredPosition = targetPosition;

        // Šg‘å’†‚É“®‚©‚µ‚½ˆÊ’u‚ðAk¬Œã‚Ì’ÊíˆÊ’u‚É‚à”½‰f‚·‚é
        if (isExpanded)
        {
            normalAnchoredPosition = targetPosition;
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        isDragging = false;
    }

    private void ToggleExpanded()
    {
        if (windowRoot == null)
        {
            return;
        }

        if (!hasStoredNormalState)
        {
            normalAnchoredPosition = windowRoot.anchoredPosition;
            normalScale = windowRoot.localScale;
            hasStoredNormalState = true;
        }

        if (!isExpanded)
        {
            normalAnchoredPosition = windowRoot.anchoredPosition;
            normalScale = windowRoot.localScale;

            if (moveToExpandedPositionOnExpand)
            {
                windowRoot.anchoredPosition = expandedAnchoredPosition;
            }

            isExpanded = true;
        }
        else
        {
            windowRoot.anchoredPosition = normalAnchoredPosition;
            isExpanded = false;
        }
    }

    private Vector2 ClampAnchoredPositionToArea(
        RectTransform targetWindow,
        RectTransform area,
        Vector2 desiredAnchoredPosition)
    {
        var original = targetWindow.anchoredPosition;
        targetWindow.anchoredPosition = desiredAnchoredPosition;

        Vector3[] windowCorners = new Vector3[4];
        Vector3[] areaCorners = new Vector3[4];

        targetWindow.GetWorldCorners(windowCorners);
        area.GetWorldCorners(areaCorners);

        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);

        for (int i = 0; i < 4; i++)
        {
            Vector2 localPoint = area.InverseTransformPoint(windowCorners[i]);
            min = Vector2.Min(min, localPoint);
            max = Vector2.Max(max, localPoint);
        }

        Vector2 areaMin = area.InverseTransformPoint(areaCorners[0]);
        Vector2 areaMax = area.InverseTransformPoint(areaCorners[2]);

        Vector2 correction = Vector2.zero;

        if (min.x < areaMin.x) correction.x += areaMin.x - min.x;
        if (max.x > areaMax.x) correction.x += areaMax.x - max.x;
        if (min.y < areaMin.y) correction.y += areaMin.y - min.y;
        if (max.y > areaMax.y) correction.y += areaMax.y - max.y;

        targetWindow.anchoredPosition = original;
        return desiredAnchoredPosition + correction;
    }
}