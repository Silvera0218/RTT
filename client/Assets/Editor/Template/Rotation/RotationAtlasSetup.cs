using System;
using System.Collections.Generic;
using System.Linq;
using MiniGameKit.Editor.UI;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace MiniGameKit.Template.Editor
{
    public static class RotationAtlasSetup
    {
        private const string Root = "Assets/YooAssets/DefaultPackage/UI/";
        private static DirectorySpriteAtlasRequest[] Requests() => new[] { "Loading", "MainUI", "Popup", "Block", "BattleUI", "SettleUI" }
            .Select(name => new DirectorySpriteAtlasRequest(Root + name, Root + "Sprites/" + name + ".spriteatlas",
                false, false, 4, false, false, true, FilterMode.Bilinear,
                "WebGL", true, 2048, false, path => !path.Contains("/_DuplicateImages/"))).ToArray();

        [MenuItem("MiniGameKit/Rotation/Rebuild UI Atlases")]
        public static void Rebuild()
        {
            DirectorySpriteAtlasService.Rebuild(Requests());
            AssetDatabase.SaveAssets();
        }

        [MenuItem("MiniGameKit/Rotation/Prepare UI Atlases")]
        public static void PrepareForEditor()
        {
            Validate();
            Debug.Log("Rotation UI atlas source/settings validation passed. Packed textures must be verified in the resource build.");
        }

        public static void Validate()
        {
            if (EditorSettings.spritePackerMode == SpritePackerMode.Disabled)
                throw new InvalidOperationException("Enable Sprite Atlas V1 - Enabled For Builds before building UI resources.");
            DirectorySpriteAtlasService.ValidateGeneratedAtlases(Requests());
            var owners = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string name in new[] { "Loading", "MainUI", "Popup", "Block", "BattleUI", "SettleUI" })
            {
                var atlas = AssetDatabase.LoadAssetAtPath<UnityEngine.U2D.SpriteAtlas>(Root + "Sprites/" + name + ".spriteatlas");
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var sprite in UnityEditor.U2D.SpriteAtlasExtensions.GetPackables(atlas))
                {
                    if (!names.Add(sprite.name))
                        throw new InvalidOperationException("Duplicate sprite name in " + atlas.name + ": " + sprite.name);
                    string path = AssetDatabase.GetAssetPath(sprite);
                    if (owners.TryGetValue(path, out string other) && other != name)
                        throw new InvalidOperationException("Sprite is in multiple Rotation atlases: " + path);
                    owners[path] = name;
                }
                if (name == "MainUI")
                    for (int i = 0; i < 10; i++)
                        if (!names.Contains("num_" + i)) throw new InvalidOperationException("MainUI source sprite missing: num_" + i);
            }
        }
    }
}
