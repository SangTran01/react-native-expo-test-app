import { Pressable, StyleSheet, Text, View } from "react-native";

import { formatOutcome, formatReason } from "@/alerts/format";
import type { SentAlert, SentProblem } from "@/alerts/types";
import { formatClock } from "@/commutes/format";
import { colors, shared } from "@/theme";

import { Badge } from "./Badge";
import { Icon, IconCircle } from "./Icon";

type Props = {
  alert: SentAlert;
  /** When the alert was loaded, if that was too long ago to be current. */
  outdatedSince: Date | null;
  isOpen: boolean;
  onToggle: () => void;
};

/** One notification, how each problem turned out, and what the agency said. */
export function SentAlertCard({
  alert,
  outdatedSince,
  isOpen,
  onToggle,
}: Props) {
  const hasProblems = alert.problems.length > 0;
  return (
    <Pressable
      accessibilityRole={hasProblems ? "button" : undefined}
      accessibilityState={hasProblems ? { expanded: isOpen } : undefined}
      aria-expanded={hasProblems ? isOpen : undefined}
      disabled={!hasProblems}
      onPress={onToggle}
      style={({ pressed }) => [
        shared.card,
        styles.card,
        pressed && styles.pressed,
      ]}
    >
      <View style={styles.top}>
        {hasProblems ? (
          <IconCircle
            name="problem"
            color={colors.problem}
            background={colors.problemSoft}
          />
        ) : (
          <IconCircle name={alert.isReminder ? "walk" : "bell"} />
        )}
        <View style={styles.text}>
          <Text style={styles.title}>{alert.title}</Text>
          <Text style={styles.detail}>
            {alert.commuteName} · {formatClock(new Date(alert.sentAt))}
          </Text>
        </View>
        {hasProblems && (
          <Icon
            name={isOpen ? "collapse" : "expand"}
            size={16}
            color={colors.mutedText}
          />
        )}
      </View>

      {hasProblems ? (
        alert.problems.map((problem, index) => (
          <Problem
            key={index}
            problem={problem}
            outdatedSince={outdatedSince}
            isOpen={isOpen}
          />
        ))
      ) : (
        <Text style={styles.body}>{alert.body}</Text>
      )}
      {isOpen && hasProblems && (
        <Text style={shared.note}>{formatReason(alert)}</Text>
      )}
    </Pressable>
  );
}

function Problem({
  problem,
  outdatedSince,
  isOpen,
}: Pick<Props, "outdatedSince" | "isOpen"> & { problem: SentProblem }) {
  return (
    <View style={styles.problem}>
      <Text style={styles.body}>
        <Text style={styles.line}>{problem.lineName}: </Text>
        {problem.summary}
      </Text>
      <Badge
        label={formatOutcome(problem, outdatedSince)}
        icon={problem.clearedAt ? "check" : "clock"}
        tone={problem.clearedAt ? "ok" : "problem"}
      />
      {isOpen && (
        <View style={styles.updates}>
          <Text style={styles.heading}>
            {problem.isFromLiveTimes
              ? `From ${problem.agency}’s live times`
              : `What ${problem.agency} said`}
          </Text>
          {problem.updates.map((update) => (
            <View key={update.at} style={styles.update}>
              <Text style={styles.time}>
                {formatClock(new Date(update.at))}
              </Text>
              <Text style={styles.updateText}>{update.text}</Text>
            </View>
          ))}
        </View>
      )}
    </View>
  );
}

const styles = StyleSheet.create({
  card: { gap: 12 },
  pressed: { opacity: 0.6 },
  top: { flexDirection: "row", alignItems: "center", gap: 12 },
  text: { flex: 1, gap: 2 },
  title: { fontSize: 18, fontWeight: "700", color: colors.text },
  detail: { fontSize: 15, color: colors.mutedText },
  problem: { gap: 8 },
  body: { fontSize: 16, lineHeight: 22, color: colors.text },
  line: { fontWeight: "700" },
  updates: {
    gap: 8,
    marginTop: 4,
    padding: 12,
    borderRadius: 16,
    backgroundColor: colors.background,
  },
  heading: { fontSize: 14, fontWeight: "600", color: colors.mutedText },
  update: { flexDirection: "row", gap: 10 },
  time: { minWidth: 66, fontSize: 14, lineHeight: 20, color: colors.mutedText },
  updateText: { flex: 1, fontSize: 15, lineHeight: 20, color: colors.text },
});
