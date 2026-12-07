using System;
using System.Collections.Generic;
using System.Linq;

namespace Nova.Core.Agent
{
    /// <summary>
    /// The named-parameter bag an agent tool receives on each call.
    /// Lifted out into a real type (rather than just
    /// <c>Dictionary&lt;string, object&gt;</c>) so the planner can
    /// validate the shape of a plan's parameters before execution,
    /// and so tool authors have a single canonical way to read them.
    /// </summary>
    public class ToolParameters
    {
        private readonly Dictionary<string, object?> _values = new(StringComparer.OrdinalIgnoreCase);

        public ToolParameters() { }

        public ToolParameters(IDictionary<string, object?> seed)
        {
            if (seed == null) return;
            foreach (var kv in seed) _values[kv.Key] = kv.Value;
        }

        public static ToolParameters From(params (string Key, object? Value)[] pairs)
        {
            var p = new ToolParameters();
            foreach (var (k, v) in pairs) p.Set(k, v);
            return p;
        }

        public void Set(string key, object? value) => _values[key] = value;

        public bool Has(string key) => _values.ContainsKey(key);

        public IReadOnlyDictionary<string, object?> All => _values;

        public T? Get<T>(string key)
        {
            if (!_values.TryGetValue(key, out var raw) || raw is null) return default;
            if (raw is T typed) return typed;

            // Be tolerant: a JSON-deserialized int comes back as a
            // long, a JSON bool as a bool, a JSON string as a string.
            // Try a couple of common conversions so tool authors don't
            // have to write a parser per type.
            try
            {
                if (typeof(T) == typeof(string)) return (T)(object)raw.ToString()!;
                if (typeof(T) == typeof(int)) return (T)(object)Convert.ToInt32(raw);
                if (typeof(T) == typeof(long)) return (T)(object)Convert.ToInt64(raw);
                if (typeof(T) == typeof(double)) return (T)(object)Convert.ToDouble(raw);
                if (typeof(T) == typeof(bool)) return (T)(object)Convert.ToBoolean(raw);
                return (T)Convert.ChangeType(raw, typeof(T));
            }
            catch
            {
                return default;
            }
        }

        public string GetString(string key, string fallback = "")
        {
            var v = Get<string>(key);
            return string.IsNullOrWhiteSpace(v) ? fallback : v!;
        }

        public int GetInt(string key, int fallback = 0)
        {
            var v = Get<int>(key);
            return v == 0 && !Has(key) ? fallback : v;
        }

        public bool GetBool(string key, bool fallback = false)
        {
            if (!Has(key)) return fallback;
            return Get<bool>(key);
        }

        public IReadOnlyList<string> MissingKeys(IEnumerable<string> required)
        {
            return required.Where(k => !_values.ContainsKey(k) || _values[k] is null || ( _values[k] is string s && string.IsNullOrWhiteSpace(s))).ToList();
        }

        public override string ToString()
        {
            if (_values.Count == 0) return "(no parameters)";
            return string.Join(", ", _values.Select(kv => $"{kv.Key}={kv.Value}"));
        }

        public string[] GetStringArray(string key)
        {
            if (!_values.TryGetValue(key, out var raw) || raw == null)
                return Array.Empty<string>();

            if (raw is string[] arr)
                return arr;

            if (raw is System.Collections.IEnumerable enumerable)
            {
                return enumerable.Cast<object?>().Select(o => o?.ToString() ?? "").Where(s => !string.IsNullOrEmpty(s)).ToArray();
            }

            var str = raw.ToString() ?? "";
            return str.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        public Dictionary<string, object?>? GetObject(string key)
        {
            if (!_values.TryGetValue(key, out var raw) || raw == null)
                return null;

            if (raw is Dictionary<string, object?> dict)
                return dict;

            // Try to parse from JSON string
            if (raw is string jsonStr)
            {
                try
                {
                    return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object?>>(jsonStr);
                }
                catch { }
            }

            return null;
        }
    }
}
