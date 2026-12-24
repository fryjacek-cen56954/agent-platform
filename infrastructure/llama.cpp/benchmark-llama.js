#!/usr/bin/env node
// Starts llama-server with a GGUF model, measures speed via /completion, stops the server.
// Usage: node benchmark-llama.js <model.gguf> [ctx=4096] [nPredict=128] [port=8099]
const { spawn } = require('child_process');
const fs = require('fs');

const [model, ctx = '4096', nPredict = '128', port = '8099'] = process.argv.slice(2);
if (!model || !fs.existsSync(model)) {
  console.error('Usage: node benchmark-llama.js <model.gguf> [ctx] [nPredict] [port]');
  process.exit(1);
}

const base = `http://127.0.0.1:${port}`;
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

async function waitReady(proc, timeoutMs = 300000) {
  const start = Date.now();
  while (Date.now() - start < timeoutMs) {
    if (proc.exitCode !== null) throw new Error(`llama-server exited with code ${proc.exitCode}`);
    try {
      const r = await fetch(`${base}/health`);
      if (r.ok) return;
    } catch {}
    await sleep(1000);
  }
  throw new Error('Timed out waiting for llama-server');
}

async function main() {
  const proc = spawn(
    'llama-server',
    ['-m', model, '-ngl', '99', '-c', ctx, '-fa', 'on', '--port', port],
    { stdio: ['ignore', 'ignore', 'pipe'] },
  );
  let log = '';
  proc.stderr.on('data', (d) => (log += d));
  const stop = () => proc.kill('SIGTERM');
  process.on('SIGINT', () => { stop(); process.exit(130); });

  try {
    await waitReady(proc);
    const res = await fetch(`${base}/completion`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ prompt: 'Napiš krátký odstavec o Praze.', n_predict: Number(nPredict) }),
    });
    const { content, timings } = await res.json();
    console.log(content.slice(0, 200));
    console.log(`prompt:     ${timings.prompt_per_second.toFixed(1)} tok/s`);
    console.log(`generation: ${timings.predicted_per_second.toFixed(1)} tok/s`);
  } catch (e) {
    console.error(e.message);
    console.error(log.split('\n').slice(-15).join('\n'));
    process.exitCode = 1;
  } finally {
    stop();
  }
}

main();
