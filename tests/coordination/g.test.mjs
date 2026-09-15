// Group G: bound with the implementation; catalogue docs/review/coordination-test-plan-01.md §G.
import { test } from 'node:test';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const dir = path.join(path.dirname(fileURLToPath(import.meta.url)), 'scenarios');
for (const f of fs.readdirSync(dir).filter((f) => /^G\d/.test(f) && f.endsWith('.json'))) {
  const s = JSON.parse(fs.readFileSync(path.join(dir, f), 'utf8'));
  test.todo(s.id + ' ' + s.title);
}
