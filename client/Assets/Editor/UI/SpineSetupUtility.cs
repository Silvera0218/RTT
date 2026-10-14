using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace MiniGameKit.Editor.UI
{
    /// <summary>Pure file helpers. Version replacement is a header patch, not a format conversion.</summary>
    internal static class SpineSetupUtility
    {
        private const string OldVersion = "3.8.75";
        private const string NewVersion = "3.8.99";
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static readonly Regex JsonTokens = new Regex(
            "\"(?:\\\\.|[^\"\\\\])*\"|[{}\\[\\]:,]", RegexOptions.CultureInvariant);

        /// <summary>Returns a patched copy, or null when the header is not exactly 3.8.75.</summary>
        internal static byte[] PatchVersion(byte[] source, bool binary)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            int start;
            if (binary)
            {
                int position = 0;
                ReadBinaryString(source, ref position, out _); // Hash length is variable.
                string version = ReadBinaryString(source, ref position, out start);
                if (string.IsNullOrEmpty(version)) throw new InvalidDataException("骨骼版本字段为空。");
                if (version != OldVersion) return null;
                if (position + 16 > source.Length) throw new InvalidDataException("骨骼文件头不完整。");
            }
            else
            {
                string json = StrictUtf8.GetString(source);
                MatchCollection tokens = JsonTokens.Matches(json);
                int depth = 0;
                int skeletonDepth = -1;
                int versionIndex = -1;
                for (int i = 0; i < tokens.Count; i++)
                {
                    string token = tokens[i].Value;
                    if (depth == 1 && token == "\"skeleton\"" && i + 2 < tokens.Count
                        && tokens[i + 1].Value == ":" && tokens[i + 2].Value == "{")
                    {
                        skeletonDepth = 2;
                    }
                    if (depth == skeletonDepth && token == "\"spine\"" && i + 2 < tokens.Count
                        && tokens[i + 1].Value == ":")
                    {
                        if (versionIndex >= 0) throw new InvalidDataException("重复的 skeleton.spine 字段。");
                        versionIndex = i + 2;
                    }
                    if (token == "{" || token == "[") depth++;
                    if (token == "}" || token == "]")
                    {
                        if (depth == skeletonDepth) skeletonDepth = -1;
                        depth--;
                    }
                }
                if (depth != 0) throw new InvalidDataException("JSON 括号不完整。");
                if (versionIndex < 0 || tokens[versionIndex].Value != "\"" + OldVersion + "\"") return null;
                start = StrictUtf8.GetByteCount(json.Substring(0, tokens[versionIndex].Index + 1));
            }

            byte[] result = (byte[])source.Clone();
            byte[] replacement = Encoding.ASCII.GetBytes(NewVersion);
            Buffer.BlockCopy(replacement, 0, result, start, replacement.Length);
            return result;
        }

        private static string ReadBinaryString(byte[] data, ref int position, out int start)
        {
            uint length = 0;
            int shift = 0;
            while (true)
            {
                if (position >= data.Length || shift > 28) throw new InvalidDataException("损坏的 Spine 字符串长度。");
                byte value = data[position++];
                if (shift == 28 && (value & 0xF8) != 0) throw new InvalidDataException("Spine 字符串长度溢出。");
                length |= (uint)(value & 127) << shift;
                if ((value & 128) == 0) break;
                shift += 7;
            }
            start = position;
            if (length == 0) return null;
            if (length - 1 > data.Length - position) throw new InvalidDataException("Spine 字符串被截断。");
            string result = StrictUtf8.GetString(data, position, (int)length - 1);
            position += (int)length - 1;
            return result;
        }

        /// <summary>Reads page names from the blank-line-delimited Spine 3.8 atlas format.</summary>
        internal static List<string> ReadAtlasPages(string text)
        {
            var pages = new List<string>();
            using (var reader = new StringReader(text))
            {
                bool pageStart = true;
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    line = line.Trim().TrimStart('\uFEFF');
                    if (line.Length == 0) { pageStart = true; continue; }
                    if (!pageStart) continue;
                    string header = reader.ReadLine();
                    if (header == null || !(header.TrimStart().StartsWith("size:", StringComparison.Ordinal)
                        || header.TrimStart().StartsWith("format:", StringComparison.Ordinal)))
                        throw new InvalidDataException("无法识别 Spine 3.8 图集页：" + line);
                    pages.Add(line);
                    pageStart = false;
                }
            }
            if (pages.Count == 0) throw new InvalidDataException("图集没有贴图页。");
            return pages;
        }

        /// <summary>Rejects traversal, paths outside the selection and linked files/directories.</summary>
        internal static string ResolveWithinFolder(string folder, string relativePath)
        {
            if (Path.IsPathRooted(relativePath)) throw new InvalidDataException("禁止绝对资源路径：" + relativePath);
            string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string target = Path.GetFullPath(Path.Combine(root, relativePath));
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("资源路径超出选中文件夹：" + relativePath);
            for (string current = target; current != null; current = Path.GetDirectoryName(current))
            {
                if ((File.Exists(current) || Directory.Exists(current))
                    && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("不处理链接路径：" + current);
            }
            return target;
        }
    }
}
