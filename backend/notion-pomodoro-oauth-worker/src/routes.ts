import {
  ApiError,
  callbackPage,
  emptyResponse,
  enforceRateLimit,
  isDigest,
  isUuid,
  jsonResponse,
  readJson,
  requiredString,
  unixMilliseconds,
} from "./http.js";
import {
  NotionUpstreamError,
  exchangeAuthorizationCode,
  preferredNotionOAuthClientId,
  refreshNotionCredentials,
  revokeNotionAccessToken,
} from "./notion.js";
import {
  GoogleUpstreamError,
  exchangeGoogleAuthorizationCode,
  refreshGoogleIdToken,
} from "./google.js";
import {
  createCredentialResponse,
  decryptJson,
  encryptJson,
  issueAppSession,
  requireAppSession,
  sha256Base64Url,
  verifyConnectionHandle,
  verifyGoogleIdToken,
} from "./security.js";
import type {
  CredentialResponse,
  NotionCredentials,
  OAuthAttemptRow,
  RefreshOperationRow,
  WorkerEnv,
} from "./types.js";

const ATTEMPT_TTL_MS = 15 * 60 * 1000;
const HANDOFF_TTL_MS = 10 * 60 * 1000;
const REFRESH_RESULT_TTL_MS = 5 * 60 * 1000;
const IDEMPOTENCY_TTL_MS = 24 * 60 * 60 * 1000;
const EXCHANGE_LEASE_MS = 30 * 1000;

async function run(statement: D1PreparedStatement): Promise<D1Result> {
  try {
    const result = await statement.run();
    if (!result.success) throw new Error("D1 operation failed");
    return result;
  } catch {
    throw new ApiError(503, "STORAGE_UNAVAILABLE", true);
  }
}

async function first<T>(statement: D1PreparedStatement): Promise<T | null> {
  try {
    return await statement.first<T>();
  } catch {
    throw new ApiError(503, "STORAGE_UNAVAILABLE", true);
  }
}

function requireDigest(value: unknown): string {
  const digest = requiredString(value, 64);
  if (!isDigest(digest)) throw new ApiError(400, "INVALID_REQUEST");
  return digest;
}

function requireRequestId(value: unknown): string {
  const requestId = requiredString(value, 64);
  if (!isUuid(requestId)) throw new ApiError(400, "INVALID_REQUEST");
  return requestId;
}

function attemptResponse(env: WorkerEnv, attempt: OAuthAttemptRow, created: boolean): Response {
  if (attempt.status === "PENDING" && attempt.attempt_expires_at <= unixMilliseconds()) {
    throw new ApiError(410, "ATTEMPT_EXPIRED");
  }
  if (attempt.status === "EXPIRED") throw new ApiError(410, "ATTEMPT_EXPIRED");
  if (attempt.status !== "PENDING") {
    return new Response(JSON.stringify({
      attemptId: attempt.attempt_id,
      status: attempt.status,
      expiresAt: new Date(attempt.handoff_expires_at ?? attempt.attempt_expires_at).toISOString(),
    }), {
      status: 200,
      headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store", "X-Content-Type-Options": "nosniff" },
    });
  }
  return new Response(JSON.stringify({
    attemptId: attempt.attempt_id,
    status: "PENDING",
    authorization: {
      endpoint: "https://api.notion.com/v1/oauth/authorize",
      clientId: attempt.notion_client_id ?? env.NOTION_CLIENT_ID,
      redirectUri: env.NOTION_REDIRECT_URI,
    },
    expiresAt: new Date(attempt.attempt_expires_at).toISOString(),
  }), {
    status: created ? 201 : 200,
    headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store", "X-Content-Type-Options": "nosniff" },
  });
}

async function createAppSessionResponse(
  idToken: string,
  env: WorkerEnv,
  googleRefreshToken?: string,
): Promise<Response> {
  const googleSub = await verifyGoogleIdToken(idToken, env);
  const session = await issueAppSession(googleSub, env);
  const response: Record<string, unknown> = {
    sessionToken: session.token,
    tokenType: "Bearer",
    expiresAt: session.expiresAt,
  };
  if (googleRefreshToken) response.googleRefreshToken = googleRefreshToken;
  return jsonResponse(response);
}

function requireGoogleOAuthConfiguration(env: WorkerEnv): void {
  if (!env.GOOGLE_OAUTH_CLIENT_ID || !env.GOOGLE_OAUTH_CLIENT_SECRET) {
    throw new ApiError(503, "GOOGLE_OAUTH_NOT_CONFIGURED");
  }
}

function requireGoogleCodeVerifier(value: unknown): string {
  const verifier = requiredString(value, 128);
  if (verifier.length < 43 || !/^[A-Za-z0-9._~-]+$/.test(verifier)) {
    throw new ApiError(400, "INVALID_REQUEST");
  }
  return verifier;
}

