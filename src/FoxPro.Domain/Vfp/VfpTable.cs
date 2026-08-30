namespace FoxPro.Domain.Vfp;

/// <summary>
/// The two Visual FoxPro table behaviors QR86_26 depends on, and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// A VFP free table with an index is a list of physical records plus a lookup.
/// <c>SEEK</c> positions on the FIRST record carrying a key; <c>APPEND BLANK</c>
/// always adds a physical record, even when the key already exists. Both
/// matter here. Modelling either table as a dictionary would quietly collapse
/// duplicate-key appends, and the row count of a delivered table is part of the
/// contract the Commonwealth is expecting.
/// </para>
/// <para>
/// Deliberately not a general VFP emulation. It is the smallest shape that lets
/// the translated module read like the PRG it came from.
/// </para>
/// </remarks>
public sealed class VfpTable<TRow>
    where TRow : class
{
    readonly List<TRow> _records = new();
    readonly Dictionary<string, TRow> _index = new(StringComparer.Ordinal);
    readonly Func<TRow, string> _key;

    public VfpTable(Func<TRow, string> keyOf) => _key = keyOf;

    /// <summary>Physical record order, which is the order the module writes out.</summary>
    public IReadOnlyList<TRow> Records => _records;

    /// <summary>The record the index positions on for <paramref name="key"/>, or null.</summary>
    public TRow? Seek(string key) => _index.TryGetValue(key, out var r) ? r : null;

    /// <summary>
    /// <c>APPEND BLANK</c> followed by the <c>REPLACE</c> of the key fields,
    /// which is how every append in the PRG is written. Always a new physical
    /// record; the index only learns the key if no earlier record holds it,
    /// which is what makes a later <see cref="Seek"/> land on the first one.
    /// </summary>
    public TRow Append(TRow row)
    {
        _records.Add(row);
        var k = _key(row);
        if (!_index.ContainsKey(k))
        {
            _index[k] = row;
        }

        return row;
    }

    /// <summary>LOCATE FOR: a linear scan in physical order, first match wins.</summary>
    public TRow? Locate(Func<TRow, bool> predicate)
    {
        foreach (var r in _records)
        {
            if (predicate(r))
            {
                return r;
            }
        }

        return null;
    }
}
