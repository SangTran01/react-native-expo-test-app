import {
  createContext,
  use,
  useEffect,
  useState,
  type PropsWithChildren,
} from "react";

import * as api from "@/api/commutesApi";

import { findNextCommute } from "./nextCommute";
import { getSampleReport } from "./sampleReport";
import type { Commute, CommuteReport, NewCommute } from "./types";

type LoadStatus = "loading" | "ready" | "failed";

type CommutesContextValue = {
  status: LoadStatus;
  reload: () => void;
  commutes: Commute[];
  /** The next commute's report, or null when no commute is being watched. */
  report: CommuteReport | null;
  // These save to the server and reject if that fails.
  addCommute: (commute: NewCommute) => Promise<void>;
  setEnabled: (commute: Commute, enabled: boolean) => Promise<void>;
  deleteCommute: (id: string) => Promise<void>;
  simulateDelay: boolean;
  setSimulateDelay: (simulateDelay: boolean) => void;
};

const CommutesContext = createContext<CommutesContextValue | null>(null);

export function CommutesProvider({ children }: PropsWithChildren) {
  const [status, setStatus] = useState<LoadStatus>("loading");
  const [attempt, setAttempt] = useState(0);
  const [commutes, setCommutes] = useState<Commute[]>([]);
  const [simulateDelay, setSimulateDelay] = useState(false);
  const now = useCurrentMinute();

  useEffect(() => {
    let ignore = false;
    api.listCommutes().then(
      (loaded) => {
        if (ignore) return;
        setCommutes(loaded);
        setStatus("ready");
      },
      () => {
        if (!ignore) setStatus("failed");
      },
    );
    return () => {
      ignore = true;
    };
  }, [attempt]);

  function reload() {
    setStatus("loading");
    setAttempt((current) => current + 1);
  }

  async function addCommute(commute: NewCommute) {
    const created = await api.createCommute(commute);
    setCommutes((current) => [...current, created]);
  }

  async function setEnabled(commute: Commute, enabled: boolean) {
    const showEnabled = (value: boolean) =>
      setCommutes((current) =>
        current.map((item) =>
          item.id === commute.id ? { ...item, enabled: value } : item,
        ),
      );

    // Move the switch straight away, and put it back if saving fails.
    showEnabled(enabled);
    try {
      await api.replaceCommute({ ...commute, enabled });
    } catch (error) {
      showEnabled(commute.enabled);
      throw error;
    }
  }

  async function deleteCommute(id: string) {
    await api.deleteCommute(id);
    setCommutes((current) => current.filter((item) => item.id !== id));
  }

  const next = findNextCommute(commutes, now);

  return (
    <CommutesContext
      value={{
        status,
        reload,
        commutes,
        report: next && getSampleReport(next, simulateDelay),
        addCommute,
        setEnabled,
        deleteCommute,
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
