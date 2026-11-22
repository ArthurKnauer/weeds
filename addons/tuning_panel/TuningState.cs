using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;

namespace TuningKit;

/// <summary>
/// The panel's values, without any UI: each path's binding and default, the
/// presets, resets, the saved file and Copy. Defaults are taken when a value is
/// added (unless its binding gives one), so add values before anything tunes them.
/// </summary>
public sealed class TuningState
{
    private sealed class Entry(string path, TuningBinding binding, Variant loaded)
    {
        public string Path { get; } = path;
        public TuningBinding Binding { get; } = binding;
        public Variant Loaded { get; } = loaded;
        public Func<Variant>? DefaultOverride { get; set; }
        public bool Saved { get; set; } = true;
    }

    /// <summary>Saved file sections: the values by path, and the panel's own entries.</summary>
    public const string ValuesSection = "values", PanelSection = "tuning_panel", PresetKey = "preset";

    /// <summary>The name of the first preset, which is the defaults.</summary>
    public const string DefaultPreset = "Default";

    private readonly Dictionary<string, Entry> _entries = new();
    private readonly List<Entry> _order = new();
    private readonly List<(string Name, Dictionary<string, Variant> Values)> _presets = new() { (DefaultPreset, new()) };

    /// <summary>Raised after the panel sets a value (a control, a reset, a preset, the saved file), with its path.</summary>
    public event Action<string>? ValueSet;

    public IReadOnlyList<string> Paths => _order.Select(e => e.Path).ToList();
    public bool Has(string path) => _entries.ContainsKey(path);
    public TuningBinding Binding(string path) => _entries[path].Binding;

    /// <summary>The preset picked last (an index into <see cref="PresetNames"/>; 0 is the defaults).</summary>
    public int Preset { get; private set; }

    public IReadOnlyList<string> PresetNames => _presets.Select(p => p.Name).ToList();

    /// <summary>Adds a value, taking its default now unless its binding gives one. A path added
    /// again keeps its first binding; <paramref name="saved"/> false sticks.</summary>
    public void Add(string path, TuningBinding binding, bool saved = true)
    {
        if (!_entries.TryGetValue(path, out Entry? entry))
        {
            entry = new Entry(path, binding, binding.Default == null ? binding.Get() : default);
            _entries[path] = entry;
            _order.Add(entry);
        }
        entry.Saved &= saved;
    }

    /// <summary>Replaces a value's default (e.g. one that follows a game setting); false if the path is unknown.</summary>
    public bool SetDefault(string path, Func<Variant> @default)
    {
        if (!_entries.TryGetValue(path, out Entry? entry))
            return false;
        entry.DefaultOverride = @default;
        return true;
    }

    public Variant Value(string path) => _entries[path].Binding.Get();

    public Variant Default(string path)
    {
        Entry entry = _entries[path];
        Variant value = entry.DefaultOverride?.Invoke() ?? entry.Binding.Default?.Invoke() ?? entry.Loaded;
        return TypeOf(entry) is var type && type != Variant.Type.Nil ? TuningValues.Convert(value, type) : value;
    }

    /// <summary>The value's type: its binding's, else that of its default.</summary>
    public Variant.Type Type(string path) => TypeOf(_entries[path]);

    private static Variant.Type TypeOf(Entry entry) =>
        entry.Binding.Type != Variant.Type.Nil ? entry.Binding.Type : entry.Loaded.VariantType;

    /// <summary>Sets a value converted to its type; false (and nothing set) when it cannot be converted.</summary>
    public bool Set(string path, Variant value)
    {
        Entry entry = _entries[path];
        Variant converted = TuningValues.Convert(value, TypeOf(entry));
        if (converted.VariantType == Variant.Type.Nil)
            return false;
        entry.Binding.Set(converted);
        ValueSet?.Invoke(path);
        return true;
    }

    public bool Changed(string path) => !TuningValues.EqualApprox(Value(path), Default(path));

