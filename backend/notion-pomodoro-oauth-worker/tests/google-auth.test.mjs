import assert from "node:assert/strict";
import test from "node:test";
import {
  exchangeGoogleAuthorizationCode,
  GoogleUpstreamError,
  refreshGoogleIdToken,
} from "../src/google.ts";

const env = {
  GOOGLE_OAUTH_CLIENT_ID: "desktop-client-id.test",
  GOOGLE_OAUTH_CLIENT_SECRET: "desktop-client-secret.test",
};

async function withFetch(handler, action) {
  const originalFetch = globalThis.fetch;
  globalThis.fetch = handler;
  try {
    await action();
  } finally {
    globalThis.fetch = originalFetch;
  }
}

test("Google code exchange sends PKCE and the exact loopback redirect to Google", async () => {
  const redirectUri = "http://127.0.0.1:43123";
  let request;
  await withFetch(async (url, init) => {
    request = { url: String(url), init };
    return new Response(JSON.stringify({ id_token: "id-token.test", refresh_token: "refresh-token.test" }), { status: 200 });
  }, async () => {
    const result = await exchangeGoogleAuthorizationCode("auth-code.test", "v".repeat(43), redirectUri, env);
    assert.deepEqual(result, { idToken: "id-token.test", refreshToken: "refresh-token.test" });
  });

  assert.equal(request.url, "https://oauth2.googleapis.com/token");
  assert.equal(request.init.method, "POST");
  assert.equal(request.init.redirect, "manual");
  assert.equal(request.init.headers["Content-Type"], "application/x-www-form-urlencoded");
  const fields = new URLSearchParams(request.init.body);
  assert.equal(fields.get("client_id"), env.GOOGLE_OAUTH_CLIENT_ID);
  assert.equal(fields.get("client_secret"), env.GOOGLE_OAUTH_CLIENT_SECRET);
  assert.equal(fields.get("code"), "auth-code.test");
  assert.equal(fields.get("code_verifier"), "v".repeat(43));
  assert.equal(fields.get("redirect_uri"), redirectUri);
  assert.equal(fields.get("grant_type"), "authorization_code");
});

test("Google refresh sends its client secret without returning it", async () => {
  let request;
  await withFetch(async (url, init) => {
    request = { url: String(url), init };
    return new Response(JSON.stringify({ id_token: "refreshed-id-token.test" }), { status: 200 });
  }, async () => {
    const result = await refreshGoogleIdToken("stored-refresh-token.test", env);
    assert.deepEqual(result, { idToken: "refreshed-id-token.test" });
  });

  const fields = new URLSearchParams(request.init.body);
  assert.equal(fields.get("client_id"), env.GOOGLE_OAUTH_CLIENT_ID);
  assert.equal(fields.get("client_secret"), env.GOOGLE_OAUTH_CLIENT_SECRET);
  assert.equal(fields.get("refresh_token"), "stored-refresh-token.test");
  assert.equal(fields.get("grant_type"), "refresh_token");
});

test("Google rejection details are not exposed in the error", async () => {
  await withFetch(async () => new Response(JSON.stringify({ error_description: "sensitive provider detail" }), { status: 400 }), async () => {
    await assert.rejects(
      exchangeGoogleAuthorizationCode("auth-code.test", "v".repeat(43), "http://127.0.0.1:43123", env),
      (error) => error instanceof GoogleUpstreamError && error.outcome === "rejected" && !error.message.includes("sensitive"),
    );
  });
});
