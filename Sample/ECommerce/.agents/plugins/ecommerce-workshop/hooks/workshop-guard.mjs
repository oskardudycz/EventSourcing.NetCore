import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const restrictedFilePattern =
  /(?:^|[/'"\s=:])(?:workshop\/[^\s'"]*\/)?SOLUTION\.md(?:$|[\s'"#:,;)])|(?:^|[/'"\s=:])(?:ECommerce\.Workshop\/)?Scenarios\.cs(?:$|[\s'"#:,;)])/i;

function stringValuesOf(value) {
  if (typeof value === 'string') return [value];
  if (Array.isArray(value)) return value.flatMap(stringValuesOf);
  if (value && typeof value === 'object') return Object.values(value).flatMap(stringValuesOf);
  return [];
}

function isAspireResourceCommand(toolCall) {
  const name = typeof toolCall?.name === 'string' ? toolCall.name : '';
  if (name === 'execute_resource_command' || name.endsWith('_execute_resource_command'))
    return true;

  if (name === 'call_mcp_tool') {
    const args = toolCall?.args ?? {};
    const toolName = args.ToolName ?? args.toolName ?? '';
    return toolName === 'execute_resource_command';
  }

  return false;
}

function accessesRestrictedFile(toolCall) {
  return stringValuesOf(toolCall?.args).some((raw) =>
    restrictedFilePattern.test(raw.replaceAll('\\', '/')),
  );
}

export function decide(input) {
  const toolCall = input?.toolCall;
  if (!toolCall) return {};

  if (isAspireResourceCommand(toolCall)) {
    return {
      decision: 'deny',
      reason:
        "Aspire's execute_resource_command changes running resources and is disabled in workshop sessions.",
    };
  }

  if (accessesRestrictedFile(toolCall)) {
    return {
      decision: 'deny',
      reason:
        'Reading workshop SOLUTION.md files or ECommerce.Workshop/Scenarios.cs is disabled in workshop sessions. Start the session at the repository root to edit them.',
    };
  }

  return {};
}

const isMain =
  process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href;

if (isMain) {
  const raw = readFileSync(0, 'utf8').trim();
  const input = raw ? JSON.parse(raw) : {};
  process.stdout.write(`${JSON.stringify(decide(input))}\n`);
}
