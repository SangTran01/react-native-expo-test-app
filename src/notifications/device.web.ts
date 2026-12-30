// The web version is only for development, so it has no notifications.
export const isSupported = false;

export type TapData = { sentAt?: unknown; hasProblems?: unknown };

export async function isAllowed(): Promise<boolean> {
  return false;
}

export async function askPermission(): Promise<boolean> {
  return false;
}

export async function getPushToken(): Promise<string> {
  throw new Error("Notifications aren't supported on the web.");
}

export function onTap(_listener: (data: TapData) => void): () => void {
  return () => {};
}
