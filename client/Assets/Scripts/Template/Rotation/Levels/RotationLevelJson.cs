using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Rotation.Levels
{
    /// <summary>Strict numbers are intentional: JsonUtility alone can coerce fractional coordinates into integers.</summary>
    public static class RotationLevelJson
    {
        public static RotationLevelDocument Parse(string text, bool allowJavascriptWrapper = false)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new FormatException("关卡文件为空");
            text = text.Trim().TrimStart('\uFEFF');
            if (allowJavascriptWrapper && !text.StartsWith("{", StringComparison.Ordinal))
            {
                var match = Regex.Match(text, @"\A\s*(?:/\*[^*]*\*+(?:[^/*][^*]*\*+)*/\s*)?globalThis\.ROTATION_LITE_LEVEL_DATA\s*=\s*(\{[\s\S]*\})\s*;?\s*\z");
                if (!match.Success) throw new FormatException("仅支持JSON或ROTATION_LITE_LEVEL_DATA固定赋值文件");
                text = match.Groups[1].Value;
            }
            var root = Object(new Reader(text).ReadDocument(), "root");
            var levels = Array(root, "levels");
            var result = new RotationLevelDocument { version = Integer(root, "version"), levels = new RotationLevelConfig[levels.Count] };
            for (int i = 0; i < levels.Count; i++)
            {
                var l = Object(levels[i], "level"); var phases = Array(l, "phases");
                var level = new RotationLevelConfig { id = String(l, "id"), name = String(l, "name"), phases = new RotationPhaseConfig[phases.Count] };
                level.axisShape = l.ContainsKey("axisShape") ? String(l, "axisShape") : RotationAxisGeometry.Point;
                if (l.ContainsKey("axisCells"))
                {
                    var axisCells = Array(l, "axisCells");
                    level.axisCells = new RotationCell[axisCells.Count];
                    for (int k = 0; k < axisCells.Count; k++)
                    {
                        var c = Object(axisCells[k], "axisCell");
                        level.axisCells[k] = new RotationCell(Integer(c, "x"), Integer(c, "y"));
                    }
                }
                result.levels[i] = level;
                for (int j = 0; j < phases.Count; j++)
                {
                    var p = Object(phases[j], "phase"); var cells = Array(p, "cells");
                    var phase = new RotationPhaseConfig { id = String(p, "id"), name = String(p, "name"), style = String(p, "style"),
                        goal = Integer(p, "goal"), drops = Integer(p, "drops"), cells = new RotationCell[cells.Count] };
                    level.phases[j] = phase;
                    for (int k = 0; k < cells.Count; k++)
                    {
                        // v5 uses objects; legacy editor drafts may use [x,y]. Validate either without coercion.
                        if (cells[k] is List<object> pair && pair.Count == 2)
                            phase.cells[k] = new RotationCell(IntegerValue(pair[0], "x"), IntegerValue(pair[1], "y"));
                        else { var c = Object(cells[k], "cell"); phase.cells[k] = new RotationCell(Integer(c, "x"), Integer(c, "y")); }
                    }
                }
            }
            return result;
        }

        public static string Serialize(RotationLevelDocument doc)
        {
            RotationLevelValidator.Validate(doc).ThrowIfInvalid();
            return JsonUtility.ToJson(doc, true) + "\n";
        }

        private static Dictionary<string, object> Object(object value, string name) => value as Dictionary<string, object> ?? throw new FormatException(name + "必须为对象");
        private static object Get(Dictionary<string, object> obj, string name) => obj.TryGetValue(name, out var v) ? v : throw new FormatException("缺少字段：" + name);
        private static List<object> Array(Dictionary<string, object> obj, string name) => Get(obj, name) as List<object> ?? throw new FormatException(name + "必须为数组");
        private static string String(Dictionary<string, object> obj, string name) => Get(obj, name) as string ?? throw new FormatException(name + "必须为字符串");
        private static int Integer(Dictionary<string, object> obj, string name) => IntegerValue(Get(obj, name), name);
        private static int IntegerValue(object value, string name)
        {
            if (!(value is double n) || n < int.MinValue || n > int.MaxValue || Math.Truncate(n) != n) throw new FormatException(name + "必须为整数");
            return (int)n;
        }

        private sealed class Reader
        {
            private readonly string text;
            private int pos;
            public Reader(string text) { this.text = text; }
            public object ReadDocument() { var value = Value(0); Space(); if (pos != text.Length) Fail(); return value; }
            private void Space() { while (pos < text.Length && (text[pos] == ' ' || text[pos] == '\t' || text[pos] == '\r' || text[pos] == '\n')) pos++; }
            private void Fail() => throw new FormatException("JSON格式无效，字符位置：" + pos);
            private bool Take(char c) { Space(); if (pos < text.Length && text[pos] == c) { pos++; return true; } return false; }
            private object Value(int depth)
            {
                if (depth > 64) throw new FormatException("JSON嵌套过深");
                Space(); if (pos >= text.Length) { Fail(); return null; }
                if (text[pos] == '"') return Quoted();
                if (Take('{'))
                {
                    var obj = new Dictionary<string, object>(StringComparer.Ordinal);
                    if (Take('}')) return obj;
                    do
                    {
                        Space(); if (pos >= text.Length || text[pos] != '"') Fail();
                        string key = Quoted(); if (!Take(':') || obj.ContainsKey(key)) Fail();
                        obj.Add(key, Value(depth + 1));
                        if (Take('}')) return obj;
                    } while (Take(','));
                    Fail();
                }
                if (Take('['))
                {
                    var array = new List<object>(); if (Take(']')) return array;
                    do { array.Add(Value(depth + 1)); if (Take(']')) return array; } while (Take(','));
                    Fail();
                }
                foreach (var literal in new[] { "true", "false", "null" })
                    if (pos + literal.Length <= text.Length && string.CompareOrdinal(text, pos, literal, 0, literal.Length) == 0)
                    { pos += literal.Length; return literal == "null" ? null : (object)(literal == "true"); }
                int start = pos;
                if (pos < text.Length && text[pos] == '-') pos++;
                if (pos < text.Length && text[pos] == '0') pos++;
                else { if (!Digit()) Fail(); while (Digit()) pos++; }
                if (pos < text.Length && text[pos] == '.') { pos++; if (!Digit()) Fail(); while (Digit()) pos++; }
                if (pos < text.Length && (text[pos] == 'e' || text[pos] == 'E'))
                { pos++; if (pos < text.Length && (text[pos] == '+' || text[pos] == '-')) pos++; if (!Digit()) Fail(); while (Digit()) pos++; }
                if (!double.TryParse(text.Substring(start, pos - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || double.IsInfinity(number) || double.IsNaN(number)) Fail();
                return number;
            }
            private bool Digit() => pos < text.Length && text[pos] >= '0' && text[pos] <= '9';
            private string Quoted()
            {
                pos++; var b = new StringBuilder();
                while (pos < text.Length)
                {
                    char c = text[pos++]; if (c == '"') return b.ToString();
                    if (c < 32) Fail();
                    if (c != '\\') { b.Append(c); continue; }
                    if (pos >= text.Length) Fail();
                    c = text[pos++];
                    switch (c)
                    {
                        case '"': case '\\': case '/': b.Append(c); break;
                        case 'b': b.Append('\b'); break; case 'f': b.Append('\f'); break;
                        case 'n': b.Append('\n'); break; case 'r': b.Append('\r'); break; case 't': b.Append('\t'); break;
                        case 'u':
                            if (pos + 4 > text.Length || !ushort.TryParse(text.Substring(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort code)) { Fail(); return null; }
                            b.Append((char)code); pos += 4; break;
                        default: Fail(); break;
                    }
                }
                Fail(); return null;
            }
        }
    }
}
