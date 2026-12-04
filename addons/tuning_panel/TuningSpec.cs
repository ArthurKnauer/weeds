using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace TuningKit;

/// <summary>
/// Holds while the value at <see cref="Path"/> equals <see cref="Is"/>: a row's <c>when</c> (shown only
/// while it holds) or a tab's or section's <c>enabledWhen</c> (dimmed while it does not).
/// </summary>
public sealed record TuningCondition(string Path, Variant Is);

/// <summary>
/// One row of the panel: the value at <see cref="Path"/> (see <see cref="TuningPanel"/>
/// for the path forms) with its label. Everything else is optional: the control
/// follows from the value's type and property hint unless <see cref="Control"/>
/// names one ("slider", "check", "choice", "color"); <see cref="Min"/>,
/// <see cref="Max"/>, <see cref="Step"/> and <see cref="Choices"/> override the hint.
/// </summary>
/// <param name="Linear">A colour stored as linear RGB: the picker shows sRGB.</param>
/// <param name="Alpha">The colour picker edits alpha too.</param>
/// <param name="Saved">False: the panel shows, copies, resets and presets the value, but
/// leaves saving it to its owner (a player setting with its own menu).</param>
/// <param name="Default">The row's reset target, instead of the value's default.</param>
public sealed record TuningRow(
    string Path, string Label, string Tooltip = "",
    double? Min = null, double? Max = null, double? Step = null,
    string[]? Choices = null, string? Control = null,
    bool Linear = false, bool Alpha = false, bool Saved = true,
    Variant? Default = null, TuningCondition? When = null);

/// <summary>
/// A foldable section of rows, or with <see cref="Auto"/> (the path of a
/// <see cref="ShaderMaterial"/>) every uniform of that material the layout does
/// not place elsewhere, one folded section per shader uniform group.
/// <see cref="EnabledWhen"/>: while it does not hold, the section is shown dimmed (its rows still work).
/// </summary>
public sealed record TuningSection(string Title, TuningRow[] Rows, bool Folded = false, string? Auto = null,
    TuningCondition? EnabledWhen = null);

/// <summary>
/// A tab of sections. <see cref="EnabledWhen"/>: while it does not hold, the tab's title and page are
/// shown dimmed; it stays selectable and its rows still work (e.g. settings of a mode that is off,
/// which can be preset before switching to it).
/// </summary>
public sealed record TuningTab(string Title, TuningSection[] Sections, TuningCondition? EnabledWhen = null);

/// <summary>A named set of values on top of the defaults (values as JSON gives them, converted on use).</summary>
public sealed record TuningPresetSpec(string Name, (string Path, Variant Value)[] Values);

/// <summary>
/// The panel's layout as data: tabs of sections of rows, the presets, and the
/// materials whose every uniform must show (<see cref="Complete"/>: uniforms the
/// layout misses go on an "Other" tab). Parsed from JSON, see the addon's README.md.
/// </summary>
public sealed record TuningSpec(string Title, TuningTab[] Tabs, TuningPresetSpec[] Presets, string[] Complete)
{
    public IEnumerable<TuningRow> Rows => Tabs.SelectMany(t => t.Sections).SelectMany(s => s.Rows);

    /// <summary>The paths the layout places by hand (not the auto sections).</summary>
    public IEnumerable<string> PlacedPaths => Rows.Select(r => r.Path);

    /// <summary>Material paths listed whole by an auto section.</summary>
    public IEnumerable<string> AutoPaths => Tabs.SelectMany(t => t.Sections).Select(s => s.Auto).OfType<string>();

    /// <summary>The tabs' and sections' <c>enabledWhen</c> conditions.</summary>
    public IEnumerable<TuningCondition> EnabledConditions =>
        Tabs.Select(t => t.EnabledWhen).Concat(Tabs.SelectMany(t => t.Sections).Select(s => s.EnabledWhen)).OfType<TuningCondition>();

    public static TuningSpec Empty { get; } = new("Tuning", Array.Empty<TuningTab>(), Array.Empty<TuningPresetSpec>(), Array.Empty<string>());

