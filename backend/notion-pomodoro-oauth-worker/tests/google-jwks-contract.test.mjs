import assert from "node:assert/strict";
import test from "node:test";
import { SignJWT, exportJWK, generateKeyPair } from "jose";
import { ApiError, isUuid } from "../src/http.ts";
import worker from "../src/index.ts";
import { verifyGoogleIdToken } from "../src/security.ts";

const env = {
  GOOGLE_OAUTH_CLIENT_ID: "desktop-client-id.test",
  AUTH_SESSION_SIGNING_KEY: Buffer.from(new Uint8Array(32).fill(21)).toString("base64url"),
  APP_SESSION_ISSUER: "notion-pomodoro-google-test",
  APP_SESSION_AUDIENCE: "notion-pomodoro-desktop-test",
  AUTH_SESSION_LIMITER: { limit: async () => ({ success: true }) },
};

async function withFetch(handler, action) {
  const originalFetch = globalThis.fetch;
  globalThis.fetch = handler;
  try {
    return await action();
  } finally {
    globalThis.fetch = originalFetch;
  }
}

async function makeToken(privateKey, kid, overrides = {}, omitted = []) {
  const now = Math.floor(Date.now() / 1000);
  const claims = {
    iss: "https://accounts.google.com",
    aud: env.GOOGLE_OAUTH_CLIENT_ID,
    sub: "google-subject-security-test",
    iat: now,
    exp: now + 300,
    ...overrides,
  };
  for (const claim of omitted) delete claims[claim];
  return new SignJWT(claims)
    .setProtectedHeader({ alg: "RS256", kid, typ: "JWT" })
    .sign(privateKey);
}

function assertInvalidGoogleToken(error) {
  return error instanceof ApiError && error.status === 401 && error.code === "INVALID_GOOGLE_TOKEN";
}

test("Google identity verification accepts only valid RS256 keys, issuer, audience, age, and claims", async (t) => {
  const { publicKey, privateKey } = await generateKeyPair("RS256");
  const kid = "google-test-key-1";
  const publicJwk = await exportJWK(publicKey);
  Object.assign(publicJwk, { kid, alg: "RS256", use: "sig" });
  let jwksRequests = 0;

  await withFetch(async (url) => {
    jwksRequests += 1;
    assert.equal(String(url), "https://www.googleapis.com/oauth2/v3/certs");
    return new Response(JSON.stringify({ keys: [publicJwk] }), {
      status: 200,
      headers: { "content-type": "application/json", "cache-control": "public, max-age=3600" },
    });
  }, async () => {
    const valid = await makeToken(privateKey, kid);
    assert.equal(await verifyGoogleIdToken(valid, env), "google-subject-security-test");

    const invalidClaims = [
      ["wrong issuer", { iss: "https://attacker.example.test" }, []],
      ["wrong OAuth audience", { aud: "another-desktop-client.test" }, []],
      ["expired token", { iat: Math.floor(Date.now() / 1000) - 1800, exp: Math.floor(Date.now() / 1000) - 1200 }, []],
      ["token older than the accepted age", { iat: Math.floor(Date.now() / 1000) - 1200, exp: Math.floor(Date.now() / 1000) + 1200 }, []],
      ["missing subject", {}, ["sub"]],
      ["missing issued-at", {}, ["iat"]],
      ["missing expiry", {}, ["exp"]],
      ["invalid subject type", { sub: 42 }, []],
    ];
    for (const [name, overrides, omitted] of invalidClaims) {
      await t.test(name, async () => {
        const token = await makeToken(privateKey, kid, overrides, omitted);
        await assert.rejects(verifyGoogleIdToken(token, env), assertInvalidGoogleToken);
      });
    }

    const { privateKey: wrongPrivateKey } = await generateKeyPair("RS256");
    const badSignature = await makeToken(wrongPrivateKey, kid);
    await assert.rejects(verifyGoogleIdToken(badSignature, env), assertInvalidGoogleToken);

    const badAlgorithm = await new SignJWT({
      iss: "https://accounts.google.com",
      aud: env.GOOGLE_OAUTH_CLIENT_ID,
      sub: "google-subject-security-test",
      iat: Math.floor(Date.now() / 1000),
      exp: Math.floor(Date.now() / 1000) + 300,
    })
      .setProtectedHeader({ alg: "HS256", kid, typ: "JWT" })
      .sign(new TextEncoder().encode("not-a-Google-RSA-key"));
    await assert.rejects(verifyGoogleIdToken(badAlgorithm, env), assertInvalidGoogleToken);

    const unknownKey = await makeToken(privateKey, "untrusted-key-id");
    await assert.rejects(verifyGoogleIdToken(unknownKey, env), assertInvalidGoogleToken);
  });

  assert.ok(jwksRequests >= 1, "verification loads public keys from the expected JWKS endpoint");
});

test("Worker health and route errors are stable, sanitized, and carry request IDs", async () => {
  const health = await worker.fetch(new Request("https://worker.example.test/health/"), {});
  assert.equal(health.status, 200);
  assert.deepEqual(await health.json(), { status: "ok" });
  assert.equal(health.headers.get("cache-control"), "no-store");

  const notFoundRequests = [
    new Request("https://worker.example.test/missing"),
    new Request("https://worker.example.test/health", { method: "POST" }),
    new Request("https://worker.example.test/v1/auth/session", { method: "GET" }),
  ];
  for (const request of notFoundRequests) {
    const response = await worker.fetch(request, {});
    assert.equal(response.status, 404);
    assert.equal(response.headers.get("cache-control"), "no-store");
    const body = await response.json();
    assert.equal(body.code, "NOT_FOUND");
    assert.ok(isUuid(body.requestId));
    assert.equal(body.message, body.code);
    assert.equal(body.retryable, false);
  }
});

test("Worker serializes rate-limit failures and never reflects provider or limiter text", async () => {
  const response = await worker.fetch(new Request("https://worker.example.test/v1/auth/session", {
    method: "POST",
    headers: { "content-type": "application/json", "cf-connecting-ip": "203.0.113.7" },
    body: JSON.stringify({ googleIdToken: "not-read-when-rate-limited" }),
  }), {
    AUTH_SESSION_LIMITER: { limit: async ({ key }) => {
      assert.equal(key, "203.0.113.7");
      return { success: false };
    } },
  });

  assert.equal(response.status, 429);
  assert.equal(response.headers.get("retry-after"), "60");
  const body = await response.json();
  assert.equal(body.code, "RATE_LIMITED");
  assert.equal(body.retryable, true);
  assert.ok(isUuid(body.requestId));
  assert.doesNotMatch(JSON.stringify(body), /not-read-when-rate-limited/);
});

test("scheduled cleanup reports D1 batch failures instead of silently succeeding", async (t) => {
  const makeEnv = (batch) => ({
    OAUTH_DB: {
      prepare() {
        return { bind() { return this; } };
      },
      batch,
    },
  });

  await t.test("throws a stable error if D1 rejects the batch", async () => {
    await assert.rejects(
      worker.scheduled({}, makeEnv(async () => { throw new Error("private database detail"); })),
      (error) => error instanceof Error && error.message === "Scheduled D1 cleanup failed" && !error.message.includes("private"),
    );
  });

  await t.test("throws a stable error if D1 reports a failed statement", async () => {
    await assert.rejects(
      worker.scheduled({}, makeEnv(async (statements) => statements.map(() => ({ success: true })).map((result, index) =>
        index === 3 ? { success: false } : result,
      ))),
      (error) => error instanceof Error && error.message === "Scheduled D1 cleanup failed",
    );
  });
});
