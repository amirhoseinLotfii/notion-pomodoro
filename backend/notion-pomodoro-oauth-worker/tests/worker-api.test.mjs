import assert from "node:assert/strict";
import test from "node:test";
import { SignJWT, exportJWK, generateKeyPair } from "jose";
import worker from "../src/index.ts";
import { isDigest, isUuid } from "../src/http.ts";
import {
  issueAppSession,
  issueConnectionHandle,
  sha256Base64Url,
} from "../src/security.ts";

function key(byte) {
  return Buffer.from(new Uint8Array(32).fill(byte)).toString("base64url");
}

function createEnv() {
  const allow = { limit: async () => ({ success: true }) };
  return {
    OAUTH_DB: new MemoryD1(),
    AUTH_SESSION_LIMITER: allow,
    OAUTH_ATTEMPT_LIMITER: allow,
    OAUTH_CLAIM_LIMITER: allow,
    NOTION_TOKEN_LIMITER: allow,
    AUTH_SESSION_SIGNING_KEY: key(1),
    CONNECTION_HANDLE_SIGNING_KEY: key(2),
    HANDOFF_ENCRYPTION_KEY: key(3),
    NOTION_CLIENT_ID: "legacy-notion-client.test",
    NOTION_CLIENT_SECRET: "legacy-notion-secret.test",
    NOTION_PUBLIC_CLIENT_ID: "public-notion-client.test",
    NOTION_PUBLIC_CLIENT_SECRET: "public-notion-secret.test",
    NOTION_REDIRECT_URI: "https://worker.example.test/v1/notion/oauth/callback",
    NOTION_API_VERSION: "2026-03-11",
    GOOGLE_OAUTH_CLIENT_ID: "google-client.test",
    GOOGLE_OAUTH_CLIENT_SECRET: "google-secret.test",
    APP_SESSION_ISSUER: "notion-pomodoro-test-worker",
    APP_SESSION_AUDIENCE: "notion-pomodoro-test-desktop",
  };
}

async function withFetch(handler, action) {
  const originalFetch = globalThis.fetch;
  globalThis.fetch = handler;
  try {
    await action();
  } finally {
    globalThis.fetch = originalFetch;
  }
}

function bearer(token) {
  return { authorization: `Bearer ${token}` };
}

function jsonRequest(path, body, token) {
  const headers = new Headers({ "content-type": "application/json" });
  if (token) headers.set("authorization", `Bearer ${token}`);
  return new Request(`https://worker.example.test${path}`, {
    method: "POST",
    headers,
    body: JSON.stringify(body),
  });
}

async function appSession(env, googleSub) {
  return (await issueAppSession(googleSub, env)).token;
}

async function createAttempt(env, sessionToken, {
  requestId = crypto.randomUUID(),
  state = `s${crypto.randomUUID()}statex`,
  verifier = `v${crypto.randomUUID()}verifier`,
} = {}) {
  const response = await worker.fetch(jsonRequest("/v1/notion/oauth/attempts", {
    requestId,
    stateHash: await sha256Base64Url(state),
    verifierHash: await sha256Base64Url(verifier),
  }, sessionToken), env);
  return { response, requestId, state, verifier };
}

test("HTTP OAuth flow is account-bound, idempotent, encrypted, and acknowledged once", async () => {
  const env = createEnv();
  const ownerSession = await appSession(env, "google-subject-owner");
  const otherSession = await appSession(env, "google-subject-other");
  const input = {
    requestId: crypto.randomUUID(),
    state: `state-${crypto.randomUUID()}x`,
    verifier: `verifier-${crypto.randomUUID()}`,
  };

  const first = await createAttempt(env, ownerSession, input);
  assert.equal(first.response.status, 201);
  assert.equal(first.response.headers.get("cache-control"), "no-store");
  const created = await first.response.json();
  assert.equal(created.status, "PENDING");
  assert.equal(created.authorization.clientId, env.NOTION_PUBLIC_CLIENT_ID);
  assert.equal(created.authorization.redirectUri, env.NOTION_REDIRECT_URI);
  assert.equal(created.authorization.endpoint, "https://api.notion.com/v1/oauth/authorize");

  const repeated = await createAttempt(env, ownerSession, input);
  assert.equal(repeated.response.status, 200);
  assert.equal((await repeated.response.json()).attemptId, created.attemptId);
  const parallelRetries = await Promise.all(Array.from({ length: 32 }, () => createAttempt(env, ownerSession, input)));
  assert.ok(parallelRetries.every((retry) => retry.response.status === 200), "parallel idempotent retries must reuse the existing attempt");
  const parallelAttemptIds = await Promise.all(parallelRetries.map(async (retry) => (await retry.response.json()).attemptId));
  assert.ok(parallelAttemptIds.every((attemptId) => attemptId === created.attemptId));
  assert.equal(env.OAUTH_DB.oauthAttempts.size, 1, "parallel retries do not create duplicate OAuth rows");
  const conflicting = await createAttempt(env, ownerSession, { ...input, verifier: "different-verifier" });
  assert.equal(conflicting.response.status, 409);
  assert.equal((await conflicting.response.json()).code, "IDEMPOTENCY_CONFLICT");

  const pending = await worker.fetch(jsonRequest(
    `/v1/notion/oauth/attempts/${created.attemptId}/claim`,
    { verifier: input.verifier },
    ownerSession,
  ), env);
  assert.equal(pending.status, 202);
  assert.equal(pending.headers.get("retry-after"), "2");
  assert.deepEqual(await pending.json(), { status: "PENDING", retryAfterSeconds: 2 });

  let exchangeCount = 0;
  await withFetch(async (url, init) => {
    exchangeCount += 1;
    assert.equal(String(url), "https://api.notion.com/v1/oauth/token");
    assert.equal(init.headers.Authorization, `Basic ${btoa(`${env.NOTION_PUBLIC_CLIENT_ID}:${env.NOTION_PUBLIC_CLIENT_SECRET}`)}`);
    assert.deepEqual(JSON.parse(init.body), {
      grant_type: "authorization_code",
      code: "notion-code.test",
      redirect_uri: env.NOTION_REDIRECT_URI,
    });
    return Response.json({
      access_token: "notion-access-secret.test",
      refresh_token: "notion-refresh-secret.test",
      workspace_id: "workspace-owner",
      workspace_name: "Owner workspace",
      bot_id: "notion-bot-owner",
    });
  }, async () => {
    const callbackUrl = `https://worker.example.test/v1/notion/oauth/callback?code=notion-code.test&state=${input.state}`;
    const callback = await worker.fetch(new Request(callbackUrl), env);
    assert.equal(callback.status, 200);
    assert.match(await callback.text(), /درخواست اتصال دریافت شد/);
    assert.equal(callback.headers.get("cache-control"), "no-store");

    const replay = await worker.fetch(new Request(callbackUrl), env);
    assert.match(await replay.text(), /درخواست اتصال دریافت شد/);
    assert.equal(exchangeCount, 1, "callback replay must not exchange the code twice");
  });

  const stored = env.OAUTH_DB.oauthAttempts.get(created.attemptId);
  assert.equal(stored.status, "READY");
  assert.ok(stored.encrypted_bundle);
  assert.ok(!stored.encrypted_bundle.includes("notion-access-secret.test"));
  assert.equal(stored.notion_client_id, env.NOTION_PUBLIC_CLIENT_ID);

  const wrongOwner = await worker.fetch(jsonRequest(
    `/v1/notion/oauth/attempts/${created.attemptId}/claim`,
    { verifier: input.verifier },
    otherSession,
  ), env);
  assert.equal(wrongOwner.status, 404);
  assert.equal((await wrongOwner.json()).code, "ATTEMPT_NOT_AVAILABLE");

  const wrongVerifier = await worker.fetch(jsonRequest(
    `/v1/notion/oauth/attempts/${created.attemptId}/claim`,
    { verifier: "incorrect-verifier" },
    ownerSession,
  ), env);
  assert.equal(wrongVerifier.status, 404);

  const claim = await worker.fetch(jsonRequest(
    `/v1/notion/oauth/attempts/${created.attemptId}/claim`,
    { verifier: input.verifier },
    ownerSession,
  ), env);
  assert.equal(claim.status, 200);
  const claimed = await claim.json();
  assert.equal(claimed.status, "READY");
  assert.equal(claimed.credentials.accessToken, "notion-access-secret.test");
  assert.equal(claimed.credentials.refreshToken, "notion-refresh-secret.test");
  assert.equal(claimed.credentials.workspaceId, "workspace-owner");
  assert.ok(claimed.credentials.connectionHandle);
  assert.equal(claim.headers.get("cache-control"), "no-store");

  const ackRequest = () => jsonRequest(
    `/v1/notion/oauth/attempts/${created.attemptId}/ack`,
    { verifier: input.verifier },
    ownerSession,
  );
  assert.equal((await worker.fetch(ackRequest(), env)).status, 204);
  assert.equal((await worker.fetch(ackRequest(), env)).status, 204, "duplicate acknowledgement is safe");
  assert.equal(stored.status, "ACKED");
  assert.equal(stored.encrypted_bundle, null, "acknowledgement erases the encrypted credential handoff");

  const claimedAfterAck = await worker.fetch(jsonRequest(
    `/v1/notion/oauth/attempts/${created.attemptId}/claim`,
    { verifier: input.verifier },
    ownerSession,
  ), env);
  assert.equal(claimedAfterAck.status, 404);
});

