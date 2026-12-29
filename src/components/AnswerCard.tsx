import { StyleSheet, Text, View } from "react-native";

import { formatDay, formatWindow } from "@/commutes/format";
import type { CommuteReport } from "@/commutes/types";
import { colors } from "@/theme";

/** The one-glance answer: is this commute OK? */
export function AnswerCard({ report }: { report: CommuteReport }) {
  const { commute, checks, daysAway, weekday } = report;
  const problems = checks.filter((check) => check.status === "problem");
  const isOk = problems.length === 0;

  return (
    <View
      style={[
        styles.card,
        { backgroundColor: isOk ? colors.ok : colors.problem },
      ]}
    >
      <Text style={styles.detail}>
        {commute.name} · {formatDay(daysAway, weekday)},{" "}
        {formatWindow(commute.leaveFrom, commute.leaveUntil)}
      </Text>
      <Text style={styles.answer}>
        {isOk ? "Leave as usual" : "Consider leaving early"}
      </Text>
      {isOk ? (
        <Text style={styles.detail}>No problems found</Text>
      ) : (
        problems.map((problem) => (
          <Text key={problem.name} style={styles.detail}>
            {problem.name}: {problem.summary}
          </Text>
        ))
      )}
    </View>
  );
}

const styles = StyleSheet.create({
  card: { borderRadius: 20, padding: 24, gap: 8 },
  answer: { fontSize: 30, fontWeight: "700", color: colors.onStatus },
  detail: { fontSize: 17, color: colors.onStatus },
});
