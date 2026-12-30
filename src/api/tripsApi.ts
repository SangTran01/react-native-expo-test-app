import type { Coordinates, Place, RouteOption } from "@/trips/types";

import { send } from "./client";

export async function findPlaces(text: string): Promise<Place[]> {
  const response = await send("POST", "/places/search", { text });
  return response.json();
}

/** Finds ways to make a trip, best first. */
export async function findRoutes(
  from: Coordinates,
  to: Coordinates,
  leaveAt: string,
): Promise<RouteOption[]> {
  const response = await send("POST", "/routes/search", {
    from: { lat: from.lat, lon: from.lon },
    to: { lat: to.lat, lon: to.lon },
    leaveAt,
  });
  return response.json();
}
