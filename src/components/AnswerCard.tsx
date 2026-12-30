import { StyleSheet, Text, View } from "react-native";

import { formatDay, formatWindow } from "@/commutes/format";
import { formatLine } from "@/commutes/lines";
import type { NextCommute } from "@/commutes/nextCommute";
import type { LineReport } from "@/commutes/types";
import { colors } from "@/theme";

import { Badge } from "./Badge";
import { Icon, IconCircle, type IconName } from "./Icon";

type Props = { next: NextCommute; lines: LineReport[] };

/** The one-glance answer: is this commute OK? */
export function AnswerCard({ next, lines }: Props) {
  const { commute, daysAway, weekday, isSoon } = next;
  const { color, dark, icon, answer, detail } = getAnswer(lines, isSoon);

  return (
    <View
      style={[
        styles.card,
        {
          backgroundColor: color,
          backgroundImage: `linear-gradient(160deg, ${color}, ${dark})`,
        },
      ]}
    >
      <View style={styles.top}>
        <View style={styles.name}>
          <Badge label={commute.name} tone="highlight" />
        </View>
        <IconCircle
          name={icon}
          size={24}
          diameter={48}
          color={colors.okDark}
          background={colors.highlight}
        />
      </View>
      <Text style={styles.answer}>{answer}</Text>
      <Text style={styles.detail}>{detail}</Text>
      <View style={styles.time}>
        <Icon name="clock" size={16} color={colors.onStatus} />
        <Text style={styles.timeText}>
          {formatDay(daysAway, weekday)},{" "}
          {formatWindow(commute.leaveFrom, commute.leaveUntil)}
        </Text>
      </View>
    </View>
  );
}

type Answer = {
  color: string;
  dark: string;
  icon: IconName;
  answer: string;
  detail: string;
};

/** Gives advice only when it's nearly time to leave, since problems come and go. */
function getAnswer(lines: LineReport[], isSoon: boolean): Answer {
  const problems = lines.filter((line) => line.status === "problem");
  const unavailable = lines.filter((line) => line.status === "unavailable");

  if (problems.length > 0) {
    return {
      color: colors.problem,
      dark: colors.problemDark,
      icon: "problem",
      answer: isSoon ? "Consider leaving early" : "Problems right now",
      detail: `Affected: ${problems.map(formatLine).join(", ")}`,
    };
  }
  if (unavailable.length > 0) {
    return {
      color: colors.unknown,
      dark: colors.unknownDark,
      icon: "unknown",
      answer:
        unavailable.length === lines.length
          ? "Can’t check this commute"
          : "No known problems",
      detail: `No live data: ${unavailable.map(formatLine).join(", ")}`,
    };
  }
  return {
    color: colors.ok,
    dark: colors.okDark,
    icon: "check",
    answer: isSoon ? "Leave as usual" : "All clear right now",
    detail: isSoon
      ? "No problems found"
      : "Check again closer to when you leave",
  };
}

const styles = StyleSheet.create({
  card: {
    gap: 6,
    padding: 20,
    borderRadius: 28,
    boxShadow: "0 8px 24px rgba(16, 32, 26, 0.18)",
  },
  top: {
    flexDirection: "row",
    alignItems: "flex-start",
    justifyContent: "space-between",
    gap: 12,
    marginBottom: 12,
  },
  name: { flexShrink: 1 },
  answer: {
    fontSize: 30,
    fontWeight: "800",
    letterSpacing: -0.5,
    color: colors.onStatus,
  },
  detail: { fontSize: 17, lineHeight: 23, color: colors.onStatus },
  time: {
    flexDirection: "row",
    alignItems: "center",
    gap: 8,
    marginTop: 14,
    paddingTop: 14,
    borderTopWidth: 1,
    borderTopColor: "rgba(255, 255, 255, 0.2)",
  },
  timeText: {
    flexShrink: 1,
    fontSize: 16,
    fontWeight: "600",
    color: colors.onStatus,
  },
});
