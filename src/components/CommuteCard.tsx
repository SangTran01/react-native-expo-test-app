import { StyleSheet, Switch, Text, View } from "react-native";

import { formatDays, formatWindow } from "@/commutes/format";
import type { Commute } from "@/commutes/types";
import { colors } from "@/theme";

type Props = {
  commute: Commute;
  onEnabledChange: (enabled: boolean) => void;
};

export function CommuteCard({ commute, onEnabledChange }: Props) {
  return (
    <View style={styles.card}>
      <View style={styles.text}>
        <Text style={styles.name}>{commute.name}</Text>
        <Text style={styles.detail}>
          {formatDays(commute.days)} ·{" "}
          {formatWindow(commute.leaveFrom, commute.leaveUntil)}
        </Text>
        <Text style={styles.detail}>{commute.lines.join(", ")}</Text>
      </View>
      <Switch
        accessibilityLabel={`Watch ${commute.name}`}
        value={commute.enabled}
        onValueChange={onEnabledChange}
        trackColor={{ false: colors.border, true: colors.accent }}
      />
    </View>
  );
}

const styles = StyleSheet.create({
  card: {
    flexDirection: "row",
    alignItems: "center",
    gap: 16,
    padding: 16,
    borderRadius: 16,
    backgroundColor: colors.card,
  },
  text: { flex: 1, gap: 4 },
  name: { fontSize: 20, fontWeight: "600", color: colors.text },
  detail: { fontSize: 15, color: colors.mutedText },
});
