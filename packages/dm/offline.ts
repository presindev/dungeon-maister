import type { State, Proposal } from '../contracts/index.ts';

export type Interpretation = { kind: 'question' | 'speech' | 'clarification' | 'action' | 'ruling' | 'accept' | 'cancel'; text?: string; action?: string; target?: string; proposal?: Proposal };
export interface DMAdapter { readonly id: string; readonly paid: boolean; interpret(state: State, text: string, addressee: string): Interpretation }
function reply(s: State, addressee: string): string {
  if(addressee==='ferryman') return s.facts.rescued
    ? 'Tamsin steadies themself against the landing. “Thank you. Now give the river another path, and the keeper can let the bell go.”'
    : '“Good. I’m still here,” Tamsin says, trying to smile. “A hand with this beam?”';
  if(addressee==='guardian'&&s.facts.guardianDefeated)return 'The keeper lowers their gaze. “I have yielded. Take the bell if you must.”';
  if(addressee==='guardian') return s.facts.channelOpen
    ? 'The keeper watches the new current. “The village is safe. Come closer; let’s settle what happens to the bell.”'
    : '“Then you understand what I’m guarding,” says the keeper. “The people downstream are counting on this bell.”';
  if(addressee==='companion') return s.facts.rescued
    ? 'Iona nods toward Tamsin. “That was worth stopping for. I’ll remember it.”'
    : 'Iona nods. “I’m with you. Let’s see what we can do.”';
  return 'Your voice carries across the shrine. No one answers just yet.';
}
export const offlineDM: DMAdapter = {
  id:'offline-fixtures-v1', paid:false,
  interpret(s, original, addressee) {
    const t=original.toLowerCase().normalize('NFD').replace(/[\u0300-\u036f]/g,'');
    if (s.interruption.pending?.type === 'ruling') {
      if (/^(yes|accept|do it|go ahead|si|adelante)[.! ]*$/.test(t)) return {kind:'accept'};
      if (/^(no|cancel|never mind|cancelar)[.! ]*$/.test(t)) return {kind:'cancel'};
    }
    // Never execute a question, hypothetical, negation, or quoted speech as an action.
    if (/\?|^(could|can|would|what|why|how|is |are |do you|if |suppose|imagine|podria|puedo|que |como )/.test(t)) {
      const subject = /dig|excav|cav/.test(t) ? 'The sluice is packed with soft silt. With the spade, opening it will lower the water and draw the keeper’s attention.' : /rope|swing|cuerda/.test(t) ? 'The bell frame supports a rope. With one in hand, you could swing past the keeper. There is a risk of a hard landing; I would state it before you commit.' : /rescu|save|ferryman|tamsin/.test(t) ? 'Tamsin is pinned by a beam. You could lift it nearby or use a rope. Saving them changes who can help you at the shrine.' : 'You can investigate the landing, talk to the keeper, help Tamsin, alter the water, or leave. The bell, rope frame, silt and supplies are real objects in this room.';
      return {kind:'question',text:subject};
    }
    const spoken=t.replace(/^(?:i say|say|digo)\s+/, '').replace(/^["“']|["”']$/g, '').replace(/[.!]+$/, '').trim();
    if (/^(?:i hear you|indeed|okay|ok|understood|thank you|thanks|i understand|i'm listening|te escucho|entiendo)$/.test(spoken)) {
      return {kind:'speech',text:reply(s,addressee)};
    }
    if (/\b(don't|do not|won't|not going|no quiero)\b/.test(t)) return {kind:'speech',text:'Understood. You have not taken that action.'};
    if (/\b(and then|then i|after that|y luego)\b/.test(t)) return {kind:'clarification',text:'Let’s resolve the first step before committing to what follows. Describe that step on its own; new information may change your next move.'};
    if (/^(i (say|tell|ask)|say |tell |digo|le digo)/.test(t) && !/peace|help|protect|village|flood|save|rescue|paz|ayud|pueblo/.test(t)) return {kind:'speech',text:reply(s,addressee)};
    const makeRuling = (action: string,target: string,basis: string,stakes: string,dc=10): Interpretation => ({kind:'ruling',proposal:{campaignId:s.campaignId,branchId:s.branchId,expectedRevision:s.revision,intent:original,action,target,basis,stakes,dc}});
    if (/\b(offer|bribe|gold|ofrezco|oro)\b/.test(t)) return {kind:'speech',text:'The keeper does not take your offer. “I am holding back a river. What would I do with coins?” No possessions change hands.'};
    if (/\b(scream\w*|shout\w*|yell\w*|howl\w*|grit\w*|noise|distract|diver\w*)\b/.test(t)) return makeRuling('divert','guardian','Sound carries across this stone chamber. The keeper can hear you.','On 10 or more (d20 + 2), the keeper investigates the landing, leaving the bell accessible. Otherwise the alarm rises and the keeper closes in. No damage on this attempt.');
    if (/\b(dig\w*|excavat\w*|cav\w*|sluice|drain|silt)\b/.test(t)) return {kind:'action',action:'dig',target:'sluice'};
    if (/\b(swing|lasso|tie|rope|cuerda)\b/.test(t) && /bell|frame|past|behind|across|keeper|campana/.test(t)) return makeRuling('swing','bell','The existing bell frame is sturdy, and a rope can be secured from nearby.','On 10 or more (d20 + 2), you land at the bell beyond the keeper. Otherwise you lose 2 HP and remain here. The rope stays in your inventory.');
    if (/\b(rescue|free|save|lift|pull|lever|beam|rescat\w*|salv\w*)\b/.test(t) && /ferryman|tamsin|beam|them|her|barquer/.test(t)) return {kind:'action',action:'rescue',target:'ferryman'};
    if (/\b(attack|strike|hit|stab|fight|atac\w*|golpe\w*)\b/.test(t)) return {kind:'action',action:'attack',target:'guardian'};
    if (/\b(take|steal|grab|lift|pick up|roba\w*|tom\w*|cog\w*)\b/.test(t)) {
      if (/bell|campana/.test(t)) return {kind:'action',action:'takeBell',target:'bell'};
      return {kind:'action',action:'supplies',target:'crate'};
    }
    if (/\b(leave|retreat|flee|head home|salir|huir|volver)\b/.test(t)) return {kind:'action',action:'leave',target:'exit'};
    if (/\b(read|inspect|examine|look|leer|mir\w*)\b/.test(t)) return {kind:'action',action:'inspect',target:/stone|inscription|words/.test(t)?'inscription':addressee==='dm'?'bell':addressee};
    if (addressee==='guardian' && /peace|help|protect|village|flood|save|rescue|paz|ayud|pueblo|water|river/.test(t)) return {kind:'action',action:'negotiate',target:'guardian'};
    if (addressee==='ferryman') return {kind:'speech',text:s.facts.rescued ? 'Tamsin touches the rope burn on their wrist. “I remember who stopped for me. The keeper will listen if you talk about the village, not the treasure.”' : '“A hand with this beam?” Tamsin tries to smile. “My leg and I are beginning to disagree about our future.”'};
    if (addressee==='companion') return {kind:'speech',text:s.facts.rescued ? 'Iona nods toward Tamsin. “That was worth stopping for. I’ll remember it.”' : '“The keeper has a reason to stay,” Iona says. “And Tamsin has a reason to leave. We could start by listening.”'};
    if (addressee==='guardian') return {kind:'speech',text:reply(s,addressee)};
    return {kind:'clarification',text:'Your idea is saved, but the offline DM cannot reliably adjudicate this wording yet. Describe the intended physical change and the objects involved. This prototype supports lifting, sound diversions, rope stunts, drainage and a negotiated settlement; broader interpretation needs the future model adapter. Nothing has been spent.'};
  }
};
export function selectDM(provider='offline'): DMAdapter {
  if(provider !== 'offline') throw new Error('Paid API use is disabled. Obtain the project owner’s spending approval and implement a bounded provider adapter before enabling it.');
  return offlineDM;
}
