import {
  createContext,
  use,
  useEffect,
  useRef,
  useState,
  type PropsWithChildren,
} from "react";
import { AppState } from "react-native";

import { explainError } from "@/api/client";
import * as api from "@/api/commutesApi";
import { readCache, writeCache } from "@/cache/cache";

import type { Commute, NewCommute } from "./types";
import { findUpcoming, type Departure, type UpcomingCommute } from "./upcoming";

type CommutesContextValue = {
  /** Whether there are commutes to show, which may be a copy from last time. */
  isReady: boolean;
  /** Why loading failed and what to do about it. */
  loadError: string | null;
  reload: () => void;
  commutes: Commute[];
  /** The current time, to the minute. */
  now: Date;
  /** The commutes being watched, soonest first. */
  upcoming: UpcomingCommute[];
  /** Records that someone left for a trip, or null to take that back. Kept only on this phone. */
  setDeparture: (departure: Departure | null) => void;
  // These save to the server and reject if that fails.
  addCommute: (commute: NewCommute) => Promise<void>;
  updateCommute: (commute: Commute) => Promise<void>;
  setEnabled: (commute: Commute, enabled: boolean) => Promise<void>;
  deleteCommute: (id: string) => Promise<void>;
};

const RETRY_MS = 30_000;

const CommutesContext = createContext<CommutesContextValue | null>(null);

export function CommutesProvider({ children }: PropsWithChildren) {
  // Null until there is something to show.
  const [saved, setSaved] = useState(
    () => readCache<Commute[]>("commutes")?.data ?? null,
  );
  const [departure, setDeparture] = useState(
    () => readCache<Departure | null>("departure")?.data ?? null,
  );
  const [loadError, setLoadError] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);
  const changes = useRef(0);
  const now = useCurrentMinute();
  const commutes = saved ?? [];

  function setCommutes(change: (current: Commute[]) => Commute[]) {
    changes.current++;
    setSaved((current) => change(current ?? []));
  }

  useEffect(() => {
    let ignore = false;
    const changesBefore = changes.current;
    api.listCommutes().then(
      (loaded) => {
        if (ignore) return;
        if (changes.current !== changesBefore) {
          // Something was changed meanwhile, so this list may be out of date.
          setAttempt((current) => current + 1);
          return;
        }
        setSaved((current) => keepUnchanged(current ?? [], loaded));
        setLoadError(null);
      },
      (error) => {
        if (!ignore) setLoadError(explainError(error));
      },
    );
    return () => {
      ignore = true;
    };
  }, [attempt]);

  useEffect(() => {
    if (saved) writeCache("commutes", { data: saved, loadedAt: Date.now() });
  }, [saved]);

  // Catches up by itself once there is a connection again.
  useEffect(() => {
    if (!loadError) return;
    const retry = () => setAttempt((current) => current + 1);
    const timer = setInterval(retry, RETRY_MS);
    const subscription = AppState.addEventListener("change", (state) => {
      if (state === "active") retry();
    });
    return () => {
      clearInterval(timer);
      subscription.remove();
    };
  }, [loadError]);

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
        isReady: saved !== null,
        loadError,
        reload,
        commutes,
        now,
        upcoming: findUpcoming(commutes, now, departure),
        setDeparture: (departure) => {
          setDeparture(departure);
          writeCache("departure", { data: departure, loadedAt: Date.now() });
        },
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

/** Keeps the same objects for commutes that are the same, so that their reports aren't loaded again. */
function keepUnchanged(current: Commute[], loaded: Commute[]): Commute[] {
  return loaded.map((commute) => {
    const text = JSON.stringify(commute);
    return current.find((item) => JSON.stringify(item) === text) ?? commute;
  });
}

/** Keeps the upcoming commutes right while the app stays open. */
function useCurrentMinute(): Date {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const update = () => setNow(new Date());
    const timer = setInterval(update, 60_000);
    // The timer stops while the app is in the background.
    const subscription = AppState.addEventListener("change", (state) => {
      if (state === "active") update();
    });
    return () => {
      clearInterval(timer);
      subscription.remove();
    };
  }, []);
  return now;
}
