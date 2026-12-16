namespace Bridge.Core;

// Physical input identifiers are scan-code/device button identifiers supplied by the adapter.
// This pure engine observes input only, never suppresses native input.
public sealed class ChordEngine
{
    private readonly Dictionary<string,HashSet<string>> bindings = new(StringComparer.Ordinal);
    private readonly HashSet<string> down = new(StringComparer.Ordinal);
    private readonly HashSet<string> fired = new(StringComparer.Ordinal);
    private readonly HashSet<string> observed = new(StringComparer.Ordinal);
    private void RebuildObserved() { observed.Clear(); foreach(var keys in bindings.Values) observed.UnionWith(keys); }
    public void Set(string action, IEnumerable<string> keys)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        var chord = keys.ToHashSet(StringComparer.Ordinal);
        if(chord.Count is < 1 or > 12 || chord.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("Invalid chord");
        // Reject overlapping subset chords: their firing order cannot be inferred without buffering.
        if(bindings.Any(p=>p.Key!=action && (p.Value.IsSubsetOf(chord) || chord.IsSubsetOf(p.Value)))) throw new InvalidOperationException("Conflicting chord");
        bindings[action]=chord;
        RebuildObserved(); Reset();
    }
    // Avoid the general IEnumerable subset implementation in the input hot path.
    private static bool AllPressed(HashSet<string> required, HashSet<string> pressed)
    {
        if(required.Count>pressed.Count)return false;
        foreach(string key in required) if(!pressed.Contains(key))return false;
        return true;
    }
    public IReadOnlyList<string> Change(string key, bool pressed, bool synthetic = false)
    {
        if(synthetic || !observed.Contains(key)) return Array.Empty<string>();
        if(pressed) { if(!down.Add(key)) return Array.Empty<string>(); }
        else { down.Remove(key); foreach(var pair in bindings) if(pair.Value.Contains(key)) fired.Remove(pair.Key); return Array.Empty<string>(); }
        List<string>? result = null;
        foreach(var pair in bindings)
            if(AllPressed(pair.Value,down) && fired.Add(pair.Key)) (result ??= new List<string>()).Add(pair.Key);
        return result is null ? Array.Empty<string>() : result;
    }
    public void Remove(string action) { bindings.Remove(action); RebuildObserved(); Reset(); }
    public void Reset() { down.Clear(); fired.Clear(); }
}
