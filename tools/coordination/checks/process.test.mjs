import { test } from 'node:test';
import assert from 'node:assert/strict';
import { killBestEffort } from '../process.mjs';

for (const code of ['EPERM', 'ESRCH', 'EINVAL']) {
  test(`group ${code} falls back to child kill without escaping cleanup`, () => {
    const calls = [], warnings = [];
    const child = { pid: 42, kill: signal => calls.push(signal) };
    assert.doesNotThrow(() => killBestEffort(child, {
      platform: 'darwin', signalGroup: (pid, signal) => {
        assert.equal(pid, -42); assert.equal(signal, 'SIGKILL');
        throw Object.assign(new Error('injected'), { code });
      }, warn: message => warnings.push(message),
    }));
    assert.deepEqual(calls, ['SIGKILL']);
    assert.equal(warnings.length, code === 'EINVAL' ? 1 : 0);
  });
}
test('fallback and diagnostic failures cannot escape an event handler', () => {
  assert.doesNotThrow(() => killBestEffort({ pid: 42, kill() { throw new Error('fallback'); } }, {
    platform: 'darwin', signalGroup() { throw new Error('group'); }, warn() { throw new Error('logger'); },
  }));
});
test('successful group signal needs no fallback; Windows uses child kill', () => {
  let groups = 0, children = 0;
  const child = { pid: 42, kill() { children++; } };
  const options = { platform: 'darwin', signalGroup() { groups++; } };
  killBestEffort(child, options);
  assert.equal(groups, 1); assert.equal(children, 0);
  killBestEffort(child, { ...options, platform: 'win32' });
  assert.equal(groups, 1); assert.equal(children, 1);
});