test("HTTP OAuth rejects missing sessions and safely expires pending attempts", async () => {
  const env = createEnv();
  const missingSession = await worker.fetch(jsonRequest("/v1/notion/oauth/attempts", {
    requestId: crypto.randomUUID(),
    stateHash: await sha256Base64Url("s".repeat(43)),
    verifierHash: await sha256Base64Url("v".repeat(43)),
  }), env);
  assert.equal(missingSession.status, 401);
  assert.equal((await missingSession.json()).code, "SESSION_EXPIRED");

  const token = await appSession(env, "google-subject-expiry");
  const [tokenHeader, tokenPayload, tokenSignature] = token.split(".");
  const tamperedToken = `${tokenHeader}.${tokenPayload}.${tokenSignature[0] === "a" ? "b" : "a"}${tokenSignature.slice(1)}`;
  const invalidSession = await worker.fetch(jsonRequest("/v1/notion/oauth/attempts", {
    requestId: crypto.randomUUID(),
    stateHash: await sha256Base64Url("s".repeat(43)),
    verifierHash: await sha256Base64Url("v".repeat(43)),
  }, tamperedToken), env);
  assert.equal(invalidSession.status, 401);
  assert.equal((await invalidSession.json()).code, "SESSION_EXPIRED");

  const { response, state, verifier } = await createAttempt(env, token);
  const { attemptId } = await response.json();
  const row = env.OAUTH_DB.oauthAttempts.get(attemptId);
  row.attempt_expires_at = Date.now() - 1;

  const claim = await worker.fetch(jsonRequest(
    `/v1/notion/oauth/attempts/${attemptId}/claim`,
    { verifier },
    token,
  ), env);
  assert.equal(claim.status, 410);
  assert.equal((await claim.json()).code, "ATTEMPT_EXPIRED");
  assert.equal(row.status, "EXPIRED");

  const callback = await worker.fetch(new Request(
    `https://worker.example.test/v1/notion/oauth/callback?code=must-not-exchange&state=${state}`,
  ), env);
  assert.match(await callback.text(), /اتصال کامل نشد/);
  assert.equal(row.status, "EXPIRED");
});

test("expired Notion handoff is erased without expiring another ready attempt", async () => {
  const env = createEnv();
  const token = await appSession(env, "google-subject-handoff-expiry");
  const expired = await createAttempt(env, token);
  const retained = await createAttempt(env, token);
  const expiredAttempt = await expired.response.json();
  const retainedAttempt = await retained.response.json();

  await withFetch(async () => Response.json({
    access_token: "handoff-access.test",
    refresh_token: "handoff-refresh.test",
    workspace_id: "handoff-workspace",
    workspace_name: "Handoff workspace",
    bot_id: "handoff-bot",
  }), async () => {
    for (const input of [expired, retained]) {
      const callback = await worker.fetch(new Request(
        `https://worker.example.test/v1/notion/oauth/callback?code=${crypto.randomUUID()}&state=${input.state}`,
      ), env);
      assert.equal(callback.status, 200);
    }
  });

  const expiredRow = env.OAUTH_DB.oauthAttempts.get(expiredAttempt.attemptId);
  const retainedRow = env.OAUTH_DB.oauthAttempts.get(retainedAttempt.attemptId);
  assert.equal(expiredRow.status, "READY");
  assert.equal(retainedRow.status, "READY");
  expiredRow.handoff_expires_at = Date.now() - 1;

  const claim = await worker.fetch(jsonRequest(
    `/v1/notion/oauth/attempts/${expiredAttempt.attemptId}/claim`,
    { verifier: expired.verifier },
    token,
  ), env);
  assert.equal(claim.status, 410);
  assert.equal((await claim.json()).code, "ATTEMPT_EXPIRED");
  assert.equal(expiredRow.status, "EXPIRED");
  assert.equal(expiredRow.encrypted_bundle, null);
  assert.equal(expiredRow.encryption_nonce, null);
  assert.equal(retainedRow.status, "READY");
  assert.ok(retainedRow.encrypted_bundle, "another live handoff remains available");
});

