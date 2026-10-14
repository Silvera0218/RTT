using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace MiniGameKit.UI
{
    public sealed class TipsViewController : MonoBehaviour
    {
        private const float FinalVisibleSeconds = 3f;
        private const float QueuedVisibleSeconds = 0.3f;

        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_Text messageText;

        private readonly Queue<string> pendingMessages = new Queue<string>();
        private float remainingSeconds;
        private bool isShowing;

        public void Show(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            pendingMessages.Enqueue(message);
            if (!isShowing)
            {
                ShowNext();
                return;
            }

            if (pendingMessages.Count > 0 && remainingSeconds > QueuedVisibleSeconds)
            {
                remainingSeconds = QueuedVisibleSeconds;
            }
        }

        private void Awake()
        {
            ValidateBindings();
            HidePanel();
        }

        private void Update()
        {
            if (!isShowing)
            {
                return;
            }

            remainingSeconds -= Time.unscaledDeltaTime;
            if (remainingSeconds > 0f)
            {
                return;
            }

            if (pendingMessages.Count > 0)
            {
                ShowNext();
            }
            else
            {
                HidePanel();
            }
        }

        private void ShowNext()
        {
            ValidateBindings();
            string nextMessage = pendingMessages.Dequeue();
            panel.SetActive(true);
            transform.SetAsLastSibling();
            messageText.text = nextMessage;
            isShowing = true;
            remainingSeconds = pendingMessages.Count > 0 ? QueuedVisibleSeconds : FinalVisibleSeconds;
        }

        private void HidePanel()
        {
            isShowing = false;
            remainingSeconds = 0f;
            if (panel != null)
            {
                panel.SetActive(false);
            }
        }

        private void ValidateBindings()
        {
            if (panel == null)
            {
                throw new System.InvalidOperationException("TipsViewController panel is not assigned.");
            }

            if (messageText == null)
            {
                throw new System.InvalidOperationException("TipsViewController message text is not assigned.");
            }
        }
    }
}
