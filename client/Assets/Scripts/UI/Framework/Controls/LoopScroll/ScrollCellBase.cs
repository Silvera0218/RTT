using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.UI.Controls
{
    public abstract class ScrollCellBase : MonoBehaviour
    {
        private RectTransform _rectTransform;

        public int Index { get; private set; } = -1;
        public LoopScrollView OwnerLoopScrollView { get; private set; }

        public RectTransform RectTransform
        {
            get
            {
                if (_rectTransform == null)
                {
                    _rectTransform = transform as RectTransform;
                }

                return _rectTransform;
            }
        }

        public void SetIndex(int index)
        {
            Index = index;
        }

        internal void SetLoopScrollContext(LoopScrollView owner, int index)
        {
            OwnerLoopScrollView = owner;
            Index = index;
        }

        public void NotifySizeChanged(bool keepPosition = true)
        {
            if (OwnerLoopScrollView != null && Index >= 0)
            {
                OwnerLoopScrollView.NotifyItemSizeChanged(Index, keepPosition);
            }
        }

        public virtual void SetSelected(bool selected)
        {
        }

        public virtual float GetMeasuredSize(LoopScrollDirection direction)
        {
            RectTransform rectTransform = RectTransform;
            if (rectTransform == null)
            {
                return 1f;
            }

            float preferred = direction == LoopScrollDirection.Vertical
                ? LayoutUtility.GetPreferredHeight(rectTransform)
                : LayoutUtility.GetPreferredWidth(rectTransform);
            if (preferred > 0.1f)
            {
                return Mathf.Max(1f, preferred);
            }

            Rect rect = rectTransform.rect;
            float rectSize = direction == LoopScrollDirection.Vertical ? rect.height : rect.width;
            return Mathf.Max(1f, rectSize);
        }

        public virtual void OnRecycle()
        {
            OwnerLoopScrollView = null;
            Index = -1;
            gameObject.SetActive(false);
        }
    }
}

