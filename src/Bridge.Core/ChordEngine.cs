namespace Bridge.Core;

// Physical input identifiers are scan-code/device button identifiers supplied by the adapter.
// This pure engine observes input only, never suppresses native input.
public sealed class ChordEngine
{
    private readonly Dictionary<string,HashSet<string>> bindings = new(StringComparer.Ordinal);
    private readonly HashSet<string> down = new(StringComparer.Ordinal);
    private readonly HashSet<string> fired = new(StringComparer.Ordinal);
    public void Set(string action, IEnumerable<string> keys)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        var chord = keys.ToHashSet(StringComparer.Ordinal);
        if(chord.Count is < 1 or > 12 || chord.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("Invalid chord");
        // Reject overlapping subset chords: their firing order cannot be inferred without buffering.
        if(bindings.Any(p=>p.Key!=action && (p.Value.IsSubsetOf(chord) || chord.IsSubsetOf(p.Value)))) throw new InvalidOperationException("Conflicting chord");
        bindings[action]=chord;
        Reset();
    }
    public IReadOnlyList<string> Change(string key, bool pressed, bool synthetic = false)
    {
        if(synthetic) return [];
        if(pressed) { if(!down.Add(key)) return []; }
        else { down.Remove(key); foreach(var pair in bindings) if(pair.Value.Contains(key)) fired.Remove(pair.Key); return []; }
        var result = new List<string>();
        foreach(var pair in bindings)
            if(pair.Value.IsSubsetOf(down) && fired.Add(pair.Key)) result.Add(pair.Key);
        return result;
    }
    public void Remove(string action) { bindings.Remove(action); Reset(); }
    public void Reset() { down.Clear(); fired.Clear(); }
}
