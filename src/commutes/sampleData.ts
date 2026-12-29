// Stands in for the server until the commutes API exists (step 3 in docs/PLAN.md).
import type { Commute, CommuteReport } from "./types";

export const sampleCommutes: Commute[] = [
  {
    id: "to-work",
    name: "To work",
    lines: ["Line 1", "Milton GO"],
    days: [1, 2, 3, 4, 5],
    leaveFrom: "07:45",
    leaveUntil: "08:15",
    enabled: true,
  },
  {
    id: "home",
    name: "Home",
    lines: ["Milton GO", "Line 1"],
    days: [1, 2, 3, 4, 5],
    leaveFrom: "17:00",
    leaveUntil: "17:30",
    enabled: true,
  },
];

export function getSampleReport(
  commute: Commute,
  simulateDelay: boolean,
): CommuteReport {
  return {
    commute,
    checks: [
      ...commute.lines.map((name) =>
        simulateDelay && name === "Line 1"
          ? {
              name,
              status: "problem" as const,
              summary: "Delays, signal problem",
            }
          : { name, status: "ok" as const, summary: "No problems" },
      ),
      { name: "Weather", status: "ok", summary: "−2°, dry" },
    ],
  };
}
