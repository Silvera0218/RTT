using UnityEngine.UI;

namespace MiniGameKit.UI
{
    public sealed class NonDrawingRaycastGraphic : Graphic
    {
        protected override void OnEnable()
        {
            base.OnEnable();
            raycastTarget = true;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
        }
    }
}
