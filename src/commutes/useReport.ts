import { useEffect, useState } from "react";
import { AppState } from "react-native";

import { explainError } from "@/api/client";
import { getReport } from "@/api/commutesApi";
import { readCache, writeCache, type Cached } from "@/cache/cache";

import type { Commute, CommuteReport } from "./types";

const REFRESH_MS = 60_000;

// Sooner after a failure, because connections on the way tend to come and go.
const RETRY_MS = 15_000;

// After this long without an update, a report could hide a new problem.
const MAX_AGE_MS = 5 * 60_000;

// Most problems are over sooner than this, so older reports say nothing useful.
const MAX_LAST_AGE_MS = 60 * 60_000;

type Loaded = Cached<{ commute: Commute; report: CommuteReport }>;

/**
 * Loads a commute's report and keeps it current while the app is open.
 * There is room for one saved copy, so only the report on Today should be saved.
 */
export function useReport(
  commute: Commute,
  now: Date,
  isSaved: boolean,
  /** Loads the report again when this changes. */
  version: number,
) {
  const [loaded, setLoaded] = useState(() =>
    readCache<Loaded["data"]>("report"),
  );
  const [error, setError] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let ignore = false;
    let isLoading = false;
    let nextLoadAt = 0;

    async function load() {
      if (isLoading) return;
      isLoading = true;
      try {
        const report = await getReport(commute.id);
        nextLoadAt = Date.now() + REFRESH_MS;
        if (ignore) return;
        const latest = { data: { commute, report }, loadedAt: Date.now() };
        setLoaded(latest);
        setError(null);
        if (isSaved) writeCache("report", latest);
      } catch (error) {
        nextLoadAt = 0;
        if (!ignore) setError(explainError(error));
      } finally {
        isLoading = false;
      }
    }

    load();
    const timer = setInterval(() => {
      if (Date.now() >= nextLoadAt) load();
    }, RETRY_MS);
    const subscription = AppState.addEventListener("change", (state) => {
      if (state === "active") load();
    });
    return () => {
      ignore = true;
      clearInterval(timer);
      subscription.remove();
    };
  }, [commute, attempt, isSaved, version]);

  // Compares the whole commute, because editing it makes its last report wrong.
  const last =
    loaded && isSame(loaded.data.commute, commute)
      ? { report: loaded.data.report, loadedAt: loaded.loadedAt }
      : null;
  const age = last ? now.getTime() - last.loadedAt : Infinity;

  return {
    /** Null if there is no report recent enough to rely on. */
    report: last && age < MAX_AGE_MS ? last.report : null,
    /** An older report, to say what was known at the time. */
    last: last && age < MAX_LAST_AGE_MS ? last : null,
    error,
    retry: () => {
      setError(null);
      setAttempt((current) => current + 1);
    },
  };
}

/** Ignores whether it is on, which doesn't change the report. */
function isSame(a: Commute, b: Commute): boolean {
  return (
    JSON.stringify({ ...a, enabled: true }) ===
    JSON.stringify({ ...b, enabled: true })
  );
}
