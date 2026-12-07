using System;

namespace Nova.Core
{
    /// <summary>
    /// One API key entry inside <see cref="ApiKeysConfig"/>. A
    /// provider can have any number of these; the first one whose
    /// key passes a request is used, with automatic failover to
    /// the next on failure.
    ///
    /// <see cref="Label"/> is just a human-readable name (e.g.
    /// "Personal", "Work", "Backup"), not a routing key — the
    /// order in the list is what matters.
    /// </summary>
    public class ApiKeyEntry : IEquatable<ApiKeyEntry>
    {
        public string Label { get; set; } = "Default";
        public string Key { get; set; } = string.Empty;

        public ApiKeyEntry() { }

        public ApiKeyEntry(string label, string key)
        {
            Label = label ?? "Default";
            Key = key ?? string.Empty;
        }

        public bool IsUsable => !string.IsNullOrWhiteSpace(Key);

        public bool Equals(ApiKeyEntry? other)
        {
            if (other is null) return false;
            return string.Equals(Label, other.Label, StringComparison.Ordinal)
                && string.Equals(Key, other.Key, StringComparison.Ordinal);
        }

        public override bool Equals(object? obj) => Equals(obj as ApiKeyEntry);

        public override int GetHashCode() => HashCode.Combine(Label, Key);

        public override string ToString() => IsUsable ? $"{Label} (****{SafeTail()})" : $"{Label} (empty)";
        private string SafeTail()
        {
            var k = (Key ?? string.Empty).Trim();
            return k.Length <= 4 ? k : k.Substring(k.Length - 4);
        }
    }
}
