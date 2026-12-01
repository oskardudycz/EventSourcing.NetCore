import assert from 'node:assert/strict';
import { readFile, writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { after, describe, it } from 'node:test';
import { createRepository, removeRepositories, runHook } from './fake-repository.ts';
import { recordEdit } from './record-edit.ts';

const hook = join(import.meta.dirname, 'record-edit.ts');
const marker = (root: string) => join(root, '.agents/.cache/agent-check/session-1');
const edit = (root: string, file: string, cwd = root) => ({ cwd, session_id: 'session-1', tool_input: { file_path: join(root, file) } });
const recorded = async (root: string) => {
  try { return (await readFile(marker(root), 'utf8')).split('\n'); } catch { return undefined; }
};

describe('record-edit hook', { concurrency: true }, () => {
  after(removeRepositories);
  it('records each edited project once through the hook script', async () => {
    const root = await createRepository({ 'Core/Core.csproj': 0, 'Sample/Shop/Shop.csproj': 0 });
    assert.equal((await runHook(hook, edit(root, 'Core/App.cs'))).exitCode, 0);
    recordEdit(edit(root, 'Core/Other.cs'));
    recordEdit(edit(root, 'Sample/Shop/Cart.cs'));
    assert.deepEqual(await recorded(root), ['Core/Core.csproj', 'Sample/Shop/Shop.csproj']);
  });
  it('resolves patch paths relative to a session working in a project folder', async () => {
    const root = await createRepository({ 'Core/Core.csproj': 0, 'Sample/Shop/Shop.csproj': 0 });
    recordEdit({ cwd: join(root, 'Core'), session_id: 'session-1', tool_input: { command: '*** Update File: App.cs\n*** Add File: ../Sample/Shop/Cart.cs' } });
    assert.deepEqual(await recorded(root), ['Core/Core.csproj', 'Sample/Shop/Shop.csproj']);
  });
  it('does not record documentation or an invalid session id', async () => {
    const root = await createRepository({ 'EventSourcing.NetCore.slnx': 0 });
    recordEdit(edit(root, 'README.md'));
    recordEdit({ ...edit(root, 'Directory.Build.props'), session_id: '../escape' });
    assert.equal(await recorded(root), undefined);
  });
  it('does not block an edit when recording is unavailable', async () => {
    const root = await createRepository({ 'Core/Core.csproj': 0 });
    await writeFile(join(root, '.agents'), '');
    assert.doesNotThrow(() => recordEdit(edit(root, 'Core/App.cs')));
  });
});
