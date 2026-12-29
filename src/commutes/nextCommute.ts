import type { Commute, Weekday } from "./types";

export type NextCommute = {
  commute: Commute;
  /** 0 is today. */
  daysAway: number;
  weekday: Weekday;
};

/** Finds the enabled commute that is under way or starts soonest. */
export function findNextCommute(
  commutes: Commute[],
  now: Date,
): NextCommute | null {
  const time = toTimeString(now);
  const today = (now.getDay() + 6) % 7; // 0 is Monday

  // Up to 7, because a weekly commute that ended earlier today is next due in a week.
  for (let daysAway = 0; daysAway <= 7; daysAway++) {
    const weekday = (((today + daysAway) % 7) + 1) as Weekday;
    const [commute] = commutes
      .filter(
        (item) =>
          item.enabled &&
          item.days.includes(weekday) &&
          (daysAway > 0 || item.leaveUntil >= time),
      )
      .sort((a, b) => a.leaveFrom.localeCompare(b.leaveFrom));
    if (commute) return { commute, daysAway, weekday };
  }
  return null;
}

/** Formats a local time as "07:45". */
export function toTimeString(date: Date): string {
  const hours = String(date.getHours()).padStart(2, "0");
  const minutes = String(date.getMinutes()).padStart(2, "0");
  return `${hours}:${minutes}`;
}