function requireGoogleLoopbackRedirectUri(value: unknown): string {
  const redirectUri = requiredString(value, 256);
  let parsed: URL;
  try {
    parsed = new URL(redirectUri);
  } catch {
    throw new ApiError(400, "INVALID_REQUEST");
  }
  const port = Number(parsed.port);
  if (parsed.protocol !== "http:" || parsed.hostname !== "127.0.0.1" ||
      !Number.isInteger(port) || port < 1 || port > 65535 || parsed.pathname !== "/" ||
      parsed.search || parsed.hash || parsed.username || parsed.password) {
    throw new ApiError(400, "INVALID_REQUEST");
  }
  return redirectUri;
}

async function enforceGoogleAuthRateLimit(request: Request, env: WorkerEnv): Promise<void> {
  const ip = request.headers.get("cf-connecting-ip") || "unknown";
  await enforceRateLimit(env.AUTH_SESSION_LIMITER, ip);
}

export async function createSession(request: Request, env: WorkerEnv): Promise<Response> {
  await enforceGoogleAuthRateLimit(request, env);
  const body = await readJson(request);
  const idToken = requiredString(body.googleIdToken, 12_000);
  return createAppSessionResponse(idToken, env);
}

export async function exchangeGoogleCode(request: Request, env: WorkerEnv): Promise<Response> {
  await enforceGoogleAuthRateLimit(request, env);
  requireGoogleOAuthConfiguration(env);
  const body = await readJson(request);
  const code = requiredString(body.code, 4096);
  const codeVerifier = requireGoogleCodeVerifier(body.codeVerifier);
  const redirectUri = requireGoogleLoopbackRedirectUri(body.redirectUri);

  try {
    const tokens = await exchangeGoogleAuthorizationCode(code, codeVerifier, redirectUri, env);
    return createAppSessionResponse(tokens.idToken, env, tokens.refreshToken);
  } catch (error) {
    if (!(error instanceof GoogleUpstreamError)) throw error;
    if (error.outcome === "rejected") throw new ApiError(400, "GOOGLE_CODE_REJECTED");
    throw new ApiError(503, "AUTH_PROVIDER_UNAVAILABLE", true, 30);
  }
}

export async function refreshGoogleSession(request: Request, env: WorkerEnv): Promise<Response> {
  await enforceGoogleAuthRateLimit(request, env);
  requireGoogleOAuthConfiguration(env);
  const body = await readJson(request);
  const googleRefreshToken = requiredString(body.googleRefreshToken, 8192);

  try {
    const tokens = await refreshGoogleIdToken(googleRefreshToken, env);
    return createAppSessionResponse(tokens.idToken, env);
  } catch (error) {
    if (!(error instanceof GoogleUpstreamError)) throw error;
    if (error.outcome === "rejected") throw new ApiError(401, "GOOGLE_REAUTH_REQUIRED");
    throw new ApiError(503, "AUTH_PROVIDER_UNAVAILABLE", true, 30);
  }
}

export async function createOAuthAttempt(request: Request, env: WorkerEnv): Promise<Response> {
  const googleSub = await requireAppSession(request, env);
  await enforceRateLimit(env.OAUTH_ATTEMPT_LIMITER, googleSub);
  const body = await readJson(request);
  const requestId = requireRequestId(body.requestId);
  const stateHash = requireDigest(body.stateHash);
  const verifierHash = requireDigest(body.verifierHash);
  const attemptId = crypto.randomUUID();
  const now = unixMilliseconds();
  const expiresAt = now + ATTEMPT_TTL_MS;

  const insert = await run(env.OAUTH_DB.prepare(`
    INSERT OR IGNORE INTO oauth_attempts (
      attempt_id, google_sub, request_id, state_hash, verifier_hash, status,
      attempt_expires_at, idempotency_expires_at, created_at, updated_at, notion_client_id
    ) VALUES (?, ?, ?, ?, ?, 'PENDING', ?, ?, ?, ?, ?)
  `).bind(
    attemptId,
    googleSub,
    requestId,
    stateHash,
    verifierHash,
    expiresAt,
    now + IDEMPOTENCY_TTL_MS,
    now,
    now,
    preferredNotionOAuthClientId(env),
  ));

  const attempt = await first<OAuthAttemptRow>(env.OAUTH_DB.prepare(`
    SELECT attempt_id, google_sub, request_id, state_hash, verifier_hash, status,
      failure_code, attempt_expires_at, idempotency_expires_at, exchange_lease_id, exchange_lease_until,
      handoff_expires_at, encrypted_bundle, encryption_nonce, notion_client_id
    FROM oauth_attempts WHERE google_sub = ? AND request_id = ?
  `).bind(googleSub, requestId));
  if (!attempt) throw new ApiError(409, "IDEMPOTENCY_CONFLICT");
  if (attempt.state_hash !== stateHash || attempt.verifier_hash !== verifierHash) {
    throw new ApiError(409, "IDEMPOTENCY_CONFLICT");
  }
  return attemptResponse(env, attempt, insert.meta.changes > 0);
}

