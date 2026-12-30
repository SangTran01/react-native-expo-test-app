import type { SentAlert } from "@/alerts/types";

import { send } from "./client";

/** Lists what this device was sent in the last 30 days, newest first. */
export async function listSentAlerts(): Promise<SentAlert[]> {
  const response = await send("GET", "/notifications");
  return response.json();
}
