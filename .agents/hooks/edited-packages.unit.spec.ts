import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { dirname, join } from 'node:path';
import { after, describe, it } from 'node:test';
import { editedFiles, editedPackages, packageOf } from './edited-packages.ts';
import { createRepository, removeRepositories } from './fake-repository.ts';

after(removeRepositories);

describe('edited files', () => {
  for (const key of ['file_path', 'notebook_path', 'filePath']) {
    it(`reads ${key} relative to the tool working directory`, () => {
      assert.deepEqual(editedFiles({ [key]: 'Core/App.cs' }, '/repository'), ['/repository/Core/App.cs']);
    });
  }
  it('reads added, updated, moved and deleted files from Codex and OpenCode patches', () => {
    const patch = ['*** Begin Patch', '*** Add File: Core/Added.cs', '*** Update File: Core/App.cs', '*** Move to: Core/Moved.cs', '*** Delete File: Core/Deleted.cs', '*** End Patch'].join('\n');
    const expected = ['Added', 'App', 'Moved', 'Deleted'].map((name) => `/repository/Core/${name}.cs`);
    assert.deepEqual(editedFiles({ command: patch }, '/repository'), expected);
    assert.deepEqual(editedFiles({ patchText: patch }, '/repository'), expected);
  });
  for (const input of [undefined, null, 'text', {}, { file_path: 42 }]) {
    it(`ignores input without a file: ${JSON.stringify(input)}`, () => {
      assert.deepEqual(editedFiles(input, '/repository'), []);
    });
  }
});

describe('project of an edited file', () => {
  it('finds C# and F# projects, including shared Core projects at the root', async () => {
    const root = await createRepository({ 'Core/Core.csproj': 0, 'Sample/Shop/Shop.fsproj': 0 });
    assert.equal(packageOf(join(root, 'Core/Aggregates/New.cs'), root), 'Core/Core.csproj');
    assert.equal(packageOf(join(root, 'Sample/Shop/Domain.fs'), root), 'Sample/Shop/Shop.fsproj');
    assert.equal(packageOf(join(root, 'Sample/Shop/appsettings.json'), root), 'Sample/Shop/Shop.fsproj');
  });
  it('uses the edited project or solution explicitly when several solutions share a folder', async () => {
    const root = await createRepository({ 'Sample/Shop/Shop.csproj': 0, 'Sample/First.slnx': 0, 'Sample/Second.slnx': 0 });
    assert.equal(packageOf(join(root, 'Sample/Shop/Shop.csproj'), root), 'Sample/Shop/Shop.csproj');
    assert.equal(packageOf(join(root, 'Sample/Second.slnx'), root), 'Sample/Second.slnx');
    assert.equal(packageOf(join(root, 'Sample/Shop/App.cs'), root), 'Sample/Shop/Shop.csproj');
  });
  it('checks the root solution for shared settings, deleted projects and ambiguous projects', async () => {
    const root = await createRepository({ 'EventSourcing.NetCore.slnx': 0, 'Core/First.csproj': 0, 'Core/Second.csproj': 0 });
    for (const file of ['Directory.Build.props', 'Directory.Packages.props', 'Core.Build.props', 'global.json', 'NuGet.Config', '.editorconfig', 'Sample/Directory.Build.props', 'Core/App.cs', 'Removed/Removed.csproj']) {
      assert.equal(packageOf(join(root, file), root), 'EventSourcing.NetCore.slnx', file);
    }
  });
  it('does not let a parent project hide an ambiguous folder', async () => {
    const root = await createRepository({ 'EventSourcing.NetCore.slnx': 0, 'Parent/Parent.csproj': 0, 'Parent/Child/First.csproj': 0, 'Parent/Child/Second.csproj': 0 });
    assert.equal(packageOf(join(root, 'Parent/Child/App.cs'), root), 'EventSourcing.NetCore.slnx');
  });
  it('deduplicates a project edited through several paths in one patch', async () => {
    const root = await createRepository({ 'Core/Core.csproj': 0 });
    assert.deepEqual(editedPackages({ command: '*** Update File: Core/One.cs\n*** Add File: Core/Two.cs' }, root, root), ['Core/Core.csproj']);
  });
  it('ignores docs, agent configuration, build outputs and files outside the repository', async () => {
    const root = await createRepository({ 'EventSourcing.NetCore.slnx': 0, 'Core/Core.csproj': 0 });
    for (const file of ['README.md', 'Core/README.md', 'Core/docs/guide.md', '.agents/package.json', '.codex/hooks.json', '.claude/settings.json', '.opencode/package.json', '.config/dotnet-tools.json', 'Core/bin/Debug/App.cs', 'Core/obj/App.cs', '.git/config']) {
      await mkdir(dirname(join(root, file)), { recursive: true });
      assert.equal(packageOf(join(root, file), root), undefined, file);
    }
    assert.equal(packageOf(join(root, '../elsewhere/App.cs'), root), undefined);
  });
});
