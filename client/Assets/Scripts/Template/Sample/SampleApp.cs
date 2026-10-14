using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Ads;
using MiniGameKit.Backend;
using MiniGameKit.Core;
using MiniGameKit.Data;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.Sample
{
    /// <summary>Code-built sample content installed beneath the shared UI root; never creates an application host.</summary>
    public sealed class SampleApp : MonoBehaviour
    {
        private const string BoardId = "score";
        private const string Zone = "all";
        private DataManager dataManager;
        private ObjectPool<FloatingText> floatPool;
        private IRewardedAdService ads;
        private SampleGameSession session;
        private IDisposable scoreSubscription;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private bool stopped;
        private bool saving;
        private bool ranking;
        private bool showingAd;
        private Font font;

        private Text titleLabel;
        private Text scoreLabel;
        private Text statusLabel;
        private Text configLabel;
        private Text boardLabel;
        private RectTransform uiRoot;
        private GameObject floatTemplate;

        public void Initialize(IServiceScope scope)
        {
            session = scope.Resolve<SampleGameSession>();
            dataManager = scope.Resolve<DataManager>();
            ads = scope.Resolve<IRewardedAdService>();
            uiRoot = (RectTransform)transform;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            UnityEngine.Application.targetFrameRate = 60;
            BuildUi();
            SetupFloatPool();
            scoreSubscription = scope.Resolve<IEventBus>().Subscribe<ScoreChangedEvent>(OnScoreChanged);
            ShowConfigSample();
            UpdateScoreLabel();
            SetStatus("就绪 — 点击 TAP 计分！");
        }

        public void Shutdown()
        {
            if (stopped) return;
            stopped = true;
            lifetime.Cancel();
            StopAllCoroutines();
            scoreSubscription?.Dispose();
            scoreSubscription = null;
            floatPool?.Dispose();
            floatPool = null;
            lifetime.Dispose();
        }

        private void OnDestroy() { Shutdown(); }

        private void ShowConfigSample()
        {
            string line1 = "config: (n/a)";
            if (dataManager.TryGetContainer(out ItemCfgs items))
            {
                global::ItemCfg item = items.GetData(20001);
                line1 = "ItemCfg 20001 = " + (item != null ? item.item_name : "?") + "  (共 " + items.Count + " 条)";
            }

            string line2 = string.Empty;
            if (dataManager.TryGetContainer(out ConstCfgs consts))
            {
                global::ConstCfg c = consts.GetData("first_day_reward");
                line2 = "\nConst first_day_reward = " + (c != null ? c.value : "?");
            }

            configLabel.text = line1 + line2;
        }

        // ------------------------------------------------------------------ 玩法交互
        private void OnTap()
        {
            if (stopped) return;
            session.Tap();
            RuntimeAudio.PlayCollect();
            SpawnFloat("+1");
            UpdateScoreLabel();
        }

        private void OnScoreChanged(ScoreChangedEvent evt)
        {
            // 事件总线示例：任何系统都能订阅到分数变化，这里只做日志。
            if (evt.Score % 10 == 0)
            {
                Debug.Log("[Sample] EventBus 收到分数变化: " + evt.Score);
            }
        }

        private async void OnSave()
        {
            if (stopped || saving) return;
            saving = true;
            CancellationToken token = lifetime.Token;
            SetStatus("保存中 ...");
            try
            {
                int version = await session.SaveAsync(token);
                token.ThrowIfCancellationRequested();
                SetStatus("已保存 (version " + version + ")");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { if (!stopped) SetStatus("保存失败（已存本地）: " + ex.Message); }
            finally { saving = false; }
        }

        private async void OnLeaderboard()
        {
            if (stopped || ranking) return;
            ranking = true;
            CancellationToken token = lifetime.Token;
            SetStatus("提交并拉取排行榜 ...");
            try
            {
                RankSubmitResult submit = await session.Backend.SubmitScoreAsync(BoardId, Zone, session.BestScore, session.PlayerName, token);
                RankPage top = await session.Backend.GetTopAsync(BoardId, Zone, 5, token);
                token.ThrowIfCancellationRequested();
                var sb = new System.Text.StringBuilder();
                sb.Append("我的最好: ").Append(submit.BestScore).Append("  名次: ").Append(submit.Rank).Append('\n');
                sb.Append("— Top 5 —\n");
                foreach (RankEntry entry in top.Entries)
                    sb.Append(entry.Rank).Append(". ").Append(string.IsNullOrEmpty(entry.Name) ? entry.AccountId : entry.Name).Append("  ").Append(entry.Score).Append('\n');
                boardLabel.text = sb.ToString();
                SetStatus("排行榜已更新");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { if (!stopped) SetStatus("排行榜失败: " + ex.Message); }
            finally { ranking = false; }
        }

        private async void OnDoubleAd()
        {
            if (stopped || showingAd) return;
            showingAd = true;
            CancellationToken token = lifetime.Token;
            SetStatus("播放激励视频 ...");
            try
            {
                RewardedAdResult result = await ads.ShowRewardedAdAsync(RewardedAdPlacement.DoubleReward, token);
                token.ThrowIfCancellationRequested();
                if (result == RewardedAdResult.Completed)
                {
                    session.DoubleCompletedReward();
                    RuntimeAudio.PlayUpgrade();
                    UpdateScoreLabel();
                    SetStatus("看广告成功，分数翻倍！");
                }
                else SetStatus("广告未完成: " + result);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { if (!stopped) SetStatus("广告失败: " + ex.Message); }
            finally { showingAd = false; }
        }

        private void SetupFloatPool()
        {
            floatTemplate = new GameObject("FloatText", typeof(RectTransform));
            Text t = floatTemplate.AddComponent<Text>();
            t.font = font;
            t.fontSize = 44;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = new Color(1f, 0.86f, 0.3f);
            RectTransform rt = (RectTransform)floatTemplate.transform;
            rt.sizeDelta = new Vector2(120f, 60f);
            floatTemplate.SetActive(false);
            floatTemplate.transform.SetParent(uiRoot, false);

            floatPool = new ObjectPool<FloatingText>(
                () => new FloatingText(Instantiate(floatTemplate, uiRoot)),
                item => { if (item.GameObject != null) Destroy(item.GameObject); }, 128);
            floatPool.Prewarm(4);
        }

        private void SpawnFloat(string text)
        {
            if (!floatPool.TryRent(out FloatingText item)) return;
            GameObject go = item.GameObject;
            go.transform.SetParent(uiRoot, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(UnityEngine.Random.Range(-60f, 60f), 40f);
            Text t = go.GetComponent<Text>();
            t.text = text;
            t.color = new Color(1f, 0.86f, 0.3f, 1f);
            StartCoroutine(FloatAndRelease(item, t, rt));
        }

        private IEnumerator FloatAndRelease(FloatingText item, Text t, RectTransform rt)
        {
            const float duration = 0.6f;
            Vector2 start = rt.anchoredPosition;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float k = Mathf.Clamp01(elapsed / duration);
                rt.anchoredPosition = start + new Vector2(0f, 90f * k);
                Color c = t.color;
                c.a = 1f - k;
                t.color = c;
                yield return null;
            }

            floatPool.TryReturn(item);
        }

        // ------------------------------------------------------------------ 代码 UI
        private void BuildUi()
        {
            titleLabel = CreateText("Title", "MiniGameKit — Tap Sample", 52, new Vector2(0f, 780f), new Vector2(1000f, 90f));
            titleLabel.color = Color.white;

            scoreLabel = CreateText("Score", "Score: 0", 72, new Vector2(0f, 560f), new Vector2(1000f, 120f));
            scoreLabel.color = new Color(1f, 0.86f, 0.3f);

            configLabel = CreateText("Config", "config: loading...", 30, new Vector2(0f, 360f), new Vector2(1000f, 120f));
            configLabel.color = new Color(0.7f, 0.85f, 1f);

            CreateButton("TapButton", "TAP  +1", new Vector2(0f, 120f), new Vector2(520f, 180f), OnTap);
            CreateButton("SaveButton", "SAVE", new Vector2(-280f, -140f), new Vector2(300f, 130f), OnSave);
            CreateButton("BoardButton", "RANK", new Vector2(0f, -140f), new Vector2(300f, 130f), OnLeaderboard);
            CreateButton("AdButton", "x2 (AD)", new Vector2(280f, -140f), new Vector2(300f, 130f), OnDoubleAd);

            boardLabel = CreateText("Board", string.Empty, 28, new Vector2(0f, -460f), new Vector2(1000f, 400f));
            boardLabel.color = new Color(0.85f, 0.9f, 0.95f);
            boardLabel.alignment = TextAnchor.UpperCenter;

            statusLabel = CreateText("Status", string.Empty, 30, new Vector2(0f, -860f), new Vector2(1040f, 80f));
            statusLabel.color = new Color(0.6f, 0.95f, 0.7f);
        }

        private Text CreateText(string name, string content, int size, Vector2 pos, Vector2 sizeDelta)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(uiRoot, false);
            Text t = go.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.text = content;
            RectTransform rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = sizeDelta;
            rt.anchoredPosition = pos;
            return t;
        }

        private Button CreateButton(string name, string label, Vector2 pos, Vector2 sizeDelta, UnityEngine.Events.UnityAction onClick)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(uiRoot, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = sizeDelta;
            rt.anchoredPosition = pos;

            Image img = go.GetComponent<Image>();
            img.color = new Color(0.24f, 0.4f, 0.75f);

            Button btn = go.GetComponent<Button>();
            btn.onClick.AddListener(onClick);

            GameObject labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(go.transform, false);
            Text t = labelGo.AddComponent<Text>();
            t.font = font;
            t.fontSize = 40;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white;
            t.text = label;
            RectTransform lrt = (RectTransform)labelGo.transform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;
            return btn;
        }

        private void UpdateScoreLabel()
        {
            if (scoreLabel != null)
            {
                scoreLabel.text = "Score: " + session.Score + "   (Best: " + session.BestScore + ")";
            }
        }

        private void SetStatus(string message)
        {
            if (statusLabel != null)
            {
                statusLabel.text = message;
            }
        }
    }

    internal sealed class FloatingText : IPoolable
    {
        internal GameObject GameObject { get; }
        internal FloatingText(GameObject gameObject) { GameObject = gameObject; }
        public void OnRent() { GameObject.SetActive(true); }
        public void OnReturn() { if (GameObject != null) GameObject.SetActive(false); }
    }
}
