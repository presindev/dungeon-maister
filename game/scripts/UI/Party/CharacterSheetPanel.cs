using System;
using System.Collections.Generic;
using System.Linq;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// The character sheet window (900×760). Three columns: vitals/abilities/resources/conditions, the 18 skills,
/// and a tabbed column (actions, features, spells, proficiencies). Everything comes from a
/// <see cref="CharacterSheetVm"/>; the panel changes nothing itself.
/// Keyboard: Esc closes, Tab/arrows move through rows, Enter expands a feature or inspects a spell,
/// 1–4 switch tabs.
/// </summary>
public partial class CharacterSheetPanel : CharacterWindow
{
    public event Action? Closed;
    /// <summary>A spell row was activated (open the spell card / rules inspector).</summary>
    public event Action<string>? SpellInspected;
    /// <summary>A spell or feature is used now: the power, the chosen target id ("" = everyone, or nobody in particular), as a ritual.</summary>
    public event Action<PowerVm, string, bool>? PowerUsed;
    /// <summary>A citation was clicked: the argument is the citation text, e.g. "SRD 5.2.1 p. 48".</summary>
    public event Action<string>? RuleRequested;
    public event Action<string>? InventoryRequested;
    public event Action<string>? LevelUpRequested;

    CharacterSheetVm? _vm;
    TabStrip _tabs = null!;
    VBoxContainer _tabBody = null!;
    readonly HashSet<string> _expanded = new();
    string _tab = "actions";
    Bar? _hpBar;

    public CharacterSheetPanel()
    {
        AddHeaderButton("bag", new Tip(Loc.T("party.inventory"), "", "I"), () => { if (_vm != null) InventoryRequested?.Invoke(_vm.Id); });
    }

    protected override void OnClosed() => Closed?.Invoke();

    /// <summary>Expand a feature's description (by feature id) the next time the features tab is drawn.</summary>
    /// <summary>Opens a tab with some rows unfolded (feature ids; "spell:" + id for spells).</summary>
    public void ShowTab(string tab, IEnumerable<string> unfolded)
    {
        foreach (var id in unfolded) _expanded.Add(id);
        _tab = tab; _tabs.Select(tab); FillTab();
    }

    public void ExpandFeature(string id) { _expanded.Add(id); if (_vm != null && _tab == "features") FillTab(); }

    /// <summary>"actions", "features", "spells" or "traits".</summary>
    public void ShowTab(string id) { _tab = id; _tabs?.Select(id, false); if (_vm != null) FillTab(); }

    public static Color SchoolColor(string school) => school switch
    {
        "abjuration" => UiTheme.Azure, "conjuration" => UiTheme.Ember, "divination" => UiTheme.Steel, "enchantment" => UiTheme.DamageColor("psychic"),
        "evocation" => UiTheme.DamageColor("fire"), "illusion" => UiTheme.Violet, "necromancy" => UiTheme.DamageColor("poison"), "transmutation" => UiTheme.Verdigris,
        _ => UiTheme.Brass,
    };

