import {
  createContext,
  use,
  useEffect,
  useState,
  type PropsWithChildren,
} from "react";
import { AppState } from "react-native";

import * as api from "@/api/demoApi";

import type { Demo, DemoStep } from "./types";

type DemoContextValue = {
  /** Null unless a demo is running. */
  demo: Demo | null;
  /** Where that demo is now. */
  step: DemoStep | null;
  /** Rejects if the server can't be reached. */
  start: (commuteId: string) => Promise<void>;
  stop: () => void;
};

const UPDATE_MS = 1_000;

const DemoContext = createContext<DemoContextValue | null>(null);

/** Plays a demo in the app, at the same pace as the server sends its notifications. */
export function DemoProvider({ children }: PropsWithChildren) {
  const [running, setRunning] = useState<{
    demo: Demo;
    startedAt: number;
  } | null>(null);
  const [step, setStep] = useState<DemoStep | null>(null);

  useEffect(() => {
    if (!running) return;
    const { demo, startedAt } = running;
    // By the clock, because timers stop while the phone is locked.
    function update() {
      const seconds = (Date.now() - startedAt) / 1000;
      if (seconds >= demo.endsAfterSeconds) setRunning(null);
      else setStep(findStep(demo, seconds));
    }

    const timer = setInterval(update, UPDATE_MS);
    const subscription = AppState.addEventListener("change", (state) => {
      if (state === "active") update();
    });
    return () => {
      clearInterval(timer);
      subscription.remove();
    };
  }, [running]);

  async function start(commuteId: string) {
    const demo = await api.startDemo(commuteId);
    setStep(findStep(demo, 0));
    setRunning({ demo, startedAt: Date.now() });
  }

  function stop() {
    setRunning(null);
    // If this fails, the last notifications still come, but they end by themselves.
    api.stopDemo().catch(() => {});
  }

  return (
    <DemoContext
      value={{
        demo: running?.demo ?? null,
        step: running && step,
        start,
        stop,
      }}
    >
      {children}
    </DemoContext>
  );
}

export function useDemo(): DemoContextValue {
  const value = use(DemoContext);
  if (!value) throw new Error("useDemo needs a DemoProvider");
  return value;
}

/** The first step shows until its notification comes, so that there is something to see at once. */
function findStep({ steps }: Demo, seconds: number): DemoStep {
  return steps.findLast((step) => step.afterSeconds <= seconds) ?? steps[0];
}
