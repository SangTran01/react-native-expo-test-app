import { StyleSheet, Text, View } from "react-native";

import { formatDay, formatTime, formatWindow } from "@/commutes/format";
import { formatLine } from "@/commutes/lines";
import type { LeaveTime, LineReport } from "@/commutes/types";
import type { UpcomingCommute } from "@/commutes/upcoming";
import { colors } from "@/theme";

import { Badge } from "./Badge";
import { Icon, IconCircle, type IconName } from "./Icon";

type Props = {
  trip: UpcomingCommute;
  /** Null if the lines haven't been checked. */
  lines: LineReport[] | null;
  /** Null unless the commute was planned to arrive on time and starts shortly. */
  leave: LeaveTime | null;
  /** Why the lines couldn't be checked, or null if that is still under way. */
  error?: string | null;
};

/** The one-glance answer: is this commute OK? */
export function AnswerCard({ trip, lines, leave, error }: Props) {
  const { commute, daysAway, weekday } = trip;
  const { color, dark, icon, answer, detail } = lines
    ? getAnswer(lines, trip, leave)
    : getUnchecked(error);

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
          {formatDay(daysAway, weekday)}, {formatPlan(trip, !!lines)}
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

/** Formats a commute's time, such as "leave by 8:04 AM, arrive by 8:45 AM". */
function formatPlan(
  { commute, isSoon, isUnderWay }: UpcomingCommute,
  isChecked: boolean,
): string {
  const { leaveFrom, leaveUntil, arrival } = commute;
  if (!arrival) return formatWindow(leaveFrom, leaveUntil);
  const arrive = `arrive by ${formatTime(arrival.arriveBy)}`;
  // The answer above gives the time to leave once it's nearly time.
  const isLeaveKnown = isUnderWay || (isSoon && isChecked);
  return isLeaveKnown ? arrive : `leave by ${formatTime(leaveFrom)}, ${arrive}`;
}

/** Says that nothing is known, because an old answer could hide a new problem. */
function getUnchecked(error?: string | null): Answer {
  return {
    color: colors.unknown,
    dark: colors.unknownDark,
    icon: error ? "unknown" : "clock",
    answer: error ? "Can’t check right now" : "Checking…",
    detail: error ?? "Looking for problems on your lines",
  };
}

/** Gives advice only when it's nearly time to leave, since problems come and go. */
function getAnswer(
  lines: LineReport[],
  { commute, isSoon, isUnderWay }: UpcomingCommute,
  leave: LeaveTime | null,
): Answer {
  const problems = lines.filter((line) => line.status === "problem");
  const unavailable = lines.filter((line) => line.status === "unavailable");

  if (problems.length > 0) {
    return {
      color: colors.problem,
      dark: colors.problemDark,
      icon: "problem",
      answer: isSoon ? "Consider leaving early" : "Problems right now",
      detail: `Affected: ${problems.map(formatLine).join(", ")}${
        isSoon && commute.arrival
          ? `. You usually leave by ${formatTime(commute.leaveFrom)}.`
          : ""
      }`,
    };
  }
  const leaveBy = `Leave by ${formatTime(leave?.leaveAt ?? commute.leaveFrom)}`;
  if (
    isSoon &&
    commute.arrival &&
    leave?.arriveAt &&
    leave.arriveAt > commute.arrival.arriveBy
  ) {
    return {
      color: colors.problem,
      dark: colors.problemDark,
      icon: "clock",
      answer: leaveBy,
      detail: `You may be late, arriving about ${formatTime(leave.arriveAt)}`,
    };
  }
  if (unavailable.length > 0) {
    return {
      color: colors.unknown,
      dark: colors.unknownDark,
      icon: "unknown",
      answer:
        isSoon && commute.arrival
          ? leaveBy
          : unavailable.length === lines.length
            ? "Can’t check this commute"
            : "No known problems",
      detail: `No live data: ${unavailable.map(formatLine).join(", ")}`,
    };
  }
  if (isSoon && commute.arrival) {
    return {
      color: colors.ok,
      dark: colors.okDark,
      icon: "check",
      answer: leaveBy,
      detail: leave?.arriveAt
        ? `No problems found, arriving about ${formatTime(leave.arriveAt)}`
        : "No problems found",
    };
  }
  if (isUnderWay) {
    return {
      color: colors.ok,
      dark: colors.okDark,
      icon: "check",
      answer: "On your way",
      detail: "No problems found",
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
