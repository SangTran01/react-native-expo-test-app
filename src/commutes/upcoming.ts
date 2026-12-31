import { toMinutes, toTimeString } from "./time";
import type { Commute, Weekday } from "./types";

/** A commute, and the next time it is made. */
export type UpcomingCommute = {
  commute: Commute;
  /** 0 is today. */
  daysAway: number;
  weekday: Weekday;
  /** Whether it is time to leave, or will be within an hour. */
  isSoon: boolean;
  /** Whether it was time to leave a while ago, so people are probably on their way. */
  isUnderWay: boolean;
};

const SOON_MINUTES = 60;

/** Finds when each enabled commute is made next, soonest first. */
export function findUpcoming(
  commutes: Commute[],
  now: Date,
): UpcomingCommute[] {
  const time = toTimeString(now);
  const today = (now.getDay() + 6) % 7; // 0 is Monday
  return commutes
    .filter((commute) => commute.enabled)
    .map((commute) => findNext(commute, time, today))
    .filter((item) => item !== null)
    .sort(
      (a, b) =>
        a.daysAway - b.daysAway ||
        a.commute.leaveFrom.localeCompare(b.commute.leaveFrom),
    );
}

function findNext(
  commute: Commute,
  time: string,
  today: number,
): UpcomingCommute | null {
  // How long a trip takes is known only if it was planned by when to arrive.
  const endsAt = commute.arrival?.arriveBy ?? commute.leaveUntil;

  // Up to 7, because a weekly commute that ended earlier today is next due in a week.
  for (let daysAway = 0; daysAway <= 7; daysAway++) {
    const weekday = (((today + daysAway) % 7) + 1) as Weekday;
    if (commute.days.includes(weekday) && (daysAway > 0 || endsAt >= time)) {
      const isUnderWay = daysAway === 0 && commute.leaveUntil < time;
      const wait = toMinutes(commute.leaveFrom) - toMinutes(time);
      const isSoon = daysAway === 0 && !isUnderWay && wait <= SOON_MINUTES;
      return { commute, daysAway, weekday, isSoon, isUnderWay };
    }
  }
  return null;
}
