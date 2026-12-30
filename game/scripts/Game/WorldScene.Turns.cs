using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Channels;
using System.Threading.Tasks;
using Dm.Core.Campaign;
using DmGame.UI;
using DmGame.UI.Models;
using Godot;

namespace DmGame.Game;

// The session presenter: free text → DM turn stream → narration, speech, dice, events; deterministic commands →
// events and the new view. One thing runs at a time; the composer queues what the player types meanwhile.
public partial class WorldScene
{
    int _busy;
    int _lineSeq;
    string? _selectedMember;
    bool _cameraHeld;
    CheckInfo? _lastCheck;
    bool _ducked;
    /// <summary>True while a DM turn or a command is being resolved or animated.</summary>
    public bool Busy => _busy > 0;
    /// <summary>True while a model call is in flight (for the automation and the frame-time probe).</summary>
    public bool DmThinking { get; private set; }
    public bool StakesPending { get; private set; }
    public TurnResult? LastResult { get; private set; }
    public int TurnsCompleted { get; private set; }
    public int SpeechCount { get; private set; }

    void SetBusy(bool on)
    {
        _busy = Math.Max(0, _busy + (on ? 1 : -1));
        if (Hud?.Composer != null && Hud.Composer.Busy != Busy) Hud.Composer.Busy = Busy;
        if (!Busy && _ready && InCombat) RefreshCombatUi();
    }

    string NextId(string prefix) => prefix + (++_lineSeq);

    void WireHud()
    {
        Hud.Composer.EmptyKey = go => Hud.Dice.TakeKey(go);
        Hud.Composer.TextSubmitted += (text, to) => _ = SubmitText(text, to);
        Hud.World.VerbChosen += (target, verb) => _ = OnVerb(target, verb);
        Hud.World.DescribeRequested += target => DescribeTarget(target);
        Hud.Minimap.CellClicked += (x, y) => { if (Level != null) Rig.FocusOn(Level.CellToWorld(new Dm.Core.Common.GridPos(x, y))); };
        WirePanels();
        WireCombat();
    }

    public void SystemLine(string text, string icon = "") =>
        Hud.Narration.AddLine(new NarrationLineVm(NextId("s"), NarrationKind.System, text, Icon: icon), false);

    void Duck(bool on)
    {
        if (on == _ducked) return;
        _ducked = on;
        if (on) Audio.BeginNarrationDuck(); else Audio.EndNarrationDuck();
    }

    /// <summary>The player typed something: one DM turn, then whatever the DM wants to add.</summary>
    public async Task SubmitText(string text, string? addressee)
    {
        text = text.Trim();
        if (text.Length == 0 || View.Ended is not null) return;
        if (Busy) return;
        string? to = string.IsNullOrEmpty(addressee) || addressee == "dm" ? null : addressee;
        if (StakesPending) { Hud.Dice.Dismiss(); StakesPending = false; }
        string toName = to is null ? "" : View.Creatures.FirstOrDefault(c => c.Id == to)?.Name ?? View.Party.FirstOrDefault(p => p.Sheet.Id == to)?.Sheet.Name ?? "";
        var me = Player;
        int mark = _lineSeq;
        Hud.Narration.AddLine(new NarrationLineVm(NextId("p"), NarrationKind.Player, text, me?.Sheet.Id ?? "", me?.Sheet.Name ?? "", Adapters.PortraitKey(me?.Sheet.Id ?? ""),
            toName.Length > 0 ? (Loc.Language == "es" ? "a " : "to ") + toName : ""), false);
        CancelTargeting();
        await RunTurn(Host.Stream((s, ct) => s.SubmitTextAsync(text, to, ct)), text, mark);
        await DrainBeats();
        await CheckEndings();
    }

    public async Task DrainBeats()
    {
        for (int guard = 0; guard < 6 && View.HasPendingBeats && View.Ended is null && !StakesPending; guard++)
            await RunTurn(Host.Stream((s, ct) => s.PendingDmBeatsAsync(ct)));
    }

    /// <summary>A save loaded in the middle of a stakes offer or a DM question.</summary>
    async Task ResumePending()
    {
        if (View.Pending is { Kind: "stakes", Check: { } check }) await OfferStakes(check);
        else if (View.Pending is { Kind: "question", Question: { Length: > 0 } q })
            Hud.Narration.AddLine(new NarrationLineVm(NextId("q"), NarrationKind.System, q, Icon: "question"), false);
    }

