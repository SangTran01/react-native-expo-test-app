import { getLineName } from "./lines";
import type { NextCommute } from "./nextCommute";
import type { CommuteReport } from "./types";

/** Stands in for the server until it can report on a commute (step 3 in docs/PLAN.md). */
export function getSampleReport(
  next: NextCommute,
  simulateDelay: boolean,
): CommuteReport {
  return {
    ...next,
    checks: [
      ...next.commute.lines.map((id, index) =>
        simulateDelay && index === 0
          ? {
              name: getLineName(id),
              status: "problem" as const,
              summary: "Delays, signal problem",
            }
          : {
              name: getLineName(id),
              status: "ok" as const,
              summary: "No problems",
            },
      ),
      { name: "Weather", status: "ok", summary: "−2°, dry" },
    ],
  };
}
