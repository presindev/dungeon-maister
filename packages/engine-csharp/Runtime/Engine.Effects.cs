#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using static DungeonMaister.Engine.Contracts;

namespace DungeonMaister.Engine
{
    /// <summary>
    /// Closed, code-only vocabulary of world effects (experimental-situation-v1). A proposal, whether from the
    /// offline classifier or a future model adapter, can only name one of these ids; handlers live in
    /// <see cref="Resolver"/> and nothing at runtime can add one (PLAN §6). Design: docs/design/proposals-claude-01.md §4.
    /// </summary>
    public sealed class EffectDefinition
    {
        public readonly string Id;
        /// <summary>Canonical target entity id, or empty when the effect takes any visible entity (inspect).</summary>
        public readonly string Target;
        /// <summary>Whether a successful application advances the clock and gives the keeper a turn.</summary>
        public readonly bool ConsumesTime;
        /// <summary>Whether the handler may draw from the mechanics RNG.</summary>
        public readonly bool RollsDice;
        /// <summary>A stunt is only reachable through a ruling (typed acceptance, then a check); it is never applied directly.</summary>
        public readonly bool Stunt;
        public EffectDefinition(string id,string target,bool consumesTime,bool rollsDice,bool stunt=false){Id=id;Target=target;ConsumesTime=consumesTime;RollsDice=rollsDice;Stunt=stunt;}
    }
    public static class EffectRegistry
    {
        public static readonly IReadOnlyList<EffectDefinition> All=new[]{
            new EffectDefinition("inspect","",false,false),
            new EffectDefinition("supplies","crate",true,false),
            new EffectDefinition("rescue","ferryman",true,false),
            new EffectDefinition("dig","sluice",true,false),
            // Time passes only when an agreement is reached; a refusal is speech.
            new EffectDefinition("negotiate","guardian",true,false),
            new EffectDefinition("takeBell","bell",true,false),
            new EffectDefinition("attack","guardian",true,true),
            new EffectDefinition("leave","exit",true,false),
            // Ruling stunts, validated by Resolver.ValidateRuling and resolved by AcceptRuling with a d20 check.
            new EffectDefinition("divert","guardian",true,true,stunt:true),
            new EffectDefinition("swing","bell",true,true,stunt:true),
        };
        public static bool IsKnown(string id)=>All.Any(e=>e.Id==id);
        public static bool IsStunt(string id)=>All.Any(e=>e.Id==id&&e.Stunt);
        public static EffectDefinition? Find(string id)=>All.FirstOrDefault(e=>e.Id==id);
    }
    internal sealed partial class Resolver
    {
        /// <summary>
        /// Every legality check of an effect, in the exact order and with the exact messages the original
        /// switch used, and with no mutation or Emit. Throws <see cref="GameError"/> when the effect is illegal.
        /// </summary>
        internal void ValidateEffect(string action,string? target){
            switch(action){
                case "inspect":{var e=s.entities.Find(e=>e.id==target);Require(e!=null&&Visibility.CanSee(s,e.Point),"You cannot see that object.");if(target=="inscription"&&Distance(target)<=2)Nearby(target);break;}
                case "supplies":Nearby("crate");Require(!s.inventory.Contains("spade"),"The crate is empty; you already have its supplies.");break;
                case "rescue":Nearby("ferryman",s.inventory.Contains("rope")?4:2);Require(!s.facts.rescued,"Tamsin is already free.");break;
                case "dig":Nearby("sluice");Require(s.inventory.Contains("spade"),"You need a spade for this packed silt. There is one in the supply crate.");Require(!s.facts.channelOpen,"The channel is already open.");break;
                case "negotiate":Nearby("guardian",6);Require(!s.facts.guardianDefeated,"The keeper is no longer standing here to negotiate.");break;
                case "takeBell":Nearby("bell");Require(!s.facts.bellTaken,"You already carry the bell.");Require(s.facts.guardianFriendly||s.facts.guardianDefeated||s.facts.diverted,"The keeper blocks your reach. Their attention, agreement, or ability to stop you must change first.");break;
                case "attack":Nearby("guardian");Require(!s.facts.guardianDefeated,"The keeper has already yielded.");Require(!s.facts.guardianFriendly,"The keeper has accepted peace. Betrayal adjudication is outside this offline slice.");break;
                case "leave":Nearby("exit");break;
                default:Require(false,"Unsupported effect. No consequences applied.");break;
            }
        }
        /// <summary>
        /// Commits an effect that <see cref="ValidateEffect"/> has already accepted. Returns whether time passes
        /// (Tick and the keeper's turn), which the original switch expressed with early returns.
        /// </summary>
        bool ApplyEffect(string action,string? target){
            switch(action){
                case "inspect":{
                    var e=s.entities.Find(e=>e.id==target)!;Emit("Inspected",e.description,new {target});
                    if(target=="inscription"&&Distance(target)<=2){s.facts.clue=true;Emit("ClueDiscovered","The inscription reads: “Let the river have a road, and the bell may rest.”",new {fact="clue"});}return false;}
                case "supplies":s.inventory.AddRange(new[]{"rope","spade","lantern"});Emit("ItemsTransferred","You take a rope, a spade and an oil lantern.",new {from="crate",to="hero",items=new[]{"rope","spade","lantern"}});return true;
                case "rescue":s.facts.rescued=true;s.facts.trust=1;Emit("FerrymanRescued","You lever the beam clear. Tamsin crawls onto dry stone. Iona kneels to help; she saw you stop for a stranger.",new {trust=1},"campaign-ruling");Pause("rescue-callback","“There’s a channel under the shrine,” Tamsin says. “Give the river another path and the keeper can let the bell go.”","conversation");return true;
                case "dig":s.facts.channelOpen=true;Emit("ChannelOpened","Your spade breaks through the silt. Water pours into the old channel; the shrine floor begins to drain.",authority:"campaign-ruling");Pause("keeper-water","The keeper lowers their blade. “You changed the river’s course. Perhaps we can change ours.”","conversation");return true;
                case "negotiate":
                    if(s.facts.channelOpen||s.facts.rescued||s.facts.clue){s.facts.guardianFriendly=true;s.combat=false;Emit("AgreementReached",s.facts.channelOpen?"The keeper agrees to release the bell: the open channel now protects the village.":"The keeper agrees to stand aside, trusting your help for the village. The river still needs another path before you take the bell.",new {basis=s.facts.channelOpen?"channel":s.facts.rescued?"rescue":"inscription"},"campaign-ruling");return true;}
                    Emit("NPCSpoke","“Show me that the village matters to you,” says the keeper. “Help the ferryman, read what the shrine asks, or give the river another path.”");return false;
                case "takeBell":s.facts.bellTaken=true;s.inventory.Add("tide bell");Emit("BellTaken",s.facts.channelOpen?"You lift the silent bell. The channel carries the river safely onward.":"You lift the bell. The river surges toward the village; taking it has a cost that remains yours to address.",authority:"campaign-ruling");if(!s.facts.channelOpen)Pause("bell-consequence","The keeper points downstream. “You have the bell. Who has the river?” The sluice can still be opened.");return true;
                case "attack":s.combat=true;Emit("TurnStarted","You commit to a strike. The keeper will respond after it.",authority:"campaign-ruling");if(Roll(20)+3>=11){int damage=Roll(6)+1;s.guardianHp=Math.Max(0,s.guardianHp-damage);Emit("DamageApplied",$"Your strike deals {damage}.",new {target="guardian",damage},"campaign-ruling");if(s.guardianHp==0){s.facts.guardianDefeated=true;s.combat=false;Emit("GuardianYielded","The keeper drops to one knee and yields. The bell is within reach.",authority:"campaign-ruling");}}else Emit("AttackMissed","Your strike glances from the keeper’s armor.",authority:"campaign-ruling");return true;
                case "leave":s.outcome=s.facts.bellTaken?(s.facts.channelOpen?"A bell won, a village spared":"A bell won, a village endangered"):s.facts.channelOpen?"The river has a road":s.facts.rescued?"A life brought home":"The shrine left behind";s.combat=false;Emit("AdventureEnded",$"{s.outcome}. {(s.facts.rescued?"Tamsin comes with you and remembers the rescue.":"Tamsin’s fate remains unresolved.")} {(s.facts.trust!=0?"Iona carries a new trust in you.":"Iona walks quietly beside you.")} The world keeps these facts.",new {s.outcome},"campaign-ruling");return true;
                default:Require(false,"Unsupported effect. No consequences applied.");return false;
            }
        }
    }
    public static partial class GameEngine
    {
        /// <summary>
        /// Effect ids whose validators accept the current state for their canonical target. Pure: works on a clone and
        /// never emits. Used by the DM view so a model is told up front what it may legally propose.
        /// </summary>
        public static List<string> LegalEffects(State state)
        {
            var legal=new List<string>();
            if(state.outcome!=null||state.player.hp<=0)return legal;
            var probe=new Resolver(Clone(state),new Command{campaignId=state.campaignId,branchId=state.branchId,expectedRevision=state.revision,commandId="legality-probe",type="inspect"},new OfflineDM());
            foreach(var effect in EffectRegistry.All){
                try{
                    if(effect.Stunt){probe.ValidateRuling(new Proposal{campaignId=state.campaignId,branchId=state.branchId,expectedRevision=state.revision,action=effect.Id,target=effect.Target,dc=Contracts.DcMin});legal.Add(effect.Id);}
                    else if(effect.Id=="inspect"){if(state.entities.Any(e=>Visibility.CanSee(state,e.Point)))legal.Add(effect.Id);}
                    else{probe.ValidateEffect(effect.Id,effect.Target);legal.Add(effect.Id);}
                }catch(GameError){}
            }
            return legal;
        }
    }
}
