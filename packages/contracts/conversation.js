/** Resolve the speaker of existing saved interruptions without changing their schema. */
export function conversationTarget(pending, requested = 'dm') {
  if (requested !== 'dm' || pending?.type !== 'conversation') return requested;
  return {
    'ferryman-call': 'ferryman',
    'rescue-callback': 'ferryman',
    'keeper-water': 'guardian',
    'keeper-challenge': 'guardian',
  }[pending.id] || requested;
}