    public void SetModel(CharacterSheetVm vm)
    {
        bool sameCharacter = _vm?.Id == vm.Id;
        _vm = vm;
        if (!sameCharacter) _expanded.Clear();
        if (vm.Spellcasting == null && _tab == "spells") _tab = "actions";

        // Header
        Portrait.Texture = UiServices.Portrait(vm.PortraitKey);
        Portrait.FallbackName = vm.Name;
        Portrait.QueueRedraw();
        NameLabel.Text = vm.Name;
        string cls = vm.Subclass != "" ? $"{vm.Class} {vm.Level} · {vm.Subclass}" : $"{vm.Class} {vm.Level}";
        LineLabel.Text = $"{vm.Species} · {cls} · {vm.Background}".ToUpperInvariant();
        while (TitleBox.GetChildCount() > 2) { var c = TitleBox.GetChild(2); TitleBox.RemoveChild(c); c.QueueFree(); }
        var xpRow = UiKit.HBox(UiTheme.S3);
        var xp = new Bar { Fill = UiTheme.Brass, CustomMinimumSize = new Vector2(240, 7), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Pass };
        xp.Set(vm.Xp - vm.XpLevelStart, Math.Max(1, vm.XpNextLevel - vm.XpLevelStart), 0, false);
        UiKit.Tip(xp, new Tip(Loc.T("party.xp"), Loc.T("party.xp.tip", vm.Xp.ToString("N0"), vm.XpNextLevel.ToString("N0"), vm.Level + 1), "", "SRD 5.2.1 p. 23"));
        xpRow.AddChild(xp);
        xpRow.AddChild(UiKit.Label($"{vm.Xp:N0} / {vm.XpNextLevel:N0} {Loc.T("party.xp.short")}", TextStyle.Small));
        if (vm.CanLevelUp)
        {
            var up = UiKit.Button(Loc.T("party.level_up"), ButtonStyle.Primary, "level_up", () => LevelUpRequested?.Invoke(vm.Id));
            up.AddThemeFontSizeOverride("font_size", 11);
            xpRow.AddChild(up);
        }
        if (vm.Inspiration)
            xpRow.AddChild(UiKit.Tip(UiKit.Chip(Loc.T("party.inspiration"), "inspiration", UiTheme.Crit, true), new Tip(Loc.T("party.inspiration"), Loc.T("party.inspiration.tip"), "", "SRD 5.2.1 p. 8", "inspiration")));
        TitleBox.AddChild(xpRow);

        // Body
        PartyUi.Clear(Body);
        var cols = UiKit.HBox(10).Expand(true, true);
        Body.AddChild(cols);
        cols.AddChild(BuildLeft(vm));
        cols.AddChild(new VSeparator());
        cols.AddChild(BuildSkills(vm));
        cols.AddChild(new VSeparator());
        cols.AddChild(BuildRight(vm));
        FillTab();
    }

    /// <summary>Cheap update of hit points only (the bar glides).</summary>
    public void UpdateHp(int hp, int maxHp, int tempHp)
    {
        if (_hpBar == null) return;
        _hpBar.Caption = tempHp > 0 ? $"{hp} + {tempHp} / {maxHp}" : $"{hp} / {maxHp}";
        _hpBar.Set(hp, maxHp, tempHp);
    }

