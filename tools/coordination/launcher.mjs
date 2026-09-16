import path from 'node:path';
import { fail, clone } from './storage.mjs';

const ALLOWED = new Set(['HOME','USER','LOGNAME','PATH','TMPDIR','LANG','LC_ALL','TERM','CODEX_HOME','CLAUDE_CONFIG_DIR','XDG_CONFIG_HOME']);
const FORBIDDEN = /^(?:OPENAI|ANTHROPIC|CODEX|CLAUDE).*(?:API_KEY|AUTH_TOKEN|BASE_URL|ENDPOINT|PROVIDER|BEDROCK|VERTEX|FOUNDRY|EXTRA_USAGE)|^(?:AWS_ACCESS_KEY_ID|AWS_SECRET_ACCESS_KEY|AWS_SESSION_TOKEN|GOOGLE_APPLICATION_CREDENTIALS|AZURE_OPENAI_API_KEY)$/i;
const SECRET_KEY = /(?:KEY|TOKEN|SECRET|PASSWORD|AUTHORIZATION|CREDENTIAL)/i;
const OMITTED = '[REDACTED]';

export function prepareEnvironment(parentEnv) {
  if (!parentEnv || typeof parentEnv !== 'object' || Array.isArray(parentEnv)) fail('ENVIRONMENT','Explicit launcher environment required');
  // Reject selectors before filtering: silently dropping them would conceal changed billing intent.
  for (const key of Object.keys(parentEnv)) if (FORBIDDEN.test(key) || /(?:API_KEY|BASE_URL)$/i.test(key)) fail('BILLING_FALLBACK',`Forbidden launcher variable: ${key}`);
  const result = {};
  for (const [key,value] of Object.entries(parentEnv)) if (ALLOWED.has(key)) {
    if (typeof value !== 'string' || /[\0\r\n]/.test(value)) fail('ENVIRONMENT',`Invalid launcher variable: ${key}`);
    result[key] = value;
  }
  if (!result.HOME || !path.isAbsolute(result.HOME) || !result.PATH) fail('ENVIRONMENT','Authenticated user HOME and PATH required');
  for (const key of ['CODEX_HOME','CLAUDE_CONFIG_DIR','XDG_CONFIG_HOME','TMPDIR']) if (result[key] && !path.isAbsolute(result[key])) fail('ENVIRONMENT',`Absolute ${key} required`);
  return result;
}

export function sanitize(value, secrets = []) {
  if (typeof value === 'string') {
    let text = value;
    for (const secret of secrets) if (typeof secret === 'string' && secret.length >= 4) text = text.split(secret).join(OMITTED);
    return text.replace(/\b(?:sk-[A-Za-z0-9_-]+|gh[pousr]_[A-Za-z0-9_]+|eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+)\b/g,OMITTED)
      .replace(/\b(Bearer\s+)\S+/gi,`$1${OMITTED}`)
      .replace(/\b((?:api[_-]?key|access[_-]?token|refresh[_-]?token|token|secret|password)\s*[:=]\s*)[^\s,;]+/gi,`$1${OMITTED}`);
  }
  if (Array.isArray(value)) return value.map(item=>sanitize(item,secrets));
  if (value && typeof value === 'object') return Object.fromEntries(Object.entries(value).map(([key,item])=>[key,SECRET_KEY.test(key)?OMITTED:sanitize(item,secrets)]));
  return value;
}

const FIELDS=['provider','command','version','uid','root','worktree','model','configuredModel','authMode','configFingerprint','checkedAt','evidence'];
export function validateIdentity(record, expected = {}) {
  if (!record || typeof record !== 'object') fail('LAUNCHER_IDENTITY','Missing launcher identity');
  const missing=FIELDS.find(key=>record[key] === undefined || record[key] === null);
  if(missing) fail('LAUNCHER_IDENTITY',`Missing launcher identity field: ${missing}`);
  if (!['codex','claude'].includes(record.provider)) fail('LAUNCHER_IDENTITY','Unknown provider');
  for (const key of ['command','root','worktree']) if (typeof record[key] !== 'string' || !path.isAbsolute(record[key]) || record[key].includes('\0')) fail('LAUNCHER_IDENTITY',`Invalid ${key}`);
  for (const key of ['version','model','configuredModel']) if (typeof record[key] !== 'string' || !/^[A-Za-z0-9][A-Za-z0-9_. +()-]{0,119}$/.test(record[key])) fail('LAUNCHER_IDENTITY',`Invalid ${key}`);
  if (!Number.isSafeInteger(record.uid) || record.uid < 0 || !Number.isFinite(record.checkedAt) || record.checkedAt < 0 || !/^[a-f0-9]{64}$/.test(record.configFingerprint)) fail('LAUNCHER_IDENTITY','Invalid uid, timestamp or config fingerprint');
  if (!Array.isArray(record.evidence) || !record.evidence.length || record.evidence.some(v=>typeof v !== 'string' || !/^[A-Za-z0-9_./:-]{1,200}$/.test(v))) fail('LAUNCHER_IDENTITY','Evidence references required');
  if (record.authMode !== 'subscription') fail('AUTH_UNCERTAIN','Launcher cannot verify subscription authentication; account state unchanged');
  if (record.model !== record.configuredModel) fail('MODEL_MISMATCH','Selected model differs from configured model');
  for (const key of ['provider','command','uid','root','worktree','model','configFingerprint']) if (expected[key] !== undefined && expected[key] !== record[key]) fail('LAUNCHER_IDENTITY',`Launcher ${key} changed`);
  const selected = Object.fromEntries(FIELDS.map(key=>[key,clone(record[key])]));
  if (JSON.stringify(sanitize(selected)) !== JSON.stringify(selected)) fail('LAUNCHER_IDENTITY','Credential-like data is not identity metadata');
  return selected;
}

// probe is an in-process trusted capability seam, never supplied by a worker request.
// Production inspection is deliberately unavailable until configuration/auth adapters are reviewed.
export async function inspectLauncher(config, {probe, clock = Date.now} = {}) {
  for (const key of ['provider','command','root','worktree','model']) if(typeof config[key] !== 'string' || !config[key]) fail('LAUNCHER_IDENTITY',`Missing launcher configuration: ${key}`);
  const environment = prepareEnvironment(config.environment);
  if (config.mode !== 'fixture' || typeof probe !== 'function') fail('LAUNCHER_PROBE_REQUIRED','Reviewed production capability probe is not implemented');
  const raw = await probe({provider:config.provider,command:config.command,root:config.root,worktree:config.worktree,environment});
  const identity = validateIdentity({...raw,checkedAt:clock()}, {
    provider:config.provider,command:config.command,root:config.root,worktree:config.worktree,model:config.model,
    uid:config.uid ?? process.getuid?.(),
  });
  return {...identity,mode:'fixture'};
}
