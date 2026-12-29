import { createContext, use, useState, type PropsWithChildren } from "react";

import { getSampleReport, sampleCommutes } from "./sampleData";
import type { Commute, CommuteReport } from "./types";

type CommutesContextValue = {
  commutes: Commute[];
  /** The next commute's report, or null when every commute is off. */
  report: CommuteReport | null;
  setEnabled: (id: string, enabled: boolean) => void;
  simulateDelay: boolean;
  setSimulateDelay: (simulateDelay: boolean) => void;
};

const CommutesContext = createContext<CommutesContextValue | null>(null);

export function CommutesProvider({ children }: PropsWithChildren) {
  const [commutes, setCommutes] = useState(sampleCommutes);
  const [simulateDelay, setSimulateDelay] = useState(false);

  const nextCommute = commutes.find((commute) => commute.enabled);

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
        report: nextCommute
          ? getSampleReport(nextCommute, simulateDelay)
          : null,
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
