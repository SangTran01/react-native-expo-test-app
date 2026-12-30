import { useEffect, useState } from "react";

import { explainError } from "@/api/client";

type Outcome<T> = { key: string; results?: T; error?: string };

/**
 * Runs a search shortly after its key stops changing, and ignores answers to earlier keys.
 * A null key means there is nothing to search for.
 */
export function useSearch<T>(
  key: string | null,
  search: (key: string) => Promise<T>,
) {
  const [outcome, setOutcome] = useState<Outcome<T> | null>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    if (key === null) return;
    let ignore = false;
    const timer = setTimeout(() => {
      search(key).then(
        (results) => {
          if (!ignore) setOutcome({ key, results });
        },
        (error) => {
          if (!ignore) setOutcome({ key, error: explainError(error) });
        },
      );
    }, 400);
    return () => {
      ignore = true;
      clearTimeout(timer);
    };
  }, [key, search, attempt]);

  const current = outcome?.key === key ? outcome : null;
  return {
    results: current?.results,
    error: current?.error ?? null,
    retry: () => {
      setOutcome(null);
      setAttempt((value) => value + 1);
    },
  };
}
