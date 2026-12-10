import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { dirname, join } from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { decide } from './workshop-guard.mjs';

const hookScript = join(dirname(fileURLToPath(import.meta.url)), 'workshop-guard.mjs');

test('denies Aspire execute_resource_command via call_mcp_tool', () => {
  const result = decide({
    toolCall: {
      name: 'call_mcp_tool',
      args: { ServerName: 'ecommerce-workshop_aspire', ToolName: 'execute_resource_command', Arguments: {} },
    },
  });

  assert.equal(result.decision, 'deny');
});

test('denies Aspire execute_resource_command as a direct tool', () => {
  const result = decide({
    toolCall: {
      name: 'ecommerce-workshop_aspire_execute_resource_command',
      args: {},
    },
  });

  assert.equal(result.decision, 'deny');
});

test('allows read-only Aspire MCP tools', () => {
  const result = decide({
    toolCall: {
      name: 'call_mcp_tool',
      args: { ServerName: 'ecommerce-workshop_aspire', ToolName: 'list_resources', Arguments: {} },
    },
  });

  assert.deepEqual(result, {});
});

test('denies reading a workshop SOLUTION.md file', () => {
  const result = decide({
    toolCall: {
      name: 'read_file',
      args: { Path: '/repo/Sample/ECommerce/workshop/e02_integration/SOLUTION.md' },
    },
  });

  assert.equal(result.decision, 'deny');
});

test('denies reading an incident SOLUTION.md file on Windows paths', () => {
  const result = decide({
    toolCall: {
      name: 'read_file',
      args: { Path: 'C:\\repo\\Sample\\ECommerce\\workshop\\e10_incidents\\incident-01\\SOLUTION.md' },
    },
  });

  assert.equal(result.decision, 'deny');
});

test('denies reading ECommerce.Workshop/Scenarios.cs', () => {
  const result = decide({
    toolCall: {
      name: 'read_file',
      args: { Path: '/repo/Sample/ECommerce/ECommerce.Workshop/Scenarios.cs' },
    },
  });

  assert.equal(result.decision, 'deny');
});

test('denies shell commands referencing restricted files', () => {
  const result = decide({
    toolCall: {
      name: 'run_command',
      args: { CommandLine: 'cat workshop/e02_integration/SOLUTION.md' },
    },
  });

  assert.equal(result.decision, 'deny');
});

test('allows reading workshop exercise READMEs', () => {
  const result = decide({
    toolCall: {
      name: 'read_file',
      args: { Path: '/repo/Sample/ECommerce/workshop/e02_integration/README.md' },
    },
  });

  assert.deepEqual(result, {});
});

test('reads PreToolUse payload from stdin and writes JSON decision to stdout', () => {
  const output = execFileSync(process.execPath, [hookScript], {
    input: JSON.stringify({
      toolCall: {
        name: 'call_mcp_tool',
        args: { ServerName: 'aspire', ToolName: 'execute_resource_command', Arguments: {} },
      },
    }),
    encoding: 'utf8',
  });

  assert.equal(JSON.parse(output).decision, 'deny');
});
