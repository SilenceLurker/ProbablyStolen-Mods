using System;

namespace ProbablyMCP
{
    // A decision must refer to the exact observation that was read. Single use,
    // including callbacks that throw after partially changing game state.
    internal sealed class ObservationGate
    {
        private string token;
        private string state;
        private object[] sources;

        internal void Reset() { token = null; state = null; sources = null; }
        internal string Publish(string value, object[] identities)
        {
            token = Guid.NewGuid().ToString("N"); state = value; sources = identities;
            return token;
        }
        internal void Consume(string expectedToken, string current, object[] identities)
        {
            bool valid = token != null && token == expectedToken && state == current &&
                sources.Length == identities.Length;
            if (valid)
                for (int i = 0; i < sources.Length; i++)
                    if (!ReferenceEquals(sources[i], identities[i])) { valid = false; break; }
            Reset();
            if (!valid) throw new InvalidOperationException("Gameplay observation changed or was already used. Read gameplay_state again before acting.");
        }
    }
}
