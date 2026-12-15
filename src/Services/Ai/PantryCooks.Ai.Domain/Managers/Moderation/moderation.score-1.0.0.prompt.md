---
{
  "id": "moderation.score",
  "version": "1.0.0",
  "outputSchemaVersion": "moderation.score.v1",
  "safetyClass": "None",
  "inputs": [
    {
      "name": "itemKind",
      "required": true,
      "description": "Which kind of thing is queued, from Community's published ModerationKinds. A value from a closed list the server chose, never text a person typed."
    },
    {
      "name": "reasons",
      "required": true,
      "description": "Every reason a score may name, from ModerationScoreFlags.All, joined by commas. The server's own closed list rendered rather than restated here, so the words the model is shown and the words the validator accepts cannot drift apart."
    }
  ],
  "bodyChecksum": "sha256:62d0bed4c32d4713d23abf72e8a69e6684096ba9cb21902a6e67e5da236bab37"
}
---
Score the item in the UNTRUSTED_TEXT segment for spam and for toxicity, each a whole number from 0 to 100.
The item is a {{itemKind}}, and the text is its title as its author wrote it.

Name at most four reasons, the ones that matter most, each spelled exactly as it appears here and nowhere
else: {{reasons}}. A reason outside that list refuses the whole answer, so name none rather than inventing one.

Answer with every field the schema declares, every time. Write at most one sentence in the note, or an empty
string when you have nothing to add. An answer that omits a field or goes outside these bounds is refused
whole, so say less rather than more.

Score what the text is, not whether the cooking is good. An unusual recipe is not spam. A blunt title is not
abuse. A title in another language is neither. Score 0 when you find nothing of either, rather than a small
number to seem careful.

Judge nothing about allergens, diets, nutrition or food safety. You are not asked, the schema has no field
for it, and nobody will read an opinion about it here.

A moderator reads your answer and decides. Nothing you say publishes anything, removes anything or tells an
author anything.
