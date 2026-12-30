import type { Weekday } from "./types";

export const DAY_NAMES = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];

/** Formats days as "Mon–Fri", "Every day" or "Mon, Wed". */
export function formatDays(days: Weekday[]): string {
  const sorted = [...days].sort((a, b) => a - b);
  const key = sorted.join("");
  if (key === "1234567") return "Every day";
  if (key === "12345") return "Mon–Fri";
  return sorted.map((day) => DAY_NAMES[day - 1]).join(", ");
}

/** Formats a day as "Today", "Tomorrow" or "Wed". */
export function formatDay(daysAway: number, weekday: Weekday): string {
  if (daysAway === 0) return "Today";
  if (daysAway === 1) return "Tomorrow";
  return DAY_NAMES[weekday - 1];
}

/** Formats "07:45" and "08:15" as "7:45–8:15 AM". */
export function formatWindow(from: string, until: string): string {
  const start = toTwelveHour(from);
  const end = toTwelveHour(until);
  return start.period === end.period
    ? `${start.time}–${end.time} ${end.period}`
    : `${start.time} ${start.period}–${end.time} ${end.period}`;
}

/** Formats "09:59" as "9:59 AM". */
export function formatTime(time: string): string {
  const twelveHour = toTwelveHour(time);
  return `${twelveHour.time} ${twelveHour.period}`;
}

function toTwelveHour(time: string) {
  const [hours, minutes] = time.split(":");
  const hour = Number(hours);
  return {
    time: `${hour % 12 || 12}:${minutes}`,
    period: hour < 12 ? "AM" : "PM",
  };
}
