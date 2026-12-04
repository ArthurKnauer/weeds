# Emergent wildlife: research notes

Inspiration for animals on tundra, prairie and open plains: birds, rodents,
grazing herds, packs (wolves), solitary predators (big cats, bears). Each
animal has its own routine, goals and history, and animals react to each
other, not only to the player. The goal is emergent, sometimes unexpected
behaviour, not strict realism.

No single paper covers exactly this. The useful ideas are spread over game AI
postmortems, research on simulated animals, ecology models and a few games.
Most game sources are developer interviews and postmortems. The
peer-reviewed sources are the ethology, swarm, ecology and alibi papers.

## 1. Games that kept their NPCs alive when the player wasn't looking

- **Lure of the Temptress / Virtual Theatre (Revolution, 1992).** Characters
  walked the world on their own daily schedules, even off-screen, with
  behaviour scripts tied to places. Its known weakness: if another character
  blocked an NPC for a few seconds, the NPC dropped its routine and went to
  the nearest place it had a script for. Fixed schedules break as soon as
  agents get in each other's way.
  ([Wikipedia](https://en.wikipedia.org/wiki/Virtual_Theatre),
  [HG101](https://www.hardcoregaming101.net/lure-of-the-temptress/))
- **S.T.A.L.K.E.R. "A-Life" (GSC, 2007).** The closest match to this project's
  scale problem. Agents near the player (about 150 m) run in full detail.
  Agents farther away run a cheap "offline" simulation on a coarse graph,
  where they still travel, fight and trade. The lead AI programmer calls
  offline mode a level of detail of online mode. In S.T.A.L.K.E.R. 2, the
  switch between the two modes reportedly broke, which shows how fragile that
  hand-off is.
  ([interview](https://www.gamedeveloper.com/pc/interview-inside-the-ai-of-i-s-t-a-l-k-e-r-i-),
  [A-Life 2.0 issues](https://gamingbolt.com/s-t-a-l-k-e-r-2-heart-of-chornobyls-a-life-2-0-isnt-working-heres-why))
- **Ultima Online's resource ecology (1997).** Grass fed rabbits, rabbits fed
  wolves, and animals levelled up. In alpha testing, rabbits levelled up
  enough to kill wolves and even strong players. The ecology collapsed at
  launch. Raph Koster blames a closed resource loop (everything was spawned
  from a fixed pool), not players over-hunting. **Lesson: keep the loops
  open**, with regrowth and animals migrating in from outside.
  ([Koster: resource system](https://raphkoster.com/?p=517),
  [part 2](https://www.raphkoster.com/?p=519),
  [part 3](https://raphkoster.com/?p=520),
  [Did players destroy the UO ecology?](https://www.raphkoster.com/?p=46439),
  [MIT Tech Review](https://www.technologyreview.com/2023/02/17/1068027/ultima-online-oldest-metaverse/amp/))
- **Red Dead Redemption 2 (2018).** It has around 200 species, packs of
  predators, and carcasses that draw scavengers. Little of its technical
  design has been published. A GDC talk on how its animals were built is
  announced for March 2027.
  ([GDC](https://gdconf.com/article/learn-how-rockstar-breathed-life-into-the-wildlife-of-red-dead-redemption-2-at-gdc/),
  [virtual ecology article](https://phys.org/news/2018-11-red-dead-redemption-virtual-ecology.pdf))
- **Not checked in this research (worth reading):**
  - Dwarf Fortress: the world is simulated first, so history exists before
    the player arrives.
  - Shadow of Mordor's Nemesis system: individuals remember grudges, so
    encounters have a history.
  - Creatures (Steve Grand): animals with simulated brains and body
    chemistry.
  - The Sims' "smart objects": objects advertise which needs they satisfy,
    so new behaviour comes from adding objects rather than changing agents.
  - Utility AI (Dave Mark).
  - GOAP (Jeff Orkin, F.E.A.R.).

## 2. Research on simulated animals

- **Blumberg, "Old Tricks, New Dogs: Ethology and Interactive Creatures"
  (MIT 1996), and "Action-Selection in Hamsterdam" (1994).** Behaviours
  compete for control, with explicit inhibition and fatigue. Animals then
  finish what they start but still get bored and switch. This is the best
  basis known here for making an animal's behaviour read as natural.
  ([thesis PDF](https://characters.media.mit.edu/Theses/blumberg_phd.pdf),
  [Hamsterdam](https://www.cs.princeton.edu/courses/archive/spr01/cs598b/papers/blumberg95.pdf))
- **Couzin et al. 2002, "Collective memory and spatial sorting in animal
  groups".** Each animal follows simple rules: keep away from very close
  neighbours, line up with nearby ones, move towards distant ones. Small
  changes to those rules switch the whole group between a swarm, a torus and
  a column moving in one direction. The same rules can give different group
  behaviour depending on what the group did just before. That makes it a
  cheap source of herd behaviour players can't predict.
  ([PDF](https://www.cs.princeton.edu/courses/archive/fall24/cos597C/bib/couzinKJRF.pdf))
  - Not checked here: Couzin et al. 2005, "Effective leadership and
    decision-making in animal groups on the move", shows that a few animals
    that know where to go can steer a whole herd.
- **Selfish herd and predator confusion.** Herds form because each animal
  tries to put others between itself and the predator (Hamilton 1971). The
  way predators attack decides how tightly prey bunch together, and a
  predator confused by a crowd makes swarming pay off.
  ([selfish herd evolution](https://arxiv.org/pdf/1310.6012),
  [predator confusion](https://ar5iv.labs.arxiv.org/html/2209.06338))
- **Landscape of fear.** Prey avoid places where they feel at risk, not only
  places where predators actually are. A caribou model treats this perceived
  risk as a map over the terrain.
  ([caribou model](https://www.umt.edu/ungulate-ecology-lab/files/ecocomplex_semeniuk_caribou-abm-2013.pdf),
  [evolved fear rewards, 2025](https://arxiv.org/html/2507.09992v2))
- **Sunshine-Hill & Badler, "Perceptually Realistic Behavior through Alibi
  Generation" (AIIDE 2010).** Distant agents get no detailed simulation. When
  the player looks at one closely, the game invents a believable reason (an
  "alibi") for what it is doing. This complements the S.T.A.L.K.E.R.
  approach. ([paper](https://ojs.aaai.org/index.php/AIIDE/article/view/12389))
- **Generative Agents (Park et al. 2023, "Smallville").** LLM-driven
  villagers, each with a memory stream, reflection and daily planning. From
  one seeded intention (one agent wants to throw a Valentine's party), the
  others spread invitations and showed up. An LLM is overkill for animals,
  but the structure works without one:
  - remember events,
  - turn them into beliefs ("the river ford is dangerous"),
  - plan the day from those beliefs.

  ([arXiv 2304.03442](https://arxiv.org/pdf/2304.03442v2))
- **Evolving creatures**
  ([Ecosystem](https://store.steampowered.com/app/1133120),
  [neural evolution devlog](https://gamedev.net/blogs/entry/2263765-implementing-neural-evolution-for-generic-species-in-unity)).
  Bodies and brains evolve, so behaviour is genuinely emergent. It is hard
  to steer and hard to read, so it is probably wrong for a world meant to
  look natural.

## 3. Real animal interactions to borrow

The most surprising emergent stories come from species reacting to each
other's side effects. Most of these work from a single shared signal (see
section 4, point 1):

- **Ravens follow wolves to kills.** Raven calls then lead bears and other
  scavengers to the carcass. Real wolves have more members partly to lose
  less meat to ravens.
- **Stealing kills.** Bears push wolves off carcasses, and hyenas and lions
  steal from each other. A carcass becomes a contested place with its own
  fights.
- **Coyotes and badgers hunt together.** The badger digs and the coyote
  waits at the burrow's other exits.
- **Small birds mob predators.** Hawks and owls get chased off, and the
  mobbing announces the predator's position to everything nearby.
- **Animals listen to other species' alarm calls**, so one lookout warns all
  of them.
- **Prairie dog towns reshape the land.** Bison graze on them, burrowing owls
  nest in old burrows, and ferrets and hawks hunt there.
- **Deer survive in the gaps between wolf territories.** Wolves avoid the
  border zones, so prey live there. Prey hotspots then come from the
  predators' politics, not from anyone placing them.
- **Bigger groups mean less vigilance each.** In a large herd each animal can
  graze more and look up less, which gives it a reason to stay in the herd.
- **Foraging theory.** Animals leave a patch when it yields less than moving
  on would ("marginal value theorem"). Animals spread out over patches so
  that each gets an equal share ("ideal free distribution"). Together these
  make grazing animals spread over the plains in shifting patterns.

## 4. How the pieces fit together

1. **Shared maps instead of messages between animals.** Animals react to each
   other mainly through layers on the world:
   - grass biomass (eaten and regrowing),
   - scent and territory marks,
   - fear (where kills and sightings happened),
   - carcasses,
   - noise and alarms.

   One animal changes a layer and another reacts to it. This is how ants
   coordinate ("stigmergy"), and it scales to large numbers.
2. **Things advertise what they offer** (Sims smart objects). A carcass
   offers food to scavengers, tall grass offers a hiding place, a limping elk
   offers an opportunity to wolves. A new species then mostly means new
   things it advertises or reacts to.
3. **Choosing actions:** score each option by how much it serves the
   animal's needs (utility AI), with Blumberg's inhibition and fatigue added
   so animals stick with a choice but still change their minds.
4. **Groups as their own entities.** A herd or pack has its own goal (where
   to go), its own leaders and memories (the good winter range, the
   dangerous ford). Couzin's rules move the individual animals. Solitary
   animals are simply a group of one.
5. **Individuals with a history.** Give animals names and a short memory of
   what happened to them: scars, losses, rivals, territory boundaries, known
   dens and water holes. This is what makes the player notice "that's the
   one-eyed bear that took the wolves' kill".
6. **Simulation level of detail.** Near the player, simulate every animal.
   Farther away, simulate only groups moving over a coarse graph
   (S.T.A.L.K.E.R.). Beyond that, track only population numbers per region,
   and invent an alibi when the player comes close. Moving between levels
   needs a defined state conversion, which is the step that broke in
   S.T.A.L.K.E.R. 2.
7. **Open loops and limits** (the Ultima Online lesson). Grass regrows,
   animals migrate in at the map edges, and populations have soft limits, so
   no single event or player can wipe out the ecosystem.
