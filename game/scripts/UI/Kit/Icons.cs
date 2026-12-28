using System.Collections.Generic;
using Godot;

namespace DmGame.UI;

/// <summary>
/// The game's icon set: one compact family drawn on a 24×24 grid with a 1.7 px round stroke (a few solid shapes),
/// authored as SVG path markup below and rasterised at run time in white so widgets can tint them. Add an icon by
/// adding a row to <see cref="Paths"/>; ids are lower_snake and stable (view models refer to them by id).
/// Ids follow the rules vocabulary where one exists: conditions, damage types, spell schools and abilities use
/// their SRD names, so <c>Icons.Get(condition.Id)</c> works without a mapping table.
/// </summary>
public static class Icons
{
    // Stroke markup: "d" strings separated by '|' ; a leading '*' makes that sub-path filled instead of stroked.
    static readonly Dictionary<string, string> Paths = new()
    {
        // ── Action economy ──
        ["action"] = "*M12 3.2a8.8 8.8 0 1 0 0 17.6a8.8 8.8 0 0 0 0-17.6z",
        ["bonus"] = "*M12 3.5l9 16.5h-18z",
        ["reaction"] = "*M12 2.8l9.2 9.2l-9.2 9.2l-9.2-9.2z",
        ["movement"] = "M5 19c0-4 1-6 3-8l1-6h4l.5 5c2 .5 5.5 2 5.5 5v4z|M5 16h14",
        // ── Combat verbs ──
        ["attack"] = "M19.5 4.5l-10 10|M19.5 4.5l-4 .5l-8.5 8.5l3.5 3.5l8.5-8.5z|M6 12l6 6|M7.5 16.5l-3 3",
        ["ranged"] = "M6 3c7 2 9 9 9 9s-2 7-9 9|M6 3v18|M3 12h17|M17 9l3 3l-3 3",
        ["spell"] = "M12 3l1.8 5.4l5.4 1.8l-5.4 1.8l-1.8 5.4l-1.8-5.4l-5.4-1.8l5.4-1.8z|M18.5 15.5l.7 2l2 .7l-2 .7l-.7 2l-.7-2l-2-.7l2-.7z",
        ["dash"] = "M3 8h7|M2 12h6|M4 16h5|M12 6l6 6l-6 6|M17 6l4 6l-4 6",
        ["disengage"] = "M14 5l-7 7l7 7|M7 12h10c2.5 0 4-1.5 4-4",
        ["dodge"] = "M4 18c2-9 9-12 16-10|M16 4.5l4.2 3.5l-3.7 4|M4 22h7",
        ["help"] = "M12 20s-7-4.2-7-9.5a3.8 3.8 0 0 1 7-2a3.8 3.8 0 0 1 7 2c0 1.5-.5 2.8-1.3 4|M15 17h6|M18 14v6",
        ["hide"] = "M3 3l18 18|M10.6 6.2A9.8 9.8 0 0 1 12 6c6 0 9.5 6 9.5 6a16 16 0 0 1-2.6 3.3|M6.5 7.6A15.5 15.5 0 0 0 2.5 12S6 18 12 18c1.6 0 3-.4 4.2-1|M9.8 10a3 3 0 0 0 4.2 4.2",
        ["search"] = "M10.5 4a6.5 6.5 0 1 0 0 13a6.5 6.5 0 0 0 0-13z|M15.5 15.5l5 5",
        ["study"] = "M4 5.5c3-1.2 5.5-1 8 .5c2.5-1.5 5-1.7 8-.5v13c-3-1.2-5.5-1-8 .5c-2.5-1.5-5-1.7-8-.5z|M12 6v13",
        ["shove"] = "M3 12h9|M9 8l4 4l-4 4|M16 5v14|M20 8v8",
        ["grapple"] = "M9.5 14.5l5-5|M11 6.5l1.5-1.5a4.2 4.2 0 0 1 6 6l-1.5 1.5|M13 17.5l-1.5 1.5a4.2 4.2 0 0 1-6-6l1.5-1.5",
        ["item"] = "M9.5 3h5|M10 3v5.5l-4.5 8a3 3 0 0 0 2.6 4.5h7.8a3 3 0 0 0 2.6-4.5l-4.5-8v-5.5|M7.5 14h9",
        ["end_turn"] = "M6.5 3h11|M6.5 21h11|M7.5 3c0 5 4.5 6 4.5 9s-4.5 4-4.5 9|M16.5 3c0 5-4.5 6-4.5 9s4.5 4 4.5 9|*M10 18.5l2-2.5l2 2.5z",
        ["feature"] = "M12 3l2.6 5.6l6.1.7l-4.5 4.2l1.2 6l-5.4-3l-5.4 3l1.2-6l-4.5-4.2l6.1-.7z",
        ["ready"] = "M12 4a8 8 0 1 0 0 16a8 8 0 0 0 0-16z|M12 8v4.5l3 1.5",
        ["influence"] = "M4 5h16v11h-9l-4 3.5v-3.5h-3z|M8 9h8|M8 12.5h5",
        ["unarmed"] = "M7 11v-4.5a1.5 1.5 0 0 1 3 0v-1a1.5 1.5 0 0 1 3 0v1a1.5 1.5 0 0 1 3 0v1.5a1.5 1.5 0 0 1 3 0v6c0 4-2.5 7-6.5 7s-7-3-7.5-6.5l-.8-3a1.5 1.5 0 0 1 2.8-1z",
        // ── Spell schools ──
        ["abjuration"] = "M12 3l7.5 2.5v6c0 4.5-3 7.8-7.5 9.5c-4.5-1.7-7.5-5-7.5-9.5v-6z|M12 7.5v9|M8 11.5h8",
        ["conjuration"] = "M12 3a9 9 0 1 0 9 9|M12 7a5 5 0 1 0 5 5|*M12 10.8a1.2 1.2 0 1 0 0 2.4a1.2 1.2 0 0 0 0-2.4z|M17 3.5l.8 2.2l2.2.8l-2.2.8l-.8 2.2l-.8-2.2l-2.2-.8l2.2-.8z",
        ["divination"] = "M2.5 12s3.5-6 9.5-6s9.5 6 9.5 6s-3.5 6-9.5 6s-9.5-6-9.5-6z|M12 9a3 3 0 1 0 0 6a3 3 0 0 0 0-6z|M12 2v2|M12 20v2",
        ["enchantment"] = "M12 19.5s-7-4.2-7-9.5a3.8 3.8 0 0 1 7-2a3.8 3.8 0 0 1 7 2c0 5.3-7 9.5-7 9.5z|M12 11.5c1.5-1.5 3.5 0 2.5 1.8c-.8 1.2-2.5 1.2-2.5 1.2",
        ["evocation"] = "M12 2.5c.5 3.5 5.5 6 5.5 11.5a5.5 5.5 0 0 1-11 0c0-2 .8-3.5 2-4.5c.2 1.5 1 2.5 2 2.5c-.5-3 0-6.5 1.5-9.5z|M3 6l2 1|M21 6l-2 1|M2.5 13h2|M21.5 13h-2",
        ["illusion"] = "M4 6c3 1.2 5 1.2 8 0c3 1.2 5 1.2 8 0v6c0 4.5-3.5 7.5-8 8.5c-4.5-1-8-4-8-8.5z|M7.5 11c1-1 2.5-1 3.5 0|M13 11c1-1 2.5-1 3.5 0|M9 15.5c2 1 4 1 6 0",
        ["necromancy"] = "M12 3a7.5 7.5 0 0 0-5 13v3.5h10v-3.5a7.5 7.5 0 0 0-5-13z|*M9.2 10a1.6 1.6 0 1 0 0 3.2a1.6 1.6 0 0 0 0-3.2z|*M14.8 10a1.6 1.6 0 1 0 0 3.2a1.6 1.6 0 0 0 0-3.2z|M10.5 19.5v-2|M13.5 19.5v-2",
        ["transmutation"] = "M12 4l7.5 13h-15z|M12 4v-2|M19.5 17l2 1|M4.5 17l-2 1|M12 10.5a2.5 2.5 0 1 0 0 5a2.5 2.5 0 0 0 0-5z",
        // ── Conditions ──
        ["blinded"] = "M3 9c2.5 3.5 5.5 5 9 5s6.5-1.5 9-5|M12 14v3.5|M7 13l-1.5 3|M17 13l1.5 3|M3.5 12.5l-1.5 1.5|M20.5 12.5l1.5 1.5",
        ["charmed"] = "M12 20s-7.5-4.5-7.5-10a4 4 0 0 1 7.5-2a4 4 0 0 1 7.5 2c0 5.5-7.5 10-7.5 10z",
        ["deafened"] = "M7 9a5 5 0 0 1 10 0c0 3-2.5 4-3 6.5a3 3 0 0 1-5.5 1.5|M3 3l18 18",
        ["frightened"] = "M12 3a7 7 0 0 0-7 7v10l2.3-2l2.3 2l2.4-2l2.4 2l2.3-2l2.3 2v-10a7 7 0 0 0-7-7z|*M9.3 9a1.3 1.3 0 1 0 0 2.6a1.3 1.3 0 0 0 0-2.6z|*M14.7 9a1.3 1.3 0 1 0 0 2.6a1.3 1.3 0 0 0 0-2.6z|M10.5 14.5h3",
        ["grappled"] = "M9.5 14.5l5-5|M11 6.5l1.5-1.5a4.2 4.2 0 0 1 6 6l-1.5 1.5|M13 17.5l-1.5 1.5a4.2 4.2 0 0 1-6-6l1.5-1.5",
        ["incapacitated"] = "M12 3.5a8.5 8.5 0 1 0 0 17a8.5 8.5 0 0 0 0-17z|M8 9l2.5 2.5|M10.5 9l-2.5 2.5|M13.5 9l2.5 2.5|M16 9l-2.5 2.5|M9 16c2-1.5 4-1.5 6 0",
        ["invisible"] = "M12 4a4 4 0 0 0-4 4|M16 8a4 4 0 0 0-1.5-3.1|M9.5 11.5a4 4 0 0 0 5 0|M5 20c0-2 1-4 3-5|M19 20c0-2-1-4-3-5|M10.5 14.5h3",
        ["paralyzed"] = "M13 2.5l-7 10.5h5l-1.5 8.5l8-11h-5.5z|M4 5l-1.5-1.5|M20 19l1.5 1.5",
        ["petrified"] = "M8 4h8l4.5 6l-8.5 10.5l-8.5-10.5z|M3.5 10h17|M8 4l4 6l4-6|M12 10v10.5",
        ["poisoned"] = "M12 3s-6.5 7-6.5 11.5a6.5 6.5 0 0 0 13 0c0-4.5-6.5-11.5-6.5-11.5z|M9.5 13l5 4|M14.5 13l-5 4",
        ["prone"] = "M3 18.5h18|*M5.8 12.5a1.9 1.9 0 1 0 0 3.8a1.9 1.9 0 0 0 0-3.8z|M9.5 15.5h6l4 1.5|M12 15.5l2.5-3.5",
        ["restrained"] = "M12 3.5a8.5 8.5 0 1 0 0 17a8.5 8.5 0 0 0 0-17z|M6 6l12 12|M18 6l-12 12|M12 3.5v17|M3.5 12h17",
        ["stunned"] = "M12 5l1.2 3.3l3.3 1.2l-3.3 1.2l-1.2 3.3l-1.2-3.3l-3.3-1.2l3.3-1.2z|M5 15l.7 1.8l1.8.7l-1.8.7l-.7 1.8l-.7-1.8l-1.8-.7l1.8-.7z|M19 14l.7 1.8l1.8.7l-1.8.7l-.7 1.8l-.7-1.8l-1.8-.7l1.8-.7z",
        ["unconscious"] = "M4 6h6l-6 7h6|M13 11h4.5l-4.5 5.5h4.5|M18 4h3l-3 3.5h3",
        ["exhaustion"] = "M12 3.5a8.5 8.5 0 1 0 0 17a8.5 8.5 0 0 0 0-17z|M7.5 10.5h3|M13.5 10.5h3|M9 16.5c1-2 5-2 6 0|M17.5 4.5c1 1.5 1 2.5 0 3.5",
        ["concentration"] = "M12 3.5a8.5 8.5 0 1 0 0 17a8.5 8.5 0 0 0 0-17z|M12 8a4 4 0 1 0 0 8a4 4 0 0 0 0-8z|*M12 11a1 1 0 1 0 0 2a1 1 0 0 0 0-2z",
        ["blessed"] = "M12 7.5a4.5 4.5 0 1 0 0 9a4.5 4.5 0 0 0 0-9z|M12 2v2.5|M12 19.5v2.5|M2 12h2.5|M19.5 12h2.5|M5 5l1.8 1.8|M17.2 17.2l1.8 1.8|M19 5l-1.8 1.8|M6.8 17.2l-1.8 1.8",
        ["burning"] = "M12 2.5c.5 3.5 5.5 6 5.5 11.5a5.5 5.5 0 0 1-11 0c0-2 .8-3.5 2-4.5c.2 1.5 1 2.5 2 2.5c-.5-3 0-6.5 1.5-9.5z|M12 20c-1.5 0-2.5-1-2.5-2.5s1.5-2.5 2.5-4c1 1.5 2.5 2.5 2.5 4s-1 2.5-2.5 2.5z",
        ["hasted"] = "M5 6l6 6l-6 6|M12 6l6 6l-6 6",
        ["cursed"] = "M12 3l2.5 6h6.5l-5 4.5l2 7l-6-4l-6 4l2-7l-5-4.5h6.5z|M12 9v3.5|*M12 14.2a.9 .9 0 1 0 0 1.8a.9 .9 0 0 0 0-1.8z",
        ["surprised"] = "M12 4v10|*M12 17.5a1.4 1.4 0 1 0 0 2.8a1.4 1.4 0 0 0 0-2.8z|M5 6l-2-2|M19 6l2-2",
        ["dying"] = "M12 3a7.5 7.5 0 0 0-5 13v3.5h10v-3.5a7.5 7.5 0 0 0-5-13z|M8.5 10l2 2|M10.5 10l-2 2|M13.5 10l2 2|M15.5 10l-2 2",
        // ── Damage types ──
        ["slashing"] = "M5 20c3-7 7-11 14-15|M9 21c2-5 5-8 11-11|M4 15c2-4 5-7 10-10",
        ["piercing"] = "M4 20l11-11|M12 5h7v7|M19 5l-7 7|M4 20l1-4|M4 20l4-1",
        ["bludgeoning"] = "M13 3.5l7.5 7.5l-4 4l-7.5-7.5z|M11 9.5l-7.5 7.5a2 2 0 0 0 3 3l7.5-7.5",
        ["fire"] = "M12 2.5c.5 3.5 5.5 6 5.5 11.5a5.5 5.5 0 0 1-11 0c0-2 .8-3.5 2-4.5c.2 1.5 1 2.5 2 2.5c-.5-3 0-6.5 1.5-9.5z",
        ["cold"] = "M12 2.5v19|M3.8 7.2l16.4 9.6|M3.8 16.8l16.4-9.6|M9.5 4l2.5 2.5l2.5-2.5|M9.5 20l2.5-2.5l2.5 2.5",
        ["lightning"] = "M13 2.5l-7 10.5h5l-1.5 8.5l8-11h-5.5z",
        ["thunder"] = "M4 9.5h3l4.5-4v13l-4.5-4h-3z|M15 9a4 4 0 0 1 0 6|M17.5 6.5a7.5 7.5 0 0 1 0 11",
        ["acid"] = "M9 3h6|M10 3v6l-4.5 7.5a3 3 0 0 0 2.6 4.5h7.8a3 3 0 0 0 2.6-4.5l-4.5-7.5v-6|*M10 15.5a1 1 0 1 0 0 2a1 1 0 0 0 0-2z|*M13.8 13a.9 .9 0 1 0 0 1.8a.9 .9 0 0 0 0-1.8z",
        ["poison"] = "M12 3s-6.5 7-6.5 11.5a6.5 6.5 0 0 0 13 0c0-4.5-6.5-11.5-6.5-11.5z|M9 15a3 3 0 0 0 3 3",
        ["necrotic"] = "M12 3a7.5 7.5 0 0 0-5 13v3.5h10v-3.5a7.5 7.5 0 0 0-5-13z|*M9.2 10a1.6 1.6 0 1 0 0 3.2a1.6 1.6 0 0 0 0-3.2z|*M14.8 10a1.6 1.6 0 1 0 0 3.2a1.6 1.6 0 0 0 0-3.2z",
        ["radiant"] = "M12 7.5a4.5 4.5 0 1 0 0 9a4.5 4.5 0 0 0 0-9z|M12 2v2.5|M12 19.5v2.5|M2 12h2.5|M19.5 12h2.5|M5 5l1.8 1.8|M17.2 17.2l1.8 1.8|M19 5l-1.8 1.8|M6.8 17.2l-1.8 1.8",
        ["psychic"] = "M12 12a2 2 0 1 1 2 2a4 4 0 1 1-4-4a6 6 0 1 1 6 6a8 8 0 0 1-8-8",
        ["force"] = "M12 6l6 6l-6 6l-6-6z|M12 2v2|M12 20v2|M2 12h2|M20 12h2|M5 5l1.5 1.5|M19 5l-1.5 1.5|M5 19l1.5-1.5|M19 19l-1.5-1.5",
        ["healing"] = "M12 20s-7.5-4.5-7.5-10a4 4 0 0 1 7.5-2a4 4 0 0 1 7.5 2c0 5.5-7.5 10-7.5 10z|M12 9v5|M9.5 11.5h5",
        // ── Abilities (also used to group skills) ──
        ["str"] = "M6 12v-3a2 2 0 0 1 4 0v-2a2 2 0 0 1 4 0v2a2 2 0 0 1 4 0v5c0 4-2.5 7-6 7s-6-3-6-7z|M6 13h12",
        ["dex"] = "M20 4c-8 0-14 5-14 12v4|M20 4c0 6-4 11-10 12|M10 11h5|M8 15h4",
        ["con"] = "M12 20s-7.5-4.5-7.5-10a4 4 0 0 1 7.5-2a4 4 0 0 1 7.5 2c0 5.5-7.5 10-7.5 10z|M5 12h4l1.5-3l2.5 6l1.5-3h4.5",
        ["int"] = "M4 5.5c3-1.2 5.5-1 8 .5c2.5-1.5 5-1.7 8-.5v13c-3-1.2-5.5-1-8 .5c-2.5-1.5-5-1.7-8-.5z|M12 6v13",
        ["wis"] = "M2.5 12s3.5-6 9.5-6s9.5 6 9.5 6s-3.5 6-9.5 6s-9.5-6-9.5-6z|M12 9a3 3 0 1 0 0 6a3 3 0 0 0 0-6z",
        ["cha"] = "M4 5h16v11h-9l-4 3.5v-3.5h-3z|M12 8l.9 2.1l2.1.2l-1.6 1.4l.5 2.1l-1.9-1.1l-1.9 1.1l.5-2.1l-1.6-1.4l2.1-.2z",
        // ── Inventory categories ──
        ["weapon"] = "M19.5 4.5l-10 10|M19.5 4.5l-4 .5l-8.5 8.5l3.5 3.5l8.5-8.5z|M6 12l6 6|M7.5 16.5l-3 3",
        ["armor"] = "M8 3l4 2l4-2l4.5 3l-2 4.5l-1.5-.5v10.5h-10v-10.5l-1.5.5l-2-4.5z|M12 5v15.5",
        ["shield"] = "M12 3l7.5 2.5v6c0 4.5-3 7.8-7.5 9.5c-4.5-1.7-7.5-5-7.5-9.5v-6z",
        ["potion"] = "M9.5 3h5|M10 3v5.5l-4.5 8a3 3 0 0 0 2.6 4.5h7.8a3 3 0 0 0 2.6-4.5l-4.5-8v-5.5|M7.5 14h9",
        ["scroll"] = "M7 4h11a2 2 0 0 1 2 2v1h-4|M16 6v12a2 2 0 0 1-2 2h-8a2 2 0 0 1-2-2v-1h10v1a2 2 0 0 0 2 2|M7 4a2 2 0 0 0-2 2v11|M8.5 9h4.5|M8.5 12.5h4.5",
        ["gear"] = "M6 9a6 6 0 0 1 12 0v10a1.5 1.5 0 0 1-1.5 1.5h-9a1.5 1.5 0 0 1-1.5-1.5z|M9 4.5v-1a1 1 0 0 1 1-1h4a1 1 0 0 1 1 1v1|M9 13h6v3.5h-6z|M6 11h-1.5v5h1.5|M18 11h1.5v5h-1.5",
        ["tool"] = "M14.5 6a4 4 0 0 0 5 5l-9 9a2.5 2.5 0 0 1-3.5-3.5l9-9a4 4 0 0 0-1.5-1.5z|M14.5 6l3-2.5",
        ["treasure"] = "M7 4h10l4 5.5l-9 11l-9-11z|M3 9.5h18|M9.5 4l-2 5.5l4.5 11l4.5-11l-2-5.5",
        ["quest_item"] = "M8 8a4.5 4.5 0 1 0 2.7 8.1|M8 8a4.5 4.5 0 0 1 4.3 5.8|M12 13l8.5-8.5|M17 8l2.5 2.5|M14.5 10.5l2 2",
        ["coin"] = "M12 3.5a8.5 8.5 0 1 0 0 17a8.5 8.5 0 0 0 0-17z|M12 7.5a4.5 4.5 0 1 0 0 9a4.5 4.5 0 0 0 0-9z",
        ["ammo"] = "M4 20l12-12|M13 4.5h6.5v6.5|M4 20l.5-3.5|M4 20l3.5-.5|M7 14l3 3",
        ["food"] = "M4 11h16a8 8 0 0 1-16 0z|M9 4c-1 1.5 1 2.5 0 4|M13 3.5c-1 1.5 1 2.5 0 4|M8 21h8",
        ["all"] = "M4 4h6.5v6.5h-6.5z|M13.5 4h6.5v6.5h-6.5z|M4 13.5h6.5v6.5h-6.5z|M13.5 13.5h6.5v6.5h-6.5z",
        // ── Navigation and chrome ──
        ["journal"] = "M6 3h11a2 2 0 0 1 2 2v16h-13a2 2 0 0 1-2-2v-14a2 2 0 0 1 2-2z|M4 18.5a2 2 0 0 1 2-2h13|M9 7.5h6|M9 11h4",
        ["sheet"] = "M12 4a3.5 3.5 0 1 0 0 7a3.5 3.5 0 0 0 0-7z|M5 20.5c0-4 3-7 7-7s7 3 7 7",
        ["bag"] = "M5 9h14l1 10.5a1.5 1.5 0 0 1-1.5 1.5h-13a1.5 1.5 0 0 1-1.5-1.5z|M8.5 9v-2a3.5 3.5 0 0 1 7 0v2|M9 13.5h6",
        ["map"] = "M3.5 6l5.5-2.5l6 2.5l5.5-2.5v14.5l-5.5 2.5l-6-2.5l-5.5 2.5z|M9 3.5v14.5|M15 6v14.5",
        ["settings"] = "M12 8.5a3.5 3.5 0 1 0 0 7a3.5 3.5 0 0 0 0-7z|M12 2.5v3|M12 18.5v3|M2.5 12h3|M18.5 12h3|M5.3 5.3l2.1 2.1|M16.6 16.6l2.1 2.1|M18.7 5.3l-2.1 2.1|M7.4 16.6l-2.1 2.1",
        ["close"] = "M6 6l12 12|M18 6l-12 12",
        ["check"] = "M5 12.5l4.5 4.5l9.5-10.5",
        ["chevron_right"] = "M9 5l7 7l-7 7",
        ["chevron_left"] = "M15 5l-7 7l7 7",
        ["chevron_down"] = "M5 9l7 7l7-7",
        ["chevron_up"] = "M5 15l7-7l7 7",
        ["expand"] = "M4 9v-5h5|M20 15v5h-5|M4 4l6 6|M20 20l-6-6",
        ["plus"] = "M12 5v14|M5 12h14",
        ["minus"] = "M5 12h14",
        ["lock"] = "M6 11h12v9.5h-12z|M8.5 11v-3a3.5 3.5 0 0 1 7 0v3|M12 14.5v2.5",
        ["seal"] = "M12 3l2 1.8l2.7-.3l.8 2.6l2.4 1.3l-1 2.5l1 2.5l-2.4 1.3l-.8 2.6l-2.7-.3l-2 1.8l-2-1.8l-2.7.3l-.8-2.6l-2.4-1.3l1-2.5l-1-2.5l2.4-1.3l.8-2.6l2.7.3z|M12 8.5a3.5 3.5 0 1 0 0 7a3.5 3.5 0 0 0 0-7z",
        ["quill"] = "M20.5 3.5c-8 0-13 4.5-14 12l-2 5|M20.5 3.5c0 7-4 11.5-11 12.5|M6.5 15.5c3-4 6-6.5 10-8.5|M4.5 20.5l2-5",
        ["ember"] = "M12 4c.4 2.8 4 4.5 4 8.5a4 4 0 0 1-8 0c0-1.5.6-2.5 1.5-3.3c.2 1.1.7 1.8 1.5 1.8c-.3-2.2 0-4.8 1-7z|M6 20h12",
        ["d20"] = "M12 2.5l8.5 4.8v9.4l-8.5 4.8l-8.5-4.8v-9.4z|M12 7l5 8.5h-10z|M12 2.5v4.5|M3.5 7.3l8.5-.3l8.5.3|M3.5 16.7l3.5-1.2|M20.5 16.7l-3.5-1.2|M12 21.5l-5-6|M12 21.5l5-6|M3.5 7.3l3.5 8.2|M20.5 7.3l-3.5 8.2",
        ["clock"] = "M12 3.5a8.5 8.5 0 1 0 0 17a8.5 8.5 0 0 0 0-17z|M12 7.5v4.5l3.5 2",
        ["danger"] = "M12 3.5l9.5 16.5h-19z|M12 9.5v5|*M12 16.3a.9 .9 0 1 0 0 1.8a.9 .9 0 0 0 0-1.8z",
        ["promise"] = "M5 4h14v17l-7-4l-7 4z|M9 9.5l2.2 2.2l4-4.2",
        ["thread"] = "M5 5a2 2 0 1 0 0 .1|M5 7v4a3 3 0 0 0 3 3h8a3 3 0 0 1 3 3v0|M19 17a2 2 0 1 0 0 4a2 2 0 0 0 0-4z|M12 14v-6l3 1.5l-3 1.5",
        ["people"] = "M9 5a3 3 0 1 0 0 6a3 3 0 0 0 0-6z|M3 19.5c0-3.5 2.5-6 6-6s6 2.5 6 6|M16 5.5a3 3 0 0 1 0 5.5|M17.5 14c2.2.7 3.5 2.8 3.5 5.5",
        ["place"] = "M12 21.5s-6.5-6.5-6.5-11.5a6.5 6.5 0 0 1 13 0c0 5-6.5 11.5-6.5 11.5z|M12 7.5a2.5 2.5 0 1 0 0 5a2.5 2.5 0 0 0 0-5z",
        ["ruling"] = "M12 4v16.5|M7 20.5h10|M5 7.5h14|M5 7.5l-2.5 6a2.8 2.8 0 0 0 5 0z|M19 7.5l-2.5 6a2.8 2.8 0 0 0 5 0z",
        ["rule"] = "M6 3h12v18.5l-6-4l-6 4z|M9.5 8h5|M9.5 11.5h5",
        ["story"] = "M4 5.5c3-1.2 5.5-1 8 .5c2.5-1.5 5-1.7 8-.5v13c-3-1.2-5.5-1-8 .5c-2.5-1.5-5-1.7-8-.5z|M12 6v13|M6.5 9.5h3|M6.5 12.5h3|M14.5 9.5h3|M14.5 12.5h3",
        ["save"] = "M6 3h12v18.5l-6-4l-6 4z",
        ["branch"] = "M6 4a2 2 0 1 0 0 .1|M6 16.5a2 2 0 1 0 0 .1|M18 7a2 2 0 1 0 0 .1|M6 6v10.5|M18 9c0 4-6 3-10.5 6",
        ["skull"] = "M12 3a7.5 7.5 0 0 0-5 13v3.5h10v-3.5a7.5 7.5 0 0 0-5-13z|*M9.2 10a1.6 1.6 0 1 0 0 3.2a1.6 1.6 0 0 0 0-3.2z|*M14.8 10a1.6 1.6 0 1 0 0 3.2a1.6 1.6 0 0 0 0-3.2z|M10.5 19.5v-2|M13.5 19.5v-2",
        ["crown"] = "M3.5 17.5l-1-10l5.5 4.5l4-7l4 7l5.5-4.5l-1 10z|M4 20.5h16",
        ["inspiration"] = "M12 2.5l2.3 7.2l7.2 2.3l-7.2 2.3l-2.3 7.2l-2.3-7.2l-7.2-2.3l7.2-2.3z",
        ["level_up"] = "M12 20.5v-15|M5.5 11.5l6.5-6.5l6.5 6.5|M7 20.5h10",
        ["speech"] = "M4 5h16v11h-9l-4 3.5v-3.5h-3z",
        ["eye"] = "M2.5 12s3.5-6 9.5-6s9.5 6 9.5 6s-3.5 6-9.5 6s-9.5-6-9.5-6z|M12 9a3 3 0 1 0 0 6a3 3 0 0 0 0-6z",
        ["hand"] = "M8 12v-6.5a1.5 1.5 0 0 1 3 0v-1.5a1.5 1.5 0 0 1 3 0v1.5a1.5 1.5 0 0 1 3 0v2a1.5 1.5 0 0 1 3 0v6.5c0 4-2.5 7.5-6.5 7.5c-3.5 0-5.5-2-7-5l-2.3-4.5a1.5 1.5 0 0 1 2.6-1.5z",
        ["door"] = "M6 21v-16a2 2 0 0 1 2-2h8a2 2 0 0 1 2 2v16|M3.5 21h17|*M14.5 11.5a1 1 0 1 0 0 2a1 1 0 0 0 0-2z",
        ["chest"] = "M3.5 10a5 5 0 0 1 5-5h7a5 5 0 0 1 5 5v9.5h-17z|M3.5 11.5h17|M10.5 10h3v4h-3z",
        ["heart"] = "M12 20s-7.5-4.5-7.5-10a4 4 0 0 1 7.5-2a4 4 0 0 1 7.5 2c0 5.5-7.5 10-7.5 10z",
        ["ac"] = "M12 3l7.5 2.5v6c0 4.5-3 7.8-7.5 9.5c-4.5-1.7-7.5-5-7.5-9.5v-6z",
        ["speed"] = "M5 19c0-4 1-6 3-8l1-6h4l.5 5c2 .5 5.5 2 5.5 5v4z|M5 16h14",
        ["initiative"] = "M13 2.5l-7 10.5h5l-1.5 8.5l8-11h-5.5z",
        ["rest"] = "M19.5 14.5a8 8 0 0 1-10-10a8 8 0 1 0 10 10z",
        ["sun"] = "M12 7.5a4.5 4.5 0 1 0 0 9a4.5 4.5 0 0 0 0-9z|M12 2v2.5|M12 19.5v2.5|M2 12h2.5|M19.5 12h2.5|M5 5l1.8 1.8|M17.2 17.2l1.8 1.8|M19 5l-1.8 1.8|M6.8 17.2l-1.8 1.8",
        ["send"] = "M4 12l16-8l-5 16l-3.5-6.5z|M20 4l-8.5 9.5",
        ["trash"] = "M4.5 6.5h15|M9 6.5v-2.5h6v2.5|M6.5 6.5l1 14h9l1-14|M10 10.5v6|M14 10.5v6",
        ["play"] = "*M7 4.5l12 7.5l-12 7.5z",
        ["pause"] = "M8 5v14|M16 5v14",
        ["sound"] = "M4 9.5h3l4.5-4v13l-4.5-4h-3z|M15 9a4 4 0 0 1 0 6|M17.5 6.5a7.5 7.5 0 0 1 0 11",
        ["globe"] = "M12 3.5a8.5 8.5 0 1 0 0 17a8.5 8.5 0 0 0 0-17z|M3.5 12h17|M12 3.5c-3 2.5-3 14.5 0 17|M12 3.5c3 2.5 3 14.5 0 17",
        ["info"] = "M12 3.5a8.5 8.5 0 1 0 0 17a8.5 8.5 0 0 0 0-17z|M12 11v5.5|*M12 7a1 1 0 1 0 0 2a1 1 0 0 0 0-2z",
        ["tent"] = "M12 4l9 16h-18z|M12 4v-1.5|M12 12l-3 8|M12 12l3 8",
        ["mask"] = "M4 6c3 1.2 5 1.2 8 0c3 1.2 5 1.2 8 0v6c0 4.5-3.5 7.5-8 8.5c-4.5-1-8-4-8-8.5z|M7.5 11c1-1 2.5-1 3.5 0|M13 11c1-1 2.5-1 3.5 0",
        ["star"] = "M12 3l2.6 5.6l6.1.7l-4.5 4.2l1.2 6l-5.4-3l-5.4 3l1.2-6l-4.5-4.2l6.1-.7z",
        ["dot"] = "*M12 8a4 4 0 1 0 0 8a4 4 0 0 0 0-8z",
        ["ring"] = "M12 6a6 6 0 1 0 0 12a6 6 0 0 0 0-12z",
        ["sealed"] = "M5 7h14v12h-14z|M5 7l7 6l7-6|*M12 12.5a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6z",
        ["twist"] = "M4 7c6 0 8 10 16 10|M4 17c6 0 8-10 16-10|M17 4l3 3l-3 3|M17 14l3 3l-3 3",
        ["theme"] = "M12 3v18|M5 8l7-5l7 5|M5 8c0 3 3 4 0 8|M19 8c0 3-3 4 0 8|M3 16h4|M17 16h4",
        ["tone"] = "M9 18a2.5 2.5 0 1 0 0 .1|M11.5 18v-12.5l8-2v11.5|M17 15a2.5 2.5 0 1 0 0 .1",
        ["faction"] = "M5 3v18.5|M5 4h13l-3 4.5l3 4.5h-13",
        ["link"] = "M9.5 14.5l5-5|M11 6.5l1.5-1.5a4.2 4.2 0 0 1 6 6l-1.5 1.5|M13 17.5l-1.5 1.5a4.2 4.2 0 0 1-6-6l1.5-1.5",
        ["talk"] = "M4 5h16v11h-9l-4 3.5v-3.5h-3z|M8 9h8|M8 12.5h5",
        ["inspect"] = "M10.5 4a6.5 6.5 0 1 0 0 13a6.5 6.5 0 0 0 0-13z|M15.5 15.5l5 5",
        ["use"] = "M8 12v-6.5a1.5 1.5 0 0 1 3 0v-1.5a1.5 1.5 0 0 1 3 0v1.5a1.5 1.5 0 0 1 3 0v2a1.5 1.5 0 0 1 3 0v6.5c0 4-2.5 7.5-6.5 7.5c-3.5 0-5.5-2-7-5l-2.3-4.5a1.5 1.5 0 0 1 2.6-1.5z",
        ["warning"] = "M12 3.5l9.5 16.5h-19z|M12 9.5v5|*M12 16.3a.9 .9 0 1 0 0 1.8a.9 .9 0 0 0 0-1.8z",
    };

