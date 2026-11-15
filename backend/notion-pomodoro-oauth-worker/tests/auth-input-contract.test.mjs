import assert from "node:assert/strict";
import test from "node:test";
import worker from "../src/index.ts";
import { issueAppSession } from "../src/security.ts";

function createEnv(overrides = {}) {
  const allow = { limit: async () => ({ success: true }) };
  const db = {
    calls: 0,
    prepare() {
      this.calls += 1;
      return {
        bind() { return this; },
        first: async () => null,
      };
    },
  };
  return {
    OAUTH_DB: db,
    AUTH_SESSION_LIMITER: allow,
    OAUTH_ATTEMPT_LIMITER: allow,
    OAUTH_CLAIM_LIMITER: allow,
    NOTION_TOKEN_LIMITER: allow,
    AUTH_SESSION_SIGNING_KEY: Buffer.alloc(32, 1).toString("base64url"),
    CONNECTION_HANDLE_SIGNING_KEY: Buffer.alloc(32, 2).toString("base64url"),
    HANDOFF_ENCRYPTION_KEY: Buffer.alloc(32, 3).toString("base64url"),
    NOTION_CLIENT_ID: "notion-client.test",
    NOTION_CLIENT_SECRET: "notion-secret.test",
    NOTION_PUBLIC_CLIENT_ID: "public-notion-client.test",
    NOTION_PUBLIC_CLIENT_SECRET: "public-notion-secret.test",
    NOTION_REDIRECT_URI: "https://worker.example.test/v1/notion/oauth/callback",
    NOTION_API_VERSION: "2026-03-11",
    GOOGLE_OAUTH_CLIENT_ID: "google-client.test",
    GOOGLE_OAUTH_CLIENT_SECRET: "google-secret.test",
    APP_SESSION_ISSUER: "notion-pomodoro-test-worker",
    APP_SESSION_AUDIENCE: "notion-pomodoro-test-desktop",
    ...overrides,
  };
}

function postJson(path, body, headers = {}) {
  return new Request("https://worker.example.test" + path, {
    method: "POST",
    headers: { "content-type": "application/json", ...headers },
    body: JSON.stringify(body),
  });
}

async function expectError(response, status, code) {
  assert.equal(response.status, status);
  assert.equal(response.headers.get("cache-control"), "no-store");
  assert.equal(response.headers.get("x-content-type-options"), "nosniff");
  const payload = await response.json();
  assert.equal(payload.code, code);
  assert.equal(payload.message, code);
  assert.match(payload.requestId, /^[0-9a-f-]{36}$/i);
  return payload;
}

test("Google sign-in validates its body before trying to verify a token", async (t) => {
  const cases = [
    { name: "missing ID token", body: {} },
    { name: "empty ID token", body: { googleIdToken: "" } },
    { name: "non-string ID token", body: { googleIdToken: 42 } },
    { name: "ID token over its byte-independent character limit", body: { googleIdToken: "x".repeat(12_001) } },
  ];

  for (const item of cases) {
    await t.test(item.name, async () => {
      const env = createEnv();
      await expectError(await worker.fetch(postJson("/v1/auth/session", item.body), env), 400, "INVALID_REQUEST");
      assert.equal(env.OAUTH_DB.calls, 0, "invalid credentials must not reach D1");
    });
  }
});

test("Google OAuth configuration and rate limiting fail closed before exchanging credentials", async (t) => {
  for (const field of ["GOOGLE_OAUTH_CLIENT_ID", "GOOGLE_OAUTH_CLIENT_SECRET"]) {
    await t.test("missing " + field, async () => {
      const env = createEnv({ [field]: "" });
      await expectError(await worker.fetch(postJson("/v1/auth/google/exchange", {}), env), 503, "GOOGLE_OAUTH_NOT_CONFIGURED");
      assert.equal(env.OAUTH_DB.calls, 0);
    });
  }

  await t.test("rate limit rejection is retryable and occurs before body parsing", async () => {
    const env = createEnv({ AUTH_SESSION_LIMITER: { limit: async () => ({ success: false }) } });
    const response = await worker.fetch(new Request("https://worker.example.test/v1/auth/google/exchange", { method: "POST" }), env);
    const payload = await expectError(response, 429, "RATE_LIMITED");
    assert.equal(payload.retryable, true);
    assert.equal(response.headers.get("retry-after"), "60");
  });

  await t.test("rate limit service failure is retryable and sanitized", async () => {
    const env = createEnv({ AUTH_SESSION_LIMITER: { limit: async () => { throw new Error("private limiter details"); } } });
    const response = await worker.fetch(postJson("/v1/auth/google/exchange", {}), env);
    const payload = await expectError(response, 503, "RATE_LIMIT_UNAVAILABLE");
    assert.equal(payload.retryable, true);
    assert.ok(!JSON.stringify(payload).includes("private limiter details"));
  });
});

