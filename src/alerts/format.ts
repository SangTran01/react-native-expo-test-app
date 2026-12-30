import { DAY_NAMES, formatClock, formatDate } from "@/commutes/format";

import type { SentAlert, SentProblem } from "./types";

export type AlertDay = { label: string; alerts: SentAlert[] };

/** Groups alerts, newest first, under "Today", "Yesterday" or a date. */
export function groupByDay(alerts: SentAlert[], now: Date): AlertDay[] {
  const days: AlertDay[] = [];
  for (const alert of alerts) {
    const label = formatDayOf(new Date(alert.sentAt), now);
    const last = days.at(-1);
    if (last?.label === label) last.alerts.push(alert);
    else days.push({ label, alerts: [alert] });
  }
  return days;
}

/** Formats a time as "at 7:58 AM", or "Tue at 7:58 AM" if it was on another day. */
export function formatMoment(date: Date, comparedTo: Date): string {
  const day = isSameDay(date, comparedTo)
    ? ""
    : `${DAY_NAMES[(date.getDay() + 6) % 7]} `;
  return `${day}at ${formatClock(date)}`;
}

/**
 * Formats how a problem ended, such as "Cleared at 7:58 AM, after 41 min".
 * If the alerts are out of date, says when a problem was last known to be going on.
 */
export function formatOutcome(
  { startedAt, clearedAt }: SentProblem,
  outdatedSince: Date | null,
): string {
  const started = new Date(startedAt);
  if (!clearedAt) {
    return outdatedSince
      ? `Still going on ${formatMoment(outdatedSince, started)}`
      : "Still going on";
  }
  const cleared = new Date(clearedAt);
  const minutes = (cleared.getTime() - started.getTime()) / 60_000;
  return `Cleared ${formatMoment(cleared, started)}, after ${formatDuration(minutes)}`;
}

export function formatReason({ minutesBefore }: SentAlert): string {
  const reason = "This affects a line on your commute.";
  if (minutesBefore === null) return reason;
  if (minutesBefore < 1) {
    return `${reason} We told you after your usual time to leave.`;
  }
  return `${reason} We told you ${minutesBefore} min before you usually leave.`;
}

function formatDuration(minutes: number): string {
  const total = Math.max(1, Math.round(minutes));
  const hours = Math.floor(total / 60);
  if (hours === 0) return `${total} min`;
  if (hours >= 48) return `${Math.round(hours / 24)} days`;
  return total % 60 === 0 ? `${hours} h` : `${hours} h ${total % 60} min`;
}

function formatDayOf(date: Date, now: Date): string {
  if (isSameDay(date, now)) return "Today";
  const yesterday = new Date(now);
  yesterday.setDate(now.getDate() - 1);
  return isSameDay(date, yesterday) ? "Yesterday" : formatDate(date);
}

function isSameDay(a: Date, b: Date): boolean {
  return a.toDateString() === b.toDateString();
}