    static readonly Dictionary<string, ImageTexture> Cache = new();

    /// <summary>All icon ids, for the lab's icon sheet.</summary>
    public static IEnumerable<string> Ids => Paths.Keys;

    public static bool Has(string id) => Paths.ContainsKey(id);

    /// <summary>
    /// White, mip-mapped texture for an icon id (72 px for the 24 px grid). Tint it with <c>Modulate</c> or use
    /// <see cref="IconRect"/>. Unknown ids return the "dot" icon so a missing mapping is visible but harmless.
    /// </summary>
    public static Texture2D Get(string id)
    {
        if (Cache.TryGetValue(id, out var hit)) return hit;
        if (!Paths.TryGetValue(id, out var spec)) { if (id != "dot") return Get("dot"); spec = ""; }
        var tex = FromSvg(Svg(spec), 3f, 1f);
        Cache[id] = tex;
        return tex;
    }

    /// <summary>The raw SVG document of an icon (white stroke), e.g. to export the set.</summary>
    public static string SvgOf(string id) => Svg(Paths[id]);

    static string Svg(string spec)
    {
        var sb = new System.Text.StringBuilder("<svg xmlns='http://www.w3.org/20/svg' width='24' height='24' viewBox='0 0 24 24'>");
        foreach (var part in spec.Split('|'))
        {
            if (part.Length == 0) continue;
            if (part[0] == '*') sb.Append($"<path d='{part[1..]}' fill='#fff' stroke='#fff' stroke-width='1' stroke-linejoin='round'/>");
            else sb.Append($"<path d='{part}' fill='none' stroke='#fff' stroke-width='1.7' stroke-linecap='round' stroke-linejoin='round'/>");
        }
        return sb.Append("</svg>").ToString();
    }

    /// <summary>Rasterise an SVG string. <paramref name="scale"/> oversamples; <paramref name="shrink"/> scales the result back down (Lanczos).</summary>
    public static ImageTexture FromSvg(string svg, float scale, float shrink)
    {
        var img = new Image();
        var err = img.LoadSvgFromString(svg, scale);
        if (err != Error.Ok) { GD.PushWarning($"icon svg failed: {err}"); img = Image.CreateEmpty(8, 8, false, Image.Format.Rgba8); }
        if (shrink != 1f) img.Resize(Mathf.Max(1, Mathf.RoundToInt(img.GetWidth() * shrink)), Mathf.Max(1, Mathf.RoundToInt(img.GetHeight() * shrink)), Image.Interpolation.Lanczos);
        else img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }
}
