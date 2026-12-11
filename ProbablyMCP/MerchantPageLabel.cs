using System;
using System.Globalization;

namespace ProbablyMCP
{
    internal static class MerchantPageLabel
    {
        // Stock Pager 0.2.1 renders localized notice + " · " + current/total.
        // Unknown layouts remain unknown; do not invent a one-page inventory.
        internal static (int? current, int? total) Parse(string label)
        {
            if (string.IsNullOrEmpty(label)) return (null, null);
            int separator = label.LastIndexOf(" · ", StringComparison.Ordinal);
            if (separator < 0) return (null, null);
            string[] parts = label.Substring(separator + 3).Split('/');
            if (parts.Length != 2 ||
                !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int current) ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int total) ||
                current < 1 || total < current) return (null, null);
            return (current, total);
        }
    }
}
