import type { CommuteLine } from "@/commutes/types";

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
};
