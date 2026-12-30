import { useEffect, useState } from "react";
import { AppState } from "react-native";

import { explainError } from "@/api/client";
import { getReport } from "@/api/commutesApi";

import type { Commute, CommuteReport } from "./types";

const REFRESH_MS = 60_000;

// After this long without an update, a report could hide a new problem.
const MAX_AGE_MS = 5 * 60_000;

type Loaded = { commute: Commute; report: CommuteReport; loadedAt: number };

/** Loads a commute's report and keeps it current while the app is open. */
export function useReport(commute: Commute) {
  const [loaded, setLoaded] = useState<Loaded | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let ignore = false;

    async function load() {
      try {
        const report = await getReport(commute.id);
        if (ignore) return;
        setLoaded({ commute, report, loadedAt: Date.now() });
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

    load();
    const timer = setInterval(load, REFRESH_MS);
    const subscription = AppState.addEventListener("change", (state) => {
      if (state === "active") load();
    });
    return () => {
      ignore = true;
      clearInterval(timer);
      subscription.remove();
    };
  }, [commute, attempt]);

  return {
    // Compares the whole commute, because editing it makes its last report wrong.
    report: loaded?.commute === commute ? loaded.report : undefined,
    error,
    retry: () => {
      setError(null);
      setAttempt((current) => current + 1);
    },
  };
}
