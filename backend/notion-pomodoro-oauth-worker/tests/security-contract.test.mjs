import assert from "node:assert/strict";
import test from "node:test";
import { SignJWT } from "jose";
import { ApiError } from "../src/http.ts";
import {
  decryptJson,
  encryptJson,
  issueAppSession,
  issueConnectionHandle,
  requireAppSession,
  verifyAppSession,
  verifyConnectionHandle,
} from "../src/security.ts";

function key(byte) {
  return Buffer.from(new Uint8Array(32).fill(byte)).toString("base64url");
}

function createEnv() {
  return {
    AUTH_SESSION_SIGNING_KEY: key(11),
    CONNECTION_HANDLE_SIGNING_KEY: key(12),
    HANDOFF_ENCRYPTION_KEY: key(13),
    APP_SESSION_ISSUER: "notion-pomodoro-security-test",
    APP_SESSION_AUDIENCE: "notion-pomodoro-desktop-test",
    NOTION_CLIENT_ID: "legacy-notion-client.test",
  };
}

function assertCode(error, status, code) {
  return error instanceof ApiError && error.status === status && error.code === code;
}

test("application sessions verify their owner, reject malformed headers, tampering, expiry, and wrong keys", async (t) => {
  const env = createEnv();
  const issued = await issueAppSession("google-subject-1", env);
  assert.equal(await verifyAppSession(issued.token, env), "google-subject-1");
  assert.ok(Number.isFinite(Date.parse(issued.expiresAt)));

  const request = new Request("https://worker.example.test/resource", {
    headers: { authorization: `Bearer ${issued.token}` },
  });
  assert.equal(await requireAppSession(request, env), "google-subject-1");

  const invalidHeaders = [
    ["missing", undefined],
    ["wrong scheme case", `bearer ${issued.token}`],
    ["extra whitespace", `Bearer  ${issued.token}`],
    ["trailing data", `Bearer ${issued.token} extra`],
    ["invalid token alphabet", "Bearer token/with/slash"],
  ];
  for (const [name, authorization] of invalidHeaders) {
    await t.test(`rejects ${name} authorization`, async () => {
      const headers = new Headers();
      if (authorization !== undefined) headers.set("authorization", authorization);
      const invalidRequest = new Request("https://worker.example.test/resource", { headers });
      await assert.rejects(requireAppSession(invalidRequest, env), (error) => assertCode(error, 401, "SESSION_EXPIRED"));
    });
  }

  const [header, payload, signature] = issued.token.split(".");
  const changedSignature = `${signature[0] === "a" ? "b" : "a"}${signature.slice(1)}`;
  const tampered = `${header}.${payload}.${changedSignature}`;
  await assert.rejects(verifyAppSession(tampered, env), (error) => assertCode(error, 401, "SESSION_EXPIRED"));
  await assert.rejects(verifyAppSession(issued.token, { ...env, AUTH_SESSION_SIGNING_KEY: key(99) }), (error) => assertCode(error, 401, "SESSION_EXPIRED"));

  const now = Math.floor(Date.now() / 1000);
  const expired = await new SignJWT({})
    .setProtectedHeader({ alg: "HS256", typ: "JWT" })
    .setIssuer(env.APP_SESSION_ISSUER)
    .setAudience(env.APP_SESSION_AUDIENCE)
    .setSubject("google-subject-1")
    .setIssuedAt(now - 1800)
    .setExpirationTime(now - 1200)
    .sign(Buffer.from(env.AUTH_SESSION_SIGNING_KEY, "base64url"));
  await assert.rejects(verifyAppSession(expired, env), (error) => assertCode(error, 401, "SESSION_EXPIRED"));

  const wrongAudience = await new SignJWT({})
    .setProtectedHeader({ alg: "HS256", typ: "JWT" })
    .setIssuer(env.APP_SESSION_ISSUER)
    .setAudience("another-client")
    .setSubject("google-subject-1")
    .setIssuedAt(now)
    .setExpirationTime(now + 60)
    .sign(Buffer.from(env.AUTH_SESSION_SIGNING_KEY, "base64url"));
  await assert.rejects(verifyAppSession(wrongAudience, env), (error) => assertCode(error, 401, "SESSION_EXPIRED"));
});