function callbackStateHash(state: string): Promise<string> {
  return sha256Base64Url(state);
}

async function findAttemptByState(env: WorkerEnv, stateHash: string): Promise<OAuthAttemptRow | null> {
  return first<OAuthAttemptRow>(env.OAUTH_DB.prepare(`
    SELECT attempt_id, google_sub, request_id, state_hash, verifier_hash, status,
      failure_code, attempt_expires_at, idempotency_expires_at, exchange_lease_id, exchange_lease_until,
      handoff_expires_at, encrypted_bundle, encryption_nonce, notion_client_id
    FROM oauth_attempts WHERE state_hash = ?
  `).bind(stateHash));
}

async function updateAttemptOutcome(
  env: WorkerEnv,
  attemptId: string,
  leaseId: string,
  status: "FAILED" | "EXCHANGE_OUTCOME_UNKNOWN",
  failureCode: string,
): Promise<void> {
  await run(env.OAUTH_DB.prepare(`
    UPDATE oauth_attempts SET status = ?, failure_code = ?, exchange_lease_id = NULL,
      exchange_lease_until = NULL, updated_at = ?
    WHERE attempt_id = ? AND status = 'EXCHANGING' AND exchange_lease_id = ?
  `).bind(status, failureCode, unixMilliseconds(), attemptId, leaseId));
}

async function callbackResult(
  env: WorkerEnv,
  attempt: OAuthAttemptRow,
  code?: string,
  providerError?: string,
): Promise<Response> {
  if (attempt.status === "READY" || attempt.status === "ACKED") return callbackPage("success");
  if (attempt.status === "EXCHANGING") {
    if (!attempt.exchange_lease_until || attempt.exchange_lease_until <= unixMilliseconds()) {
      await run(env.OAUTH_DB.prepare(`
        UPDATE oauth_attempts SET status = 'EXCHANGE_OUTCOME_UNKNOWN',
          failure_code = 'EXCHANGE_OUTCOME_UNKNOWN', exchange_lease_id = NULL,
          exchange_lease_until = NULL, updated_at = ?
        WHERE attempt_id = ? AND status = 'EXCHANGING'
          AND (exchange_lease_until IS NULL OR exchange_lease_until <= ?)
      `).bind(unixMilliseconds(), attempt.attempt_id, unixMilliseconds()));
      return callbackPage("failure");
    }
    return callbackPage("pending");
  }

  if (attempt.attempt_expires_at <= unixMilliseconds()) {
    await run(env.OAUTH_DB.prepare(`
      UPDATE oauth_attempts SET status = 'EXPIRED', encrypted_bundle = NULL,
        encryption_nonce = NULL, updated_at = ?
      WHERE attempt_id = ? AND status = 'PENDING'
    `).bind(unixMilliseconds(), attempt.attempt_id));
    return callbackPage("failure");
  }

  if (providerError) {
    await run(env.OAUTH_DB.prepare(`
      UPDATE oauth_attempts SET status = 'FAILED', failure_code = 'AUTHORIZATION_DENIED', updated_at = ?
      WHERE attempt_id = ? AND status = 'PENDING'
    `).bind(unixMilliseconds(), attempt.attempt_id));
    return callbackPage("failure");
  }

  if (attempt.status !== "PENDING") return callbackPage("failure");
  if (!code) {
    await run(env.OAUTH_DB.prepare(`
      UPDATE oauth_attempts SET status = 'FAILED', failure_code = 'INVALID_CALLBACK', updated_at = ?
      WHERE attempt_id = ? AND status = 'PENDING'
    `).bind(unixMilliseconds(), attempt.attempt_id));
    return callbackPage("failure");
  }

  const leaseId = crypto.randomUUID();
  const now = unixMilliseconds();
  const leaseUntil = now + EXCHANGE_LEASE_MS;
  const reserved = await run(env.OAUTH_DB.prepare(`
    UPDATE oauth_attempts SET status = 'EXCHANGING', exchange_lease_id = ?,
      exchange_lease_until = ?, updated_at = ?
    WHERE attempt_id = ? AND status = 'PENDING' AND attempt_expires_at > ?
  `).bind(leaseId, leaseUntil, now, attempt.attempt_id, now));
  if (reserved.meta.changes === 0) {
    const latest = await first<OAuthAttemptRow>(env.OAUTH_DB.prepare(`
      SELECT attempt_id, google_sub, request_id, state_hash, verifier_hash, status,
        failure_code, attempt_expires_at, idempotency_expires_at, exchange_lease_id, exchange_lease_until,
        handoff_expires_at, encrypted_bundle, encryption_nonce, notion_client_id
      FROM oauth_attempts WHERE attempt_id = ?
    `).bind(attempt.attempt_id));
    if (latest?.status === "READY" || latest?.status === "ACKED") return callbackPage("success");
    if (latest?.status === "EXCHANGING") return callbackPage("pending");
    return callbackPage("failure");
  }

  let credentials: NotionCredentials;
  try {
    credentials = await exchangeAuthorizationCode(
      code,
      env,
      attempt.notion_client_id ?? env.NOTION_CLIENT_ID,
    );
  } catch (error) {
    const outcome = error instanceof NotionUpstreamError ? error.outcome : "unknown";
    try {
      await updateAttemptOutcome(
        env,
        attempt.attempt_id,
        leaseId,
        outcome === "rejected" ? "FAILED" : "EXCHANGE_OUTCOME_UNKNOWN",
        outcome === "rejected" ? "NOTION_UPSTREAM_ERROR" : "EXCHANGE_OUTCOME_UNKNOWN",
      );
    } catch {
      // The lease expires into EXCHANGE_OUTCOME_UNKNOWN during scheduled cleanup.
    }
    return callbackPage("failure");
  }

  const handoffExpiresAt = unixMilliseconds() + HANDOFF_TTL_MS;
  try {
    const encrypted = await encryptJson(
      credentials,
      `${attempt.attempt_id}:${attempt.google_sub}:${handoffExpiresAt}`,
      env,
    );
    const saved = await run(env.OAUTH_DB.prepare(`
      UPDATE oauth_attempts SET status = 'READY', failure_code = NULL,
        exchange_lease_id = NULL, exchange_lease_until = NULL,
        handoff_expires_at = ?, encrypted_bundle = ?, encryption_nonce = ?, updated_at = ?
      WHERE attempt_id = ? AND status = 'EXCHANGING' AND exchange_lease_id = ? AND exchange_lease_until > ?
    `).bind(handoffExpiresAt, encrypted.ciphertext, encrypted.nonce, unixMilliseconds(), attempt.attempt_id, leaseId, unixMilliseconds()));
    if (saved.meta.changes === 0) {
      try {
        await updateAttemptOutcome(env, attempt.attempt_id, leaseId, "EXCHANGE_OUTCOME_UNKNOWN", "EXCHANGE_OUTCOME_UNKNOWN");
      } catch {
        // The expired lease is not eligible for a second code exchange.
      }
      return callbackPage("failure");
    }
    return callbackPage("success");
  } catch {
    try {
      await updateAttemptOutcome(env, attempt.attempt_id, leaseId, "EXCHANGE_OUTCOME_UNKNOWN", "EXCHANGE_OUTCOME_UNKNOWN");
    } catch {
      // The expired lease is not eligible for a second code exchange.
    }
    return callbackPage("failure");
  }
}