    // ── Left column ────────────────────────────────────────────────────────────────────────────────────────
    Control BuildLeft(CharacterSheetVm vm)
    {
        var v = UiKit.VBox(10).MinSize(262, 0);

        var hpHead = UiKit.HBox(UiTheme.S2);
        hpHead.AddChild(UiKit.Caps(Loc.T("party.hit_points")));
        hpHead.AddChild(UiKit.Spacer());
        if (vm.Hp > 0 && vm.Hp * 2 <= vm.MaxHp) hpHead.AddChild(UiKit.Tip(UiKit.Chip(Loc.T("party.bloodied"), "", UiTheme.Failure), new Tip(Loc.T("party.bloodied"), Loc.T("party.bloodied.tip"), "", "SRD 5.2.1 p. 16")));
        if (vm.TempHp > 0) hpHead.AddChild(UiKit.Label($"+{vm.TempHp} {Loc.T("party.temp_hp")}", TextStyle.Small, UiTheme.Steel));
        v.AddChild(hpHead);
        _hpBar = new Bar { CustomMinimumSize = new Vector2(0, 22), CaptionSize = 14, Caption = vm.TempHp > 0 ? $"{vm.Hp} + {vm.TempHp} / {vm.MaxHp}" : $"{vm.Hp} / {vm.MaxHp}" };
        _hpBar.Set(vm.Hp, vm.MaxHp, vm.TempHp, false);
        v.AddChild(_hpBar);

        var vit = new GridContainer { Columns = 3 };
        vit.AddThemeConstantOverride("h_separation", 6); vit.AddThemeConstantOverride("v_separation", 6);
        vit.AddChild(PartyUi.StatTile(Loc.T("party.ac"), vm.Ac.ToString(), "ac", new Tip(Loc.T("party.ac.long"), UiKit.Esc(vm.AcSource), "", "SRD 5.2.1 p. 7", "ac")).Expand());
        vit.AddChild(PartyUi.StatTile(Loc.T("party.initiative.short"), UiKit.Signed(vm.Initiative), "initiative", new Tip(Loc.T("party.initiative"), Loc.T("party.initiative.tip"), "", "SRD 5.2.1 p. 13", "initiative")).Expand());
        vit.AddChild(PartyUi.StatTile(Loc.T("party.speed.short"), vm.Speed + (Loc.Language == "es" ? " pies" : " ft"), "speed", new Tip(Loc.T("party.speed"), Loc.T("party.speed.tip", vm.Speed / 5), "", "SRD 5.2.1 p. 14", "speed")).Expand());
        vit.AddChild(PartyUi.StatTile(Loc.T("party.proficiency"), UiKit.Signed(vm.ProficiencyBonus), "", new Tip(Loc.T("party.proficiency.long"), Loc.T("party.proficiency.tip"), "", "SRD 5.2.1 p. 8")).Expand());
        vit.AddChild(PartyUi.StatTile(Loc.T("party.passive"), vm.PassivePerception.ToString(), "eye", new Tip(Loc.T("party.passive.long"), Loc.T("party.passive.tip"), "", "SRD 5.2.1 p. 186", "eye")).Expand());
        vit.AddChild(PartyUi.StatTile(Loc.T("party.hit_dice"), $"{vm.HitDiceLeft}{vm.HitDie}", "", new Tip(Loc.T("party.hit_dice"), Loc.T("party.hit_dice.tip", vm.HitDiceLeft, vm.HitDiceMax, vm.HitDie), "", "SRD 5.2.1 p. 187"), vm.HitDiceLeft == 0 ? UiTheme.TextFaint : null).Expand());
        v.AddChild(vit);

        v.AddChild(PartyUi.Section(Loc.T("party.abilities"), UiKit.Label(Loc.T("party.saves.legend"), TextStyle.Tiny, UiTheme.TextFaint)));
        var ab = new GridContainer { Columns = 3 };
        ab.AddThemeConstantOverride("h_separation", 6); ab.AddThemeConstantOverride("v_separation", 6);
        foreach (var a in vm.Abilities) ab.AddChild(AbilityTile(a));
        v.AddChild(ab);

        if (vm.Resources.Count > 0)
        {
            v.AddChild(PartyUi.Section(Loc.T("party.resources")));
            var rs = UiKit.VBox(5);
            foreach (var r in vm.Resources)
            {
                var row = UiKit.HBox(UiTheme.S2);
                row.MouseFilter = MouseFilterEnum.Pass;
                row.AddChild(UiKit.Icon(r.Icon, 16, UiTheme.Brass));
                var n = UiKit.Label(r.Name, TextStyle.Body);
                n.AddThemeFontSizeOverride("font_size", 15);
                row.AddChild(n);
                row.AddChild(UiKit.Spacer());
                if (r.Max <= 6) row.AddChild(new Pips(r.Max, r.Current, PipShape.Diamond, UiTheme.BrassBright, 11) { SizeFlagsVertical = SizeFlags.ShrinkCenter });
                else row.AddChild(UiKit.Label($"{r.Current} / {r.Max}", TextStyle.Small, UiTheme.Text));
                UiKit.Tip(row, new Tip(r.Name, r.Description, $"{r.Current} / {r.Max}", r.Recharge == "" ? "" : Loc.T("party.recharge", r.Recharge), r.Icon));
                rs.AddChild(row);
            }
            v.AddChild(rs);
        }

        v.AddChild(PartyUi.Section(Loc.T("party.conditions")));
        var flow = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        flow.AddThemeConstantOverride("h_separation", 6); flow.AddThemeConstantOverride("v_separation", 6);
        if (vm.ConcentratingOn != null)
            flow.AddChild(UiKit.Tip(UiKit.Chip(vm.ConcentratingOn, "concentration", UiTheme.Azure, true), new Tip(Loc.T("party.concentrating"), Loc.T("party.concentrating.tip", UiKit.Esc(vm.ConcentratingOn)), "", "SRD 5.2.1 p. 179", "concentration")));
        foreach (var c in vm.Conditions)
            flow.AddChild(UiKit.Tip(UiKit.Chip(c.Name, Icons.Has(c.Id) ? c.Id : "info", PartyUi.ConditionColor(c.Id)), PartyUi.ConditionTip(c)));
        if (vm.Exhaustion > 0)
            flow.AddChild(UiKit.Tip(UiKit.Chip($"{Loc.T("party.exhaustion")} {vm.Exhaustion}", "exhaustion", UiTheme.Failure), new Tip(Loc.T("party.exhaustion"), Loc.T("party.exhaustion.tip", vm.Exhaustion, vm.Exhaustion * 2, vm.Exhaustion * 5), "", "SRD 5.2.1 p. 181", "exhaustion")));
        if (flow.GetChildCount() == 0) flow.AddChild(UiKit.Label(Loc.T("party.none"), TextStyle.Small, UiTheme.TextFaint));
        v.AddChild(flow);
        return v;
    }

