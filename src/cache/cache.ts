import { storage } from "./storage";

// Increase this when a cached type changes, so that old copies are ignored.
const VERSION = 5;

/** Data, usually from the server, and when it was loaded. */
export type Cached<T> = { data: T; loadedAt: number };

type Key = "commutes" | "report" | "alerts" | "departure" | "unsentDeparture";

/** Returns the last saved copy, or null if there is none that can be used. */
export function readCache<T>(key: Key): Cached<T> | null {
  try {
    const saved = JSON.parse(storage.get(`last-${key}`) ?? "null");
    return saved?.version === VERSION ? saved : null;
  } catch {
    return null;
  }
}

/** Saves a copy for when the server can't be reached. */
export function writeCache<T>(key: Key, { data, loadedAt }: Cached<T>) {
  try {
    storage.set(
      `last-${key}`,
      JSON.stringify({ version: VERSION, data, loadedAt }),
    );
  } catch {
    // The app works without it, so a full disk shouldn't stop anything.
  }
}
