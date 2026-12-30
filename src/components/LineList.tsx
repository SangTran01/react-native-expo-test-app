import { StyleSheet, Text, View } from "react-native";

import { formatLine, getLine } from "@/commutes/lines";
import type { LineReport } from "@/commutes/types";
import { colors } from "@/theme";

/** Each line on a commute, with what's wrong if there is a problem. */
export function LineList({ lines }: { lines: LineReport[] }) {
  return (
    <View style={styles.card}>
      {lines.map((line, index) => (
        <View
          key={line.id}
          accessible
          style={[styles.line, index > 0 && styles.divider]}
        >
          <View style={styles.row}>
            <Text style={styles.name}>{formatLine(line)}</Text>
            <Text
              style={[
                styles.status,
                line.status === "problem" && styles.problem,
              ]}
            >
              {getStatusText(line)}
            </Text>
          </View>
          {line.problems.map((problem) => (
            <Text key={problem} style={styles.detail}>
              {problem}
            </Text>
          ))}
        </View>
      ))}
    </View>
  );
}

function getStatusText({ id, status }: LineReport): string {
  if (status === "problem") return "Problem";
  if (status === "ok") return "No problems";
  return getLine(id)?.hasLiveData ? "No data right now" : "Not available yet";
}

const styles = StyleSheet.create({
  card: {
    backgroundColor: colors.card,
    borderRadius: 16,
    paddingHorizontal: 16,
  },
  line: { gap: 6, paddingVertical: 16 },
  divider: {
    borderTopWidth: StyleSheet.hairlineWidth,
    borderTopColor: colors.border,
  },
  row: { flexDirection: "row", justifyContent: "space-between", gap: 16 },
  name: { flexShrink: 1, fontSize: 17, fontWeight: "600", color: colors.text },
  status: { fontSize: 17, color: colors.mutedText },
  problem: { fontWeight: "600", color: colors.problem },
  detail: { fontSize: 16, lineHeight: 22, color: colors.text },
});