    static Control AbilityTile(AbilityVm a)
    {
        var f = new Frame(FrameStyle.Inset, 6, 6);
        var v = UiKit.VBox(0);
        var cap = UiKit.Caps(PartyUi.Abbr(a.Id));
        cap.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(cap);
        var mod = UiKit.Label(UiKit.Signed(a.Modifier), TextStyle.Number);
        mod.AddThemeFontSizeOverride("font_size", 26);
        mod.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(mod);
        var line = new ColorRect { Color = UiTheme.BrassDeep, CustomMinimumSize = new Vector2(0, 1), MouseFilter = MouseFilterEnum.Ignore };
        v.AddChild(line);
        var foot = UiKit.HBox(3);
        foot.AddChild(UiKit.Label(a.Score.ToString(), TextStyle.Small, UiTheme.TextDim));
        foot.AddChild(UiKit.Spacer());
        foot.AddChild(new ProfDot(a.SaveProficient ? 1 : 0, null, 10));
        foot.AddChild(UiKit.Label(UiKit.Signed(a.SaveBonus), TextStyle.Small, a.SaveProficient ? UiTheme.BrassBright : UiTheme.TextDim));
        v.AddChild(UiKit.Margin(foot, 4, 3, 4, 0));
        f.AddChild(v);
        f.Expand();
        UiKit.Tip(f, new Tip(PartyUi.AbilityName(a.Id),
            Loc.T("party.ability.tip", a.Score, UiKit.Signed(a.Modifier), UiKit.Signed(a.SaveBonus), a.SaveProficient ? Loc.T("party.proficient") : Loc.T("party.not_proficient")),
            "", "SRD 5.2.1 p. 5", a.Id));
        return f;
    }

    // ── Skills ─────────────────────────────────────────────────────────────────────────────────────────────
    Control BuildSkills(CharacterSheetVm vm)
    {
        var v = UiKit.VBox(UiTheme.S2).MinSize(214, 0);
        v.AddChild(PartyUi.Section(Loc.T("party.skills")));
        var list = UiKit.VBox(0);
        int i = 0;
        foreach (var s in vm.Skills)
        {
            var row = new PanelContainer { MouseFilter = MouseFilterEnum.Pass, CustomMinimumSize = new Vector2(0, 26) };
            row.AddThemeStyleboxOverride("panel", UiTheme.Box(i++ % 2 == 0 ? Colors.White.A(0.025f) : Colors.Transparent, null, 0, 2, 6, 0));
            var h = UiKit.HBox(6);
            h.AddChild(new ProfDot(s.Proficiency));
            var name = UiKit.Label(s.Name, TextStyle.Body, s.Proficiency > 0 ? UiTheme.Text : UiTheme.TextDim);
            name.AddThemeFontSizeOverride("font_size", 15);
            h.AddChild(name);
            h.AddChild(UiKit.Spacer());
            var ab = UiKit.Label(PartyUi.Abbr(s.Ability), TextStyle.Tiny, UiTheme.TextFaint);
            h.AddChild(ab);
            var bonus = UiKit.Label(UiKit.Signed(s.Bonus), TextStyle.Body, s.Proficiency > 0 ? UiTheme.BrassBright : UiTheme.Text);
            bonus.AddThemeFontOverride("font", UiTheme.Body(700));
            bonus.AddThemeFontSizeOverride("font_size", 15);
            bonus.CustomMinimumSize = new Vector2(26, 0);
            bonus.HorizontalAlignment = HorizontalAlignment.Right;
            h.AddChild(bonus);
            row.AddChild(h);
            string prof = s.Proficiency switch { 2 => Loc.T("party.expertise"), 1 => Loc.T("party.proficient"), _ => Loc.T("party.not_proficient") };
            UiKit.Tip(row, new Tip(s.Name, Loc.T("party.skill.tip", UiKit.Signed(s.Bonus), PartyUi.AbilityName(s.Ability), prof, 10 + s.Bonus), "", "SRD 5.2.1 p. 8", s.Ability));
            list.AddChild(row);
        }
        v.AddChild(list);
        return v;
    }

