using System;
using System.Collections.Generic;
using DmGame.UI.Models;

namespace DmGame.UI.Lab;

public static partial class Mock
{
    /// <summary>The reed beds of Ruvwick as an explored-cell map: frozen lanes through reeds, open water, the east ramp of the barge, a ruin.</summary>
    public static MinimapVm ReedBedsMap()
    {
        const int w = 64, h = 44;
        var terrain = new byte[w * h];
        var sight = new byte[w * h];
        var rng = new Random(19);
        double N(double x, double y) => Math.Sin(x * 0.31 + 1.3) * Math.Cos(y * 0.27 - 0.6) + 0.5 * Math.Sin(x * 0.13 + y * 0.19);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            byte t = (byte)CellTerrain.Rough; // reeds
            double n = N(x, y);
            if (n > 0.95) t = (byte)CellTerrain.Water;
            // skating lanes: one long east-west, one branching north-east, one south
            double lane1 = 22 + 4 * Math.Sin(x * 0.16);
            double lane2 = 22 - (x - 30) * 0.55;
            double lane3 = 22 + (x - 18) * 0.6;
            if (Math.Abs(y - lane1) < 1.2) t = (byte)CellTerrain.Ice;
            if (x > 34 && x < 58 && Math.Abs(y - lane2) < 0.9) t = (byte)CellTerrain.Ice;
            if (x > 18 && x < 40 && Math.Abs(y - lane3) < 0.9) t = (byte)CellTerrain.Ice;
            // clearing
            if ((x - 27) * (x - 27) + (y - 23) * (y - 23) < 12) t = (byte)CellTerrain.Ice;
            // the barge's east ramp and hull on the west edge
            if (x < 5) t = (byte)(y > 14 && y < 30 ? CellTerrain.Wood : CellTerrain.Wall);
            if (x >= 5 && x < 9 && y > 19 && y < 25) t = (byte)CellTerrain.Wood;
            // ruin to the north-east
            if (x >= 50 && x <= 58 && y >= 3 && y <= 9)
            {
                bool wall = x == 50 || x == 58 || y == 3 || y == 9;
                t = (byte)(wall && !(x == 54 && y == 9) ? CellTerrain.Wall : CellTerrain.Floor);
            }
            if (x == 0 || y == 0 || x == w - 1 || y == h - 1) t = (byte)CellTerrain.Wall;
            terrain[y * w + x] = t;
        }
        // explored: a corridor along the walked lane, then what is in sight around the party
        (double x, double y)[] walked = { (6, 22), (12, 25), (18, 24), (24, 23), (27, 23), (33, 19), (38, 17), (27, 23), (24, 26), (30, 30) };
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            double best = 1e9;
            for (int i = 0; i < walked.Length - 1; i++)
            {
                var (ax, ay) = walked[i]; var (bx, by) = walked[i + 1];
                double t = Math.Clamp(((x - ax) * (bx - ax) + (y - ay) * (by - ay)) / ((bx - ax) * (bx - ax) + (by - ay) * (by - ay)), 0, 1);
                best = Math.Min(best, Math.Sqrt(Math.Pow(x - (ax + t * (bx - ax)), 2) + Math.Pow(y - (ay + t * (by - ay)), 2)));
            }
            double ragged = 5.0 + 1.8 * N(x * 1.7, y * 1.9) + rng.NextDouble() * 0.6;
            if (best < ragged) sight[y * w + x] = (byte)CellSight.Explored;
            double dp = Math.Sqrt((x - 33) * (x - 33) + (y - 19) * (y - 19));
            if (dp < 7.2 + 0.8 * N(x * 2.1, y * 2.3)) sight[y * w + x] = (byte)CellSight.Visible;
            if (x < 5 && y > 14 && y < 30) sight[y * w + x] = (byte)CellSight.Explored;
        }
        var markers = new List<MapMarkerVm>
        {
            new(MarkerKind.Exit, 5, 22, "The great hold", "loc:barge_hold"),
            new(MarkerKind.Poi, 19, 24, "Drag marks", "poi:drag"),
            new(MarkerKind.Poi, 27, 23, "Lorem's cache", "poi:cache"),
            new(MarkerKind.Npc, 29, 22, "", "npc:barge_mother"),
            new(MarkerKind.Hostile, 38, 14, "", "m.wolf1"),
            new(MarkerKind.Hostile, 39, 20, "", "m.wolf2"),
            new(MarkerKind.Party, 31, 20, "", "npc:reedcutter"),
            new(MarkerKind.Party, 32, 18, "", "npc:drover"),
            new(MarkerKind.Protagonist, 33, 19, "", "pc.maren"),
            new(MarkerKind.Exit, 42, 17, "Lane to Hay Bridge", "loc:pump_house"),
        };
        var view = new float[] { 27, 14f, 39.5f, 14f, 42f, 24, 24.5f, 24 };
        return new MinimapVm("Ruvwick", w, h, sight, terrain, markers, view, 33, 19, "the frozen reed beds, east of the great hold");
    }

    public static InteractableVm WardenVerbs() => new("npc:warden", "Barta Tallyman", "Well warden and cook", new VerbVm[]
    {
        new("talk", "Talk", "talk"),
        new("inspect", "Inspect", "inspect"),
        new("give", "Give", "hand"),
        new("pickpocket", "Pickpocket", "hide", "", "She is looking straight at you."),
        new("attack", "Attack", "attack"),
    }, "talk");

    public static InteractableVm CrateVerbs() => new("obj:crate", "Tallow crate", "Sledge stores", new VerbVm[]
    {
        new("open", "Open", "chest", "E"), new("inspect", "Inspect", "inspect"), new("push", "Push", "shove"),
    }, "open");

    public static CreatureTipVm WolfTip() => new("m.wolf1", "Reed Wolf", "Beast · medium", "hostile", "Hostile", 2, "bloodied",
        new ConditionTagVm[] { new("frightened", "Frightened"), new("prone", "Prone") },
        new[] { "Hunts in a pair; the grey one leads.", "Knocks its prey down when it bites.", "Shies from Dradra's ox-goad." });

    public static List<ToastVm> Toasts() => new()
    {
        new(ToastKind.Clock, "The caravan is kept", "The ramps are taken up “for scrubbing”.", "clk:kept", 6, 2, 3, 30),
        new(ToastKind.Thread, "What goes down the lane", "New objective: find out what is being hauled, and for whom.", "th5", Seconds: 30),
        new(ToastKind.Inspiration, "Maren gains Heroic Inspiration", "For keeping Lorem's secret when it cost you.", "pc.maren", Seconds: 30),
        new(ToastKind.Item, "Skates, bone-bladed", "From Lorem Nerholt.", "item:skates", Seconds: 30),
        new(ToastKind.Promise, "“Nobody hears about the bales from me.”", "To Lorem Nerholt.", "pr2", Seconds: 30),
    };
}
