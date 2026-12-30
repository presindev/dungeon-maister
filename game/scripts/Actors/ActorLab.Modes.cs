using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace DmGame.Actors;

public partial class ActorLab
{
    ActorView Spawn(string kind, Vector3 pos, float yawDeg = 180, ulong seed = 7, string? caption = null)
    {
        var v = new ActorView();
        _stage.AddChild(v);
        v.ConfigureKind(kind, seed, kind);
        v.Position = pos;
        v.Facing = new Vector3(-Mathf.Sin(Mathf.DegToRad(yawDeg)), 0, -Mathf.Cos(Mathf.DegToRad(yawDeg)));
        if (caption != null)
        {
            var l = Caption(caption, Vector3.Zero, 0.0046f);
            l.Billboard = BaseMaterial3D.BillboardModeEnum.Disabled;
            l.GetParent().RemoveChild(l);
            v.AddChild(l);
            l.GlobalTransform = new Transform3D(new Basis(Vector3.Right, -Mathf.Pi / 2f * 0.8f), pos + new Vector3(0, 0.05f, 1.15f));
        }
        return v;
    }

    async Task<Image> Grab()
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        return GetViewport().GetTexture().GetImage();
    }

    /// <summary>Tiles images into a sheet (each resized to cellW wide) and saves it.</summary>
    void SaveSheet(string name, List<Image> frames, int cols, int cellW)
    {
        if (frames.Count == 0) return;
        int cellH = cellW * frames[0].GetHeight() / frames[0].GetWidth();
        int rows = (frames.Count + cols - 1) / cols;
        var sheet = Image.CreateEmpty(cols * cellW, rows * cellH, false, Image.Format.Rgb8);
        for (int i = 0; i < frames.Count; i++)
        {
            var f = frames[i];
            f.Convert(Image.Format.Rgb8);
            f.Resize(cellW, cellH, Image.Interpolation.Lanczos);
            sheet.BlitRect(f, new Rect2I(0, 0, cellW, cellH), new Vector2I(i % cols * cellW, i / cols * cellH));
        }
        string path = _out.PathJoin(name + ".png");
        sheet.SavePng(path);
        GD.Print("saved ", path);
    }

    static Image Crop(Image img, float x0, float y0, float x1, float y1)
    {
        int w = img.GetWidth(), h = img.GetHeight();
        return img.GetRegion(new Rect2I((int)(x0 * w), (int)(y0 * h), (int)((x1 - x0) * w), (int)((y1 - y0) * h)));
    }

    /// <summary>Every class as a man and a woman, from the front and from behind.</summary>
    async Task Classes()
    {
        ClearStage();
        await Frames(2);
        var kinds = OS.GetEnvironment("DM_LAB_KINDS") is { Length: > 0 } only ? only.Split(',') : Archetypes.PlayerClasses;
        for (int i = 0; i < kinds.Length; i++)
            for (int row = 0; row < 2; row++)
                Spawn(kinds[i] + (row == 0 ? "+m" : "+f"), new Vector3((i - (kinds.Length - 1) / 2f) * 1.35f, 0, -row * 2.6f), 180, (ulong)(11 + i * 7 + row), row == 0 ? kinds[i] : "");
        await Frames(50);
        Look(new Vector3(0, 2.6f, 8.4f), new Vector3(0, 0.9f, -1.1f), 26);
        await Frames(6);
        await Shot("actors-classes-front");
        Look(new Vector3(0, 2.6f, -11.0f), new Vector3(0, 0.9f, -1.4f), 26);
        await Frames(6);
        await Shot("actors-classes-back");
    }

    async Task Lineup()
    {
        ClearStage();
        await Frames(2);
        var rows = new[]
        {
            new[] { "fighter", "rogue", "wizard", "cleric", "guard", "noble", "merchant", "innkeeper", "priest" },
            new[] { "commoner", "villager", "bandit", "cultist", "zombie", "ghoul", "shadow", "animated_armor", "skeleton" },
            new[] { "goblin", "kobold", "hobgoblin", "bugbear", "orc", "ogre", "skeleton_archer", "skeleton_mage", "skeleton_minion" },
            new[] { "wolf", "dire_wolf", "brown_bear", "owlbear", "giant_rat", "giant_spider", "giant_snake", "bat", "swarm_of_bats" },
        };
        const float dx = 2.0f, dz = 4.0f;
        var views = new List<ActorView>();
        for (int r = 0; r < rows.Length; r++)
            for (int c = 0; c < rows[r].Length; c++)
            {
                var v = Spawn(rows[r][c], new Vector3((c - (rows[r].Length - 1) / 2f) * dx, 0, -r * dz), 180, 7, rows[r][c].Replace('_', ' '));
                v.InCombat = r is 0 or 2 && c < 6 && rows[r][c] is not ("noble" or "merchant");
                views.Add(v);
            }
        Look(new Vector3(0, 17f, 11.5f), new Vector3(0, 0.6f, -5.6f), 34);
        await Frames(70);
        await Shot("actors-lineup-tactical");
        var strips = new List<Image>();
        for (int r = 0; r < rows.Length; r++)
            for (int half = 0; half < 2; half++)
            {
                int n = rows[r].Length, c0 = half == 0 ? 0 : n / 2 + n % 2, c1 = half == 0 ? n / 2 + n % 2 : n;
                float x0 = (c0 - (n - 1) / 2f) * dx, x1 = (c1 - 1 - (n - 1) / 2f) * dx, cx = (x0 + x1) / 2f;
                float dist = ((x1 - x0) / 2f + 2.0f) / 0.647f;
                Look(new Vector3(cx, 1.7f, -r * dz + dist), new Vector3(cx, 1.05f, -r * dz), 40);
                foreach (var v in views) v.Visible = Mathf.Abs(v.Position.Z + r * dz) < 0.1f;
                await Frames(4);
                strips.Add(Crop(await Grab(), 0f, 0.14f, 1f, 0.8f));
                if (strips.Count == 4) { SaveSheet($"actors-lineup-closeup-{(r + 1) / 2}", strips, 1, 1600); strips.Clear(); }
            }
        ClearStage();
        await Frames(2);
        for (int i = 0; i < 18; i++)
            Spawn(i % 3 == 2 ? "villager" : "commoner", new Vector3((i % 9 - 4) * 1.5f, 0, -(i / 9) * 2.2f), 180, (ulong)(100 + i * 31));
        Look(new Vector3(0, 2.6f, 9.5f), new Vector3(0, 0.95f, -0.8f), 40);
        await Frames(50);
        await Shot("actors-villagers");
    }

    async Task Attacks()
    {
        string[] kinds = { "fighter", "rogue", "wizard", "cleric", "orc", "goblin", "skeleton", "dire_wolf" };
        var frames = new List<Image>();
        foreach (var k in kinds)
        {
            ClearStage();
            await Frames(2);
            var a = Spawn(k, new Vector3(-0.9f, 0, 0), -90);
            var t = Spawn(k is "orc" or "goblin" or "skeleton" or "dire_wolf" ? "fighter" : "goblin", new Vector3(0.9f, 0, 0), 90, 11);
            a.InCombat = t.InCombat = true;
            Look(new Vector3(0.2f, 1.5f, 4.6f), new Vector3(0, 0.95f, 0), 40);
            await Frames(40);
            bool hit = false;
            var kind = k == "wizard" ? AttackKind.Spell : AttackKind.Melee;
            _ = a.Attack(t.GlobalPosition, kind, () => { hit = true; t.PlayHit(); });
            int guard = 0;
            while (!hit && guard++ < 240) await Frames(1);
            await Frames(2);
            frames.Add(Crop(await Grab(), 0.18f, 0.12f, 0.82f, 0.88f));
        }
        SaveSheet("actors-attacks", frames, 4, 800);
    }

    async Task States()
    {
        var frames = new List<Image>();
        string kind = OS.GetEnvironment("DM_ARCH"); if (kind == "") kind = "fighter";
        async Task Snap(string label, Action<ActorView> setup, int wait)
        {
            ClearStage();
            await Frames(2);
            var v = Spawn(kind, Vector3.Zero, 150);
            Caption(label, new Vector3(0, 2.25f, 0), 0.004f);
            Look(new Vector3(0, 1.35f, 5.2f), new Vector3(0, 0.95f, 0), 36);
            await Frames(20);
            setup(v);
            await Frames(wait);
            frames.Add(Crop(await Grab(), 0.3f, 0.08f, 0.7f, 0.92f));
        }
        await Snap("Idle", v => { }, 10);
        await Snap("IdleCombat", v => v.InCombat = true, 30);
        await Snap("IdleWounded", v => v.Wounded = true, 30);
        await Snap("Walk", v => v.Animator.SetLocomotion(MoveKind.Walk, 1), 32);
        await Snap("Jog", v => v.Animator.SetLocomotion(MoveKind.Jog, 1), 30);
        await Snap("Sneak", v => { v.SetStealth(true); v.Animator.SetLocomotion(MoveKind.Sneak, 1); }, 34);
        for (int i = 0; i < 3; i++) { int vi = i; await Snap($"Melee {i}", v => v.Animator.Play(ActionKind.MeleeAttack, vi), 26); }
        await Snap("Melee 2H", v => v.Animator.Play(ActionKind.MeleeAttackTwoHanded, 0), 30);
        await Snap("Ranged", v => v.Animator.Play(ActionKind.RangedAttack), 36);
        await Snap("CastStart", v => v.Animator.Play(ActionKind.CastStart), 26);
        await Snap("CastLoop", v => v.Animator.SetBase(BaseState.CastLoop), 30);
        await Snap("CastRelease", v => v.Animator.Play(ActionKind.CastRelease), 18);
        for (int i = 0; i < 3; i++) { int vi = i; await Snap($"Hit {i}", v => v.Animator.Play(ActionKind.Hit, vi), 12); }
        await Snap("Dodge/Block", v => v.PlayDodge(), 14);
        await Snap("Death", v => _ = v.Die(), 45);
        await Snap("Dead", v => _ = v.Die(), 200);
        await Snap("Prone", v => v.SetProne(true), 110);
        await Snap("Interact", v => v.Animator.Play(ActionKind.Interact), 30);
        await Snap("PickUp", v => v.Animator.Play(ActionKind.PickUp), 40);
        await Snap("OpenChest", v => v.Animator.Play(ActionKind.OpenChest), 50);
        await Snap("Drink", v => v.Animator.Play(ActionKind.Drink), 50);
        await Snap("Sit", v => _ = v.SetSitting(true), 120);
        await Snap("Talk", v => v.SetTalking(true), 50);
        await Snap("Cheer", v => v.Animator.Play(ActionKind.Cheer), 40);
        await Snap("Taunt", v => v.Animator.Play(ActionKind.Taunt), 40);
        await Snap("LookAt", v => v.LookAtPoint(new Vector3(3f, 2.2f, 2.5f)), 50);
        SaveSheet("actors-anim-states-" + kind, frames, 10, 320);
    }

    async Task Conditions()
    {
        ClearStage();
        await Frames(2);
        var ids = ActorConditions.Known.ToArray();
        string only = OS.GetEnvironment("DM_COND");
        if (only != "") ids = only.Split(',');
        var frames = new List<Image>();
        string[] cast = { "fighter", "rogue", "wizard", "cleric", "commoner" };
        for (int i = 0; i < ids.Length; i++)
        {
            var v = Spawn(cast[i % cast.Length], new Vector3((i % 5 - 2) * 2.0f, 0, -(i / 5) * 3.2f), 180, (ulong)(20 + i), ids[i]);
            v.SetConditionVisual(ids[i], true);
            await Frames(3); // staggered: see README (a hang was seen once when 15 new effect pipelines compiled in one frame)
        }
        string[] hl = { "hover", "selected", "enemy", "ally", "stealth" };
        for (int i = 0; i < hl.Length; i++)
        {
            var v = Spawn(i == 2 ? "orc" : cast[i % cast.Length], new Vector3((i - 2) * 2.0f, 0, -9.6f), 180, (ulong)(60 + i), hl[i]);
            if (i < 4) v.SetHighlight((ActorHighlight)(i + 1)); else v.SetStealth(true);
        }
        for (int r = 0; r < 4; r++)
        {
            Look(new Vector3(0, 2.4f, -r * 3.2f + 9.6f), new Vector3(0, 0.95f, -r * 3.2f), 42);
            foreach (var c in _stage.GetChildren().OfType<Node3D>()) c.Visible = Mathf.Abs(c.Position.Z + r * 3.2f) < 1.2f;
            await Frames(r == 0 ? 90 : 20);
            frames.Add(Crop(await Grab(), 0f, 0.2f, 1f, 0.86f));
        }
        SaveSheet("actors-conditions", frames, 2, 1000);
    }

    async Task Portraits()
    {
        ClearStage();
        await Frames(2);   // the studio hangs off the root, which takes no children while this scene is still being set up
        var studio = PortraitStudio.Get(this);
        // DM_ARCH=wizard,wizard+elf DM_SEED=pc:ilse_marn,3,4: those looks only, one row a look
        if (OS.GetEnvironment("DM_ARCH") is { Length: > 0 } asked)
        {
            var seeds = (OS.GetEnvironment("DM_SEED") is { Length: > 0 } s ? s : "1,2,3,4,5,6,7,8").Split(',')
                .Select(x => ulong.TryParse(x, out var n) ? n : DmGame.Game.ActorLooks.Seed(x)).ToArray();
            var shots = new List<Image>();
            foreach (var kind in asked.Split(',')) foreach (var seed in seeds) shots.Add((await studio.RenderKind(kind, seed, 256, PortraitMood.Friendly)).GetImage());
            SaveSheet("portraits-asked", shots, seeds.Length, 256);
            return;
        }
        string[] kinds = { "fighter", "rogue", "wizard", "cleric", "guard", "noble", "merchant", "innkeeper", "priest", "commoner", "villager", "bandit",
            "cultist", "zombie", "ghoul", "shadow", "animated_armor", "goblin", "kobold", "hobgoblin", "bugbear", "orc", "ogre", "skeleton",
            "skeleton_mage", "wolf", "dire_wolf", "brown_bear", "owlbear", "giant_rat", "giant_spider", "giant_snake",
            "boar", "crocodile", "giant_centipede", "bat", "skeleton_minion", "skeleton_archer", "gnoll", "fighter+dwarf",
            "dog", "rat", "snake", "giant_wolf_spider", "giant_wasp" };
        var frames = new List<Image>();
        for (int i = 0; i < kinds.Length; i++)
        {
            var mood = i < 4 ? PortraitMood.Party : i < 11 ? PortraitMood.Friendly : i == 15 ? PortraitMood.Mysterious : PortraitMood.Hostile;
            var tex = await studio.RenderKind(kinds[i], 7, 256, mood);
            frames.Add(tex.GetImage());
        }
        SaveSheet("actors-portraits", frames, 8, 256);
        var big = await studio.RenderKind("wizard", 7, 512, PortraitMood.Party);
        big.GetImage().SavePng(_out.PathJoin("actors-portrait-512.png"));
        var again = await studio.RenderKind("wizard", 7, 512, PortraitMood.Party);
        GD.Print("portrait cache hit: ", ReferenceEquals(big, again));
    }

    async Task Skirmish()
    {
        ClearStage();
        await Frames(2);
        // the VFX library is optional at compile time (separate folder); install its bridge when present
        Type.GetType("DmGame.Actors.Vfx.ActorVfxBridge")?.GetMethod("Install")?.Invoke(null, null);
        var frames = new List<Image>();
        var fighter = Spawn("fighter", new Vector3(-4, 0, 1), -90);
        var wizard = Spawn("wizard", new Vector3(-4, 0, -1.4f), -90);
        var goblin = Spawn("goblin", new Vector3(2, 0, 1), 90, 3);
        var orc = Spawn("orc", new Vector3(4, 0, -1), 90, 5);
        foreach (var v in new[] { fighter, wizard, goblin, orc }) v.InCombat = true;
        int steps = 0;
        fighter.Footstep += (_, _) => steps++;
        Look(new Vector3(0f, 6.2f, 8.2f), new Vector3(0f, 0.7f, 0.2f), 34);
        await Frames(30);
        bool done = false;
        int frameNo = 0;
        async Task Recorder()
        {
            while (!done)
            {
                if (frameNo++ % 14 == 0 && frames.Count < 30) frames.Add(Crop(await Grab(), 0.04f, 0.2f, 0.96f, 0.88f));
                await Frames(1);
            }
        }
        var rec = Recorder();
        await fighter.MoveAlong(new[] { new Vector3(-2, 0, 1), new Vector3(-0.5f, 0, 2.4f), new Vector3(0.6f, 0, 1.4f) }, MoveKind.Jog);
        await fighter.Attack(goblin.GlobalPosition, AttackKind.Melee, () => goblin.PlayHit());
        await goblin.Attack(fighter.GlobalPosition, AttackKind.Melee, () => fighter.PlayDodge());
        await wizard.Cast(orc.GlobalPosition, "fire_bolt", 0.3f, null, () => orc.PlayHit(new Color(1f, 0.5f, 0.1f)));
        await orc.MoveAlong(new[] { new Vector3(2.6f, 0, -0.6f), new Vector3(1.6f, 0, 0.1f) }, MoveKind.Walk);
        await orc.Attack(fighter.GlobalPosition, AttackKind.Melee, () => fighter.PlayHit());
        await fighter.Attack(goblin.GlobalPosition, AttackKind.Melee, () => { goblin.PlayHit(); _ = goblin.Die(); });
        await Frames(70);
        done = true;
        await rec;
        GD.Print($"skirmish: {frames.Count} frames, fighter footsteps={steps}");
        SaveSheet("actors-skirmish", frames, 5, 640);
    }

    async Task Perf()
    {
        ClearStage();
        await Frames(2);
        string[] kinds = { "fighter", "rogue", "wizard", "cleric", "guard", "commoner", "villager", "bandit", "goblin", "orc", "zombie", "skeleton", "wolf", "giant_spider", "commoner", "villager", "goblin", "goblin", "cultist", "ogre" };
        ulong t0 = Time.GetTicksMsec();
        var views = new List<ActorView>();
        for (int i = 0; i < kinds.Length; i++)
            views.Add(Spawn(kinds[i], new Vector3((i % 5 - 2) * 2f, 0, -(i / 5) * 2f), 180, (ulong)(i * 13 + 1)));
        ulong build = Time.GetTicksMsec() - t0;
        Look(new Vector3(0, 11f, 9f), new Vector3(0, 0.6f, -3f), 36);
        await Frames(120);
        foreach (var v in views) v.Animator.SetLocomotion(MoveKind.Jog, 1f);
        var rid = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(rid, true);
        await Frames(30);
        double cpu = 0, gpu = 0, proc = 0; const int n = 120;
        long tris = 0, draws = 0;
        ulong w0 = Time.GetTicksUsec();
        for (int i = 0; i < n; i++)
        {
            await Frames(1);
            cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid) + RenderingServer.GetFrameSetupTimeCpu();
            gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
            proc += Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0;
            tris = (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame);
            draws = (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
        }
        double wall = (Time.GetTicksUsec() - w0) / 1000.0 / n;
        GD.Print($"PERF 20 actors @{GetViewport().GetVisibleRect().Size}: build {build} ms total ({build / (float)kinds.Length:0.0} ms/actor incl. first-use asset loads); render cpu {cpu / n:0.00} ms, gpu {gpu / n:0.00} ms, process {proc / n:0.00} ms, wall {wall:0.00} ms/frame (vsync-bound); {tris} tris, {draws} draw calls");
        await Shot("actors-perf-20");
    }

    /// <summary>DM_CLIP=a,b: prints measured clip facts (length, hit time, stride speed).</summary>
    async Task Clip()
    {
        foreach (var clip in OS.GetEnvironment("DM_CLIP").Split(','))
        {
            var info = HumanoidClips.Info(clip);
            GD.Print($"clip {clip}: len {info.Length:0.00} hit {info.HitTime:0.00} stride {info.StrideSpeed:0.00} m/s step {info.StepInterval:0.00}");
        }
        await Frames(1);
    }
}