export async function notionOAuthCallback(request: Request, env: WorkerEnv): Promise<Response> {
  const url = new URL(request.url);
  const state = url.searchParams.get("state") ?? "";
  const providerError = url.searchParams.get("error") ?? undefined;
  const code = url.searchParams.get("code") ?? undefined;
  if (!isDigest(state)) return callbackPage("failure");
  if (code && code.length > 4096) return callbackPage("failure");
  if (providerError && providerError.length > 128) return callbackPage("failure");

  const attempt = await findAttemptByState(env, await callbackStateHash(state));
  if (!attempt) return callbackPage("failure");
  return callbackResult(env, attempt, code, providerError);
}

async function ownedAttempt(
  env: WorkerEnv,
  attemptId: string,
  googleSub: string,
): Promise<OAuthAttemptRow> {
  const row = await first<OAuthAttemptRow>(env.OAUTH_DB.prepare(`
    SELECT attempt_id, google_sub, request_id, state_hash, verifier_hash, status,
      failure_code, attempt_expires_at, idempotency_expires_at, exchange_lease_id, exchange_lease_until,
      handoff_expires_at, encrypted_bundle, encryption_nonce, notion_client_id
    FROM oauth_attempts WHERE attempt_id = ? AND google_sub = ?
  `).bind(attemptId, googleSub));
  if (!row) throw new ApiError(404, "ATTEMPT_NOT_AVAILABLE");
  return row;
}

