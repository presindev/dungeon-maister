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
  if (!['fixture','production'].includes(config.mode)) fail('LAUNCHER_PROBE_REQUIRED','Explicit inspection mode required');
  if(config.mode==='production' && probe) fail('LAUNCHER_PROBE_REQUIRED','Production inspection cannot use an injected probe');
  if(config.mode==='fixture' && typeof probe!=='function') fail('LAUNCHER_PROBE_REQUIRED','Fixture probe required');
  const raw = config.mode==='production' ? await productionProbe(config) : await probe({provider:config.provider,command:config.command,root:config.root,worktree:config.worktree,environment});
  const identity = validateIdentity({...raw,checkedAt:clock()}, {
    provider:config.provider,command:config.command,root:config.root,worktree:config.worktree,model:config.model,
    uid:config.uid ?? process.getuid?.(),
  });
  return {...identity,mode:config.mode};
}

// Read-only production inspection. No prompt is sent by these commands.
export async function runProbe(command, args, {environment, cwd, timeoutMs=10000, maxOutputBytes=262144}) {
  const {spawn}=await import('node:child_process');
  const {killBestEffort}=await import('./process.mjs');
  return new Promise((resolve,reject)=>{
    let child,stdout='',stderr='',bytes=0,failed=false;
    const refuse=()=>{failed=true;killBestEffort(child);};
    try { child=spawn(command,args,{cwd,env:environment,stdio:['ignore','pipe','pipe'],detached:process.platform!=='win32'}); }
    catch { reject(Object.assign(new Error('Capability probe could not start'),{code:'LAUNCHER_PROBE_FAILED'}));return; }
    const timer=setTimeout(()=>{refuse();child.stdout.destroy();child.stderr.destroy();reject(Object.assign(new Error('Capability probe timed out'),{code:'LAUNCHER_PROBE_FAILED'}));},timeoutMs);
    child.on('error',()=>{failed=true;});
    child.stdout.on('data',chunk=>{bytes+=chunk.length;if(bytes>maxOutputBytes)refuse();else stdout+=chunk;});
    child.stderr.on('data',chunk=>{bytes+=chunk.length;if(bytes>maxOutputBytes)refuse();else stderr+=chunk;});
    child.on('close',code=>{clearTimeout(timer);killBestEffort(child);if(failed||code!==0)reject(Object.assign(new Error('Capability probe failed or exceeded bounds'),{code:'LAUNCHER_PROBE_FAILED'}));else resolve({stdout,stderr});});
  });
}

