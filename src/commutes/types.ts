/** 1 is Monday and 7 is Sunday. */
export type Weekday = 1 | 2 | 3 | 4 | 5 | 6 | 7;

export type Direction = "northbound" | "southbound" | "eastbound" | "westbound";

export type CommuteLine = {
  /** An ID from lines.ts. */
  id: string;
  /** Null means both directions. */
  direction: Direction | null;
};

export type Commute = {
  id: string;
  name: string;
  lines: CommuteLine[];
  days: Weekday[];
  /** 24-hour local time, such as "07:45". */
  leaveFrom: string;
  leaveUntil: string;
  enabled: boolean;
};

export type NewCommute = Omit<Commute, "id" | "enabled">;

export type LineReport = CommuteLine & {
  /** "unavailable" means there is no current data, so there may be a problem. */
  status: "ok" | "problem" | "unavailable";
  problems: string[];
};

/** The state of a commute's lines right now. */
export type CommuteReport = {
  /** When the server last read the TTC feed. */
  checkedAt: string | null;
  lines: LineReport[];
};
