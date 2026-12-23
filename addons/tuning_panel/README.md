# Tuning panel

A live tuning overlay for Godot .NET games: tabs of foldable sections of
rows, each row a value of the running game (a slider with a typed-number
readout, a colour picker, a check box or a dropdown, each with a reset
button). The layout is a JSON file; the panel needs no code to show node
properties, resource properties, shader uniforms or global shader
parameters.

- Controls, ranges and choices come from the property hints (`[Export(PropertyHint.Range, "0,10,0.1")]`,
  `hint_range`, `hint_enum`, `source_color`, enums), unless the JSON says otherwise.
- Every value has a default (its value when the panel starts); each row resets
  to it, "Reset all" resets every row.
- Presets: named sets of values on top of the defaults.
- "Copy values" puts the changed values on the clipboard, as `key = value`
  lines under a heading naming the node, resource and scene, ready to paste.
- Changed values are saved to `user://tuning.cfg` when the panel closes and
  when the game exits, and loaded by `LoadSaved()`.
- A row can show only while another value has a given value (`when`).
- A tab or section can be dimmed while another value does not have a given value
  (`enabledWhen`): e.g. the settings of a mode that is off, still editable.
- A material can be listed whole, one folded section per shader uniform group (`auto`).

Requires Godot 4.5 or later with .NET (it uses `FoldableContainer`; written
on 4.7). The C# files compile into the game's assembly; there is no editor
plugin to enable.

## Install

Copy this folder to `addons/tuning_panel/` (or add it as a git submodule
there, to share one copy between games). `demo/` is optional: a scene that
shows every feature and that the addon's tests run (`demo/tuning_demo.tscn`).

## Use

1. Add a `Control` node to a `CanvasLayer` of the main scene and give it
   `TuningPanel.cs`. Place it where the panel's frame should be: the frame
   fills the node's rect and, when the tabs need more width, grows in the
   node's grow direction (the demo: anchored right, 460 px wide, growing left).
   Set its mouse filter to Ignore.
2. Set `SpecPath` to the layout file.
3. F7 opens and closes it (the `toggle_tuning_panel` action, created when the
   game has none); Esc and the ✕ at the right end of the header (always there, after any
   `AddHeaderControl` controls) close it.

| Export | Default | |
|---|---|---|
| `SpecPath` | | The layout (JSON) |
| `Root` | the panel's owner | What node paths are relative to |
| `ToggleAction`, `ToggleKey` | `toggle_tuning_panel`, F7 | Opens and closes the panel; the action is created with the key when missing |
| `CancelAction` | `ui_cancel` | Closes the panel; discards a number being typed |
| `SavePath` | `user://tuning.cfg` | |
| `Persist` | true | Save and load changes (turn it off for automated runs) |
| `FrameVariation`, `TitleVariation` | `TuningFrame`, `TuningTitle` | Theme type variations of the frame (PanelContainer) and title (Label) |

Without a `Theme` on the node the panel uses `TuningTheme.Create()`: a
see-through dark frame, small type, accent-coloured section titles.

## Paths

