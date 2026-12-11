import test from 'node:test';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { mkdtemp, writeFile, readFile, readdir, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createInterface } from 'node:readline';

const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
test('stdio lifecycle and filesystem bridge preserve operation outcomes', { timeout: 20000 }, async () => {
  const folder = await mkdtemp(join(tmpdir(), 'probably-mcp-test-'));
  const child = spawn(process.execPath, [fileURLToPath(new URL('./server.mjs', import.meta.url))], {
    env: { ...process.env, PROBABLY_MCP_DIR: folder }, stdio: ['pipe', 'pipe', 'pipe']
  });
  let nextId = 0;
  const pending = new Map();
  const errors = [];
  child.stderr.on('data', data => errors.push(String(data)));
  createInterface({ input: child.stdout }).on('line', line => {
    const message = JSON.parse(line);
    pending.get(message.id)?.(message);
    pending.delete(message.id);
  });
  const send = (method, params) => {
    const id = ++nextId;
    const answer = new Promise(resolve => pending.set(id, resolve));
    child.stdin.write(JSON.stringify({ jsonrpc: '2.0', id, method, params }) + '\n');
    return answer;
  };
  const session = 'a'.repeat(32);
  const heartbeat = () => writeFile(join(folder, 'bridge.json'), JSON.stringify({ session, ready: true, updatedAt: Date.now() }));
  const waitRequest = async () => {
    for (let i = 0; i < 100; i++) {
      const files = (await readdir(folder)).filter(name => name.startsWith('request-'));
      if (files.length) return files[0];
      await sleep(20);
    }
    throw new Error('No bridge request was created');
  };
  try {
    assert.equal((await send('tools/list')).error.code, -32002);
    const init = await send('initialize', { protocolVersion: '2025-06-18', capabilities: {}, clientInfo: { name: 'test', version: '1' } });
    assert.equal(init.result.protocolVersion, '2025-06-18');
    child.stdin.write(JSON.stringify({ jsonrpc: '2.0', method: 'notifications/initialized' }) + '\n');
    const listed = (await send('tools/list')).result.tools;
    assert.equal(listed.length, 18);
    assert.equal(listed.find(tool => tool.name === 'gameplay_state').annotations.readOnlyHint, true);
    assert.equal(listed.find(tool => tool.name === 'gameplay_action').annotations.readOnlyHint, false);
    assert.equal((await send('tools/call', { name: 'gameplay_action', arguments: { actionId: 'action-0' } })).error.code, -32602);
    assert.equal((await send('tools/call', { name: 'gameplay_action', arguments: { snapshotRef: 'read-first', actionId: '' } })).error.code, -32602);
    const batch = listed.find(tool => tool.name === 'batch_actions');
    assert.equal(batch.inputSchema.properties.steps.maxItems, 32);
    assert.equal(batch.annotations.readOnlyHint, false);
    const inspectStep = { tool: 'inspect_item', arguments: { itemRef: 'a' } };
    for (const steps of [[], Array(33).fill(inspectStep), [inspectStep, { tool: 'batch_actions', arguments: { steps: [inspectStep] } }],
      [inspectStep, { tool: 'use_item', arguments: { itemRef: 'a' } }],
      [{ ...inspectStep, extra: true }], [{ tool: 'shop_shutter', arguments: { action: 'open' } }]]) {
      assert.equal((await send('tools/call', { name: 'batch_actions', arguments: { steps } })).error.code, -32602);
    }
    assert.equal((await readdir(folder)).filter(name => name.startsWith('request-')).length, 0);
    assert.equal(listed.find(tool => tool.name === 'containers').annotations.readOnlyHint, true);
    assert.equal(listed.find(tool => tool.name === 'pour_liquid').annotations.readOnlyHint, false);
    for (const quantity of [0, -1, 1.5, '1', null, 2147483648]) {
      assert.equal((await send('tools/call', { name: 'move_item', arguments: { itemRef: 'item', storageRef: 'slot', quantity } })).error.code, -32602);
    }
    assert.equal((await send('tools/call', { name: 'pour_liquid', arguments: { itemRef: 'item' } })).error.code, -32602);
    assert.equal((await send('tools/call', { name: 'item_action', arguments: { itemRef: 'item', action: 'delete' } })).error.code, -32602);
    assert.equal((await send('tools/call', { name: 'inspect_item', arguments: { itemRef: 'item', extra: true } })).error.code, -32602);
    assert.equal((await send('tools/call', { name: 'schedule_supplier', arguments: {} })).error.code, -32602);
    assert.equal((await send('tools/call', { name: 'unknown', arguments: {} })).error.code, -32602);
    const unavailable = await send('tools/call', { name: 'game_state' });
    assert.equal(unavailable.result.isError, true);
    assert.match(unavailable.result.content[0].text, /unavailable/);
    await heartbeat();
    const result = send('tools/call', { name: 'schedule_supplier', arguments: { npcId: 'test.supplier', tierId: 'salt' } });
    const file = await waitRequest();
    const request = JSON.parse(await readFile(join(folder, file), 'utf8'));
    assert.equal(request.session, session);
    assert.equal(request.tool, 'schedule_supplier');
    assert.deepEqual(request.arguments, { npcId: 'test.supplier', tierId: 'salt' });
    assert.ok(request.expiresAt > Date.now());
    const concurrent = await send('tools/call', { name: 'game_state' });
    assert.equal(concurrent.result.isError, true);
    // A partial native response must be retried, never interpreted as a failure or new operation.
    const response = join(folder, file.replace('request-', 'response-'));
    await writeFile(response, '{');
    await sleep(150);
    await writeFile(response, JSON.stringify({ ok: true, data: { scheduled: true, dueDay: 2 } }));
    await rm(join(folder, file));
    const delivered = await result;
    assert.equal(delivered.result.isError, false);
    assert.equal(JSON.parse(delivered.result.content[0].text).data.scheduled, true);
    // New container operations retain typed quantities and opaque instance handles.
    for (const [name, args, data, ok] of [
      ['gameplay_state', {}, { snapshotRef: 'observed-1', state: { actions: [{ actionId: 'action-0', enabled: true }] } }, true],
      ['gameplay_action', { snapshotRef: 'observed-1', actionId: 'action-0' }, { invoked: true }, true],
      ['move_item', { itemRef: 'session-11', storageRef: 'session-4', quantity: 2 }, { moved: 2 }, true],
      ['pour_liquid', { itemRef: 'session-11', targetRef: 'session-12' }, { sourceVolumeChangeUl: -5000 }, true],
      ['machine_button', { itemRef: 'session-21', buttonRef: 'session-22' }, null, false],
      ['select_finisher_recipe', { itemRef: 'session-21', recipeId: 'caffeine_pill' }, { selectedRecipe: 'caffeine_pill' }, true],
      ['batch_actions', { steps: [inspectStep, inspectStep] }, { complete: true, completedSteps: 2, failedIndex: null }, true],
      ['batch_actions', { steps: [inspectStep, { tool: 'pour_liquid', arguments: { itemRef: 'a', targetRef: 'b' } }] },
        { complete: false, completedSteps: 1, failedIndex: 1, results: [{ index: 0, ok: true }, { index: 1, ok: false, error: 'target full' }] }, false]
    ]) {
      await heartbeat();
      const answer = send('tools/call', { name, arguments: args });
      const filename = await waitRequest();
      const payload = JSON.parse(await readFile(join(folder, filename), 'utf8'));
      assert.equal(payload.tool, name);
      assert.deepEqual(payload.arguments, args);
      await writeFile(join(folder, filename.replace('request-', 'response-')), JSON.stringify({ ok, data, ...(!ok && { error: 'Button is unavailable on this machine.' }) }));
      await rm(join(folder, filename));
      const reply = (await answer).result;
      assert.equal(reply.isError, !ok);
      assert.deepEqual(JSON.parse(reply.content[0].text).data, data);
    }
    await heartbeat();
    const timeout = send('tools/call', { name: 'shop_shutter', arguments: { action: 'open' } });
    await waitRequest();
    const timedOut = await timeout;
    assert.equal(timedOut.result.isError, true);
    assert.match(timedOut.result.content[0].text, /outcome is unknown/);
    assert.equal((await readdir(folder)).filter(name => name.startsWith('request-')).length, 1);
    assert.deepEqual(errors, []);
  } finally {
    child.kill();
    await new Promise(resolve => child.once('exit', resolve));
    await rm(folder, { recursive: true, force: true });
  }
});
