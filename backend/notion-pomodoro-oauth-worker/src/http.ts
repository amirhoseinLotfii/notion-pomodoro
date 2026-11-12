export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    readonly retryable = false,
    readonly retryAfterSeconds?: number,
  ) {
    super(code);
    this.name = "ApiError";
  }
}

const securityHeaders = {
  "Cache-Control": "no-store",
  "X-Content-Type-Options": "nosniff",
  "Referrer-Policy": "no-referrer",
};

export function jsonResponse(
  value: unknown,
  status = 200,
  extraHeaders: HeadersInit = {},
): Response {
  const headers = new Headers(securityHeaders);
  headers.set("Content-Type", "application/json; charset=utf-8");
  new Headers(extraHeaders).forEach((value, name) => headers.set(name, value));
  return new Response(JSON.stringify(value), { status, headers });
}

export function emptyResponse(status: number, extraHeaders: HeadersInit = {}): Response {
  const headers = new Headers(securityHeaders);
  new Headers(extraHeaders).forEach((value, name) => headers.set(name, value));
  return new Response(null, { status, headers });
}

export function callbackPage(message: "success" | "pending" | "failure"): Response {
  const text = {
    success: "درخواست اتصال دریافت شد. به برنامه برگردید.",
    pending: "درخواست در حال پردازش است. به برنامه برگردید.",
    failure: "اتصال کامل نشد. به برنامه برگردید و دوباره تلاش کنید.",
  }[message];
  const headers = new Headers(securityHeaders);
  headers.set("Content-Type", "text/html; charset=utf-8");
  headers.set("Content-Security-Policy", "default-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'");
  return new Response(`<!doctype html><html lang="fa"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Notion Pomodoro</title><body dir="rtl"><p>${text}</p></body></html>`, { status: 200, headers });
}

export async function readJson(request: Request, maximumBytes = 16_384): Promise<Record<string, unknown>> {
  const contentType = request.headers.get("content-type")?.split(";", 1)[0]?.trim().toLowerCase();
  if (contentType !== "application/json") throw new ApiError(400, "INVALID_REQUEST");

  const declaredLength = Number(request.headers.get("content-length") ?? 0);
  if (declaredLength > maximumBytes) throw new ApiError(413, "REQUEST_TOO_LARGE");

  if (!request.body) throw new ApiError(400, "INVALID_REQUEST");
  const reader = request.body.getReader();
  const chunks: Uint8Array[] = [];
  let totalBytes = 0;
  while (true) {
    const { done, value } = await reader.read();
    if (done) break;
    totalBytes += value.byteLength;
    if (totalBytes > maximumBytes) {
      await reader.cancel();
      throw new ApiError(413, "REQUEST_TOO_LARGE");
    }
    chunks.push(value);
  }
  if (totalBytes === 0) throw new ApiError(400, "INVALID_REQUEST");
  const bytes = new Uint8Array(totalBytes);
  let offset = 0;
  for (const chunk of chunks) {
    bytes.set(chunk, offset);
    offset += chunk.byteLength;
  }
  try {
    const value: unknown = JSON.parse(new TextDecoder().decode(bytes));
    if (typeof value !== "object" || value === null || Array.isArray(value)) {
      throw new ApiError(400, "INVALID_REQUEST");
    }
    return value as Record<string, unknown>;
  } catch (error) {
    if (error instanceof ApiError) throw error;
    throw new ApiError(400, "INVALID_REQUEST");
  }
}

export function requiredString(value: unknown, maximumLength = 8192): string {
  if (typeof value !== "string" || value.length === 0 || value.length > maximumLength) {
    throw new ApiError(400, "INVALID_REQUEST");
  }
  return value;
}

export function isUuid(value: string): boolean {
  return /^[0-9a-f]{8}-[0-9a-f]{4}-[1-8][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i.test(value);
}

export function isDigest(value: string): boolean {
  return /^[A-Za-z0-9_-]{43}$/.test(value);
}

export function unixMilliseconds(): number {
  return Date.now();
}

export async function enforceRateLimit(
  limiter: { limit(options: { key: string }): Promise<{ success: boolean }> },
  key: string,
): Promise<void> {
  let result: { success: boolean };
  try {
    result = await limiter.limit({ key });
  } catch {
    throw new ApiError(503, "RATE_LIMIT_UNAVAILABLE", true, 60);
  }
  if (!result.success) throw new ApiError(429, "RATE_LIMITED", true, 60);
}
