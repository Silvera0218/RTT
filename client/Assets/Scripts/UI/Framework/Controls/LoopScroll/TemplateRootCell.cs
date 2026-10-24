using UnityEngine;

namespace MiniGameKit.UI.Controls
{
    public sealed class TemplateRootCell : ScrollCellBase
    {
        public static TemplateRootCell CreateFromTemplate(RectTransform parent, RectTransform template)
        {
            if (template == null || template.GetComponent<TemplateRootCell>() == null)
                throw new System.InvalidOperationException("LoopScrollView template requires a serialized TemplateRootCell.");
            RectTransform instance = Object.Instantiate(template, parent);
            instance.gameObject.SetActive(true);
            return instance.GetComponent<TemplateRootCell>();
        }
    }
}