    async Task OfferStakes(CheckInfo check)
    {
        _lastCheck = check;
        StakesPending = true;
        Hud.Dice.ShowCheck(Adapters.Check(Packs, check, View));
        Audio.PlayStinger("danger");
        bool go = await Hud.Dice.AskGoAhead();
        if (!StakesPending) return;   // superseded by new text
        StakesPending = false;
        if (!go) Hud.Dice.Dismiss();
        await RunTurn(Host.Stream((s, ct) => s.AnswerStakesAsync(go, ct)));
    }

    /// <summary>Automation hook: answers the visible stakes card as the buttons would.</summary>
    public void AnswerStakesFromScript(bool go)
    {
        var key = new InputEventKey { Keycode = go ? Key.Enter : Key.Escape, Pressed = true };
        Input.ParseInputEvent(key);
    }

    static int SeqOf(string id) { int i = 0; while (i < id.Length && !char.IsDigit(id[i])) i++; return int.TryParse(id.AsSpan(i), out int n) ? n : -1; }

    /// <summary>
    /// Shows one stream of turn updates. The protocol (Director README, "What a client must handle"): a final
    /// Narration (the lead-in) may be followed by Thinking and more deltas; deltas may follow a RollResult; a final
    /// Narration replaces the streamed draft of the same paragraph; after Failed everything shown since the turn
    /// began is withdrawn (<paramref name="mark"/> is the line counter before the turn, the player's echo included).
    /// </summary>
    async Task RunTurn(ChannelReader<TurnUpdate> reader, string? draft = null, int? mark = null)
    {
        SetBusy(true);
        int turnMark = mark ?? _lineSeq;
        var streamed = new System.Text.StringBuilder();
        bool streaming = false;
        CheckInfo? stakes = null;
        string? draftLine = null;
        void DropDraft()
        {
            if (draftLine is not { } id) return;
            draftLine = null;
            Hud.Narration.RemoveLines(vm => vm.Id == id);
        }
        try
        {
            await foreach (var u in reader.ReadAllAsync())
            {
                // a draft of the stakes stands only until the ruling itself says something
                if (u.Kind is not (TurnUpdateKind.Thinking or TurnUpdateKind.StakesDraft)) DropDraft();
                switch (u.Kind)
                {
                    case TurnUpdateKind.StakesDraft:
                        if (streaming) { Hud.Narration.EndLine(); streaming = false; }
                        DropDraft();
                        if (string.IsNullOrWhiteSpace(u.Text)) break;
                        draftLine = NextId("sd");
                        Hud.Narration.AddLine(new NarrationLineVm(draftLine, NarrationKind.System, u.Text!, Icon: "d20"));
                        break;
                    case TurnUpdateKind.Thinking:
                        // may come again mid-turn (after the lead-in, while the ruling is written)
                        if (streaming) { Hud.Narration.EndLine(); streaming = false; }
                        DmThinking = true;
                        Hud.Narration.SetActivity(DmActivity.Thinking);
                        break;
                    case TurnUpdateKind.NarrationDelta:
                        DmThinking = false;
                        if (!streaming) { Hud.Narration.BeginLine(new NarrationLineVm(NextId("n"), NarrationKind.Narration, "")); streaming = true; streamed.Clear(); Duck(true); }
                        Hud.Narration.SetActivity(DmActivity.Speaking);
                        streamed.Append(u.Text ?? "");
                        Hud.Narration.AppendDelta(u.Text ?? "");
                        break;
                    case TurnUpdateKind.NarrationReset:
                        if (streaming) { Hud.Narration.DiscardStreaming(); streaming = false; }
                        Hud.Narration.SetActivity(DmActivity.Thinking);
                        break;
                    case TurnUpdateKind.Narration:
                        DmThinking = false;
                        if (streaming)
                        {
                            // the validated paragraph replaces its draft
                            streaming = false;
                            if (string.IsNullOrWhiteSpace(u.Text) || streamed.ToString().Trim() == u.Text!.Trim()) Hud.Narration.EndLine();
                            else { Hud.Narration.DiscardStreaming(); Hud.Narration.AddLine(new NarrationLineVm(NextId("n"), NarrationKind.Narration, u.Text!), false); }
                        }
                        else if (!string.IsNullOrWhiteSpace(u.Text)) { Hud.Narration.AddLine(new NarrationLineVm(NextId("n"), NarrationKind.Narration, u.Text!)); Duck(true); }
                        break;
                    case TurnUpdateKind.Speech:
                        DmThinking = false;
                        if (streaming) { Hud.Narration.EndLine(); streaming = false; }
                        // one voice at a time: the next speaker waits until the last line has had time to be read out
                        if (_speechFreeAt - Time.GetTicksMsec() / 1000.0 is > 0 and var hold) await Motion.Wait(this, (float)Math.Min(hold, 4.5));
                        Speak(u.SpeakerId ?? "", u.SpeakerName ?? "", u.Text ?? "");
                        _speechFreeAt = Time.GetTicksMsec() / 1000.0 + Math.Clamp((u.Text ?? "").Length / 38.0 + 0.6, 1.2, 4.5);
                        break;
                    case TurnUpdateKind.StakesOffered:
                        if (streaming) { Hud.Narration.EndLine(); streaming = false; }
                        stakes = u.Check;
                        break;
                    case TurnUpdateKind.CheckRolling:
                        if (streaming) { Hud.Narration.EndLine(); streaming = false; }
                        _lastCheck = u.Check;
                        if (u.Check is not null) Hud.Dice.ShowCheck(Adapters.Check(Packs, u.Check, View));
                        await Motion.Wait(this, 0.9f);
                        break;
                    case TurnUpdateKind.RollResult:
                        if (u.Roll is { } roll) await ShowRoll(roll);
                        break;
                    case TurnUpdateKind.Events:
                        if (streaming) { Hud.Narration.EndLine(); streaming = false; }
                        // An order the rules carried out is being shown; nobody is thinking about it.
                        if (u.Events is { Count: > 0 }) { DmThinking = false; Hud.Narration.SetActivity(DmActivity.Idle); }
                        if (u.Events is { Count: > 0 } events) await Events.Play(events, Host.ViewNow());
                        break;
                    case TurnUpdateKind.Question:
                        if (streaming) { Hud.Narration.EndLine(); streaming = false; }
                        Hud.Narration.AddLine(new NarrationLineVm(NextId("q"), NarrationKind.System, u.Text ?? "", Icon: "question"));
                        Hud.Composer.SetAddressee("dm");
                        Hud.Composer.FocusInput();
                        break;
                    case TurnUpdateKind.Degraded:
                        Hud.Narration.SetBackend(DmBackend.Resting);
                        break;
                    case TurnUpdateKind.Completed:
                        DmThinking = false;
                        LastResult = u.Result;
                        TurnsCompleted++;
                        if (u.Result is { } r)
                        {
                            if (!r.Degraded && App.Scripted is null) Hud.Narration.SetBackend(DmBackend.Available);
                            GD.Print($"[game] turn {r.Task}: {r.Resolution}{(r.Outcome is null ? "" : " " + r.Outcome)} in {r.LatencyMs} ms (first text {r.FirstTextMs} ms, repairs {r.Repairs}{(r.Rejections.Count > 0 ? " " + string.Join(",", r.Rejections) : "")})");
                            await ApplyView(r.View ?? Host.ViewNow());
                        }
                        break;
                    case TurnUpdateKind.Failed:
                        DmThinking = false;
                        LastResult = u.Result;
                        TurnsCompleted++;
                        streaming = false;
                        Hud.Narration.RemoveLines(vm => SeqOf(vm.Id) > turnMark && !vm.Id.StartsWith("ev"));
                        Hud.World.ClearSpeech();
                        foreach (var a in Actors.Values) a.SetTalking(false);
                        Hud.Dice.Dismiss();
                        GD.Print("[game] turn failed: " + (u.Text ?? u.Result?.Error));
                        SystemLine(Loc.Language == "es" ? "El Dungeon Master ha perdido el hilo; no ha cambiado nada. Tus palabras siguen en el cuadro de texto."
                            : "The Dungeon Master lost the thread; nothing has changed. Your words are back in the box.", "warning");
                        if (draft is not null && (u.Result?.KeepDraft ?? true) && Hud.Composer.Draft.Length == 0) Hud.Composer.FocusInput(draft);
                        Audio.PlaySfx("ui.error");
                        await ApplyView(Host.ViewNow());
                        break;
                }
            }
        }
        catch (Exception e)
        {
            GD.PushError("[game] turn pump: " + e);
            SystemLine("Something went wrong showing that turn: " + e.Message, "warning");
        }
        finally
        {
            DmThinking = false;
            if (streaming) Hud.Narration.EndLine();
            Hud.Narration.SetActivity(DmActivity.Idle);
            Duck(false);
            SetBusy(false);
        }
        if (stakes is not null) await OfferStakes(stakes);
    }

