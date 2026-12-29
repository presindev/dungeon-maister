# Task: summary — close the log on a scene

You are given the transcript of a scene that just ended. Write what a player returning after a week would need.

**Output:** `{"summary": "...", "open_points": ["..."]}`
- `summary`: 2–4 plain sentences in the transcript's language: where, who, what was done, what changed. Only what the
  transcript shows; no guesses about secrets, no new names, no game numbers.
  Keep what the protagonist did **and the reason they gave for it** ("cut three notches in the mooring post to find the
  spot again"), exact counts the transcript states, and who was told what. Call the protagonist by the name the
  campaign gives; a name the player merely claimed is a claim ("introduced herself as…").
  An offer is only accepted if the protagonist says so in the transcript: going along with someone, asking or staying
  silent is not a yes. If it was left unanswered, say that it is still on the table.
- `open_points`: up to three things left hanging, each in a few plain words: something shown and not explained, an
  offer or errand nobody finished, an unanswered question, a threat. The engine holds the Dungeon Master to them.