    /// <summary>Reads a spec file (res:// or user://); problems go to <paramref name="errors"/>.</summary>
    public static TuningSpec Load(string path, List<string> errors)
    {
        if (!FileAccess.FileExists(path))
        {
            errors.Add($"{path}: no such file");
            return Empty;
        }
        return Parse(FileAccess.GetFileAsString(path), errors, path);
    }

    /// <summary>
    /// Parses a spec. Unknown keys and wrong types are errors (a typo would
    /// otherwise do nothing quietly); what can be read is kept.
    /// </summary>
    public static TuningSpec Parse(string json, List<string> errors, string source = "spec")
    {
        var parser = new Json();
        if (parser.Parse(json) != Error.Ok)
        {
            errors.Add($"{source}:{parser.GetErrorLine()}: {parser.GetErrorMessage()}");
            return Empty;
        }
        var reader = new Reader(errors, source);
        if (parser.Data.VariantType != Variant.Type.Dictionary)
        {
            errors.Add($"{source}: the top level must be an object");
            return Empty;
        }
        var root = parser.Data.AsGodotDictionary();
        reader.Keys(root, "", "title", "tabs", "presets", "complete");
        string title = reader.String(root, "title", "") is { Length: > 0 } t ? t : "Tuning";
        var tabs = reader.Objects(root, "tabs", "").Select((tab, i) => reader.Tab(tab, $"tabs[{i}]")).ToArray();
        var presets = reader.Objects(root, "presets", "").Select((p, i) => reader.Preset(p, $"presets[{i}]")).ToArray();
        string[] complete = reader.Strings(root, "complete", "") ?? Array.Empty<string>();
        foreach (string duplicate in tabs.GroupBy(t => t.Title).Where(g => g.Count() > 1).Select(g => g.Key))
            errors.Add($"{source}: tab title '{duplicate}' appears more than once");
        foreach (string duplicate in presets.GroupBy(p => p.Name).Where(g => g.Count() > 1).Select(g => g.Key))
            errors.Add($"{source}: preset name '{duplicate}' appears more than once");
        return new TuningSpec(title, tabs, presets, complete);
    }

    /// <summary>Reads the JSON values, reporting where a value is missing or of the wrong type.</summary>
    private sealed class Reader(List<string> errors, string source)
    {
        private void Error(string where, string message) => errors.Add($"{source}: {where}: {message}");

        public void Keys(Godot.Collections.Dictionary obj, string where, params string[] known)
        {
            foreach (Variant key in obj.Keys)
            {
                if (Array.IndexOf(known, key.AsString()) < 0)
                    Error(where.Length > 0 ? where : "top level", $"unknown key '{key}' (known: {string.Join(", ", known)})");
            }
        }

        public string? String(Godot.Collections.Dictionary obj, string key, string where, bool required = false)
        {
            if (!obj.TryGetValue(key, out Variant value))
            {
                if (required)
                    Error(where, $"'{key}' is required");
                return null;
            }
            if (value.VariantType == Variant.Type.String)
                return value.AsString();
            Error(where, $"'{key}' must be a string");
            return null;
        }

        public bool Bool(Godot.Collections.Dictionary obj, string key, string where, bool fallback)
        {
            if (!obj.TryGetValue(key, out Variant value))
                return fallback;
            if (value.VariantType == Variant.Type.Bool)
                return value.AsBool();
            Error(where, $"'{key}' must be true or false");
            return fallback;
        }

        public double? Number(Godot.Collections.Dictionary obj, string key, string where)
        {
            if (!obj.TryGetValue(key, out Variant value))
                return null;
            if (value.VariantType is Variant.Type.Float or Variant.Type.Int)
                return value.AsDouble();
            Error(where, $"'{key}' must be a number");
            return null;
        }

        public string[]? Strings(Godot.Collections.Dictionary obj, string key, string where)
        {
            if (!obj.TryGetValue(key, out Variant value))
                return null;
            if (value.VariantType == Variant.Type.Array && value.AsGodotArray().All(v => v.VariantType == Variant.Type.String))
                return value.AsGodotArray().Select(v => v.AsString()).ToArray();
            Error(where, $"'{key}' must be a list of strings");
            return null;
        }

