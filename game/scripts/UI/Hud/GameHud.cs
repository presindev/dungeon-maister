using System;
using Godot;

namespace DmGame.UI;

public enum HudMode { Exploration, Combat }

/// <summary>
/// The in-game HUD: owns one instance of every always-on widget, lays them out around the edges so the 3D world
/// keeps the middle of the screen, and does the wiring that is pure UI (who gets Enter, "describe what you do" →
/// composer, clicking a speaker → addressee). It knows nothing about the session: an adapter pushes view models
/// into the public widgets and subscribes to their events.
///
/// Layout (design space 1600×900, scales with the window):
///   left edge          party bar (top), narration column (bottom)
///   top centre         initiative ribbon, target banner (combat)
///   top right          where/when + panel dock, minimap, toasts
///   bottom centre      composer; in combat it rides directly above the action bar
///   bottom right       combat log
///   centre             on-demand panels (journal, sheet, inventory, map), dice overlay, scene caption
/// Layers bottom to top: world-space UI, floating combat text, HUD widgets, panels, dice, modals; tooltips are on
/// their own CanvasLayer above everything.
/// </summary>
public partial class GameHud : Control
{
    public WorldUiLayer World { get; private set; } = null!;
    public FloatingTextLayer Floating { get; private set; } = null!;
    public PartyBar Party { get; private set; } = null!;
    public NarrationPanel Narration { get; private set; } = null!;
    public Composer Composer { get; private set; } = null!;
    public InitiativeRibbon Initiative { get; private set; } = null!;
    public ActionBar Actions { get; private set; } = null!;
    public CombatLog Log { get; private set; } = null!;
    public TargetBanner Target { get; private set; } = null!;
    public CombatBanner Banner { get; private set; } = null!;
    public Minimap Minimap { get; private set; } = null!;
    public ToastStack Toasts { get; private set; } = null!;
    public MenuDock Dock { get; private set; } = null!;
    public SceneCaption Caption { get; private set; } = null!;
    public DiceOverlay Dice { get; private set; } = null!;
    /// <summary>The open on-demand panel (journal, sheet, inventory, map) or null.</summary>
    public Control? Panel { get; private set; }

    /// <summary>The open panel was closed (by its own close control, Esc, or <see cref="ClosePanel"/>).</summary>
    public event Action? PanelClosed;

    Control _widgets = null!, _panels = null!, _modals = null!;
    ColorRect _panelScrim = null!;
    HudMode _mode = HudMode.Exploration;
    public const int Edge = 16;

    public HudMode Mode
    {
        get => _mode;
        set { _mode = value; if (IsInsideTree()) ApplyMode(); }
    }

