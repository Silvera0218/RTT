using System;
using UnityEngine;

namespace AiPsd.PrefabTool.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class PsdGeneratedMarker : MonoBehaviour
    {
        public string assetId;
        public string layerPath;
        public string generatedType;
        public string[] generatedTags = Array.Empty<string>();

        private void Reset()
        {
            ApplyHideFlags();
        }

        private void OnValidate()
        {
            ApplyHideFlags();
        }

        private void ApplyHideFlags()
        {
            hideFlags = HideFlags.HideInInspector;
        }
    }
}
