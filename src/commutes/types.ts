/** 1 is Monday and 7 is Sunday. */
export type Weekday = 1 | 2 | 3 | 4 | 5 | 6 | 7;

export type Commute = {
  id: string;
  name: string;
  /** IDs from lines.ts. */
  lines: string[];
  days: Weekday[];
  /** 24-hour local time, such as "07:45". */
  leaveFrom: string;
  leaveUntil: string;
  enabled: boolean;
};

export type NewCommute = Omit<Commute, "id" | "enabled">;

export type Status = "ok" | "problem";

export type Check = {
  /** A line name, or "Weather". */
  name: string;
  status: Status;
  summary: string;
};

/** Whether the next commute is OK, and why. */
export type CommuteReport = {
  commute: Commute;
  /** 0 is today. */
  daysAway: number;
  weekday: Weekday;
  checks: Check[];
};