    /// <summary>
    /// Adds a preset; its values convert to the types of their paths. Returns the
    /// problems: paths not added (call after adding the values) and values that do not convert.
    /// </summary>
    public List<string> AddPreset(TuningPresetSpec preset)
    {
        var problems = new List<string>();
        var values = new Dictionary<string, Variant>();
        foreach (var (path, value) in preset.Values)
        {
            if (!_entries.ContainsKey(path))
            {
                problems.Add($"preset '{preset.Name}' sets {path}, which the panel does not tune");
                continue;
            }
            Variant converted = TuningValues.Convert(value, Type(path));
            if (converted.VariantType == Variant.Type.Nil)
                problems.Add($"preset '{preset.Name}': {value} is no {Type(path)} for {path}");
            else
                values[path] = converted;
        }
        _presets.Add((preset.Name, values));
        return problems;
    }

    /// <summary>A preset's values by path.</summary>
    public IReadOnlyDictionary<string, Variant> PresetValues(int index) => _presets[index].Values;

    /// <summary>The preset named (any case, '-' for ' ': "large-rocks"), or -1.</summary>
    public int PresetIndex(string name) =>
        _presets.FindIndex(p => string.Equals(p.Name.Replace(' ', '-'), name.Replace(' ', '-'), StringComparison.OrdinalIgnoreCase));

    /// <summary>What a value's reset goes back to: the picked preset's value, else its default.</summary>
    public Variant ResetTarget(string path) =>
        _presets[Preset].Values.TryGetValue(path, out Variant value) ? value : Default(path);

    /// <summary>Every value to its default, then the preset's values (players' settings included).</summary>
    public void ApplyPreset(int index)
    {
        ResetValues();
        Preset = Math.Clamp(index, 0, _presets.Count - 1);
        SetMany(_presets[Preset].Values.Select(p => (p.Key, p.Value)), includeUnsaved: true);
    }

    /// <summary>Every value back to its default.</summary>
    public void ResetValues() => SetMany(_order.Select(e => (e.Path, Default(e.Path))), includeUnsaved: true);

    /// <summary>Sets values in binding order (see <see cref="TuningBinding.Order"/>), skipping unknown paths,
    /// and players' settings unless <paramref name="includeUnsaved"/>.</summary>
    private void SetMany(IEnumerable<(string Path, Variant Value)> values, bool includeUnsaved)
    {
        var known = values.Where(v => _entries.TryGetValue(v.Path, out Entry? e) && (includeUnsaved || e.Saved));
        foreach (var (path, value) in known.OrderBy(v => _entries[v.Path].Binding.Order).ToList())
            Set(path, value);
    }

    /// <summary>The changed values and the picked preset, as saved: empty when nothing changed.
    /// Players' settings (<see cref="TuningRow.Saved"/> false) are left to their owner.</summary>
    public ConfigFile ChangedValues()
    {
        var config = new ConfigFile();
        foreach (Entry entry in _order.Where(e => e.Saved && Changed(e.Path)))
            config.SetValue(ValuesSection, entry.Path, Value(entry.Path));
        if (Preset > 0 && config.GetSections().Length > 0)
            config.SetValue(PanelSection, PresetKey, _presets[Preset].Name);
        return config;
    }

    /// <summary>
    /// Sets every value the file has a usable value for (one that converts to the
    /// value's type) and picks the preset it names. Unknown paths, such as a uniform
    /// since removed, are ignored; so are players' settings unless <paramref name="includeUnsaved"/>.
    /// </summary>
    public void ApplyValues(ConfigFile config, bool includeUnsaved = false)
    {
        if (config.HasSectionKey(PanelSection, PresetKey))
            Preset = Math.Max(0, _presets.FindIndex(p => p.Name == config.GetValue(PanelSection, PresetKey).AsString()));
        if (!config.HasSection(ValuesSection))
            return;
        SetMany(config.GetSectionKeys(ValuesSection).Select(k => (k, config.GetValue(ValuesSection, k))), includeUnsaved);
    }

    /// <summary>The changed values (players' settings too) as text to paste: grouped under their
    /// headings, each "key = value".</summary>
    public string CopyText()
    {
        var text = new StringBuilder();
        foreach (var group in _order.Where(e => Changed(e.Path)).GroupBy(e => e.Binding.CopyHeading))
        {
            if (group.Key.Length > 0)
                text.AppendLine(group.Key);
            foreach (Entry entry in group)
                text.AppendLine($"{(entry.Binding.CopyKey.Length > 0 ? entry.Binding.CopyKey : entry.Path)} = {TuningValues.Format(Value(entry.Path))}");
        }
        return text.ToString();
    }
}
