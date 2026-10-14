using UnityEngine;
using UnityEngine.EventSystems;

namespace MiniGameKit.UI
{
    /// <summary>摇杆模式：Free 跟随手指移动底盘，Fixed 底盘固定。</summary>
    public enum JoystickMode
    {
        Free,
        Fixed,
    }

    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public RectTransform touchArea;
        public RectTransform background;
        public RectTransform handle;
        public float radius = 76f;

        [Tooltip("摇杆模式：Free 跟随手指 / Fixed 固定底盘")]
        public JoystickMode mode = JoystickMode.Free;

        private bool isPressed;
        private bool hasInitialBackgroundPosition;
        private Vector2 initialBackgroundPosition;

        public Vector2 InputVector { get; private set; }

        private void Awake()
        {
            CacheInitialBackgroundPosition();
            EnsureTouchAreaRelay();
        }

        private void OnEnable()
        {
            CacheInitialBackgroundPosition();
            EnsureTouchAreaRelay();
        }

        private void OnDisable()
        {
            ResetJoystick();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            isPressed = true;
            UpdateFromPointer(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!isPressed)
            {
                return;
            }

            UpdateFromPointer(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            isPressed = false;
            ResetJoystick();
        }

        private void UpdateFromPointer(PointerEventData eventData)
        {
            if (touchArea == null || background == null || handle == null)
            {
                return;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                touchArea,
                eventData.position,
                eventData.pressEventCamera,
                out Vector2 pointerLocalPosition);

            float safeRadius = Mathf.Max(1f, radius);
            if (mode == JoystickMode.Fixed)
            {
                UpdateFixedJoystick(pointerLocalPosition, safeRadius);
                return;
            }

            UpdateFreeJoystick(pointerLocalPosition, safeRadius);
        }

        private void UpdateFreeJoystick(Vector2 pointerLocalPosition, float safeRadius)
        {
            Vector2 backgroundCenter = GetBackgroundCenterInTouchArea();
            Vector2 candidateCenter = CalculateAxisFollowCenter(pointerLocalPosition, backgroundCenter, safeRadius);
            Vector2 clampedCenter = ClampBackgroundCenterInTouchArea(candidateCenter);
            SetBackgroundCenterInTouchArea(clampedCenter);

            Vector2 handleOffset = pointerLocalPosition - candidateCenter;
            bool baseWasClamped = (clampedCenter - candidateCenter).sqrMagnitude > 0.0001f;
            if (baseWasClamped || handleOffset.sqrMagnitude > safeRadius * safeRadius)
            {
                handleOffset = pointerLocalPosition - clampedCenter;
            }

            Vector2 clamped = Vector2.ClampMagnitude(handleOffset, safeRadius);
            InputVector = clamped / safeRadius;
            handle.anchoredPosition = clamped;
        }

        private void UpdateFixedJoystick(Vector2 pointerLocalPosition, float safeRadius)
        {
            Vector2 backgroundCenter = GetBackgroundCenterInTouchArea();
            Vector2 clamped = Vector2.ClampMagnitude(pointerLocalPosition - backgroundCenter, safeRadius);
            InputVector = clamped / safeRadius;
            handle.anchoredPosition = clamped;
        }

        private static Vector2 CalculateAxisFollowCenter(Vector2 pointer, Vector2 center, float radius)
        {
            center.x = CalculateAxisFollowValue(pointer.x, center.x, radius);
            center.y = CalculateAxisFollowValue(pointer.y, center.y, radius);
            return center;
        }

        private static float CalculateAxisFollowValue(float pointer, float center, float radius)
        {
            if (pointer - center > radius)
            {
                return pointer - radius;
            }

            if (center - pointer > radius)
            {
                return pointer + radius;
            }

            return center;
        }

        private Vector2 GetBackgroundCenterInTouchArea()
        {
            return touchArea.InverseTransformPoint(background.position);
        }

        private void SetBackgroundCenterInTouchArea(Vector2 center)
        {
            background.position = touchArea.TransformPoint(center);
        }

        private Vector2 ClampBackgroundCenterInTouchArea(Vector2 center)
        {
            Rect touchRect = touchArea.rect;
            GetBackgroundBoundsOffsetInTouchArea(out Vector2 minOffset, out Vector2 maxOffset);

            float minX = touchRect.xMin - minOffset.x;
            float maxX = touchRect.xMax - maxOffset.x;
            float minY = touchRect.yMin - minOffset.y;
            float maxY = touchRect.yMax - maxOffset.y;

            center.x = ClampAxis(center.x, minX, maxX);
            center.y = ClampAxis(center.y, minY, maxY);
            return center;
        }

        private void GetBackgroundBoundsOffsetInTouchArea(out Vector2 minOffset, out Vector2 maxOffset)
        {
            Vector2 center = GetBackgroundCenterInTouchArea();
            Vector3[] corners = new Vector3[4];
            background.GetWorldCorners(corners);

            Vector2 min = touchArea.InverseTransformPoint(corners[0]);
            Vector2 max = min;
            for (int i = 1; i < corners.Length; i++)
            {
                Vector2 corner = touchArea.InverseTransformPoint(corners[i]);
                min = Vector2.Min(min, corner);
                max = Vector2.Max(max, corner);
            }

            minOffset = min - center;
            maxOffset = max - center;
        }

        private static float ClampAxis(float value, float min, float max)
        {
            if (min > max)
            {
                return (min + max) * 0.5f;
            }

            return Mathf.Clamp(value, min, max);
        }

        private void ResetJoystick()
        {
            InputVector = Vector2.zero;
            if (handle != null)
            {
                handle.anchoredPosition = Vector2.zero;
            }

            if (background != null && hasInitialBackgroundPosition)
            {
                background.anchoredPosition = initialBackgroundPosition;
            }
        }

        private void CacheInitialBackgroundPosition()
        {
            if (hasInitialBackgroundPosition || background == null)
            {
                return;
            }

            initialBackgroundPosition = background.anchoredPosition;
            hasInitialBackgroundPosition = true;
        }

        private void EnsureTouchAreaRelay()
        {
            if (touchArea == null || touchArea == transform)
            {
                return;
            }

            VirtualJoystickTouchArea relay = touchArea.GetComponent<VirtualJoystickTouchArea>();
            if (relay == null)
            {
                relay = touchArea.gameObject.AddComponent<VirtualJoystickTouchArea>();
            }

            relay.Target = this;
        }
    }

    public sealed class VirtualJoystickTouchArea : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public VirtualJoystick Target { get; set; }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (Target != null)
            {
                Target.OnPointerDown(eventData);
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Target != null)
            {
                Target.OnDrag(eventData);
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (Target != null)
            {
                Target.OnPointerUp(eventData);
            }
        }
    }
}
