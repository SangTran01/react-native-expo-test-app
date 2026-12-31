import { router } from "expo-router";
import { Pressable, StyleSheet, Text, View } from "react-native";

import { formatDay, formatTime, formatWindow } from "@/commutes/format";
import { getLineIcon } from "@/commutes/lines";
import type { UpcomingCommute } from "@/commutes/upcoming";
import { colors, shared } from "@/theme";

import { Icon, IconCircle } from "./Icon";

/** The commutes after the next one. Each opens to show the whole trip. */
export function ComingUp({ trips }: { trips: UpcomingCommute[] }) {
  return (
    <>
      <Text accessibilityRole="header" style={shared.heading}>
        Coming up
      </Text>
      <View style={[shared.card, styles.card]}>
        {trips.map((trip, index) => (
          <Pressable
            key={trip.commute.id}
            accessibilityRole="button"
            onPress={() =>
              router.push({
                pathname: "/trip",
                params: { id: trip.commute.id },
              })
            }
            style={({ pressed }) => [
              styles.row,
              index > 0 && styles.divided,
              pressed && styles.pressed,
            ]}
          >
            <IconCircle
              name={getLineIcon(trip.commute.lines[0])}
              size={18}
              diameter={36}
            />
            <View style={styles.text}>
              <Text style={styles.name}>{trip.commute.name}</Text>
              <Text style={styles.time}>{formatWhen(trip)}</Text>
            </View>
            <Icon name="next" size={14} color={colors.mutedText} />
          </Pressable>
        ))}
      </View>
    </>
  );
}

/** Formats when to leave, such as "Tomorrow, leave by 7:39 PM". */
function formatWhen({ commute, daysAway, weekday }: UpcomingCommute): string {
  const { leaveFrom, leaveUntil, arrival } = commute;
  const time = arrival
    ? `leave by ${formatTime(leaveFrom)}`
    : `leave ${formatWindow(leaveFrom, leaveUntil)}`;
  return `${formatDay(daysAway, weekday)}, ${time}`;
}

const styles = StyleSheet.create({
  card: { paddingVertical: 4 },
  row: {
    flexDirection: "row",
    alignItems: "center",
    gap: 12,
    paddingVertical: 12,
  },
  divided: { borderTopWidth: 1, borderTopColor: colors.border },
  pressed: { opacity: 0.6 },
  text: { flex: 1, gap: 2 },
  name: { fontSize: 17, fontWeight: "600", color: colors.text },
  time: { fontSize: 15, color: colors.mutedText },
});
