using UnityEngine;
using UnityEngine.EventSystems;

public class BrowserWindowInteraction2 : MonoBehaviour,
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

    [Header("Display Scale Mode")]
    [SerializeField]
    private bool useDisplayScaleMode = true;

    [SerializeField]
    private float collapsedDisplayScaleMultiplier = 0.55f;

    [SerializeField]
    private float expandedDisplayScaleMultiplier = 1.0f;

    [SerializeField]
    private float hoverScaleMultiplierWhenCollapsed = 1.03f;

    [SerializeField]
    private float hoverScaleMultiplierWhenExpanded = 1.0f;

    [SerializeField]
    private float scaleLerpSpeed = 10f;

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
    private Vector3 designScale = Vector3.one;

    private bool isExpanded = false;
    private bool hasStoredNormalState = false;

    public bool IsExpanded => isExpanded;
    public bool IsDragging => isDragging;

    private void Awake()
    {
        if (windowRoot == null)
        {
            Debug.LogWarning("BrowserWindowInteraction: windowRoot is not assigned. Please assign window root RectTransform.");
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
            designScale = windowRoot.localScale;
            hasStoredNormalState = true;

            if (useDisplayScaleMode)
            {
                windowRoot.localScale = designScale * collapsedDisplayScaleMultiplier;
            }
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
        Vector3 targetScale = designScale;

        if (useDisplayScaleMode)
        {
            if (isExpanded)
            {
                targetScale = designScale * expandedDisplayScaleMultiplier;

                if (isPointerOver)
                {
                    targetScale *= hoverScaleMultiplierWhenExpanded;
                }
            }
            else
            {
                targetScale = designScale * collapsedDisplayScaleMultiplier;

                if (isPointerOver)
                {
                    targetScale *= hoverScaleMultiplierWhenCollapsed;
                }
            }
        }
        else
        {
            targetScale = designScale;

            if (isExpanded)
            {
                targetScale = designScale * expandedDisplayScaleMultiplier;
            }
            else if (isPointerOver)
            {
                targetScale = designScale * hoverScaleMultiplierWhenCollapsed;
            }
        }

        windowRoot.localScale = Vector3.Lerp(
            windowRoot.localScale,
            targetScale,
            Time.unscaledDeltaTime * scaleLerpSpeed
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

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentRect,
            eventData.position,
            eventCamera,
            out var localPointerPosition))
        {
            var targetPosition = localPointerPosition + pointerOffset;

            if (clampToDragArea && dragAreaRoot != null)
            {
                targetPosition = ClampAnchoredPositionToArea(targetPosition, parentRect);
            }

            windowRoot.anchoredPosition = targetPosition;

            if (!isExpanded)
            {
                normalAnchoredPosition = targetPosition;
            }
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
            designScale = windowRoot.localScale;
            hasStoredNormalState = true;
        }

        isExpanded = !isExpanded;

        if (isExpanded)
        {
            if (moveToExpandedPositionOnExpand)
            {
                windowRoot.anchoredPosition = expandedAnchoredPosition;
            }
        }
        else
        {
            windowRoot.anchoredPosition = normalAnchoredPosition;
        }
    }

    private Vector2 ClampAnchoredPositionToArea(Vector2 targetPosition, RectTransform parentRect)
    {
        if (dragAreaRoot == null || windowRoot == null)
        {
            return targetPosition;
        }

        var areaRect = dragAreaRoot.rect;
        var windowRect = windowRoot.rect;

        var currentScale = windowRoot.localScale;
        var scaledWidth = windowRect.width * currentScale.x;
        var scaledHeight = windowRect.height * currentScale.y;

        var minX = areaRect.xMin + scaledWidth * windowRoot.pivot.x;
        var maxX = areaRect.xMax - scaledWidth * (1f - windowRoot.pivot.x);
        var minY = areaRect.yMin + scaledHeight * windowRoot.pivot.y;
        var maxY = areaRect.yMax - scaledHeight * (1f - windowRoot.pivot.y);

        targetPosition.x = Mathf.Clamp(targetPosition.x, minX, maxX);
        targetPosition.y = Mathf.Clamp(targetPosition.y, minY, maxY);

        return targetPosition;
    }
}