export async function productionProbe(config, {run=runProbe} = {}) {
  const fs=await import('node:fs/promises');
  const {createReadStream}=await import('node:fs');
  const {createHash}=await import('node:crypto');
  const environment=prepareEnvironment(config.environment);
  const command=await fs.realpath(config.command);
  const executableHash=createHash('sha256');
  for await (const chunk of createReadStream(command)) executableHash.update(chunk);
  const executableDigest=executableHash.digest('hex');
  const options={environment,cwd:config.worktree};
  const versionOutput=await run(command,['--version'],options);
  const version=versionOutput.stdout.trim();
  const authOutput=await run(command,config.provider==='codex'?['login','status']:['auth','status'],options);
  let subscription=false;
  if(config.provider==='codex') subscription=/^Logged in using ChatGPT\s*$/m.test(authOutput.stdout+'\n'+authOutput.stderr);
  else {
    let auth;try{auth=JSON.parse(authOutput.stdout);}catch{fail('AUTH_UNCERTAIN','Unrecognized authentication status');}
    subscription=auth.loggedIn===true && ['claude.ai','oauth'].includes(auth.authMethod) && auth.apiProvider==='firstParty' && ['pro','max','team','enterprise'].includes(auth.subscriptionType);
  }
  if(!subscription) fail('AUTH_UNCERTAIN','Subscription authentication not established by launcher');
  const sources=[];
  const read=async file=>{try{const stat=await fs.stat(file);if(stat.size>1048576)fail('LAUNCHER_CONFIG','Configuration exceeds inspection bound');const text=await fs.readFile(file,'utf8');sources.push({file,text});return text;}catch(e){if(e.code==='ENOENT'){sources.push({file,text:null});return null;}throw e;}};
  let model;
  if(config.provider==='codex') {
    const home=environment.CODEX_HOME??path.join(environment.HOME,'.codex');
    const text=await read(path.join(home,'config.toml'))??'';
    // Conservative TOML subset: unknown nested/project override semantics refuse, never guess.
    if(/^\s*(?:model_provider|profile|forced_login_method|cli_auth_credentials_store|experimental_bearer_token|api_key|base_url)\s*=/mi.test(text) || /\[(?:model_providers|profiles|mcp_servers|hooks)(?:[.\]])/i.test(text)) fail('LAUNCHER_CONFIG','Custom provider/profile/extension configuration needs explicit review');
    // Only an explicit, small noncredential TOML subset is accepted in RA1.
    let projectSection=false;
    for(const line of text.split('\n').map(line=>line.trim()).filter(line=>line && !line.startsWith('#'))) {
      if(/^\[projects\."[^"\r\n]+"\]$/.test(line)) {projectSection=true;continue;}
      if(projectSection && /^trust_level\s*=\s*"(?:trusted|untrusted)"\s*(?:#.*)?$/.test(line))continue;
      if(!projectSection && /^(?:model|model_reasoning_effort)\s*=\s*"[A-Za-z0-9_.-]+"\s*(?:#.*)?$/.test(line))continue;
      fail('LAUNCHER_CONFIG','Unreviewed Codex configuration field');
    }
    for(const file of ['/etc/codex/config.toml','/etc/codex/requirements.toml'])if(await read(file)!==null)fail('LAUNCHER_CONFIG','Managed Codex configuration requires review');
    const top=text.split(/^\s*\[/m)[0];const models=[...top.matchAll(/^\s*model\s*=\s*"([A-Za-z0-9_.-]+)"\s*(?:#.*)?$/gm)];
    if(models.length!==1)fail('MODEL_UNRESOLVED','Exactly one explicit current Codex model is required');model=models[0][1];
    // Reject overrides at every ancestor consulted by the CLI.
    for(let dir=path.resolve(config.worktree);;dir=path.dirname(dir)) {
      if(await read(path.join(dir,'.codex','config.toml'))!==null)fail('LAUNCHER_CONFIG','Project configuration requires explicit review');
      if(path.dirname(dir)===dir)break;
    }
  } else {
    const home=environment.CLAUDE_CONFIG_DIR??path.join(environment.HOME,'.claude');
    const files=[path.join(home,'settings.json'),path.join(home,'settings.local.json'),path.join(config.worktree,'.claude/settings.json'),path.join(config.worktree,'.claude/settings.local.json')];
    // Managed settings may introduce uninspected billing/provider behavior; fail closed.
    if(await read('/Library/Application Support/ClaudeCode/managed-settings.json')!==null)fail('LAUNCHER_CONFIG','Managed settings require explicit review');
    for(const file of files) {
      const text=await read(file);if(text===null)continue;
      let settings;try{settings=JSON.parse(text);}catch{fail('LAUNCHER_CONFIG','Invalid settings JSON');}
      if(!settings||typeof settings!=='object'||Array.isArray(settings))fail('LAUNCHER_CONFIG','Invalid settings object');
      if(Object.keys(settings).some(key=>!['model','permissions','includeCoAuthoredBy','cleanupPeriodDays'].includes(key)))fail('LAUNCHER_CONFIG','Unreviewed settings field');
      if(settings.model!==undefined)model=settings.model;
    }
    if(typeof model!=='string'||!/^claude-[A-Za-z0-9_.-]+$/.test(model))fail('MODEL_UNRESOLVED','Explicit current Claude model ID required; aliases are not pinned');
  }
  for(const source of sources)if(source.text && (JSON.stringify(sanitize(source.text))!==JSON.stringify(source.text) || /api[_-]?key|access[_-]?token|refresh[_-]?token|password|bearer/i.test(source.text)))fail('LAUNCHER_CONFIG','Credential-bearing configuration cannot be fingerprinted');
  // No credential files are read. Only inspected noncredential configuration enters the fingerprint.
  const {digest}=await import('./storage.mjs');
  return {provider:config.provider,command:config.command,version,uid:process.getuid(),root:config.root,worktree:config.worktree,model:config.model,configuredModel:model,authMode:'subscription',configFingerprint:digest({command,executableDigest,environment,sources}),checkedAt:Date.now(),evidence:['probe:version','probe:subscription','probe:explicit-model-config']};
}

export function sessionKey(provider,context) {
  return [provider,context.goal,context.version,context.task??null,context.attempt??null,context.generation??null].join(':');
}

// Preserve JSON envelope structure while recursively redacting embedded JSON strings.
export function sanitizeOutput(output, secrets=[]) {
  const deep=value=>{
    if(typeof value==='string') {
      try {const parsed=JSON.parse(value);if(parsed&&typeof parsed==='object')return JSON.stringify(deep(parsed));}catch{}
      return sanitize(value,secrets);
    }
    if(Array.isArray(value))return value.map(deep);
    if(value&&typeof value==='object')return Object.fromEntries(Object.entries(value).map(([key,item])=>[key,SECRET_KEY.test(key)?OMITTED:deep(item)]));
    return value;
  };
  const stream=text=>String(text??'').split('\n').map(line=>{try{return JSON.stringify(deep(JSON.parse(line)));}catch {
      const redacted=sanitize(line,secrets);
      return /[\"']?(?:api[_-]?key|access[_-]?token|refresh[_-]?token|token|password|authorization|secret)[\"']?\s*[:=]/i.test(line) ? '[Unstructured credential-bearing diagnostic omitted]' : redacted;
    }}).join('\n');
  return {...output,stdout:stream(output.stdout),stderr:stream(output.stderr),error:output.error?sanitize(output.error,secrets):output.error};
}
