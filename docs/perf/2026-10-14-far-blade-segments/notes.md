# Fewer segments for far blades

**Change:** review item 4. Every blade had 5 segments (12 vertices), even at
150 m where it is 1-2 px wide. LOD levels are separate MultiMeshes, so
`GrassField` now gives levels that are never used closer than
`FarBladeDistance` (25 m) a blade mesh with `FarBladeSegments` (2) segments.
`LodStartDistance` (moved from `GrassDistances`, which now calls it) gives
the distance where each level starts; the distance markers name the level
where blades lose segments. With the scene's settings, LOD 3 onwards
(32 m and further) uses the 2-segment mesh.

New tests: `LOD start distance inverts the density curve`, `Far LOD levels get
the coarse blade mesh`.

**Bench:** `--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800, 1600×900,
default spawn. GPU medians, two runs each; noise about 0.01 ms.

| variant                   | grass ms      | pixels > 16/255 changed |
|---------------------------|---------------|-------------------------|
| before: 5 segments        | 1.624 / 1.620 | –                       |
| **after: 2 far segments** | 1.400 / 1.404 | 1 974                   |
| 1 far segment             | 1.333 / 1.337 | 7 148                   |

Frame without grass: 1.233 ms in every run. Grass is 14 % cheaper with 2
segments. One segment saves another 0.07 ms, but a straight blade loses its
curve and changes more pixels; it is a setting (`FarBladeSegments`) if wanted.

**Image:** 34 325 of 1.44 M pixels differ (max 63/255), all in the far band
near the horizon (rows 373-455): single pixels where a far blade's outline
moved. `horizon-before-after-diff.png` shows that band enlarged 3x: before,
after, and the difference x4. Before and after look the same.