test("Google authorization-code exchange rejects malformed bodies and PKCE verifiers", async (t) => {
  const bodyCases = [
    { name: "missing code", body: { codeVerifier: "v".repeat(43), redirectUri: "http://127.0.0.1:53123/" } },
    { name: "empty code", body: { code: "", codeVerifier: "v".repeat(43), redirectUri: "http://127.0.0.1:53123/" } },
    { name: "code over limit", body: { code: "c".repeat(4097), codeVerifier: "v".repeat(43), redirectUri: "http://127.0.0.1:53123/" } },
    { name: "missing verifier", body: { code: "code", redirectUri: "http://127.0.0.1:53123/" } },
    { name: "missing redirect URI", body: { code: "code", codeVerifier: "v".repeat(43) } },
  ];
  for (const item of bodyCases) {
    await t.test(item.name, async () => {
      const env = createEnv();
      await expectError(await worker.fetch(postJson("/v1/auth/google/exchange", item.body), env), 400, "INVALID_REQUEST");
    });
  }

  const verifierCases = [
    { name: "empty", value: "" },
    { name: "short by one", value: "v".repeat(42) },
    { name: "too long by one", value: "v".repeat(129) },
    { name: "contains a space", value: "v".repeat(42) + " " },
    { name: "contains a slash", value: "v".repeat(42) + "/" },
    { name: "contains a plus", value: "v".repeat(42) + "+" },
  ];
  for (const item of verifierCases) {
    await t.test("verifier " + item.name, async () => {
      const env = createEnv();
      const response = await worker.fetch(postJson("/v1/auth/google/exchange", {
        code: "valid-looking-code",
        codeVerifier: item.value,
        redirectUri: "http://127.0.0.1:53123/",
      }), env);
      await expectError(response, 400, "INVALID_REQUEST");
    });
  }
});

test("Google loopback redirect URI accepts only an explicit safe loopback root", async (t) => {
  const invalidRedirects = [
    { name: "malformed URL", value: "not a URL" },
    { name: "HTTPS scheme", value: "https://127.0.0.1:53123/" },
    { name: "non-loopback hostname", value: "http://localhost:53123/" },
    { name: "missing port", value: "http://127.0.0.1/" },
    { name: "zero port", value: "http://127.0.0.1:0/" },
    { name: "port above maximum", value: "http://127.0.0.1:65536/" },
    { name: "non-root path", value: "http://127.0.0.1:53123/callback" },
    { name: "query string", value: "http://127.0.0.1:53123/?code=leak" },
    { name: "fragment", value: "http://127.0.0.1:53123/#fragment" },
    { name: "username", value: "http://user@127.0.0.1:53123/" },
    { name: "password", value: "http://user:pass@127.0.0.1:53123/" },
    { name: "URI over limit", value: "x".repeat(257) },
  ];

  const originalFetch = globalThis.fetch;
  let outgoingRequests = 0;
  globalThis.fetch = async () => {
    outgoingRequests += 1;
    throw new Error("OAuth input validation unexpectedly made a network request");
  };
  try {
    for (const item of invalidRedirects) {
      await t.test(item.name, async () => {
        const env = createEnv();
        const response = await worker.fetch(postJson("/v1/auth/google/exchange", {
          code: "valid-looking-code",
          codeVerifier: "v".repeat(43),
          redirectUri: item.value,
        }), env);
        await expectError(response, 400, "INVALID_REQUEST");
        assert.equal(env.OAUTH_DB.calls, 0);
      });
    }
  } finally {
    globalThis.fetch = originalFetch;
  }
  assert.equal(outgoingRequests, 0, "invalid redirect values never reach Google");
});

