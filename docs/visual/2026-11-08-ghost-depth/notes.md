# Ghost transparency ordering

The ghost's ordinary alpha material and the grass's alpha-to-coverage colour pass
both had render priority 0. Grass GPU draw instances cover many chunks and use
merged bounds, so object-level transparency sorting cannot order each blade
against the ghost. Distant grass could consequently paint over the ghost's
already blended colour. This appears as a thin horizontal stripe across its face
at the horizon in `ghost-before.png`.

The ghost now uses material render priority 1. Depth testing remains enabled;
nearer opaque surfaces and depth-prepass foliage still mask it. The grass shader,
draws, and depth prepass are unchanged.

Godot describes the underlying object-level sorting limitation and the render
priority workaround in its [rendering limitations documentation](https://docs.godotengine.org/en/stable/tutorials/3d/3d_rendering_limitations.html#transparency-sorting).

## Verification

- `dotnet build --no-restore`: successful, no warnings or errors.
- `Ghost: alpha colour follows large grass draws while foreground foliage and opaque surfaces retain depth occlusion`: passed on Vulkan Forward+ / Radeon RX 6800.
- `ghost-before.png` and `ghost-after.png`: actual game captures at 1600x900,
  `--fixed-fps 60 --disable-vsync -- --windowed --background --ghost-near`.
  The far-grass overwrite stripe disappears with the priority change. These are
  the same default game view, not a special simplified render.
- `ghost-ground-after.png`: an additional actual-game spectator view at eye
  height (`--spectator --ghost-near --pitch=-6`). The foreground zombie correctly
  occludes the ghost, whose lower edge meets the real grass. This capture exited
  successfully but reported ObjectDB/resources still in use during shutdown;
  neither the focused render test nor the normal soccer capture reported those.
- `occlusion-before.png`, `occlusion-after.png`, `occlusion-occluders.png`: focused
  GPU regression images. One large-bounds vegetation draw contains both a distant
  green surface and a foreground green strip, with a separate opaque red strip.
  A translucent white proxy uses the production ghost material setup. At priority
  0, distant green overwrites the proxy; at priority 1, it blends correctly. The
  foreground foliage and opaque strip pixels exactly match the ghost-hidden
  reference within the test tolerance.

The focused regression models grass's alpha depth-prepass ordering with a
StandardMaterial3D; it does not execute the production compute-generated blade
shader or establish every partially covered MSAA edge case. The actual game
captures verify the reported distant-grass defect. Motion was not smoke-tested.
