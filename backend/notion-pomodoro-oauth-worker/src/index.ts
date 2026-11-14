import { ApiError, jsonResponse } from "./http.js";
import { routeRequest, scheduledCleanup } from "./routes.js";
import type { WorkerEnv } from "./types.js";

export default {
  async fetch(request: Request, env: WorkerEnv): Promise<Response> {
    const requestId = crypto.randomUUID();
    try {
      return await routeRequest(request, env);
    } catch (error) {
      if (error instanceof ApiError) {
        const headers: Record<string, string> = {};
        if (error.retryAfterSeconds !== undefined)
          headers["Retry-After"] = String(error.retryAfterSeconds);
        return jsonResponse({
          code: error.code,
          message: error.code,
          requestId,
          retryable: error.retryable,
        }, error.status, headers);
      }
      return jsonResponse({
        code: "INTERNAL_ERROR",
        message: "INTERNAL_ERROR",
        requestId,
        retryable: false,
      }, 500);
    }
  },

  async scheduled(_controller: ScheduledController, env: WorkerEnv): Promise<void> {
    await scheduledCleanup(env);
  },
};
