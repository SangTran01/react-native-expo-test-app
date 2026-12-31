import { useEffect, useState } from "react";
import { StyleSheet, Text, View } from "react-native";

import { formatClock } from "@/commutes/format";
import type { Arrivals, TrainTime } from "@/commutes/types";
import { colors } from "@/theme";

const UPDATE_MS = 10_000;
const MIN_LATE_MINUTES = 2;

/** Counts down to the next vehicles at a stop, such as "Next: 4 min, 11 min". For GO, also compares them with the timetable. */
export function NextArrivals({ isTooEarly, times, trains }: Arrivals) {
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
  const isAnyCancelled = trains?.some((train) => train.isCancelled) ?? false;
  if (minutes.length === 0 && !isAnyCancelled) {
    return <Text style={styles.note}>No live arrival times right now.</Text>;
  }
  return (
    <View style={styles.list}>
      {minutes.length > 0 && (
        <Text style={styles.next}>
          {trains
            ? `Next ${minutes[0] ? "in " : ""}${formatWait(minutes[0])}`
            : `Next: ${minutes.map(formatWait).join(", ")}`}
        </Text>
      )}
      {trains?.map((train) => (
        <Text key={train.scheduledAt} style={styles.train}>
          {formatClock(new Date(train.scheduledAt))} ·{" "}
          <Text style={isDisrupted(train) && styles.disrupted}>
            {describeTrain(train)}
          </Text>
        </Text>
      ))}
    </View>
  );
}

function formatWait(minutes: number): string {
  return minutes ? `${minutes}\u00A0min` : "now";
}

function getMinutesLate({ scheduledAt, expectedAt }: TrainTime): number {
  if (!expectedAt) return 0;
  return Math.floor(
    (Date.parse(expectedAt) - Date.parse(scheduledAt)) / 60_000,
  );
}

function isDisrupted(train: TrainTime): boolean {
  return train.isCancelled || getMinutesLate(train) >= MIN_LATE_MINUTES;
}

function describeTrain(train: TrainTime): string {
  if (train.isCancelled) return "cancelled";
  if (!train.expectedAt) return "scheduled";
  const late = getMinutesLate(train);
  return late >= MIN_LATE_MINUTES
    ? `${late} min late, now ${formatClock(new Date(train.expectedAt)).replace(" ", "\u00A0")}`
    : "on time";
}

const styles = StyleSheet.create({
  next: {
    fontSize: 17,
    lineHeight: 24,
    fontWeight: "700",
    color: colors.accent,
  },
  list: { gap: 4 },
  train: { fontSize: 15, lineHeight: 21, color: colors.mutedText },
  disrupted: { fontWeight: "700", color: colors.problem },
  note: { fontSize: 15, lineHeight: 21, color: colors.mutedText },
});