test("scheduled cleanup expires stale OAuth state, erases handoffs, and deletes old idempotency rows", async () => {
  const env = createEnv();
  const past = Date.now() - 10;
  const future = Date.now() + 60_000;
  const makeAttempt = (attemptId, status, overrides = {}) => ({
    attempt_id: attemptId,
    google_sub: "cleanup-account",
    request_id: crypto.randomUUID(),
    status,
    attempt_expires_at: future,
    idempotency_expires_at: future,
    exchange_lease_id: null,
    exchange_lease_until: null,
    handoff_expires_at: null,
    encrypted_bundle: "ciphertext",
    encryption_nonce: "nonce",
    updated_at: past,
    ...overrides,
  });
  env.OAUTH_DB.oauthAttempts.set("stale-exchange", makeAttempt("stale-exchange", "EXCHANGING", { exchange_lease_until: past }));
  env.OAUTH_DB.oauthAttempts.set("stale-pending", makeAttempt("stale-pending", "PENDING", { attempt_expires_at: past }));
  env.OAUTH_DB.oauthAttempts.set("stale-handoff", makeAttempt("stale-handoff", "READY", { handoff_expires_at: past }));
  env.OAUTH_DB.oauthAttempts.set("live-handoff", makeAttempt("live-handoff", "READY", { handoff_expires_at: future }));
  env.OAUTH_DB.oauthAttempts.set("old-idempotency", makeAttempt("old-idempotency", "ACKED", { idempotency_expires_at: past }));

  env.OAUTH_DB.refreshOperations.set("cleanup-account:stale-refresh", {
    google_sub: "cleanup-account",
    request_id: "stale-refresh",
    status: "PROCESSING",
    lease_id: "lease-stale",
    lease_until: past,
    result_expires_at: null,
    idempotency_expires_at: future,
    encrypted_result: null,
    encryption_nonce: null,
    updated_at: past,
  });
  env.OAUTH_DB.refreshOperations.set("cleanup-account:expired-result", {
    google_sub: "cleanup-account",
    request_id: "expired-result",
    status: "READY",
    lease_id: null,
    lease_until: null,
    result_expires_at: past,
    idempotency_expires_at: future,
    encrypted_result: "encrypted-refresh-result",
    encryption_nonce: "nonce",
    updated_at: past,
  });
  env.OAUTH_DB.refreshOperations.set("cleanup-account:live-result", {
    google_sub: "cleanup-account",
    request_id: "live-result",
    status: "READY",
    lease_id: null,
    lease_until: null,
    result_expires_at: future,
    idempotency_expires_at: future,
    encrypted_result: "live-encrypted-result",
    encryption_nonce: "live-nonce",
    updated_at: past,
  });
  env.OAUTH_DB.refreshOperations.set("cleanup-account:old-refresh-idempotency", {
    google_sub: "cleanup-account",
    request_id: "old-refresh-idempotency",
    status: "ACKED",
    idempotency_expires_at: past,
    encrypted_result: null,
    encryption_nonce: null,
    updated_at: past,
  });

  await worker.scheduled({}, env);

  assert.equal(env.OAUTH_DB.oauthAttempts.get("stale-exchange").status, "EXCHANGE_OUTCOME_UNKNOWN");
  assert.equal(env.OAUTH_DB.oauthAttempts.get("stale-pending").status, "EXPIRED");
  assert.equal(env.OAUTH_DB.oauthAttempts.get("stale-handoff").status, "EXPIRED");
  assert.equal(env.OAUTH_DB.oauthAttempts.get("stale-handoff").encrypted_bundle, null);
  assert.equal(env.OAUTH_DB.oauthAttempts.get("stale-handoff").encryption_nonce, null);
  assert.equal(env.OAUTH_DB.oauthAttempts.get("live-handoff").status, "READY");
  assert.equal(env.OAUTH_DB.oauthAttempts.has("old-idempotency"), false);

  assert.equal(env.OAUTH_DB.refreshOperations.get("cleanup-account:stale-refresh").status, "REFRESH_OUTCOME_UNKNOWN");
  assert.equal(env.OAUTH_DB.refreshOperations.get("cleanup-account:expired-result").status, "EXPIRED");
  assert.equal(env.OAUTH_DB.refreshOperations.get("cleanup-account:expired-result").encrypted_result, null);
  assert.equal(env.OAUTH_DB.refreshOperations.get("cleanup-account:expired-result").encryption_nonce, null);
  assert.equal(env.OAUTH_DB.refreshOperations.get("cleanup-account:live-result").status, "READY");
  assert.equal(env.OAUTH_DB.refreshOperations.has("cleanup-account:old-refresh-idempotency"), false);
});

