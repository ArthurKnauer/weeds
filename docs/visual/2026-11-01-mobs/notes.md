# Mobs: first look (docs/mobs.md, task 4)

The `Mobs` node (`scripts/Mobs.cs`) draws the wandering capsules with one
MultiMesh. All images are 1600x900, `--fixed-fps 60`, default spawn pose,
taken 4 s after start (`--screenshot`).

| image | run | shows |
|---|---|---|
| `mobs-default.png` | default (50 mobs) | five or so mobs as dots at 60–200 m, half hidden in the grass |
| `mobs-1500.png` / `.jpg` | `--mob-count=1500` | mobs from ~15 m outward; the eyes read as white dots with dark pupils, mobs seen from the side show them on the side |
| `mobs-1500-no-grass.png`, `-crop.jpg` | same, grass and flowers hidden by a temporary line in `AppCommands._Ready` (not committed) | the capsules' rounded feet sit on the terrain: none floats or is sunk |
| `no-mobs-before.png` / `no-mobs-after.png` | the commit before the node (stashed) / `--no-mobs` | the pre-mob look |

Diffs (ImageMagick `compare -metric AE`):

| pair | pixels differing |
|---|---|
| no-mobs before / after | 0 |

`--no-mobs` leaves the frame identical to the build without the node.

Facing the walk direction can't be seen in a still: the unit test
*an instance packs in Godot's MultiMesh layout* checks that the instance's
+Z (the eyes) points along `MobBrain.Forward(heading)`, the walk direction.
The motion is for the user to judge in the game.

## Tuning panel (task 5)

`tuning-mobs.png` (local, gitignored; `tuning-mobs-crop.jpg` is the panel,
committed): `-- --windowed --tune=world --screenshot=…`, the default spawn
with the F7 panel open on the World tab. The tab replaces *Rocks* (a twelfth
tab would not fit the tab bar, which the eleven fill edge to edge) and holds
the mobs first (on by default; all 19 rows fit without scrolling) and the
boulders below (off by default; the tab scrolls to them). No row, label or
tab overflows.

**Superseded the same day:** the mobs got their own **Mobs** tab after
*Rocks* (restored), `--tune=mobs`; `tuning-mobs-tab.png` and
`tuning-rocks-tab.png` (local). The tab bar never clips: the panel widens
to the left for a twelfth tab (about 710 px instead of 550 at 1600x900).
Sections: population, spawning, walking, what next, action lengths, turn
angle, cost (CPU); the last scrolls into view.