    async Task ShowRoll(RollInfo roll)
    {
        var vm = Adapters.Roll(_lastCheck, roll);
        if (!Hud.Dice.IsOpen && _lastCheck is not null) Hud.Dice.ShowCheck(Adapters.Check(Packs, _lastCheck, View));
        Audio.PlaySfx("dice.roll");
        if (Hud.Dice.IsOpen) await Hud.Dice.PlayRoll(vm);
        else await Hud.Dice.PlayRollCompact(vm);
        bool crit = vm.Outcome is RollOutcome.CriticalSuccess or RollOutcome.CriticalFailure;
        Audio.PlayStinger(crit && roll.Success ? "crit" : roll.Success ? "roll_success" : "roll_failure");
        string target = roll.Dc is int dc ? $" vs DC {dc}" : "";
        string label = roll.Label.Length > 0 ? roll.Label : _lastCheck?.Label ?? "d20";
        Hud.Narration.AddLine(new NarrationLineVm(NextId("r"), NarrationKind.Roll, $"{label} {roll.Total}{target}",
            Outcome: roll.Success ? (vm.Outcome == RollOutcome.CriticalSuccess ? "crit_success" : "success") : (vm.Outcome == RollOutcome.CriticalFailure ? "crit_failure" : "failure")), false);
        await Motion.Wait(this, App.Automated ? 2.2f : 1.5f);
        Hud.Dice.Dismiss();
        _lastCheck = null;
    }

