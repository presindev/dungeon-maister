#nullable enable
using System;
using System.Linq;
using static DungeonMaister.Engine.Contracts;

namespace DungeonMaister.Engine
{
    // Asynchronous DM jobs (docs/design/proposals-claude-01.md §2). Three commands bracket a model call that happens
    // outside any transaction: createJob records the player's words and the exact view the adapter will be shown;
    // applyProposal validates the adapter's answer against the current revision and the effect vocabulary, then
    // rolls and commits inside the engine; cancelJob records that nothing was decided. A proposal that arrives after
    // the player moved on is marked stale and applies nothing. A malformed or illegal proposal is committed as a
    // rejected job (the audit trail keeps what was proposed) and the player is told; no partial change survives
    // because every check runs before the first mutation.
    internal sealed partial class Resolver
    {
        void CreateJob(){
            Require(jobIn==null||jobIn.status!="pending","The DM is still answering your last words.",409);
            var requestedAddressee=string.IsNullOrEmpty(c.addressee)?s.ui.addressee:c.addressee!;
            var addressee=OfflineDM.ConversationTarget(s.interruption.pending,requestedAddressee);Require(OneOf(addressee,Speakers),"Invalid addressee.");
            s.ui.draft="";s.ui.addressee=requestedAddressee;
            Emit("PlayerUtterance",c.text!,new {addressee,requestedAddressee,kind="uninterpreted",jobId=c.jobId});
            jobOut=new DMJob{jobId=c.jobId!,campaignId=s.campaignId,branchId=s.branchId,kind=c.kind!,status="pending",createdByCommand=c.commandId,
                input=new DMJobInput{utterance=c.text!,addressee=addressee,pendingId=s.interruption.pending?.id}};
            // createdAtRevision and the view hash are completed in FinishJob, after revision++.
        }
        void ApplyProposal(){
            Require(jobIn!=null&&jobIn.jobId==c.jobId,"Unknown DM job.",404);var job=jobIn!;
            Require(job.status=="pending","This DM job is already resolved.",409);
            job.appliedByCommand=c.commandId;job.statusRevision=s.revision+1;
            if(job.createdAtRevision!=s.revision){
                job.status="stale";jobOut=job;
                Emit("DMSpoke","The DM’s answer arrived after you moved on. Ask again if you still want to.",new {jobId=job.jobId,stale=true});return;
            }
            DMResult r;
            try{r=ValidateResult(c.result);}catch(GameError e){Refuse(job,e.Message);return;}
            Emit("IntentInterpreted","",new {kind=r.kind,action=r.effect,jobId=job.jobId});
            try{Execute(job,r);}catch(GameError e){Refuse(job,e.Message);return;}
            job.status="applied";job.result=r;job.provenance=c.provenance==null?null:SaveJson.FromToken<DMProvenance>(c.provenance);jobOut=job;
        }
        void Refuse(DMJob job,string reason){
            job.status="rejected";job.reason=reason;jobOut=job;
            Emit("DMSpoke",$"The DM’s proposal was set aside: {reason}",new {jobId=job.jobId,rejected=true});
        }
        /// <summary>Applies a validated result. Every legality check precedes the first mutation so a GameError leaves the state untouched.</summary>
        void Execute(DMJob job,DMResult r){
            switch(r.kind){
                case "accept":AcceptRuling();break;
                case "cancel":Require(s.interruption.pending?.type=="ruling","No ruling is pending.");Resume();Emit("RulingCancelled","Nothing is spent.");break;
                case "speech":
                    if(r.speaker=="dm")Emit("DMSpoke",r.text!);else Emit("NPCSpoke",r.text!,new {speaker=r.speaker});
                    if(s.interruption.pending?.type=="conversation")Resume();break;
                case "clarify":case "refuse":Emit("DMSpoke",r.text!);break;
                case "narrateOnly":Emit("DMSpoke",r.text!,new {events=r.eventIds});break;
                default:{ // effect or ruling
                    var pending=s.interruption.pending;
                    Require(pending==null||pending.type=="conversation","Acknowledge the announcement or resolve the pending ruling first.");
                    Require(pending==null||s.interruption.queue.Count==0,"Another interruption needs your attention before that action.");
                    if(r.kind=="ruling"){
                        var p=new Proposal{campaignId=s.campaignId,branchId=s.branchId,expectedRevision=s.revision,intent=job.input.utterance??"",action=r.effect!,target=r.target,basis=r.basis!,stakes=r.stakes!,dc=r.requiresCheck!.dc};
                        ValidateRuling(p);
                        if(pending!=null)Resume();
                        s.interruption.pending=new Pending{id=$"ruling-{c.commandId}",type="ruling",text=p.stakes,proposal=p};s.interruption.status="awaitingPlayer";
                        Emit("RulingProposed",$"{p.basis} {p.stakes} Type “yes” to commit or “no” to reconsider.",p,"campaign-ruling");
                    }else{
                        Require(s.outcome==null,"This chapter has ended. Restore a checkpoint to explore another outcome.");Require(s.player.hp>0,"You are incapacitated. Restore a checkpoint.");
                        ValidateEffect(r.effect!,r.target);
                        if(pending!=null)Resume();
                        Act(r.effect!,r.target);
                    }break;}
            }
        }
        void CancelJob(){
            Require(jobIn!=null&&jobIn.jobId==c.jobId,"Unknown DM job.",404);var job=jobIn!;
            Require(job.status=="pending","This DM job is already resolved.",409);
            job.status="cancelled";job.reason=c.reason;job.appliedByCommand=c.commandId;job.statusRevision=s.revision+1;jobOut=job;
            Emit("DMSpoke",c.reason=="adapterFailed"?"The DM could not answer just now. Nothing was spent.":"Nothing was decided.",new {jobId=job.jobId,cancelled=true});
        }
        /// <summary>Runs after revision++: a new job is pinned to the committed revision and to the hash of the view a host must rebuild from the head.</summary>
        void FinishJob(){
            if(jobOut==null||c.type!="createJob")return;
            jobOut.createdAtRevision=s.revision;jobOut.statusRevision=s.revision;
            var view=DMView.Build(s);jobOut.input.viewHash=DMView.Hash(view);jobOut.input.viewBytes=DMView.Bytes(view);
        }
    }
}
