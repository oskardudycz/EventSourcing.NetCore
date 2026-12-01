import assert from 'node:assert/strict';
import { join } from 'node:path';
import { after, describe, it } from 'node:test';
import { checkRuns, createRepository, removeRepositories, runHook } from '../../.agents/hooks/fake-repository.ts';

const worker = join(import.meta.dirname, 'fixtures/run-plugin.ts');
const edit = (file: string, sessionID = 'session-1') => ({ tool: 'edit', sessionID, args: { filePath: file } });
const runPlugin = async (root: string, actions: unknown[]) => {
  const result = await runHook(worker, { root, actions }, root);
  assert.equal(result.exitCode, 0, result.stderr);
  return JSON.parse(result.stdout);
};

describe('validate-change OpenCode plugin', { concurrency: true }, () => {
  after(removeRepositories);
  it('does nothing for read-only tools or documentation edits', async () => {
    const root = await createRepository({ 'Core/Core.csproj': 1 });
    const result = await runPlugin(root, [{ tool: 'read', args: { filePath: 'Core/App.cs' } }, edit('Core/README.md'), {}]);
    assert.deepEqual(await checkRuns(root), []);
    assert.deepEqual(result, { logs: [], toasts: [] });
  });
  it('formats and builds an edited project once, then clears the session', async () => {
    const root = await createRepository({ 'Core/Core.csproj': 0, 'Other/Other.csproj': 1 });
    const result = await runPlugin(root, [edit('Core/App.cs'), {}, {}]);
    assert.deepEqual(await checkRuns(root), ['format Core/Core.csproj', 'build Core/Core.csproj']);
    assert.deepEqual(result, { logs: [], toasts: [] });
  });
  it('checks both languages changed by an OpenCode patch', async () => {
    const root = await createRepository({ 'Core/Core.csproj': 0, 'Shop/Shop.fsproj': 0 });
    await runPlugin(root, [{ tool: 'apply_patch', args: { patchText: '*** Update File: Core/App.cs\n*** Add File: Shop/Domain.fs' } }, {}]);
    assert.deepEqual(await checkRuns(root), ['format Core/Core.csproj', 'build Core/Core.csproj', 'tool restore', 'fantomas Shop', 'build Shop/Shop.fsproj']);
  });
  it('reports a failed check and retries only failed projects on the next idle', async () => {
    const root = await createRepository({ 'Core/Core.csproj': 0, 'Other/Other.csproj': 1 });
    const result = await runPlugin(root, [edit('Core/App.cs'), edit('Other/App.cs'), {}, {}]);
    assert.deepEqual(await checkRuns(root), ['format Core/Core.csproj', 'build Core/Core.csproj', 'format Other/Other.csproj', 'build Other/Other.csproj', 'format Other/Other.csproj', 'build Other/Other.csproj']);
    assert.equal(result.toasts.length, 2);
    assert.equal(result.toasts[0].body.variant, 'error');
    assert.match(result.logs[0].body.message, /build Other\/Other.csproj output/);
  });
  it('does not start overlapping checks', async () => {
    const root = await createRepository({ 'Core/Core.csproj': 0 });
    await runPlugin(root, [edit('Core/App.cs'), { concurrent: true }]);
    assert.deepEqual(await checkRuns(root), ['format Core/Core.csproj', 'build Core/Core.csproj']);
  });
  it('keeps edits separate for each session', async () => {
    const root = await createRepository({ 'Core/Core.csproj': 0 });
    await runPlugin(root, [edit('Core/App.cs', 'session-a'), { sessionID: 'session-b' }]);
    assert.deepEqual(await checkRuns(root), []);
    await runPlugin(root, [edit('Core/App.cs', 'session-a'), { sessionID: 'session-a' }]);
    assert.deepEqual(await checkRuns(root), ['format Core/Core.csproj', 'build Core/Core.csproj']);
  });
});
