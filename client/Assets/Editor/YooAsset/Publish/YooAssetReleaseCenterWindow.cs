using System;
using System.Threading;
using UnityEditor;
using UnityEngine;

namespace MiniGameKit.Editor.YooAsset.Publish
{
    /// <summary>
    /// Shared release UI and upload/promotion workflow. Project builds are supplied by the derived window.
    /// </summary>
    public abstract class YooAssetReleaseCenterWindow : EditorWindow
    {
        private MiniGameKitYooAssetPublishSettings settings;
        private YooAssetPublishService service;
        private YooAssetBuildCandidate candidate;
        private PublishPlan plan;
        private CandidateUploadResult upload;
        private PromotionResult promotion;
        private CancellationTokenSource cancellation;
        private string packageVersion = string.Empty;
        private string rollbackVersion = string.Empty;
        private string message = "Configure OBS/CDN settings, then build a candidate.";
        private Vector2 scroll;

        /// <summary>Provides project build presets without introducing project or SDK dependencies.</summary>
        protected abstract IYooAssetReleaseProjectAdapter ProjectAdapter { get; }

        protected virtual void OnEnable()
        {
            settings = MiniGameKitYooAssetPublishSettings.instance;
            packageVersion = DateTime.UtcNow.ToString("yyyy-MM-dd-HHmmss");
        }

        protected virtual void OnDisable()
        {
            cancellation?.Cancel();
            cancellation?.Dispose();
            cancellation = null;
        }

        protected virtual void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField(ProjectAdapter.DisplayName, EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Credentials are read only from MINIGAMEKIT_OBS_ACCESS_KEY, " +
                "MINIGAMEKIT_OBS_SECRET_KEY, and optional MINIGAMEKIT_OBS_SECURITY_TOKEN.",
                MessageType.Info);

            EditorGUI.BeginChangeCheck();
            settings.Endpoint = EditorGUILayout.TextField("OBS Endpoint", settings.Endpoint);
            settings.BucketName = EditorGUILayout.TextField("Bucket", settings.BucketName);
            settings.PackageName = EditorGUILayout.TextField("Package", settings.PackageName);
            settings.ObjectPrefix = EditorGUILayout.TextField("Object Prefix", settings.ObjectPrefix);
            settings.CdnBaseUrl = EditorGUILayout.TextField("CDN Base URL", settings.CdnBaseUrl);
            settings.Concurrency = EditorGUILayout.IntField("Upload Concurrency", settings.Concurrency);
            settings.RetryCount = EditorGUILayout.IntField("Retry Count", settings.RetryCount);
            settings.RequestTimeoutSeconds = EditorGUILayout.IntField(
                "Timeout Seconds",
                settings.RequestTimeoutSeconds);
            if (EditorGUI.EndChangeCheck())
            {
                settings.SaveNow();
                service = null;
            }