test("Google exchange, direct session, and refresh routes issue usable sessions only for verified accounts", async () => {
  const env = createEnv();
  const { privateKey, publicKey } = await generateKeyPair("RS256");
  const kid = "offline-google-key";
  const jwk = await exportJWK(publicKey);
  Object.assign(jwk, { kid, use: "sig", alg: "RS256" });
  const idToken = await new SignJWT({})
    .setProtectedHeader({ alg: "RS256", kid })
    .setIssuer("https://accounts.google.com")
    .setAudience(env.GOOGLE_OAUTH_CLIENT_ID)
    .setSubject("google-subject-from-signed-id-token")
    .setIssuedAt()
    .setExpirationTime("5m")
    .sign(privateKey);
  const tokenRequest = {
    code: "google-authorization-code.test",
    codeVerifier: "v".repeat(43),
    redirectUri: "http://127.0.0.1:43123/",
  };

  let codeExchanges = 0;
  let refreshExchanges = 0;
  await withFetch(async (url, init) => {
    if (String(url) === "https://oauth2.googleapis.com/token") {
      const fields = new URLSearchParams(init.body);
      assert.equal(fields.get("client_id"), env.GOOGLE_OAUTH_CLIENT_ID);
      assert.equal(fields.get("client_secret"), env.GOOGLE_OAUTH_CLIENT_SECRET);
      if (fields.get("grant_type") === "authorization_code") {
        codeExchanges++;
        assert.equal(fields.get("code"), tokenRequest.code);
        assert.equal(fields.get("code_verifier"), tokenRequest.codeVerifier);
        assert.equal(fields.get("redirect_uri"), tokenRequest.redirectUri);
        return Response.json({ id_token: idToken, refresh_token: "google-refresh-secret.test" });
      }
      refreshExchanges++;
      assert.equal(fields.get("grant_type"), "refresh_token");
      assert.equal(fields.get("refresh_token"), "google-refresh-secret.test");
      return Response.json({ id_token: idToken });
    }
    if (String(url) === "https://www.googleapis.com/oauth2/v3/certs") {
      return Response.json({ keys: [jwk] }, { headers: { "cache-control": "public, max-age=300" } });
    }
    throw new Error(`Unexpected external request in offline test: ${String(url)}`);
  }, async () => {
    const response = await worker.fetch(jsonRequest("/v1/auth/google/exchange", tokenRequest), env);
    assert.equal(response.status, 200);
    const session = await response.json();
    assert.equal(session.tokenType, "Bearer");
    assert.ok(session.sessionToken);
    assert.equal(session.googleRefreshToken, "google-refresh-secret.test");
    assert.ok(Date.parse(session.expiresAt) > Date.now());

    const protectedRequest = await createAttempt(env, session.sessionToken);
    assert.equal(protectedRequest.response.status, 201);
    const attempt = await protectedRequest.response.json();
    const stored = env.OAUTH_DB.oauthAttempts.get(attempt.attemptId);
    assert.equal(stored.google_sub, "google-subject-from-signed-id-token");

    const refreshedResponse = await worker.fetch(jsonRequest("/v1/auth/google/refresh", {
      googleRefreshToken: session.googleRefreshToken,
    }), env);
    assert.equal(refreshedResponse.status, 200);
    const refreshedSession = await refreshedResponse.json();
    assert.equal(refreshedSession.googleRefreshToken, undefined);
    assert.ok(refreshedSession.sessionToken);
    assert.equal((await createAttempt(env, refreshedSession.sessionToken)).response.status, 201);

    const directSessionResponse = await worker.fetch(jsonRequest("/v1/auth/session", { googleIdToken: idToken }), env);
    assert.equal(directSessionResponse.status, 200);
    const directSession = await directSessionResponse.json();
    assert.equal((await createAttempt(env, directSession.sessionToken)).response.status, 201);

    const wrongAudienceToken = await new SignJWT({})
      .setProtectedHeader({ alg: "RS256", kid })
      .setIssuer("https://accounts.google.com")
      .setAudience("another-google-client.test")
      .setSubject("must-not-become-a-session")
      .setIssuedAt()
      .setExpirationTime("5m")
      .sign(privateKey);
    const rejectedSession = await worker.fetch(jsonRequest("/v1/auth/session", { googleIdToken: wrongAudienceToken }), env);
    assert.equal(rejectedSession.status, 401);
    assert.equal((await rejectedSession.json()).code, "INVALID_GOOGLE_TOKEN");
    assert.equal(env.OAUTH_DB.oauthAttempts.size, 3, "invalid Google claims do not create any account-bound OAuth record");
    assert.equal(codeExchanges, 1);
    assert.equal(refreshExchanges, 1);
  });
});

test("Google exchange maps provider rejection, transport failure, invalid loopback URI, and rate limits safely", async () => {
  const env = createEnv();
  const validBody = {
    code: "google-code.test",
    codeVerifier: "v".repeat(43),
    redirectUri: "http://127.0.0.1:43123/",
  };
  const endpoint = "/v1/auth/google/exchange";
  let upstreamCalls = 0;

  await withFetch(async () => {
    upstreamCalls++;
    return new Response(JSON.stringify({ error_description: "private Google response" }), { status: 400 });
  }, async () => {
    const invalidRedirect = await worker.fetch(jsonRequest(endpoint, { ...validBody, redirectUri: "https://attacker.example/callback" }), env);
    assert.equal(invalidRedirect.status, 400);
    assert.equal((await invalidRedirect.json()).code, "INVALID_REQUEST");
    assert.equal(upstreamCalls, 0, "invalid redirect is rejected before a provider request");

    const rejected = await worker.fetch(jsonRequest(endpoint, validBody), env);
    assert.equal(rejected.status, 400);
    const rejectedBody = await rejected.json();
    assert.equal(rejectedBody.code, "GOOGLE_CODE_REJECTED");
    assert.equal(rejectedBody.message, "GOOGLE_CODE_REJECTED");
    assert.doesNotMatch(JSON.stringify(rejectedBody), /private Google response/);
  });

  await withFetch(async () => {
    throw new TypeError("provider network details must not escape");
  }, async () => {
    const unavailable = await worker.fetch(jsonRequest(endpoint, validBody), env);
    assert.equal(unavailable.status, 503);
    assert.equal(unavailable.headers.get("retry-after"), "30");
    const body = await unavailable.json();
    assert.equal(body.code, "AUTH_PROVIDER_UNAVAILABLE");
    assert.equal(body.retryable, true);
    assert.doesNotMatch(JSON.stringify(body), /provider network details/);
  });

  env.AUTH_SESSION_LIMITER = { limit: async () => ({ success: false }) };
  await withFetch(async () => {
    upstreamCalls++;
    throw new Error("rate-limited request reached Google");
  }, async () => {
    const limited = await worker.fetch(jsonRequest(endpoint, validBody), env);
    assert.equal(limited.status, 429);
    assert.equal((await limited.json()).code, "RATE_LIMITED");
    assert.equal(upstreamCalls, 1, "rate-limited request is rejected before provider access");
  });
});

