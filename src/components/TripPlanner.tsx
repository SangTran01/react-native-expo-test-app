import { useCallback, useState } from "react";
import { Linking, StyleSheet, Text, View } from "react-native";

import { findRoutes } from "@/api/tripsApi";
import { colors } from "@/theme";
import type { Place, RouteOption } from "@/trips/types";
import { useSearch } from "@/trips/useSearch";

import { Button } from "./Button";
import { LoadingOrError } from "./LoadingOrError";
import { PlaceInput } from "./PlaceInput";
import { RouteCard } from "./RouteCard";
import { TimeRow } from "./TimeRow";

type Props = {
  /** 24-hour local time, such as "07:45". */
  leaveFrom: string;
  onLeaveFromChange: (leaveFrom: string) => void;
  route: RouteOption | null;
  onRouteChange: (route: RouteOption | null) => void;
};

/** Finds routes between two places and lets the user choose one. */
export function TripPlanner({
  leaveFrom,
  onLeaveFromChange,
  route,
  onRouteChange,
}: Props) {
  const [from, setFrom] = useState<Place | null>(null);
  const [to, setTo] = useState<Place | null>(null);

  const search = useCallback(async () => {
    return from && to ? findRoutes(from, to, leaveFrom) : [];
  }, [from, to, leaveFrom]);
  const key =
    from && to
      ? [from.lat, from.lon, to.lat, to.lon, leaveFrom].join(",")
      : null;
  const { results, error, retry } = useSearch(key, search);

  // A route is only valid for the trip it was found for.
  function change(action: () => void) {
    action();
    onRouteChange(null);
  }

  return (
    <>
      <View style={styles.card}>
        <PlaceInput
          label="From"
          placeholder="Address, station or place"
          place={from}
          onChange={(place) => change(() => setFrom(place))}
          offerCurrentLocation
        />
        <View style={styles.divider} />
        <PlaceInput
          label="To"
          placeholder="Address, station or place"
          place={to}
          onChange={(place) => change(() => setTo(place))}
        />
        <View style={styles.divider} />
        <TimeRow
          label="Leaving at"
          value={leaveFrom}
          onChange={(value) => change(() => onLeaveFromChange(value))}
        />
      </View>

      {key !== null && !results && (
        <LoadingOrError
          error={error}
          message="Couldn’t find routes."
          onRetry={retry}
        />
      )}
      {results?.length === 0 && (
        <Text accessibilityRole="alert" style={styles.message}>
          No transit routes found. Try a nearby address or station.
        </Text>
      )}
      {!!results?.length && (
        <>
          <Text style={styles.heading}>
            {route ? "Your route" : "Choose a route"}
          </Text>
          {(route ? [route] : results).map((option) => (
            <RouteCard
              key={option.lines.map((line) => line.id).join()}
              route={option}
              selected={option === route}
              onPress={() => onRouteChange(option)}
            />
          ))}
          {route && results.length > 1 && (
            <Button
              title="Show other routes"
              onPress={() => onRouteChange(null)}
            />
          )}
        </>
      )}

      <Text style={styles.note}>
        Your start and destination are sent to Transitous to find routes. Only
        the lines and stops are saved. Routes by{" "}
        <Text
          accessibilityRole="link"
          onPress={() => Linking.openURL("https://transitous.org/sources/")}
          style={styles.link}
        >
          Transitous
        </Text>
        , map data ©{" "}
        <Text
          accessibilityRole="link"
          onPress={() =>
            Linking.openURL("https://www.openstreetmap.org/copyright")
          }
          style={styles.link}
        >
          OpenStreetMap contributors
        </Text>
        .
      </Text>
    </>
  );
}

const styles = StyleSheet.create({
  card: {
    paddingHorizontal: 16,
    borderRadius: 16,
    backgroundColor: colors.card,
  },
  divider: { height: StyleSheet.hairlineWidth, backgroundColor: colors.border },
  heading: {
    marginTop: 8,
    fontSize: 17,
    fontWeight: "600",
    color: colors.text,
  },
  message: { fontSize: 17, color: colors.text },
  note: { fontSize: 14, color: colors.mutedText },
  link: { color: colors.accent, textDecorationLine: "underline" },
});
