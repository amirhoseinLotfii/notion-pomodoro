import {
  createRemoteJWKSet,
  jwtVerify,
  SignJWT,
  type JWTPayload,
} from "jose";
import { ApiError } from "./http.js";
import type { CredentialResponse, NotionCredentials, WorkerEnv } from "./types.js";

const GOOGLE_JWKS_URL = new URL("https://www.googleapis.com/oauth2/v3/certs");
let googleJwks: ReturnType<typeof createRemoteJWKSet> | undefined;

function decodeBase64Url(value: string): Uint8Array {
  if (!/^[A-Za-z0-9_-]+$/.test(value)) throw new Error("Invalid key encoding");
  const normalized = value.replace(/-/g, "+").replace(/_/g, "/");
  const padded = normalized.padEnd(Math.ceil(normalized.length / 4) * 4, "=");
  const decoded = atob(padded);
  return Uint8Array.from(decoded, (character) => character.charCodeAt(0));
}

function secretKey(value: string): Uint8Array {
  const bytes = decodeBase64Url(value);
  if (bytes.byteLength !== 32) throw new Error("Worker signing and encryption keys must be 32 bytes");
  return bytes;
}

export async function sha256Base64Url(value: string): Promise<string> {
  const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(value));
  return encodeBase64Url(new Uint8Array(digest));
}

function encodeBase64Url(bytes: Uint8Array): string {
  let binary = "";
  for (const byte of bytes) binary += String.fromCharCode(byte);
  return btoa(binary).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/g, "");
}

function constantTimeEqual(left: string, right: string): boolean {
  const leftBytes = new TextEncoder().encode(left);
  const rightBytes = new TextEncoder().encode(right);
  let difference = leftBytes.length ^ rightBytes.length;
  const length = Math.max(leftBytes.length, rightBytes.length);
  for (let index = 0; index < length; index += 1) {
    difference |= (leftBytes[index] ?? 0) ^ (rightBytes[index] ?? 0);
  }
  return difference === 0;
}

export async function verifyGoogleIdToken(idToken: string, env: WorkerEnv): Promise<string> {
  try {
    googleJwks ??= createRemoteJWKSet(GOOGLE_JWKS_URL);
    const { payload } = await jwtVerify(idToken, googleJwks, {
      algorithms: ["RS256"],
      issuer: ["https://accounts.google.com", "accounts.google.com"],
      audience: env.GOOGLE_OAUTH_CLIENT_ID,
      requiredClaims: ["sub", "iat", "exp"],
      maxTokenAge: "10 minutes",
      clockTolerance: 5,
    });
    if (typeof payload.sub !== "string" || payload.sub.length === 0 || payload.sub.length > 255) {
      throw new ApiError(401, "INVALID_GOOGLE_TOKEN");
    }
    return payload.sub;
  } catch (error) {
    if (error instanceof ApiError) throw error;
    const joseCode = typeof error === "object" && error !== null && "code" in error
      ? (error as { code?: unknown }).code
      : undefined;
    if (
      error instanceof TypeError
      || error instanceof DOMException
      || joseCode === "ERR_JWKS_TIMEOUT"
      || joseCode === "ERR_JWKS_FETCH_FAILED"
    ) {
      throw new ApiError(503, "AUTH_PROVIDER_UNAVAILABLE", true);
    }
    throw new ApiError(401, "INVALID_GOOGLE_TOKEN");
  }
}

export async function issueAppSession(googleSub: string, env: WorkerEnv): Promise<{ token: string; expiresAt: string }> {
  const now = Math.floor(Date.now() / 1000);
  const expiresAt = now + 15 * 60;
  const token = await new SignJWT({})
    .setProtectedHeader({ alg: "HS256", typ: "JWT" })
    .setIssuer(env.APP_SESSION_ISSUER)
    .setAudience(env.APP_SESSION_AUDIENCE)
    .setSubject(googleSub)
    .setIssuedAt(now)
    .setExpirationTime(expiresAt)
    .sign(secretKey(env.AUTH_SESSION_SIGNING_KEY));
  return { token, expiresAt: new Date(expiresAt * 1000).toISOString() };
}

export async function verifyAppSession(token: string, env: WorkerEnv): Promise<string> {
  try {
    const { payload } = await jwtVerify(token, secretKey(env.AUTH_SESSION_SIGNING_KEY), {
      algorithms: ["HS256"],
      issuer: env.APP_SESSION_ISSUER,
      audience: env.APP_SESSION_AUDIENCE,
      requiredClaims: ["sub", "iat", "exp"],
      maxTokenAge: "16 minutes",
      clockTolerance: 5,
    });
    if (typeof payload.sub !== "string" || payload.sub.length === 0) throw new Error("Invalid subject");
    return payload.sub;
  } catch {
    throw new ApiError(401, "SESSION_EXPIRED");
  }
}

export async function requireAppSession(request: Request, env: WorkerEnv): Promise<string> {
  const authorization = request.headers.get("authorization") ?? "";
  const match = /^Bearer ([A-Za-z0-9._~-]{1,8192})$/.exec(authorization);
  if (!match) throw new ApiError(401, "SESSION_EXPIRED");
  return verifyAppSession(match[1], env);
}