test("Notion callback records denial and an uncertain exchange without retrying the authorization code", async () => {
  const env = createEnv();
  const token = await appSession(env, "google-subject-callback-errors");
  const denied = await createAttempt(env, token);
  const deniedBody = await denied.response.json();
  const deniedRow = env.OAUTH_DB.oauthAttempts.get(deniedBody.attemptId);
  const deniedResponse = await worker.fetch(new Request(
    `https://worker.example.test/v1/notion/oauth/callback?error=access_denied&state=${denied.state}`,
  ), env);
  assert.match(await deniedResponse.text(), /اتصال کامل نشد/);
  assert.equal(deniedRow.status, "FAILED");
  assert.equal(deniedRow.failure_code, "AUTHORIZATION_DENIED");
  const deniedClaim = await worker.fetch(jsonRequest(
    `/v1/notion/oauth/attempts/${deniedBody.attemptId}/claim`,
    { verifier: denied.verifier },
    token,
  ), env);
  assert.equal(deniedClaim.status, 409);
  assert.equal((await deniedClaim.json()).code, "AUTHORIZATION_DENIED");

  const uncertain = await createAttempt(env, token);
  const uncertainBody = await uncertain.response.json();
  let exchanges = 0;
  await withFetch(async () => {
    exchanges += 1;
    throw new TypeError("offline transport failure");
  }, async () => {
    const callbackUrl = `https://worker.example.test/v1/notion/oauth/callback?code=uncertain-code&state=${uncertain.state}`;
    const first = await worker.fetch(new Request(callbackUrl), env);
    assert.match(await first.text(), /اتصال کامل نشد/);
    const replay = await worker.fetch(new Request(callbackUrl), env);
    assert.match(await replay.text(), /اتصال کامل نشد/);
    assert.equal(exchanges, 1);
  });
  const uncertainRow = env.OAUTH_DB.oauthAttempts.get(uncertainBody.attemptId);
  assert.equal(uncertainRow.status, "EXCHANGE_OUTCOME_UNKNOWN");
  const uncertainClaim = await worker.fetch(jsonRequest(
    `/v1/notion/oauth/attempts/${uncertainBody.attemptId}/claim`,
    { verifier: uncertain.verifier },
    token,
  ), env);
  assert.equal(uncertainClaim.status, 409);
  assert.equal((await uncertainClaim.json()).code, "EXCHANGE_OUTCOME_UNKNOWN");
});

test("Concurrent callbacks exchange one authorization code only once", async () => {
  const env = createEnv();
  const token = await appSession(env, "google-subject-concurrent-callback");
  const input = await createAttempt(env, token);
  const { attemptId } = await input.response.json();
  let startFetch;
  let completeFetch;
  const fetchStarted = new Promise((resolve) => { startFetch = resolve; });
  const fetchResult = new Promise((resolve) => { completeFetch = resolve; });
  let exchangeCount = 0;

  await withFetch(async () => {
    exchangeCount += 1;
    startFetch();
    return fetchResult;
  }, async () => {
    const callbackUrl = `https://worker.example.test/v1/notion/oauth/callback?code=concurrent-code&state=${input.state}`;
    const firstPromise = worker.fetch(new Request(callbackUrl), env);
    await fetchStarted;
    const concurrent = await Promise.all(Array.from({ length: 16 }, () => worker.fetch(new Request(callbackUrl), env)));
    const concurrentMessages = await Promise.all(concurrent.map((response) => response.text()));
    assert.ok(concurrentMessages.every((message) => /درخواست در حال پردازش است/.test(message)));
    assert.equal(exchangeCount, 1);

    completeFetch(Response.json({
      access_token: "concurrent-access.test",
      refresh_token: "concurrent-refresh.test",
      workspace_id: "concurrent-workspace",
      workspace_name: "Concurrent workspace",
      bot_id: "concurrent-bot",
    }));
    const first = await firstPromise;
    assert.match(await first.text(), /درخواست اتصال دریافت شد/);
    assert.equal(env.OAUTH_DB.oauthAttempts.get(attemptId).status, "READY");
  });
});

test("Worker validation and rate limits reject malformed OAuth requests before storage", async () => {
  const env = createEnv();
  const token = await appSession(env, "google-subject-validation");
  const validStateHash = await sha256Base64Url("s".repeat(43));
  const validVerifierHash = await sha256Base64Url("v".repeat(43));
  const invalidRequests = [
    new Request("https://worker.example.test/v1/notion/oauth/attempts", { method: "POST", body: "{}", headers: bearer(token) }),
    jsonRequest("/v1/notion/oauth/attempts", { requestId: "invalid", stateHash: validStateHash, verifierHash: validVerifierHash }, token),
    jsonRequest("/v1/notion/oauth/attempts", { requestId: crypto.randomUUID(), stateHash: "short", verifierHash: validVerifierHash }, token),
    jsonRequest("/v1/notion/oauth/attempts", { requestId: crypto.randomUUID(), stateHash: validStateHash, verifierHash: "short" }, token),
  ];
  for (const request of invalidRequests) {
    const response = await worker.fetch(request, env);
    assert.equal(response.status, 400);
    const body = await response.json();
    assert.equal(body.code, "INVALID_REQUEST");
    assert.ok(body.requestId);
    assert.equal(body.message, "INVALID_REQUEST");
  }
  assert.equal(env.OAUTH_DB.oauthAttempts.size, 0);

  const oversized = new Request("https://worker.example.test/v1/notion/oauth/attempts", {
    method: "POST",
    headers: { ...bearer(token), "content-type": "application/json", "content-length": "20000" },
    body: "{}",
  });
  const oversizedResponse = await worker.fetch(oversized, env);
  assert.equal(oversizedResponse.status, 413);
  assert.equal((await oversizedResponse.json()).code, "REQUEST_TOO_LARGE");

  env.OAUTH_ATTEMPT_LIMITER = { limit: async () => ({ success: false }) };
  const limited = await createAttempt(env, token);
  assert.equal(limited.response.status, 429);
  assert.equal(limited.response.headers.get("retry-after"), "60");
  assert.equal((await limited.response.json()).code, "RATE_LIMITED");
  assert.equal(env.OAUTH_DB.oauthAttempts.size, 0);
});

