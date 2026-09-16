import fs from 'node:fs/promises';
import path from 'node:path';
import { createHash, randomUUID } from 'node:crypto';

export const clone = value => structuredClone(value);
export const digest = value => createHash('sha256').update(JSON.stringify(value)).digest('hex');
export function fail(code, message) { const error = new Error(message); error.code = code; throw error; }
export function safeId(value) {
  if (typeof value !== 'string' || !/^[A-Za-z0-9][A-Za-z0-9_-]{0,99}$/.test(value)) fail('INVALID_ID', 'Unsafe or missing identifier');
  return value;
}
export async function exists(file) { try { await fs.lstat(file); return true; } catch (e) { if (e.code === 'ENOENT') return false; throw e; } }
export async function syncDirectory(dir) { const h = await fs.open(dir, 'r'); try { await h.sync(); } finally { await h.close(); } }
export async function atomic(file, contents) {
  await fs.mkdir(path.dirname(file), { recursive: true });
  const temporary = `${file}.${randomUUID()}.tmp`;
  const h = await fs.open(temporary, 'wx', 0o600);
  try { await h.writeFile(contents); await h.sync(); } finally { await h.close(); }
  await fs.rename(temporary, file); await syncDirectory(path.dirname(file));
}
export async function publish(file, contents) {
  await fs.mkdir(path.dirname(file), { recursive: true });
  const temporary = `${file}.${randomUUID()}.tmp`;
  const h = await fs.open(temporary, 'wx', 0o600);
  try { await h.writeFile(contents); await h.sync(); } finally { await h.close(); }
  try { await fs.link(temporary, file); await syncDirectory(path.dirname(file)); }
  catch (e) { if (e.code !== 'EEXIST') throw e; if (await fs.readFile(file, 'utf8') !== contents) fail('ID_REUSE', `Conflicting immutable record: ${path.basename(file)}`); }
  finally { await fs.unlink(temporary); }
}
export async function contained(root, target) {
  const realRoot = await fs.realpath(root);
  root = path.resolve(root);
  const resolved = path.resolve(target);
  if (resolved === root || !resolved.startsWith(root + path.sep)) fail('PATH_SCOPE', 'Path must be beneath the configured root');
  let parent = resolved;
  while (!await exists(parent)) parent = path.dirname(parent);
  const real = await fs.realpath(parent);
  if (real !== realRoot && !real.startsWith(realRoot + path.sep)) fail('PATH_SCOPE', 'Symlink escapes configured root');
  return resolved;
}

export class Journal {
  constructor(root, fault) { this.root = root; this.file = path.join(root, 'journal/events.jsonl'); this.fault = fault; this.seq = 0; this.hash = ''; }
  async load() {
    if (!await exists(this.file)) return null;
    const bytes = await fs.readFile(this.file); let end = bytes.lastIndexOf(10) + 1;
    if (end < bytes.length) {
      await atomic(path.join(this.root, 'journal', `torn-${randomUUID()}.bin`), bytes.subarray(end));
      const h = await fs.open(this.file, 'r+'); try { await h.truncate(end); await h.sync(); } finally { await h.close(); }
    }
    let state = null;
    for (const line of bytes.subarray(0, end).toString('utf8').split('\n').filter(Boolean)) {
      let event; try { event = JSON.parse(line); } catch { fail('JOURNAL_CORRUPT', 'Invalid complete journal record'); }
      const { hash, ...body } = event;
      if (body.seq !== this.seq + 1 || body.prev !== this.hash || digest(body) !== hash || !body.state || body.state.seq !== body.seq) fail('JOURNAL_CORRUPT', 'Journal chain/state invalid');
      this.seq = body.seq; this.hash = hash; state = body.state;
    }
    return state;
  }
  async append(state, detail) {
    const body = { seq: this.seq + 1, prev: this.hash, detail, state: { ...state, seq: this.seq + 1 } };
    const hash = digest(body);
    await fs.mkdir(path.dirname(this.file), { recursive: true });
    const h = await fs.open(this.file, 'a', 0o600);
    try {
      await h.writeFile(JSON.stringify({ ...body, hash }) + '\n');
      await this.fault('journal.append', detail);
      await h.sync();
      await this.fault('journal.flush', detail);
    } finally { await h.close(); }
    await syncDirectory(path.dirname(this.file));
    this.seq = body.seq; this.hash = hash; return body.state;
  }
}