    double _speechFreeAt;

    void Speak(string speakerId, string name, string text)
    {
        if (text.Length == 0) return;
        SpeechCount++;
        bool companion = IsParty(speakerId);
        Hud.Narration.AddLine(new NarrationLineVm(NextId("d"), companion ? NarrationKind.Companion : NarrationKind.NpcSpeech, text, speakerId, name, Adapters.PortraitKey(speakerId)));
        Duck(true);
        if (!Actors.TryGetValue(speakerId, out var actor)) return;
        float seconds = Mathf.Clamp(text.Length * 0.055f + 1.5f, 3f, 9f);
        Hud.World.Say(new SpeechBubbleVm(speakerId, name, text, companion ? BubbleKind.Interjection : BubbleKind.Speech, seconds), actor.GlobalPosition + new Vector3(0, actor.TopHeight + 0.75f, 0),
            actor, new Vector3(0, actor.TopHeight + 0.75f, 0));
        actor.SetTalking(true);
        if (Leader is { } lead && lead.Sheet.Id != speakerId && Actors.TryGetValue(lead.Sheet.Id, out var la) && !actor.IsMoving)
        {
            _ = actor.FaceTowards(la.GlobalPosition);
            if (!la.IsMoving && !InCombat) _ = la.FaceTowards(actor.GlobalPosition);
        }
        var timer = GetTree().CreateTimer(seconds);
        timer.Timeout += () => { if (IsInstanceValid(actor)) actor.SetTalking(false); };
    }

    // ── deterministic commands ─────────────────────────────────────────────────────────────────────────────

    /// <summary>Runs one synchronous session command off the main thread, animates its events and applies the new view.</summary>
    public async Task<CommandOutcome?> Command(Func<GameSession, CommandOutcome> call, bool followUp = true)
    {
        if (Busy || View.Ended is not null) return null;
        CommandOutcome o;
        SetBusy(true);
        try
        {
            o = await Host.Run(call);
            if (!o.Ok)
            {
                if (!string.IsNullOrEmpty(o.Error)) { SystemLine(o.Error!, "warning"); Audio.PlaySfx("ui.error"); }
                return o;
            }
            await Events.Play(o.Events, o.View);
            // in a fight the combat log already tells every blow; the narration column stays for the DM's prose
            if (!InCombat && !o.Events.Any(e => e.Type == Dm.Core.Rules.RuleEvents.CombatEnded))
                foreach (var line in o.Narration) Hud.Narration.AddLine(new NarrationLineVm(NextId("c"), NarrationKind.System, line), false);
            await ApplyView(o.View);
            if (o.StopReason is { } stop) OnStopped(stop);
        }
        catch (Exception e)
        {
            GD.PushError("[game] command: " + e);
            SystemLine(e.Message, "warning");
            return null;
        }
        finally { SetBusy(false); }
        if (!followUp) return o;
        if (o.Escalate is { Length: > 0 } text) { Hud.Composer.SetAddressee("dm"); Hud.Composer.FocusInput(text); }
        await DrainBeats();
        await CheckEndings();
        return o;
    }

