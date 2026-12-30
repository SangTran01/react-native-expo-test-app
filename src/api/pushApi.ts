import { send } from "./client";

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

export async function sendTestPush(): Promise<void> {
  await send("POST", "/push-token/test");
}
