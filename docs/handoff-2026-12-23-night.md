# Handoff 2026-12-23, night

Follows `docs/handoff-2026-12-23-evening.md` (its "Waiting for the user" and "Careful" still hold; decisions, taste and
working style are in `docs/handoff-2026-12-23-time-of-day-and-clouds.md`). All work is committed on `main`, nothing pushed
(the user pushes). No agent is running. Left in the tree on purpose: the user's `movie_file` lines in `project.godot`
(never commit them), and `scripts/PostEffect.cs.uid`, untracked, probably forgotten in 69bf663; the user has been told but
has not said what to do with it.

Read first: `CLAUDE.md`, then `docs/clouds-realism-todo.md` (the plan, with reasons and findings).

## Done since the evening

- **Bounced light inside the clouds** (18cb7b0): F7 "bounced light in the clouds", `--cloud-bounced-light=`, 0.07 ms,
  off by default. The user: hardly more than a brightness curve. Measured, and mostly true. It stays off and is not tuned
  further until the reference exists. Notes: `docs/perf/2026-12-23-cloud-bounced-light/`.
- **Plan for realistic clouds** written with the user: `docs/clouds-realism-todo.md`, section G of
  `docs/tasks-2026-12-23.md`.

## Next

The user agreed to the plan's content and said not to start yet; the go for the first step was asked for, not given.

1. **Step 2.1, short test:** how much cauliflower is already in the noise, with octave warp and curl off, a sharper edge
   and short steps. Pictures for the user.
2. **Part 1, path-traced reference,** picture A first (the game's own shapes).
3. Then the order at the end of the plan. Eye adaptation weighted to the centre and the bench at fixed headings wait.

## What the user wants

- The reference: the highest fidelity we can reach in Godot, at any cost, minutes per still are fine.
- The goal is crisp cauliflower detail down to metres on large cumulus. Today's wispy look stays, is realistic for
  everyday clouds, and must remain switchable.
- Honest judgement: they saw through a weak effect that was reported as a success. Before calling a look change good, check
  whether something much simpler (a curve) gives the same picture.