export async function claimOAuthAttempt(
  request: Request,
  env: WorkerEnv,
  attemptId: string,
): Promise<Response> {
  const googleSub = await requireAppSession(request, env);
  await enforceRateLimit(env.OAUTH_CLAIM_LIMITER, googleSub);
  const body = await readJson(request);
  const verifier = requiredString(body.verifier, 512);
  const verifierHash = await sha256Base64Url(verifier);
  const attempt = await ownedAttempt(env, attemptId, googleSub);
  if (attempt.verifier_hash !== verifierHash) throw new ApiError(404, "ATTEMPT_NOT_AVAILABLE");

  if (attempt.status === "EXCHANGING" && (!attempt.exchange_lease_until || attempt.exchange_lease_until <= unixMilliseconds())) {
    await run(env.OAUTH_DB.prepare(`
      UPDATE oauth_attempts SET status = 'EXCHANGE_OUTCOME_UNKNOWN',
        failure_code = 'EXCHANGE_OUTCOME_UNKNOWN', exchange_lease_id = NULL,
        exchange_lease_until = NULL, updated_at = ?
      WHERE attempt_id = ? AND status = 'EXCHANGING'
        AND (exchange_lease_until IS NULL OR exchange_lease_until <= ?)
    `).bind(unixMilliseconds(), attemptId, unixMilliseconds()));
    throw new ApiError(409, "EXCHANGE_OUTCOME_UNKNOWN");
  }

  if (attempt.status === "PENDING" && attempt.attempt_expires_at <= unixMilliseconds()) {
    await run(env.OAUTH_DB.prepare(`
      UPDATE oauth_attempts SET status = 'EXPIRED', updated_at = ?
      WHERE attempt_id = ? AND status = 'PENDING'
    `).bind(unixMilliseconds(), attemptId));
    throw new ApiError(410, "ATTEMPT_EXPIRED");
  }
  if (attempt.status === "PENDING" || attempt.status === "EXCHANGING") {
    return new Response(JSON.stringify({ status: "PENDING", retryAfterSeconds: 2 }), {
      status: 202,
      headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store", "Retry-After": "2" },
    });
  }
  if (attempt.status === "FAILED") {
    if (attempt.failure_code === "AUTHORIZATION_DENIED") throw new ApiError(409, "AUTHORIZATION_DENIED");
    throw new ApiError(502, "NOTION_UPSTREAM_ERROR");
  }
  if (attempt.status === "EXCHANGE_OUTCOME_UNKNOWN") throw new ApiError(409, "EXCHANGE_OUTCOME_UNKNOWN");
  if (attempt.status === "EXPIRED") {
    throw new ApiError(410, "ATTEMPT_EXPIRED");
  }
  if (attempt.status === "ACKED") throw new ApiError(404, "ATTEMPT_NOT_AVAILABLE");
  if (attempt.status !== "READY" || !attempt.encrypted_bundle || !attempt.encryption_nonce || !attempt.handoff_expires_at) {
    throw new ApiError(404, "ATTEMPT_NOT_AVAILABLE");
  }
  if (attempt.handoff_expires_at <= unixMilliseconds()) {
    await run(env.OAUTH_DB.prepare(`
      UPDATE oauth_attempts SET status = 'EXPIRED', encrypted_bundle = NULL,
        encryption_nonce = NULL, updated_at = ? WHERE attempt_id = ? AND status = 'READY'
    `).bind(unixMilliseconds(), attemptId));
    throw new ApiError(410, "ATTEMPT_EXPIRED");
  }

  let credentials: NotionCredentials;
  try {
    credentials = await decryptJson<NotionCredentials>(
      attempt.encrypted_bundle,
      attempt.encryption_nonce,
      `${attempt.attempt_id}:${attempt.google_sub}:${attempt.handoff_expires_at}`,
      env,
    );
  } catch {
    throw new ApiError(503, "STORAGE_UNAVAILABLE", true);
  }
  const result: CredentialResponse = await createCredentialResponse(googleSub, credentials, env);
  return new Response(JSON.stringify({ status: "READY", credentials: result }), {
    status: 200,
    headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store", "X-Content-Type-Options": "nosniff" },
  });
}

export async function acknowledgeOAuthAttempt(
  request: Request,
  env: WorkerEnv,
  attemptId: string,
): Promise<Response> {
  const googleSub = await requireAppSession(request, env);
  const body = await readJson(request);
  const verifier = requiredString(body.verifier, 512);
  const verifierHash = await sha256Base64Url(verifier);
  const attempt = await ownedAttempt(env, attemptId, googleSub);
  if (attempt.verifier_hash !== verifierHash) throw new ApiError(404, "ATTEMPT_NOT_AVAILABLE");
  if (attempt.status === "ACKED") return emptyResponse(204);
  if (attempt.status !== "READY") throw new ApiError(409, "ATTEMPT_NOT_READY");

  const result = await run(env.OAUTH_DB.prepare(`
    UPDATE oauth_attempts SET status = 'ACKED', encrypted_bundle = NULL,
      encryption_nonce = NULL, idempotency_expires_at = ?, updated_at = ?
    WHERE attempt_id = ? AND google_sub = ? AND status = 'READY'
  `).bind(unixMilliseconds() + IDEMPOTENCY_TTL_MS, unixMilliseconds(), attemptId, googleSub));
  if (result.meta.changes > 0) return emptyResponse(204);
  const latest = await ownedAttempt(env, attemptId, googleSub);
  if (latest.status === "ACKED") return emptyResponse(204);
  throw new ApiError(409, "ATTEMPT_NOT_READY");
}

function refreshAad(row: Pick<RefreshOperationRow, "google_sub" | "request_id" | "refresh_token_hash" | "result_expires_at">): string {
  return `${row.google_sub}:${row.request_id}:${row.refresh_token_hash}:${row.result_expires_at}`;
}

