using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MiniGameKit.Core;
using UnityEngine;

namespace Rotation
{
    [Serializable]
    internal sealed class RotationChallengeCounters
    {
        [Serializable] internal sealed class Component
        {
            public string device;
            public int main, tutorial;
        }

        public int mainBase, tutorialBase;
        public Component[] components;

        internal int Main => Total(false);
        internal int Tutorial => Total(true);
        private int Total(bool tutorial)
        {
            long value = tutorial ? tutorialBase : mainBase;
            foreach (var c in components) value += tutorial ? c.tutorial : c.main;
            return (int)Math.Min(int.MaxValue, value);
        }

        internal void Validate()
        {
            if (mainBase < 0 || tutorialBase < 0 || components == null)
                throw new FormatException("Invalid cloud challenge counters.");
            var ids = new HashSet<string>();
            foreach (var c in components)
                if (c == null || !Guid.TryParseExact(c.device, "N", out _) || !ids.Add(c.device)
                    || c.main < 0 || c.tutorial < 0)
                    throw new FormatException("Invalid cloud challenge counter component.");
        }

        internal static int Number(string value)
        {
            if (string.IsNullOrEmpty(value)) return 0;
            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int result))
                throw new FormatException("Invalid saved progress number.");
            return result;
        }

        internal static RotationChallengeCounters Legacy(string main, string tutorial) => new RotationChallengeCounters
        { mainBase = Number(main), tutorialBase = Number(tutorial), components = Array.Empty<Component>() };

        // Historic totals have no event provenance. The server's historic base wins;
        // new challenges are component-wise maxima, never a sum of two aggregate totals.
        internal static RotationChallengeCounters Merge(RotationChallengeCounters local, RotationChallengeCounters remote)
        {
            local.Validate(); remote.Validate();
            var byDevice = new Dictionary<string, Component>();
            foreach (var c in remote.components.Concat(local.components))
            {
                if (!byDevice.TryGetValue(c.device, out var value))
                    byDevice[c.device] = value = new Component { device = c.device };
                value.main = Math.Max(value.main, c.main);
                value.tutorial = Math.Max(value.tutorial, c.tutorial);
            }
            return new RotationChallengeCounters { mainBase = remote.mainBase, tutorialBase = remote.tutorialBase,
                components = byDevice.Values.OrderBy(c => c.device, StringComparer.Ordinal).ToArray() };
        }

        internal static string Root(string accountSavePrefix) => accountSavePrefix + ".Rotation.1003.Battle.v1.";
        private static string StateKey(string root) => root + "CloudCountersV1";
        private static string PendingKey(string root) => root + "CloudCountersPendingV1";

        internal static void Recover(IStringStore store, string root)
        {
            string pending = store.GetString(PendingKey(root));
            if (string.IsNullOrEmpty(pending)) return;
            var value = JsonUtility.FromJson<RotationChallengeCounters>(pending);
            if (value == null) throw new FormatException("Invalid pending challenge counters.");
            value.Validate(); WriteFields(store, root, value); store.Save();
            store.SetString(PendingKey(root), string.Empty); store.Save();
        }

        internal static RotationChallengeCounters Read(IStringStore store, string root)
        {
            Recover(store, root);
            string raw = store.GetString(StateKey(root));
            var result = string.IsNullOrEmpty(raw)
                ? Legacy(store.GetString(root + "TotalChallenges"), store.GetString(root + "TutorialV1.TotalChallenges"))
                : JsonUtility.FromJson<RotationChallengeCounters>(raw);
            if (result == null) throw new FormatException("Invalid local challenge counters.");
            result.Validate(); return result;
        }

        // Called inside a cloud restore journal, or inside the counter journal below.
        internal static void WriteFields(IStringStore store, string root, RotationChallengeCounters value)
        {
            value.Validate();
            store.SetString(StateKey(root), JsonUtility.ToJson(value));
            store.SetString(root + "TotalChallenges", value.Main.ToString(CultureInfo.InvariantCulture));
            store.SetString(root + "TutorialV1.TotalChallenges", value.Tutorial.ToString(CultureInfo.InvariantCulture));
        }

        internal static int Increment(IStringStore store, string root, bool tutorial)
        {
            var value = Read(store, root);
            if ((tutorial ? value.Tutorial : value.Main) == int.MaxValue)
                throw new OverflowException("Challenge count limit reached.");
            string actorKey = root + "CloudCounterDeviceV1";
            string actor = store.GetString(actorKey);
            if (string.IsNullOrEmpty(actor))
            {
                actor = Guid.NewGuid().ToString("N");
                store.SetString(actorKey, actor); store.Save();
            }
            var component = value.components.FirstOrDefault(c => c.device == actor);
            if (component == null)
            {
                component = new Component { device = actor };
                value.components = value.components.Concat(new[] { component }).ToArray();
            }
            if (tutorial) component.tutorial = checked(component.tutorial + 1);
            else component.main = checked(component.main + 1);
            value.components = value.components.OrderBy(c => c.device, StringComparer.Ordinal).ToArray();
            store.SetString(PendingKey(root), JsonUtility.ToJson(value)); store.Save();
            Recover(store, root);
            return tutorial ? value.Tutorial : value.Main;
        }
    }
}
