using System;
using System.Collections.Generic;
using MiniGameKit.Core.Input;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MiniGameKit.UI
{
    /// <summary>
    /// Tests the current pointer position against UGUI raycast targets on the Unity main thread.
    /// The scene owns the injected event system; this adapter owns only reusable query state.
    /// </summary>
    public sealed class UguiPointerBlocker : IPointerBlocker
    {
        private readonly EventSystem eventSystem;
        private readonly PointerEventData pointerEventData;
        private readonly List<RaycastResult> raycastResults = new List<RaycastResult>(32);

        /// <summary>Creates a blocker for the event system explicitly supplied by the scene.</summary>
        /// <exception cref="ArgumentNullException">The event system is null or destroyed.</exception>
        public UguiPointerBlocker(EventSystem eventSystem)
        {
            if (eventSystem == null)
                throw new ArgumentNullException(nameof(eventSystem));

            this.eventSystem = eventSystem;
            pointerEventData = new PointerEventData(eventSystem);
        }

        /// <summary>
        /// Returns whether a UGUI graphic blocks this screen position now. GraphicRaycaster
        /// applies raycastTarget and CanvasGroup filters. A disabled or destroyed event system
        /// blocks input until the scene supplies an available UI event system.
        /// </summary>
        public bool IsBlocked(int pointerId, Vector2 screenPosition)
        {
            if (eventSystem == null || !eventSystem.isActiveAndEnabled)
                return true;

            pointerEventData.Reset();
            pointerEventData.pointerId = pointerId;
            pointerEventData.position = screenPosition;
            raycastResults.Clear();
            eventSystem.RaycastAll(pointerEventData, raycastResults);

            bool blocked = false;
            for (int i = 0; i < raycastResults.Count; i++)
            {
                if (raycastResults[i].module is GraphicRaycaster)
                {
                    blocked = true;
                    break;
                }
            }

            // Do not retain hit objects between input samples or across scene teardown.
            raycastResults.Clear();
            return blocked;
        }
    }
}
