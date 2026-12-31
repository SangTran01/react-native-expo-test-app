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
  /** Names of the stops in between. Null if they aren't known. */
  via: string[] | null;
  /** The stops passed, or empty to watch the whole line. */
  stopIds: string[];
  /** Which GO train or bus the trip was planned with. Null for other lines. */
  ride: PlannedRide | null;
};

export type PlannedRide = {
  /** From leaving to when it departs. */
  boardAfterMinutes: number;
  waitMinutes: number;
  rideMinutes: number;
};

/** How long each part of a trip takes, for one planned to arrive on time. */
export type ArrivalPlan = {
  /** 24-hour local time, such as "08:45". */
  arriveBy: string;
  walkMinutes: number;
  /** On the first line. */
  rideMinutes: number;
  /** From getting off the first line to arriving. */
  restMinutes: number;
};

export type Commute = {
  id: string;
  name: string;
  lines: CommuteLine[];
  days: Weekday[];
  /** 24-hour local time, such as "07:45". */
  leaveFrom: string;
  leaveUntil: string;
  /** Null if the user chose when to leave. Otherwise leaveFrom is the usual time. */
  arrival: ArrivalPlan | null;
  /** How long before leaving to send a reminder. Null means never. */
  remindMinutes: number | null;
  enabled: boolean;
};

export type NewCommute = Omit<Commute, "id" | "enabled">;

export type LineReport = Pick<CommuteLine, "id" | "name" | "direction"> & {
  /** "unavailable" means there is no current data, so there may be a problem. */
  status: "ok" | "problem" | "unavailable";
  problems: string[];
  /** Set if the only problem is a train that is a little late. 0 if it isn't known by how much. */
  minutesLate?: number | null;
};

/** When to leave for a trip about to start, as 24-hour local times. */
export type LeaveTime = {
  leaveAt: string;
  /** Null if there is no more to go on than the usual time. */
  arriveAt: string | null;
  /** When the first streetcar or bus is due. Null unless live times are known. */
  boardAt: string | null;
  /** Why the trip would end too late. Null if it wouldn't. */
  late: {
    reason: "pastUsualTime" | "gap" | "slowRide" | "missedConnection";
    /** How long the first ride takes now, if that is the reason. */
    rideMinutes: number | null;
    /** The later line that is the reason, and when the next one leaves, if it is one. */
    connectionLine: string | null;
    connectionAt: string | null;
    /** When the one before that leaves, if they might still just catch it. */
    tightAt?: string | null;
  } | null;
  /** Whether there are problems, but only delays that the live times allow for. */
  allowsForProblems: boolean;
};

/** When the next streetcars or buses reach the stop where a commute starts. */
export type Arrivals = {
  /** Whether the trip is still too far off to look them up. */
  isTooEarly: boolean;
  /** Soonest first, as UTC dates. Empty if none are known. */
  times: string[];
  /** The next GO trains or buses, with cancelled ones. Null for other agencies. */
  trains: TrainTime[] | null;
};

/** When a GO train or bus leaves, as UTC dates. */
export type TrainTime = {
  scheduledAt: string;
  /** Null until GO tracks it, about 30 minutes before its trip starts. */
  expectedAt: string | null;
  isCancelled: boolean;
};

/** How a trip is going that someone said they left for, as 24-hour local times. */
export type OnTheWay = Pick<LeaveTime, "arriveAt" | "late"> & {
  /** When what they are waiting for is due. Null once they are most likely on it. */
  boardAt: string | null;
};

/** The state of a commute's lines right now. */
export type CommuteReport = {
  /** Set only for a commute planned to arrive on time, from shortly before it starts until it should end. */
  leave: LeaveTime | null;
  /** Null if the first line has no live times, or its stop isn't known. */
  arrivals: Arrivals | null;
  /** Null if they didn't say that they left, or nothing is known. */
  onTheWay?: OnTheWay | null;
  /** When the server last read the alerts for these lines. */
  checkedAt: string | null;
  lines: LineReport[];
};
