using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Layout;

namespace PV.AgentGraphicDesign.Core.Compiler;

/// <summary>One fixed renderer and bundled-font policy per owner. No filesystem data is trusted on a hit.</summary>
public sealed class DesignReuse
{
    private readonly Dictionary<(Typeface, string), TextMeasurement> _metrics = [];
    internal sealed record Layout(IReadOnlyList<string> Lines, int Charge);
    private readonly Dictionary<(Typeface, string, double), Layout> _lines = [];
    private readonly Dictionary<string, (Compilation Result, long Remaining)> _evaluations = [];
    private readonly Dictionary<string, byte[]> _previews = [];
    private readonly object _gate = new();

    internal TextMeasurement? Measurement(Typeface face, string text, TextMeasurement? add = null) =>
        Lookup(_metrics, (face, text), add, 1024);
    internal Layout? Lines(Typeface face, string text, double width, Layout? add = null) =>
        Lookup(_lines, (face, text, width), add, 256);
    internal byte[]? Preview(string key, byte[]? add = null) => Lookup(_previews, key, add, 4)?.ToArray();

    private TValue? Lookup<TKey, TValue>(Dictionary<TKey, TValue> table, TKey key, TValue? add, int limit)
        where TKey : notnull where TValue : class
    {
        lock (_gate)
        {
            if (add != null)
            {
                if (table.Count >= limit) table.Clear();
                table[key] = add;
            }
            return table.GetValueOrDefault(key);
        }
    }

    internal Compilation? Evaluation(string key, ref long budget, Compilation? add = null)
    {
        lock (_gate)
        {
            if (add != null)
            {
                if (_evaluations.Count >= 3) _evaluations.Clear();
                _evaluations[key] = (add, budget);
                return null;
            }
            if (!_evaluations.TryGetValue(key, out var item)) return null;
            budget = item.Remaining;
            return item.Result;
        }
    }
}
