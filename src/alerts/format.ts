import { DAY_NAMES, formatDate, formatTime } from "@/commutes/format";
import { toTimeString } from "@/commutes/time";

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

export function formatClock(date: string): string {
  return formatTime(toTimeString(new Date(date)));
}

/** Formats how a problem ended, such as "Cleared at 7:58 AM, after 41 min". */
export function formatOutcome({ startedAt, clearedAt }: SentProblem): string {
  if (!clearedAt) return "Still going on";
  const cleared = new Date(clearedAt);
  const day = isSameDay(cleared, new Date(startedAt))
    ? ""
    : `${DAY_NAMES[(cleared.getDay() + 6) % 7]} `;
  const minutes = (cleared.getTime() - Date.parse(startedAt)) / 60_000;
  return `Cleared ${day}at ${formatClock(clearedAt)}, after ${formatDuration(minutes)}`;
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
