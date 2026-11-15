export interface WorkerEnv {
  OAUTH_DB: D1Database;
  AUTH_SESSION_LIMITER: { limit(options: { key: string }): Promise<{ success: boolean }> };
  OAUTH_ATTEMPT_LIMITER: { limit(options: { key: string }): Promise<{ success: boolean }> };
  OAUTH_CLAIM_LIMITER: { limit(options: { key: string }): Promise<{ success: boolean }> };
  NOTION_TOKEN_LIMITER: { limit(options: { key: string }): Promise<{ success: boolean }> };
  AUTH_SESSION_SIGNING_KEY: string;
  CONNECTION_HANDLE_SIGNING_KEY: string;
  HANDOFF_ENCRYPTION_KEY: string;
  NOTION_CLIENT_SECRET: string;
  NOTION_PUBLIC_CLIENT_ID?: string;
  NOTION_PUBLIC_CLIENT_SECRET?: string;
  APP_SESSION_ISSUER: string;
  APP_SESSION_AUDIENCE: string;
  GOOGLE_OAUTH_CLIENT_ID: string;
  GOOGLE_OAUTH_CLIENT_SECRET: string;
  NOTION_CLIENT_ID: string;
  NOTION_REDIRECT_URI: string;
  NOTION_API_VERSION: string;
}

export interface NotionCredentials {
  accessToken: string;
  refreshToken: string;
  workspaceId: string;
  workspaceName: string;
  botId: string;
  oauthClientId?: string;
}

export interface CredentialResponse extends NotionCredentials {
  connectionHandle: string;
}

export interface OAuthAttemptRow {
  attempt_id: string;
  google_sub: string;
  request_id: string;
  state_hash: string;
  verifier_hash: string;
  status: string;
  failure_code: string | null;
  attempt_expires_at: number;
  idempotency_expires_at: number;
  exchange_lease_id: string | null;
  exchange_lease_until: number | null;
  handoff_expires_at: number | null;
  encrypted_bundle: string | null;
  encryption_nonce: string | null;
  notion_client_id?: string | null;
}

export interface RefreshOperationRow {
  google_sub: string;
  request_id: string;
  refresh_token_hash: string;
  status: string;
  failure_code: string | null;
  lease_id: string | null;
  lease_until: number | null;
  result_expires_at: number | null;
  idempotency_expires_at: number;
  encrypted_result: string | null;
  encryption_nonce: string | null;
}
