import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { allServers, claudeArgs, codexArgs, firstId, mcpConfigFor, questionsOf } from './agents.ts';
import { option, options, outputFolder, run, sample } from './run.ts';

const usage = `usage: node .agents/check-exercise/ask.ts <exercise folder, such as e02_integration or e10_incidents/incident-01>
  [--customer <customer id>] [--question <question>]... [--name <run name>]
Asks Claude Code and Codex the exercise's "Ask the agent" questions, word for word, one conversation each,
in Sample/ECommerce with only the shipped agent config. --question asks these instead.
AGENTS=claude or AGENTS=codex runs one of them. SERVERS="grafana kafbat" limits the MCP servers both get.
The runs go to OUT, by default TestResults/agent-checks.`;

const args = process.argv.slice(2);
const exercise = args[0];
if (!exercise || exercise.startsWith('--')) {
  console.error(usage);
  process.exit(2);
}

const customer = option(args, '--customer');
const given = options(args, '--question');
const questions = given.length > 0
  ? given
  : questionsOf(readFileSync(join(sample, 'workshop', exercise, 'README.md'), 'utf8'), customer);
if (questions.length === 0) {
  console.error(`No "Ask the agent" questions in workshop/${exercise}/README.md`);
  process.exit(2);
}

const name = option(args, '--name') ?? exercise.replaceAll('/', '-');
const servers = (process.env.SERVERS ?? allServers.join(' ')).split(/\s+/).filter(Boolean);
const agents = process.env.AGENTS ?? 'both';
const out = outputFolder();
const mcpConfig = join(out, `${name}.mcp.json`);
writeFileSync(mcpConfig, JSON.stringify(mcpConfigFor(JSON.parse(readFileSync(join(sample, '.mcp.json'), 'utf8')), servers)));

async function askClaude() {
  let session: string | undefined;
  for (const [index, question] of questions.entries()) {
    const output = join(out, `${name}.q${index + 1}.claude.jsonl`);
    await run('claude', claudeArgs(question, mcpConfig, servers, session), output, 20);
    session = firstId(readFileSync(output, 'utf8'), 'session_id');
  }
}

async function askCodex() {
  let thread: string | undefined;
  for (const [index, question] of questions.entries()) {
    const output = join(out, `${name}.q${index + 1}.codex.jsonl`);
    const answer = join(out, `${name}.q${index + 1}.codex.answer.md`);
    await run('codex', codexArgs(question, answer, servers, thread), output, 20);
    thread ??= firstId(readFileSync(output, 'utf8'), 'thread_id');
  }
}

questions.forEach((question, index) => console.log(`q${index + 1}: ${question}`));
await Promise.all([
  agents !== 'codex' ? askClaude() : undefined,
  agents !== 'claude' ? askCodex() : undefined,
]);
console.log(`The runs are in ${out}. List each agent's calls with: node .agents/check-exercise/steps.ts ${out}/${name}.q*.jsonl`);
