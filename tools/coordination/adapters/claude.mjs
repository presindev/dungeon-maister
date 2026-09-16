import { buildBase, sessionFor, transportOutcome, completed } from './common.mjs';
export function buildInvocation(options) {
  const invocation = buildBase(options);
  const session = sessionFor(options.context, options.session, 'claude');
  // Keep the observed result-string envelope. Do not assume --json-schema uses the same envelope.
  const args = ['-p', ...(options.promptTransport === 'stdin' ? [] : [options.prompt]), '--output-format', 'json', '--model', options.model, '--permission-mode', 'dontAsk'];
  if (session) args.push('--resume', session);
  return {...invocation, args, ...(options.promptTransport === 'stdin' ? {input:options.prompt} : {})};
}
export function normalize(output, context) {
  const transport = transportOutcome(output); if (transport) return transport;
  let envelope;
  try { envelope = JSON.parse(output.stdout); } catch { return {outcome: output.code === 0 ? 'malformed_result' : 'transport_error', reason:'invalid_provider_json'}; }
  if (!envelope || typeof envelope !== 'object' || Array.isArray(envelope)) return {outcome:'malformed_result',reason:'invalid_provider_envelope'};
  if (Array.isArray(envelope.permission_denials) && envelope.permission_denials.length) return {outcome:'permission_denied', denials:envelope.permission_denials};
  if (envelope.is_error === true || output.code !== 0) return {outcome:'transport_error',reason:'provider_error_unclassified'};
  if (envelope.is_error !== false || !Array.isArray(envelope.permission_denials) || typeof envelope.result !== 'string') return {outcome:'malformed_result',reason:'provider_fields'};
  return completed(envelope.result, envelope.session_id, context);
}
