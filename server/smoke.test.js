const test = require('node:test');
const assert = require('node:assert/strict');
const { spawn } = require('node:child_process');
const { WebSocket } = require('ws');
const path = require('node:path');

test('configuration and live updates', { timeout: 30000 }, async t => {
  const server = spawn(process.execPath, [path.join(__dirname, 'index.js')], {
    env: { ...process.env, PORT: '0' }, stdio: ['ignore', 'pipe', 'pipe']
  });
  t.after(() => server.kill());
  const port = await new Promise((resolve, reject) => {
    let output = '';
    server.stdout.on('data', chunk => {
      output += chunk;
      const match = output.match(/listening on 0\.0\.0\.0:(\d+)/);
      if (match) resolve(Number(match[1]));
    });
    server.once('error', reject);
    server.once('exit', code => reject(new Error('Server exited: ' + code)));
  });
  const response = await fetch('http://127.0.0.1:' + port + '/api/config');
  assert.equal(response.status, 200);
  const config = await response.json();
  assert.ok(config.buttons.length > 0);
  assert.equal(new Set(config.buttons.map(b => b.id)).size, config.buttons.length);
  const socket = new WebSocket('ws://127.0.0.1:' + port + '/ws');
  t.after(() => socket.close());
  const metrics = await new Promise((resolve, reject) => {
    socket.on('message', raw => {
      const message = JSON.parse(raw.toString());
      if (message.type === 'metrics') resolve(message.data);
    });
    socket.once('error', reject);
  });
  assert.equal(typeof metrics.cpu, 'number');
  assert.equal(typeof metrics.ramTotal, 'number');
});
