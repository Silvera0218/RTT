namespace AiPsd.PrefabTool.Editor
{
    internal sealed class PsdPrefabGenerationOptions
    {
        public const string DefaultOutputFolder = "Assets/Asset/View";
        public const string DefaultSpriteRootFolder = "Assets";

        public string outputFolder = DefaultOutputFolder;
        public string prefabName = string.Empty;
        public string spriteRootFolder = DefaultSpriteRootFolder;
        public bool generateUnknownAsContainer = true;
    }
}
