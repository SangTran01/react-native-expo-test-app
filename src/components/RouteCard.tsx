import { Pressable, StyleSheet, Text } from "react-native";

import { formatLine, hasLiveData } from "@/commutes/lines";
import { colors } from "@/theme";
import type { RouteOption } from "@/trips/types";

type Props = { route: RouteOption; selected: boolean; onPress: () => void };

/** One way to make a trip: the lines, how long it takes, and where to change. */
export function RouteCard({ route, selected, onPress }: Props) {
  const { lines, minutes, walkMinutes } = route;
  const unwatched = lines.filter((line) => !hasLiveData(line));

  return (
    <Pressable
      accessibilityRole="radio"
      accessibilityState={{ checked: selected }}
      aria-checked={selected}
      onPress={onPress}
      style={({ pressed }) => [
        styles.card,
        selected && styles.selected,
        pressed && styles.pressed,
      ]}
    >
      <Text style={styles.title}>
        {lines.map((line) => line.name).join(" → ")}
      </Text>
      <Text style={styles.summary}>
        About {minutes} min · {formatTransfers(lines.length - 1)} ·{" "}
        {walkMinutes} min walking
      </Text>
      {lines.map((line) => (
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
  card: {
    gap: 4,
    padding: 16,
    borderWidth: 2,
    borderColor: colors.card,
    borderRadius: 16,
    backgroundColor: colors.card,
  },
  selected: { borderColor: colors.accent },
  pressed: { opacity: 0.6 },
  title: { fontSize: 19, fontWeight: "600", color: colors.text },
  summary: { marginBottom: 4, fontSize: 16, color: colors.text },
  detail: { fontSize: 15, color: colors.mutedText },
  warning: { marginTop: 4, fontSize: 15, color: colors.problem },
});
