using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace MiniGameKit.Editor.YooAsset.Publish
{
    public abstract class YooAssetReleaseCenterWindow : EditorWindow
    {
        private const string UnreadOnlineVersionLabel = "未读取";
        private const string MissingOnlineVersionLabel = "（无指针）";
        private static readonly string[] Tabs = { "构建与发布", "版本历史", "设置与诊断" };
        private int selectedTab;
        private Vector2 scroll;
        private MiniGameKitYooAssetPublishSettings settings;
        private YooAssetPublishService service;
        private HuaweiObsObjectStore store;
        private CancellationTokenSource cancellation;
        private YooAssetBuildCandidate candidate;
        private PublishPlan plan;
        private CandidateUploadResult candidateUpload;
        private PublishProgress progress;
        private YooAssetPublishState state = YooAssetPublishState.Idle;
        private string onlineVersion = string.Empty;
        private bool onlineVersionRead;
        private string connectionStatus = "未测试";
        private string bucketVersioningStatus = "未检查";
        private string gitStatus = string.Empty;
        private string error = string.Empty;
        private bool workflowRunning;
        private bool cancellationRequested;

        protected abstract IYooAssetReleaseProjectAdapter ProjectAdapter { get; }
        private string clientVersion;
        private bool closed;
        private BuildStageTiming[] previousBuildTimings = Array.Empty<BuildStageTiming>();

        protected virtual void OnEnable()
        {
            closed = false;
            clientVersion = ProjectAdapter.ClientVersion;
            minSize = new Vector2(820f, 520f);
            settings = MiniGameKitYooAssetPublishSettings.instance;
            gitStatus = ReadGitStatus();
            EditorApplication.update += Repaint;
        }

        protected virtual void OnDisable()
        {
            closed = true;
            EditorApplication.update -= Repaint;
            cancellation?.Cancel();
        }

        protected virtual void OnGUI()
        {
            DrawHeader();
            selectedTab = GUILayout.Toolbar(selectedTab, Tabs, GUILayout.Height(26f));
            EditorGUILayout.Space(8f);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (selectedTab == 0) DrawBuildAndPublish();
            else if (selectedTab == 1) DrawHistory();
            else DrawSettingsAndDiagnostics();
            EditorGUILayout.EndScrollView();
        }

        private void DrawHeader()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("纯 Unity YooAsset → OBS 发布中心", EditorStyles.boldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    string onlineVersionDisplay = !onlineVersionRead
                        ? UnreadOnlineVersionLabel
                        : string.IsNullOrWhiteSpace(onlineVersion)
                            ? MissingOnlineVersionLabel
                            : onlineVersion;
                    EditorGUILayout.LabelField("状态", state.ToString(), GUILayout.MaxWidth(260f));
                    EditorGUILayout.LabelField("线上版本", onlineVersionDisplay, GUILayout.MaxWidth(330f));
                    EditorGUILayout.LabelField("OBS", connectionStatus);
                }
                if (!string.IsNullOrWhiteSpace(error))
                    EditorGUILayout.HelpBox(error, MessageType.Error);
                if (cancellationRequested)
                {
                    EditorGUILayout.HelpBox(
                        "取消请求已提交。OBS SDK 正在执行的单次同步请求无法立即中断，"
                        + "操作会在当前请求返回或超时后结束。",
                        MessageType.Warning);
                }
            }
        }

        private void DrawBuildAndPublish()
        {
            EditorGUILayout.LabelField("构建概览", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("候选版本", candidate?.PackageVersion ?? "尚未构建");
            EditorGUILayout.LabelField("Git", gitStatus);
            if (candidate != null)
            {
                EditorGUILayout.LabelField("Bundle", candidate.BundleCount + " / " + EditorUtility.FormatBytes(candidate.BundleBytes));
                EditorGUILayout.LabelField("Manifest MD5", candidate.ManifestMd5);
                DrawTimings(candidate.Timings, previousBuildTimings);
            }

            EditorGUILayout.Space(8f);
            using (new EditorGUI.DisabledScope(workflowRunning))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("快速增量构建", GUILayout.Height(34f)))
                    ScheduleWorkflow(false, false);
                if (GUILayout.Button("完整准备并构建", GUILayout.Height(34f)))
                    ScheduleWorkflow(true, false);
                if (GUILayout.Button("一键构建并上传", GUILayout.Height(34f)))
                    ScheduleWorkflow(false, true);
            }
            using (new EditorGUI.DisabledScope(workflowRunning))
                if (GUILayout.Button("全量更新（清理当前版本并上传）", GUILayout.Height(32f)))
                    ScheduleWorkflow(false, true, true);

            if (workflowRunning)
            {
                using (new EditorGUI.DisabledScope(cancellation == null || cancellationRequested))
                {
                    string cancelLabel = cancellationRequested ? "正在取消..." : "取消当前操作";
                    if (GUILayout.Button(cancelLabel, GUILayout.Height(28f)))
                        RequestCancellation();
                }
            }
            using (new EditorGUI.DisabledScope(workflowRunning || candidate == null))
                if (GUILayout.Button("仅分析上传差异（Dry Run）", GUILayout.Height(28f)))
                    _ = CreateDryRunPlanAsync();

            EditorGUILayout.Space(8f);
            DrawProgress();
            if (plan != null)
            {
                EditorGUILayout.LabelField("发布差异", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("基线版本", plan.CurrentVersion);
                EditorGUILayout.LabelField("待上传", plan.UploadObjects.Length + " 个 / " + EditorUtility.FormatBytes(plan.UploadBytes));
                EditorGUILayout.LabelField("已跳过", plan.SkippedObjects.Length + " 个");
            }

            if (candidateUpload != null && state == YooAssetPublishState.ReadyToPromote)
            {
                EditorGUILayout.HelpBox("候选对象已上传并校验。版本指针尚未修改。", MessageType.Info);
                using (new EditorGUI.DisabledScope(workflowRunning))
                    if (GUILayout.Button("确认上线 " + candidateUpload.Plan.Candidate.PackageVersion, GUILayout.Height(32f)))
                        ConfirmAndPromote();
            }
        }

        private void DrawHistory()
        {
            EditorGUILayout.LabelField("本机发布记录（成功版本默认展示最近 5 个）", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("远端 releases/ 保存每次上传和上线的发布记录；全量更新保留这些记录及其他旧版本资源。已清理版本的历史记录不能用于回滚。", MessageType.Info);
            ReleaseRecord[] successful = YooAssetReleaseHistory.GetAll()
                .Where(record => record.Status == "Succeeded" && record.PointerKey == settings.PackageName + "." + clientVersion + ".version")
                .Take(5).ToArray();
            if (successful.Length == 0)
            {
                EditorGUILayout.HelpBox("暂无成功发布记录。远端 releases/ 记录会在候选上传时创建。", MessageType.Info);
                return;
            }

            foreach (ReleaseRecord record in successful)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField(record.PackageVersion, EditorStyles.boldLabel, GUILayout.Width(180f));
                        EditorGUILayout.LabelField(record.Status, GUILayout.Width(90f));
                        EditorGUILayout.LabelField(record.CreatedUtc);
                        using (new EditorGUI.DisabledScope(workflowRunning))
                            if (GUILayout.Button("回滚", GUILayout.Width(70f)))
                                BeginRollback(record.PackageVersion);
                    }
                    EditorGUILayout.LabelField("baseline=" + record.Baseline + "  commit=" + record.GitCommit +
                        (record.GitDirty ? " (dirty)" : string.Empty));
                    EditorGUILayout.LabelField("bundle=" + record.BundleCount + "  upload=" + record.UploadedCount +
                        "  skip=" + record.SkippedCount + "  bytes=" + EditorUtility.FormatBytes(record.UploadedBytes));
                }
            }
        }

        private void DrawSettingsAndDiagnostics()
        {
            EditorGUILayout.LabelField("OBS 与 CDN", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(workflowRunning))
            {
                EditorGUI.BeginChangeCheck();
                settings.Endpoint = EditorGUILayout.TextField("Endpoint", settings.Endpoint);
                settings.BucketName = EditorGUILayout.TextField("Bucket", settings.BucketName);
                settings.ObjectPrefix = EditorGUILayout.TextField("对象前缀", settings.ObjectPrefix);
                settings.CdnBaseUrl = EditorGUILayout.TextField("CDN 地址", settings.CdnBaseUrl);
                settings.Concurrency = EditorGUILayout.IntSlider("对象并发", settings.Concurrency, 1, 32);
                settings.RetryCount = EditorGUILayout.IntSlider("重试次数", settings.RetryCount, 0, 3);
                settings.RequestTimeoutSeconds = EditorGUILayout.IntSlider("请求超时（秒）", settings.RequestTimeoutSeconds, 10, 300);
                int threshold = EditorGUILayout.IntField("分段阈值（MB）", settings.MultipartThresholdMb);
                int partSize = EditorGUILayout.IntField("分段大小（MB）", settings.MultipartPartSizeMb);
                settings.MultipartConcurrency = EditorGUILayout.IntSlider("单文件分段并发", settings.MultipartConcurrency, 1, 4);
                settings.SetMultipartMegabytes(threshold, partSize);
                if (EditorGUI.EndChangeCheck())
                {
                    settings.SaveNow();
                    candidate = null;
                    plan = null;
                    candidateUpload = null;
                    progress = null;
                    service = null;
                    store = null;
                    onlineVersion = string.Empty;
                    onlineVersionRead = false;
                }
            }

            EditorGUILayout.Space(6f);
            EditorGUILayout.HelpBox(
                "AK/SK 不保存在项目或 EditorPrefs。Unity 启动前设置环境变量：\n" +
                MiniGameKitYooAssetPublishSettings.AccessKeyEnvironmentVariable + "\n" +
                MiniGameKitYooAssetPublishSettings.SecretKeyEnvironmentVariable + "\n" +
                MiniGameKitYooAssetPublishSettings.SecurityTokenEnvironmentVariable + "（可选）",
                settings.HasCredentials ? MessageType.Info : MessageType.Warning);

            using (new EditorGUI.DisabledScope(workflowRunning))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("测试连接")) TestConnection();
                if (GUILayout.Button("检查桶多版本")) CheckBucketVersioning();
                if (GUILayout.Button("打开构建报告")) OpenBuildReport();
                if (GUILayout.Button("打开发布日志")) OpenPublishLogs();
            }
            EditorGUILayout.LabelField("连接状态", connectionStatus);
            EditorGUILayout.LabelField("桶多版本", bucketVersioningStatus);
        }

        private void ScheduleWorkflow(bool forcePreparation, bool upload, bool fullUpdate = false)
        {
            CancellationTokenSource operation = BeginOperation(YooAssetPublishState.Preparing);
            EditorApplication.delayCall += () =>
            {
                if (closed) { CompleteOperation(operation); return; }
                _ = RunBuildWorkflowAsync(forcePreparation, upload, fullUpdate, operation);
            };
        }

        private async Task RunBuildWorkflowAsync(
            bool forcePreparation,
            bool upload,
            bool fullUpdate,
            CancellationTokenSource operation)
        {
            bool shouldConfirmPromotion = false;
            bool refreshOnlineVersion = false;
            try
            {
                CancellationToken token = operation.Token;
                token.ThrowIfCancellationRequested();
                if (upload)
                    settings.ValidateOrThrow();
                if (fullUpdate && string.IsNullOrWhiteSpace(settings.CdnBaseUrl))
                    throw new InvalidOperationException("全量更新需要配置 CDN 地址，以验证临时回滚。");
                plan = null;
                candidateUpload = null;
                progress = null;
                service = null;
                store = null;
                string baselinePath = null;
                if (upload)
                {
                    CreateService(false);
                    onlineVersion = await service.ReadCurrentVersionAsync(token);
                    onlineVersionRead = true;
                    baselinePath = await CacheBaselineAsync(onlineVersion, token);
                }
                token.ThrowIfCancellationRequested();
                previousBuildTimings = candidate?.Timings ?? previousBuildTimings;
                state = YooAssetPublishState.Building;
                candidate = ProjectAdapter.BuildCandidate(new YooAssetRemoteBuildRequest
                {
                    ForcePreparation = forcePreparation,
                    PackageVersion = DateTime.UtcNow.ToString("yyyy-MM-dd-HHmmss"),
                    BaselineVersion = ResolveBaselineVersion(onlineVersion),
                    BaselineManifestPath = baselinePath ?? GetCachedBaselinePath(onlineVersion),
                });
                if (!upload)
                {
                    state = YooAssetPublishState.Succeeded;
                    return;
                }

                CreateService(true);
                state = YooAssetPublishState.Planning;
                if (fullUpdate)
                {
                    FullUpdatePlan fullPlan = await service.CreateFullUpdatePlanAsync(candidate, token);
                    string message = "当前版本：" + fullPlan.CurrentVersion + "\n"
                        + "临时回滚到：" + fullPlan.FallbackVersion + "\n"
                        + "将删除当前版本专属对象：" + fullPlan.DeleteObjectKeys.Length + " 个\n"
                        + "OBS 前缀：" + settings.ObjectPrefix + "\n\n"
                        + "删除后当前版本不能回滚，仍在使用当前版本的客户端可能加载失败。\n"
                        + "其他旧版本和 releases/ 会保留。\n"
                        + "清理和上传期间线上指针指向临时回滚版本。";
                    if (!EditorUtility.DisplayDialog("确认全量更新", message, "回滚并清理当前版本", "取消"))
                    {
                        state = YooAssetPublishState.Cancelled;
                        return;
                    }
                    token.ThrowIfCancellationRequested();
                    progress = new PublishProgress { State = YooAssetPublishState.Deleting, TotalObjects = fullPlan.DeleteObjectKeys.Length };
                    await service.DeleteCurrentVersionForFullUpdateAsync(
                        fullPlan,
                        new Progress<PublishProgress>(value => { progress = value; Repaint(); }),
                        token);
                    onlineVersion = fullPlan.FallbackVersion;
                    onlineVersionRead = true;
                }
                plan = await service.PlanAsync(candidate, token);
                if (fullUpdate && !string.Equals(plan.CurrentVersion, onlineVersion, StringComparison.Ordinal))
                    throw new InvalidOperationException("清理后远端版本指针发生变化，已停止上传。");
                onlineVersion = plan.CurrentVersion ?? string.Empty;
                onlineVersionRead = true;
                progress = new PublishProgress { State = YooAssetPublishState.Uploading, TotalObjects = plan.UploadObjects.Length, TotalBytes = plan.UploadBytes };
                candidateUpload = await service.UploadCandidateAsync(
                    plan,
                    new Progress<PublishProgress>(value => { progress = value; Repaint(); }),
                    token);
                state = YooAssetPublishState.ReadyToPromote;
                shouldConfirmPromotion = true;
            }
            catch (OperationCanceledException)
            {
                state = YooAssetPublishState.Cancelled;
                refreshOnlineVersion = fullUpdate;
            }
            catch (Exception exception)
            {
                state = YooAssetPublishState.Failed;
                error = exception.ToString();
                UnityEngine.Debug.LogException(exception);
                refreshOnlineVersion = fullUpdate;
            }
            finally
            {
                if (refreshOnlineVersion && store != null)
                {
                    try
                    {
                        onlineVersion = await service.ReadCurrentVersionAsync(CancellationToken.None);
                        onlineVersionRead = true;
                    }
                    catch (Exception exception)
                    {
                        UnityEngine.Debug.LogWarning("全量更新后未能读取线上版本指针：" + exception.Message);
                    }
                }
                CompleteOperation(operation);
            }

            if (shouldConfirmPromotion)
                ConfirmAndPromote();
        }

        private void ConfirmAndPromote()
        {
            if (candidateUpload == null)
                return;
            PublishPlan target = candidateUpload.Plan;
            string message =
                "客户端版本：" + target.ClientVersion + "\n" +
                "指针文件：" + target.PointerKey + "\n" +
                "当前版本：" + target.CurrentVersion + "\n" +
                "目标版本：" + target.Candidate.PackageVersion + "\n" +
                "上传：" + target.UploadObjects.Length + " 个 / " + EditorUtility.FormatBytes(target.UploadBytes) + "\n" +
                "跳过：" + target.SkippedObjects.Length + " 个\n\n" +
                "确认后才会更新版本指针。";
            if (EditorUtility.DisplayDialog("确认上线", message, "确认更新版本指针", "暂不上线"))
                _ = PromoteAsync();
        }

        private async Task CreateDryRunPlanAsync()
        {
            CancellationTokenSource operation = BeginOperation(YooAssetPublishState.Planning);
            try
            {
                settings.ValidateOrThrow();
                CreateService(false);
                plan = await service.PlanAsync(candidate, operation.Token);
                onlineVersion = plan.CurrentVersion ?? string.Empty;
                onlineVersionRead = true;
                state = YooAssetPublishState.Idle;
            }
            catch (OperationCanceledException) { state = YooAssetPublishState.Cancelled; }
            catch (Exception exception) { state = YooAssetPublishState.Failed; error = exception.ToString(); }
            finally { CompleteOperation(operation); }
        }

        private async Task PromoteAsync()
        {
            if (string.IsNullOrWhiteSpace(settings.CdnBaseUrl))
            {
                error = "上线前必须配置 CDN 地址，避免仅验证 OBS 源站。";
                return;
            }
            CancellationTokenSource operation = BeginOperation(YooAssetPublishState.Promoting);
            try
            {
                CreateService(true);
                PromotionResult result = await service.PromoteAsync(candidateUpload, operation.Token);
                state = result.Succeeded ? YooAssetPublishState.Succeeded : YooAssetPublishState.Failed;
                error = result.Error ?? string.Empty;
                if (result.Succeeded)
                {
                    onlineVersion = result.PackageVersion;
                    onlineVersionRead = true;
                }
            }
            catch (OperationCanceledException) { state = YooAssetPublishState.Cancelled; }
            catch (Exception exception)
            {
                state = YooAssetPublishState.Failed;
                error = exception.ToString();
            }
            finally { CompleteOperation(operation); }
        }

        private void BeginRollback(string version)
        {
            if (!EditorUtility.DisplayDialog("确认回滚", "将先验证目标 manifest 及全部 bundle，再把版本指针切换到：\n" + version, "验证并回滚", "取消"))
                return;
            _ = RollbackAsync(version);
        }

        private async Task RollbackAsync(string version)
        {
            CancellationTokenSource operation = BeginOperation(YooAssetPublishState.Verifying);
            try
            {
                settings.ValidateOrThrow();
                CreateService(true);
                RollbackResult result = await service.RollbackAsync(version, operation.Token);
                state = result.Succeeded ? YooAssetPublishState.Succeeded : YooAssetPublishState.Failed;
                error = result.Error ?? string.Empty;
                if (result.Succeeded)
                {
                    onlineVersion = version;
                    onlineVersionRead = true;
                }
            }
            catch (OperationCanceledException) { state = YooAssetPublishState.Cancelled; }
            catch (Exception exception) { state = YooAssetPublishState.Failed; error = exception.ToString(); }
            finally { CompleteOperation(operation); }
        }

        private async void TestConnection()
        {
            CancellationTokenSource operation = BeginOperation(YooAssetPublishState.Verifying);
            try
            {
                settings.ValidateOrThrow();
                CreateService(false);
                RemotePackageSnapshot snapshot = await store.ListPackageAsync(operation.Token);
                onlineVersion = await service.ReadCurrentVersionAsync(operation.Token);
                await CacheBaselineAsync(onlineVersion, operation.Token);
                onlineVersionRead = true;
                connectionStatus = "正常，对象数 " + snapshot.Objects.Count;
            }
            catch (OperationCanceledException) { connectionStatus = "已取消"; state = YooAssetPublishState.Cancelled; }
            catch (Exception exception) { connectionStatus = "失败"; error = exception.Message; }
            finally { CompleteOperation(operation); }
        }

        private async void CheckBucketVersioning()
        {
            CancellationTokenSource operation = BeginOperation(YooAssetPublishState.Verifying);
            try
            {
                settings.ValidateOrThrow();
                CreateService(false);
                bucketVersioningStatus = await store.GetBucketVersioningStatusAsync(operation.Token);
            }
            catch (OperationCanceledException) { bucketVersioningStatus = "已取消"; state = YooAssetPublishState.Cancelled; }
            catch (Exception exception) { bucketVersioningStatus = "检查失败"; error = exception.Message; }
            finally { CompleteOperation(operation); }
        }

        private CancellationTokenSource BeginOperation(YooAssetPublishState initialState)
        {
            if (workflowRunning)
                throw new InvalidOperationException("Another OBS workflow is already running.");

            cancellation?.Dispose();
            cancellation = new CancellationTokenSource();
            cancellationRequested = false;
            workflowRunning = true;
            error = string.Empty;
            state = initialState;
            Repaint();
            return cancellation;
        }

        private void RequestCancellation()
        {
            if (!workflowRunning || cancellation == null || cancellationRequested)
                return;

            cancellationRequested = true;
            state = YooAssetPublishState.Cancelling;
            cancellation.Cancel();
            Repaint();
        }

        private void CompleteOperation(CancellationTokenSource operation)
        {
            if (!ReferenceEquals(cancellation, operation))
                return;

            workflowRunning = false;
            cancellationRequested = false;
            cancellation = null;
            operation.Dispose();
            Repaint();
        }

        private void CreateService(bool useCdnVerification)
        {
            if (ProjectAdapter.ClientVersion != clientVersion)
                throw new InvalidOperationException("客户端版本已改变，请重新打开发布中心。旧候选不可用于新客户端。");
            store = new HuaweiObsObjectStore(settings);
            IPublishVerificationReader reader = useCdnVerification && !string.IsNullOrWhiteSpace(settings.CdnBaseUrl)
                ? new YooAssetCdnVerificationReader(settings.CdnBaseUrl, settings.RequestTimeoutSeconds)
                : null;
            service = new YooAssetPublishService(store, settings, reader, clientVersion);
            service.StateChanged += value => { state = value; Repaint(); };
        }

        private string GetCachedBaselinePath(string version)
        {
            version = ResolveBaselineVersion(version);
            if (string.IsNullOrEmpty(version)) return null;
            string path = Path.Combine("Library/MiniGameKit/YooAssetPublish/Baselines", clientVersion, version + ".json");
            return File.Exists(path) ? path : null;
        }

        private async Task<string> CacheBaselineAsync(string version, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(version)) return null;
            string json = await service.ReadManifestAsync(version, token);
            string directory = Path.Combine("Library/MiniGameKit/YooAssetPublish/Baselines", clientVersion);
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, version + ".json");
            File.WriteAllText(path, json);
            return path;
        }

        internal static string ResolveBaselineVersion(string value)
        {
            string version = (value ?? string.Empty).Trim();
            if (version == UnreadOnlineVersionLabel || version == MissingOnlineVersionLabel)
                return string.Empty;
            return version;
        }

        private void DrawProgress()
        {
            if (progress == null) return;
            float ratio = progress.TotalBytes > 0
                ? (float)progress.CompletedBytes / progress.TotalBytes
                : progress.TotalObjects > 0 ? (float)progress.CompletedObjects / progress.TotalObjects : 0f;
            Rect rect = EditorGUILayout.GetControlRect(false, 22f);
            string label = cancellationRequested
                ? "正在取消，等待当前 OBS 请求结束..."
                : progress.CompletedObjects + "/" + progress.TotalObjects + "  " + progress.CurrentObject;
            EditorGUI.ProgressBar(rect, Mathf.Clamp01(ratio), label);
        }

        private static void DrawTimings(BuildStageTiming[] current, BuildStageTiming[] previous)
        {
            if (current == null || current.Length == 0) return;
            EditorGUILayout.LabelField("阶段耗时（本次 / 上次）", EditorStyles.boldLabel);
            foreach (BuildStageTiming timing in current)
            {
                BuildStageTiming old = previous?.FirstOrDefault(item => item.Stage == timing.Stage);
                EditorGUILayout.LabelField(timing.Stage, timing.Seconds.ToString("F2") + "s / " + (old == null ? "-" : old.Seconds.ToString("F2") + "s"));
            }
        }

        private void OpenBuildReport()
        {
            string path = candidate?.OutputDirectory ?? "Builds/YooAssetCandidates";
            if (Directory.Exists(path)) EditorUtility.RevealInFinder(path);
            else error = "构建目录不存在：" + path;
        }

        private void OpenPublishLogs()
        {
            const string path = "Library/MiniGameKit/YooAssetPublish";
            if (Directory.Exists(path)) EditorUtility.RevealInFinder(path);
            else error = "尚无发布日志。";
        }

        private static string ReadGitStatus()
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo("git", "status --short --branch")
                {
                    WorkingDirectory = Directory.GetCurrentDirectory(), UseShellExecute = false,
                    RedirectStandardOutput = true, CreateNoWindow = true,
                };
                using (Process process = Process.Start(info))
                {
                    string text = process.StandardOutput.ReadToEnd().Trim();
                    process.WaitForExit(3000);
                    string firstLine = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                    int changes = Math.Max(0, text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length - 1);
                    return (firstLine ?? "unknown") + (changes > 0 ? "，工作区变更 " + changes + " 项" : "，clean");
                }
            }
            catch { return "无法读取 Git 状态"; }
        }
    }
}
