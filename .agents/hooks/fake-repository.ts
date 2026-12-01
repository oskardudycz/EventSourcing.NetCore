import { execFile } from 'node:child_process';
import { chmod, mkdir, mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { delimiter, dirname, join } from 'node:path';
import { promisify } from 'node:util';

const execFileAsync = promisify(execFile);
const repositories: string[] = [];

export const createRepository = async (
  projects: Record<string, 0 | 1> = {},
  failingTask = 'build',
) => {
  const root = await mkdtemp(join(tmpdir(), 'agent-check-'));
  repositories.push(root);
  await execFileAsync('git', ['init', '--quiet'], { cwd: root });
  for (const project of Object.keys(projects)) {
    await mkdir(dirname(join(root, project)), { recursive: true });
    await writeFile(join(root, project), '<Project />');
  }
  await mkdir(join(root, 'fake-bin'));
  await writeFile(join(root, 'fake-bin/check.cjs'), [
    `const fs = require('node:fs');`,
    `const args = process.argv.slice(2);`,
    `fs.appendFileSync(${JSON.stringify(join(root, 'runs'))}, args.join(' ') + '\\n');`,
    `console.error(args.join(' ') + ' output');`,
    `const projects = ${JSON.stringify(projects)};`,
    `process.exit(args[0] === ${JSON.stringify(failingTask)} ? (projects[args[1]] ?? (Object.values(projects).some(Boolean) ? 1 : 0)) : 0);`,
  ].join('\n'));
  const wrapper = join(root, 'fake-bin/dotnet');
  await writeFile(wrapper, '#!/bin/sh\nexec node "$(dirname "$0")/check.cjs" "$@"\n');
  await chmod(wrapper, 0o755);
  return root;
};

export const checkRuns = async (root: string) => {
  try {
    return (await readFile(join(root, 'runs'), 'utf8')).split('\n').filter(Boolean);
  } catch {
    return [];
  }
};

export const removeRepositories = () => Promise.all(
  repositories.map((root) => rm(root, { recursive: true, force: true })),
);

export type HookRun = { exitCode: number; stdout: string; stderr: string };

export const runHook = (script: string, input: unknown, root?: string) =>
  new Promise<HookRun>((resolve) => {
    const child = execFile(process.execPath, [script], {
      env: root ? { ...process.env, PATH: [join(root, 'fake-bin'), process.env.PATH].join(delimiter) } : process.env,
    }, (error, stdout, stderr) => resolve({
      exitCode: typeof error?.code === 'number' ? error.code : error ? 1 : 0,
      stdout,
      stderr,
    }));
    child.stdin?.end(JSON.stringify(input));
  });