test("HTTP Notion refresh is idempotent, bound to the account, and erased after acknowledgement", async () => {
  const env = createEnv();
  const token = await appSession(env, "google-subject-refresh");
  const credentials = {
    accessToken: "original-access.test",
    refreshToken: "original-refresh.test",
    workspaceId: "workspace-refresh",
    workspaceName: "Refresh workspace",
    botId: "notion-bot-refresh",
    oauthClientId: env.NOTION_PUBLIC_CLIENT_ID,
  };
  const connectionHandle = await issueConnectionHandle("google-subject-refresh", credentials, env);
  const requestId = crypto.randomUUID();
  const body = { requestId, ...credentials, connectionHandle };
  let refreshCount = 0;

  await withFetch(async (url, init) => {
    refreshCount += 1;
    assert.equal(String(url), "https://api.notion.com/v1/oauth/token");
    assert.equal(init.headers.Authorization, `Basic ${btoa(`${env.NOTION_PUBLIC_CLIENT_ID}:${env.NOTION_PUBLIC_CLIENT_SECRET}`)}`);
    assert.deepEqual(JSON.parse(init.body), {
      grant_type: "refresh_token",
      refresh_token: "original-refresh.test",
    });
    return Response.json({
      access_token: "rotated-access.test",
      refresh_token: "rotated-refresh.test",
    });
  }, async () => {
    const first = await worker.fetch(jsonRequest("/v1/notion/tokens/refresh", body, token), env);
    assert.equal(first.status, 200);
    const result = await first.json();
    assert.equal(result.requestId, requestId);
    assert.equal(result.credentials.accessToken, "rotated-access.test");
    assert.equal(result.credentials.refreshToken, "rotated-refresh.test");
    assert.ok(result.credentials.connectionHandle);
    assert.equal(first.headers.get("cache-control"), "no-store");

    const replay = await worker.fetch(jsonRequest("/v1/notion/tokens/refresh", body, token), env);
    assert.equal(replay.status, 200);
    assert.deepEqual(await replay.json(), result);
    assert.equal(refreshCount, 1, "retry returns the encrypted saved result without refreshing twice");

    const otherHandle = await issueConnectionHandle("google-subject-refresh", {
      ...credentials,
      refreshToken: "different-refresh.test",
    }, env);
    const conflict = await worker.fetch(jsonRequest("/v1/notion/tokens/refresh", {
      ...body,
      refreshToken: "different-refresh.test",
      connectionHandle: otherHandle,
    }, token), env);
    assert.equal(conflict.status, 409);
    assert.equal((await conflict.json()).code, "IDEMPOTENCY_CONFLICT");

    const ack = await worker.fetch(new Request(
      `https://worker.example.test/v1/notion/tokens/refresh/${requestId}/ack`,
      { method: "POST", headers: bearer(token) },
    ), env);
    assert.equal(ack.status, 204);
    assert.equal((await worker.fetch(new Request(
      `https://worker.example.test/v1/notion/tokens/refresh/${requestId}/ack`,
      { method: "POST", headers: bearer(token) },
    ), env)).status, 204);
    const stored = env.OAUTH_DB.refreshOperations.get(`google-subject-refresh:${requestId}`);
    assert.equal(stored.status, "ACKED");
    assert.equal(stored.encrypted_result, null);

    const afterAck = await worker.fetch(jsonRequest("/v1/notion/tokens/refresh", body, token), env);
    assert.equal(afterAck.status, 409);
    assert.equal((await afterAck.json()).code, "REFRESH_RESULT_ACKNOWLEDGED");
  });
});

test("Notion revoke verifies account ownership, preserves the issuing OAuth client, and hides provider failures", async () => {
  const env = createEnv();
  const ownerToken = await appSession(env, "google-subject-revoke-owner");
  const otherToken = await appSession(env, "google-subject-revoke-other");
  const accessToken = "notion-access-to-revoke.test";
  const connectionHandle = await issueConnectionHandle("google-subject-revoke-owner", {
    accessToken,
    refreshToken: "notion-refresh-for-handle.test",
    workspaceId: "revoke-workspace",
    workspaceName: "Revoke workspace",
    botId: "revoke-bot",
    oauthClientId: env.NOTION_PUBLIC_CLIENT_ID,
  }, env);
  const body = { accessToken, connectionHandle };
  let revokeCalls = 0;

  await withFetch(async (url, init) => {
    revokeCalls++;
    assert.equal(String(url), "https://api.notion.com/v1/oauth/revoke");
    assert.equal(init.headers.Authorization, `Basic ${btoa(`${env.NOTION_PUBLIC_CLIENT_ID}:${env.NOTION_PUBLIC_CLIENT_SECRET}`)}`);
    assert.deepEqual(JSON.parse(init.body), { token: accessToken });
    return new Response(null, { status: 204 });
  }, async () => {
    const success = await worker.fetch(jsonRequest("/v1/notion/tokens/revoke", body, ownerToken), env);
    assert.equal(success.status, 204);

    const wrongOwner = await worker.fetch(jsonRequest("/v1/notion/tokens/revoke", body, otherToken), env);
    assert.equal(wrongOwner.status, 401);
    assert.equal((await wrongOwner.json()).code, "CONNECTION_CREDENTIAL_MISMATCH");
    assert.equal(revokeCalls, 1, "a different Google account cannot revoke another account's Notion token");

    const tampered = await worker.fetch(jsonRequest("/v1/notion/tokens/revoke", {
      ...body,
      connectionHandle: `${connectionHandle}tampered`,
    }, ownerToken), env);
    assert.equal(tampered.status, 401);
    assert.equal((await tampered.json()).code, "INVALID_CONNECTION_HANDLE");
    assert.equal(revokeCalls, 1, "a tampered connection handle is rejected before provider access");
  });

  let rejectedRevokes = 0;
  await withFetch(async () => {
    rejectedRevokes++;
    return new Response(JSON.stringify({ error: "sensitive provider body" }), { status: 400 });
  }, async () => {
    const failed = await worker.fetch(jsonRequest("/v1/notion/tokens/revoke", body, ownerToken), env);
    assert.equal(failed.status, 502);
    const failureBody = await failed.json();
    assert.equal(failureBody.code, "REVOKE_NOT_CONFIRMED");
    assert.doesNotMatch(JSON.stringify(failureBody), /sensitive provider body/);
  });
  assert.equal(revokeCalls, 1, "only the successful request reached Notion");
  assert.equal(rejectedRevokes, 1, "the provider rejection was handled without exposing its response body");
});

test("100,000 deterministic identifier cases enforce digest and UUID boundaries", () => {
  const casesPerGroup = 25_000;
  const alphabet = "abcdefghijklmnopqrstuvwxyz0123456789_-";
  let checks = 0;

  for (let index = 0; index < casesPerGroup; index += 1) {
    let digest = "";
    let seed = index + 1;
    while (digest.length < 43) {
      digest += alphabet[seed % alphabet.length];
      seed = Math.floor(seed / alphabet.length) + index + 1;
    }
    digest = digest.slice(0, 43);
    assert.equal(isDigest(digest), true, `valid digest case ${index}`);
    checks += 1;
  }

  for (let index = 0; index < casesPerGroup; index += 1) {
    let digest = "";
    let seed = index + 1;
    while (digest.length < 43) {
      digest += alphabet[seed % alphabet.length];
      seed = Math.floor(seed / alphabet.length) + index + 1;
    }
    const malformed = `${digest.slice(0, 42)}!`;
    assert.equal(isDigest(malformed), false, `invalid digest case ${index}`);
    checks += 1;
  }

  for (let index = 0; index < casesPerGroup; index += 1) {
    const suffix = index.toString(16).padStart(12, "0");
    const uuid = `${index.toString(16).padStart(8, "0")}-1234-4abc-8def-${suffix}`;
    assert.equal(isUuid(uuid), true, `valid UUID case ${index}`);
    checks += 1;
  }

  for (let index = 0; index < casesPerGroup; index += 1) {
    const suffix = index.toString(16).padStart(12, "0");
    const version = `${index.toString(16).padStart(8, "0")}-1234-0abc-8def-${suffix}`;
    const variant = `${index.toString(16).padStart(8, "0")}-1234-4abc-7def-${suffix}`;
    assert.equal(isUuid(index % 2 === 0 ? version : variant), false, `invalid UUID case ${index}`);
    checks += 1;
  }

  assert.equal(checks, 100_000);
});

