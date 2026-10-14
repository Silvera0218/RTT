using UnityEngine;

namespace MiniGameKit.UI.Controls
{
    public sealed class TemplateRootCell : ScrollCellBase
    {
        public static TemplateRootCell CreateFromTemplate(RectTransform parent, RectTransform template)
        {
            RectTransform instance = Object.Instantiate(template, parent);
            instance.gameObject.SetActive(true);

            TemplateRootCell cell = instance.GetComponent<TemplateRootCell>();
            if (cell == null)
            {
                cell = instance.gameObject.AddComponent<TemplateRootCell>();
            }

            return cell;
        }
    }
}

