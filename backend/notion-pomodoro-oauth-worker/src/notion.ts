import type { NotionCredentials, WorkerEnv } from "./types.js";

const NOTION_TOKEN_URL = "https://api.notion.com/v1/oauth/token";
const NOTION_REVOKE_URL = "https://api.notion.com/v1/oauth/revoke";

export class NotionUpstreamError extends Error {
  constructor(readonly outcome: "rejected" | "unknown") {
    super("Notion upstream request failed");
    this.name = "NotionUpstreamError";
  }
}

function basicAuthorization(env: WorkerEnv): string {
  return `Basic ${btoa(`${env.NOTION_CLIENT_ID}:${env.NOTION_CLIENT_SECRET}`)}`;
}

async function postToken(body: Record<string, string>, env: WorkerEnv): Promise<Record<string, unknown>> {
  let response: Response;
  try {
    response = await fetch(NOTION_TOKEN_URL, {
      method: "POST",
      headers: {
        Authorization: basicAuthorization(env),
        "Content-Type": "application/json",
        "Notion-Version": env.NOTION_API_VERSION,
        Accept: "application/json",
      },
      body: JSON.stringify(body),
      signal: AbortSignal.timeout(15_000),
    });
  } catch {
    throw new NotionUpstreamError("unknown");
  }

  if (!response.ok) {
    throw new NotionUpstreamError(response.status >= 500 ? "unknown" : "rejected");
  }
  try {
    const value: unknown = await response.json();
    if (typeof value !== "object" || value === null || Array.isArray(value)) throw new Error();
    return value as Record<string, unknown>;
  } catch {
    throw new NotionUpstreamError("unknown");
  }
}

function tokenString(value: unknown): string | undefined {
  return typeof value === "string" && value.length > 0 && value.length <= 8192 ? value : undefined;
}

function metadataString(value: unknown, maximumLength = 512): string | undefined {
  return typeof value === "string" && value.length > 0 && value.length <= maximumLength ? value : undefined;
}

export async function exchangeAuthorizationCode(code: string, env: WorkerEnv): Promise<NotionCredentials> {
  const value = await postToken({
    grant_type: "authorization_code",
    code,
    redirect_uri: env.NOTION_REDIRECT_URI,
  }, env);
  const accessToken = tokenString(value.access_token);
  const refreshToken = tokenString(value.refresh_token);
  const workspaceId = metadataString(value.workspace_id);
  const workspaceName = metadataString(value.workspace_name) ?? "Notion workspace";
  const botId = metadataString(value.bot_id);
  if (!accessToken || !refreshToken || !workspaceId || !botId) throw new NotionUpstreamError("unknown");
  return { accessToken, refreshToken, workspaceId, workspaceName, botId };
}

export async function refreshNotionCredentials(
  refreshToken: string,
  prior: Pick<NotionCredentials, "workspaceId" | "workspaceName" | "botId">,
  env: WorkerEnv,
): Promise<NotionCredentials> {
  const value = await postToken({ grant_type: "refresh_token", refresh_token: refreshToken }, env);
  const accessToken = tokenString(value.access_token);
  const nextRefreshToken = tokenString(value.refresh_token);
  if (!accessToken || !nextRefreshToken) throw new NotionUpstreamError("unknown");
  return {
    accessToken,
    refreshToken: nextRefreshToken,
    workspaceId: metadataString(value.workspace_id) ?? prior.workspaceId,
    workspaceName: metadataString(value.workspace_name) ?? prior.workspaceName,
    botId: metadataString(value.bot_id) ?? prior.botId,
  };
}

export async function revokeNotionAccessToken(accessToken: string, env: WorkerEnv): Promise<void> {
  let response: Response;
  try {
    response = await fetch(NOTION_REVOKE_URL, {
      method: "POST",
      headers: {
        Authorization: basicAuthorization(env),
        "Content-Type": "application/json",
        "Notion-Version": env.NOTION_API_VERSION,
        Accept: "application/json",
      },
      body: JSON.stringify({ token: accessToken }),
      signal: AbortSignal.timeout(15_000),
    });
  } catch {
    throw new NotionUpstreamError("unknown");
  }
  if (!response.ok) throw new NotionUpstreamError(response.status >= 500 ? "unknown" : "rejected");
}
