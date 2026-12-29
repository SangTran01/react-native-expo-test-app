import {
  createContext,
  use,
  useEffect,
  useState,
  type PropsWithChildren,
} from "react";

import { findNextCommute } from "./nextCommute";
import { getSampleReport, sampleCommutes } from "./sampleData";
import type { Commute, CommuteReport } from "./types";

export type NewCommute = Omit<Commute, "id" | "enabled">;

type CommutesContextValue = {
  commutes: Commute[];
  /** The next commute's report, or null when no commute is being watched. */
  report: CommuteReport | null;
  addCommute: (commute: NewCommute) => void;
  setEnabled: (id: string, enabled: boolean) => void;
  simulateDelay: boolean;
  setSimulateDelay: (simulateDelay: boolean) => void;
};

const CommutesContext = createContext<CommutesContextValue | null>(null);

export function CommutesProvider({ children }: PropsWithChildren) {
  const [commutes, setCommutes] = useState(sampleCommutes);
  const [simulateDelay, setSimulateDelay] = useState(false);
  const now = useCurrentMinute();

  const next = findNextCommute(commutes, now);

  function addCommute(commute: NewCommute) {
    setCommutes((current) => [
      ...current,
      { ...commute, id: String(Date.now()), enabled: true },
    ]);
  }

  function setEnabled(id: string, enabled: boolean) {
    setCommutes((current) =>
      current.map((commute) =>
        commute.id === id ? { ...commute, enabled } : commute,
      ),
    );
  }

  return (
    <CommutesContext
      value={{
        commutes,
        report: next && getSampleReport(next, simulateDelay),
        addCommute,
        setEnabled,
        simulateDelay,
        setSimulateDelay,
      }}
    >
      {children}
    </CommutesContext>
  );
}

export function useCommutes(): CommutesContextValue {
  const value = use(CommutesContext);
  if (!value) {
    throw new Error("useCommutes must be used inside CommutesProvider");
  }
  return value;
}

/** Keeps the next commute right while the app stays open. */
function useCurrentMinute(): Date {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const timer = setInterval(() => setNow(new Date()), 60_000);
    return () => clearInterval(timer);
  }, []);
  return now;
}