    // ── Right, tabbed ──────────────────────────────────────────────────────────────────────────────────────
    Control BuildRight(CharacterSheetVm vm)
    {
        var v = UiKit.VBox(UiTheme.S2).Expand(true, true);
        _tabs = new TabStrip();
        _tabs.AddTab("actions", Loc.T("party.tab.actions"));
        _tabs.AddTab("features", Loc.T("party.tab.features"));
        if (vm.Spellcasting != null) _tabs.AddTab("spells", Loc.T("party.tab.spells"));
        _tabs.AddTab("traits", Loc.T("party.tab.traits"));
        _tabs.Select(_tab, false);
        _tabs.Selected += id => { _tab = id; UiServices.PlaySound("ui.tab"); FillTab(); };
        foreach (var b in _tabs.GetChildren().OfType<Button>())
        {
            b.AddThemeFontSizeOverride("font_size", 12);
            foreach (var s in new[] { "normal", "hover", "pressed" })
            {
                var sb = (StyleBoxFlat)UiTheme.Theme.GetStylebox(s, "ButtonTab").Duplicate();
                sb.ContentMarginLeft = sb.ContentMarginRight = 8;
                b.AddThemeStyleboxOverride(s, sb);
            }
        }
        v.AddChild(_tabs);
        _tabBody = UiKit.VBox(UiTheme.S2);
        var scroll = UiKit.Scroll(UiKit.Margin(_tabBody, 0, 4, 8, 4));
        v.AddChild(scroll);
        return v;
    }

    void FillTab()
    {
        if (_vm == null || _tabBody == null) return;
        PartyUi.Clear(_tabBody);
        switch (_tab)
        {
            case "features": FillFeatures(_vm); break;
            case "spells": FillSpells(_vm); break;
            case "traits": FillTraits(_vm); break;
            default: FillActions(_vm); break;
        }
    }

    void FillActions(CharacterSheetVm vm)
    {
        foreach (var a in vm.Attacks)
        {
            var f = new Frame(FrameStyle.Inset, 12, 9);
            var v = UiKit.VBox(5);
            var head = UiKit.HBox(UiTheme.S2);
            head.AddChild(UiKit.Icon(a.Icon, 18, UiTheme.Brass));
            var name = UiKit.Label(a.Name, TextStyle.Body);
            name.AddThemeFontOverride("font", UiTheme.Body(700));
            head.AddChild(name);
            head.AddChild(UiKit.Spacer());
            head.AddChild(UiKit.Label(a.Range, TextStyle.Small));
            head.AddChild(UiKit.Icon(a.Cost, 11, a.Cost == "bonus" ? UiTheme.Ember : a.Cost == "reaction" ? UiTheme.Violet : UiTheme.Verdigris));
            v.AddChild(head);
            var nums = UiKit.HBox(UiTheme.S3);
            var hit = UiKit.Label(UiKit.Signed(a.ToHit), TextStyle.Number, UiTheme.BrassBright);
            hit.AddThemeFontSizeOverride("font_size", 20);
            nums.AddChild(hit);
            nums.AddChild(UiKit.Label(Loc.T("party.to_hit"), TextStyle.Small));
            nums.AddChild(new VSeparator());
            var dmg = UiKit.Rich($"[b]{UiKit.Esc(a.Damage)}[/b] {UiKit.Col(UiKit.Esc(a.DamageType.Length > 0 ? Loc.T("combat.dmg." + a.DamageType) : ""), UiTheme.DamageColor(a.DamageType))}", 16);
            dmg.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            nums.AddChild(dmg);
            v.AddChild(nums);
            if (a.Properties.Count > 0 || a.Mastery != "")
            {
                var chips = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
                chips.AddThemeConstantOverride("h_separation", 5); chips.AddThemeConstantOverride("v_separation", 5);
                if (a.Mastery != "")
                    chips.AddChild(UiKit.Tip(UiKit.Chip(a.Mastery, "feature", UiTheme.BrassBright, true), new Tip($"{Loc.T("party.mastery")}: {a.Mastery}", a.MasteryText, "", "SRD 5.2.1 p. 90", "feature")));
                foreach (var p in a.Properties) chips.AddChild(UiKit.Chip(p, "", UiTheme.TextDim));
                v.AddChild(chips);
            }
            f.AddChild(v);
            if (a.RulesText != "") UiKit.Tip(f, new Tip(a.Name, a.RulesText, a.Range, a.Citation, a.Icon));
            _tabBody.AddChild(f);
        }
        if (vm.Attacks.Count == 0) _tabBody.AddChild(UiKit.Label(Loc.T("party.none"), TextStyle.Small, UiTheme.TextFaint));
        var hint = UiKit.Label(Loc.T("party.actions.hint"), TextStyle.Small, UiTheme.TextFaint, true);
        _tabBody.AddChild(hint);
    }

