using System;
using MiniGameKit.UI;
using Rotation.Levels;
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
        [SerializeField] private TMP_Text restartText;
        [SerializeField] private Image[] levelDigits;
        [SerializeField] private Image avatarImage;
        [SerializeField] private RectTransform avatarTarget;
        [SerializeField] private TMP_Text profileName;

        private RotationWechatProfilePresenter profile;
        private bool applicationPaused;
        private RotationAtlasSprites atlasSprites;
        private SpriteAtlas blockAtlasAsset;
        private RotationAtlasSprites blockSprites;
        private RotationLevelDocument levelDocument;
        private MainViewBeadStage stage;
        private RotationMainProgress currentProgress;
        private readonly Sprite[] digits = new Sprite[10];
        private Action continueGame, restartGame, openSettings;
        private bool busy, hasProgress, hasRenderedProgress;
        private bool usableDigits;
        private readonly RotationResourceDiagnostics resources = new RotationResourceDiagnostics("UIPrefab/MainView");

        public MainViewBeadStage BeadStage => stage;
        public int ViewedLevelIndex => stage != null ? stage.ViewedLevelIndex : currentProgress.CurrentLevelIndex;
        public int CurrentLevelIndex => currentProgress.CurrentLevelIndex;
        public bool IsViewingCurrentLevel => stage == null || stage.ActiveTargetLevelIndex == currentProgress.CurrentLevelIndex;

        public void ValidateBindings()
        {
            RequireBinding(avatarImage, nameof(avatarImage));
            RequireBinding(avatarTarget, nameof(avatarTarget));
            RequireBinding(profileName, nameof(profileName));
            RequireBinding(continueButton, nameof(continueButton));
            RequireBinding(restartButton, nameof(restartButton));
            RequireBinding(settingButton, nameof(settingButton));
            RequireBinding(restartText, nameof(restartText));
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

        public void SetBlockAtlas(SpriteAtlas atlas)
        {
            blockAtlasAsset = atlas;
            blockSprites?.Dispose();
            blockSprites = atlas != null ? new RotationAtlasSprites(atlas, "MainView/Block") : null;
            stage?.SetBlockSprites(blockSprites);
        }

        public void SetLevels(RotationLevelDocument document)
        {
            levelDocument = document;
            if (stage != null)
            {
                stage.SetLevels(document);
                if (hasRenderedProgress)
                    stage.SetProgress(currentProgress, resetViewToCurrent: false);
            }
        }

        public bool PlayReturnToCurrentLevel() => stage != null && stage.PlayReturnToCurrentLevel();

        public void SelectLevel(int levelIndex, bool instant = false) => stage?.SelectLevel(levelIndex, instant);

        private void EnsureStage()
        {
            if (stage != null) return;
            var mainRect = transform as RectTransform;
            var panel = transform.Find("Panel") as RectTransform
                ?? (continueButton != null ? continueButton.transform.parent as RectTransform : mainRect);
            if (mainRect == null || panel == null) return;

            stage = new MainViewBeadStage(
                mainRect,
                panel,
                continueButton,
                restartButton,
                settingButton,
                restartText,
                profileName);
            if (blockSprites == null && blockAtlasAsset != null)
                blockSprites = new RotationAtlasSprites(blockAtlasAsset, "MainView/Block");
            if (blockSprites != null)
                stage.SetBlockSprites(blockSprites);
            if (levelDocument != null)
                stage.SetLevels(levelDocument);
        }

        private void HideLegacyDigitVisuals()
        {
            if (levelDigits == null) return;
            for (int i = 0; i < levelDigits.Length; i++)
            {
                if (levelDigits[i] == null) continue;
                levelDigits[i].gameObject.SetActive(false);
                var parent = levelDigits[i].transform.parent;
                if (parent != null && parent.name == "Level")
                    parent.gameObject.SetActive(false);
            }
        }

        public void Bind(Action resume, Action restart, SpriteAtlas atlas, Action settings)
        {
            Unbind();
            RequireBinding(settingButton, nameof(settingButton));
            resources.Check(continueButton, nameof(continueButton));
            resources.Check(restartButton, nameof(restartButton));
            resources.Check(restartText, nameof(restartText));
            usableDigits = levelDigits != null && levelDigits.Length == 2 && levelDigits[0] != null
                && levelDigits[1] != null && levelDigits[0] != levelDigits[1];
            if (!usableDigits) resources.Error("levelDigits", "Expected two different Images; digit display is skipped.");
            resources.Check(atlas, "UI/Sprites/MainUI");
            atlasSprites = new RotationAtlasSprites(atlas, "MainUI");
            if (blockAtlasAsset != null)
                blockSprites = new RotationAtlasSprites(blockAtlasAsset, "MainView/Block");

            try
            {
                for (int i = 0; i < digits.Length; i++)
                {
                    if (atlas != null)
                        try { digits[i] = atlasSprites.Get("num_" + i); }
                        catch (Exception error) { resources.Error("num_" + i, error.Message); }
                    if (digits[i] == null) resources.Error("num_" + i, "MainUI sprite unavailable; its display is skipped.");
                }
                continueGame = resume;
                restartGame = restart;
                openSettings = settings;
                if (continueButton != null) continueButton.onClick.AddListener(Continue);
                if (restartButton != null) restartButton.onClick.AddListener(Restart);
                if (settingButton != null) settingButton.onClick.AddListener(Settings);
                busy = false;
                HideLegacyDigitVisuals();
                EnsureStage();
                stage?.SetBlockSprites(blockSprites);
                if (levelDocument != null) stage?.SetLevels(levelDocument);
            }
            catch
            {
                Unbind();
                throw;
            }
        }

        public void Render(RotationMainProgress progress)
        {
            currentProgress = progress;
            hasProgress = progress.HasProgress;
            hasRenderedProgress = true;
            if (restartText != null) restartText.text = "新游戏";

            HideLegacyDigitVisuals();
            EnsureStage();
            stage?.SetProgress(progress, resetViewToCurrent: true);
            UpdateButtons();
        }

        public void SetBusy(bool value)
        {
            busy = value;
            if (value && (stage == null || !stage.IsEnteringBattle))
                stage?.CancelBattleAnticipationVisuals();
            UpdateButtons();
        }

        public void BeginSeamlessBattleTransition()
        {
            busy = true;
            profile?.Hide();
            stage?.BeginEnterBattleScatter();
            UpdateButtons();
        }

        public void PlayReturnFromBattleEntrance()
        {
            stage?.PlayReturnFromBattleEntrance();
        }

        public void BindProfile(string account, Action<string> nameChanged)
        {
            profile?.Dispose();
            profile = null;
            RequireBinding(profileName, nameof(profileName));
            profileName.gameObject.SetActive(RotationPlatform.Current == RotationPlatformKind.Wechat);
            if (RotationPlatform.Current != RotationPlatformKind.Wechat) return;
            RequireBinding(avatarImage, nameof(avatarImage));
            RequireBinding(avatarTarget, nameof(avatarTarget));
            profile = new RotationWechatProfilePresenter(account, avatarImage, avatarTarget, profileName, nameChanged);
        }

        private void OnEnable()
        {
            stage?.CancelBattleAnticipationVisuals();
            UpdateButtons();
        }

        private void Update()
        {
            if (!applicationPaused)
                stage?.Tick(Time.unscaledDeltaTime);
        }

        private void LateUpdate() => profile?.Tick(!busy && !applicationPaused && (stage == null || !stage.IsEnteringBattle));

        private void OnDisable()
        {
            profile?.Hide();
            stage?.CancelBattleAnticipationVisuals();
            UpdateButtons();
        }

        private void OnApplicationPause(bool paused)
        {
            applicationPaused = paused;
            if (paused) profile?.Hide();
        }

        private void UpdateButtons()
        {
            if (busy) profile?.Hide();
            bool allow = !busy && (stage == null || !stage.IsEnteringBattle);
            if (continueButton != null) continueButton.interactable = allow;
            if (restartButton != null)
            {
                if (hasRenderedProgress)
                    restartButton.gameObject.SetActive(currentProgress.HasSavedRun || currentProgress.CurrentLevelIndex > 0);
                restartButton.interactable = allow;
            }
            if (settingButton != null) settingButton.interactable = allow;
            stage?.SetInteractable(!busy);
        }

        private void Continue()
        {
            if (busy || (stage != null && stage.IsEnteringBattle)) return;

            // Archive-safe browse rule: if viewing any Cleared or Locked level, briskly spin back to Current Level first!
            if (stage != null && stage.PlayReturnToCurrentLevel())
                return;

            Action targetAction = hasProgress
                ? continueGame
                : (currentProgress.AllCleared ? continueGame : (restartGame ?? continueGame));
            if (targetAction == null) return;

            targetAction();
        }

        private void Restart()
        {
            if (!busy && (stage == null || !stage.IsEnteringBattle))
                restartGame?.Invoke();
        }

        private void Settings()
        {
            if (!busy && (stage == null || !stage.IsEnteringBattle))
                openSettings?.Invoke();
        }

        public void Unbind()
        {
            profile?.Dispose();
            profile = null;
            stage?.CancelBattleAnticipationVisuals();
            continueButton?.onClick.RemoveListener(Continue);
            restartButton?.onClick.RemoveListener(Restart);
            settingButton?.onClick.RemoveListener(Settings);
            continueGame = restartGame = openSettings = null;
            if (levelDigits != null) foreach (var image in levelDigits) if (image != null) image.sprite = null;
            // Both built-atlas sprites and editor source sprites are owned clones.
            for (int i = 0; i < digits.Length; i++) digits[i] = null;
            atlasSprites?.Dispose();
            atlasSprites = null;
            blockSprites?.Dispose();
            blockSprites = null;
            stage?.SetBlockSprites(null);
        }

        private void OnDestroy()
        {
            Unbind();
            stage?.Dispose();
            stage = null;
            blockAtlasAsset = null;
            levelDocument = null;
        }
    }
}
