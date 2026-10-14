# Project rules

## Performance changes: measure before and after

Every change made for performance gets a before/after GPU measurement, run the
same way both times:

1. **Before** touching code, record the baseline:
   ```
   dotnet build
   <godot> --path . --fixed-fps 60 --disable-vsync -- --bench=5
   ```
   Run it twice: the two runs show the noise (usually ~0.01 ms).
2. Apply the change.
3. Run the bench twice again and **check the output for shader errors**. A
   shader that fails to compile draws nothing and looks like a huge speed-up
   (e.g. `return` is not allowed in `vertex()`).
4. Take a before and an after screenshot with the old and the new code
   (`<godot> --path . --fixed-fps 60 -- --screenshot=<path>`) and save them
   as `docs/perf/<yyyy-mm-dd>-<short-slug>/before.png` and `after.png`, with
   a short `notes.md` beside them: what changed, the bench numbers (setup,
   before/after table, noise) and the image diff. Diff
   the two: identical builds match pixel for pixel, so any difference is
   real and must be explained unless the change is meant to alter the image.
5. Report a before/after table (feature cost, frame with and without the
   feature) plus the noise and the image diff.

`docs/perf/` has a `.gdignore` so Godot does not import the screenshots.

`--bench=5` (`scripts/PerfPanel.cs`) measures the Grass node: 5 s with it,
5 s without, 5 s with it again, GPU medians. When optimising another feature,
extend the bench to toggle that feature rather than measuring by hand.

`--fixed-fps 60` keeps runs deterministic (wind, shader `TIME`); all seeds are
fixed, including the mote particles. The bench disables player input, so
don't move the camera between runs or change the spawn pose.
