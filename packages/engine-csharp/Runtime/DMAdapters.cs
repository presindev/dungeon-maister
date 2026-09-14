#nullable enable
using System;
using Newtonsoft.Json.Linq;

namespace DungeonMaister.Engine
{
    /// <summary>
    /// Adapter contract for the asynchronous job pipeline (docs/design/proposals-claude-01.md §2). Callback-based
    /// because WebGL has no threads. A host calls it outside any transaction with the <see cref="DMView"/> rebuilt
    /// from the head and hands the answer back through an applyProposal command; the adapter never sees State.
    /// </summary>
    public interface IDMAdapterAsync
    {
        string Id {get;}
        /// <summary>True when a call may incur provider cost; hosts must refuse such adapters until spending is approved (gate C0).</summary>
        bool Paid {get;}
        void Interpret(JObject view,DMJob job,Action<DMResult> done,Action<Exception> failed);
    }
    /// <summary>
    /// Bridges the scripted offline classifier onto the job pipeline so the whole createJob → adapter → applyProposal
    /// path can be exercised, in tests and in the players, without any model call. Its answers are translated into the
    /// typed <see cref="DMResult"/> vocabulary; the engine still validates, rolls and commits.
    /// </summary>
    public sealed class OfflineAsyncAdapter : IDMAdapterAsync
    {
        readonly OfflineDM inner=new OfflineDM();
        public string Id=>inner.Id; public bool Paid=>false;
        public void Interpret(JObject view,DMJob job,Action<DMResult> done,Action<Exception> failed)
        {
            try{string addressee=job.input.addressee??"dm";done(Translate(inner.Interpret(view,job.input.utterance??"",addressee),addressee));}
            catch(Exception e){failed(e);}
        }
        public static DMResult Translate(Interpretation i,string addressee)
        {
            switch(i.kind){
                case "accept":return new DMResult{kind="accept"};
                case "cancel":return new DMResult{kind="cancel"};
                case "speech":return new DMResult{kind="speech",speaker=addressee,text=i.text??""};
                case "question":case "clarification":return new DMResult{kind="clarify",text=i.text??""};
                case "ruling":{var p=i.proposal!;return new DMResult{kind="ruling",effect=p.action,target=p.target,basis=p.basis,stakes=p.stakes,requiresCheck=new RequiredCheck{ability="none",dc=p.dc??Contracts.DcMin}};}
                case "action":return new DMResult{kind="effect",effect=i.action,target=i.target,basis="The scripted classifier matched this wording.",stakes="Resolved by the room’s fixed rules; the engine rolls any dice."};
                default:throw new GameError("The offline adapter produced an unknown interpretation.");
            }
        }
    }
}
