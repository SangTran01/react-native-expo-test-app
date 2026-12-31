import { isConflict, send } from "./client";

/** Returns whether the server has somewhere to send this device's notifications. */
export async function getPushEnabled(): Promise<boolean> {
  const response = await send("GET", "/push-token");
  const { enabled } = await response.json();
  return enabled;
}

export async function savePushToken(token: string): Promise<void> {
  await send("PUT", "/push-token", { token });
}

export async function deletePushToken(): Promise<void> {
  await send("DELETE", "/push-token");
}

/** Starts sending made-up notifications. Returns how many, or null if some are on their way already. */
export async function startDemo(commuteId: string): Promise<number | null> {
  try {
    const response = await send("POST", `/commutes/${commuteId}/demo`);
    const { count } = await response.json();
    return count;
  } catch (error) {
    if (isConflict(error)) return null;
    throw error;
  }
}

export async function sendTestPush(): Promise<void> {
  await send("POST", "/push-token/test");
}
