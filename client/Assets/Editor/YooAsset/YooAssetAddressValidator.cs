using System;
using System.Collections.Generic;
using System.Linq;

namespace MiniGameKit.Editor.YooAsset
{
    /// <summary>Checks exact, case-sensitive package addresses without accessing Unity state.</summary>
    public static class YooAssetAddressValidator
    {
        /// <summary>Rejects duplicates or missing requirements and returns the nonempty address count.</summary>
        public static int Validate(string packageName, IEnumerable<string> collectedAddresses,
            IEnumerable<string> requiredAddresses)
        {
            if (collectedAddresses == null) throw new ArgumentNullException(nameof(collectedAddresses));
            if (requiredAddresses == null) throw new ArgumentNullException(nameof(requiredAddresses));
            var addresses = collectedAddresses.Where(item => !string.IsNullOrEmpty(item)).ToArray();
            var unique = new HashSet<string>(addresses, StringComparer.Ordinal);
            if (unique.Count != addresses.Length)
                throw new InvalidOperationException($"YooAsset package '{packageName}' has duplicate addresses.");
            foreach (string address in requiredAddresses.Distinct(StringComparer.Ordinal))
            {
                if (!unique.Contains(address))
                    throw new InvalidOperationException($"YooAsset package '{packageName}' is missing address '{address}'.");
            }
            return addresses.Length;
        }
    }
}
