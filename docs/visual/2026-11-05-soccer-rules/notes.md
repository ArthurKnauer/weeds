# Soccer field, player and restarts — 2026-11-05

Local screenshots (1600×900):

- `player-team.png`: default team camera (`--team=zombie`), a normal team slot,
  short pitch grass and concise soccer controls.
- `menu-team.png`: Esc → Match, team selection and charge/kick/slide instructions.
- `match-top.png`: 75-second spectator match on the level pitch.
- Pitch comparison: `../../perf/2026-11-05-soccer-pitch/pitch-before.png` and
  `pitch-after.png`, identical camera and capture time.

The 75-second match logged 1 goal, 7 accepted passes, 9 accepted kicks,
6 lobs, 32 team-to-team possession changes, 1 slide and 1 body tackle.
Passes mean accepted kicks with a named receiver, not completed receptions.
A goal-kick delivery seen at 30 seconds had resumed open play by 45 seconds;
the match was still playing at 75 seconds.

Regression coverage follows actual ghost delivery through the NPC's kick
back into play, then a front-entry goal and return of that same body/id to
centre. Also covers awards at both ends, taker waiting/authorization,
human team-slot selection, hold/release and camera loft, slide cooldown,
team switching during recovery, kick-off restrictions and time freeze.

No emulated-input smoke test or motion recording was run, per project rules.
Play with WASD + mouse, hold/release LMB, RMB slide, Esc → Match. Check the
snow-angel charge while moving, low/lob aim, touchline restart positioning,
visible scored-ball collection, the silent ghost and Death's ground patrol.

Final checks: build clean; full suite 255 pass with the two existing failures
(grass-cut folded quad, gait cadence). After correcting menu startup sync,
all 7 focused soccer rule tests pass, including actual selector-driven team
change. The refreshed menu screenshot shows Zombies in both the selector
and the HUD. Final bench runs have no shader or invalid-transform errors;
some diagnostic scene exits still report ObjectDB/resource cleanup warnings.
The unit suite deliberately logs the invalid `--mob-kind=ghost` case.
