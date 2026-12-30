import type { Commute, CommuteReport, NewCommute } from "@/commutes/types";

import { getDeviceSecret } from "./deviceSecret";

const TIMEOUT_MS = 15_000;

/** The server was reached but didn't accept the request. */
class ServerError extends Error {}

/** Says what to do about an error thrown by one of the functions below. */
export function explainError(error: unknown): string {
  return error instanceof ServerError
    ? "Something went wrong on the server. Try again later."
    : "Check your connection and try again.";
}

export async function listCommutes(): Promise<Commute[]> {
  const response = await send("GET", "");
  return response.json();
}

export async function createCommute(commute: NewCommute): Promise<Commute> {
  const response = await send("POST", "", commute);
  return response.json();
}

export async function replaceCommute({ id, ...rest }: Commute): Promise<void> {
  await send("PUT", `/${id}`, rest);
}

export async function getReport(id: string): Promise<CommuteReport> {
  const response = await send("GET", `/${id}/report`);
  return response.json();
}

export async function deleteCommute(id: string): Promise<void> {
  await send("DELETE", `/${id}`);
}

async function send(
  method: string,
  path: string,
  body?: object,
): Promise<Response> {
  const secret = await getDeviceSecret();
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), TIMEOUT_MS);
  try {
    const response = await fetch(
      `${process.env.EXPO_PUBLIC_API_URL}/api/commutes${path}`,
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
      throw new ServerError(`${method} commutes failed: ${response.status}`);
    }
    return response;
  } finally {
    clearTimeout(timer);
  }
}
