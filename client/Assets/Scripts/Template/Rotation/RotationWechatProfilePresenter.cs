using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace Rotation
{
    /// <summary>Owns the native consent button and avatar resources for one main-view binding.</summary>
    internal sealed class RotationWechatProfilePresenter : IDisposable
    {
        private static int sequence;
        private readonly int id = ++sequence;
        private readonly string account;
        private readonly Image avatar;
        private readonly RectTransform target;
        private readonly TMP_Text label;
        private readonly Action<string> nameChanged;
        private readonly Sprite placeholder;
        private readonly Color placeholderColor;
        private readonly Vector3[] corners = new Vector3[4];
        private readonly Canvas canvas;
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
        private double nextGeometryUpdate;
        private double nextNativeRetry;
#endif
        private Result pendingProfile;
        private double nextProfileSaveAttempt;
        private RotationPlayerProfile profile;
        private UnityWebRequest download;
        private Sprite ownedSprite;
        private Texture2D ownedTexture;
        private int revision;
        private bool disposed, unavailable;

        public RotationWechatProfilePresenter(string account, Image avatar, RectTransform target, TMP_Text label, Action<string> nameChanged)
        {
            this.account = account; this.avatar = avatar; this.target = target; this.label = label; this.nameChanged = nameChanged;
            placeholder = avatar.sprite; placeholderColor = avatar.color;
            canvas = target.GetComponentInParent<Canvas>();
            profile = RotationPlayerProfile.Load(account);
            label.richText = false;
            label.parseCtrlCharacters = false;
            RefreshName();
            _ = LoadAvatarAsync(profile.avatarUrl);
        }

        public void Tick(bool interactive)
        {
            if (disposed) return;
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
            if (!interactive) { Hide(); return; }
            try
            {
                // Poll before updating geometry; the platform callback never manipulates Unity UI directly.
                string json = RotationProfilePoll(id);
                if (!string.IsNullOrEmpty(json))
                { pendingProfile = JsonUtility.FromJson<Result>(json); nextProfileSaveAttempt = 0; }
                TryApplyPendingProfile();
                if (unavailable && Time.realtimeSinceStartupAsDouble < nextNativeRetry) return;
                if (Time.realtimeSinceStartupAsDouble < nextGeometryUpdate) return;
                nextGeometryUpdate = Time.realtimeSinceStartupAsDouble + .25;
                target.GetWorldCorners(corners);
                Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                Vector2 bottom = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
                Vector2 top = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
                if (Screen.width <= 0 || Screen.height <= 0) { Hide(); return; }
                float left = Mathf.Clamp01(bottom.x / Screen.width), right = Mathf.Clamp01(top.x / Screen.width);
                float upper = Mathf.Clamp01(1 - top.y / Screen.height), lower = Mathf.Clamp01(1 - bottom.y / Screen.height);
                if (right <= left || lower <= upper) { Hide(); return; }
                if (RotationProfileShow(id, left, upper, right - left, lower - upper) == 0)
                {
                    unavailable = true;
                    nextNativeRetry = Time.realtimeSinceStartupAsDouble + 5;
                    if (string.IsNullOrWhiteSpace(profile.nickName)) label.text = "微信资料暂不可用";
                    Debug.LogWarning("[Rotation.Profile] Native profile button unavailable.");
                }
                else if (unavailable)
                {
                    unavailable = false;
                    if (pendingProfile == null) RefreshName();
                }
            }
            catch (Exception e)
            {
                Hide(); unavailable = true; nextNativeRetry = Time.realtimeSinceStartupAsDouble + 5;
                Debug.LogWarning("[Rotation.Profile] " + e.GetType().Name);
            }
#endif
        }

        private void TryApplyPendingProfile()
        {
            if (pendingProfile == null || disposed || Time.realtimeSinceStartupAsDouble < nextProfileSaveAttempt) return;
            try { Apply(pendingProfile); pendingProfile = null; }
            catch (System.IO.IOException)
            {
                // The consent callback was already consumed. Retain its result until a
                // confirmed write succeeds, without requiring another authorization tap.
                nextProfileSaveAttempt = Time.realtimeSinceStartupAsDouble + 2;
                label.text = "微信资料保存失败，稍后重试";
                Debug.LogWarning("[Rotation.Profile] stage=profile_save_pending");
            }
        }

        private void Apply(Result result)
        {
            if (result == null || result.id != id || disposed) return;
            if (result.ok != 1 || string.IsNullOrWhiteSpace(result.nickName))
            {
                if (string.IsNullOrWhiteSpace(profile.nickName)) label.text = result.denied == 1
                    ? "未授权，点击头像重试" : "未取得微信资料，点击重试";
                Debug.LogWarning("[Rotation.Profile] stage=profile_rejected denied=" + (result.denied == 1));
                return;
            }
            var next = new RotationPlayerProfile { nickName = result.nickName.Trim(), avatarUrl = result.avatarUrl ?? "" };
            next.Save(account);
            profile = next;
            RefreshName();
            try { nameChanged?.Invoke(profile.DisplayName); }
            catch (Exception error) { Debug.LogWarning("[Rotation.Profile] stage=name_sync_failed error=" + error.GetType().Name); }
            Debug.Log("[Rotation.Profile] stage=profile_applied hasAvatar=" + !string.IsNullOrWhiteSpace(profile.avatarUrl));
            _ = LoadAvatarAsync(profile.avatarUrl);
        }

        private void RefreshName()
        {
            label.text = string.IsNullOrWhiteSpace(profile.nickName) ? "点击头像授权"
                : RotationPlayerNameTextUtility.FormatForDisplay(profile.DisplayName, SupportsCodePoint);
        }

        private bool SupportsCodePoint(int codePoint)
        {
            // Same as beetle's profile/rank UI: check fallback fonts and add available dynamic glyphs.
            // Supplementary characters (including most emoji) use the display replacement.
            return label.font != null && codePoint >= char.MinValue && codePoint <= char.MaxValue
                && !char.IsSurrogate((char)codePoint) && label.font.HasCharacter((char)codePoint, true, true);
        }

        private async Task LoadAvatarAsync(string url)
        {
            int current = ++revision;
            download?.Abort();
            if (string.IsNullOrWhiteSpace(url)) return;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            { Debug.LogWarning("[Rotation.Profile] stage=avatar_url_rejected requires_https=True"); return; }
            UnityWebRequest request = null;
            try
            {
                request = UnityWebRequestTexture.GetTexture(url, true); request.timeout = 15; download = request;
                var operation = request.SendWebRequest();
                while (!operation.isDone && !disposed && current == revision) await Task.Yield();
                if (disposed || current != revision) return;
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning("[Rotation.Profile] stage=avatar_download_failed result=" + request.result
                        + " http=" + request.responseCode);
                    return;
                }
                Texture2D texture = DownloadHandlerTexture.GetContent(request);
                Sprite sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f));
                ReleaseAvatar(); ownedTexture = texture; ownedSprite = sprite;
                avatar.sprite = sprite; avatar.color = Color.white; avatar.preserveAspect = true;
                Debug.Log("[Rotation.Profile] stage=avatar_applied");
            }
            catch (Exception e) { if (!disposed && current == revision) Debug.LogWarning("[Rotation.Profile] Avatar load: " + e.GetType().Name); }
            finally { if (download == request) download = null; request?.Dispose(); }
        }

        public void Hide()
        {
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
            nextGeometryUpdate = 0;
            RotationProfileHide(id);
#endif
        }
        private void ReleaseAvatar()
        {
            if (ownedSprite != null) UnityEngine.Object.Destroy(ownedSprite);
            if (ownedTexture != null) UnityEngine.Object.Destroy(ownedTexture);
            ownedSprite = null; ownedTexture = null;
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; revision++; Hide(); download?.Abort();
            pendingProfile = null;
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
            RotationProfileClose(id);
#endif
            if (avatar != null) { avatar.sprite = placeholder; avatar.color = placeholderColor; }
            ReleaseAvatar();
        }
        [Serializable] private sealed class Result { public int id, ok, denied; public string nickName, avatarUrl; }
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int RotationProfileShow(int id, float x, float y, float width, float height);
        [DllImport("__Internal")] private static extern string RotationProfilePoll(int id);
        [DllImport("__Internal")] private static extern void RotationProfileHide(int id);
        [DllImport("__Internal")] private static extern void RotationProfileClose(int id);
#endif
    }
}
