import { useEffect, useState } from "react";
import { AppState } from "react-native";

import { explainError } from "@/api/client";
import { getReport } from "@/api/commutesApi";

import type { CommuteReport } from "./types";

const REFRESH_MS = 60_000;

// After this long without an update, a report could hide a new problem.
const MAX_AGE_MS = 5 * 60_000;

type Loaded = { commuteId: string; report: CommuteReport; loadedAt: number };

/** Loads a commute's report and keeps it current while the app is open. */
export function useReport(commuteId: string | undefined) {
  const [loaded, setLoaded] = useState<Loaded | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    if (!commuteId) return;
    let ignore = false;

    async function load(id: string) {
      try {
        const report = await getReport(id);
        if (ignore) return;
        setLoaded({ commuteId: id, report, loadedAt: Date.now() });
        setError(null);
      } catch (error) {
        if (ignore) return;
        setLoaded((current) =>
          current && Date.now() - current.loadedAt < MAX_AGE_MS
            ? current
            : null,
        );
        setError(explainError(error));
      }
    }

    load(commuteId);
    const timer = setInterval(() => load(commuteId), REFRESH_MS);
    const subscription = AppState.addEventListener("change", (state) => {
      if (state === "active") load(commuteId);
    });
    return () => {
      ignore = true;
      clearInterval(timer);
      subscription.remove();
    };
  }, [commuteId, attempt]);

  return {
    report: loaded?.commuteId === commuteId ? loaded?.report : undefined,
    error,
    retry: () => {
      setError(null);
      setAttempt((current) => current + 1);
    },
  };
}