    void OnStopped(string reason)
    {
        bool es = Loc.Language == "es";
        string? text = reason switch
        {
            "hostile_sighted" => es ? "Algo hostil a la vista." : "Something hostile is in sight.",
            "trap_spotted" => es ? "Has visto una trampa." : "You spot a trap.",
            "trap_triggered" => es ? "¡Una trampa!" : "A trap goes off!",
            "blocked" => es ? "El camino está cortado." : "The way is blocked.",
            "locked" => es ? "Está cerrado con llave." : "It is locked.",
            _ => null,
        };
        if (text != null) SystemLine(text, reason.StartsWith("trap") || reason == "hostile_sighted" ? "warning" : "info");
        if (reason is "hostile_sighted" or "trap_triggered") Audio.PlayStinger("danger");
    }

    async Task OnVerb(string targetId, string verb)
    {
        Hud.World.CloseRadial();
        var exit = View.Exits.FirstOrDefault(e => e.Id == targetId);
        if (exit is not null) { if (verb == "travel") await Command(s => s.UseExit(exit.Id)); return; }
        if (Actors.ContainsKey(targetId))
        {
            var c = View.Creatures.FirstOrDefault(x => x.Id == targetId);
            string name = c?.Name ?? "";
            switch (verb)
            {
                case "talk": Hud.Composer.SetAddressee(targetId); Hud.Composer.FocusInput(); break;
                case "examine": Hud.Composer.SetAddressee("dm"); Hud.Composer.FocusInput(Loc.Language == "es" ? $"Observo con atención a {name}." : $"I take a careful look at {name}."); break;
                case "attack": Hud.Composer.SetAddressee("dm"); Hud.Composer.FocusInput(Loc.Language == "es" ? $"Ataco a {name}." : $"I attack {name}."); break;
            }
            return;
        }
        var obj = View.Objects.FirstOrDefault(o => o.Id == targetId);
        if (obj is null) return;
        var lead = Leader;
        if (verb is not ("examine" or "read") && lead is not null && !InCombat && obj.Cells().Min(c => c.DistanceTo(lead.Sheet.Pos)) > 1)
        {
            var near = NearestFreeCellBeside(obj);
            if (near is { } cell)
            {
                var moved = await Command(s => s.MoveTo(cell), false);
                if (moved is not { Ok: true } || moved.StopReason is not null) { await DrainBeats(); return; }
            }
        }
        await Command(s => s.Interact(targetId, verb));
    }

    void DescribeTarget(string targetId)
    {
        Hud.World.CloseRadial();
        string name = View.Objects.FirstOrDefault(o => o.Id == targetId)?.Name ?? View.Creatures.FirstOrDefault(c => c.Id == targetId)?.Name ?? "";
        Hud.Composer.SetAddressee("dm");
        Hud.Composer.FocusInput(name.Length > 0 ? (Loc.Language == "es" ? $"Con {name}: " : $"With the {name}: ") : null);
    }

    async Task CheckEndings()
    {
        if (_endingShown) return;
        if (View.Ended is not null)
        {
            _endingShown = true;
            await Motion.Wait(this, 1.2f);
            var vm = await Host.Run(s => Adapters.Ending(s, s.View()));
            var screen = App.Overlay(new EndingScreen());
            screen.SetModel(vm);
            screen.TitleRequested += () => _ = App.QuitToTitle();
            screen.ContinueWorldRequested += () => App.CloseScreen(screen);
            return;
        }
        if (Player is { } p && p.Sheet.Dead && !_deathShown)
        {
            _deathShown = true;
            Audio.PlayStinger("death");
            Audio.SetMusicMood("defeat", 0.5f);
            var dlg = App.Overlay(new DeathDialog());
            dlg.SetModel(Adapters.Death(View));
            dlg.Chosen += (kind, companion) =>
            {
                App.CloseScreen(dlg);
                if (kind == "companion" && companion is not null) _ = Command(s => s.SetLeader(companion));
                else if (kind == "new") { _ = App.QuitToTitle(); }
                else EndTheTale();
            };
        }
    }

    /// <summary>"End the tale" on the death screen: the engine records the ending and the ending screen follows.</summary>
    async void EndTheTale()
    {
        try
        {
            var o = await Command(s => s.EndTale());
            if (o is not { Ok: true }) { GD.Print("[game] end the tale: " + o?.Error); OpenSaves(); return; }
            await CheckEndings();
        }
        catch (Exception e) { GD.PushError("[game] end the tale: " + e); }
    }

    bool _endingShown, _deathShown;
}
