export const allServers = ['grafana', 'postgres', 'kafbat', 'rabbitmq'];

type McpConfig = { mcpServers: Record<string, unknown> };

export function mcpConfigFor(config: McpConfig, servers: string[]): McpConfig {
  return {
    ...config,
    mcpServers: Object.fromEntries(
      Object.entries(config.mcpServers).filter(([name]) => servers.includes(name)),
    ),
  };
}

export function factsToCheckOf(solution: string): string {
  const start = solution.indexOf('## Asking the agent');
  if (start < 0) return '';

  const end = solution.indexOf('\n## ', start + 1);
  return solution
    .slice(start, end < 0 ? undefined : end)
    .split('\n')
    .filter((line) => !/^\[[^\]]+\]: /.test(line))
    .join('\n')
    .trim();
}

export function questionsOf(readme: string, customerId?: string): string[] {
  const start = readme.indexOf('## Ask the agent');
  if (start < 0) return [];

  const end = readme.indexOf('\n## ', start + 1);
  const section = readme.slice(start, end < 0 ? undefined : end);
  const questions: string[] = [];
  let current: string[] = [];

  for (const line of section.split('\n')) {
    if (line.startsWith('>')) {
      current.push(line.replace(/^>\s?/, ''));
    } else if (current.length > 0) {
      questions.push(current.join(' ').trim());
      current = [];
    }
  }
  if (current.length > 0) questions.push(current.join(' ').trim());

  return questions.map((question) => withCustomer(question, customerId));
}

function withCustomer(question: string, customerId?: string) {
  if (customerId === undefined) return question;

  const replaced = question.replaceAll('<customer id>', customerId);
  return replaced === question ? `${question} My customer id is ${customerId}.` : replaced;
}

export function claudeArgs(question: string, mcpConfig: string, servers: string[], session?: string) {
  return [
    '-p',
    question,
    ...(session ? ['--resume', session] : []),
    '--setting-sources',
    'project',
    '--mcp-config',
    mcpConfig,
    '--strict-mcp-config',
    '--output-format',
    'stream-json',
    '--verbose',
    '--max-budget-usd',
    '2',
    '--allowedTools',
    ...servers.map((server) => `mcp__${server}`),
    'Read',
    'Grep',
    'Glob',
  ];
}

export function codexArgs(question: string, answer: string, servers: string[], thread?: string) {
  const disabled = allServers
    .filter((server) => !servers.includes(server))
    .flatMap((server) => ['-c', `mcp_servers.${server}.enabled=false`]);

  return [
    'exec',
    ...(thread ? ['resume', thread] : []),
    ...disabled,
    '-c',
    'permissions.workshop.extends=":read-only"',
    '--trust',
    '--skip-git-repo-check',
    '--json',
    '-o',
    answer,
    question,
  ];
}

export function attendeePrompt(exercise: string, bus: string) {
  return [
    `You are an attendee of the workshop "Light and dark side of event-driven architecture", working alone.`,
    `The workshop is already running on ${bus} with this exercise's scenario.`,
    `Read only workshop/README.md, workshop/${exercise}/README.md and the pages they link, except SOLUTION.md.`,
    `Don't read any other file in this folder: no code, no tests, no AGENTS.md.`,
    `Do the exercise's tasks as an attendee would.`,
    `You have no browser: use curl for the shop, the sandbox pages, the Developer tools page and the browser tools' HTTP APIs`,
    `(Grafana at localhost:3000, pgweb at localhost:8081, Kafbat UI at localhost:8090, RabbitMQ management at localhost:15672 with guest/guest,`,
    `EventCatalog at localhost:3001, each module's Scalar API reference and AsyncAPI document on localhost:8080),`,
    `and the MCP servers for the "Ask the agent" part.`,
    `For each task, report: what you found and the evidence (request and answer, query and rows);`,
    `where the README gave the answer away instead of letting you discover it; where it left you guessing;`,
    `which concept you needed that it doesn't explain; which link is broken or points at the wrong line.`,
    `Only after all tasks, read workshop/${exercise}/SOLUTION.md and say where your answers differ from it and why.`,
    `End with a list of concrete changes to the exercise README.`,
  ].join(' ');
}

export function firstId(jsonl: string, key: string): string | undefined {
  for (const line of jsonl.split('\n')) {
    const entry = parsed(line);
    if (entry && typeof entry[key] === 'string') return entry[key] as string;
  }
  return undefined;
}

export type Steps = {
  calls: string[];
  errors: number;
  answer?: string;
  turns?: number;
  durationMs?: number;
  costUsd?: number;
};

export function stepsOf(jsonl: string): Steps {
  const steps: Steps = { calls: [], errors: 0 };

  for (const line of jsonl.split('\n')) {
    const entry = parsed(line);
    if (!entry) continue;

    if (entry.type === 'item.completed') codexStep(entry.item as Record<string, unknown>, steps);
    else if (entry.type === 'assistant') claudeCalls(entry, steps);
    else if (entry.type === 'user') claudeErrors(entry, steps);
    else if (entry.type === 'result') {
      steps.answer = entry.result as string;
      steps.turns = entry.num_turns as number;
      steps.durationMs = entry.duration_ms as number;
      steps.costUsd = entry.total_cost_usd as number;
    }
  }
  return steps;
}

function codexStep(item: Record<string, unknown> | undefined, steps: Steps) {
  if (!item) return;

  if (item.type === 'mcp_tool_call') {
    const failed = Boolean(item.error);
    if (failed) steps.errors++;
    steps.calls.push(
      `${item.server}.${item.tool} ${shortened(JSON.stringify(item.arguments))}${failed ? ' -> ERROR' : ''}`,
    );
  } else if (item.type === 'command_execution') {
    steps.calls.push(`shell: ${shortened(String(item.command ?? ''))}`);
  } else if (item.type === 'agent_message') {
    steps.answer = item.text as string;
  }
}

function claudeCalls(entry: Record<string, unknown>, steps: Steps) {
  for (const content of contentOf(entry)) {
    if (content.type === 'tool_use')
      steps.calls.push(`${content.name} ${shortened(JSON.stringify(content.input))}`);
  }
}

function claudeErrors(entry: Record<string, unknown>, steps: Steps) {
  for (const content of contentOf(entry)) {
    if (content.type === 'tool_result' && content.is_error) {
      steps.errors++;
      steps.calls.push(`   -> ERROR ${shortened(JSON.stringify(content.content))}`);
    }
  }
}

function contentOf(entry: Record<string, unknown>): Record<string, unknown>[] {
  const message = entry.message as { content?: unknown } | undefined;
  return Array.isArray(message?.content) ? (message.content as Record<string, unknown>[]) : [];
}

function shortened(text: string) {
  return text.length > 160 ? `${text.slice(0, 160)}…` : text;
}

function parsed(line: string): Record<string, unknown> | undefined {
  try {
    const value: unknown = JSON.parse(line);
    return typeof value === 'object' && value !== null ? (value as Record<string, unknown>) : undefined;
  } catch {
    return undefined;
  }
}
