import { spawn } from 'node:child_process';
import { createWriteStream, mkdirSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

export const sample = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..');

export function outputFolder() {
  const folder = resolve(process.env.OUT ?? join(sample, 'TestResults', 'agent-checks'));
  mkdirSync(folder, { recursive: true });
  return folder;
}

export function run(command: string, args: string[], output: string, timeoutMinutes: number) {
  return new Promise<number>((done) => {
    const child = spawn(command, args, { cwd: sample, stdio: ['ignore', 'pipe', 'pipe'] });
    child.stdout.pipe(createWriteStream(output));
    child.stderr.pipe(createWriteStream(output.replace(/\.jsonl$/, '.err')));

    const timer = setTimeout(() => child.kill('SIGTERM'), timeoutMinutes * 60_000);
    child.on('close', (code) => {
      clearTimeout(timer);
      done(code ?? 1);
    });
  });
}

export function option(args: string[], name: string): string | undefined {
  const index = args.indexOf(name);
  return index >= 0 ? args[index + 1] : undefined;
}

export function options(args: string[], name: string): string[] {
  return args.flatMap((arg, index) => (arg === name && args[index + 1] ? [args[index + 1]!] : []));
}
