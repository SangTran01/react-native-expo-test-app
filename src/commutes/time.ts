const DAY = 24 * 60;

/** Converts a time such as "07:45" to minutes after midnight. */
export function toMinutes(time: string): number {
  const [hours, minutes] = time.split(":").map(Number);
  return hours * 60 + minutes;
}

/** Adds minutes to a time such as "07:45", stopping just before midnight. */
export function addMinutes(time: string, minutes: number): string {
  return format(Math.min(toMinutes(time) + minutes, DAY - 1));
}

/** Moves a time by as much as another one changed, passing midnight if needed. */
export function moveWith(time: string, before: string, after: string): string {
  const moved = toMinutes(time) + toMinutes(after) - toMinutes(before);
  return format((moved + DAY) % DAY);
}

/** Formats a local time as "07:45". */
export function toTimeString(date: Date): string {
  return format(date.getHours() * 60 + date.getMinutes());
}

function format(total: number): string {
  const pad = (value: number) => String(value).padStart(2, "0");
  return `${pad(Math.floor(total / 60))}:${pad(total % 60)}`;
}
