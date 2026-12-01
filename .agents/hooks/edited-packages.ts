import { existsSync, readdirSync } from 'node:fs';
import { basename, dirname, extname, isAbsolute, join, relative, resolve, sep } from 'node:path';

const patchFileLine = /^\*\*\* (?:Add File|Update File|Delete File|Move to): (.+)$/gm;

const patchFiles = (patch: string) =>
  [...patch.matchAll(patchFileLine)].map((match) => match[1]!.trim());

export function editedFiles(toolInput: unknown, cwd: string) {
  if (typeof toolInput !== 'object' || toolInput === null) {
    return [];
  }

  const input = toolInput as Record<string, unknown>;
  const paths = [input.file_path, input.notebook_path, input.filePath].filter(
    (path) => typeof path === 'string',
  );
  const patches = [input.command, input.patchText].filter(
    (patch) => typeof patch === 'string',
  );

  return [...paths, ...patches.flatMap(patchFiles)].map((path) =>
    resolve(cwd, path),
  );
}

const ignoredFolders = ['bin', 'obj', 'build', '.git', '.agents', '.codex', '.claude', '.opencode', '.config', '.aws', 'node_modules'];
const buildExtensions = new Set(['.cs', '.fs', '.fsx', '.csproj', '.fsproj', '.sln', '.slnx', '.props', '.targets', '.json', '.config', '.resx', '.razor', '.cshtml', '.proto']);
const rootSolution = 'EventSourcing.NetCore.slnx';

export function packageOf(file: string, root: string) {
  const path = relative(root, file);
  const isIgnored = path.split(sep).some((folder) => ignoredFolders.includes(folder));

  if (path === '..' || path.startsWith(`..${sep}`) || isAbsolute(path) || isIgnored) {
    return undefined;
  }

  const extension = extname(path).toLowerCase();
  if (!buildExtensions.has(extension) && basename(path) !== '.editorconfig') {
    return undefined;
  }

  if (['.csproj', '.fsproj', '.sln', '.slnx'].includes(extension) && existsSync(file)) {
    return path;
  }

  if (!['.props', '.targets'].includes(extension) && basename(path) !== '.editorconfig' && path !== 'global.json' && path !== 'NuGet.Config' && path !== 'nuget.config') {
    for (let directory = dirname(path); ; directory = dirname(directory)) {
      const folder = join(root, directory);
      const projects = existsSync(folder)
        ? readdirSync(folder).filter((name) => /\.(cs|fs)proj$/.test(name))
        : [];

      if (projects.length === 1) {
        return join(directory, projects[0]!);
      }
      if (projects.length > 1 || directory === '.') {
        break;
      }
    }
  }

  return existsSync(join(root, rootSolution)) ? rootSolution : undefined;
}

export function editedPackages(toolInput: unknown, cwd: string, root: string) {
  return [
    ...new Set(
      editedFiles(toolInput, cwd).flatMap((file) => packageOf(file, root) ?? []),
    ),
  ];
}
