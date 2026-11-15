import assert from "node:assert/strict";
import test from "node:test";
import { SignJWT, exportJWK, generateKeyPair } from "jose";
import { isUuid } from "../src/http.ts";
import worker from "../src/index.ts";

test("Worker hides unexpected session-signing failures behind a correlated internal error", async () => {
  const { publicKey, privateKey } = await generateKeyPair("RS256");
  const kid = "google-worker-internal-error";
  const jwk = await exportJWK(publicKey);
  Object.assign(jwk, { kid, alg: "RS256", use: "sig" });
  const now = Math.floor(Date.now() / 1000);
  const token = await new SignJWT({
    iss: "https://accounts.google.com",
    aud: "google-client.test",
    sub: "google-subject-test",
    iat: now,
    exp: now + 300,
  })
    .setProtectedHeader({ alg: "RS256", kid, typ: "JWT" })
    .sign(privateKey);

  const originalFetch = globalThis.fetch;
  globalThis.fetch = async (url) => {
    assert.equal(String(url), "https://www.googleapis.com/oauth2/v3/certs");
    return new Response(JSON.stringify({ keys: [jwk] }), {
      status: 200,
      headers: { "content-type": "application/json", "cache-control": "public, max-age=3600" },
    });
  };
  try {
    const response = await worker.fetch(new Request("https://worker.example.test/v1/auth/session", {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ googleIdToken: token }),
    }), {
      GOOGLE_OAUTH_CLIENT_ID: "google-client.test",
      AUTH_SESSION_LIMITER: { limit: async () => ({ success: true }) },
      AUTH_SESSION_SIGNING_KEY: "invalid-key-size",
      APP_SESSION_ISSUER: "notion-pomodoro-test",
      APP_SESSION_AUDIENCE: "notion-pomodoro-desktop-test",
    });

    assert.equal(response.status, 500);
    const body = await response.json();
    assert.equal(body.code, "INTERNAL_ERROR");
    assert.equal(body.retryable, false);
    assert.ok(isUuid(body.requestId));
    assert.doesNotMatch(JSON.stringify(body), /invalid-key-size|Worker signing/);
  } finally {
    globalThis.fetch = originalFetch;
  }
});
