# Motes off by default (2026-12-22)

The dust motes are hidden in `scenes/main.tscn` (`visible = false`): their
lighting looks wrong and distracts from the grass and cloud work (20a68c5).

- Default pose, 1600x900, motes shown (`meadow-before.png`) vs hidden
  (`meadow-after.png`): about 70 pixels differ (`magick compare -metric AE`),
  all from the motes, the only thing changed between the two.
- Smoke step `motes` (shows and restarts them first): passed.
- No bench run.
