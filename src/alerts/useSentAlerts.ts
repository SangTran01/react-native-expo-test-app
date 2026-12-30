import { useFocusEffect } from "expo-router";
import { useCallback, useState } from "react";
import { AppState } from "react-native";

import { listSentAlerts } from "@/api/alertsApi";
import { explainError } from "@/api/client";
import { readCache, writeCache } from "@/cache/cache";

import type { SentAlert } from "./types";

const REFRESH_MS = 60_000;

// After this long without an update, "still going on" could be wrong.
const MAX_AGE_MS = 5 * 60_000;

/** Loads what this device was sent, and keeps it current while on screen. */
export function useSentAlerts(now: Date) {
  const [loaded, setLoaded] = useState(() => readCache<SentAlert[]>("alerts"));
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      const latest = { data: await listSentAlerts(), loadedAt: Date.now() };
      setLoaded(latest);
      setError(null);
      writeCache("alerts", latest);
    } catch (error) {
      setError(explainError(error));
    }
  }, []);

  useFocusEffect(
    useCallback(() => {
      load();
      const timer = setInterval(load, REFRESH_MS);
      const subscription = AppState.addEventListener("change", (state) => {
        if (state === "active") load();
      });
      return () => {
        clearInterval(timer);
        subscription.remove();
      };
    }, [load]),
  );

  const isCurrent =
    !!loaded && !error && now.getTime() - loaded.loadedAt < MAX_AGE_MS;

  return {
    alerts: loaded?.data ?? null,
    /** When the alerts were loaded, if that was too long ago to be current. */
    outdatedSince: loaded && !isCurrent ? new Date(loaded.loadedAt) : null,
    error,
    retry: () => {
      setError(null);
      load();
    },
  };
}
