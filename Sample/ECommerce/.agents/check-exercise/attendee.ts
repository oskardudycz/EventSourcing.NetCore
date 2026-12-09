import { join } from 'node:path';
import { attendeePrompt } from './agents.ts';
import { outputFolder, run } from './run.ts';

const [exercise, bus = 'kafka'] = process.argv.slice(2);
if (!exercise) {
  console.error(`usage: node .agents/check-exercise/attendee.ts <exercise folder, such as e02_integration> [kafka|rabbitmq]
Claude Code plays an attendee who does the exercise with curl and the MCP servers, then compares with SOLUTION.md.
It takes about 10 minutes and stops at $5. The run goes to OUT, by default TestResults/agent-checks.`);
  process.exit(2);
}

const output = join(outputFolder(), `${exercise.replaceAll('/', '-')}.${bus}.attendee.jsonl`);
const code = await run(
  'claude',
  [
    '-p',
    attendeePrompt(exercise, bus),
    '--setting-sources',
    'project',
    '--mcp-config',
    '.mcp.json',
    '--strict-mcp-config',
    '--output-format',
    'stream-json',
    '--verbose',
    '--max-budget-usd',
    '5',
    '--allowedTools',
    'mcp__grafana',
    'mcp__postgres',
    'mcp__kafbat',
    'mcp__rabbitmq',
    'Read',
    'Grep',
    'Glob',
    'Bash(curl:*)',
  ],
  output,
  20,
);
console.log(`Exit ${code}. Read it with: node .agents/check-exercise/steps.ts ${output}`);
