import { Fragment } from "react";
import { Pressable, StyleSheet, Text, View } from "react-native";

import { formatTime } from "@/commutes/format";
import {
  formatBoarding,
  formatLine,
  getLineIcon,
  hasLiveData,
} from "@/commutes/lines";
import { colors, shared } from "@/theme";
import type { RouteOption } from "@/trips/types";

import { Badge } from "./Badge";
import { Icon } from "./Icon";

type Props = { route: RouteOption; selected: boolean; onPress: () => void };

/** One way to make a trip: the lines, how long it takes, and where to change. */
export function RouteCard({ route, selected, onPress }: Props) {
  const { lines, minutes, walkMinutes, leaveAt } = route;
  const unwatched = lines.filter((line) => !hasLiveData(line));

  return (
    <Pressable
      accessibilityRole="radio"
      accessibilityState={{ checked: selected }}
      aria-checked={selected}
      onPress={onPress}
      style={({ pressed }) => [
        shared.card,
        styles.card,
        selected && styles.selected,
        pressed && styles.pressed,
      ]}
    >
      <View style={styles.top}>
        <Text style={styles.minutes}>
          {minutes} <Text style={styles.unit}>min</Text>
        </Text>
        <View style={styles.walk}>
          <Icon name="walk" size={16} color={colors.mutedText} />
          <Text style={styles.detail}>
            {walkMinutes} min walking · {formatTransfers(lines.length - 1)}
          </Text>
        </View>
      </View>
      {leaveAt && (
        <Text style={styles.leave}>Leave by {formatTime(leaveAt)}</Text>
      )}
      <View style={styles.lines}>
        {lines.map((line, index) => (
          <Fragment key={line.id}>
            {index > 0 && (
              <Icon name="next" size={12} color={colors.mutedText} />
            )}
            <Badge
              label={line.name}
              icon={getLineIcon(line)}
              tone={hasLiveData(line) ? "ok" : "unknown"}
            />
          </Fragment>
        ))}
      </View>
      <Text style={styles.boarding}>{formatBoarding(lines[0])}</Text>
      {selected &&
        lines.map((line) => (
          <Text key={line.id} style={styles.detail}>
            {formatLine(line)}: {line.from} to {line.to}
          </Text>
        ))}
      {unwatched.length > 0 && (
        <Text style={styles.warning}>
          No live alerts yet for{" "}
          {unwatched.map((line) => line.name).join(" or ")}.
        </Text>
      )}
    </Pressable>
  );
}

function formatTransfers(count: number): string {
  if (count === 0) return "no transfers";
  return count === 1 ? "1 transfer" : `${count} transfers`;
}

const styles = StyleSheet.create({
  card: { gap: 8, borderWidth: 2, borderColor: colors.card },
  selected: { borderColor: colors.accent },
  pressed: { opacity: 0.6 },
  top: {
    flexDirection: "row",
    flexWrap: "wrap",
    alignItems: "center",
    justifyContent: "space-between",
    gap: 4,
  },
  minutes: { fontSize: 26, fontWeight: "800", color: colors.text },
  unit: { fontSize: 16, fontWeight: "600" },
  walk: { flexDirection: "row", alignItems: "center", gap: 4, flexShrink: 1 },
  leave: { fontSize: 17, fontWeight: "700", color: colors.accent },
  lines: {
    flexDirection: "row",
    flexWrap: "wrap",
    alignItems: "center",
    gap: 6,
    marginBottom: 4,
  },
  boarding: { fontSize: 16, fontWeight: "600", color: colors.text },
  detail: {
    flexShrink: 1,
    fontSize: 15,
    lineHeight: 21,
    color: colors.mutedText,
  },
  warning: { fontSize: 15, color: colors.problem },
});