            EditorGUILayout.Space();
            packageVersion = EditorGUILayout.TextField("Candidate Version", packageVersion);
            using (new EditorGUI.DisabledScope(IsBusy))
            {
                if (GUILayout.Button("1. Build WebGL Remote Candidate"))
                    BuildCandidate();
                using (new EditorGUI.DisabledScope(candidate == null))
                {
                    if (GUILayout.Button("2. Plan, Upload, and Verify Candidate"))
                        PlanAndUploadAsync();
                }
                using (new EditorGUI.DisabledScope(upload == null || !upload.Verified))
                {
                    if (GUILayout.Button("3. Confirm and Promote Version"))
                        ConfirmAndPromoteAsync();
                }
                using (new EditorGUI.DisabledScope(promotion == null || !promotion.Succeeded))
                {
                    if (GUILayout.Button("4. Build WeChat Mini Game Package"))
                        BuildWechatPackage();
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Rollback", EditorStyles.boldLabel);
            rollbackVersion = EditorGUILayout.TextField("Target Version", rollbackVersion);
            using (new EditorGUI.DisabledScope(IsBusy || string.IsNullOrWhiteSpace(rollbackVersion)))
            {
                if (GUILayout.Button("Verify and Roll Back"))
                    RollbackAsync();
            }

            if (IsBusy && GUILayout.Button("Cancel Current Network Operation"))
                cancellation.Cancel();

            EditorGUILayout.Space();
            EditorGUILayout.HelpBox(message, MessageType.None);
            EditorGUILayout.EndScrollView();
        }

        private bool IsBusy => cancellation != null;

        private void BuildCandidate()
        {
            try
            {
                candidate = ProjectAdapter.BuildCandidate(new YooAssetRemoteBuildRequest
                {
                    PackageVersion = packageVersion
                });
                plan = null;
                upload = null;
                promotion = null;
                message = "Candidate built: " + candidate.OutputDirectory;
            }
            catch (Exception exception)
            {
                message = "Candidate build failed: " + exception.Message;
                Debug.LogException(exception);
            }
        }

        private async void PlanAndUploadAsync()
        {
            BeginNetworkOperation();
            try
            {
                EnsureService();
                plan = await service.PlanAsync(candidate, cancellation.Token);
                var progress = new Progress<PublishProgress>(value =>
                {
                    message = value.Message + " " + value.CompletedObjects + "/" +
                              value.TotalObjects + " " + value.CurrentObject;
                    Repaint();
                });
                upload = await service.UploadCandidateAsync(plan, progress, cancellation.Token);
                promotion = null;
                message = "Candidate uploaded and verified. Promotion requires explicit confirmation.";
            }
            catch (Exception exception)
            {
                message = "Candidate upload failed: " + exception.Message;
                Debug.LogException(exception);
            }
            finally
            {
                EndNetworkOperation();
            }
        }

        private async void ConfirmAndPromoteAsync()
        {
            if (!EditorUtility.DisplayDialog(
                    "Promote YooAsset Version",
                    "Switch " + YooAssetPublishService.VersionPointerObjectKey + " to " +
                    candidate.PackageVersion + "?",
                    "Promote",
                    "Cancel"))
            {
                return;
            }

            BeginNetworkOperation();
            try
            {
                EnsureService();
                promotion = await service.PromoteAsync(upload, cancellation.Token);
                message = promotion.Succeeded
                    ? "CDN promotion verified: " + promotion.PackageVersion
                    : "Promotion failed and the previous pointer was restored: " + promotion.Error;
            }
            catch (Exception exception)
            {
                message = "Promotion failed: " + exception.Message;
                Debug.LogException(exception);
            }
            finally
            {
                EndNetworkOperation();
            }
        }

        private void BuildWechatPackage()
        {
            try
            {
                message = ProjectAdapter.BuildWechatPackage(promotion.PackageVersion);
            }
            catch (Exception exception)
            {
                message = "WeChat package build failed: " + exception.Message;
                Debug.LogException(exception);
            }
        }

        private async void RollbackAsync()
        {
            if (!EditorUtility.DisplayDialog(
                    "Roll Back YooAsset Version",
                    "Verify all target files and switch the pointer to " + rollbackVersion + "?",
                    "Roll Back",
                    "Cancel"))
            {
                return;
            }

            BeginNetworkOperation();
            try
            {
                EnsureService();
                RollbackResult result = await service.RollbackAsync(
                    rollbackVersion,
                    cancellation.Token);
                message = result.Succeeded
                    ? "Rollback verified: " + result.PackageVersion
                    : "Rollback failed and the previous pointer was restored: " + result.Error;
            }
            catch (Exception exception)
            {
                message = "Rollback failed: " + exception.Message;
                Debug.LogException(exception);
            }
            finally
            {
                EndNetworkOperation();
            }
        }

        private void EnsureService()
        {
            settings.ValidateOrThrow();
            if (service == null)
            {
                var store = new HuaweiObsObjectStore(settings);
                var reader = new YooAssetCdnVerificationReader(
                    settings.CdnBaseUrl,
                    settings.RequestTimeoutSeconds);
                service = new YooAssetPublishService(store, settings, reader);
            }
        }

        private void BeginNetworkOperation()
        {
            if (IsBusy)
                throw new InvalidOperationException("A release operation is already running.");
            cancellation = new CancellationTokenSource();
        }

        private void EndNetworkOperation()
        {
            cancellation?.Dispose();
            cancellation = null;
            Repaint();
        }
    }
}
