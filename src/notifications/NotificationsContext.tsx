import { router } from "expo-router";
import {
  createContext,
  use,
  useEffect,
  useState,
  type PropsWithChildren,
} from "react";

import { explainError } from "@/api/client";
import * as api from "@/api/pushApi";

import * as device from "./device";

type NotificationsContextValue = {
  /** Null until it has loaded. */
  isOn: boolean | null;
  loadError: string | null;
  reload: () => void;
  /** Resolves to false if the user hasn't allowed notifications. Rejects if saving fails. */
  turnOn: () => Promise<boolean>;
  turnOff: () => Promise<void>;
};

const NotificationsContext = createContext<NotificationsContextValue | null>(
  null,
);

export function NotificationsProvider({ children }: PropsWithChildren) {
  const [isOn, setIsOn] = useState<boolean | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    if (!device.isSupported) return;
    let ignore = false;
    refresh().then(
      (value) => {
        if (!ignore) setIsOn(value);
      },
      (error) => {
        if (!ignore) setLoadError(explainError(error));
      },
    );
    return () => {
      ignore = true;
    };
  }, [attempt]);

  useEffect(() => device.onTap(openAlert), []);

  function reload() {
    setLoadError(null);
    setAttempt((current) => current + 1);
  }

  async function turnOn() {
    if (!(await device.askPermission())) return false;
    await api.savePushToken(await device.getPushToken());
    setIsOn(true);
    return true;
  }

  async function turnOff() {
    await api.deletePushToken();
    setIsOn(false);
  }

  return (
    <NotificationsContext value={{ isOn, loadError, reload, turnOn, turnOff }}>
      {children}
    </NotificationsContext>
  );
}

export function useNotifications(): NotificationsContextValue {
  const value = use(NotificationsContext);
  if (!value) throw new Error("useNotifications needs a NotificationsProvider");
  return value;
}

/** Shows the details of a problem, or the next commute for a plain reminder. */
function openAlert({ sentAt, hasProblems }: device.TapData) {
  if (hasProblems && typeof sentAt === "string") {
    router.navigate({ pathname: "/alerts", params: { sentAt } });
  } else {
    router.navigate("/");
  }
}

/** Returns whether notifications are on, and sends the current token because it can change. */
async function refresh(): Promise<boolean> {
  const isOn = (await api.getPushEnabled()) && (await device.isAllowed());
  if (isOn) await api.savePushToken(await device.getPushToken());
  return isOn;
}
