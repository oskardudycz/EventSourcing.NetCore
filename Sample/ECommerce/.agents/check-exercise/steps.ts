import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { factsToCheckOf, stepsOf } from './agents.ts';
import { option, sample } from './run.ts';

const args = process.argv.slice(2);
const exercise = option(args, '--exercise');
const files = args.filter((arg, index) => arg !== '--exercise' && args[index - 1] !== '--exercise');
if (files.length === 0) {
  console.error(`usage: node .agents/check-exercise/steps.ts <run .jsonl>... [--exercise <exercise folder>]
Lists every tool call an agent made (Claude Code stream-json or Codex --json), with errors, then its final answer.
A claim in the answer without a call behind it is a claim to question.
--exercise prints the facts from the exercise's SOLUTION.md to check the answers against.`);
  process.exit(2);
}

for (const file of files) {
  const steps = stepsOf(readFileSync(file, 'utf8'));
  const stats = steps.turns === undefined ? '' : ` (${steps.turns} turns, ${Math.round((steps.durationMs ?? 0) / 1000)} s, $${(steps.costUsd ?? 0).toFixed(2)})`;

  console.log(`== ${file}: ${steps.calls.length - steps.errors} calls, ${steps.errors} errors${stats}`);
  for (const call of steps.calls) console.log(` - ${call}`);
  console.log('== ANSWER');
  console.log(steps.answer ?? '(none)');
  console.log();
}

if (exercise) {
  const solution = join('workshop', exercise, 'SOLUTION.md');
  console.log(`== CHECK THE ANSWERS AGAINST ${solution}`);
  console.log(factsToCheckOf(readFileSync(join(sample, solution), 'utf8')) || '(no "Asking the agent" section)');
}