test("PKCE and loopback port inclusive boundaries reach the mocked Google endpoint", async (t) => {
  const boundaries = [
    { verifierLength: 43, port: 1 },
    { verifierLength: 43, port: 65535 },
    { verifierLength: 128, port: 1 },
    { verifierLength: 128, port: 65535 },
  ];
  const originalFetch = globalThis.fetch;
  let outgoingRequests = 0;
  globalThis.fetch = async (url, init) => {
    outgoingRequests += 1;
    assert.equal(String(url), "https://oauth2.googleapis.com/token");
    const fields = new URLSearchParams(init.body);
    assert.equal(fields.get("code_verifier").length, boundaries[outgoingRequests - 1].verifierLength);
    assert.equal(fields.get("redirect_uri"), "http://127.0.0.1:" + boundaries[outgoingRequests - 1].port + "/");
    return new Response(JSON.stringify({ error: "invalid_grant" }), { status: 400 });
  };

  try {
    for (const boundary of boundaries) {
      await t.test("verifier " + boundary.verifierLength + " chars, port " + boundary.port, async () => {
        const response = await worker.fetch(postJson("/v1/auth/google/exchange", {
          code: "provider-rejected-code",
          codeVerifier: "v".repeat(boundary.verifierLength),
          redirectUri: "http://127.0.0.1:" + boundary.port + "/",
        }), createEnv());
        await expectError(response, 400, "GOOGLE_CODE_REJECTED");
      });
    }
  } finally {
    globalThis.fetch = originalFetch;
  }
  assert.equal(outgoingRequests, boundaries.length, "each valid boundary reaches only the mocked Google endpoint");
});

test("Google exchange and refresh reject invalid JSON media types and missing tokens", async (t) => {
  const requests = [
    { name: "exchange without JSON content type", path: "/v1/auth/google/exchange", headers: { "content-type": "text/plain" }, body: "{}" },
    { name: "exchange malformed JSON", path: "/v1/auth/google/exchange", headers: { "content-type": "application/json" }, body: "{" },
    { name: "refresh missing token", path: "/v1/auth/google/refresh", headers: { "content-type": "application/json" }, body: "{}" },
    { name: "refresh token wrong type", path: "/v1/auth/google/refresh", headers: { "content-type": "application/json" }, body: JSON.stringify({ googleRefreshToken: 1 }) },
  ];

  for (const item of requests) {
    await t.test(item.name, async () => {
      const env = createEnv();
      const response = await worker.fetch(new Request("https://worker.example.test" + item.path, {
        method: "POST",
        headers: item.headers,
        body: item.body,
      }), env);
      await expectError(response, 400, "INVALID_REQUEST");
      assert.equal(env.OAUTH_DB.calls, 0);
    });
  }
});

test("Notion callback rejects state and oversized provider parameters before storage access", async (t) => {
  const malformedStates = [
    { name: "empty", value: "" },
    { name: "too short", value: "s".repeat(42) },
    { name: "too long", value: "s".repeat(44) },
    { name: "illegal character", value: "s".repeat(42) + "+" },
    { name: "non-ASCII", value: "s".repeat(42) + "é" },
  ];

  for (const item of malformedStates) {
    await t.test("state " + item.name, async () => {
      const env = createEnv();
      const url = new URL("https://worker.example.test/v1/notion/oauth/callback");
      url.searchParams.set("state", item.value);
      url.searchParams.set("code", "authorization-code");
      const response = await worker.fetch(new Request(url), env);
      assert.equal(response.status, 200);
      assert.match(await response.text(), /اتصال کامل نشد/);
      assert.equal(env.OAUTH_DB.calls, 0);
    });
  }

  const validState = "s".repeat(43);
  const oversizedParameters = [
    { name: "authorization code over limit", key: "code", value: "c".repeat(4097) },
    { name: "provider error over limit", key: "error", value: "e".repeat(129) },
  ];
  for (const item of oversizedParameters) {
    await t.test(item.name, async () => {
      const env = createEnv();
      const url = new URL("https://worker.example.test/v1/notion/oauth/callback");
      url.searchParams.set("state", validState);
      url.searchParams.set(item.key, item.value);
      const response = await worker.fetch(new Request(url), env);
      assert.equal(response.status, 200);
      assert.match(await response.text(), /اتصال کامل نشد/);
      assert.equal(env.OAUTH_DB.calls, 0, "oversized provider input is rejected before D1 lookup");
    });
  }

  await t.test("valid-sized unknown state reaches a read-only lookup and fails safely", async () => {
    const env = createEnv();
    const url = new URL("https://worker.example.test/v1/notion/oauth/callback");
    url.searchParams.set("state", validState);
    url.searchParams.set("code", "authorization-code");
    const response = await worker.fetch(new Request(url), env);
    assert.equal(response.status, 200);
    assert.match(await response.text(), /اتصال کامل نشد/);
    assert.equal(env.OAUTH_DB.calls, 1);
  });
});

