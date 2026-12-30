import { useEffect, useState } from "react";
import { StyleSheet, Text } from "react-native";

import type { Arrivals } from "@/commutes/types";
import { colors } from "@/theme";

const UPDATE_MS = 10_000;

/** Counts down to the next vehicles at a stop, such as "Next: 4 min, 11 min". */
export function NextArrivals({ isTooEarly, times }: Arrivals) {
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), UPDATE_MS);
    return () => clearInterval(timer);
  }, []);

  if (isTooEarly) {
    return (
      <Text style={styles.note}>
        Live arrivals show here from 30 minutes before you leave.
      </Text>
    );
  }

  // Rounded down, because it's better to be early than to miss one.
  const minutes = times
    .map((time) => Math.floor((Date.parse(time) - now) / 60_000))
    .filter((wait) => wait >= 0);
  if (minutes.length === 0) {
    return <Text style={styles.note}>No live arrival times right now.</Text>;
  }
  return (
    <Text style={styles.next}>
      Next:{" "}
      {minutes.map((wait) => (wait ? `${wait}\u00A0min` : "now")).join(", ")}
    </Text>
  );
}

const styles = StyleSheet.create({
  next: {
    fontSize: 17,
    lineHeight: 24,
    fontWeight: "700",
    color: colors.accent,
  },
  note: { fontSize: 15, lineHeight: 21, color: colors.mutedText },
});
