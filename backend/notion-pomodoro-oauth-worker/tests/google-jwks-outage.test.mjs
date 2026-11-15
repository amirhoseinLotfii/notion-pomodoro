import assert from "node:assert/strict";
import test from "node:test";
import { SignJWT, generateKeyPair } from "jose";
import { ApiError } from "../src/http.ts";
import { verifyGoogleIdToken } from "../src/security.ts";

test("Google JWK network failure is retryable and does not become an invalid-user response", async () => {
  const { privateKey } = await generateKeyPair("RS256");
  const now = Math.floor(Date.now() / 1000);
  const token = await new SignJWT({
    iss: "https://accounts.google.com",
    aud: "google-client.test",
    sub: "google-subject-test",
    iat: now,
    exp: now + 300,
  })
    .setProtectedHeader({ alg: "RS256", kid: "jwk-outage-test", typ: "JWT" })
    .sign(privateKey);

  const originalFetch = globalThis.fetch;
  globalThis.fetch = async () => { throw new TypeError("private DNS resolution detail"); };
  try {
    await assert.rejects(
      verifyGoogleIdToken(token, { GOOGLE_OAUTH_CLIENT_ID: "google-client.test" }),
      (error) => error instanceof ApiError
        && error.status === 503
        && error.code === "AUTH_PROVIDER_UNAVAILABLE"
        && error.retryable
        && !error.message.includes("private DNS"),
    );
  } finally {
    globalThis.fetch = originalFetch;
  }
});
