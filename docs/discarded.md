# Tried and discarded

Features that were built, tried in the game and removed, with why. Before
reviving one, read why it went.

## Wind fold: bent blades shaded as folded over their face (2026-10-18)

**Goal.** The turn into the wind (`wind_turn`) turns each blade's face
toward the wind in gusts, so under the sun many blades catch highlights
together: the field glitters as a gust passes. But together with
`view_thicken` it flickers: a blade the turn sweeps through edge-on has its
drawn width axis mirrored and its face flipped, so it jumps between its lit
and its shadowed side. The fold was meant to give the same glitter without
turning any geometry.

**What it did.** A blade bent across its face was shaded as if it had
folded over it. After the visible face was picked, its normal blended toward
the upper-face normal of a blade bent the same way, `up - along * along.y`,
by `wind_fold_amount x |bend direction . width axis| x sin(lean)^wind_fold_power`.
Only the shading changed, so nothing flipped. First linear in the lean
(amount 1), then squared (power 2, amount 2) so slightly bent blades would
stay as they were. Notes and bench: `docs/visual/2026-10-18-wind-fold`.

**Why it went.**
- It brightened every blade tip. Any bent blade got a share of the upward
  normal, so the whole field became lighter rather than the gusts standing
  out. Squaring the lean moved some of the change to the strongly bent
  blades but kept the field's mean lightening (1.3/255 in the spawn view).
- It did not make the field glitter under the sun, or nowhere near as much
  as the turn. The turn changes which way each blade's face points, so
  blades swing into the sun's reflection angle one after another and
  sparkle. The fold only tilts normals toward the sky, the same way for
  every blade in a patch: a soft overall lightening, not glints.

**What remains.** `wind_turn` stays, off by default (key 4, F7 → Wind →
Blades), until something solves its fight with `view_thicken`. The gust
shine tilt (`field_tilt`) went at the same time
(`docs/visual/2026-10-18-drop-fold-and-tilt`).
