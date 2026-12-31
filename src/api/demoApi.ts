import type { Demo } from "@/demo/types";

import { send } from "./client";

/** Starts sending made-up notifications about a commute, and returns what to show meanwhile. */
export async function startDemo(commuteId: string): Promise<Demo> {
  const response = await send("POST", `/commutes/${commuteId}/demo`);
  return response.json();
}

export async function stopDemo(): Promise<void> {
  await send("DELETE", "/demo");
}
