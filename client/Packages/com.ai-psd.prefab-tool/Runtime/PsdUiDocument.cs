using System;
using System.Collections.Generic;

namespace AiPsd.PrefabTool.Runtime
{
    [Serializable]
    public sealed class PsdUiDocument
    {
        public string schemaVersion;
        public string psd;
        public PsdUiCanvas canvas;
        public List<PsdUiAsset> assets = new List<PsdUiAsset>();
    }

    [Serializable]
    public sealed class PsdUiCanvas
    {
        public float width;
        public float height;
    }

    [Serializable]
    public sealed class PsdUiAsset
    {
        public string id;
        public string name;
        public string exportName;
        public string sourceName;
        public string sourceLayerPath;
        public bool sourceHasChildren;
        public string type;
        public string parentId;
        public int order;
        public string hierarchyKind;
        public string preset;
        public string layerPath;
        public string anchor;
        public float opacity = 1f;
        // Optional tint for shared white UI sprites. Missing values retain the original white tint.
        public PsdUiColor imageTint;
        public PsdUiBounds bounds;
        public string exportPath;
        public string[] tags;
        public bool isContainer;
        public bool exportable;
        public PsdUiSliceBorder sliceBorder;
        public PsdUiTextInfo text;
        public bool textEdited;

        public bool HasTag(string tag)
        {
            if (tags == null || string.IsNullOrEmpty(tag))
            {
                return false;
            }

            for (int i = 0; i < tags.Length; i++)
            {
                if (string.Equals(tags[i], tag, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }

    [Serializable]
    public sealed class PsdUiSliceBorder
    {
        public float left;
        public float right;
        public float top;
        public float bottom;
    }

    [Serializable]
    public sealed class PsdUiBounds
    {
        public float x;
        public float y;
        public float width;
        public float height;
    }

    [Serializable]
    public sealed class PsdUiTextInfo
    {
        public string value;
        public string fontFamily;
        public float fontSize;
        public PsdUiColor color;
        public string alignment;
        public PsdUiTextBox box;
    }

    [Serializable]
    public sealed class PsdUiTextBox
    {
        public float width;
        public float height;
    }

    [Serializable]
    public sealed class PsdUiColor
    {
        public float r = 255;
        public float g = 255;
        public float b = 255;
        public float a = 255;
    }
}

