import * as Location from "expo-location";

import type { Place } from "./types";

/** Returns where the device is, or null if the user doesn't allow it. */
export async function getCurrentPlace(): Promise<Place | null> {
  const { granted } = await Location.requestForegroundPermissionsAsync();
  if (!granted) return null;

  const { coords } = await Location.getCurrentPositionAsync({
    accuracy: Location.Accuracy.Balanced,
  });
  return {
    name: "Current location",
    detail: "",
    lat: coords.latitude,
    lon: coords.longitude,
  };
}
