import { useFocusEffect } from "expo-router";
import { useCallback, useState } from "react";
import { AppState } from "react-native";

import { listSentAlerts } from "@/api/alertsApi";
import { explainError } from "@/api/client";

import type { SentAlert } from "./types";

const REFRESH_MS = 60_000;

/** Loads what this device was sent, and keeps it current while on screen. */
export function useSentAlerts() {
  const [alerts, setAlerts] = useState<SentAlert[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      setAlerts(await listSentAlerts());
      setError(null);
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

  return {
    alerts,
    error,
    retry: () => {
      setError(null);
      load();
    },
  };
}
