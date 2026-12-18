const express = require('express');
const http = require('http');
const { WebSocketServer, WebSocket } = require('ws');
const si = require('systeminformation');
const { execFile, spawn } = require('child_process');
const { promisify } = require('util');
const path = require('path');
const fs = require('fs');
const config = require('./config.json');

const run = promisify(execFile);
const app = express();
const httpServer = http.createServer(app);
const sockets = new WebSocketServer({ server: httpServer, path: '/ws' });
const buttons = new Map(config.buttons.map(button => [button.id, button]));
let audio = { micMuted: null, soundMuted: null, output: null };
let metrics = null;
let queue = Promise.resolve();
let refreshing = false;
let sampling = false;
let helperBuild;
let scriptUnavailable = false;

function broadcast(message) {
  const data = JSON.stringify(message);
  for (const socket of sockets.clients) {
    if (socket.readyState === WebSocket.OPEN) socket.send(data);
  }
}
async function powershell(script, args) {
  return run('powershell.exe', ['-NoProfile', '-NonInteractive', '-File', path.join(__dirname, script), ...args],
    { windowsHide: true, timeout: 20000 });
}
async function nativeAudio(operation, deviceName = '') {
  if (!helperBuild) {
    helperBuild = (async () => {
      const framework = path.join(process.env.WINDIR || 'C:\\Windows', 'Microsoft.NET');
      const compiler64 = path.join(framework, 'Framework64', 'v4.0.30319', 'csc.exe');
      const compiler = fs.existsSync(compiler64) ? compiler64 : path.join(framework, 'Framework', 'v4.0.30319', 'csc.exe');
      const exe = path.join(__dirname, `AudioControl-${process.pid}.exe`);
      await run(compiler, ['/nologo', '/target:exe', '/reference:System.Management.dll', '/out:' + exe,
        path.join(__dirname, 'AudioControl.cs'), path.join(__dirname, 'AudioMain.cs'),
        path.join(__dirname, 'HardwareMetrics.cs'), path.join(__dirname, 'AmdTemperature.cs')],
        { windowsHide: true, timeout: 30000 });
      return exe;
    })().catch(error => { helperBuild = null; throw error; });
  }
  const exe = await helperBuild;
  return run(exe, ['output', 'launch'].includes(operation) ? [operation, deviceName] : [operation],
    { windowsHide: true, timeout: 10000, encoding: 'utf8' });
}
async function audioCommand(operation, deviceName = '') {
  if (operation === 'state' || operation === 'mic' || scriptUnavailable) {
    return nativeAudio(operation, deviceName);
  }
  try {
    return await powershell('audio.ps1', ['-Operation', operation, ...(deviceName ? ['-DeviceName', deviceName] : [])]);
  } catch (error) {
    if (!/UnauthorizedAccess|PSSecurityException|running scripts is disabled/i.test(error.stderr || error.message)) throw error;
    scriptUnavailable = true;
    return nativeAudio(operation, deviceName);
  }
}
async function nir(command, fallback) {
  try {
    const local = path.join(__dirname, 'nircmd.exe');
    await run(fs.existsSync(local) ? local : 'nircmd.exe', command, { windowsHide: true, timeout: 10000 });
  } catch (error) {
    if (error.code !== 'ENOENT') throw error;
    await fallback();
  }
}
async function refreshAudio() {
  if (refreshing || process.platform !== 'win32') return;
  refreshing = true;
  try {
    const { stdout } = await audioCommand('state');
    const next = JSON.parse(stdout.trim());
    if (JSON.stringify(next) !== JSON.stringify(audio)) {
      audio = next;
      broadcast({ type: 'audio', data: audio });
    }
  } catch (error) {
    console.error('Audio state:', error.message);
  } finally { refreshing = false; }
}
async function sample() {
  if (sampling) return;
  sampling = true;
  try {
    const [load, memory, graphics, windows] = await Promise.all([
      si.currentLoad(), si.mem(),
      si.graphics().catch(() => ({ controllers: [] })),
      process.platform === 'win32'
        ? nativeAudio('metrics').then(result => JSON.parse(result.stdout.trim())).catch(() => ({}))
        : Promise.resolve({})
    ]);
    const gpu = graphics.controllers.find(c => Number.isFinite(c.utilizationGpu));
    metrics = {
      cpu: Math.round(load.currentLoad),
      gpu: windows.gpu != null ? Math.round(windows.gpu) : gpu ? Math.round(gpu.utilizationGpu) : null,
      ramUsed: +(memory.active / 1024 ** 3).toFixed(1),
      ramTotal: +(memory.total / 1024 ** 3).toFixed(1),
      temp: windows.temp != null ? Math.round(windows.temp) : null
    };
    broadcast({ type: 'metrics', data: metrics });
  } catch (error) { console.error('Monitoring:', error.message); }
  finally { sampling = false; }
}
async function execute(action, visited = new Set()) {
  console.log(new Date().toISOString(), 'Action', JSON.stringify(action));
  switch (action.type) {
    case 'volume': {
      if (!['up', 'down'].includes(action.direction)) throw new Error('Invalid volume direction');
      const up = action.direction === 'up';
      await nir(['changesysvolume', up ? '3000' : '-3000'], () => audioCommand(action.direction));
      break;
    }
    case 'toggle':
      if (action.target === 'mic') await audioCommand('mic');
      else if (action.target === 'sound') await nir(['mutesysvolume', '2'], () => audioCommand('sound'));
      else throw new Error('Invalid toggle target');
      break;
    case 'audioCycle': {
      const { stdout } = await audioCommand('state');
      const current = JSON.parse(stdout.trim()).output;
      const index = config.audioDevices.findIndex(name => name.toLowerCase() === current?.toLowerCase());
      await execute({ type: 'audioSet', deviceIndex: (index + 1) % config.audioDevices.length }, visited);
      break;
    }
    case 'audioSet': {
      const device = config.audioDevices[action.deviceIndex];
      if (!device) throw new Error('Unknown audio device');
      await nir(['setdefaultsounddevice', device], () => audioCommand('output', device));
      break;
    }
    case 'launch': {
      const uri = /^[a-z][a-z0-9+.-]*:\/\//i.test(action.command);
      if (uri) {
        await nativeAudio('launch', action.command);
        break;
      }
      await new Promise((resolve, reject) => {
        const child = spawn(action.command, action.args || [], { shell: true, detached: true, stdio: 'ignore', windowsHide: true });
        child.once('error', reject);
        child.once('spawn', () => { child.unref(); resolve(); });
      });
      break;
    }
    case 'macro':
      for (const step of action.steps) {
        if (step.ref) {
          if (visited.has(step.ref)) throw new Error('Recursive macro');
          const button = buttons.get(step.ref);
          if (!button) throw new Error('Unknown macro reference');
          await execute(button.action, new Set([...visited, step.ref]));
        } else await execute(step, visited);
      }
      break;
    default: throw new Error('Unknown action type');
  }
}

app.get('/api/config', (_req, res) => res.json(config));
app.post('/api/actions/:id', async (req, res) => {
  const button = buttons.get(req.params.id);
  if (!button) return res.status(404).json({ error: 'Unknown button' });
  const task = queue.then(async () => {
    if (process.platform !== 'win32') throw new Error('System controls require Windows');
    await execute(button.action, new Set([button.id]));
    await refreshAudio();
  });
  queue = task.catch(() => {});
  try { await task; res.json({ ok: true }); }
  catch (error) {
    console.error('Action failed:', error.message);
    res.status(500).json({ error: error.message });
  }
});
sockets.on('connection', socket => {
  socket.send(JSON.stringify({ type: 'audio', data: audio }));
  if (metrics) socket.send(JSON.stringify({ type: 'metrics', data: metrics }));
});
const port = Number(process.env.PORT || 3001);
httpServer.listen(port, '0.0.0.0', () => {
  console.log(`Stream Flow listening on 0.0.0.0:${httpServer.address().port}`);
  sample();
  refreshAudio();
  setInterval(sample, 2000);
  setInterval(refreshAudio, 2000);
});
