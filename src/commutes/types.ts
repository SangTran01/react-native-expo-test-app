/** 1 is Monday and 7 is Sunday. */
export type Weekday = 1 | 2 | 3 | 4 | 5 | 6 | 7;

export type Direction = "northbound" | "southbound" | "eastbound" | "westbound";

export type CommuteLine = {
  id: string;
  name: string;
  /** Null means both directions. */
  direction: Direction | null;
  /** Names of the stops to get on and off at, if known. */
  from: string | null;
  to: string | null;
  /** The TTC stops passed, or empty to watch the whole line. */
  stopIds: string[];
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

export type LineReport = Pick<CommuteLine, "id" | "name" | "direction"> & {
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