function pendingResponse(): Response {
  return new Response(JSON.stringify({ status: "PENDING", retryAfterSeconds: 2 }), {
    status: 202,
    headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store", "Retry-After": "2" },
  });
}

async function refreshOperation(
  env: WorkerEnv,
  googleSub: string,
  requestId: string,
): Promise<RefreshOperationRow | null> {
  return first<RefreshOperationRow>(env.OAUTH_DB.prepare(`
    SELECT google_sub, request_id, refresh_token_hash, status, failure_code,
      lease_id, lease_until, result_expires_at, idempotency_expires_at,
      encrypted_result, encryption_nonce
    FROM refresh_operations WHERE google_sub = ? AND request_id = ?
  `).bind(googleSub, requestId));
}

async function returnRefreshResult(row: RefreshOperationRow, env: WorkerEnv): Promise<Response> {
  if (!row.encrypted_result || !row.encryption_nonce || !row.result_expires_at) {
    throw new ApiError(409, "REFRESH_RESULT_EXPIRED");
  }
  if (row.result_expires_at <= unixMilliseconds()) {
    await run(env.OAUTH_DB.prepare(`
      UPDATE refresh_operations SET status = 'EXPIRED', encrypted_result = NULL,
        encryption_nonce = NULL, updated_at = ?
      WHERE google_sub = ? AND request_id = ? AND status = 'READY'
    `).bind(unixMilliseconds(), row.google_sub, row.request_id));
    throw new ApiError(409, "REFRESH_RESULT_EXPIRED");
  }
  let result: CredentialResponse;
  try {
    result = await decryptJson<CredentialResponse>(row.encrypted_result, row.encryption_nonce, refreshAad(row), env);
  } catch {
    throw new ApiError(503, "STORAGE_UNAVAILABLE", true);
  }
  return new Response(JSON.stringify({ requestId: row.request_id, credentials: result }), {
    status: 200,
    headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store", "X-Content-Type-Options": "nosniff" },
  });
}

