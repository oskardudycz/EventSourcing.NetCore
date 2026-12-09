import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import {
  attendeePrompt,
  claudeArgs,
  codexArgs,
  factsToCheckOf,
  firstId,
  mcpConfigFor,
  questionsOf,
  stepsOf,
} from './agents.ts';

const readme = `# Exercise 9: Something

## Ask the agent

Ask it, with your customer id:

> Which of my payment's events stayed inside?
> Name the class behind each.

Then ask:

> Why does the order \`<customer id>-1\` have two traces?

Compare its answers with what you found.

## Wrap up

> Not a question for the agent.
`;

const solution = `# Exercise 9: Something

## 1. A task

Not for the agent.

## Asking the agent

**Which events stayed inside.** The \`postgres\` server reads the stream.

Check its answer against these facts:

- Three events stayed inside.
- Two were published.

[tempo]: http://localhost:3000/explore?panes=%7B%7D

## Wrap up
`;

describe('facts to check the answers against', () => {
  it('reads the "Asking the agent" section of the solution, without its link definitions', () => {
    assert.equal(
      factsToCheckOf(solution),
      `## Asking the agent

**Which events stayed inside.** The \`postgres\` server reads the stream.

Check its answer against these facts:

- Three events stayed inside.
- Two were published.`,
    );
  });

  it('is empty for a solution without the section', () => {
    assert.equal(factsToCheckOf('# Exercise 9\n\n## 1. A task\n'), '');
  });
});

describe('questions of an exercise', () => {
  it('reads each block quote of the "Ask the agent" section as one question, word for word', () => {
    assert.deepEqual(questionsOf(readme), [
      "Which of my payment's events stayed inside? Name the class behind each.",
      'Why does the order `<customer id>-1` have two traces?',
    ]);
  });

  it('puts the customer id in place of the placeholder, or after a question that has none', () => {
    assert.deepEqual(questionsOf(readme, 'c-42'), [
      "Which of my payment's events stayed inside? Name the class behind each. My customer id is c-42.",
      'Why does the order `c-42-1` have two traces?',
    ]);
  });

  it('finds no questions in a README without an "Ask the agent" section', () => {
    assert.deepEqual(questionsOf('# Exercise\n\n> A quote.\n'), []);
  });
});

describe('agent configs', () => {
  it('keeps only the chosen MCP servers', () => {
    const config = { mcpServers: { grafana: { url: 'g' }, postgres: { url: 'p' }, kafbat: { url: 'k' } } };

    assert.deepEqual(mcpConfigFor(config, ['grafana', 'kafbat']), {
      mcpServers: { grafana: { url: 'g' }, kafbat: { url: 'k' } },
    });
  });

  it('runs Claude Code with only the project settings, the given MCP config and its servers allowed, and stops it at $2 a question', () => {
    assert.deepEqual(claudeArgs('Why?', 'run.mcp.json', ['grafana']), [
      '-p', 'Why?', '--setting-sources', 'project', '--mcp-config', 'run.mcp.json', '--strict-mcp-config',
      '--output-format', 'stream-json', '--verbose', '--max-budget-usd', '2', '--allowedTools', 'mcp__grafana', 'Read', 'Grep', 'Glob',
    ]);
  });

  it('resumes the Claude Code conversation for a follow-up question', () => {
    assert.deepEqual(claudeArgs('And then?', 'run.mcp.json', ['grafana'], 'session-1').slice(0, 4), [
      '-p', 'And then?', '--resume', 'session-1',
    ]);
  });

  it('runs Codex in the sample\'s permission profile made read-only, with the other servers turned off, and resumes its thread for a follow-up', () => {
    assert.deepEqual(codexArgs('Why?', 'q1.md', ['grafana', 'postgres']), [
      'exec', '-c', 'mcp_servers.kafbat.enabled=false', '-c', 'mcp_servers.rabbitmq.enabled=false',
      '-c', 'permissions.workshop.extends=":read-only"', '--trust', '--skip-git-repo-check', '--json', '-o', 'q1.md', 'Why?',
    ]);
    assert.deepEqual(codexArgs('And then?', 'q2.md', ['grafana', 'postgres', 'kafbat', 'rabbitmq'], 'thread-1'), [
      'exec', 'resume', 'thread-1', '-c', 'permissions.workshop.extends=":read-only"', '--trust', '--skip-git-repo-check',
      '--json', '-o', 'q2.md', 'And then?',
    ]);
  });

  it('tells the attendee which pages to read, that the solution comes last, and what to report', () => {
    const prompt = attendeePrompt('e02_integration', 'rabbitmq');

    assert.match(prompt, /running on rabbitmq/);
    assert.match(prompt, /workshop\/e02_integration\/README\.md/);
    assert.match(prompt, /Only after all tasks, read workshop\/e02_integration\/SOLUTION\.md/);
  });
});

describe('steps of a run', () => {
  it("lists Claude Code's tool calls and errors, and takes its answer and stats from the result", () => {
    const run = [
      JSON.stringify({ type: 'system', session_id: 'session-1' }),
      JSON.stringify({
        type: 'assistant',
        message: { content: [{ type: 'tool_use', name: 'mcp__postgres__execute_sql', input: { sql: 'select 1' } }] },
      }),
      JSON.stringify({
        type: 'user',
        message: { content: [{ type: 'tool_result', is_error: true, content: 'relation does not exist' }] },
      }),
      'not json',
      JSON.stringify({ type: 'result', result: 'Two events.', num_turns: 3, duration_ms: 1200, total_cost_usd: 0.42 }),
    ].join('\n');

    assert.deepEqual(stepsOf(run), {
      calls: ['mcp__postgres__execute_sql {"sql":"select 1"}', '   -> ERROR "relation does not exist"'],
      errors: 1,
      answer: 'Two events.',
      turns: 3,
      durationMs: 1200,
      costUsd: 0.42,
    });
    assert.equal(firstId(run, 'session_id'), 'session-1');
  });

  it("lists Codex's MCP calls and shell commands, and takes its last message as the answer", () => {
    const run = [
      JSON.stringify({ type: 'thread.started', thread_id: 'thread-1' }),
      JSON.stringify({
        type: 'item.completed',
        item: { type: 'mcp_tool_call', server: 'kafbat', tool: 'getTopicMessagesV2', arguments: { topic: 'payments-responses' } },
      }),
      JSON.stringify({
        type: 'item.completed',
        item: { type: 'mcp_tool_call', server: 'grafana', tool: 'search_tempo_traces', arguments: {}, error: 'timeout' },
      }),
      JSON.stringify({ type: 'item.completed', item: { type: 'command_execution', command: 'ls workshop' } }),
      JSON.stringify({ type: 'item.completed', item: { type: 'agent_message', text: 'On payments-responses.' } }),
    ].join('\n');

    assert.deepEqual(stepsOf(run), {
      calls: [
        'kafbat.getTopicMessagesV2 {"topic":"payments-responses"}',
        'grafana.search_tempo_traces {} -> ERROR',
        'shell: ls workshop',
      ],
      errors: 1,
      answer: 'On payments-responses.',
    });
    assert.equal(firstId(run, 'thread_id'), 'thread-1');
  });
});
