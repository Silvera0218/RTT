using System;
using MiniGameKit.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    [DisallowMultipleComponent]
    public sealed class BattleView : MonoBehaviour, IUIViewLifecycle
    {
        [SerializeField] private RotationBattlePresentation presentation;
        [SerializeField] private RotationBattleEffects effects;
        [SerializeField] private RotationScoreFeedback scoreFeedback;
        [SerializeField] private RotationItemRewardFeedback itemReward;
        [SerializeField] private RotationTutorialView tutorial;
        public RotationScoreFeedback ScoreFeedback => scoreFeedback;
        public RotationItemRewardFeedback ItemReward => itemReward;
        public RotationBattleEffects Effects => effects;
        private readonly Action<string>[] useItems = new Action<string>[3];
        [SerializeField] private RectTransform boardRoot;
        [SerializeField] private Image cellTemplate;
        [SerializeField] private RectTransform currentPreview;
        [SerializeField] private RectTransform nextPreview;
        [SerializeField] private TMP_Text levelScore, goalScore, dropCount;
        [SerializeField] private Slider progress;
        [SerializeField] private Button pauseButton;
        [SerializeField] private RotationBattleCommandButton[] sharedCommands;
        [SerializeField] private RotationBattleCommandButton fastDropA, fastDropB;
        [SerializeField] private GameObject itemGroup;
        [SerializeField] private RotationItemSlot[] itemSlots;
        private readonly RotationBattleCommandButton[] commandButtons = new RotationBattleCommandButton[4];
        private BattleLayout activeLayout;
        public RotationAtlasSprites ItemSprites { get; set; }
        private RotationBattleController controller;
        private RotationCellPool sharedCellPool;
        private BoardPresenter board;
        private BlockPreviewPresenter current, next;
        private bool hudReady;
        private const float DropCountShakeSeconds = .28f;
        private Color dropNormalColor;
        private Vector3 dropCountBasePosition;
        private float dropCountShakeLeft;
        private int rewardSlot = -1;
        private int renderedLevel, renderedGoal, renderedDrops;
        private readonly char[] numberBuffer = new char[11];
        private readonly RotationResourceDiagnostics resources = new RotationResourceDiagnostics("UIPrefab/BattleView");
        private TMP_Text stageBadge, cachedSlashText;
        private RotationScoreTrackGraphic trackGraphic;
        private Material hudTextMaterial;
        private int renderedStage = -1, renderedPhase = -1, renderedPhaseCount = -1;
        private int renderedAimValue = -1, renderedCurState = -1;
        private RotationSoundReactiveGraphic skyGraphic;
        private int renderedSkyTheme = -1;
        private string renderedSkyTopColor, renderedSkyBottomColor;
        private float barRightEdgeX = 354f;

        private struct RectState
        {
            public Vector2 AnchorMin, AnchorMax, Pivot, AnchoredPos, SizeDelta;
            public static RectState Capture(RectTransform r) => new RectState
            {
                AnchorMin = r.anchorMin, AnchorMax = r.anchorMax, Pivot = r.pivot,
                AnchoredPos = r.anchoredPosition, SizeDelta = r.sizeDelta
            };
            public void Apply(RectTransform r)
            {
                r.anchorMin = AnchorMin; r.anchorMax = AnchorMax; r.pivot = Pivot;
                r.anchoredPosition = AnchoredPos; r.sizeDelta = SizeDelta;
            }
        }
        private struct TextState
        {
            public RectState Rect;
            public float FontSize;
            public FontStyles FontStyle;
            public TextAlignmentOptions Alignment;
            public Color Color;
            public Material SharedMaterial;
            public static TextState Capture(TMP_Text t) => new TextState
            {
                Rect = RectState.Capture(t.rectTransform),
                FontSize = t.fontSize, FontStyle = t.fontStyle, Alignment = t.alignment,
                Color = t.color, SharedMaterial = t.fontSharedMaterial
            };
            public void Apply(TMP_Text t)
            {
                Rect.Apply(t.rectTransform);
                t.fontSize = FontSize; t.fontStyle = FontStyle; t.alignment = Alignment;
                t.color = Color; t.fontSharedMaterial = SharedMaterial;
                t.UpdateMeshPadding();
            }
        }
        private struct HudEntranceSlot
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public Vector2 BasePos;
            public Vector2 Offset;
            public float Delay;
            public bool Done;
        }
        private CanvasGroup rootCanvasGroup;
        private bool pendingSkipOutlineReveal;
        private readonly HudEntranceSlot[] hudEntranceSlots = new HudEntranceSlot[4];
        private int hudEntranceCount;
        private bool hudEntranceSlotsCached;
        private bool hudEntranceActive;
        private float hudEntranceElapsed;
        private const float HudEntranceSpatialSeconds = 0.240f;
        private const float HudEntranceOpacitySeconds = 0.160f;
        private bool capturedHudDefaults;
        private int defaultScoreSiblingIndex;
        private RectState defaultPauseRect, defaultSliderRect, defaultSliderBgRect, defaultFillAreaRect, defaultScoreGroupRect;
        private Color defaultPauseColor, defaultSliderBgColor;
        private TextState defaultCurState, defaultSlashState, defaultAimState;

        public RotationBattlePresentation Presentation => presentation;
        public RectTransform BoardArea => boardRoot;
        public TMP_FontAsset UIFont => tutorial != null ? tutorial.UIFont : null;
        public void ValidateBindings()
        {
            if (tutorial == null) throw new InvalidOperationException("Battle tutorial overlay is missing.");
            tutorial.ValidateBindings();
            if (effects == null) throw new InvalidOperationException("Battle effect presenter is missing.");
            effects.ValidateBindings();
            if (scoreFeedback == null) throw new InvalidOperationException("Battle score feedback is missing.");
            scoreFeedback.ValidateBindings();
            if (itemReward == null) throw new InvalidOperationException("Battle item reward feedback is missing.");
            itemReward.ValidateBindings();
            if (presentation == null || boardRoot == null || cellTemplate == null || currentPreview == null || nextPreview == null
                || levelScore == null || goalScore == null || dropCount == null || progress == null
                || pauseButton == null
                || itemGroup == null)
                throw new InvalidOperationException("BattleView serialized bindings are missing.");
            ValidateLayouts();
            presentation.Validate();
            if (!(cellTemplate is RotationCellImage)) throw new InvalidOperationException("Battle cellTemplate requires RotationCellImage for tiled outline joins.");
        }
        private void ValidateLayouts()
        {
            if (sharedCommands == null || sharedCommands.Length != 3 || fastDropA == null || fastDropB == null
                || fastDropA == fastDropB || fastDropA.Command != RotationBattleCommand.HardDrop || fastDropB.Command != RotationBattleCommand.HardDrop
                || itemGroup == null || itemSlots == null || itemSlots.Length != 3)
                throw new InvalidOperationException("BattleView requires left, right and rotate commands, two fast drops and one inventory.");
            var seen = new System.Collections.Generic.HashSet<RotationBattleCommand>();
            foreach (var button in sharedCommands)
                if (button == null || !button.transform.IsChildOf(transform)
                    || (button.Command != RotationBattleCommand.Left && button.Command != RotationBattleCommand.Right && button.Command != RotationBattleCommand.Rotate)
                    || !Enum.IsDefined(typeof(RotationBattleCommand), button.Command) || !seen.Add(button.Command))
                    throw new InvalidOperationException("BattleView shared command bindings are invalid.");
            if (!fastDropA.transform.IsChildOf(transform) || !fastDropB.transform.IsChildOf(transform))
                throw new InvalidOperationException("BattleView fast drop buttons must belong to the view.");
            var slots = new System.Collections.Generic.HashSet<RotationItemSlot>();
            foreach (var slot in itemSlots)
            {
                if (slot == null || !slots.Add(slot) || !slot.transform.IsChildOf(itemGroup.transform))
                    throw new InvalidOperationException("BattleView item slot bindings are invalid.");
                slot.ValidateBindings(true, requireUsage: true);
            }
        }
        public void Bind(RotationBattleController owner, BattleLayout layout = BattleLayout.A)
        {
            ValidateRuntimeBindings(); Unbind();
            if (layout != BattleLayout.A && layout != BattleLayout.B) throw new ArgumentOutOfRangeException(nameof(layout));
            activeLayout = layout;
            Array.Copy(sharedCommands, commandButtons, sharedCommands.Length);
            commandButtons[3] = layout == BattleLayout.A ? fastDropA : fastDropB;
            fastDropA.gameObject.SetActive(layout == BattleLayout.A); fastDropB.gameObject.SetActive(layout == BattleLayout.B);
            controller = owner;
            if (pauseButton != null) pauseButton.gameObject.SetActive(!owner.IsTutorial);
            effects.Bind(!owner.IsTutorial);
            tutorial.Bind(owner, boardRoot.GetComponentInParent<Canvas>());
            for (int i = 0; i < itemSlots.Length; i++)
            {
                int index = i;
                useItems[i] = _ => controller?.UseItem(index);
            }
            if (itemGroup != null) itemGroup.SetActive(false);
            cellTemplate.gameObject.SetActive(false);
            hudReady = false;
            renderedStage = renderedPhase = renderedPhaseCount = -1;
            renderedAimValue = renderedCurState = -1;
            ApplyBattleHudUxLayout(owner.IsTutorial);
            board = new BoardPresenter(boardRoot, cellTemplate, presentation, owner.Items, ItemSprites, verticalOffsetCells: 5, sharedPool: EnsureSharedCellPool());
            if (pendingSkipOutlineReveal)
            {
                pendingSkipOutlineReveal = false;
                board.SkipNextOutlineReveal();
            }
            CacheHudEntranceSlotsOnce();
            if (currentPreview != null) current = new BlockPreviewPresenter(currentPreview, cellTemplate, presentation, owner.Items, ItemSprites);
            if (nextPreview != null) next = new BlockPreviewPresenter(nextPreview, cellTemplate, presentation, owner.Items, ItemSprites);
            if (skyGraphic == null) skyGraphic = GetComponentInChildren<RotationSoundReactiveGraphic>(true);
            renderedSkyTheme = -1;
            if (pauseButton != null) pauseButton.onClick.AddListener(Pause);
            if (commandButtons != null) foreach (var button in commandButtons) if (button != null)
            {
                button.gameObject.SetActive(!owner.IsTutorial || button.Command != RotationBattleCommand.Rotate);
                button.Pressed += Press; button.Released += Release;
            }
        }
        private void CaptureHudDefaultsIfNeeded()
        {
            if (capturedHudDefaults) return;
            if (pauseButton != null && pauseButton.transform is RectTransform pr)
            {
                defaultPauseRect = RectState.Capture(pr);
                defaultPauseColor = pauseButton.targetGraphic != null ? pauseButton.targetGraphic.color : Color.white;
            }
            if (progress != null && progress.transform is RectTransform sr)
            {
                defaultSliderRect = RectState.Capture(sr);
                if (sr.Find("Background") is RectTransform bg)
                {
                    defaultSliderBgRect = RectState.Capture(bg);
                    var bgImg = bg.GetComponent<Image>();
                    defaultSliderBgColor = bgImg != null ? bgImg.color : Color.white;
                }
                if (sr.Find("Fill Area") is RectTransform fa) defaultFillAreaRect = RectState.Capture(fa);
            }
            if (levelScore != null && goalScore != null && levelScore.transform.parent is RectTransform sg)
            {
                defaultScoreSiblingIndex = sg.GetSiblingIndex();
                defaultScoreGroupRect = RectState.Capture(sg);
                defaultCurState = TextState.Capture(levelScore);
                defaultAimState = TextState.Capture(goalScore);
                var tagNode = sg.Find("Tag");
                cachedSlashText = tagNode != null ? tagNode.GetComponent<TMP_Text>() : null;
                if (cachedSlashText != null) defaultSlashState = TextState.Capture(cachedSlashText);
            }
            capturedHudDefaults = true;
        }
        private void RestoreTutorialHudDefaults()
        {
            if (!capturedHudDefaults) return;
            if (pauseButton != null && pauseButton.transform is RectTransform pr)
            {
                defaultPauseRect.Apply(pr);
                if (pauseButton.targetGraphic != null) pauseButton.targetGraphic.color = defaultPauseColor;
            }
            if (progress != null && progress.transform is RectTransform sr)
            {
                defaultSliderRect.Apply(sr);
                if (sr.Find("Background") is RectTransform bg)
                {
                    defaultSliderBgRect.Apply(bg);
                    var bgImg = bg.GetComponent<Image>();
                    if (bgImg != null) bgImg.color = defaultSliderBgColor;
                }
                if (sr.Find("Fill Area") is RectTransform fa) defaultFillAreaRect.Apply(fa);
            }
            if (trackGraphic != null) trackGraphic.gameObject.SetActive(false);
            if (stageBadge != null) stageBadge.gameObject.SetActive(false);
            if (levelScore != null && goalScore != null && levelScore.transform.parent is RectTransform sg)
            {
                sg.SetSiblingIndex(defaultScoreSiblingIndex);
                defaultScoreGroupRect.Apply(sg);
                defaultCurState.Apply(levelScore);
                defaultAimState.Apply(goalScore);
                if (cachedSlashText != null) defaultSlashState.Apply(cachedSlashText);
            }
        }
        private Material EnsureHudIosTextMaterial()
        {
            if (hudTextMaterial != null) return hudTextMaterial;
            Material sourceMat = cachedSlashText != null && cachedSlashText.fontSharedMaterial != null
                ? cachedSlashText.fontSharedMaterial
                : levelScore != null ? levelScore.fontSharedMaterial : null;
            if (sourceMat == null) return null;
            hudTextMaterial = new Material(sourceMat)
            {
                name = "RotationHudIosSdf",
                hideFlags = HideFlags.DontSave
            };
            hudTextMaterial.SetFloat(ShaderUtilities.ID_OutlineWidth, 0f);
            hudTextMaterial.SetFloat(ShaderUtilities.ID_OutlineSoftness, 0f);
            hudTextMaterial.EnableKeyword(ShaderUtilities.Keyword_Underlay);
            hudTextMaterial.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(.02f, .18f, .40f, .36f));
            hudTextMaterial.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
            hudTextMaterial.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -.28f);
            hudTextMaterial.SetFloat(ShaderUtilities.ID_UnderlayDilate, .05f);
            hudTextMaterial.SetFloat(ShaderUtilities.ID_UnderlaySoftness, .28f);
            return hudTextMaterial;
        }
        private void UpdatePauseRightRailPosition()
        {
            if (controller == null || controller.IsTutorial) return;
            if (pauseButton == null || !(pauseButton.transform is RectTransform pauseRect)) return;
            float panelWidth = pauseRect.parent != null && pauseRect.parent.parent is RectTransform panelRect && panelRect.rect.width > 100f
                ? panelRect.rect.width
                : 1080f;

            // Keep PauseBtn cleanly on the right rail next to the bar row (or upper-right rail with clear separation)
            float pauseX = Mathf.Max(442f, panelWidth * .5f - 82f);
            pauseRect.anchoredPosition = new Vector2(pauseX, 972f);

            // Centered enlarged progress bar (e.g. 720x68 inner / 740x86 outer on 9:16), leaving a clean gap before PauseBtn on the right
            // while keeping the bar itself dead-center on x = 0!
            float maxOuterHalfW = Mathf.Clamp(pauseX - 62f - 24f, 300f, 366f);
            float outerW = Mathf.Round(maxOuterHalfW * 2f);
            float innerW = outerW - 20f;
            if (progress != null && progress.transform is RectTransform sliderRect)
            {
                sliderRect.anchoredPosition = new Vector2(0f, 972f);
                sliderRect.sizeDelta = new Vector2(innerW, 68f);
                if (sliderRect.Find("Background") is RectTransform bg)
                    bg.sizeDelta = new Vector2(outerW, 86f);
            }
            if (stageBadge != null)
                stageBadge.rectTransform.anchoredPosition = new Vector2(0f, 1046f);
            if (levelScore != null && levelScore.transform.parent is RectTransform scoreGroup)
                scoreGroup.anchoredPosition = new Vector2(0f, 1046f);

            float newRightEdge = innerW * .5f - 6f;
            if (!Mathf.Approximately(newRightEdge, barRightEdgeX))
            {
                barRightEdgeX = newRightEdge;
                renderedAimValue = -1;
                if (renderedGoal > 0) UpdateScoreTopRightAlignment(renderedGoal);
            }
        }
        private void ApplyBattleHudUxLayout(bool isTutorial)
        {
            CaptureHudDefaultsIfNeeded();
            if (isTutorial)
            {
                RestoreTutorialHudDefaults();
                return;
            }

            // Clean Visual-Center Top HUD:
            //   - Header Row (y = 1046): "第 X 关" centered dead-on x = 0; "Cur / Aim" right-aligned above the bar's right end
            //   - Bar Row    (y =  972): Pure, clean, undivided capsule centered on x = 0; compact PauseBtn on right rail
            var headerMat = EnsureHudIosTextMaterial();

            if (pauseButton != null && pauseButton.transform is RectTransform pauseRect)
            {
                pauseRect.anchorMin = pauseRect.anchorMax = pauseRect.pivot = new Vector2(.5f, .5f);
                pauseRect.sizeDelta = new Vector2(124f, 124f);
                if (pauseButton.targetGraphic != null)
                    pauseButton.targetGraphic.color = Color.white;
                UpdatePauseRightRailPosition();
            }
            if (progress != null && progress.transform is RectTransform sliderRect)
            {
                sliderRect.anchorMin = sliderRect.anchorMax = sliderRect.pivot = new Vector2(.5f, .5f);
                sliderRect.anchoredPosition = new Vector2(0f, 972f);
                sliderRect.sizeDelta = new Vector2(712f, 68f);

                if (sliderRect.Find("Fill Area") is RectTransform fillArea)
                {
                    fillArea.anchorMin = Vector2.zero;
                    fillArea.anchorMax = Vector2.one;
                    fillArea.pivot = new Vector2(.5f, .5f);
                    fillArea.anchoredPosition = Vector2.zero;
                    fillArea.sizeDelta = Vector2.zero;
                }
                if (sliderRect.Find("Background") is RectTransform bg)
                {
                    bg.anchorMin = bg.anchorMax = bg.pivot = new Vector2(.5f, .5f);
                    bg.anchoredPosition = Vector2.zero;
                    bg.sizeDelta = new Vector2(732f, 86f);
                    var bgImg = bg.GetComponent<Image>();
                    if (bgImg != null)
                    {
                        var hidden = bgImg.color; hidden.a = 0f; bgImg.color = hidden;
                        bgImg.raycastTarget = false;
                    }
                    if (trackGraphic == null)
                    {
                        trackGraphic = bg.GetComponentInChildren<RotationScoreTrackGraphic>(true);
                        if (trackGraphic == null)
                        {
                            var trackNode = new GameObject("FrostedIceTrack", typeof(RectTransform), typeof(CanvasRenderer));
                            trackNode.layer = bg.gameObject.layer;
                            var tr = (RectTransform)trackNode.transform;
                            tr.SetParent(bg, false);
                            tr.anchorMin = Vector2.zero;
                            tr.anchorMax = Vector2.one;
                            tr.offsetMin = tr.offsetMax = Vector2.zero;
                            trackGraphic = trackNode.AddComponent<RotationScoreTrackGraphic>();
                            trackGraphic.raycastTarget = false;
                        }
                    }
                    trackGraphic.color = Color.white;
                    trackGraphic.gameObject.SetActive(true);
                }
            }
            if (levelScore != null && goalScore != null && levelScore.transform.parent is RectTransform scoreGroup)
            {
                if (stageBadge == null && scoreGroup.parent != null)
                {
                    stageBadge = Instantiate(goalScore, scoreGroup.parent, false);
                    stageBadge.name = "StageBadge";
                    stageBadge.raycastTarget = false;
                }
                if (stageBadge != null)
                {
                    var badgeRect = stageBadge.rectTransform;
                    badgeRect.anchorMin = badgeRect.anchorMax = badgeRect.pivot = new Vector2(.5f, .5f);
                    badgeRect.anchoredPosition = new Vector2(0f, 1046f);
                    badgeRect.sizeDelta = new Vector2(420f, 60f);
                    stageBadge.alignment = TextAlignmentOptions.Center;
                    stageBadge.fontSize = 42f;
                    stageBadge.fontStyle = FontStyles.Bold;
                    stageBadge.enableAutoSizing = false;
                    stageBadge.enableWordWrapping = false;
                    stageBadge.color = Color.white;
                    if (headerMat != null) { stageBadge.fontSharedMaterial = headerMat; stageBadge.UpdateMeshPadding(); }
                    stageBadge.gameObject.SetActive(true);
                }

                scoreGroup.SetAsLastSibling();
                scoreGroup.anchorMin = scoreGroup.anchorMax = scoreGroup.pivot = new Vector2(.5f, .5f);
                scoreGroup.anchoredPosition = new Vector2(0f, 1046f);
                scoreGroup.sizeDelta = new Vector2(360f, 60f);

                var curRect = levelScore.rectTransform;
                curRect.anchorMin = curRect.anchorMax = new Vector2(.5f, .5f);
                curRect.pivot = new Vector2(1f, .5f);
                curRect.sizeDelta = new Vector2(160f, 60f);
                levelScore.fontSize = 46f;
                levelScore.fontStyle = FontStyles.Bold;
                levelScore.alignment = TextAlignmentOptions.Right;
                levelScore.enableAutoSizing = false;
                levelScore.enableWordWrapping = false;
                levelScore.raycastTarget = false;
                levelScore.color = Color.white;
                if (headerMat != null) { levelScore.fontSharedMaterial = headerMat; levelScore.UpdateMeshPadding(); }

                if (cachedSlashText == null)
                {
                    var slashNode = scoreGroup.Find("Tag");
                    cachedSlashText = slashNode != null ? slashNode.GetComponent<TMP_Text>() : null;
                }
                if (cachedSlashText != null)
                {
                    var slashRect = cachedSlashText.rectTransform;
                    slashRect.anchorMin = slashRect.anchorMax = slashRect.pivot = new Vector2(.5f, .5f);
                    slashRect.sizeDelta = new Vector2(24f, 52f);
                    cachedSlashText.fontSize = 32f;
                    cachedSlashText.fontStyle = FontStyles.Bold;
                    cachedSlashText.alignment = TextAlignmentOptions.Center;
                    cachedSlashText.enableAutoSizing = false;
                    cachedSlashText.enableWordWrapping = false;
                    cachedSlashText.raycastTarget = false;
                    cachedSlashText.color = new Color(.90f, .96f, 1f, .84f);
                    if (headerMat != null) { cachedSlashText.fontSharedMaterial = headerMat; cachedSlashText.UpdateMeshPadding(); }
                }

                var aimRect = goalScore.rectTransform;
                aimRect.anchorMin = aimRect.anchorMax = new Vector2(.5f, .5f);
                aimRect.pivot = new Vector2(1f, .5f);
                aimRect.sizeDelta = new Vector2(130f, 56f);
                goalScore.fontSize = 36f;
                goalScore.fontStyle = FontStyles.Bold;
                goalScore.alignment = TextAlignmentOptions.Right;
                goalScore.enableAutoSizing = false;
                goalScore.enableWordWrapping = false;
                goalScore.raycastTarget = false;
                goalScore.color = new Color(.94f, .98f, 1f, .92f);
                if (headerMat != null) { goalScore.fontSharedMaterial = headerMat; goalScore.UpdateMeshPadding(); }

                if (pauseButton != null) pauseButton.transform.SetAsLastSibling();
                UpdatePauseRightRailPosition();
                renderedAimValue = -1;
            }
        }
        private void UpdateScoreTopRightAlignment(int aim)
        {
            if (aim == renderedAimValue) return;
            renderedAimValue = aim;
            float rightX = barRightEdgeX;
            float wAim = goalScore != null && goalScore.preferredWidth > 8f
                ? goalScore.preferredWidth
                : (aim < 10 ? 22f : aim < 100 ? 44f : 66f);
            const float gap = 20f;
            if (goalScore != null) goalScore.rectTransform.anchoredPosition = new Vector2(rightX, -3f);
            if (cachedSlashText != null) cachedSlashText.rectTransform.anchoredPosition = new Vector2(rightX - wAim - gap * .5f, -2f);
            if (levelScore != null) levelScore.rectTransform.anchoredPosition = new Vector2(rightX - wAim - gap, 0f);
        }
        internal void Prewarm(RotationBattleSimulation model)
        {
            board.Prewarm(model); scoreFeedback.BeginSession(model.PresentationState.targetProgress, model.Goal, model.BoardCapacity);
            RotationItemSlot.PrewarmHint();
            if (model.ItemsEnabled) itemReward.Prewarm();
        }
        public void ValidateRuntimeBindings()
        {
            if (tutorial == null) throw new InvalidOperationException("BattleView.tutorial is missing. Rebind Rotation/Battle prefabs.");
            tutorial.ValidateBindings();
            if (effects == null) throw new InvalidOperationException("BattleView.effects is missing. Run Rotation/Effects/Setup And Validate.");
            if (scoreFeedback == null) throw new InvalidOperationException("BattleView.scoreFeedback is missing. Run Rotation/Audio/Setup And Validate.");
            scoreFeedback.ValidateBindings();
            if (itemReward == null) throw new InvalidOperationException("BattleView.itemReward is missing. Rebind Rotation/Items prefabs.");
            itemReward.ValidateBindings();
            if (presentation == null)
                throw new InvalidOperationException("BattleView.presentation is missing. Rebind the RotationBattlePresentation asset.");
            if (boardRoot == null)
                throw new InvalidOperationException("BattleView.boardRoot is missing. Rebind Panel/BoardRoot.");
            if (cellTemplate == null)
                throw new InvalidOperationException("BattleView.cellTemplate is missing. Restore the inactive CellTemplate/RotationCellImage and run MiniGameKit/Rotation/Battle/Rebind Prefabs.");
            if (!(cellTemplate is RotationCellImage)) throw new InvalidOperationException("Rebind BattleView: cellTemplate requires RotationCellImage.");
            presentation.ValidateRuntime();
            resources.Check(currentPreview, nameof(currentPreview)); resources.Check(nextPreview, nameof(nextPreview));
            resources.Check(levelScore, nameof(levelScore));
            resources.Check(goalScore, nameof(goalScore));
            resources.Check(dropCount, nameof(dropCount)); resources.Check(progress, nameof(progress));
            resources.Check(pauseButton, nameof(pauseButton));
            ValidateLayouts();
        }
        public void Render(RotationBattleSimulation model, RotationBattleEvent animation = null, float animationProgress = 1, RotationBattleVisualFrame visual = null)
        {
            var state = model.PresentationState;
            if (itemGroup != null) itemGroup.SetActive(model.ItemsEnabled);
            int itemAdVisibleMask = 0;
            if (model.ItemsEnabled && itemSlots != null) for (int i = 0; i < itemSlots.Length; i++) if (itemSlots[i] != null)
            {
                var definition = model.Items.AtSlot(i);
                var item = model.IsQuickItemUnlocked(definition) ? definition : null;
                int quantity = item == null ? 0 : model.ItemCount(item.Id);
                if (item != null) quantity = itemReward.DisplayCount(item.Id, quantity);
                itemSlots[i].Render(item, quantity, ItemSprites, useItems[i], controller.CanUseItem(i),
                    showQuantity: false, showUsage: true, adRetry: controller.HasItemAdRetry(item?.Id));
                if (item != null && quantity <= 0 && !controller.HasItemAdRetry(item.Id)
                    && itemSlots[i].gameObject.activeInHierarchy)
                    itemAdVisibleMask |= 1 << i;
            }
            controller.ObserveItemAdPlacement(itemAdVisibleMask);
            // The model settles the whole chain before its animations play. Keep pending
            // awards out of the level score until their score particles arrive.
            int displayedLevel = visual != null && visual.Resolving ? scoreFeedback.DisplayedScore : state.targetProgress;
            if (levelScore != null && (!hudReady || renderedLevel != displayedLevel)) RotationScoreStyle.SetNumber(levelScore, displayedLevel, numberBuffer);
            if (goalScore != null && (!hudReady || renderedGoal != model.Goal)) RotationScoreStyle.SetNumber(goalScore, model.Goal, numberBuffer);
            if (dropCount != null && (!hudReady || renderedDrops != model.DropsRemaining)) ShowDropCount(model.DropsRemaining);
            if (!model.IsTutorial)
            {
                UpdateScoreTopRightAlignment(model.Goal);
                int curState = displayedLevel >= model.Goal ? 2 : 1;
                if (levelScore != null && curState != renderedCurState)
                {
                    renderedCurState = curState;
                    levelScore.color = curState == 2 ? new Color(1f, .97f, .82f, 1f) : Color.white;
                }
            }
            if (skyGraphic != null && (!hudReady || renderedSkyTheme != model.LevelSkyTheme
                || renderedSkyTopColor != model.LevelSkyTopColor || renderedSkyBottomColor != model.LevelSkyBottomColor))
            {
                renderedSkyTheme = model.LevelSkyTheme;
                renderedSkyTopColor = model.LevelSkyTopColor;
                renderedSkyBottomColor = model.LevelSkyBottomColor;
                skyGraphic.SetSkyTheme(renderedSkyTheme, renderedSkyTopColor, renderedSkyBottomColor);
            }
            if (stageBadge != null && !model.IsTutorial)
            {
                int phaseCount = model.PhaseCount;
                if (!hudReady || renderedStage != state.levelIndex || renderedPhase != state.phaseIndex || renderedPhaseCount != phaseCount)
                {
                    stageBadge.enableAutoSizing = false;
                    stageBadge.fontSize = 46f;
                    stageBadge.text = phaseCount > 1
                        ? "第 " + (state.levelIndex + 1) + " 关 · " + (state.phaseIndex + 1) + "/" + phaseCount
                        : "第 " + (state.levelIndex + 1) + " 关";
                    renderedStage = state.levelIndex;
                    renderedPhase = state.phaseIndex;
                    renderedPhaseCount = phaseCount;
                }
            }
            effects.RefreshScore();
            renderedLevel = displayedLevel; renderedGoal = model.Goal;
            renderedDrops = model.DropsRemaining; hudReady = true;
            current?.Render(visual != null && visual.Resolving ? null : state.current);
            string nextType = visual != null && visual.Resolving ? visual.NextPreview : state.next;
            next?.RenderNext(nextType,
                visual != null && visual.Resolving ? visual.NextPreviewColor : state.nextColor);
            board.Render(model, animation, animationProgress, visual);
            tutorial.Render(model, visual != null && visual.Resolving, board, commandButtons, visual?.ActiveOffsetY ?? 0, itemSlots);
        }
        private void ShowDropCount(int remaining)
        {
            if (!hudReady) dropNormalColor = dropCount.color;
            RotationScoreStyle.SetNumber(dropCount, remaining, numberBuffer);
            dropCount.color = remaining < 5 ? new Color(1f, .20f, .24f, dropNormalColor.a) : dropNormalColor;
            if (!hudReady || remaining >= renderedDrops)
            { ResetDropCountShake(); return; }
            if (dropCountShakeLeft <= 0) dropCountBasePosition = dropCount.rectTransform.anchoredPosition3D;
            dropCountShakeLeft = DropCountShakeSeconds;
            TickDropCountShake(0);
        }
        private void ResetDropCountShake()
        {
            if (dropCountShakeLeft > 0 && dropCount != null)
                dropCount.rectTransform.anchoredPosition3D = dropCountBasePosition;
            dropCountShakeLeft = 0;
        }
        private void TickDropCountShake(float delta)
        {
            if (dropCountShakeLeft <= 0 || dropCount == null) return;
            dropCountShakeLeft = Mathf.Max(0, dropCountShakeLeft - delta);
            if (dropCountShakeLeft == 0)
            { dropCount.rectTransform.anchoredPosition3D = dropCountBasePosition; return; }
            float t = 1f - dropCountShakeLeft / DropCountShakeSeconds;
            float amplitude = (1f - t) * 10f;
            dropCount.rectTransform.anchoredPosition3D = dropCountBasePosition
                + new Vector3(Mathf.Sin(t * 42f) * amplitude, Mathf.Cos(t * 35f) * amplitude * .35f, 0);
        }
        public bool TickProjection(float delta)
        {
            TickDropCountShake(delta);
            return board != null && board.TickProjection(delta);
        }
        internal void RefreshParticles() => board?.RefreshParticles();
        internal void BeginAxisTurn(bool successful) => board?.BeginAxisTurn(successful);
        internal void CompleteAxisTurn() => board?.CompleteAxisTurn();
        internal void CancelAxisFeedback() => board?.CancelAxisFeedback();
        internal void CaptureFall(RotationBattleSimulation model, float offset) => board?.CaptureFall(model, offset);
        internal void PlayLandingParticles(RotationBattleEvent entry, int distance) => board?.PlayLandingParticles(entry, distance);
        public void ResetFallEffects() => board?.ResetFallEffects();
        public bool AdjustZoom(float factor) => board != null && board.AdjustZoom(factor);
        public void PlayItemReward(string id)
        {
            StopItemFeedback(); rewardSlot = -1;
            if (string.IsNullOrEmpty(id) || controller == null || !controller.ItemsEnabled) return;
            // First unlock happens on entering level 2; prepare the reward only now.
            if (itemGroup != null) itemGroup.SetActive(true);
            itemReward.Prewarm();
            for (int i = 0; i < itemSlots.Length; i++)
            {
                var item = controller.Items.AtSlot(i);
                if (item?.Id == id)
                {
                    if (itemReward.Begin(id, ItemSprites?.Get(item.SpriteName), itemSlots[i].IconTransform)) rewardSlot = i;
                    return;
                }
            }
        }
        internal void ItemRewardArrived()
        {
            // Only the committed reward flight can trigger a pop: binding, restoring a save,
            // ad retry credit and failed-save rollback must never masquerade as acquisition.
            if (rewardSlot >= 0 && itemSlots != null && rewardSlot < itemSlots.Length)
                itemSlots[rewardSlot]?.PlayQuantityReward();
            rewardSlot = -1;
        }
        internal void SetItemHint(int slot, float scale)
        {
            if (itemSlots == null) return;
            if (itemReward != null && itemReward.IsBusy) slot = -1;
            for (int i = 0; i < itemSlots.Length; i++) itemSlots[i]?.SetHintScale(i == slot ? scale : 0);
        }
        internal void TickItemFeedback(float delta)
        { if (itemSlots != null) foreach (var slot in itemSlots) slot?.TickItemFeedback(delta); }
        internal void StopItemFeedback()
        { if (itemSlots != null) foreach (var slot in itemSlots) slot?.StopItemFeedback(); }
        public void ResetPresses() { if (commandButtons != null) foreach (var button in commandButtons) if (button != null) button.ResetPress(); }
        public void PlayClearEffects(RotationBattleEvent entry)
        {
            board?.PlayClearDots(entry); effects.Clear(entry, board);
            if (controller?.IsTutorial != true) scoreFeedback.BeginClear(entry, board, presentation);
        }
        public void PlayPhaseEffects(RotationBattleEvent entry)
        {
            board?.PlayPhaseDots(entry);
        }
        internal void FollowClearEffects() => effects.FollowClear(board);
        public void ShowTutorialCompletionRetry() => tutorial.ShowCompletionRetry();
        public void ShowTutorialInputRetry() => tutorial.ShowInputRetry();
        public void PlayItemUsed(string id)
        {
            if (string.IsNullOrEmpty(id) || controller == null || !controller.ItemsEnabled) return;
            for (int i = 0; i < itemSlots.Length; i++)
            {
                if (controller.Items.AtSlot(i)?.Id != id || itemSlots[i] == null) continue;
                effects.ItemUsed(effects.CaptureItemPosition(itemSlots[i].IconTransform));
                return;
            }
        }
        private RotationCellPool EnsureSharedCellPool()
        {
            if (sharedCellPool == null && cellTemplate != null && boardRoot != null)
            {
                cellTemplate.gameObject.SetActive(false);
                sharedCellPool = new RotationCellPool(cellTemplate, boardRoot);
            }
            return sharedCellPool;
        }

        public bool WarmSharedCellPoolStep(int targetCount, int maxPerFrame)
        {
            var pool = EnsureSharedCellPool();
            return pool != null && pool.WarmTowards(targetCount, maxPerFrame);
        }

        public void PrewarmStaticVisuals()
        {
            RotationDeadlockGlowGraphic.EnsureLutWarm();
            CacheHudEntranceSlotsOnce();
            if (itemReward != null) itemReward.Prewarm();
        }

        public void SetSeamlessRevealHidden(bool hidden)
        {
            if (rootCanvasGroup == null)
            {
                rootCanvasGroup = GetComponent<CanvasGroup>();
                if (rootCanvasGroup == null) rootCanvasGroup = gameObject.AddComponent<CanvasGroup>();
            }
            rootCanvasGroup.alpha = hidden ? 0f : 1f;
            rootCanvasGroup.blocksRaycasts = !hidden;
            rootCanvasGroup.interactable = !hidden;
        }

        public void PrepareSeamlessEntry(bool skipOutlineReveal)
        {
            pendingSkipOutlineReveal = skipOutlineReveal;
            if (skipOutlineReveal && board != null)
            {
                pendingSkipOutlineReveal = false;
                board.SkipNextOutlineReveal();
            }
        }

        public bool TryGetSeamlessBoardAnchor(float axisX, float axisY, out Vector3 worldPos, out float worldCellSize)
        {
            if (board == null || !board.HasProjection)
            {
                worldPos = Vector3.zero;
                worldCellSize = 0f;
                return false;
            }
            worldPos = board.CellWorldPosition(axisX, axisY);
            worldCellSize = board.CellWorldSize;
            return worldCellSize > 0.001f;
        }

        private void CacheHudEntranceSlotsOnce()
        {
            if (hudEntranceSlotsCached) return;
            hudEntranceSlotsCached = true;
            hudEntranceCount = 0;
            var panel = transform.Find("Panel");
            if (panel == null) return;
            RegisterHudEntranceSlot(panel.Find("TopArea") as RectTransform, new Vector2(0f, 64f), 0.000f);
            RegisterHudEntranceSlot(panel.Find("LeftArea") as RectTransform, new Vector2(-76f, 0f), 0.020f);
            RegisterHudEntranceSlot(panel.Find("RightArea") as RectTransform, new Vector2(76f, 0f), 0.038f);
            RegisterHudEntranceSlot(panel.Find("DownArea") as RectTransform, new Vector2(0f, -76f), 0.054f);
        }

        public void PlaySeamlessHudEntrance()
        {
            CancelSeamlessHudEntrance();
            CacheHudEntranceSlotsOnce();
            if (hudEntranceCount == 0) return;

            for (int i = 0; i < hudEntranceCount; i++)
            {
                if (hudEntranceSlots[i].Rect != null)
                    hudEntranceSlots[i].BasePos = hudEntranceSlots[i].Rect.anchoredPosition;
                if (hudEntranceSlots[i].Group != null)
                {
                    hudEntranceSlots[i].Group.blocksRaycasts = true;
                    hudEntranceSlots[i].Group.interactable = true;
                }
                hudEntranceSlots[i].Done = false;
            }

            hudEntranceActive = true;
            hudEntranceElapsed = 0f;
            ApplyHudEntranceFrame(0f);
        }

        private void RegisterHudEntranceSlot(RectTransform rect, Vector2 offset, float delay)
        {
            if (rect == null || hudEntranceCount >= hudEntranceSlots.Length) return;
            var group = rect.GetComponent<CanvasGroup>();
            if (group == null) group = rect.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = true;
            group.interactable = true;
            hudEntranceSlots[hudEntranceCount++] = new HudEntranceSlot
            {
                Rect = rect,
                Group = group,
                BasePos = rect.anchoredPosition,
                Offset = offset,
                Delay = delay,
                Done = true
            };
        }

        private void CancelSeamlessHudEntrance()
        {
            if (hudEntranceActive)
            {
                for (int i = 0; i < hudEntranceCount; i++)
                {
                    var slot = hudEntranceSlots[i];
                    if (slot.Rect != null) slot.Rect.anchoredPosition = slot.BasePos;
                    if (slot.Group != null)
                    {
                        slot.Group.alpha = 1f;
                        slot.Group.blocksRaycasts = true;
                        slot.Group.interactable = true;
                    }
                    hudEntranceSlots[i].Done = true;
                }
            }
            hudEntranceActive = false;
            hudEntranceElapsed = 0f;
        }

        private void ApplyHudEntranceFrame(float elapsed)
        {
            bool anyRunning = false;
            for (int i = 0; i < hudEntranceCount; i++)
            {
                ref HudEntranceSlot slot = ref hudEntranceSlots[i];
                if (slot.Done || slot.Rect == null || slot.Group == null) continue;
                float local = elapsed - slot.Delay;
                float spU = Mathf.Clamp01(local / HudEntranceSpatialSeconds);
                float fxU = Mathf.Clamp01(local / HudEntranceOpacitySeconds);
                if (spU >= 1f && fxU >= 1f)
                {
                    slot.Rect.anchoredPosition = slot.BasePos;
                    slot.Group.alpha = 1f;
                    slot.Done = true;
                    continue;
                }
                anyRunning = true;

                // /game-ui-motion: zero-wobble OutQuint spatial + separate Effects opacity (zero overshoot)
                float invSp = 1f - spU;
                float spEase = 1f - invSp * invSp * invSp * invSp * invSp;
                float invFx = 1f - fxU;
                float fxEase = 1f - invFx * invFx * invFx;

                float rem = 1f - spEase;
                slot.Rect.anchoredPosition = new Vector2(
                    slot.BasePos.x + slot.Offset.x * rem,
                    slot.BasePos.y + slot.Offset.y * rem);
                slot.Group.alpha = fxEase;
            }
            if (!anyRunning) hudEntranceActive = false;
        }

        // EventSystem gathers all pointer callbacks in Update; resolve them before this frame renders.
        private void LateUpdate()
        {
            if (hudEntranceActive)
            {
                hudEntranceElapsed += Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.05f);
                ApplyHudEntranceFrame(hudEntranceElapsed);
            }
            controller?.Tick(Time.unscaledDeltaTime);
        }
        private void OnRectTransformDimensionsChange()
        {
            UpdatePauseRightRailPosition();
            controller?.InvalidateLayout();
        }
        private void Pause() => controller?.RequestPause();
        private void Press(RotationBattleCommandButton button, int pointer) => controller?.Press(button, pointer);
        private void Release(RotationBattleCommandButton button) => controller?.Release(button);
        public void Unbind()
        {
            CancelSeamlessHudEntrance();
            pendingSkipOutlineReveal = false;
            if (rootCanvasGroup != null)
            {
                rootCanvasGroup.alpha = 1f;
                rootCanvasGroup.blocksRaycasts = true;
                rootCanvasGroup.interactable = true;
            }
            if (hudReady && dropCount != null) dropCount.color = dropNormalColor;
            ResetDropCountShake(); hudReady = false;
            renderedSkyTheme = -1; skyGraphic?.SetSkyTheme(0);
            renderedSkyTopColor = renderedSkyBottomColor = null;
            rewardSlot = -1;
            pauseButton?.onClick.RemoveListener(Pause);
            if (itemSlots != null) foreach (var slot in itemSlots) if (slot != null) slot.Clear();
            if (commandButtons != null) foreach (var button in commandButtons) if (button != null)
            { button.Pressed -= Press; button.Released -= Release; button.ResetPress(); }
            controller = null;
            itemReward?.Cancel();
            tutorial?.Unbind();
            scoreFeedback?.Cancel();
            Array.Clear(useItems, 0, useItems.Length); effects?.Unbind();
            board?.Dispose(); current?.Dispose(); next?.Dispose(); board = null; current = next = null;
            Array.Clear(commandButtons, 0, commandButtons.Length);
        }
        private void OnDestroy()
        {
            Unbind();
            sharedCellPool?.Dispose();
            sharedCellPool = null;
            if (hudTextMaterial != null) { Destroy(hudTextMaterial); hudTextMaterial = null; }
        }
        private void OnDisable() { CancelSeamlessHudEntrance(); rewardSlot = -1; controller?.SuspendItemHints(); }
        private void OnApplicationFocus(bool focused) => controller?.SetApplicationFocus(focused);
        private void OnApplicationPause(bool paused) => controller?.SetApplicationPaused(paused);
    }
}