export async function refreshNotionToken(request: Request, env: WorkerEnv): Promise<Response> {
  const googleSub = await requireAppSession(request, env);
  await enforceRateLimit(env.NOTION_TOKEN_LIMITER, googleSub);
  const body = await readJson(request);
  const requestId = requireRequestId(body.requestId);
  const accessToken = requiredString(body.accessToken, 8192);
  const refreshToken = requiredString(body.refreshToken, 8192);
  const connectionHandle = requiredString(body.connectionHandle, 8192);
  const oldCredentials = await verifyConnectionHandle(googleSub, accessToken, refreshToken, connectionHandle, env);
  const refreshTokenHash = await sha256Base64Url(refreshToken);
  const now = unixMilliseconds();
  const leaseId = crypto.randomUUID();
  const insert = await run(env.OAUTH_DB.prepare(`
    INSERT OR IGNORE INTO refresh_operations (
      google_sub, request_id, refresh_token_hash, status, lease_id, lease_until,
      idempotency_expires_at, created_at, updated_at
    ) VALUES (?, ?, ?, 'PROCESSING', ?, ?, ?, ?, ?)
  `).bind(googleSub, requestId, refreshTokenHash, leaseId, now + EXCHANGE_LEASE_MS, now + IDEMPOTENCY_TTL_MS, now, now));
  let row = await refreshOperation(env, googleSub, requestId);
  if (!row) throw new ApiError(503, "STORAGE_UNAVAILABLE", true);
  if (row.refresh_token_hash !== refreshTokenHash) throw new ApiError(409, "IDEMPOTENCY_CONFLICT");

  if (row.status === "READY") return returnRefreshResult(row, env);
  if (row.status === "ACKED") throw new ApiError(409, "REFRESH_RESULT_ACKNOWLEDGED");
  if (row.status === "EXPIRED") throw new ApiError(409, "REFRESH_RESULT_EXPIRED");
  if (row.status === "FAILED") throw new ApiError(502, "NOTION_UPSTREAM_ERROR");
  if (row.status === "REFRESH_OUTCOME_UNKNOWN") throw new ApiError(503, "REFRESH_RESULT_UNCERTAIN");

  if (insert.meta.changes === 0) {
    if (row.lease_until && row.lease_until > unixMilliseconds()) return pendingResponse();
    await run(env.OAUTH_DB.prepare(`
      UPDATE refresh_operations SET status = 'REFRESH_OUTCOME_UNKNOWN',
        failure_code = 'REFRESH_RESULT_UNCERTAIN', lease_id = NULL,
        lease_until = NULL, updated_at = ?
      WHERE google_sub = ? AND request_id = ? AND status = 'PROCESSING'
        AND (lease_until IS NULL OR lease_until <= ?)
    `).bind(unixMilliseconds(), googleSub, requestId, unixMilliseconds()));
    throw new ApiError(503, "REFRESH_RESULT_UNCERTAIN");
  }

  let nextCredentials: NotionCredentials;
  try {
    nextCredentials = await refreshNotionCredentials(refreshToken, oldCredentials, env, oldCredentials.oauthClientId);
  } catch (error) {
    const outcome = error instanceof NotionUpstreamError ? error.outcome : "unknown";
    const status = outcome === "rejected" ? "FAILED" : "REFRESH_OUTCOME_UNKNOWN";
    const failureCode = outcome === "rejected" ? "NOTION_UPSTREAM_ERROR" : "REFRESH_RESULT_UNCERTAIN";
    await run(env.OAUTH_DB.prepare(`
      UPDATE refresh_operations SET status = ?, failure_code = ?, lease_id = NULL,
        lease_until = NULL, updated_at = ?
      WHERE google_sub = ? AND request_id = ? AND status = 'PROCESSING' AND lease_id = ?
    `).bind(status, failureCode, unixMilliseconds(), googleSub, requestId, leaseId));
    if (status === "FAILED") throw new ApiError(502, "NOTION_UPSTREAM_ERROR");
    throw new ApiError(503, "REFRESH_RESULT_UNCERTAIN");
  }

  const resultExpiresAt = unixMilliseconds() + REFRESH_RESULT_TTL_MS;
  const resultRow = { google_sub: googleSub, request_id: requestId, refresh_token_hash: refreshTokenHash, result_expires_at: resultExpiresAt };
  let encrypted: { ciphertext: string; nonce: string };
  try {
    encrypted = await encryptJson(
      await createCredentialResponse(googleSub, nextCredentials, env),
      refreshAad(resultRow),
      env,
    );
  } catch {
    try {
      await run(env.OAUTH_DB.prepare(`
        UPDATE refresh_operations SET status = 'REFRESH_OUTCOME_UNKNOWN',
          failure_code = 'REFRESH_RESULT_UNCERTAIN', lease_id = NULL,
          lease_until = NULL, updated_at = ?
        WHERE google_sub = ? AND request_id = ? AND status = 'PROCESSING' AND lease_id = ?
      `).bind(unixMilliseconds(), googleSub, requestId, leaseId));
    } catch {
      // An expired PROCESSING lease is changed to REFRESH_OUTCOME_UNKNOWN during cleanup.
    }
    throw new ApiError(503, "REFRESH_RESULT_UNCERTAIN");
  }

  let saved: D1Result;
  try {
    saved = await run(env.OAUTH_DB.prepare(`
      UPDATE refresh_operations SET status = 'READY', failure_code = NULL,
        lease_id = NULL, lease_until = NULL, result_expires_at = ?,
        encrypted_result = ?, encryption_nonce = ?, updated_at = ?
      WHERE google_sub = ? AND request_id = ? AND status = 'PROCESSING'
        AND lease_id = ? AND lease_until > ?
    `).bind(resultExpiresAt, encrypted.ciphertext, encrypted.nonce, unixMilliseconds(), googleSub, requestId, leaseId, unixMilliseconds()));
  } catch {
    throw new ApiError(503, "REFRESH_RESULT_UNCERTAIN");
  }
  if (saved.meta.changes === 0) throw new ApiError(503, "REFRESH_RESULT_UNCERTAIN");
  const ready = await refreshOperation(env, googleSub, requestId);
  if (!ready) throw new ApiError(503, "REFRESH_RESULT_UNCERTAIN");
  return returnRefreshResult(ready, env);
}

export async function acknowledgeRefresh(
  request: Request,
  env: WorkerEnv,
  requestId: string,
): Promise<Response> {
  const googleSub = await requireAppSession(request, env);
  const row = await refreshOperation(env, googleSub, requestId);
  if (!row) throw new ApiError(404, "REFRESH_OPERATION_NOT_AVAILABLE");
  if (row.status === "ACKED") return emptyResponse(204);
  if (row.status !== "READY") throw new ApiError(409, "REFRESH_RESULT_NOT_READY");
  const result = await run(env.OAUTH_DB.prepare(`
    UPDATE refresh_operations SET status = 'ACKED', encrypted_result = NULL,
      encryption_nonce = NULL, updated_at = ?
    WHERE google_sub = ? AND request_id = ? AND status = 'READY'
  `).bind(unixMilliseconds(), googleSub, requestId));
  if (result.meta.changes > 0) return emptyResponse(204);
  const latest = await refreshOperation(env, googleSub, requestId);
  if (latest?.status === "ACKED") return emptyResponse(204);
  throw new ApiError(409, "REFRESH_RESULT_NOT_READY");
}

