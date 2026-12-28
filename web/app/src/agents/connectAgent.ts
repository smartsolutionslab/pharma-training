import { HttpAgent, randomUUID } from '@ag-ui/client';
import { ApiError } from '@/api/baseApi';
import { accessToken } from '@/auth/accessToken';

/**
 * A conversation with one of the host's agents over AG-UI: each run posts the whole conversation to
 * /api/agents/{name}, like every other call through /api, and reads the answer as it streams back. A refusal (a status
 * outside 2xx) rejects the run with an {@link ApiError}, as a generated call does, so the panel shows it by its code.
 */
export function connectAgent(name: string) {
  return new HttpAgent({
    url: `/api/agents/${name}`,
    // The token is read for every run, as the API client reads it for every call: it may have been renewed meanwhile.
    fetch: async (url, init) => {
      const headers = new Headers(init.headers);
      const token = accessToken();
      if (token) {
        headers.set('Authorization', `Bearer ${token}`);
      }
      const response = await fetch(url, { ...init, headers });
      if (!response.ok) {
        throw new ApiError(response.status, await response.text());
      }
      return response;
    },
  });
}

/** Empties the conversation with the agent and gives it a new thread. */
export function startThread(agent: HttpAgent) {
  agent.threadId = randomUUID();
  agent.setMessages([]);
}
