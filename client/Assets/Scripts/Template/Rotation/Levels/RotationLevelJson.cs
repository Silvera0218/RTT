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
                if (l.ContainsKey("skyTheme")) level.skyTheme = Integer(l, "skyTheme");
                if (l.ContainsKey("skyTopColor")) level.skyTopColor = String(l, "skyTopColor");
                if (l.ContainsKey("skyBottomColor")) level.skyBottomColor = String(l, "skyBottomColor");
                if (l.ContainsKey("torqueMode")) level.torqueMode = String(l, "torqueMode");
                if (l.ContainsKey("lockTorqueDrops")) level.lockTorqueDrops = Integer(l, "lockTorqueDrops");
                if (l.ContainsKey("deck") && l["deck"] != null) level.deck = ParseDeck(Object(l["deck"], "deck"));
                if (l.ContainsKey("initialBoard")) level.initialBoard = ParseBoardCells(Array(l, "initialBoard"));
                result.levels[i] = level;
                for (int j = 0; j < phases.Count; j++)
                {
                    var p = Object(phases[j], "phase"); var cells = Array(p, "cells");
                    var phase = new RotationPhaseConfig { id = String(p, "id"), name = String(p, "name"), style = String(p, "style"),
                        goal = Integer(p, "goal"), drops = Integer(p, "drops"), cells = new RotationCell[cells.Count] };
                    if (p.ContainsKey("torqueMode")) phase.torqueMode = String(p, "torqueMode");
                    if (p.ContainsKey("lockTorqueDrops")) phase.lockTorqueDrops = Integer(p, "lockTorqueDrops");
                    if (p.ContainsKey("deck") && p["deck"] != null) phase.deck = ParseDeck(Object(p["deck"], "deck"));
                    if (p.ContainsKey("spawnBoard")) phase.spawnBoard = ParseBoardCells(Array(p, "spawnBoard"));
                    level.phases[j] = phase;
                    for (int k = 0; k < cells.Count; k++)
                    {
                        // v5 uses objects; legacy editor drafts may use [x,y]. Validate either without coercion.
                        if (cells[k] is List<object> pair && pair.Count == 2)
                            phase.cells[k] = new RotationCell(IntegerValue(pair[0], "x"), IntegerValue(pair[1], "y"));
                        else { var c = Object(cells[k], "cell"); phase.cells[k] = new RotationCell(Integer(c, "x"), Integer(c, "y")); }
                    }
                    if (p.ContainsKey("mines"))
                    {
                        var mines = Array(p, "mines");
                        phase.mines = new RotationMineCell[mines.Count];
                        for (int k = 0; k < mines.Count; k++)
                        {
                            var m = Object(mines[k], "mine");
                            phase.mines[k] = new RotationMineCell(Integer(m, "x"), Integer(m, "y"), Integer(m, "radius"));
                        }
                    }
                    if (p.ContainsKey("lasers"))
                    {
                        var lasers = Array(p, "lasers");
                        phase.lasers = new RotationLaserCell[lasers.Count];
                        for (int k = 0; k < lasers.Count; k++)
                        {
                            var ls = Object(lasers[k], "laser");
                            string kind = ls.ContainsKey("kind") && ls["kind"] != null ? String(ls, "kind") : "cross";
                            int ice = ls.ContainsKey("ice") ? Integer(ls, "ice") : 0;
                            phase.lasers[k] = new RotationLaserCell(Integer(ls, "x"), Integer(ls, "y"), kind, ice);
                        }
                    }
                }
            }
            return result;
        }

        private static RotationLevelDeckConfig ParseDeck(Dictionary<string, object> dk)
        {
            var deck = new RotationLevelDeckConfig();
            if (dk.ContainsKey("colors"))
            {
                var cols = Array(dk, "colors");
                deck.colors = new string[cols.Count];
                for (int k = 0; k < cols.Count; k++)
                    deck.colors[k] = cols[k] as string ?? throw new FormatException("colors元素必须为字符串");
            }
            if (dk.ContainsKey("excludeShapes"))
            {
                var ex = Array(dk, "excludeShapes");
                deck.excludeShapes = new string[ex.Count];
                for (int k = 0; k < ex.Count; k++)
                    deck.excludeShapes[k] = ex[k] as string ?? throw new FormatException("excludeShapes元素必须为字符串");
            }
            if (dk.ContainsKey("waterPercent")) deck.waterPercent = Integer(dk, "waterPercent");
            if (dk.ContainsKey("cementPercent")) deck.cementPercent = Integer(dk, "cementPercent");
            if (dk.ContainsKey("firstPieceColor") && dk["firstPieceColor"] != null) deck.firstPieceColor = String(dk, "firstPieceColor");
            if (dk.ContainsKey("dotInterval")) deck.dotInterval = Integer(dk, "dotInterval");
            if (dk.ContainsKey("endgameDotThreshold")) deck.endgameDotThreshold = Integer(dk, "endgameDotThreshold");
            return deck;
        }

        private static RotationInitialBoardCell[] ParseBoardCells(List<object> seeded)
        {
            var array = new RotationInitialBoardCell[seeded.Count];
            for (int k = 0; k < seeded.Count; k++)
            {
                var c = Object(seeded[k], "initialBoardCell");
                bool crate = c.ContainsKey("crate") && Bool(c, "crate");
                string color = c.ContainsKey("color") && c["color"] != null ? String(c, "color") : (crate ? "crate" : string.Empty);
                if (color == "crate") crate = true;
                int ice = c.ContainsKey("ice") ? Integer(c, "ice") : 0;
                array[k] = new RotationInitialBoardCell(Integer(c, "x"), Integer(c, "y"), crate ? "crate" : color, crate, ice);
            }
            return array;
        }

        public static string Serialize(RotationLevelDocument doc)
        {
            RotationLevelValidator.Validate(doc).ThrowIfInvalid();
            return SerializeDraft(doc);
        }

        /// <summary>Save compatibility depends on gameplay configuration; custom background colors are visual only.</summary>
        public static string SerializeForGameplay(RotationLevelDocument doc)
        {
            RotationLevelValidator.Validate(doc).ThrowIfInvalid();
            return SerializeDraft(doc, false);
        }

        /// <summary>Deterministic serializer omitting default optional fields without full validation (used for editor drafts/dirty checks).</summary>
        public static string SerializeDraft(RotationLevelDocument doc)
            => SerializeDraft(doc, true);

        private static string SerializeDraft(RotationLevelDocument doc, bool includeSkyColors)
        {
            if (doc == null) return "{\n}\n";
            // Deterministic serializer matching Unity JsonUtility.ToJson(doc, true) + "\n" byte-for-byte
            // for legacy documents, while omitting default-valued optional fields so historical hashes remain invariant.
            var sb = new StringBuilder(16384);
            sb.Append("{\n");
            sb.Append("    \"version\": ").Append(doc.version.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"levels\": ");
            if (doc.levels == null || doc.levels.Length == 0) { sb.Append("[]\n}\n"); return sb.ToString(); }
            sb.Append("[\n");
            for (int i = 0; i < doc.levels.Length; i++)
            {
                var lv = doc.levels[i] ?? new RotationLevelConfig();
                sb.Append("        {\n");
                AppendStringField(sb, 12, "id", lv.id ?? string.Empty, true);
                AppendStringField(sb, 12, "name", lv.name ?? string.Empty, true);
                AppendStringField(sb, 12, "axisShape", lv.axisShape ?? RotationAxisGeometry.Point, true);
                AppendCellsField(sb, 12, "axisCells", lv.axisCells, true);
                if (lv.skyTheme != 0) AppendIntField(sb, 12, "skyTheme", lv.skyTheme, true);
                if (includeSkyColors && lv.HasCustomSkyColors)
                {
                    AppendStringField(sb, 12, "skyTopColor", lv.skyTopColor ?? string.Empty, true);
                    AppendStringField(sb, 12, "skyBottomColor", lv.skyBottomColor ?? string.Empty, true);
                }
                if (!string.IsNullOrEmpty(lv.torqueMode) && lv.torqueMode != "normal") AppendStringField(sb, 12, "torqueMode", lv.torqueMode, true);
                if (lv.lockTorqueDrops > 0) AppendIntField(sb, 12, "lockTorqueDrops", lv.lockTorqueDrops, true);
                if (lv.HasCustomDeck) AppendDeckField(sb, 12, lv.deck, true);
                if (lv.initialBoard != null && lv.initialBoard.Length > 0) AppendBoardField(sb, 12, "initialBoard", lv.initialBoard, true);
                Indent(sb, 12); sb.Append("\"phases\": ");
                if (lv.phases == null || lv.phases.Length == 0) sb.Append("[]\n");
                else
                {
                    sb.Append("[\n");
                    for (int j = 0; j < lv.phases.Length; j++)
                    {
                        var p = lv.phases[j] ?? new RotationPhaseConfig();
                        Indent(sb, 16); sb.Append("{\n");
                        var pf = new List<Action<bool>>
                        {
                            c => AppendStringField(sb, 20, "id", p.id ?? string.Empty, c),
                            c => AppendStringField(sb, 20, "name", p.name ?? string.Empty, c),
                            c => AppendStringField(sb, 20, "style", p.style ?? "geometry", c),
                            c => AppendIntField(sb, 20, "goal", p.goal, c),
                            c => AppendIntField(sb, 20, "drops", p.drops, c),
                        };
                        if (!string.IsNullOrEmpty(p.torqueMode) && p.torqueMode != "normal")
                            pf.Add(c => AppendStringField(sb, 20, "torqueMode", p.torqueMode, c));
                        if (p.lockTorqueDrops > 0)
                            pf.Add(c => AppendIntField(sb, 20, "lockTorqueDrops", p.lockTorqueDrops, c));
                        if (p.HasCustomDeck)
                            pf.Add(c => AppendDeckField(sb, 20, p.deck, c));
                        if (p.spawnBoard != null && p.spawnBoard.Length > 0)
                            pf.Add(c => AppendBoardField(sb, 20, "spawnBoard", p.spawnBoard, c));
                        pf.Add(c => AppendCellsField(sb, 20, "cells", p.cells, c));
                        if (p.mines != null && p.mines.Length > 0)
                            pf.Add(c => AppendMinesField(sb, 20, p.mines, c));
                        if (p.lasers != null && p.lasers.Length > 0)
                            pf.Add(c => AppendLasersField(sb, 20, p.lasers, c));
                        for (int k = 0; k < pf.Count; k++) pf[k](k + 1 < pf.Count);
                        Indent(sb, 16); sb.Append(j + 1 < lv.phases.Length ? "},\n" : "}\n");
                    }
                    Indent(sb, 12); sb.Append("]\n");
                }
                sb.Append(i + 1 < doc.levels.Length ? "        },\n" : "        }\n");
            }
            sb.Append("    ]\n}\n");
            return sb.ToString();
        }

        private static void Indent(StringBuilder sb, int spaces) { for (int i = 0; i < spaces; i++) sb.Append(' '); }
        private static void AppendJsonString(StringBuilder sb, string value)
        {
            sb.Append('"');
            if (value != null)
            {
                for (int i = 0; i < value.Length; i++)
                {
                    char c = value[i];
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\b': sb.Append("\\b"); break;
                        case '\f': sb.Append("\\f"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            else sb.Append(c);
                            break;
                    }
                }
            }
            sb.Append('"');
        }
        private static void AppendStringField(StringBuilder sb, int spaces, string name, string value, bool comma)
        { Indent(sb, spaces); AppendJsonString(sb, name); sb.Append(": "); AppendJsonString(sb, value); sb.Append(comma ? ",\n" : "\n"); }
        private static void AppendIntField(StringBuilder sb, int spaces, string name, int value, bool comma)
        { Indent(sb, spaces); AppendJsonString(sb, name); sb.Append(": ").Append(value.ToString(CultureInfo.InvariantCulture)).Append(comma ? ",\n" : "\n"); }
        private static void AppendBoolField(StringBuilder sb, int spaces, string name, bool value, bool comma)
        { Indent(sb, spaces); AppendJsonString(sb, name); sb.Append(value ? ": true" : ": false").Append(comma ? ",\n" : "\n"); }
        private static void AppendStringArrayField(StringBuilder sb, int spaces, string name, string[] values, bool comma)
        {
            Indent(sb, spaces); AppendJsonString(sb, name); sb.Append(": ");
            if (values == null || values.Length == 0) { sb.Append(comma ? "[],\n" : "[]\n"); return; }
            sb.Append("[\n");
            for (int i = 0; i < values.Length; i++)
            { Indent(sb, spaces + 4); AppendJsonString(sb, values[i]); sb.Append(i + 1 < values.Length ? ",\n" : "\n"); }
            Indent(sb, spaces); sb.Append(comma ? "],\n" : "]\n");
        }
        private static void AppendCellsField(StringBuilder sb, int spaces, string name, RotationCell[] cells, bool comma)
        {
            Indent(sb, spaces); AppendJsonString(sb, name); sb.Append(": ");
            if (cells == null || cells.Length == 0) { sb.Append(comma ? "[],\n" : "[]\n"); return; }
            sb.Append("[\n");
            for (int i = 0; i < cells.Length; i++)
            {
                Indent(sb, spaces + 4); sb.Append("{\n");
                AppendIntField(sb, spaces + 8, "x", cells[i].x, true);
                AppendIntField(sb, spaces + 8, "y", cells[i].y, false);
                Indent(sb, spaces + 4); sb.Append(i + 1 < cells.Length ? "},\n" : "}\n");
            }
            Indent(sb, spaces); sb.Append(comma ? "],\n" : "]\n");
        }
        private static void AppendDeckField(StringBuilder sb, int spaces, RotationLevelDeckConfig deck, bool comma)
        {
            Indent(sb, spaces); sb.Append("\"deck\": {\n");
            var fields = new List<Action<bool>>();
            if (deck.colors != null && deck.colors.Length > 0) fields.Add(c => AppendStringArrayField(sb, spaces + 4, "colors", deck.colors, c));
            if (deck.excludeShapes != null && deck.excludeShapes.Length > 0) fields.Add(c => AppendStringArrayField(sb, spaces + 4, "excludeShapes", deck.excludeShapes, c));
            if (deck.waterPercent >= 0) fields.Add(c => AppendIntField(sb, spaces + 4, "waterPercent", deck.waterPercent, c));
            if (deck.cementPercent >= 0) fields.Add(c => AppendIntField(sb, spaces + 4, "cementPercent", deck.cementPercent, c));
            if (!string.IsNullOrEmpty(deck.firstPieceColor)) fields.Add(c => AppendStringField(sb, spaces + 4, "firstPieceColor", deck.firstPieceColor, c));
            if (deck.dotInterval > 0) fields.Add(c => AppendIntField(sb, spaces + 4, "dotInterval", deck.dotInterval, c));
            if (deck.endgameDotThreshold > 0) fields.Add(c => AppendIntField(sb, spaces + 4, "endgameDotThreshold", deck.endgameDotThreshold, c));
            for (int i = 0; i < fields.Count; i++) fields[i](i + 1 < fields.Count);
            Indent(sb, spaces); sb.Append(comma ? "},\n" : "}\n");
        }
        private static void AppendBoardField(StringBuilder sb, int spaces, string fieldName, RotationInitialBoardCell[] cells, bool comma)
        {
            Indent(sb, spaces); AppendJsonString(sb, fieldName); sb.Append(": [\n");
            for (int i = 0; i < cells.Length; i++)
            {
                var cell = cells[i];
                bool hasIce = cell.ice > 0;
                Indent(sb, spaces + 4); sb.Append("{\n");
                AppendIntField(sb, spaces + 8, "x", cell.x, true);
                AppendIntField(sb, spaces + 8, "y", cell.y, true);
                AppendStringField(sb, spaces + 8, "color", cell.crate ? "crate" : (cell.color ?? string.Empty), cell.crate || hasIce);
                if (cell.crate) AppendBoolField(sb, spaces + 8, "crate", true, hasIce);
                if (hasIce) AppendIntField(sb, spaces + 8, "ice", cell.ice, false);
                Indent(sb, spaces + 4); sb.Append(i + 1 < cells.Length ? "},\n" : "}\n");
            }
            Indent(sb, spaces); sb.Append(comma ? "],\n" : "]\n");
        }
        private static void AppendMinesField(StringBuilder sb, int spaces, RotationMineCell[] mines, bool comma)
        {
            Indent(sb, spaces); sb.Append("\"mines\": [\n");
            for (int i = 0; i < mines.Length; i++)
            {
                Indent(sb, spaces + 4); sb.Append("{\n");
                AppendIntField(sb, spaces + 8, "x", mines[i].x, true);
                AppendIntField(sb, spaces + 8, "y", mines[i].y, true);
                AppendIntField(sb, spaces + 8, "radius", mines[i].radius, false);
                Indent(sb, spaces + 4); sb.Append(i + 1 < mines.Length ? "},\n" : "}\n");
            }
            Indent(sb, spaces); sb.Append(comma ? "],\n" : "]\n");
        }
        private static void AppendLasersField(StringBuilder sb, int spaces, RotationLaserCell[] lasers, bool comma)
        {
            Indent(sb, spaces); sb.Append("\"lasers\": [\n");
            for (int i = 0; i < lasers.Length; i++)
            {
                var ls = lasers[i];
                bool hasIce = ls.ice > 0;
                Indent(sb, spaces + 4); sb.Append("{\n");
                AppendIntField(sb, spaces + 8, "x", ls.x, true);
                AppendIntField(sb, spaces + 8, "y", ls.y, true);
                AppendStringField(sb, spaces + 8, "kind", ls.kind ?? "cross", hasIce);
                if (hasIce) AppendIntField(sb, spaces + 8, "ice", ls.ice, false);
                Indent(sb, spaces + 4); sb.Append(i + 1 < lasers.Length ? "},\n" : "}\n");
            }
            Indent(sb, spaces); sb.Append(comma ? "],\n" : "]\n");
        }

        private static Dictionary<string, object> Object(object value, string name) => value as Dictionary<string, object> ?? throw new FormatException(name + "必须为对象");
        private static object Get(Dictionary<string, object> obj, string name) => obj.TryGetValue(name, out var v) ? v : throw new FormatException("缺少字段：" + name);
        private static List<object> Array(Dictionary<string, object> obj, string name) => Get(obj, name) as List<object> ?? throw new FormatException(name + "必须为数组");
        private static string String(Dictionary<string, object> obj, string name) => Get(obj, name) as string ?? throw new FormatException(name + "必须为字符串");
        private static bool Bool(Dictionary<string, object> obj, string name) => Get(obj, name) is bool b ? b : throw new FormatException(name + "必须为布尔值");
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
