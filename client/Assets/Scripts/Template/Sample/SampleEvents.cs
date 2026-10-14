namespace MiniGameKit.Sample
{
    /// <summary>示例事件：分数变化。演示 <see cref="MiniGameKit.Core.EventBus"/> 的用法。</summary>
    public struct ScoreChangedEvent
    {
        public int Score;
        public int BestScore;
    }

    /// <summary>示例存档结构。经后端 game_data(JSON) 与本地 PlayerPrefs 双写。</summary>
    [System.Serializable]
    public sealed class SampleSave
    {
        public int score;
        public int bestScore;
    }
}
