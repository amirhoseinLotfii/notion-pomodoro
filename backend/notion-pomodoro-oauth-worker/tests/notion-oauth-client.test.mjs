import assert from "node:assert/strict";
import test from "node:test";
import * as notion from "../src/notion.ts";

const env = {
  NOTION_CLIENT_ID: "legacy-client-id.test",
  NOTION_CLIENT_SECRET: "legacy-client-secret.test",
  NOTION_PUBLIC_CLIENT_ID: "public-client-id.test",
  NOTION_PUBLIC_CLIENT_SECRET: "public-client-secret.test",
  NOTION_REDIRECT_URI: "https://example.test/callback",
  NOTION_API_VERSION: "2026-03-11",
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

function basicAuthorization(clientId, clientSecret) {
  return `Basic ${btoa(`${clientId}:${clientSecret}`)}`;
}

test("new Notion authorization attempts select the public OAuth client only when fully configured", () => {
  assert.equal(typeof notion.preferredNotionOAuthClientId, "function");
  assert.equal(notion.preferredNotionOAuthClientId(env), env.NOTION_PUBLIC_CLIENT_ID);
  assert.equal(notion.preferredNotionOAuthClientId({
    ...env,
    NOTION_PUBLIC_CLIENT_SECRET: undefined,
  }), env.NOTION_CLIENT_ID);
});

test("Notion code exchange uses the OAuth client selected for that attempt", async () => {
  let request;
  await withFetch(async (url, init) => {
    request = { url: String(url), init };
    return new Response(JSON.stringify({
      access_token: "access.test",
      refresh_token: "refresh.test",
      workspace_id: "workspace.test",
      workspace_name: "Workspace",
      bot_id: "bot.test",
    }), { status: 200 });
  }, async () => {
    await notion.exchangeAuthorizationCode("code.test", env, env.NOTION_PUBLIC_CLIENT_ID);
  });

  assert.equal(request.url, "https://api.notion.com/v1/oauth/token");
  assert.equal(request.init.headers.Authorization, basicAuthorization(
    env.NOTION_PUBLIC_CLIENT_ID,
    env.NOTION_PUBLIC_CLIENT_SECRET,
  ));
});

test("Notion token refresh retains the OAuth client that issued an existing connection", async () => {
  let request;
  await withFetch(async (url, init) => {
    request = { url: String(url), init };
    return new Response(JSON.stringify({
      access_token: "next-access.test",
      refresh_token: "next-refresh.test",
    }), { status: 200 });
  }, async () => {
    await notion.refreshNotionCredentials("old-refresh.test", {
      workspaceId: "workspace.test",
      workspaceName: "Workspace",
      botId: "bot.test",
      oauthClientId: env.NOTION_CLIENT_ID,
    }, env, env.NOTION_CLIENT_ID);
  });

  assert.equal(request.init.headers.Authorization, basicAuthorization(
    env.NOTION_CLIENT_ID,
    env.NOTION_CLIENT_SECRET,
  ));
});

test("Notion token refresh uses the public client for connections issued by it", async () => {
  let request;
  await withFetch(async (url, init) => {
    request = { url: String(url), init };
    return new Response(JSON.stringify({
      access_token: "next-access.test",
      refresh_token: "next-refresh.test",
    }), { status: 200 });
  }, async () => {
    await notion.refreshNotionCredentials("public-refresh.test", {
      workspaceId: "workspace.test",
      workspaceName: "Workspace",
      botId: "bot.test",
      oauthClientId: env.NOTION_PUBLIC_CLIENT_ID,
    }, env, env.NOTION_PUBLIC_CLIENT_ID);
  });

  assert.equal(request.init.headers.Authorization, basicAuthorization(
    env.NOTION_PUBLIC_CLIENT_ID,
    env.NOTION_PUBLIC_CLIENT_SECRET,
  ));
});

test("Notion revoke uses the OAuth client that issued the connection", async () => {
  let request;
  await withFetch(async (url, init) => {
    request = { url: String(url), init };
    return new Response(null, { status: 200 });
  }, async () => {
    await notion.revokeNotionAccessToken("access.test", env, env.NOTION_PUBLIC_CLIENT_ID);
  });

  assert.equal(request.url, "https://api.notion.com/v1/oauth/revoke");
  assert.equal(request.init.headers.Authorization, basicAuthorization(
    env.NOTION_PUBLIC_CLIENT_ID,
    env.NOTION_PUBLIC_CLIENT_SECRET,
  ));
});