class MemoryD1 {
  oauthAttempts = new Map();
  refreshOperations = new Map();

  prepare(sql) {
    return new MemoryStatement(this, sql);
  }

  async batch(statements) {
    const results = [];
    for (const statement of statements) results.push(await statement.run());
    return results;
  }
}

class MemoryStatement {
  constructor(database, sql) {
    this.database = database;
    this.sql = sql.replace(/\s+/g, " ").trim();
    this.values = [];
  }

  bind(...values) {
    this.values = values;
    return this;
  }

  async first() {
    const { sql, values, database } = this;
    if (sql.includes("FROM oauth_attempts WHERE google_sub = ? AND request_id = ?")) {
      return clone([...database.oauthAttempts.values()].find((row) => row.google_sub === values[0] && row.request_id === values[1]) ?? null);
    }
    if (sql.includes("FROM oauth_attempts WHERE state_hash = ?")) {
      return clone([...database.oauthAttempts.values()].find((row) => row.state_hash === values[0]) ?? null);
    }
    if (sql.includes("FROM oauth_attempts WHERE attempt_id = ? AND google_sub = ?")) {
      const row = database.oauthAttempts.get(values[0]);
      return clone(row?.google_sub === values[1] ? row : null);
    }
    if (sql.includes("FROM oauth_attempts WHERE attempt_id = ?")) {
      return clone(database.oauthAttempts.get(values[0]) ?? null);
    }
    if (sql.includes("FROM refresh_operations WHERE google_sub = ? AND request_id = ?")) {
      return clone(database.refreshOperations.get(`${values[0]}:${values[1]}`) ?? null);
    }
    throw new Error(`Unsupported fake D1 SELECT: ${sql}`);
  }

