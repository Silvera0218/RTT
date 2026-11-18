using System;
using System.Globalization;
using MiniGameKit.UI;
using TMPro;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.UI;

namespace Rotation
{
    [DisallowMultipleComponent]
    public sealed class MainView : MonoBehaviour, IUIViewLifecycle
    {
        [SerializeField] private Button continueButton, restartButton, settingButton;
        [SerializeField] private TMP_Text restartText, bestScoreText, levelText, scoreText;
        [SerializeField] private Image[] levelDigits;
        [SerializeField] private Image avatarImage;
        [SerializeField] private RectTransform avatarTarget;
        [SerializeField] private TMP_Text profileName;
        private RotationWechatProfilePresenter profile;
        private bool applicationPaused;
        private RotationAtlasSprites atlasSprites;
        private readonly Sprite[] digits = new Sprite[10];
        private Action continueGame, restartGame, openSettings;
        private bool busy, hasProgress;
        private bool usableDigits;
        private readonly RotationResourceDiagnostics resources = new RotationResourceDiagnostics("UIPrefab/MainView");

        public void ValidateBindings()
        {
            RequireBinding(avatarImage, nameof(avatarImage));
            RequireBinding(avatarTarget, nameof(avatarTarget));
            RequireBinding(profileName, nameof(profileName));
            RequireBinding(continueButton, nameof(continueButton));
            RequireBinding(restartButton, nameof(restartButton));
            RequireBinding(settingButton, nameof(settingButton));
            RequireBinding(restartText, nameof(restartText));
            RequireBinding(bestScoreText, nameof(bestScoreText));
            RequireBinding(levelText, nameof(levelText));
            RequireBinding(scoreText, nameof(scoreText));
            if (levelDigits == null || levelDigits.Length != 2)
                throw new InvalidOperationException("MainView.levelDigits must contain Tens and Ones.");
            for (int i = 0; i < levelDigits.Length; i++) RequireBinding(levelDigits[i], "levelDigits[" + i + "]");
            if (levelDigits[0] == levelDigits[1])
                throw new InvalidOperationException("MainView.levelDigits must reference two different Images.");
        }

        private static void RequireBinding(UnityEngine.Object value, string field)
        {
            if (value == null) throw new InvalidOperationException("MainView." + field + " serialized binding is missing.");
        }

        public void Bind(Action resume, Action restart, SpriteAtlas atlas, Action settings)
        {
            Unbind();
            RequireBinding(settingButton, nameof(settingButton));
            resources.Check(continueButton, nameof(continueButton)); resources.Check(restartButton, nameof(restartButton));
            resources.Check(restartText, nameof(restartText)); resources.Check(bestScoreText, nameof(bestScoreText));
            resources.Check(levelText, nameof(levelText)); resources.Check(scoreText, nameof(scoreText));
            usableDigits = levelDigits != null && levelDigits.Length == 2 && levelDigits[0] != null
                && levelDigits[1] != null && levelDigits[0] != levelDigits[1];
            if (!usableDigits) resources.Error("levelDigits", "Expected two different Images; digit display is skipped.");
            resources.Check(atlas, "UI/Sprites/MainUI");
            atlasSprites = new RotationAtlasSprites(atlas, "MainUI");
            try
            {
                for (int i = 0; i < digits.Length; i++)
                {
                    if (atlas != null)
                        try { digits[i] = atlasSprites.Get("num_" + i); }
                        catch (Exception error) { resources.Error("num_" + i, error.Message); }
                    if (digits[i] == null) resources.Error("num_" + i, "MainUI sprite unavailable; its display is skipped.");
                }
                continueGame = resume; restartGame = restart; openSettings = settings;
                if (bestScoreText != null) bestScoreText.enabled = true;
                if (continueButton != null) continueButton.onClick.AddListener(Continue);
                if (restartButton != null) restartButton.onClick.AddListener(Restart);
                if (settingButton != null) settingButton.onClick.AddListener(Settings);
                busy = false;
            }
            catch { Unbind(); throw; }
        }

        public void Render(RotationMainProgress progress)
        {
            hasProgress = progress.HasProgress;
            if (restartText != null) restartText.text = hasProgress ? "重新开始" : "开始游戏";
            if (bestScoreText != null) bestScoreText.text = progress.BestScore.ToString(CultureInfo.InvariantCulture);
            if (levelText != null) { levelText.text = hasProgress ? progress.LevelNumber == 0 ? "第0关 · 新手引导" : "第" + progress.LevelNumber.ToString(CultureInfo.InvariantCulture) + "关" : string.Empty; levelText.gameObject.SetActive(hasProgress); }
            if (scoreText != null) { scoreText.text = hasProgress ? progress.TotalScore.ToString(CultureInfo.InvariantCulture) + "分" : string.Empty; scoreText.gameObject.SetActive(hasProgress); }
            int number = progress.DisplayLevelNumber;
            UpdateButtons();
            if (!usableDigits) return;
            // The prefab has two decorative digit slots; levelText displays the full number.
            // Do not show a false "99" or index past the digit atlas for larger level numbers.
            if (number > 99)
            {
                foreach (var image in levelDigits) image.gameObject.SetActive(false);
                return;
            }
            levelDigits[0].gameObject.SetActive(number >= 10);
            levelDigits[0].sprite = digits[number / 10];
            levelDigits[0].enabled = levelDigits[0].sprite != null;
            levelDigits[1].gameObject.SetActive(true);
            levelDigits[1].sprite = digits[number % 10];
            levelDigits[1].enabled = levelDigits[1].sprite != null;
        }

        public void SetBusy(bool value) { busy = value; UpdateButtons(); }
        public void BindProfile(string account, Action<string> nameChanged)
        {
            profile?.Dispose(); profile = null;
            RequireBinding(profileName, nameof(profileName));
            profileName.gameObject.SetActive(RotationPlatform.Current == RotationPlatformKind.Wechat);
            if (RotationPlatform.Current != RotationPlatformKind.Wechat) return;
            RequireBinding(avatarImage, nameof(avatarImage));
            RequireBinding(avatarTarget, nameof(avatarTarget));
            profile = new RotationWechatProfilePresenter(account, avatarImage, avatarTarget, profileName, nameChanged);
        }
        private void LateUpdate() => profile?.Tick(!busy && !applicationPaused);
        private void OnDisable() => profile?.Hide();
        private void OnApplicationPause(bool paused) { applicationPaused = paused; if (paused) profile?.Hide(); }
        private void UpdateButtons()
        {
            if (busy) profile?.Hide();
            if (continueButton != null) continueButton.interactable = !busy && hasProgress;
            if (restartButton != null) restartButton.interactable = !busy;
            if (settingButton != null) settingButton.interactable = !busy;
        }
        private void Continue() { if (!busy && hasProgress) continueGame?.Invoke(); }
        private void Restart() { if (!busy) restartGame?.Invoke(); }
        private void Settings() { if (!busy) openSettings?.Invoke(); }
        public void Unbind()
        {
            profile?.Dispose(); profile = null;
            continueButton?.onClick.RemoveListener(Continue);
            restartButton?.onClick.RemoveListener(Restart);
            settingButton?.onClick.RemoveListener(Settings);
            continueGame = restartGame = openSettings = null;
            if (levelDigits != null) foreach (var image in levelDigits) if (image != null) image.sprite = null;
            // Both built-atlas sprites and editor source sprites are owned clones.
            for (int i = 0; i < digits.Length; i++) digits[i] = null;
            atlasSprites?.Dispose(); atlasSprites = null;
        }
        private void OnDestroy() => Unbind();
    }
}