test("route dispatch accepts the health trailing slash and rejects unsupported method combinations", async (t) => {
  const good = await worker.fetch(new Request("https://worker.example.test/health/"), createEnv());
  assert.equal(good.status, 200);
  assert.deepEqual(await good.json(), { status: "ok" });

  const invalidRequests = [
    ["GET", "/v1/auth/session"],
    ["GET", "/v1/auth/google/exchange"],
    ["GET", "/v1/auth/google/refresh"],
    ["GET", "/v1/notion/oauth/attempts"],
    ["POST", "/v1/notion/oauth/callback"],
    ["GET", "/v1/notion/tokens/refresh"],
    ["GET", "/v1/notion/tokens/revoke"],
    ["POST", "/health"],
  ];
  for (const [method, path] of invalidRequests) {
    await t.test(method + " " + path, async () => {
      const response = await worker.fetch(new Request("https://worker.example.test" + path, { method }), createEnv());
      await expectError(response, 404, "NOT_FOUND");
    });
  }
});

test("Notion OAuth reports D1 insert and lookup failures without exposing database details", async (t) => {
  const failureCases = [
    {
      name: "D1 run throws",
      database: {
        prepare() {
          return { bind() { return this; }, run: async () => { throw new Error("private database details"); } };
        },
      },
    },
    {
      name: "D1 reports an unsuccessful run",
      database: {
        prepare() {
          return { bind() { return this; }, run: async () => ({ success: false, meta: { changes: 0 } }) };
        },
      },
    },
    {
      name: "D1 first throws after insert",
      database: {
        prepare() {
          return {
            bind() { return this; },
            run: async () => ({ success: true, meta: { changes: 1 } }),
            first: async () => { throw new Error("private database details"); },
          };
        },
      },
    },
  ];

  for (const item of failureCases) {
    await t.test(item.name, async () => {
      const env = createEnv({ OAUTH_DB: item.database });
      const session = (await issueAppSession("database-failure-user", env)).token;
      const response = await worker.fetch(postJson("/v1/notion/oauth/attempts", {
        requestId: crypto.randomUUID(),
        stateHash: "s".repeat(43),
        verifierHash: "v".repeat(43),
      }, { authorization: "Bearer " + session }), env);
      const payload = await expectError(response, 503, "STORAGE_UNAVAILABLE");
      assert.equal(payload.retryable, true);
      assert.ok(!JSON.stringify(payload).includes("private database details"));
    });
  }

  await t.test("insert followed by a missing idempotency row is a conflict", async () => {
    const database = {
      prepare() {
        return {
          bind() { return this; },
          run: async () => ({ success: true, meta: { changes: 1 } }),
          first: async () => null,
        };
      },
    };
    const env = createEnv({ OAUTH_DB: database });
    const session = (await issueAppSession("database-missing-row-user", env)).token;
    await expectError(await worker.fetch(postJson("/v1/notion/oauth/attempts", {
      requestId: crypto.randomUUID(),
      stateHash: "s".repeat(43),
      verifierHash: "v".repeat(43),
    }, { authorization: "Bearer " + session }), env), 409, "IDEMPOTENCY_CONFLICT");
  });

  await t.test("callback lookup failure becomes a retryable storage error", async () => {
    const env = createEnv({
      OAUTH_DB: {
        prepare() {
          return { bind() { return this; }, first: async () => { throw new Error("private database details"); } };
        },
      },
    });
    const url = new URL("https://worker.example.test/v1/notion/oauth/callback");
    url.searchParams.set("state", "s".repeat(43));
    url.searchParams.set("code", "authorization-code");
    const payload = await expectError(await worker.fetch(new Request(url), env), 503, "STORAGE_UNAVAILABLE");
    assert.equal(payload.retryable, true);
    assert.ok(!JSON.stringify(payload).includes("private database details"));
  });
});