    static Button RowButton(string text, string icon, Color iconTint)
    {
        var b = UiKit.Button(text, ButtonStyle.Ghost, icon);
        b.Alignment = HorizontalAlignment.Left;
        b.AddThemeFontOverride("font", UiTheme.Body(600));
        b.AddThemeFontSizeOverride("font_size", 16);
        b.AddThemeColorOverride("font_color", UiTheme.Text);
        foreach (var c in new[] { "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_focus_color" }) b.AddThemeColorOverride(c, iconTint);
        foreach (var s in new[] { "normal", "hover", "pressed" })
        {
            var sb = (StyleBoxFlat)UiTheme.Theme.GetStylebox(s, "ButtonGhost").Duplicate();
            sb.ContentMarginLeft = 8; sb.ContentMarginRight = 8; sb.ContentMarginTop = 5; sb.ContentMarginBottom = 5;
            b.AddThemeStyleboxOverride(s, sb);
        }
        b.ClipText = true;
        b.Expand();
        return b;
    }

    /// <summary>Right-aligned decorations laid over a row button (they ignore the mouse).</summary>
    static HBoxContainer Trailing(Button b, int rightMargin = 8)
    {
        var h = UiKit.HBox(6);
        h.Alignment = BoxContainer.AlignmentMode.End;
        h.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        h.OffsetRight = -rightMargin;
        b.AddChild(h);
        return h;
    }

    void FillFeatures(CharacterSheetVm vm)
    {
        Button? toFocus = null;
        foreach (var grp in vm.Features.GroupBy(f => f.Source))
        {
            _tabBody.AddChild(PartyUi.Section(grp.Key));
            foreach (var f in grp)
            {
                bool open = _expanded.Contains(f.Id);
                var box = UiKit.VBox(0);
                var b = RowButton(f.Name, f.Icon, UiTheme.Brass);
                var tr = Trailing(b);
                if (f.UsesMax > 0) tr.AddChild(UiKit.Tip(new Pips(f.UsesMax, f.UsesLeft, PipShape.Diamond, UiTheme.BrassBright, 10) { SizeFlagsVertical = SizeFlags.ShrinkCenter },
                    new Tip(f.Name, Loc.T("party.uses.tip", f.UsesLeft, f.UsesMax), "", f.Recharge == "" ? "" : Loc.T("party.recharge", f.Recharge))));
                tr.AddChild(UiKit.Icon(open ? "chevron_up" : "chevron_down", 12, UiTheme.TextFaint));
                b.Pressed += () =>
                {
                    if (!_expanded.Remove(f.Id)) _expanded.Add(f.Id);
                    FillTab();
                };
                box.AddChild(b);
                if (open)
                {
                    var inner = UiKit.VBox(4);
                    var text = UiKit.Rich(f.Description, 15, UiTheme.TextDim);
                    inner.AddChild(text);
                    foreach (var power in f.Powers ?? Array.Empty<PowerVm>()) inner.AddChild(PowerRow(power, (f.Powers?.Count ?? 0) > 1));
                    var foot = UiKit.HBox(UiTheme.S2);
                    if (f.Recharge != "") foot.AddChild(UiKit.Label(Loc.T("party.recharge", f.Recharge), TextStyle.Tiny, UiTheme.TextFaint));
                    foot.AddChild(UiKit.Spacer());
                    if (f.Citation != "") foot.AddChild(CitationLink(f.Citation));
                    inner.AddChild(foot);
                    box.AddChild(UiKit.Margin(inner, 34, 0, 6, 8));
                    if (toFocus == null && b.IsInsideTree()) toFocus = b;
                }
                _tabBody.AddChild(box);
            }
        }
    }

    Button CitationLink(string citation)
    {
        var link = UiKit.Button(citation, ButtonStyle.Ghost, "rule", () => RuleRequested?.Invoke(citation));
        link.AddThemeFontOverride("font", UiTheme.Body());
        link.AddThemeFontSizeOverride("font_size", 12);
        link.AddThemeConstantOverride("icon_max_width", 12);
        foreach (var s in new[] { "normal", "hover", "pressed" })
        {
            var sb = (StyleBoxFlat)UiTheme.Theme.GetStylebox(s, "ButtonGhost").Duplicate();
            sb.ContentMarginLeft = sb.ContentMarginRight = 6; sb.ContentMarginTop = sb.ContentMarginBottom = 1;
            link.AddThemeStyleboxOverride(s, sb);
        }
        UiKit.Tip(link, new Tip(Loc.T("party.open_rule"), "", citation, "", "rule"));
        return link;
    }

