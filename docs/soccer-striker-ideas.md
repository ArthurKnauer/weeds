# Stronger strikers: ideas

The NPC strikers are too weak in front of goal: they shoot at the goalie and
never outsmart it. Today a shot (`SoccerPlay.ChooseShot`) aims at the most open
of 8 points across the mouth (margins against the opponents and the goalie,
capped at 2 s, jittered by `ScoreJitter`) when the dribbler decides, and keeps
that aim through its wind-up while the goalie moves on.

Ordered roughly from simplest to most work. **1** is being tried first
(docs/tasks-2026-11-07.md, task 6).

1. **Late aim.** Re-pick the corner at the kick's contact, against where the
   goalie is *then* and where it is heading (its velocity times its reaction),
   not where it was when the wind-up began. The shot goes for the side the
   goalie can't reach in time, just inside the post. Cheap, and it is the base
   for the feint (2).
2. **Feint.** Sometimes (a chance per shot, more for a calm striker) wind up
   facing one corner so the goalie commits to it, then switch to the other at
   contact. Needs 1 to switch; the goalie already reads the shot from the
   kicker's facing/aim.
3. **Aim away from the goalie's reach, vary the height.** Score the mouth
   points by how far outside the goalie's reach (dive plus jump) they are, not
   only open/not. High shots only beat it off to the side: directly above it,
   nothing that fits under the bar is out of its reach (ball radius counts).
4. **Chip a goalie who comes out.** Exists (`ChipDepth`); tune it so it
   happens when the goalie rushes a one-on-one.
5. **Square pass in the box.** When the goalie commits to the striker, pass
   across to a team-mate with an open goal.
6. **Round the goalie** one-on-one: dribble past it to the side it leaves open.
7. **Crosses and cut-backs** from the wing into the box, finished with headers
   (headers exist).
8. **Follow up shots.** A second striker runs in behind every shot for the
   rebound.
9. **Better runs.** Time runs behind the last defender to arrive as the pass is
   played.
10. **First-time shots** when the lane is open, instead of a touch first.
11. **Composure per player.** Shot accuracy and feint chance vary with each
    player's stats, so some strikers are clinical and some aren't.
