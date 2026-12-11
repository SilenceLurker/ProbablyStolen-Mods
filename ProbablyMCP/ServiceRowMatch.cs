using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyMCP
{
    internal static class ServiceRowMatch
    {
        // Native rows have no service ID. Fail closed on translated label
        // collisions, stale costs or UI/model disagreement instead of using order.
        internal static string Find(IEnumerable<(string id, string label, string cost, bool active)> services,
            string label, string cost, bool active)
        {
            if (string.IsNullOrEmpty(label) || string.IsNullOrEmpty(cost)) return null;
            var matches = services.Where(s => !string.IsNullOrEmpty(s.id) &&
                string.Equals(s.label, label, StringComparison.Ordinal) &&
                string.Equals(s.cost, cost, StringComparison.Ordinal) && s.active == active).ToArray();
            return matches.Length == 1 ? matches[0].id : null;
        }
    }
}