    void FillSpells(CharacterSheetVm vm)
    {
        var sc = vm.Spellcasting!;
        var stats = UiKit.HBox(6);
        stats.AddChild(PartyUi.StatTile(Loc.T("party.spell.ability"), PartyUi.Abbr(sc.Ability), "", new Tip(Loc.T("party.spell.ability.long"), PartyUi.AbilityName(sc.Ability), "", "SRD 5.2.1 p. 104"), null, 60).Expand());
        stats.AddChild(PartyUi.StatTile(Loc.T("party.spell.dc"), sc.SaveDc.ToString(), "", new Tip(Loc.T("party.spell.dc.long"), Loc.T("party.spell.dc.tip"), "", "SRD 5.2.1 p. 104"), null, 60).Expand());
        stats.AddChild(PartyUi.StatTile(Loc.T("party.spell.attack"), UiKit.Signed(sc.AttackBonus), "", new Tip(Loc.T("party.spell.attack.long"), Loc.T("party.spell.attack.tip"), "", "SRD 5.2.1 p. 104"), null, 60).Expand());
        stats.AddChild(PartyUi.StatTile(Loc.T("party.spell.prepared"), $"{sc.PreparedCount}/{sc.PreparedMax}", "", new Tip(Loc.T("party.spell.prepared.long"), Loc.T("party.spell.prepared.tip"), "", "SRD 5.2.1 p. 104"), null, 60).Expand());
        _tabBody.AddChild(stats);

        foreach (var grp in sc.Spells.GroupBy(s => s.Level).OrderBy(g => g.Key))
        {
            var slots = sc.Slots.FirstOrDefault(s => s.Level == grp.Key);
            Control? trailing = null;
            if (slots != null)
            {
                var p = new Pips(slots.Max, slots.Left, PipShape.Diamond, UiTheme.Azure, 12) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
                trailing = UiKit.Tip(p, new Tip(Loc.T("party.spell.slots", grp.Key), Loc.T("party.spell.slots.tip", slots.Left, slots.Max), "", "SRD 5.2.1 p. 104"));
            }
            _tabBody.AddChild(PartyUi.Section(grp.Key == 0 ? Loc.T("party.spell.cantrips") : Loc.T("party.spell.level", grp.Key), trailing));
            foreach (var s in grp)
            {
                var col = SchoolColor(s.School);
                var b = RowButton(s.Name, Icons.Has(s.School) ? s.School : "spell", col);
                var tr = Trailing(b);
                if (s.AlwaysPrepared) tr.AddChild(UiKit.Icon("lock", 12, UiTheme.TextFaint));
                if (s.Ritual) tr.AddChild(MiniTag("R", UiTheme.Verdigris));
                if (s.Concentration) tr.AddChild(MiniTag("C", UiTheme.Azure));
                var time = UiKit.Label(s.CastingTime, TextStyle.Tiny, UiTheme.TextFaint);
                time.CustomMinimumSize = new Vector2(52, 0);
                time.HorizontalAlignment = HorizontalAlignment.Right;
                time.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                tr.AddChild(time);
                bool open = s.Power != null && _expanded.Contains("spell:" + s.Id);
                if (s.Power != null) tr.AddChild(UiKit.Icon(open ? "chevron_up" : "chevron_down", 12, UiTheme.TextFaint));
                b.Pressed += () =>
                {
                    SpellInspected?.Invoke(s.Id);
                    if (s.Power == null) return;
                    if (!_expanded.Remove("spell:" + s.Id)) _expanded.Add("spell:" + s.Id);
                    FillTab();
                };
                UiKit.Tip(b, SpellTip(s));
                _tabBody.AddChild(b);
                if (open) _tabBody.AddChild(UiKit.Margin(PowerRow(s.Power!), 34, 0, 6, 8));
            }
        }
    }

