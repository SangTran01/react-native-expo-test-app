import { getRandomBytesAsync } from "expo-crypto";

import { secretStorage } from "./secretStorage";

const KEY = "device-secret";

let pending: Promise<string> | undefined;

/** Returns the secret that identifies this device to the server, creating it on first use. */
export function getDeviceSecret(): Promise<string> {
  // Shared, so that two requests at first launch can't create two secrets.
  pending ??= loadOrCreate().catch((error) => {
    pending = undefined;
    throw error;
  });
  return pending;
}

async function loadOrCreate(): Promise<string> {
  const saved = await secretStorage.get(KEY);
  if (saved) return saved;

  const bytes = await getRandomBytesAsync(32);
  const secret = Array.from(bytes, (byte) =>
    byte.toString(16).padStart(2, "0"),
  ).join("");
  await secretStorage.set(KEY, secret);
  return secret;
}
