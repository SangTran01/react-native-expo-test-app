import { getDeviceSecret } from "./deviceSecret";

const TIMEOUT_MS = 20_000;

/** The server was reached but didn't accept the request. */
class ServerError extends Error {
  constructor(
    message: string,
    readonly status: number,
  ) {
    super(message);
  }
}

/** Whether the server refused because something is going on already. */
export function isConflict(error: unknown): boolean {
  return error instanceof ServerError && error.status === 409;
}

/** Whether sending the same request again could work. */
export function canRetry(error: unknown): boolean {
  return !(error instanceof ServerError) || error.status >= 500;
}

/** Says what to do about an error from the server or from reaching it. */
export function explainError(error: unknown): string {
  return error instanceof ServerError
    ? "Something went wrong on the server. Try again later."
    : "Check your connection and try again.";
}

/** Sends a request to the server as this device. */
export async function send(
  method: string,
  path: string,
  body?: object,
): Promise<Response> {
  const secret = await getDeviceSecret();
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), TIMEOUT_MS);
  try {
    const response = await fetch(
      `${process.env.EXPO_PUBLIC_API_URL}/api${path}`,
      {
        method,
        headers: {
          Authorization: `Bearer ${secret}`,
          ...(body && { "Content-Type": "application/json" }),
        },
        body: body && JSON.stringify(body),
        signal: controller.signal,
      },
    );
    if (!response.ok) {
      throw new ServerError(
        `${method} ${path} failed: ${response.status}`,
        response.status,
      );
    }
    return response;
  } finally {
    clearTimeout(timer);
  }
}