        public IEnumerable<Godot.Collections.Dictionary> Objects(Godot.Collections.Dictionary obj, string key, string where)
        {
            if (!obj.TryGetValue(key, out Variant value))
                yield break;
            if (value.VariantType != Variant.Type.Array)
            {
                Error(where.Length > 0 ? where : key, $"'{key}' must be a list");
                yield break;
            }
            int i = 0;
            foreach (Variant item in value.AsGodotArray())
            {
                if (item.VariantType == Variant.Type.Dictionary)
                    yield return item.AsGodotDictionary();
                else
                    Error($"{(where.Length > 0 ? where + "." : "")}{key}[{i}]", "must be an object");
                i++;
            }
        }

        public TuningTab Tab(Godot.Collections.Dictionary obj, string where)
        {
            Keys(obj, where, "title", "sections", "enabledWhen");
            string title = String(obj, "title", where, required: true) ?? "?";
            var sections = Objects(obj, "sections", where).Select((s, i) => Section(s, $"{where}.sections[{i}]")).ToArray();
            return new TuningTab(title, sections, Condition(obj, "enabledWhen", where));
        }

        private TuningSection Section(Godot.Collections.Dictionary obj, string where)
        {
            Keys(obj, where, "title", "rows", "folded", "auto", "enabledWhen");
            string? auto = String(obj, "auto", where);
            string title = String(obj, "title", where, required: auto == null) ?? "";
            bool folded = Bool(obj, "folded", where, false);
            var rows = Objects(obj, "rows", where).Select((r, i) => Row(r, $"{where}.rows[{i}]")).OfType<TuningRow>().ToArray();
            if (auto != null && rows.Length > 0)
                Error(where, "an 'auto' section lists its rows itself: drop 'rows'");
            return new TuningSection(title, rows, folded, auto, Condition(obj, "enabledWhen", where));
        }

        /// <summary>A condition <c>{ "path": "...", "is": value }</c> under <paramref name="key"/>, or null.</summary>
        private TuningCondition? Condition(Godot.Collections.Dictionary obj, string key, string where)
        {
            if (!obj.TryGetValue(key, out Variant condition))
                return null;
            if (condition.VariantType == Variant.Type.Dictionary
                && condition.AsGodotDictionary() is var c && c.TryGetValue("path", out Variant p) && p.VariantType == Variant.Type.String
                && c.TryGetValue("is", out Variant @is) && c.Count == 2)
                return new TuningCondition(p.AsString(), @is);
            Error(where, $"'{key}' must be {{ \"path\": \"...\", \"is\": value }}");
            return null;
        }

        private static readonly string[] Controls = { "slider", "check", "choice", "color" };

        private TuningRow? Row(Godot.Collections.Dictionary obj, string where)
        {
            Keys(obj, where, "path", "label", "tooltip", "min", "max", "step", "choices", "control",
                "linear", "alpha", "saved", "default", "when");
            string? path = String(obj, "path", where, required: true);
            if (path == null)
                return null;
            string? control = String(obj, "control", where);
            if (control != null && Array.IndexOf(Controls, control) < 0)
            {
                Error(where, $"'control' must be one of {string.Join(", ", Controls)}");
                control = null;
            }
            TuningCondition? when = Condition(obj, "when", where);
            return new TuningRow(path, String(obj, "label", where) ?? path, String(obj, "tooltip", where) ?? "",
                Number(obj, "min", where), Number(obj, "max", where), Number(obj, "step", where),
                Strings(obj, "choices", where), control,
                Bool(obj, "linear", where, false), Bool(obj, "alpha", where, false), Bool(obj, "saved", where, true),
                obj.TryGetValue("default", out Variant d) ? (Variant?)d : null, when);
        }

        public TuningPresetSpec Preset(Godot.Collections.Dictionary obj, string where)
        {
            Keys(obj, where, "name", "values");
            string name = String(obj, "name", where, required: true) ?? "?";
            var values = new List<(string, Variant)>();
            if (obj.TryGetValue("values", out Variant v))
            {
                if (v.VariantType == Variant.Type.Dictionary)
                    values.AddRange(v.AsGodotDictionary().Select(pair => (pair.Key.AsString(), pair.Value)));
                else
                    Error(where, "'values' must be an object of path: value");
            }
            return new TuningPresetSpec(name, values.ToArray());
        }
    }
}