    /// <summary>The buttons that use a spell or feature now: one per companion it can help, or a single one.</summary>
    Control PowerRow(PowerVm p, bool named = false)
    {
        var box = UiKit.VBox(4);
        if (named) box.AddChild(UiKit.Label(p.Name, TextStyle.Small, UiTheme.TextDim));
        var row = new HFlowContainer();
        row.AddThemeConstantOverride("h_separation", 6);
        row.AddThemeConstantOverride("v_separation", 6);
        box.AddChild(row);

        void Add(string text, string target, bool ritual, string problem, string icon = "")
        {
            var b = UiKit.Button(text, ButtonStyle.Normal, icon, () => PowerUsed?.Invoke(p, target, ritual));
            b.AddThemeFontSizeOverride("font_size", 13);
            b.Disabled = problem != "";
            if (problem != "") { b.MouseDefaultCursorShape = CursorShape.Arrow; UiKit.Tip(b, new Tip(problem, "")); }
            row.AddChild(b);
        }

        switch (p.Mode)
        {
            case "each":
                foreach (var t in p.Targets) Add(t.Name, t.Id, false, p.Problem != "" ? p.Problem : t.Problem);
                break;
            case "all":
                Add(Loc.T("party.power.all"), "", false, p.Problem != "" ? p.Problem : p.Targets.All(t => t.Problem != "") ? p.Targets.FirstOrDefault()?.Problem ?? "" : "");
                break;
            case "self":
                Add(Loc.T(p.IsSpell ? "party.power.cast" : "party.power.use"), p.Targets.FirstOrDefault()?.Id ?? "", false, p.Problem != "" ? p.Problem : p.Targets.FirstOrDefault()?.Problem ?? "");
                break;
            default:
                Add(Loc.T("party.power.tell"), "", false, p.Problem);
                break;
        }
        if (p.Ritual) Add(Loc.T("party.power.ritual"), p.Mode == "each" ? p.Targets.FirstOrDefault()?.Id ?? "" : "", true, "");
        if (p.Problem != "") box.AddChild(UiKit.Label(p.Problem, TextStyle.Tiny, UiTheme.TextFaint, true));
        return box;
    }

    static Control MiniTag(string letter, Color c)
    {
        var p = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        p.AddThemeStyleboxOverride("panel", UiTheme.Box(c.A(0.2f), c.A(0.8f), 1, 8, 5, 0));
        var l = UiKit.Label(letter, TextStyle.Tiny, c.Lerp(UiTheme.Text, 0.4f));
        l.AddThemeFontOverride("font", UiTheme.Display(700));
        l.AddThemeFontSizeOverride("font_size", 10);
        p.AddChild(l);
        return p;
    }

    /// <summary>The rich tooltip of a spell (also usable by the combat action bar).</summary>
    public static Tip SpellTip(SpellVm s)
    {
        string school = Loc.T("party.school." + s.School);
        string head = s.Level == 0 ? Loc.T("party.spell.cantrip_line", school) : Loc.T("party.spell.level_line", s.Level, school);
        string tags = (s.Concentration ? " · " + Loc.T("party.spell.concentration") : "") + (s.Ritual ? " · " + Loc.T("party.spell.ritual") : "");
        string meta = $"{UiKit.Col(Loc.T("party.spell.time"), UiTheme.TextFaint)} {UiKit.Esc(s.CastingTime)}   {UiKit.Col(Loc.T("party.spell.range"), UiTheme.TextFaint)} {UiKit.Esc(s.Range)}\n"
                      + $"{UiKit.Col(Loc.T("party.spell.components"), UiTheme.TextFaint)} {UiKit.Esc(s.Components)}   {UiKit.Col(Loc.T("party.spell.duration"), UiTheme.TextFaint)} {UiKit.Esc(s.Duration)}\n\n";
        return new Tip(s.Name, meta + s.RulesText, head + tags, s.Citation, Icons.Has(s.School) ? s.School : "spell");
    }

    void FillTraits(CharacterSheetVm vm)
    {
        foreach (var p in vm.Proficiencies)
        {
            _tabBody.AddChild(PartyUi.Section(p.Label));
            var t = UiKit.Label(p.Text, TextStyle.Body, UiTheme.TextDim, true);
            t.AddThemeFontSizeOverride("font_size", 15);
            _tabBody.AddChild(t);
        }
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        base._UnhandledKeyInput(e);
        if (!IsVisibleInTree() || _vm == null || e is not InputEventKey { Pressed: true } k) return;
        var ids = new List<string> { "actions", "features" };
        if (_vm.Spellcasting != null) ids.Add("spells");
        ids.Add("traits");
        int n = (int)(k.Keycode - Key.Key1);
        if (n >= 0 && n < ids.Count) { GetViewport().SetInputAsHandled(); _tabs.Select(ids[n]); }
        else if (k.Keycode == Key.I) { GetViewport().SetInputAsHandled(); InventoryRequested?.Invoke(_vm.Id); }
    }
}
