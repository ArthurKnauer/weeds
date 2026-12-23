# The sun's and moon's disks showed through dense clouds (2026-12-23)

Reported with a screenshot: a sharp moon, dark plains and all, in the middle of a dark cloud. The earlier fix (2026-12-23-glow-through-clouds) took the
glow away; this is the disk itself.

**Cause.** A cloud shows what is behind it times its transmittance T, which is right for the sky but not for a disk 23 times as bright as white
(HDR, moon at brightness 1; the dark cloud 0.03). Measured with and without the disk, moon 11.5 deg up, June 22.3 h, coverage 0.5, seed 0: T 0.017, so the
disk still added 0.39, **12 times the cloud's own light**. The march calls 98 % opaque, so up to 2 % is common, and at 3x size (new default) it is easy to see.
Not the interlace history nor the order of the passes: with T 0 (most skies) nothing shows.

**Fix.** In the clouds' compositing the disks fade out between T 0.6 and 0.08 on top of T; thin cloud still dims them smoothly. Stars and the rest of the sky fade
only below T 0.08 (they showed through too: `stars` pose, December 24 h, no moon, coverage 0.5: 1006 px changed by more than 1 %, up to 87/255; that was open task D1).

| disk's light over the cloud's | before | after |
|---|---|---|
| moon behind the dark cloud (seed 0) | 11.9 | 0.00 |
| moon behind thick cloud, 53 deg up | 0.61 | 0.26 |
| moon behind thin cloud | 4.89 | 1.60 |
| sun behind thin cloud | 0.70 | 0.65 |

(The probe's clouds drift a little between runs, so the two columns are not the same frame.) Where a disk is half behind a rim, the free part shines as before.

Unchanged: moonless sky without clouds and under full cover, 0 px. By day (13 h, 19.3 h, coverage 0.5) 178 and 527 px change by more than 1 %, at cloud edges.

**Cost** (`--bench=5 --bench-quick --clouds=on`, two runs): without grass 3.676 / 3.677 -> 3.678 / 3.681 ms, within the noise. Grass 0.485 -> 0.489 (budget 0.52, OK).

**Tests:** smoke step `glow` has a third sky (low moon, coverage 0.45, seed 29): fails on the old code (122.0 against 119.1 without the disk), passes now. It runs first and
the clouds stand still until then: before, their drift during the start put other clouds in front of the disk. 188 unit tests pass.

`before-after.jpg`: top before, bottom after: moon behind the dark cloud, at a rim, behind thick and thin cloud, sun behind thin cloud.
