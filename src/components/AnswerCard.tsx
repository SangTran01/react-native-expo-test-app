import { StyleSheet, Text, View } from "react-native";

import { formatDay, formatWindow } from "@/commutes/format";
import { formatLine } from "@/commutes/lines";
import type { NextCommute } from "@/commutes/nextCommute";
import type { LineReport } from "@/commutes/types";
import { colors } from "@/theme";

type Props = { next: NextCommute; lines: LineReport[] };

/** The one-glance answer: is this commute OK? */
export function AnswerCard({ next, lines }: Props) {
  const { commute, daysAway, weekday, isSoon } = next;
  const { color, answer, detail } = getAnswer(lines, isSoon);

  return (
    <View style={[styles.card, { backgroundColor: color }]}>
      <Text style={styles.detail}>
        {commute.name} · {formatDay(daysAway, weekday)},{" "}
        {formatWindow(commute.leaveFrom, commute.leaveUntil)}
      </Text>
      <Text style={styles.answer}>{answer}</Text>
      <Text style={styles.detail}>{detail}</Text>
    </View>
  );
}

/** Gives advice only when it's nearly time to leave, since problems come and go. */
function getAnswer(lines: LineReport[], isSoon: boolean) {
  const problems = lines.filter((line) => line.status === "problem");
  const unavailable = lines.filter((line) => line.status === "unavailable");

  if (problems.length > 0) {
    return {
      color: colors.problem,
      answer: isSoon ? "Consider leaving early" : "Problems right now",
      detail: `Affected: ${problems.map(formatLine).join(", ")}`,
    };
  }
  if (unavailable.length > 0) {
    return {
      color: colors.unknown,
      answer:
        unavailable.length === lines.length
          ? "Can’t check this commute"
          : "No known problems",
      detail: `No live data: ${unavailable.map(formatLine).join(", ")}`,
    };
  }
  return {
    color: colors.ok,
    answer: isSoon ? "Leave as usual" : "All clear right now",
    detail: isSoon
      ? "No problems found"
      : "Check again closer to when you leave",
  };
}

const styles = StyleSheet.create({
  card: { borderRadius: 20, padding: 24, gap: 8 },
  answer: { fontSize: 30, fontWeight: "700", color: colors.onStatus },
  detail: { fontSize: 17, color: colors.onStatus },
});
