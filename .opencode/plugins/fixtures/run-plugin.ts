import { readFileSync } from 'node:fs';
import type { PluginInput } from '@opencode-ai/plugin';
import { ValidateChangePlugin } from '../validate-change.ts';

const { root, actions } = JSON.parse(readFileSync(0, 'utf8'));
const toasts: unknown[] = [];
const logs: unknown[] = [];
const hooks = await ValidateChangePlugin({
  directory: root,
  worktree: root,
  client: {
    app: { log: async (value: unknown) => { logs.push(value); } },
    tui: { showToast: async (value: unknown) => { toasts.push(value); } },
  },
} as unknown as PluginInput);
const idle = (sessionID: string) => hooks.event!({ event: { type: 'session.status', properties: { sessionID, status: { type: 'idle' } } } });
for (const action of actions) {
  const sessionID = action.sessionID ?? 'session-1';
  if (action.tool) {
    await hooks['tool.execute.after']!({ tool: action.tool, sessionID, callID: 'call', args: action.args }, { title: '', output: '', metadata: {} });
  } else if (action.concurrent) {
    await Promise.all([idle(sessionID), idle(sessionID)]);
  } else {
    await idle(sessionID);
  }
}
console.log(JSON.stringify({ toasts, logs }));
