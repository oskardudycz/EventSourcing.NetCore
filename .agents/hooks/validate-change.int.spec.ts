import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { join } from 'node:path';
import { after, describe, it } from 'node:test';
import { checkRuns, createRepository, removeRepositories, runHook } from './fake-repository.ts';

const stopScript = join(import.meta.dirname, 'validate-change.ts');
const editScript = join(import.meta.dirname, 'record-edit.ts');
const stop = (root: string) => ({ cwd: root, session_id: 'session-1' });
const edit = async (root: string, file: string) => runHook(editScript, { ...stop(root), tool_input: { file_path: join(root, file) } }, root);
const check = (root: string, active = false) => runHook(stopScript, { ...stop(root), stop_hook_active: active }, root);

describe('validate-change hook', { concurrency: true }, () => {
  after(removeRepositories);
  it('does no work for a session without code edits', async () => {
    const root = await createRepository({ 'Core/Core.csproj': 1 });
    await edit(root, 'Core/README.md');
    assert.deepEqual(await check(root), { exitCode: 0, stdout: '', stderr: '' });
    assert.deepEqual(await checkRuns(root), []);
  });
  it('formats and builds only edited C# projects and clears a passing session', async () => {
    const root = await createRepository({ 'Core/Core.csproj': 0, 'Other/Other.csproj': 1 });
    await edit(root, 'Core/App.cs');
    await edit(root, 'Core/More.cs');
    assert.equal((await check(root)).exitCode, 0);
    assert.equal((await check(root)).exitCode, 0);
    assert.deepEqual(await checkRuns(root), ['format Core/Core.csproj', 'build Core/Core.csproj']);
  });
  it('restores and runs Fantomas before building an edited F# project', async () => {
    const root = await createRepository({ 'Sample/Shop/Shop.fsproj': 0 });
    await edit(root, 'Sample/Shop/Domain.fs');
    assert.equal((await check(root)).exitCode, 0);
    assert.deepEqual(await checkRuns(root), ['tool restore', 'fantomas Sample/Shop', 'build Sample/Shop/Shop.fsproj']);
  });
  it('formats both languages and builds the explicit root solution for shared settings', async () => {
    const root = await createRepository({ 'EventSourcing.NetCore.slnx': 0 });
    await edit(root, 'Directory.Packages.props');
    assert.equal((await check(root)).exitCode, 0);
    assert.deepEqual(await checkRuns(root), ['format EventSourcing.NetCore.slnx', 'tool restore', 'fantomas .', 'build EventSourcing.NetCore.slnx']);
  });
  it('retains only failed projects and reports their build output with exit code 2', async () => {
    const root = await createRepository({ 'Core/Core.csproj': 0, 'Other/Other.csproj': 1 });
    await edit(root, 'Core/App.cs');
    await edit(root, 'Other/App.cs');
    const failed = await check(root);
    assert.equal(failed.exitCode, 2);
    assert.match(failed.stderr, /Check failed in Other\/Other.csproj/);
    assert.match(failed.stderr, /build Other\/Other.csproj output/);
    assert.equal(await readFile(join(root, '.agents/.cache/agent-check/session-1'), 'utf8'), 'Other/Other.csproj');
    assert.equal((await check(root)).exitCode, 2);
    assert.deepEqual(await checkRuns(root), ['format Core/Core.csproj', 'build Core/Core.csproj', 'format Other/Other.csproj', 'build Other/Other.csproj', 'format Other/Other.csproj', 'build Other/Other.csproj']);
  });
  for (const task of ['format', 'tool', 'fantomas']) {
    it(`does not build after ${task} fails`, async () => {
      const target = task === 'format' ? 'Core/Core.csproj' : 'Shop/Shop.fsproj';
      const root = await createRepository({ [target]: 1 }, task);
      await edit(root, target);
      assert.equal((await check(root)).exitCode, 2);
      const runs = await checkRuns(root);
      assert.equal(runs.some((run) => run.startsWith('build ')), false);
      assert.equal(runs.at(-1)?.startsWith(task), true);
    });
  }
  it('skips recursive stop hooks without losing pending work', async () => {
    const root = await createRepository({ 'Core/Core.csproj': 0 });
    await edit(root, 'Core/App.cs');
    assert.equal((await check(root, true)).exitCode, 0);
    assert.deepEqual(await checkRuns(root), []);
    assert.equal((await check(root)).exitCode, 0);
    assert.equal((await checkRuns(root)).length, 2);
  });
});
