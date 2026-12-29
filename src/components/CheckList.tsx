import { StyleSheet, Text, View } from "react-native";

import type { Check } from "@/commutes/types";
import { colors } from "@/theme";

export function CheckList({ checks }: { checks: Check[] }) {
  return (
    <View style={styles.card}>
      {checks.map((check, index) => (
        <View
          key={check.name}
          accessible
          style={[styles.row, index > 0 && styles.divider]}
        >
          <Text style={styles.name}>{check.name}</Text>
          <Text
            style={[
              styles.summary,
              check.status === "problem" && styles.problem,
            ]}
          >
            {check.summary}
          </Text>
        </View>
      ))}
    </View>
  );
}

const styles = StyleSheet.create({
  card: {
    backgroundColor: colors.card,
    borderRadius: 16,
    paddingHorizontal: 16,
  },
  row: {
    flexDirection: "row",
    justifyContent: "space-between",
    gap: 16,
    paddingVertical: 16,
  },
  divider: {
    borderTopWidth: StyleSheet.hairlineWidth,
    borderTopColor: colors.border,
  },
  name: { fontSize: 17, fontWeight: "600", color: colors.text },
  summary: {
    flexShrink: 1,
    fontSize: 17,
    textAlign: "right",
    color: colors.mutedText,
  },
  problem: { fontWeight: "600", color: colors.problem },
});
