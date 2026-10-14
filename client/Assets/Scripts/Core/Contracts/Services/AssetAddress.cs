using System;

namespace MiniGameKit.Core
{
    public static class AssetAddress
    {
        public static string Validate(string address)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                throw new ArgumentException("Asset address is required.", nameof(address));
            }

            if (address[0] == '/' || address[address.Length - 1] == '/'
                || address.Contains("\\") || address.Contains("//") || address.Contains(".."))
            {
                throw new ArgumentException("Asset address must be a normalized relative path: " + address, nameof(address));
            }

            for (int i = 0; i < address.Length; i++)
            {
                char value = address[i];
                if (value < 0x21 || value > 0x7e)
                {
                    throw new ArgumentException("Asset address must use printable ASCII characters: " + address, nameof(address));
                }
            }

            int finalSlash = address.LastIndexOf('/');
            int finalDot = address.LastIndexOf('.');
            if (finalDot > finalSlash)
            {
                throw new ArgumentException("Asset address must not include a file extension: " + address, nameof(address));
            }

            return address;
        }
    }
}
