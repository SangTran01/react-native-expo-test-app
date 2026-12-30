import { useCallback, useState } from "react";
import { Linking, StyleSheet, Text, View } from "react-native";

import { findRoutes } from "@/api/tripsApi";
import { colors, shared } from "@/theme";
import type { Place, RouteOption, TripTime } from "@/trips/types";
import { useSearch } from "@/trips/useSearch";

import { Button } from "./Button";
import { LoadingOrError } from "./LoadingOrError";
import { PlaceInput } from "./PlaceInput";
import { RouteCard } from "./RouteCard";
import { TimeRow } from "./TimeRow";

type Props = {
  when: TripTime;
  onWhenChange: (when: TripTime) => void;
  route: RouteOption | null;
  onRouteChange: (route: RouteOption | null) => void;
};

/** Finds routes between two places and lets the user choose one. */
export function TripPlanner({
  when,
  onWhenChange,
  route,
  onRouteChange,
}: Props) {
  const [from, setFrom] = useState<Place | null>(null);
  const [to, setTo] = useState<Place | null>(null);

  const search = useCallback(async () => {
    return from && to ? findRoutes(from, to, when) : [];
  }, [from, to, when]);
  const key =
    from && to
      ? [from.lat, from.lon, to.lat, to.lon, when.kind, when.time].join(",")
      : null;
  const { results, error, retry } = useSearch(key, search);

  // A route is only valid for the trip it was found for.
  function change(action: () => void) {
    action();
    onRouteChange(null);
  }

  return (
    <>
      <View style={[shared.card, styles.card]}>
        <PlaceInput
          label="From"
          icon="start"
          placeholder="Address, station or place"
          place={from}
          onChange={(place) => change(() => setFrom(place))}
          offerCurrentLocation
        />
        <View style={styles.divider} />
        <PlaceInput
          label="To"
          icon="pin"
          placeholder="Address, station or place"
          place={to}
          onChange={(place) => change(() => setTo(place))}
        />
        <View style={styles.divider} />
        <TimeRow
          label={when.kind === "arrive" ? "Arrive by" : "Leave at"}
          value={when.time}
          onChange={(time) => change(() => onWhenChange({ ...when, time }))}
        />
        <Button
          title={
            when.kind === "arrive"
              ? "Set when to leave instead"
              : "Set when to arrive instead"
          }
          variant="plain"
          onPress={() =>
            change(() =>
              onWhenChange({
                ...when,
                kind: when.kind === "arrive" ? "leave" : "arrive",
              }),
            )
          }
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
        <Text accessibilityRole="alert" style={shared.message}>
          No transit routes found. Try a nearby address or station.
        </Text>
      )}
      {!!results?.length && (
        <>
          <Text style={shared.heading}>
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

      <Text style={shared.note}>
        Your start and destination are sent to Transitous to find routes. Only
        the lines, stops and travel times are saved. Routes by{" "}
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
  card: { paddingVertical: 4 },
  divider: {
    height: StyleSheet.hairlineWidth,
    marginLeft: 48,
    backgroundColor: colors.border,
  },
  link: { color: colors.accent, textDecorationLine: "underline" },
});
