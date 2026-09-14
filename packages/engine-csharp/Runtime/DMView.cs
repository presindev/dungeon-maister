#nullable enable
using System;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace DungeonMaister.Engine
{
    /// <summary>
    /// The bounded, read-only projection a DM adapter is allowed to see. Distinct from the player's
    /// <see cref="Visibility.PublicScene"/>: the DM runs the world, so it sees the whole map, every entity, both
    /// actors' resources and the pending decision, but never the RNG, the seed, the map variant, presentation memory,
    /// event payloads, the unsent draft, or the text of interruptions that are queued but not yet delivered.
    /// Pure function of state; its canonical hash is meant to be recorded on a DM job so replays can prove what a
    /// model was shown. Design: docs/design/proposals-claude-01.md §3.
    /// </summary>
    public static class DMView
    {
        public const string Version="dmview-1";
        /// <summary>Upper bound of the canonical UTF-8 encoding; the log window shrinks first to fit.</summary>
        public const int Budget=24576;
        public const int LogWindow=40;
        public static JObject Build(State s)
        {
            var visible=Visibility.Sight(s);
            var narrated=s.log.Where(e=>!string.IsNullOrEmpty(e.text)).ToList();
            int window=Math.Min(LogWindow,narrated.Count);
            JObject view=Compose(s,visible,narrated,window);
            while(Bytes(view)>Budget&&window>0){window=Math.Max(0,window-5);view=Compose(s,visible,narrated,window);}
            return view;
        }
        static JObject Compose(State s,bool[][] visible,System.Collections.Generic.List<GameEvent> narrated,int window)
        {
            var p=s.interruption.pending;
            return (JObject)SaveJson.ToToken(new {
                view=Version,
                s.campaignId,s.branchId,s.revision,s.clock,s.title,s.premise,s.tone,
                s.map,
                player=ActorView(s.player),companion=ActorView(s.companion),
                s.entities,s.guardianHp,s.combat,s.outcome,s.facts,s.inventory,lanternLit=s.lanternLit!=false,s.navigation,
                interruption=new {
                    s.interruption.status,
                    pending=p==null?null:new {p.id,p.type,p.text,proposal=p.proposal==null?null:new {p.proposal.action,p.proposal.target,p.proposal.dc,p.proposal.basis,p.proposal.stakes,p.proposal.intent}},
                    // Queued interruptions are the engine's own future lines: ids and types only, never their text.
                    queue=s.interruption.queue.Select(q=>new {q.id,q.type}).ToList(),
                    s.interruption.delivered
                },
                s.precedents,
                visibleEntities=s.entities.Where(e=>Visibility.CanSee(s,e.Point)).Select(e=>e.id).ToList(),
                visibleTiles=visible.Select(row=>new string(row.Select(v=>v?'1':'0').ToArray())).ToList(),
                addressee=s.ui.addressee,
                legalEffects=GameEngine.LegalEffects(s),
                logWindow=window,logTotal=narrated.Count,
                log=narrated.Skip(narrated.Count-window).Select(e=>new {e.type,e.text,e.authority,e.cause}).ToList()
            });
        }
        static object ActorView(Actor a)=>new {a.id,a.name,a.x,a.y,a.hp,a.maxHp,a.facing};
        public static string Canonical(JObject view)=>SaveJson.Stringify(view);
        public static int Bytes(JObject view)=>Encoding.UTF8.GetByteCount(Canonical(view));
        public static string Hash(JObject view)=>SaveJson.Hash(view);
    }
}