    public override void _Ready()
    {
        Theme = UiTheme.Theme;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        World = Full(new WorldUiLayer());
        AddChild(World);
        Floating = Full(new FloatingTextLayer());
        AddChild(Floating);
        _widgets = Full(new Control { MouseFilter = MouseFilterEnum.Ignore });
        AddChild(_widgets);

        Party = new PartyBar { Position = new Vector2(Edge, Edge) };
        _widgets.AddChild(Party);

        Minimap = Pin(new Minimap(), LayoutPreset.TopRight, GrowDirection.Begin, GrowDirection.End);
        Minimap.OffsetRight = -Edge; Minimap.OffsetTop = Edge;
        Dock = Pin(new MenuDock(), LayoutPreset.TopRight, GrowDirection.Begin, GrowDirection.End);
        Dock.OffsetRight = -Edge - 200 - 14; Dock.OffsetTop = Edge + 2;
        Toasts = Pin(new ToastStack(), LayoutPreset.TopRight, GrowDirection.Begin, GrowDirection.End);
        Toasts.OffsetRight = -Edge; Toasts.OffsetTop = Edge + 228 + 12;

        Initiative = Pin(new InitiativeRibbon(), LayoutPreset.CenterTop, GrowDirection.Both, GrowDirection.End);
        Initiative.OffsetTop = 12;
        Target = Pin(new TargetBanner(), LayoutPreset.CenterTop, GrowDirection.Both, GrowDirection.End);
        Target.OffsetTop = 116;
        Target.Visible = false;
        Banner = Pin(new CombatBanner(), LayoutPreset.Center, GrowDirection.Both, GrowDirection.Both);
        Banner.OffsetTop = -190; Banner.OffsetBottom = -190;
        Banner.Modulate = Banner.Modulate with { A = 0 };

        Actions = Pin(new ActionBar(), LayoutPreset.CenterBottom, GrowDirection.Both, GrowDirection.Begin);
        Actions.OffsetBottom = -Edge;
        Log = Pin(new CombatLog(), LayoutPreset.BottomRight, GrowDirection.Begin, GrowDirection.Begin);
        Log.OffsetRight = -Edge; Log.OffsetBottom = -Edge;

        Narration = new NarrationPanel();
        _widgets.AddChild(Narration);
        Composer = new Composer();
        _widgets.AddChild(Composer);
        Caption = new SceneCaption();
        _widgets.AddChild(Caption);

        _panels = Full(new Control { MouseFilter = MouseFilterEnum.Ignore });
        AddChild(_panels);
        _panelScrim = new ColorRect { Color = UiTheme.Night0.A(0.35f), MouseFilter = MouseFilterEnum.Stop, Visible = false };
        _panelScrim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _panelScrim.OffsetBottom = -96; // the composer strip stays reachable under an open panel
        _panelScrim.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true }) ClosePanel(); };
        _panels.AddChild(_panelScrim);

        Dice = new DiceOverlay();
        AddChild(Dice);
        _modals = Full(new Control { MouseFilter = MouseFilterEnum.Ignore });
        AddChild(_modals);
        if (TooltipLayer.Instance == null) AddChild(new TooltipLayer());

        // wiring that is UI-only
        Composer.EnterReserved = () => Dice.IsOpen || _modals.GetChildCount() > 0;
        World.DescribeRequested += _ => Composer.FocusInput();
        Narration.SpeakerClicked += id => Composer.SetAddressee(id);
        Actions.Resized += ApplyMode;
        // the log sets its own offsets while it resizes: place it once that is over
        Log.Resized += () => Callable.From(() => { if (IsInstanceValid(this)) ApplyMode(); }).CallDeferred();
        Actions.VisibilityChanged += ApplyMode;
        ApplyMode();
    }

    static T Full<T>(T c) where T : Control { c.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); return c; }

    T Pin<T>(T c, LayoutPreset preset, GrowDirection h, GrowDirection v) where T : Control
    {
        _widgets.AddChild(c);
        c.SetAnchorsAndOffsetsPreset(preset, LayoutPresetMode.Minsize);
        c.GrowHorizontal = h; c.GrowVertical = v;
        return c;
    }

    void ApplyMode()
    {
        if (Composer == null || Narration == null) return;
        bool combat = _mode == HudMode.Combat;
        Initiative.Visible = combat;
        Actions.Visible = combat;
        Log.Visible = combat;
        if (!combat) Target.Visible = false;
        // the composer rides above the action bar; the narration column clears it when the bar is wide
        float barH = combat ? Mathf.Max(Actions.Size.Y, Actions.GetCombinedMinimumSize().Y) : 0;
        int lift = combat ? Edge + (int)barH + 10 : 24;
        Composer.Place(lift);
        float barLeft = combat ? (Size.X - Mathf.Max(Actions.Size.X, Actions.GetCombinedMinimumSize().X)) / 2f : float.MaxValue;
        bool collide = combat && barLeft < 24 + NarrationPanel.CollapsedWidth + 12;
        Narration.Place(24, collide ? lift : 24);
        // the log sits in the corner unless the action bar reaches it; then it rides above the bar
        float barW = combat ? Mathf.Max(Actions.Size.X, Actions.GetCombinedMinimumSize().X) : 0;
        float logW = Mathf.Max(Log.Size.X, Log.GetCombinedMinimumSize().X);
        bool logCollides = combat && (Size.X + barW) / 2f + 10 > Size.X - Edge - logW;
        float logH = Log.Size.Y;
        Log.OffsetBottom = logCollides ? -lift : -Edge;
        Log.OffsetTop = Log.OffsetBottom - logH;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized && IsNodeReady()) ApplyMode();
    }

    // ── Panels ─────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Show an on-demand panel (JournalPanel, CharacterSheetPanel, InventoryPanel, MapOverview…), replacing the one
    /// that is open. It is centred in the space above the composer strip. Wire the panel's own Closed event to
    /// <see cref="ClosePanel"/>, or use the typed helpers below which do.
    /// </summary>
    public T OpenPanel<T>(T panel) where T : Control
    {
        ClosePanel(false);
        Panel = panel;
        Narration.Expanded = false;
        Narration.Compact = true;
        _panelScrim.Visible = true;
        _panels.AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop, LayoutPresetMode.Minsize);
        panel.GrowHorizontal = GrowDirection.Both; panel.GrowVertical = GrowDirection.End;
        panel.OffsetTop = Edge; panel.OffsetBottom = Edge + panel.GetCombinedMinimumSize().Y;
        Motion.FadeIn(panel, Motion.Fast);
        UiServices.PlaySound("ui.open");
        return panel;
    }

    public JournalPanel OpenJournal(Models.JournalVm vm, Models.JournalTab tab = Models.JournalTab.Story, string selectId = "")
    {
        var j = new JournalPanel();
        j.SetModel(vm);
        OpenPanel(j);
        j.Open(tab, selectId);
        j.Closed += () => ClosePanel();
        j.AskDmAbout += text => { ClosePanel(); Composer.SetAddressee("dm"); Composer.FocusInput(text); };
        Dock.SetJournalBadge(false);
        return j;
    }

    public CharacterSheetPanel OpenSheet(Models.CharacterSheetVm vm)
    {
        var s = new CharacterSheetPanel();
        s.SetModel(vm);
        OpenPanel(s);
        s.Closed += () => ClosePanel();
        return s;
    }

    public InventoryPanel OpenInventory(Models.InventoryVm vm)
    {
        var i = new InventoryPanel();
        i.SetModel(vm);
        OpenPanel(i);
        i.Closed += () => ClosePanel();
        return i;
    }

    public MapOverview OpenMap(Models.MinimapVm vm)
    {
        var m = new MapOverview();
        m.SetModel(vm);
        OpenPanel(m);
        m.Closed += () => ClosePanel();
        return m;
    }

    public void ClosePanel() => ClosePanel(true);

    void ClosePanel(bool notify)
    {
        if (Panel == null) return;
        var p = Panel;
        Panel = null;
        Narration.Compact = false;
        _panelScrim.Visible = false;
        if (IsInstanceValid(p) && !p.IsQueuedForDeletion()) p.QueueFree();
        if (notify) { UiServices.PlaySound("ui.close"); PanelClosed?.Invoke(); }
    }

    /// <summary>Show a modal (ModalDialog, ReactionPrompt, DeathDialog, LevelUpScreen…) above everything but tooltips. It is removed when it frees itself.</summary>
    public T ShowModal<T>(T modal) where T : Control
    {
        _modals.AddChild(modal);
        return modal;
    }

    /// <summary>Begin target selection: shows the banner; the host highlights valid targets in the world.</summary>
    public void BeginTargeting(Models.TargetPromptVm vm)
    {
        Target.SetModel(vm);
        Target.Visible = true;
        Motion.FadeIn(Target, Motion.Fast);
    }

    public void EndTargeting() => Target.Visible = false;
}
