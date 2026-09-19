import { buildBase, sessionFor, transportOutcome, completed, validSession } from './common.mjs';
export function buildInvocation(options) {
  const invocation = buildBase(options);
  if (typeof options.schemaPath !== 'string' || !options.schemaPath.startsWith('/') || options.schemaPath.includes('\0')) throw new Error('Absolute schemaPath required');
  const session = sessionFor(options.context, options.session, 'codex');
  const args = ['exec'];
  if (session) args.push('resume');
  else args.push('--sandbox', 'workspace-write');
  args.push('--json', '--output-schema', options.schemaPath, '--model', options.model);
  // Resume retains the original session permissions. Identity checks belong to the launcher.
  args.push('--'); if (session) args.push(session); args.push(options.promptTransport === 'stdin' ? '-' : options.prompt);
  return {...invocation, args, ...(options.promptTransport === 'stdin' ? {input:options.prompt} : {})};
}
export function normalize(output, context) {
  const transport = transportOutcome(output); if (transport) return transport;
  let events;
  try { events = output.stdout.split('\n').filter(line => line.trim()).map(line => JSON.parse(line)); }
  catch { return {outcome:'malformed_result',reason:'invalid_jsonl'}; }
  if (events.some(event => !event || typeof event !== 'object' || Array.isArray(event))) return {outcome:'malformed_result',reason:'invalid_event'};
  if (output.code !== 0 || events.some(event => ['error','turn.failed'].includes(event.type))) return {outcome:'transport_error',reason:'provider_error_unclassified'};
  const starts = events.filter(event => event.type === 'thread.started');
  const terminal = events.filter(event => event.type === 'turn.completed');
  const messages = events.filter(event => event.type === 'item.completed' && event.item?.type === 'agent_message');
  if (starts.length !== 1 || !validSession(starts[0].thread_id) || terminal.length !== 1 || !messages.length || events.at(-1)?.type !== 'turn.completed') return {outcome:'malformed_result',reason:'incomplete_event_sequence'};
  return completed(messages.at(-1).item.text, starts[0].thread_id, context);
}