  async run() {
    const { sql, values, database } = this;
    if (sql.startsWith("INSERT OR IGNORE INTO oauth_attempts")) {
      const [attemptId, googleSub, requestId, stateHash, verifierHash, attemptExpiresAt, idempotencyExpiresAt, createdAt, updatedAt, notionClientId] = values;
      const duplicate = [...database.oauthAttempts.values()].some((row) =>
        (row.google_sub === googleSub && row.request_id === requestId) || row.state_hash === stateHash,
      );
      if (duplicate) return result(0);
      database.oauthAttempts.set(attemptId, {
        attempt_id: attemptId,
        google_sub: googleSub,
        request_id: requestId,
        state_hash: stateHash,
        verifier_hash: verifierHash,
        status: "PENDING",
        failure_code: null,
        attempt_expires_at: attemptExpiresAt,
        idempotency_expires_at: idempotencyExpiresAt,
        exchange_lease_id: null,
        exchange_lease_until: null,
        handoff_expires_at: null,
        encrypted_bundle: null,
        encryption_nonce: null,
        created_at: createdAt,
        updated_at: updatedAt,
        notion_client_id: notionClientId,
      });
      return result(1);
    }
    if (sql.startsWith("UPDATE oauth_attempts SET status = ?, failure_code = ?, exchange_lease_id = NULL")) {
      const [status, failureCode, updatedAt, attemptId, leaseId] = values;
      const row = database.oauthAttempts.get(attemptId);
      if (!row || row.status !== "EXCHANGING" || row.exchange_lease_id !== leaseId) return result(0);
      Object.assign(row, { status, failure_code: failureCode, exchange_lease_id: null, exchange_lease_until: null, updated_at: updatedAt });
      return result(1);
    }
    if (sql.startsWith("UPDATE oauth_attempts SET status = 'EXCHANGING'")) {
      const [leaseId, leaseUntil, updatedAt, attemptId, now] = values;
      const row = database.oauthAttempts.get(attemptId);
      if (!row || row.status !== "PENDING" || row.attempt_expires_at <= now) return result(0);
      Object.assign(row, { status: "EXCHANGING", exchange_lease_id: leaseId, exchange_lease_until: leaseUntil, updated_at: updatedAt });
      return result(1);
    }
    if (sql.startsWith("UPDATE oauth_attempts SET status = 'EXCHANGE_OUTCOME_UNKNOWN'") && sql.includes("WHERE status = 'EXCHANGING' AND exchange_lease_until <= ?")) {
      const [updatedAt, now] = values;
      let changes = 0;
      for (const row of database.oauthAttempts.values()) {
        if (row.status !== "EXCHANGING" || row.exchange_lease_until > now) continue;
        Object.assign(row, { status: "EXCHANGE_OUTCOME_UNKNOWN", failure_code: "EXCHANGE_OUTCOME_UNKNOWN", exchange_lease_id: null, exchange_lease_until: null, updated_at: updatedAt });
        changes++;
      }
      return result(changes);
    }
    if (sql.startsWith("UPDATE oauth_attempts SET status = 'EXPIRED', updated_at = ? WHERE status = 'PENDING'")) {
      const [updatedAt, now] = values;
      let changes = 0;
      for (const row of database.oauthAttempts.values()) {
        if (row.status !== "PENDING" || row.attempt_expires_at > now) continue;
        Object.assign(row, { status: "EXPIRED", updated_at: updatedAt });
        changes++;
      }
      return result(changes);
    }
    if (sql.startsWith("UPDATE oauth_attempts SET status = 'EXPIRED', encrypted_bundle = NULL") && sql.includes("WHERE status = 'READY' AND handoff_expires_at <= ?")) {
      const [updatedAt, now] = values;
      let changes = 0;
      for (const row of database.oauthAttempts.values()) {
        if (row.status !== "READY" || row.handoff_expires_at > now) continue;
        Object.assign(row, { status: "EXPIRED", encrypted_bundle: null, encryption_nonce: null, updated_at: updatedAt });
        changes++;
      }
      return result(changes);
    }
    if (sql.startsWith("UPDATE oauth_attempts SET status = 'READY'")) {
      const [handoffExpiresAt, encryptedBundle, encryptionNonce, updatedAt, attemptId, leaseId, now] = values;
      const row = database.oauthAttempts.get(attemptId);
      if (!row || row.status !== "EXCHANGING" || row.exchange_lease_id !== leaseId || row.exchange_lease_until <= now) return result(0);
      Object.assign(row, { status: "READY", failure_code: null, exchange_lease_id: null, exchange_lease_until: null, handoff_expires_at: handoffExpiresAt, encrypted_bundle: encryptedBundle, encryption_nonce: encryptionNonce, updated_at: updatedAt });
      return result(1);
    }
    if (sql.startsWith("UPDATE oauth_attempts SET status = 'EXCHANGE_OUTCOME_UNKNOWN'")) {
      const [updatedAt, attemptId, now] = values;
      const row = database.oauthAttempts.get(attemptId);
      if (!row || row.status !== "EXCHANGING" || row.exchange_lease_until > now) return result(0);
      Object.assign(row, { status: "EXCHANGE_OUTCOME_UNKNOWN", failure_code: "EXCHANGE_OUTCOME_UNKNOWN", exchange_lease_id: null, exchange_lease_until: null, updated_at: updatedAt });
      return result(1);
    }
    if (sql.startsWith("UPDATE oauth_attempts SET status = 'FAILED'")) {
      const [updatedAt, attemptId] = values;
      const row = database.oauthAttempts.get(attemptId);
      if (!row || row.status !== "PENDING") return result(0);
      const failureCode = sql.includes("failure_code = 'AUTHORIZATION_DENIED'")
        ? "AUTHORIZATION_DENIED"
        : "INVALID_CALLBACK";
      Object.assign(row, { status: "FAILED", failure_code: failureCode, updated_at: updatedAt });
      return result(1);
    }
    if (sql.startsWith("UPDATE oauth_attempts SET status = 'EXPIRED'")) {
      const [updatedAt, attemptId] = values;
      const row = database.oauthAttempts.get(attemptId);
      if (!row) return result(0);
      const validState = sql.includes("AND status = 'PENDING'") ? row.status === "PENDING"
        : sql.includes("AND status = 'READY'") ? row.status === "READY"
          : row.status === "PENDING";
      if (!validState) return result(0);
      Object.assign(row, { status: "EXPIRED", encrypted_bundle: null, encryption_nonce: null, updated_at: updatedAt });
      return result(1);
    }
    if (sql.startsWith("UPDATE oauth_attempts SET status = 'ACKED'")) {
      const [idempotencyExpiresAt, updatedAt, attemptId, googleSub] = values;
      const row = database.oauthAttempts.get(attemptId);
      if (!row || row.google_sub !== googleSub || row.status !== "READY") return result(0);
      Object.assign(row, { status: "ACKED", encrypted_bundle: null, encryption_nonce: null, idempotency_expires_at: idempotencyExpiresAt, updated_at: updatedAt });
      return result(1);
    }
    if (sql.startsWith("INSERT OR IGNORE INTO refresh_operations")) {
      const [googleSub, requestId, refreshTokenHash, leaseId, leaseUntil, idempotencyExpiresAt, createdAt, updatedAt] = values;
      const id = `${googleSub}:${requestId}`;
      if (database.refreshOperations.has(id)) return result(0);
      database.refreshOperations.set(id, {
        google_sub: googleSub,
        request_id: requestId,
        refresh_token_hash: refreshTokenHash,
        status: "PROCESSING",
        failure_code: null,
        lease_id: leaseId,
        lease_until: leaseUntil,
        result_expires_at: null,
        idempotency_expires_at: idempotencyExpiresAt,
        encrypted_result: null,
        encryption_nonce: null,
        created_at: createdAt,
        updated_at: updatedAt,
      });
      return result(1);
    }
    if (sql.startsWith("UPDATE refresh_operations SET status = 'READY'")) {
      const [resultExpiresAt, encryptedResult, encryptionNonce, updatedAt, googleSub, requestId, leaseId, now] = values;
      const row = database.refreshOperations.get(`${googleSub}:${requestId}`);
      if (!row || row.status !== "PROCESSING" || row.lease_id !== leaseId || row.lease_until <= now) return result(0);
      Object.assign(row, { status: "READY", failure_code: null, lease_id: null, lease_until: null, result_expires_at: resultExpiresAt, encrypted_result: encryptedResult, encryption_nonce: encryptionNonce, updated_at: updatedAt });
      return result(1);
    }
    if (sql.startsWith("UPDATE refresh_operations SET status = 'REFRESH_OUTCOME_UNKNOWN'") && sql.includes("WHERE status = 'PROCESSING' AND lease_until <= ?")) {
      const [updatedAt, now] = values;
      let changes = 0;
      for (const row of database.refreshOperations.values()) {
        if (row.status !== "PROCESSING" || row.lease_until > now) continue;
        Object.assign(row, { status: "REFRESH_OUTCOME_UNKNOWN", failure_code: "REFRESH_RESULT_UNCERTAIN", lease_id: null, lease_until: null, updated_at: updatedAt });
        changes++;
      }
      return result(changes);
    }
    if (sql.startsWith("UPDATE refresh_operations SET status = 'EXPIRED', encrypted_result = NULL") && sql.includes("WHERE status = 'READY' AND result_expires_at <= ?")) {
      const [updatedAt, now] = values;
      let changes = 0;
      for (const row of database.refreshOperations.values()) {
        if (row.status !== "READY" || row.result_expires_at > now) continue;
        Object.assign(row, { status: "EXPIRED", encrypted_result: null, encryption_nonce: null, updated_at: updatedAt });
        changes++;
      }
      return result(changes);
    }
    if (sql.startsWith("UPDATE refresh_operations SET status = 'ACKED'")) {
      const [updatedAt, googleSub, requestId] = values;
      const row = database.refreshOperations.get(`${googleSub}:${requestId}`);
      if (!row || row.status !== "READY") return result(0);
      Object.assign(row, { status: "ACKED", encrypted_result: null, encryption_nonce: null, updated_at: updatedAt });
      return result(1);
    }
    if (sql.startsWith("DELETE FROM oauth_attempts WHERE idempotency_expires_at <= ?")) {
      const [now] = values;
      let changes = 0;
      for (const [attemptId, row] of database.oauthAttempts) {
        if (row.idempotency_expires_at > now) continue;
        database.oauthAttempts.delete(attemptId);
        changes++;
      }
      return result(changes);
    }
    if (sql.startsWith("DELETE FROM refresh_operations WHERE idempotency_expires_at <= ?")) {
      const [now] = values;
      let changes = 0;
      for (const [operationId, row] of database.refreshOperations) {
        if (row.idempotency_expires_at > now) continue;
        database.refreshOperations.delete(operationId);
        changes++;
      }
      return result(changes);
    }
    throw new Error(`Unsupported fake D1 write: ${sql}`);
  }
}

function clone(value) {
  return value === null ? null : structuredClone(value);
}

function result(changes) {
  return { success: true, meta: { changes } };
}
