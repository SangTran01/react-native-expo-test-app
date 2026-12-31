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
  /** Whether they said they left, or it was time to a while ago. */
  isUnderWay: boolean;
  /** When they said they left, as a timestamp. Null if they didn't. */
  leftAt: number | null;
};

/** A trip that someone said they left for. */
export type Departure = {
  commuteId: string;
  /** The commute's time to leave, because moving it makes this another trip. */
  leaveFrom: string;
  leftAt: number;
  /** When they should arrive, which can be later than planned. */
  endsAt: string;
};

const SOON_MINUTES = 60;

/** Finds when each enabled commute is made next, soonest first. */
export function findUpcoming(
  commutes: Commute[],
  now: Date,
  departure: Departure | null,
): UpcomingCommute[] {
  const isToday =
    departure &&
    new Date(departure.leftAt).toDateString() === now.toDateString();
  const time = toTimeString(now);
  const today = (now.getDay() + 6) % 7; // 0 is Monday
  return commutes
    .filter((commute) => commute.enabled)
    .map((commute) =>
      findNext(commute, time, today, isToday ? departure : null),
    )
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
  departure: Departure | null,
): UpcomingCommute | null {
  const left =
    departure?.commuteId === commute.id &&
    departure.leaveFrom === commute.leaveFrom
      ? departure
      : null;
  // How long a trip takes is known only if it was planned by when to arrive.
  const plannedEnd = commute.arrival?.arriveBy ?? commute.leaveUntil;
  const endsAt = left && left.endsAt > plannedEnd ? left.endsAt : plannedEnd;

  // Up to 7, because a weekly commute that ended earlier today is next due in a week.
  for (let daysAway = 0; daysAway <= 7; daysAway++) {
    const weekday = (((today + daysAway) % 7) + 1) as Weekday;
    if (commute.days.includes(weekday) && (daysAway > 0 || endsAt >= time)) {
      const leftAt = daysAway === 0 ? (left?.leftAt ?? null) : null;
      const isUnderWay =
        leftAt !== null || (daysAway === 0 && commute.leaveUntil < time);
      const wait = toMinutes(commute.leaveFrom) - toMinutes(time);
      const isSoon = daysAway === 0 && !isUnderWay && wait <= SOON_MINUTES;
      return { commute, daysAway, weekday, isSoon, isUnderWay, leftAt };
    }
  }
  return null;
}