test("connection handles bind the Google account and both Notion credentials", async () => {
  const env = createEnv();
  const credentials = {
    accessToken: "notion-access-1.test",
    refreshToken: "notion-refresh-1.test",
    workspaceId: "workspace-1",
    workspaceName: "Workspace 1",
    botId: "bot-1",
    oauthClientId: "public-notion-client.test",
  };
  const handle = await issueConnectionHandle("google-subject-1", credentials, env);

  assert.deepEqual(await verifyConnectionHandle(
    "google-subject-1",
    credentials.accessToken,
    credentials.refreshToken,
    handle,
    env,
  ), {
    workspaceId: credentials.workspaceId,
    workspaceName: credentials.workspaceName,
    botId: credentials.botId,
    oauthClientId: credentials.oauthClientId,
  });

  const mismatches = [
    ["different Google account", "google-subject-2", credentials.accessToken, credentials.refreshToken],
    ["different access token", "google-subject-1", "other-access.test", credentials.refreshToken],
    ["different refresh token", "google-subject-1", credentials.accessToken, "other-refresh.test"],
  ];
  for (const [name, subject, accessToken, refreshToken] of mismatches) {
    await assert.rejects(
      verifyConnectionHandle(subject, accessToken, refreshToken, handle, env),
      (error) => assertCode(error, 401, "CONNECTION_CREDENTIAL_MISMATCH"),
      name,
    );
  }

  await assert.rejects(
    verifyConnectionHandle("google-subject-1", credentials.accessToken, credentials.refreshToken, `${handle}x`, env),
    (error) => assertCode(error, 401, "INVALID_CONNECTION_HANDLE"),
  );
  await assert.rejects(
    verifyConnectionHandle("google-subject-1", credentials.accessToken, credentials.refreshToken, handle, {
      ...env,
      CONNECTION_HANDLE_SIGNING_KEY: key(88),
    }),
    (error) => assertCode(error, 401, "INVALID_CONNECTION_HANDLE"),
  );

  const legacyHandle = await issueConnectionHandle("google-subject-1", {
    ...credentials,
    oauthClientId: undefined,
  }, env);
  const legacy = await verifyConnectionHandle(
    "google-subject-1",
    credentials.accessToken,
    undefined,
    legacyHandle,
    env,
  );
  assert.equal(legacy.oauthClientId, env.NOTION_CLIENT_ID);
});

test("AES-GCM handoffs decrypt only with the original key, nonce, and associated data", async () => {
  const env = createEnv();
  const payload = {
    accessToken: "sensitive-access.test",
    workspaceId: "workspace-a",
    nested: { count: 3 },
  };
  const encrypted = await encryptJson(payload, "attempt-1:google-1:expires-1", env);
  assert.notEqual(encrypted.ciphertext, JSON.stringify(payload));
  assert.deepEqual(await decryptJson(
    encrypted.ciphertext,
    encrypted.nonce,
    "attempt-1:google-1:expires-1",
    env,
  ), payload);

  await assert.rejects(decryptJson(
    encrypted.ciphertext,
    encrypted.nonce,
    "attempt-2:google-1:expires-1",
    env,
  ));

  const changedCiphertext = `${encrypted.ciphertext[0] === "A" ? "B" : "A"}${encrypted.ciphertext.slice(1)}`;
  await assert.rejects(decryptJson(
    changedCiphertext,
    encrypted.nonce,
    "attempt-1:google-1:expires-1",
    env,
  ));

  const wrongNonce = `${encrypted.nonce[0] === "A" ? "B" : "A"}${encrypted.nonce.slice(1)}`;
  await assert.rejects(decryptJson(
    encrypted.ciphertext,
    wrongNonce,
    "attempt-1:google-1:expires-1",
    env,
  ));
});
