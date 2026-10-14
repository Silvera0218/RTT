using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

#if UNITY_WEBGL && !UNITY_EDITOR
using System;
using WeChatWASM;
#endif

namespace MiniGameKit.Wechat
{
    [RequireComponent(typeof(InputField))]
    public sealed class WechatInputFieldKeyboardAdapter : MonoBehaviour, ISelectHandler, IDeselectHandler
    {
        private InputField inputField;

#if UNITY_WEBGL && !UNITY_EDITOR
        private Action<OnKeyboardInputListenerResult> keyboardInputHandler;
        private Action<OnKeyboardInputListenerResult> keyboardConfirmHandler;
        private Action<OnKeyboardInputListenerResult> keyboardCompleteHandler;
        private bool handlersRegistered;
#endif

        private void Awake()
        {
            inputField = GetComponent<InputField>();
            inputField.onEndEdit.AddListener(HandleEndEdit);
        }

        private void OnDestroy()
        {
            if (inputField != null)
            {
                inputField.onEndEdit.RemoveListener(HandleEndEdit);
            }

            UnregisterKeyboardHandlers();
        }

        public void OnSelect(BaseEventData eventData)
        {
            ShowWechatKeyboard();
        }

        public void OnDeselect(BaseEventData eventData)
        {
            HideWechatKeyboard();
        }

        private void HandleEndEdit(string _)
        {
            HideWechatKeyboard();
        }

        private void ShowWechatKeyboard()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            RegisterKeyboardHandlers();
            WX.ShowKeyboard(new ShowKeyboardOption
            {
                defaultValue = inputField.text ?? string.Empty,
                maxLength = inputField.characterLimit > 0 ? inputField.characterLimit : 140,
                multiple = false,
                confirmHold = false,
                confirmType = "done",
                keyboardType = "text",
            });
#endif
        }

        private void HideWechatKeyboard()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            WX.HideKeyboard(new HideKeyboardOption());
#endif
        }

        private void RegisterKeyboardHandlers()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (handlersRegistered)
            {
                return;
            }

            keyboardInputHandler = SyncKeyboardValue;
            keyboardConfirmHandler = result =>
            {
                SyncKeyboardValue(result);
                inputField.DeactivateInputField();
                HideWechatKeyboard();
            };
            keyboardCompleteHandler = result =>
            {
                SyncKeyboardValue(result);
                UnregisterKeyboardHandlers();
            };

            WX.OnKeyboardInput(keyboardInputHandler);
            WX.OnKeyboardConfirm(keyboardConfirmHandler);
            WX.OnKeyboardComplete(keyboardCompleteHandler);
            handlersRegistered = true;
#endif
        }

        private void UnregisterKeyboardHandlers()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!handlersRegistered)
            {
                return;
            }

            WX.OffKeyboardInput(keyboardInputHandler);
            WX.OffKeyboardConfirm(keyboardConfirmHandler);
            WX.OffKeyboardComplete(keyboardCompleteHandler);
            handlersRegistered = false;
            keyboardInputHandler = null;
            keyboardConfirmHandler = null;
            keyboardCompleteHandler = null;
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private void SyncKeyboardValue(OnKeyboardInputListenerResult result)
        {
            if (inputField == null || result == null)
            {
                return;
            }

            string value = result.value ?? string.Empty;
            if (inputField.characterLimit > 0 && value.Length > inputField.characterLimit)
            {
                value = value.Substring(0, inputField.characterLimit);
            }

            inputField.text = value;
            inputField.caretPosition = value.Length;
        }
#endif
    }
}
