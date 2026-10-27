using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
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
        private static readonly string[] AtlasNames = { "MainUI", "CommonUI", "PauseUI", "Setting", "Block", "BattleUI", "Float", "SettleUI", "Item", "SupplyUI" };
        public static IEnumerable<string> RequiredAddresses => AtlasNames.Select(name => "UI/Sprites/" + name);
        private static DirectorySpriteAtlasRequest[] Requests() => AtlasNames
            .Select(name => new DirectorySpriteAtlasRequest(Root + name, Root + "Sprites/" + name + ".spriteatlas",
                false, false, 4, false, false, true, FilterMode.Bilinear,
                "WebGL", true, 2048, false, path => !path.Contains("/_DuplicateImages/")
                    && path != Root + "BattleUI/下2.png" && path != Root + "BattleUI/背景图.png",
                name == "Block" ? TextureImporterFormat.RGBA32 : TextureImporterFormat.ASTC_4x4,
                name == "Block" ? TextureImporterCompression.Uncompressed : TextureImporterCompression.Compressed))
            .Concat(new[] { new DirectorySpriteAtlasRequest("Assets/Resources/UI/Loading", "Assets/Resources/UI/Loading.spriteatlas",
                false, false, 4, false, false, true, FilterMode.Bilinear, "WebGL", true, 2048, true, path => true,
                TextureImporterFormat.ASTC_4x4, TextureImporterCompression.Compressed) }).ToArray();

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
            var expected = new HashSet<string>(AtlasNames.Select(name => Root + "Sprites/" + name + ".spriteatlas"), StringComparer.Ordinal);
            var actual = new HashSet<string>(AssetDatabase.FindAssets("t:SpriteAtlas", new[] { Root + "Sprites" }).Select(AssetDatabase.GUIDToAssetPath), StringComparer.Ordinal);
            if (!expected.SetEquals(actual)) throw new InvalidOperationException("Rotation atlas files and generation requests disagree.");
            var owners = new Dictionary<string, string>(StringComparer.Ordinal);
            var pixels = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (DirectorySpriteAtlasRequest request in Requests())
            {
                string name = Path.GetFileNameWithoutExtension(request.AtlasPath);
                var atlas = AssetDatabase.LoadAssetAtPath<UnityEngine.U2D.SpriteAtlas>(request.AtlasPath);
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var sprite in UnityEditor.U2D.SpriteAtlasExtensions.GetPackables(atlas))
                {
                    if (!names.Add(sprite.name))
                        throw new InvalidOperationException("Duplicate sprite name in " + atlas.name + ": " + sprite.name);
                    string path = AssetDatabase.GetAssetPath(sprite);
                    if (owners.TryGetValue(path, out string other) && other != name)
                        throw new InvalidOperationException("Sprite is in multiple Rotation atlases: " + path);
                    owners[path] = name;
                    if (name == "CommonUI" && !Regex.IsMatch(sprite.name, @"^(Common_mask|[a-z][a-z0-9]*(_[a-z0-9]+)*)$"))
                        throw new InvalidOperationException("CommonUI sprite must use a semantic name: " + path);
                    ValidateSource(path, pixels);
                }
                if (name == "MainUI")
                    for (int i = 0; i < 10; i++)
                        if (!names.Contains("num_" + i)) throw new InvalidOperationException("MainUI source sprite missing: num_" + i);
            }
        }

        // Decode source PNGs rather than imported/compressed textures. Transparent padding is not unique artwork.
        private static void ValidateSource(string path, Dictionary<string, string> hashes)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(texture, File.ReadAllBytes(path))) throw new InvalidOperationException("Invalid UI texture: " + path);
                var colors = texture.GetPixels32();
                int left = texture.width, right = -1, bottom = texture.height, top = -1;
                for (int y = 0; y < texture.height; y++)
                    for (int x = 0; x < texture.width; x++)
                        if (colors[y * texture.width + x].a != 0)
                        { left = Math.Min(left, x); right = Math.Max(right, x); bottom = Math.Min(bottom, y); top = Math.Max(top, y); }
                if (right < left) throw new InvalidOperationException("Empty UI texture: " + path);
                int width = right - left + 1, height = top - bottom + 1;
                var data = new byte[width * height * 4]; int offset = 0;
                Color32 first = colors[bottom * texture.width + left]; bool solid = true;
                for (int y = bottom; y <= top; y++)
                    for (int x = left; x <= right; x++)
                    {
                        Color32 color = colors[y * texture.width + x];
                        solid &= color.r == first.r && color.g == first.g && color.b == first.b && color.a == first.a;
                        data[offset++] = color.a == 0 ? (byte)0 : color.r;
                        data[offset++] = color.a == 0 ? (byte)0 : color.g;
                        data[offset++] = color.a == 0 ? (byte)0 : color.b;
                        data[offset++] = color.a;
                    }
                bool mask = path == Root + "CommonUI/Common_mask.png";
                if (mask && (!solid || first.r != 255 || first.g != 255 || first.b != 255 || first.a != 255
                    || left != 0 || bottom != 0 || width != texture.width || height != texture.height))
                    throw new InvalidOperationException("Common_mask must be an opaque white rectangle: " + path);
                // Block/sq_line is gameplay outline geometry, not a UI background.
                if (!mask && solid && !path.StartsWith(Root + "Block/", StringComparison.Ordinal))
                    throw new InvalidOperationException("Use Common_mask and Image.color for a solid UI rectangle: " + path);
                using (var sha = SHA256.Create())
                {
                    string hash = width + "x" + height + ":" + Convert.ToBase64String(sha.ComputeHash(data));
                    if (hashes.TryGetValue(hash, out string other)) throw new InvalidOperationException("Duplicate UI artwork: " + other + " and " + path);
                    hashes.Add(hash, path);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }
    }
}
