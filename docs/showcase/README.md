# Showcase

Real output of the game, kept as evidence: adventures written by the forge and sessions played against the live DM.
Nothing here is edited by hand. How the forged adventures were timed and compared: `docs/research/dm-latency.md`,
section 6.

## Adventures (`adventure-<seed>.json`)

Each is an adventure bible: the DM's private situation (people with wants, places, secrets with clues, clocks,
endings as conditions), built on an oracle hand drawn by the engine's dice. Play one with
`dm new --bible docs/showcase/adventure-<seed>.json --seed <seed> --hero "…"`.

**wow-001 — the frozen canal** (Opus, high effort). A winter caravan is iced in at a barge community whose well
warden keeps twenty-two travellers from leaving by feeding them: every kindness is entered in an account of thanks
that nobody can pay off. The census-taker counts bunks, the captain who hired the party turns out to be the warden's
twin, and the warden is right to fear the company that wants her well. Bawdy and warm; the antagonist is a kind tyrant.

**wow-002 — the island of two banks** (Opus, high effort; three drafts). The last ferry has gone and ice will shut the
island for eleven weeks. The party has inherited a small plot from an old wagon-mate who told splendid lies about
them, and wakes to find the boundary stones moved in the night, so that their camp lies on the wrong side of a line
that discharged soldiers of two armies have glared across for eight years. A pilgrim leader who never tells a lie has
announced, truthfully, the hour at which she will stop every mill wheel on divine command she privately hopes is
false; the judges plan a peace that costs one woman the memory of her home (a festival mask that erases one thing each
time it is worn); and the keeper of the mill leat, whom everyone has agreed not to hear, holds a lease that outranks
both banks and the party's plot. Sardonic and warm; six endings, from pooled winter stores to a front line reopened.

**wow-003 — the quarry and the washing night** (Opus, medium effort; two drafts). The party wakes on a common outside
a stonecutters' hamlet to find the boundary stones forty paces from where they stood at dusk, turf unbroken, and their
camp now on pit-ground where anything left at the dawn bell is forfeit; half the hamlet stares because the party's
fighter has the face of the luckiest man in the quarry, buried eleven days ago. Quarry families by day and river
families by night share the pit by the bell and have never met. A mapmaker whose maps come true is finishing a revenge
she stopped enjoying years ago, by kindly emptying four posts and filling them with grateful people; the fourth mark
rides on a queen bee and her hive, which can be given or stolen but never sold. Two accounts of an old death are both
true, of two different nights. Gossipy and earnest; five endings, from a river that moves its bed to eleven names read
aloud.

The three share no premise, antagonist, place set or central object. They do share habits worth knowing about: wow-002
and wow-003 drew the same opening element (boundary markers moved in the night), because `dm forge` draws without the
history of earlier hands, and wow-002 echoes the example bible it was shown (a pie, caraway, someone counting people
off a list, the nickname "Dumpling").

## Sessions

- `session-social.md`, `session-action.md`, `session-combat.md` — short scripted sessions on wow-001 with the first,
  single-call turn protocol.
- `session-long-a.md` — 42 turns, a simulated negotiator, before the long-play fixes; its audit is appended (the DM
  denies a fact it narrated thirty turns earlier: the finding that led to the memory fixes).
- `session-long-b.md` — 44 turns, a simulated bully with a recruited companion: checks with stakes, a companion who
  objects, two clocks advancing; its audit is appended.
- `session-long-c.md` — 32 turns, the negotiator again after the later fixes (cut short of the 40 planned); its audit is
  appended. Scores 3/3/3/4/3, no better than A. No dice were rolled and no secret came out; two of the five major
  findings were fixed afterwards, two are open (a deadline and a thread that nobody mentions again), one was wrong.
- `session-the-loaf-and-the-lock.md` — four parts of one campaign, 2026-12-29: two secrets come out and the hero reaches
  level 2. Two parts are a model player; the two confrontations are lines written by the developer.
- `session-the-bridge.md` — one campaign, 2026-12-30: a fallen bridge, an arrest by force and a confession in irons. The
  player's lines are the developer's; the page says what was replayed and why.

The players of the long sessions are a model playing a persona (`evals/sim/`), not people.
