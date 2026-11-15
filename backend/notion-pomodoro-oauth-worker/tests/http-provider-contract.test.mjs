import assert from "node:assert/strict";
import test from "node:test";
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
} from "../src/http.ts";
import {
  exchangeGoogleAuthorizationCode,
  GoogleUpstreamError,
  refreshGoogleIdToken,
} from "../src/google.ts";
import {
  exchangeAuthorizationCode,
  NotionClientConfigurationError,
  NotionUpstreamError,
  preferredNotionOAuthClientId,
  refreshNotionCredentials,
  revokeNotionAccessToken,
} from "../src/notion.ts";

const googleEnv = {
  GOOGLE_OAUTH_CLIENT_ID: "google-client.test",
  GOOGLE_OAUTH_CLIENT_SECRET: "google-secret.test",
};

const notionEnv = {
  NOTION_CLIENT_ID: "legacy-client.test",
  NOTION_CLIENT_SECRET: "legacy-secret.test",
  NOTION_PUBLIC_CLIENT_ID: "public-client.test",
  NOTION_PUBLIC_CLIENT_SECRET: "public-secret.test",
  NOTION_REDIRECT_URI: "https://worker.example.test/v1/notion/oauth/callback",
  NOTION_API_VERSION: "2026-03-11",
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

function postRequest(body, contentType = "application/json", extraHeaders = {}) {
  const headers = new Headers(extraHeaders);
  if (contentType !== null) headers.set("content-type", contentType);
  return new Request("https://worker.example.test/test", {
    method: "POST",
    headers,
    ...(body === undefined ? {} : { body }),
  });
}

async function rejectsApiError(action, status, code) {
  await assert.rejects(action, (error) =>
    error instanceof ApiError && error.status === status && error.code === code,
  );
}

test("HTTP response helpers consistently apply no-cache and browser security headers", async () => {
  const json = jsonResponse({ ok: true }, 201, { "X-Custom": "allowed" });
  assert.equal(json.status, 201);
  assert.equal(json.headers.get("content-type"), "application/json; charset=utf-8");
  assert.equal(json.headers.get("cache-control"), "no-store");
  assert.equal(json.headers.get("x-content-type-options"), "nosniff");
  assert.equal(json.headers.get("referrer-policy"), "no-referrer");
  assert.equal(json.headers.get("x-custom"), "allowed");
  assert.deepEqual(await json.json(), { ok: true });

  const empty = emptyResponse(204, { "X-Request-Mode": "test" });
  assert.equal(empty.status, 204);
  assert.equal(empty.headers.get("cache-control"), "no-store");
  assert.equal(empty.headers.get("x-content-type-options"), "nosniff");
  assert.equal(empty.headers.get("referrer-policy"), "no-referrer");
  assert.equal(empty.headers.get("x-request-mode"), "test");
  assert.equal(await empty.text(), "");

  const expectedMessages = {
    success: "درخواست اتصال دریافت شد. به برنامه برگردید.",
    pending: "درخواست در حال پردازش است. به برنامه برگردید.",
    failure: "اتصال کامل نشد. به برنامه برگردید و دوباره تلاش کنید.",
  };
  for (const [state, message] of Object.entries(expectedMessages)) {
    const page = callbackPage(state);
    const html = await page.text();
    assert.equal(page.status, 200);
    assert.equal(page.headers.get("content-type"), "text/html; charset=utf-8");
    assert.equal(page.headers.get("content-security-policy"), "default-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'");
    assert.equal(page.headers.get("cache-control"), "no-store");
    assert.match(html, /<html lang="fa"/);
    assert.match(html, /<body dir="rtl">/);
    assert.ok(html.includes(message));
  }
});

test("readJson accepts JSON objects and rejects unsupported, empty, malformed, and non-object bodies", async (t) => {
  const parsed = await readJson(postRequest('{"name":"Pomodoro"}', " APPLICATION/JSON ; charset=utf-8 "));
  assert.deepEqual(parsed, { name: "Pomodoro" });

  const invalidRequests = [
    ["missing content type", postRequest("{}", null)],
    ["non-JSON content type", postRequest("{}", "text/plain")],
    ["missing body", postRequest(undefined)],
    ["empty body", postRequest("")],
    ["malformed JSON", postRequest("{broken")],
    ["array root", postRequest("[]")],
    ["null root", postRequest("null")],
    ["string root", postRequest('"text"')],
    ["number root", postRequest("42")],
  ];

  for (const [name, request] of invalidRequests) {
    await t.test(name, async () => rejectsApiError(readJson(request), 400, "INVALID_REQUEST"));
  }
});

test("readJson enforces declared and streamed byte limits and cancels an oversized stream", async () => {
  await rejectsApiError(
    readJson(postRequest("12345", "application/json", { "content-length": "5" }), 4),
    413,
    "REQUEST_TOO_LARGE",
  );

  let cancelled = false;
  const body = new ReadableStream({
    start(controller) {
      controller.enqueue(new TextEncoder().encode('{"long":"value"}'));
    },
    cancel() {
      cancelled = true;
    },
  });
  const request = new Request("https://worker.example.test/test", {
    method: "POST",
    headers: { "content-type": "application/json" },
    body,
    duplex: "half",
  });
  await rejectsApiError(readJson(request, 8), 413, "REQUEST_TOO_LARGE");
  assert.equal(cancelled, true, "the request reader stops consuming an oversized body");
});

test("requiredString and rate limiting enforce exact limits and safe retry responses", async (t) => {
  assert.equal(requiredString("x", 1), "x");
  for (const [name, value, maximumLength] of [
    ["undefined", undefined, 5],
    ["null", null, 5],
    ["empty", "", 5],
    ["wrong type", 1, 5],
    ["over maximum", "ab", 1],
  ]) {
    await t.test(`rejects ${name}`, () => {
      assert.throws(() => requiredString(value, maximumLength), (error) =>
        error instanceof ApiError && error.status === 400 && error.code === "INVALID_REQUEST",
      );
    });
  }

  let keySeen;
  await enforceRateLimit({ limit: async ({ key }) => { keySeen = key; return { success: true }; } }, "account:42");
  assert.equal(keySeen, "account:42");

  await assert.rejects(
    enforceRateLimit({ limit: async () => ({ success: false }) }, "blocked"),
    (error) => error instanceof ApiError && error.status === 429 && error.code === "RATE_LIMITED" && error.retryable && error.retryAfterSeconds === 60,
  );
  await assert.rejects(
    enforceRateLimit({ limit: async () => { throw new Error("private limiter failure"); } }, "unavailable"),
    (error) => error instanceof ApiError && error.status === 503 && error.code === "RATE_LIMIT_UNAVAILABLE" && error.retryable && error.retryAfterSeconds === 60 && !error.message.includes("private"),
  );
});

test("one million deterministic digest and UUID boundary inputs obey their format contract", () => {
  const casesPerGroup = 250_000;
  let checked = 0;
  for (let index = 0; index < casesPerGroup; index += 1) {
    const suffix = index.toString(36);
    const digest = suffix.padStart(43, "a");
    const invalidDigest = `${digest.slice(0, index % 43)}!${digest.slice((index % 43) + 1)}`;
    const hex = index.toString(16);
    const uuid = `${hex.padStart(8, "0")}-1234-4abc-${(8 + (index % 4)).toString(16)}def-${hex.padStart(12, "0")}`;
    const invalidUuid = index % 2 === 0
      ? `${uuid.slice(0, 14)}0${uuid.slice(15)}`
      : `${uuid.slice(0, 19)}7${uuid.slice(20)}`;

    assert.equal(isDigest(digest), true, `valid digest input ${index}`);
    assert.equal(isDigest(invalidDigest), false, `invalid digest input ${index}`);
    assert.equal(isUuid(uuid), true, `valid UUID input ${index}`);
    assert.equal(isUuid(invalidUuid), false, `invalid UUID input ${index}`);
    checked += 4;
  }
  assert.equal(checked, 1_000_000);
});

test("Google token adapters classify provider failures and reject malformed success payloads", async (t) => {
  const failures = [
    ["network rejection", async () => { throw new TypeError("private network detail"); }, "unknown"],
    ["temporary provider response", async () => new Response("{}", { status: 503 }), "unknown"],
    ["permanent provider rejection", async () => new Response("{}", { status: 400 }), "rejected"],
    ["malformed JSON", async () => new Response("{broken", { status: 200 }), "unknown"],
    ["array payload", async () => new Response("[]", { status: 200 }), "unknown"],
    ["missing ID token", async () => new Response("{}", { status: 200 }), "unknown"],
    ["empty ID token", async () => new Response(JSON.stringify({ id_token: "" }), { status: 200 }), "unknown"],
    ["oversized ID token", async () => new Response(JSON.stringify({ id_token: "x".repeat(8193) }), { status: 200 }), "unknown"],
  ];

  for (const [name, handler, outcome] of failures) {
    await t.test(name, async () => withFetch(handler, async () => {
      await assert.rejects(
        exchangeGoogleAuthorizationCode("code.test", "v".repeat(43), "http://127.0.0.1:43123", googleEnv),
        (error) => error instanceof GoogleUpstreamError && error.outcome === outcome && !error.message.includes("private"),
      );
    }));
  }

  await withFetch(async () => new Response(JSON.stringify({ id_token: "id-token.test", refresh_token: 99 }), { status: 200 }), async () => {
    assert.deepEqual(await refreshGoogleIdToken("refresh.test", googleEnv), { idToken: "id-token.test" });
  });
});

test("Notion OAuth adapters validate response shapes, retain metadata, and bind the selected client", async (t) => {
  assert.equal(preferredNotionOAuthClientId(notionEnv), notionEnv.NOTION_PUBLIC_CLIENT_ID);
  assert.equal(preferredNotionOAuthClientId({ ...notionEnv, NOTION_PUBLIC_CLIENT_SECRET: undefined }), notionEnv.NOTION_CLIENT_ID);
  assert.equal(preferredNotionOAuthClientId({ ...notionEnv, NOTION_PUBLIC_CLIENT_ID: undefined, NOTION_PUBLIC_CLIENT_SECRET: undefined }), notionEnv.NOTION_CLIENT_ID);

  await withFetch(async (_url, init) => {
    assert.equal(init.headers.Authorization, `Basic ${btoa(`${notionEnv.NOTION_PUBLIC_CLIENT_ID}:${notionEnv.NOTION_PUBLIC_CLIENT_SECRET}`)}`);
    return new Response(JSON.stringify({
      access_token: "access.test",
      refresh_token: "refresh.test",
      workspace_id: "workspace.test",
      bot_id: "bot.test",
      workspace_name: "x".repeat(513),
    }), { status: 200 });
  }, async () => {
    const credentials = await exchangeAuthorizationCode("code.test", notionEnv);
    assert.deepEqual(credentials, {
      accessToken: "access.test",
      refreshToken: "refresh.test",
      workspaceId: "workspace.test",
      workspaceName: "Notion workspace",
      botId: "bot.test",
      oauthClientId: notionEnv.NOTION_PUBLIC_CLIENT_ID,
    });
  });

  await withFetch(async (_url, init) => {
    assert.equal(init.headers.Authorization, `Basic ${btoa(`${notionEnv.NOTION_CLIENT_ID}:${notionEnv.NOTION_CLIENT_SECRET}`)}`);
    return new Response(JSON.stringify({ access_token: "next-access.test", refresh_token: "next-refresh.test" }), { status: 200 });
  }, async () => {
    const refreshed = await refreshNotionCredentials("prior-refresh.test", {
      workspaceId: "prior-workspace",
      workspaceName: "Prior workspace",
      botId: "prior-bot",
      oauthClientId: notionEnv.NOTION_CLIENT_ID,
    }, notionEnv);
    assert.deepEqual(refreshed, {
      accessToken: "next-access.test",
      refreshToken: "next-refresh.test",
      workspaceId: "prior-workspace",
      workspaceName: "Prior workspace",
      botId: "prior-bot",
      oauthClientId: notionEnv.NOTION_CLIENT_ID,
    });
  });

  await assert.rejects(
    exchangeAuthorizationCode("code.test", notionEnv, "unknown-client.test"),
    (error) => error instanceof NotionClientConfigurationError,
  );

  const failures = [
    ["network rejection", async () => { throw new TypeError("private network detail"); }, "unknown"],
    ["temporary provider response", async () => new Response("{}", { status: 503 }), "unknown"],
    ["permanent provider rejection", async () => new Response("{}", { status: 429 }), "rejected"],
    ["malformed JSON", async () => new Response("{broken", { status: 200 }), "unknown"],
    ["array payload", async () => new Response("[]", { status: 200 }), "unknown"],
    ["missing required credentials", async () => new Response(JSON.stringify({ access_token: "access.test" }), { status: 200 }), "unknown"],
    ["oversized access token", async () => new Response(JSON.stringify({ access_token: "a".repeat(8193), refresh_token: "r", workspace_id: "w", bot_id: "b" }), { status: 200 }), "unknown"],
  ];

  for (const [name, handler, outcome] of failures) {
    await t.test(name, async () => withFetch(handler, async () => {
      await assert.rejects(
        exchangeAuthorizationCode("code.test", notionEnv),
        (error) => error instanceof NotionUpstreamError && error.outcome === outcome && !error.message.includes("private"),
      );
    }));
  }

  await withFetch(async () => new Response(JSON.stringify({ access_token: "next-access.test" }), { status: 200 }), async () => {
    await assert.rejects(
      refreshNotionCredentials("refresh.test", {
        workspaceId: "workspace.test",
        workspaceName: "Workspace",
        botId: "bot.test",
        oauthClientId: notionEnv.NOTION_PUBLIC_CLIENT_ID,
      }, notionEnv),
      (error) => error instanceof NotionUpstreamError && error.outcome === "unknown",
    );
  });

  await withFetch(async () => new Response("provider detail", { status: 502 }), async () => {
    await assert.rejects(
      revokeNotionAccessToken("access.test", notionEnv, notionEnv.NOTION_PUBLIC_CLIENT_ID),
      (error) => error instanceof NotionUpstreamError && error.outcome === "unknown" && !error.message.includes("provider detail"),
    );
  });
});
