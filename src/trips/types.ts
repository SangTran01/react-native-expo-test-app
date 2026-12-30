import type { ArrivalPlan, CommuteLine } from "@/commutes/types";

export type Coordinates = { lat: number; lon: number };

export type Place = Coordinates & {
  name: string;
  /** Where it is, such as "Annex, Toronto". */
  detail: string;
};

export type RouteOption = {
  /** The whole trip, including walking and waiting between lines. */
  minutes: number;
  walkMinutes: number;
  lines: CommuteLine[];
  /** When to leave to arrive on time. Null, like arrival, if that wasn't asked for. */
  leaveAt: string | null;
  arrival: ArrivalPlan | null;
};

/** When a trip should start or end, as a 24-hour local time. */
export type TripTime = { kind: "arrive" | "leave"; time: string };