| Path | Value |
|---|---|
| `Sun:light_energy` | a property of the node at `Sun` (relative to `Root`) |
| `.:SpinDegreesPerSecond` | a property of the root node itself (C# properties too, exported or not) |
| `Ball:mesh:radius` | a property of the resource in the node's `mesh` (any depth) |
| `Ball:material_override:shader_parameter/roughness` | a shader uniform; unset, it reads as the shader's default |
| `WorldEnvironment:environment:fog_density` | an environment setting |
| `global:sky_color` | a global shader parameter (project settings, `shader_globals`); its default is the project's value |
| `scheme:key` | a value the game binds in code (`AddScheme`) |

Objects along a path (a material, a mesh) are taken when the panel starts.
A node named like a scheme (`global`) cannot be reached by a node path.

## Layout (JSON)

```json
{
  "title": "Tuning",
  "complete": ["Ball:material_override"],
  "tabs": [
    {
      "title": "Ball",
      "sections": [
        {
          "title": "Shape",
          "folded": false,
          "rows": [
            { "label": "radius (m)", "path": "Ball:mesh:radius", "min": 0.1, "max": 1.5, "step": 0.01 },
            { "label": "spin", "path": ".:SpinDegreesPerSecond", "tooltip": "degrees per second" }
          ]
        },
        { "auto": "Ball:material_override" }
      ]
    }
  ],
  "presets": [
    { "name": "Dusk", "values": { "Sun:light_energy": 0.3, "Sun:light_color": "#ffb070" } }
  ]
}
```

Top level: `title`, `tabs`, `presets`, and `complete`: materials whose every
uniform must show (uniforms no row or `auto` section shows go on an "Other"
tab, so a new uniform is never hidden).

A tab has a `title`, `sections` and optionally `enabledWhen`.

A section has a `title`, `rows` and `folded` (starts folded), or is `auto`:
the path of a ShaderMaterial, whose uniforms not placed by a row elsewhere
are listed, one folded section per uniform group. It can have `enabledWhen` too
(on an `auto` section it applies to each of its sections).

`enabledWhen` is a condition like a row's `when`, `{ "path": "...", "is": value }`.
While it does not hold, the tab (its title and page) or section is drawn dimmed;
it stays selectable and its rows keep working, so values can be set ahead.
The value is read every frame while the panel is open, so it follows changes
the game makes by any means. A tab without it behaves as before.

```json
{ "title": "Physics", "enabledWhen": { "path": ".:Mode", "is": 1 }, "sections": [ … ] }
```

A row:

| Key | |
|---|---|
| `path` | required |
| `label` | defaults to the path |
| `tooltip` | shown with the path |
| `min`, `max`, `step` | slider range; each overrides the hint's (without a hint: 0 to twice the default) |
| `choices` | dropdown labels; the value is the index (without: from an enum hint) |
| `control` | `slider`, `check` (also for a 0/1 enum), `choice` or `color` (for a `Vector3` colour) |
| `linear` | a colour stored as linear RGB; the picker shows sRGB |
| `alpha` | the colour picker edits alpha |
| `saved` | `false`: shown, reset and set by presets, but not saved (a player setting saved elsewhere) |
| `default` | this row's reset target instead of the value's default |
| `when` | `{ "path": "...", "is": value }`: shown only while that value has this value |

Preset values are JSON numbers, `true`/`false`, colours as `"#rrggbb"` or
`[r, g, b(, a)]`, vectors as lists; each is converted to its value's type.
Unknown keys and wrong types are reported (a typo would otherwise do nothing).

## Configure in code

Configure the panel before it is ready: override `Configure()` in a subclass,
or call the methods from a parent's `_EnterTree()` (the demo does this).

```csharp
public partial class GamePanel : TuningKit.TuningPanel
{
    protected override void Configure()
    {
        // Values that are no properties: "audio:music" → a bus volume.
        AddScheme("audio", key => new TuningBinding(
            () => AudioServer.GetBusVolumeDb(AudioServer.GetBusIndex(key)),
            v => AudioServer.SetBusVolumeDb(AudioServer.GetBusIndex(key), (float)v.AsDouble()))
        {
            Type = Variant.Type.Float, Hint = PropertyHint.Range, HintString = "-40,6,0.5",
        });
        // A default that follows the game instead of the value at start.
        SetDefault("Sun:light_energy", () => CurrentWeather.SunEnergy);
        // A slider that travels logarithmically and reads as text: value to 0..1 and back, the text, the longest texts.
        SetScale("Sun:light_energy", new SliderScale(ToTravel, FromTravel, v => $"{v:0.0} lx", new[] { "00.0 lx" }));
        // Uniforms that code drives: not listed, saved or reset.
        Exclude(new[] { "Ball:material_override:shader_parameter/time_offset" });
        // A view toggle in the header.
        AddHeaderControl(new CheckBox { Text = "wireframe" });
        // E.g. free the mouse while the panel is open.
        OpenChanged += open => Input.MouseMode = open ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
    }
}
```

A `TuningBinding` reads and writes the value; it can give a `Default`, the
`Type`, a property `Hint`, Copy's `CopyHeading` and `CopyKey`, and an
`Order` (lower is set first when many values are set at once, for a setting
that resets others). `AddScheme("global", …)` replaces the built-in global
shader parameters (e.g. to keep derived values in step).

When values that a build depends on change (a mesh's size, a field's
density), let the property's setter react: the panel only sets properties.

A value the game changes through `State.Set(path, value)` (e.g. a mouse wheel
that also has a slider) shows in the open panel at once: its slider or check
box follows. Values changed by other means show when the panel next opens.

Call `LoadSaved()` once the game has set up what the defaults depend on.
`SetOpen(true, "tab")` opens the panel on a tab, `ApplyPreset("name")` applies
a preset (any case, `-` for spaces), `ResetAll()` returns everything to its
default.

## Testing

`Problems` lists what did not work out: spec errors, paths that lead nowhere,
preset values that do not fit, values without a control. Empty means the
layout and the scene agree: assert it in a test. `Unplaced` lists the uniforms
on the "Other" tab. `State` (a `TuningState`) has the values, defaults,
presets, the saved file and Copy without any UI.

## Godot quirks handled

- Setting `Environment.fog_mode` resets `fog_density`, even to the mode it has:
  the panel sets the mode only when it changes, and brings the distance-fog
  density back when depth fog goes off.
- A shader uniform the material does not set reads as null: the panel reads the
  shader's default instead.
- Values stored as floats compare with their double sources at float precision.
