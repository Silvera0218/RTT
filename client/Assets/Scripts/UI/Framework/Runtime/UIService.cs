using System;
using System.Collections.Generic;
using MiniGameKit.Core;
using UnityEngine;

namespace MiniGameKit.UI
{
    /// <summary>
    /// Mounts UI views into the configured layers and owns mounted Unity instances.
    /// </summary>
    public sealed class UIService : IUIService
    {
        private readonly UIConfig uiConfig;
        private readonly IDeviceService deviceService;
        private readonly List<ViewHandle> views = new List<ViewHandle>();
        private bool isDisposed;

        /// <summary>
        /// Creates a service using a validated scene root and configuration asset.
        /// </summary>
        public UIService(
            UIRoot uiRoot,
            UIConfig uiConfig,
            IDeviceService deviceService = null)
        {
            UIRoot = uiRoot != null ? uiRoot : throw new ArgumentNullException(nameof(uiRoot));
            this.uiConfig = uiConfig != null ? uiConfig : throw new ArgumentNullException(nameof(uiConfig));
            this.deviceService = deviceService;
            UIRoot.ValidateForStartup();
            this.uiConfig.ValidateForStartup();
        }

        /// <summary>Gets the scene-owned root used for mounted views.</summary>
        public UIRoot UIRoot { get; }

        /// <summary>Gets a UI layer by its fixed presentation order.</summary>
        public RectTransform GetLayer(UILayer layer)
        {
            ThrowIfDisposed();
            return UIRoot.GetLayer(layer);
        }

        /// <summary>Mounts a RectTransform using the layer configured for its view identity.</summary>
        public IUIViewHandle Mount(Transform view, UIViewKey viewKey)
        {
            ThrowIfDisposed();
            if (view == null)
            {
                throw new ArgumentNullException(nameof(view));
            }

            if (!(view is RectTransform viewRect))
            {
                throw new InvalidOperationException(
                    $"UI view '{view.name}' must use RectTransform as its root component.");
            }

            viewRect.SetParent(GetLayer(uiConfig.Get(viewKey).Layer), false);
            viewRect.anchorMin = Vector2.zero;
            viewRect.anchorMax = Vector2.one;
            viewRect.anchoredPosition = Vector2.zero;
            viewRect.sizeDelta = Vector2.zero;
            viewRect.localRotation = Quaternion.identity;
            viewRect.localScale = Vector3.one;
            UISafeAreaAdapter safeAreaAdapter = view.GetComponent<UISafeAreaAdapter>();
            if (safeAreaAdapter != null)
                safeAreaAdapter.Bind(deviceService);
            var handle = new ViewHandle(this, view);
            views.Add(handle);
            return handle;
        }

        /// <summary>Destroys all mounted views owned by this service.</summary>
        public void Dispose()
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;
            for (int i = views.Count - 1; i >= 0; i--)
            {
                views[i].Dispose();
            }

            views.Clear();
        }

        private void Release(ViewHandle handle)
        {
            views.Remove(handle);
            if (handle.ViewTransform != null)
            {
                UnityEngine.Object.Destroy(handle.ViewTransform.gameObject);
            }
        }

        private void ThrowIfDisposed()
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException(nameof(UIService));
            }
        }

        private sealed class ViewHandle : IUIViewHandle
        {
            private UIService owner;

            public ViewHandle(UIService owner, Transform viewTransform)
            {
                this.owner = owner;
                ViewTransform = viewTransform;
            }

            public Transform ViewTransform { get; private set; }

            public void Dispose()
            {
                UIService currentOwner = owner;
                if (currentOwner == null)
                {
                    return;
                }

                owner = null;
                currentOwner.Release(this);
                ViewTransform = null;
            }
        }
    }
}
