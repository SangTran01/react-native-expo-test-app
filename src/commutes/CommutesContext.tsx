import {
  createContext,
  use,
  useEffect,
  useState,
  type PropsWithChildren,
} from "react";

import { explainError } from "@/api/client";
import * as api from "@/api/commutesApi";

import { findNextCommute, type NextCommute } from "./nextCommute";
import type { Commute, NewCommute } from "./types";

type CommutesContextValue = {
  isReady: boolean;
  /** Why loading failed and what to do about it. */
  loadError: string | null;
  reload: () => void;
  commutes: Commute[];
  /** The current time, to the minute. */
  now: Date;
  /** Null when no commute is being watched. */
  next: NextCommute | null;
  // These save to the server and reject if that fails.
  addCommute: (commute: NewCommute) => Promise<void>;
  updateCommute: (commute: Commute) => Promise<void>;
  setEnabled: (commute: Commute, enabled: boolean) => Promise<void>;
  deleteCommute: (id: string) => Promise<void>;
};

const CommutesContext = createContext<CommutesContextValue | null>(null);

export function CommutesProvider({ children }: PropsWithChildren) {
  const [isReady, setIsReady] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);
  const [commutes, setCommutes] = useState<Commute[]>([]);
  const now = useCurrentMinute();

  useEffect(() => {
    let ignore = false;
    api.listCommutes().then(
      (loaded) => {
        if (ignore) return;
        setCommutes(loaded);
        setIsReady(true);
      },
      (error) => {
        if (!ignore) setLoadError(explainError(error));
      },
    );
    return () => {
      ignore = true;
    };
  }, [attempt]);

  function reload() {
    setLoadError(null);
    setAttempt((current) => current + 1);
  }

  async function addCommute(commute: NewCommute) {
    const created = await api.createCommute(commute);
    setCommutes((current) => [...current, created]);
  }

  async function updateCommute(commute: Commute) {
    const updated = await api.replaceCommute(commute);
    setCommutes((current) =>
      current.map((item) => (item.id === updated.id ? updated : item)),
    );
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

  return (
    <CommutesContext
      value={{
        isReady,
        loadError,
        reload,
        commutes,
        now,
        next: findNextCommute(commutes, now),
        addCommute,
        updateCommute,
        setEnabled,
        deleteCommute,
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
