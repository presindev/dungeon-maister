using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dm.Core.Campaign;
using DmGame.UI;
using DmGame.UI.Models;
using Godot;

namespace DmGame.Game;

// On-demand panels and menus: journal, character sheet, inventory, map, level-up, camp (rest, export), pause,
// checkpoints.
public partial class WorldScene
{
    string _lastSaved = "";
    Control? _pause;

    void WirePanels()
    {
        Hud.Dock.JournalRequested += () => { if (Hud.Panel is JournalPanel) Hud.ClosePanel(); else OpenJournal(JournalTab.Story); };
        Hud.Dock.CharacterRequested += () => { if (Hud.Panel is CharacterSheetPanel) Hud.ClosePanel(); else OpenSheet(_selectedMember ?? View.PlayerId); };
        Hud.Dock.InventoryRequested += () => { if (Hud.Panel is InventoryPanel) Hud.ClosePanel(); else OpenInventory(_selectedMember ?? View.PlayerId); };
        Hud.Dock.MapRequested += () => { if (Hud.Panel is MapOverview) Hud.ClosePanel(); else OpenMap(); };
        Hud.Dock.MenuRequested += OpenPause;
        Hud.Minimap.ExpandRequested += OpenMap;
        Hud.Party.MemberSelected += SelectMember;
        Hud.Party.MemberOpened += OpenSheet;
        Hud.Party.LevelUpRequested += OpenLevelUp;
        Hud.Toasts.ToastActivated += (kind, refId) =>
        {
            switch (kind)
            {
                case ToastKind.Thread: OpenJournal(JournalTab.Threads, refId); break;
                case ToastKind.Clock: OpenJournal(JournalTab.Clocks, refId); break;
                case ToastKind.Promise: OpenJournal(JournalTab.Promises, refId); break;
                case ToastKind.Ruling: OpenJournal(JournalTab.Rulings, refId); break;
                case ToastKind.Item: OpenInventory(View.PlayerId); break;
            }
        };
        bool es = Loc.Language == "es";
        var camp = UiKit.IconButton(Icons.Has("rest") ? "rest" : "info", 34, ButtonStyle.Ghost, OpenCamp,
            new Tip(es ? "Acampar" : "Camp", es ? "Descanso corto o largo, y exportar la crónica." : "Take a short or long rest, or export the chronicle.", "", "R"));
        camp.Name = "CampButton";
        Hud.AddChild(camp);
        Hud.MoveChild(camp, Hud.Dock.GetIndex() + 1);   // under panels and modals, beside the dock
        camp.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight, Control.LayoutPresetMode.Minsize);
        camp.GrowHorizontal = Control.GrowDirection.Begin;
        camp.OffsetRight = -GameHud.Edge - 200 - 14; camp.OffsetLeft = camp.OffsetRight - 34; camp.OffsetTop = GameHud.Edge + 52; camp.OffsetBottom = camp.OffsetTop + 34;
    }

    PartyMemberView? Member(string id) => View.Party.FirstOrDefault(p => p.Sheet.Id == id) ?? Player;

    /// <summary>The journal as it stands, with the summary of a scene that closed a moment ago already filed.</summary>
    static JournalVm JournalNow(Dm.Core.Campaign.GameSession s) { s.DrainBackground(); return Adapters.Journal(s, s.View()); }

    public async void OpenJournal(JournalTab tab = JournalTab.Story, string selectId = "")
    {
        try
        {
            var (vm, met) = await Host.Run(s => (JournalNow(s),
                s.State.Creatures.Values.Where(c => s.State.Story.Register.Get(c.Id) is { KnownToParty: true, LastSeenScene: >= 0 }).Select(s.PublicCreature).ToList()));
            // people met in other places have a face too
            foreach (var c in met) App.RequestPortrait(Adapters.PortraitKey(c.Id), ActorLooks.For(c), ActorLooks.Seed(c.Id), ActorLooks.Mood(c.Attitude));
            var panel = Hud.OpenJournal(vm, tab, selectId);
            panel.RuleSearchChanged += query =>
            {
                try { panel.SetModel(vm with { Rules = Adapters.Rules(Packs, query) }); } catch (Exception e) { GD.Print("[game] rules search: " + e.Message); }
            };
            if (tab == JournalTab.Rules && selectId.Length > 0) panel.ShowRule(selectId);
        }
        catch (Exception e) { GD.PushError("[game] journal: " + e); SystemLine(e.Message, "warning"); }
    }

    public void OpenSheet(string id)
    {
        var m = Member(id);
        if (m is null) return;
        try
        {
            var sheet = Hud.OpenSheet(Adapters.Sheet(Packs, m));
            sheet.InventoryRequested += OpenInventory;
            sheet.LevelUpRequested += OpenLevelUp;
            sheet.RuleRequested += rule => OpenJournal(JournalTab.Rules, rule);
            string owner = m.Sheet.Id;
            sheet.PowerUsed += (power, target, ritual) => _ = UsePower(owner, power.IsSpell, power.Id, target, ritual);
        }
        catch (Exception e) { GD.PushError("[game] sheet: " + e); }
    }

    /// <summary>Casts a spell or uses a feature from the sheet. What is a matter for the story goes to the composer, to be said to the DM.</summary>
    public async Task UsePower(string owner, bool spell, string id, string target, bool ritual)
    {
        string[]? targets = target.Length > 0 ? new[] { target } : null;
        var o = await Command(s => spell ? s.CastSpell(owner, id, targets, ritual) : s.UseFeature(owner, id, target.Length > 0 ? target : null), false);
        if (o is not { Ok: true }) return;
        if (o.Escalate is { Length: > 0 } text)
        {
            if (Hud.Panel is CharacterSheetPanel) Hud.ClosePanel();
            Hud.Composer.SetAddressee("dm");
            Hud.Composer.FocusInput(text);
            return;
        }
        if (Hud.Panel is CharacterSheetPanel panel && Member(owner) is { } m) panel.SetModel(Adapters.Sheet(Packs, m));
    }

    public void OpenInventory(string id)
    {
        var m = Member(id);
        if (m is null) return;
        try
        {
            string owner = m.Sheet.Id;
            var inv = Hud.OpenInventory(Adapters.Inventory(Packs, m));
            inv.SheetRequested += OpenSheet;
            inv.ItemActivated += item => _ = InventoryCommand(owner, s => s.UseItem(owner, item));
            inv.EquipRequested += (item, slot) =>
            {
                string? engine = Adapters.EngineSlotFor(Packs, slot, item);
                if (engine is null) { Audio.PlaySfx("ui.error"); return; }
                _ = InventoryCommand(owner, s => s.Equip(owner, item, engine));
            };
            inv.UnequipRequested += item =>
            {
                string? engine = Adapters.EquippedEngineSlot(Member(owner)!, item);
                if (engine is not null) _ = InventoryCommand(owner, s => s.Equip(owner, null, engine));
            };
            inv.DropRequested += item =>
            {
                Hud.ClosePanel();
                Hud.Composer.SetAddressee("dm");
                Hud.Composer.FocusInput(Loc.Language == "es" ? $"Dejo caer {item.Replace('_', ' ')}." : $"I drop the {item.Replace('_', ' ')}.");
            };
        }
        catch (Exception e) { GD.PushError("[game] inventory: " + e); }
    }

    async Task InventoryCommand(string owner, Func<GameSession, CommandOutcome> call)
    {
        var o = await Command(call, false);
        if (o is { Ok: true })
        {
            Audio.PlaySfx("item.equip.metal");
            if (Hud.Panel is InventoryPanel panel && Member(owner) is { } m) panel.SetModel(Adapters.Inventory(Packs, m));
        }
    }

    public void OpenMap()
    {
        var foot = new List<float>();
        var map = Hud.OpenMap(ClientMap.Minimap(View, foot));
        map.CellClicked += (x, y) => { Hud.ClosePanel(); if (Level != null) { _cameraHeld = true; Rig.FocusOn(Level.CellToWorld(new Dm.Core.Common.GridPos(x, y))); } };
    }

    public void OpenLevelUp(string id)
    {
        var m = Member(id);
        if (m is null || !m.CanLevelUp || Busy) return;
        try
        {
            var screen = new LevelUpScreen();
            screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            Hud.ShowModal(screen);
            screen.SetModel(Adapters.LevelUp(Packs, m));
            Audio.PlayStinger("level_up");
            screen.Cancelled += () => screen.QueueFree();
            screen.Confirmed += async picks =>
            {
                screen.QueueFree();
                var choices = Adapters.ToChoices(Packs, m, picks);
                var o = await Command(s => s.LevelUp(m.Sheet.Id, choices), false);
                if (o is { Ok: true })
                {
                    Audio.PlaySfx("level_up");
                    Hud.Toasts.Push(new ToastVm(ToastKind.Info, m.Sheet.Name, Loc.Language == "es" ? "Sube de nivel." : "Gains a level."));
                    if (Actors.TryGetValue(m.Sheet.Id, out var a)) { _ = a.PlayAction(DmGame.Actors.ActionKind.Cheer); Hud.Floating.Spawn(a.AimPoint + Vector3.Up, new FloatingTextVm(FloatingTextKind.Note, 0, "", false, Loc.Language == "es" ? "¡Nivel!" : "Level up!")); }
                }
            };
        }
        catch (Exception e) { GD.PushError("[game] level up: " + e); }
    }

    ModalDialog? _camp;

    /// <summary>Puts the camp dialog away without choosing (a fight began, or a panel command closed everything).</summary>
    public void CloseCamp()
    {
        if (_camp is { } c && IsInstanceValid(c)) c.QueueFree();
        _camp = null;
    }

    public void OpenCamp()
    {
        if (Busy || App.CurrentScreen != null || _camp != null) return;
        bool es = Loc.Language == "es";
        if (InCombat)
        {
            Hud.Toasts.Push(new ToastVm(ToastKind.Info, es ? "Ahora no" : "Not now", es ? "No se puede acampar en mitad de un combate." : "There is no making camp in the middle of a fight."));
            return;
        }
        var dlg = new ModalDialog(es ? "Acampar" : "Make camp",
            es ? "Un descanso corto dura una hora y permite gastar dados de golpe. Un descanso largo dura ocho horas: el mundo sigue su curso mientras dormís."
               : "A short rest takes an hour and lets you spend Hit Dice. A long rest takes eight hours, and the world does not wait while you sleep.", Icons.Has("rest") ? "rest" : "info", FrameStyle.Glass, 720);
        dlg.AddButton("wait", es ? "Esperar dos horas" : "Wait two hours", ButtonStyle.Normal);
        dlg.AddButton("short", es ? "Descanso corto" : "Short rest", ButtonStyle.Normal);
        dlg.AddButton("long", es ? "Descanso largo" : "Long rest", ButtonStyle.Primary);
        dlg.AddButton("export", es ? "Exportar crónica" : "Export chronicle", ButtonStyle.Ghost);
        dlg.AddButton("cancel", Loc.T("shell.common.back"), ButtonStyle.Ghost, true);
        Hud.ShowModal(dlg);
        _camp = dlg;
        dlg.Closed += async id =>
        {
            _camp = null;
            if (id is "short" or "long") await DoRest(id == "long");
            else if (id == "wait") await DoWait(120);
            else if (id == "export") await Export();
        };
    }

    /// <summary>Rests (the engine decides what is recovered and what the world does meanwhile), then lets the DM speak (the after_rest beat).</summary>
    public async Task DoRest(bool longRest)
    {
        bool es = Loc.Language == "es";
        if (longRest) await App.FadeTo(1f, 0.6f);
        var o = await Command(s => s.Rest(longRest ? RestKind.Long : RestKind.Short));
        if (longRest) await App.FadeTo(0f, 0.8f);
        if (o is { Ok: true })
        {
            Audio.PlaySfx("ui.confirm");
            Hud.Caption.ShowCaption(longRest ? (es ? "Descanso largo" : "A long rest") : (es ? "Descanso corto" : "A short rest"), Adapters.When(View.WorldMinutes));
        }
    }

    /// <summary>Lets time pass without resting; the DM then tells what the world did meanwhile (the time_passed beat).</summary>
    public async Task DoWait(int minutes)
    {
        bool es = Loc.Language == "es";
        await App.FadeTo(1f, 0.5f);
        var o = await Command(s => s.Wait(minutes));
        await App.FadeTo(0f, 0.7f);
        if (o is { Ok: true }) Hud.Caption.ShowCaption(es ? "Pasa el tiempo" : "Time passes", Adapters.When(View.WorldMinutes));
    }

    // ── automation hooks (the same engine calls the panels make) ──

    public async Task ScriptInventory(string what, string itemId, string arg)
    {
        string owner = View.PlayerId;
        var m = Member(owner)!;
        switch (what)
        {
            case "use": await InventoryCommand(owner, s => s.UseItem(owner, itemId)); break;
            case "equip":
            {
                string? slot = arg.Length > 0 ? arg : Packs.Rules.Weapons.ContainsKey(itemId) ? "main_hand" : Packs.Rules.Armor.TryGetValue(itemId, out var armor) ? (armor.Id == "shield" ? "shield" : "armor") : null;
                GD.Print($"[auto] equip {itemId} -> slot {slot}");
                if (slot is not null) await InventoryCommand(owner, s => s.Equip(owner, itemId, slot));
                break;
            }
            case "unequip":
            {
                string? slot = Adapters.EquippedEngineSlot(m, itemId);
                GD.Print($"[auto] unequip {itemId} from slot {slot}");
                if (slot is not null) await InventoryCommand(owner, s => s.Equip(owner, null, slot));
                break;
            }
            case "give":
            {
                string to = arg.Length > 0 ? arg : View.Party.FirstOrDefault(p => p.Sheet.Id != owner)?.Sheet.Id ?? "";
                await InventoryCommand(owner, s => s.Give(owner, to, itemId, 1));
                break;
            }
        }
    }

    public async Task ScriptRestoreFirst()
    {
        var list = await Host.Run(s => s.ListCheckpoints());
        if (list.Count == 0) { GD.Print("[auto] no checkpoint"); return; }
        var first = list.OrderBy(c => c.Revision).First();
        GD.Print($"[auto] restoring checkpoint '{first.Label}' rev {first.Revision}");
        await Restore(first.CheckpointId);
    }

    async Task Export()
    {
        try
        {
            string path = await Host.Run(s => s.Export(OS.GetEnvironment("DM_SAVE_DB") is { Length: > 0 } db ? System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(db))!, "exports") : null));
            Hud.Toasts.Push(new ToastVm(ToastKind.Info, Loc.Language == "es" ? "Crónica exportada" : "Chronicle exported", path, "", 0, 0, 0, 8f));
            GD.Print("[game] exported to " + path);
        }
        catch (Exception e) { SystemLine(e.Message, "warning"); }
    }

    public async void QuickSave()
    {
        if (Busy) return;
        try
        {
            var cp = await Host.Run(s => s.CreateCheckpoint(Loc.Language == "es" ? "Guardado manual" : "Manual save"));
            _lastSaved = DateTime.Now.ToString("HH:mm");
            Hud.Toasts.Push(new ToastVm(ToastKind.Info, Loc.Language == "es" ? "Partida guardada" : "Game saved", cp.Label));
            Audio.PlaySfx("ui.confirm");
        }
        catch (Exception e) { SystemLine(e.Message, "warning"); }
    }

    public void OpenPause()
    {
        if (_pause != null && IsInstanceValid(_pause)) return;
        Hud.ClosePanel();
        var menu = App.Overlay(new PauseMenu());
        _pause = menu;
        menu.SetModel(Adapters.Pause(View, _lastSaved.Length > 0 ? _lastSaved : (Loc.Language == "es" ? "tras cada acción" : "after every action")));
        Audio.SetMuffled(true);
        menu.TreeExited += () => { _pause = null; Audio.SetMuffled(false); };
        menu.ResumeRequested += () => App.CloseScreen(menu);
        menu.SaveRequested += () => { App.CloseScreen(menu); QuickSave(); };
        menu.LoadRequested += () => { App.CloseScreen(menu); OpenSaves(); };
        menu.JournalRequested += () => { App.CloseScreen(menu); OpenJournal(); };
        menu.SettingsRequested += () => App.ShowSettings();
        menu.QuitToTitleRequested += () => { App.CloseScreen(menu); _ = App.QuitToTitle(); };
    }

    public async void OpenSaves()
    {
        try
        {
            var vm = await Host.Run(Adapters.Saves);
            var browser = App.Overlay(new SaveBrowser());
            browser.SetModel(vm);
            browser.Closed += () => App.CloseScreen(browser);
            browser.LoadRequested += id => { App.CloseScreen(browser); _ = Restore(id); };
            browser.BranchRequested += id => { App.CloseScreen(browser); _ = Restore(id); };
            browser.DeleteConfirmed += async id =>
            {
                bool gone = await Host.Run(s => s.DeleteCheckpoint(id));
                GD.Print($"[game] checkpoint {id} deleted: {gone}");
                if (!gone) Hud.Toasts.Push(new ToastVm(ToastKind.Info, Loc.Language == "es" ? "No se puede borrar" : "It cannot be deleted", Loc.Language == "es" ? "Siempre queda al menos un punto de control." : "One checkpoint always remains."));
                if (IsInstanceValid(browser)) browser.SetModel(await Host.Run(Adapters.Saves));
            };
        }
        catch (Exception e) { GD.PushError("[game] saves: " + e); }
    }

    async Task Restore(string checkpointId)
    {
        if (Busy) return;
        SetBusy(true);
        try
        {
            await App.FadeTo(1f, 0.3f);
            var o = await Host.Run(s => s.RestoreCheckpoint(checkpointId));
            if (!o.Ok) { await App.FadeTo(0f); SystemLine(o.Error ?? "Could not restore.", "warning"); return; }
            View = Host.ViewNow();
            _endingShown = false; _deathShown = false;
            RebuildLevel();
            await ApplyView(View, true);
            SnapCamera();
            Hud.Narration.SetTranscript(Adapters.Transcript(View));
            await App.FadeTo(0f, 0.5f);
            Hud.Caption.ShowCaption(View.LocationName, Adapters.When(View.WorldMinutes));
        }
        finally { SetBusy(false); }
        await ResumePending();
        await DrainBeats();
    }
}