interface ConnectionHandleClaims extends JWTPayload {
  tokenUse: "notion_connection";
  accessTokenHash: string;
  refreshTokenHash: string;
  workspaceId: string;
  workspaceName: string;
  botId: string;
  oauthClientId?: string;
}

export async function issueConnectionHandle(
  googleSub: string,
  credentials: NotionCredentials,
  env: WorkerEnv,
): Promise<string> {
  const payload = {
    tokenUse: "notion_connection",
    accessTokenHash: await sha256Base64Url(credentials.accessToken),
    refreshTokenHash: await sha256Base64Url(credentials.refreshToken),
    workspaceId: credentials.workspaceId,
    workspaceName: credentials.workspaceName,
    botId: credentials.botId,
    oauthClientId: credentials.oauthClientId ?? env.NOTION_CLIENT_ID,
  };
  return new SignJWT(payload)
    .setProtectedHeader({ alg: "HS256", typ: "JWT" })
    .setIssuer(env.APP_SESSION_ISSUER)
    .setAudience("notion-pomodoro-notion-connection")
    .setSubject(googleSub)
    .setIssuedAt()
    .setJti(crypto.randomUUID())
    .sign(secretKey(env.CONNECTION_HANDLE_SIGNING_KEY));
}

export async function verifyConnectionHandle(
  googleSub: string,
  accessToken: string,
  refreshToken: string | undefined,
  connectionHandle: string,
  env: WorkerEnv,
): Promise<Pick<NotionCredentials, "workspaceId" | "workspaceName" | "botId"> & { oauthClientId: string }> {
  let payload: ConnectionHandleClaims;
  try {
    const result = await jwtVerify(connectionHandle, secretKey(env.CONNECTION_HANDLE_SIGNING_KEY), {
      algorithms: ["HS256"],
      issuer: env.APP_SESSION_ISSUER,
      audience: "notion-pomodoro-notion-connection",
      requiredClaims: ["sub", "iat", "jti"],
    });
    payload = result.payload as ConnectionHandleClaims;
  } catch {
    throw new ApiError(401, "INVALID_CONNECTION_HANDLE");
  }

  const accessHash = await sha256Base64Url(accessToken);
  const refreshHash = refreshToken === undefined ? undefined : await sha256Base64Url(refreshToken);
  const valid = payload.sub === googleSub
    && payload.tokenUse === "notion_connection"
    && typeof payload.workspaceId === "string"
    && typeof payload.workspaceName === "string"
    && typeof payload.botId === "string"
    && (payload.oauthClientId === undefined || (typeof payload.oauthClientId === "string" && payload.oauthClientId.length > 0 && payload.oauthClientId.length <= 512))
    && typeof payload.accessTokenHash === "string"
    && typeof payload.refreshTokenHash === "string"
    && constantTimeEqual(payload.accessTokenHash, accessHash)
    && (refreshHash === undefined || constantTimeEqual(payload.refreshTokenHash, refreshHash));
  if (!valid) throw new ApiError(401, "CONNECTION_CREDENTIAL_MISMATCH");

  return {
    workspaceId: payload.workspaceId,
    workspaceName: payload.workspaceName,
    botId: payload.botId,
    oauthClientId: payload.oauthClientId ?? env.NOTION_CLIENT_ID,
  };
}

export async function createCredentialResponse(
  googleSub: string,
  credentials: NotionCredentials,
  env: WorkerEnv,
): Promise<CredentialResponse> {
  return {
    accessToken: credentials.accessToken,
    refreshToken: credentials.refreshToken,
    workspaceId: credentials.workspaceId,
    workspaceName: credentials.workspaceName,
    botId: credentials.botId,
    connectionHandle: await issueConnectionHandle(googleSub, credentials, env),
  };
}

export async function encryptJson(
  value: unknown,
  associatedData: string,
  env: WorkerEnv,
): Promise<{ ciphertext: string; nonce: string }> {
  const nonce = crypto.getRandomValues(new Uint8Array(12));
  const key = await crypto.subtle.importKey("raw", secretKey(env.HANDOFF_ENCRYPTION_KEY), "AES-GCM", false, ["encrypt"]);
  const encrypted = await crypto.subtle.encrypt(
    { name: "AES-GCM", iv: nonce, additionalData: new TextEncoder().encode(associatedData), tagLength: 128 },
    key,
    new TextEncoder().encode(JSON.stringify(value)),
  );
  return { ciphertext: encodeBase64Url(new Uint8Array(encrypted)), nonce: encodeBase64Url(nonce) };
}

export async function decryptJson<T>(
  ciphertext: string,
  nonce: string,
  associatedData: string,
  env: WorkerEnv,
): Promise<T> {
  const key = await crypto.subtle.importKey("raw", secretKey(env.HANDOFF_ENCRYPTION_KEY), "AES-GCM", false, ["decrypt"]);
  const plaintext = await crypto.subtle.decrypt(
    {
      name: "AES-GCM",
      iv: decodeBase64Url(nonce),
      additionalData: new TextEncoder().encode(associatedData),
      tagLength: 128,
    },
    key,
    decodeBase64Url(ciphertext),
  );
  return JSON.parse(new TextDecoder().decode(plaintext)) as T;
}
