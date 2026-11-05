# Slide tackles, 2026-11-05

`slide-pose.png`: real game rig at about 0.25 seconds into a forced slide,
using the diagnostic fixture. Hips down, torso back, right leg extended;
grass partly occludes the limbs. Animation/recovery timing remains for the
user to judge in play.

`tuning-slide.png`: F7 Mobs/Soccer with the Slide tackles section exposed.
All eleven controls fit without clipping; other sections collapsed for QA.

`match-top.png`: final view of the unforced 75-second match with NPC tackles.
PNG files stay local, following this repository's visual-artifact rules.

No rendering/shader changes; no GPU performance claim or benchmark.

Final verification: build clean; 252 tests pass, the existing gait-cadence
and grass-cut-geometry failures remain. Match: 75 s, 0 goals, 8 accepted
passes (all lobs), 37 possession changes, 4 slides, 4 ball knockaways,
2 body stuns. This checks active play/tackles, not completed-pass rate or
scoring balance.
