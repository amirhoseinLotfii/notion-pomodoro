import type { WorkerEnv } from "./types.js";

const GOOGLE_TOKEN_ENDPOINT = "https://oauth2.googleapis.com/token";

export class GoogleUpstreamError extends Error {
  readonly outcome: "rejected" | "unknown";

  constructor(outcome: "rejected" | "unknown") {
    super("Google OAuth token exchange failed");
    this.name = "GoogleUpstreamError";
    this.outcome = outcome;
  }
}

export interface GoogleTokens {
  idToken: string;
  refreshToken?: string;
}

function tokenString(value: unknown): string | undefined {
  return typeof value === "string" && value.length > 0 && value.length <= 8192 ? value : undefined;
}

async function postGoogleToken(fields: Record<string, string>, env: WorkerEnv): Promise<GoogleTokens> {
  const body = new URLSearchParams({
    client_id: env.GOOGLE_OAUTH_CLIENT_ID,
    client_secret: env.GOOGLE_OAUTH_CLIENT_SECRET,
    ...fields,
  });

  let response: Response;
  try {
    response = await fetch(GOOGLE_TOKEN_ENDPOINT, {
      method: "POST",
      headers: { "Content-Type": "application/x-www-form-urlencoded", Accept: "application/json" },
      body,
      redirect: "manual",
      signal: AbortSignal.timeout(15_000),
    });
  } catch {
    throw new GoogleUpstreamError("unknown");
  }

  if (!response.ok) {
    throw new GoogleUpstreamError(response.status >= 500 ? "unknown" : "rejected");
  }

  let value: unknown;
  try {
    value = await response.json();
  } catch {
    throw new GoogleUpstreamError("unknown");
  }
  if (typeof value !== "object" || value === null || Array.isArray(value)) {
    throw new GoogleUpstreamError("unknown");
  }

  const payload = value as Record<string, unknown>;
  const idToken = tokenString(payload.id_token);
  const refreshToken = tokenString(payload.refresh_token);
  if (!idToken) throw new GoogleUpstreamError("unknown");
  return { idToken, ...(refreshToken ? { refreshToken } : {}) };
}

export async function exchangeGoogleAuthorizationCode(
  code: string,
  codeVerifier: string,
  redirectUri: string,
  env: WorkerEnv,
): Promise<GoogleTokens> {
  return postGoogleToken({
    code,
    code_verifier: codeVerifier,
    grant_type: "authorization_code",
    redirect_uri: redirectUri,
  }, env);
}

export async function refreshGoogleIdToken(refreshToken: string, env: WorkerEnv): Promise<GoogleTokens> {
  return postGoogleToken({
    refresh_token: refreshToken,
    grant_type: "refresh_token",
  }, env);
}
