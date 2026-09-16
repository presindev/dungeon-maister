// Cleanup must never throw into a timeout, stream or child-process event handler.
// A successful signal is not evidence that every descendant has exited.
export function killBestEffort(child, {
  platform = process.platform,
  signalGroup = (pid, signal) => process.kill(pid, signal),
  warn = message => process.stderr.write(`${message}\n`),
} = {}) {
  const report = error => {
    if (error?.code === 'ESRCH' || error?.code === 'EPERM') return;
    try { warn(`Coordinator process cleanup: ${error?.code ?? 'ERROR'}: ${error?.message ?? String(error)}`); } catch { /* Diagnostics cannot break cleanup. */ }
  };
  if (platform !== 'win32' && child.pid) {
    try { signalGroup(-child.pid, 'SIGKILL'); return; }
    catch (error) { report(error); }
  }
  try { child.kill('SIGKILL'); } catch (error) { report(error); }
}