export async function revokeNotionToken(request: Request, env: WorkerEnv): Promise<Response> {
  const googleSub = await requireAppSession(request, env);
  await enforceRateLimit(env.NOTION_TOKEN_LIMITER, googleSub);
  const body = await readJson(request);
  const accessToken = requiredString(body.accessToken, 8192);
  const connectionHandle = requiredString(body.connectionHandle, 8192);
  const connection = await verifyConnectionHandle(googleSub, accessToken, undefined, connectionHandle, env);
  try {
    await revokeNotionAccessToken(accessToken, env, connection.oauthClientId);
  } catch {
    throw new ApiError(502, "REVOKE_NOT_CONFIRMED");
  }
  return emptyResponse(204);
}

export async function routeRequest(request: Request, env: WorkerEnv): Promise<Response> {
  const url = new URL(request.url);
  const path = url.pathname.replace(/\/$/, "") || "/";

  if (path === "/v1/auth/session" && request.method === "POST") return createSession(request, env);
  if (path === "/v1/auth/google/exchange" && request.method === "POST") return exchangeGoogleCode(request, env);
  if (path === "/v1/auth/google/refresh" && request.method === "POST") return refreshGoogleSession(request, env);
  if (path === "/v1/notion/oauth/attempts" && request.method === "POST") return createOAuthAttempt(request, env);
  if (path === "/v1/notion/oauth/callback" && request.method === "GET") return notionOAuthCallback(request, env);
  if (path === "/v1/notion/tokens/refresh" && request.method === "POST") return refreshNotionToken(request, env);
  if (path === "/v1/notion/tokens/revoke" && request.method === "POST") return revokeNotionToken(request, env);

  const claimMatch = /^\/v1\/notion\/oauth\/attempts\/([0-9a-f-]{36})\/claim$/i.exec(path);
  if (claimMatch && request.method === "POST" && isUuid(claimMatch[1])) {
    return claimOAuthAttempt(request, env, claimMatch[1]);
  }
  const ackMatch = /^\/v1\/notion\/oauth\/attempts\/([0-9a-f-]{36})\/ack$/i.exec(path);
  if (ackMatch && request.method === "POST" && isUuid(ackMatch[1])) {
    return acknowledgeOAuthAttempt(request, env, ackMatch[1]);
  }
  const refreshAckMatch = /^\/v1\/notion\/tokens\/refresh\/([0-9a-f-]{36})\/ack$/i.exec(path);
  if (refreshAckMatch && request.method === "POST" && isUuid(refreshAckMatch[1])) {
    return acknowledgeRefresh(request, env, refreshAckMatch[1]);
  }
  if (path === "/health" && request.method === "GET") {
    return new Response(JSON.stringify({ status: "ok" }), {
      status: 200,
      headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store" },
    });
  }
  throw new ApiError(404, "NOT_FOUND");
}

export async function scheduledCleanup(env: WorkerEnv): Promise<void> {
  const now = unixMilliseconds();
  const statements = [
    env.OAUTH_DB.prepare(`
      UPDATE oauth_attempts SET status = 'EXCHANGE_OUTCOME_UNKNOWN',
        failure_code = 'EXCHANGE_OUTCOME_UNKNOWN', exchange_lease_id = NULL,
        exchange_lease_until = NULL, updated_at = ?
      WHERE status = 'EXCHANGING' AND exchange_lease_until <= ?
    `).bind(now, now),
    env.OAUTH_DB.prepare(`
      UPDATE oauth_attempts SET status = 'EXPIRED', updated_at = ?
      WHERE status = 'PENDING' AND attempt_expires_at <= ?
    `).bind(now, now),
    env.OAUTH_DB.prepare(`
      UPDATE oauth_attempts SET status = 'EXPIRED', encrypted_bundle = NULL,
        encryption_nonce = NULL, updated_at = ?
      WHERE status = 'READY' AND handoff_expires_at <= ?
    `).bind(now, now),
    env.OAUTH_DB.prepare(`
      UPDATE refresh_operations SET status = 'REFRESH_OUTCOME_UNKNOWN',
        failure_code = 'REFRESH_RESULT_UNCERTAIN', lease_id = NULL,
        lease_until = NULL, updated_at = ?
      WHERE status = 'PROCESSING' AND lease_until <= ?
    `).bind(now, now),
    env.OAUTH_DB.prepare(`
      UPDATE refresh_operations SET status = 'EXPIRED', encrypted_result = NULL,
        encryption_nonce = NULL, updated_at = ?
      WHERE status = 'READY' AND result_expires_at <= ?
    `).bind(now, now),
    env.OAUTH_DB.prepare(`
      DELETE FROM oauth_attempts WHERE idempotency_expires_at <= ?
    `).bind(now),
    env.OAUTH_DB.prepare(`
      DELETE FROM refresh_operations WHERE idempotency_expires_at <= ?
    `).bind(now),
  ];
  try {
    const results = await env.OAUTH_DB.batch(statements);
    if (results.some((result) => !result.success)) throw new Error("D1 cleanup failed");
  } catch {
    throw new Error("Scheduled D1 cleanup failed");
  }
}
