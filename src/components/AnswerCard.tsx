import { StyleSheet, Text, View } from "react-native";

import { formatDay, formatTime, formatWindow } from "@/commutes/format";
import { formatLateness, formatLine, isALittleLate } from "@/commutes/lines";
import type {
  Commute,
  LeaveTime,
  LineReport,
  OnTheWay,
} from "@/commutes/types";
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
  /** Null unless they said that they left, and it is known how that is going. */
  onTheWay?: OnTheWay | null;
  /** Why the lines couldn't be checked, or null if that is still under way. */
  error?: string | null;
};

/** The one-glance answer: is this commute OK? */
export function AnswerCard({
  trip,
  lines,
  leave,
  onTheWay = null,
  error,
}: Props) {
  const { commute, daysAway, weekday } = trip;
  const { color, dark, icon, answer, detail } = lines
    ? getAnswer(lines, trip, leave, onTheWay)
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
  onTheWay: OnTheWay | null,
): Answer {
  const problems = lines.filter((line) => line.status === "problem");
  const unavailable = lines.filter((line) => line.status === "unavailable");

  const leaveBy = `Leave by ${formatTime(leave?.leaveAt ?? commute.leaveFrom)}`;
  const late = isSoon ? describeLate(commute, leave) : null;
  const progress =
    isUnderWay && onTheWay && describeProgress(commute, onTheWay);
  if (problems.length > 0 && problems.every(isALittleLate) && !late) {
    const minutes = Math.max(...problems.map((line) => line.minutesLate));
    return {
      color: colors.late,
      dark: colors.lateDark,
      icon: "clock",
      answer: isSoon ? leaveBy : formatLateness(minutes),
      detail: [progress, ...problems.flatMap((line) => line.problems)]
        .filter(Boolean)
        .join(" "),
    };
  }
  if (problems.length > 0) {
    const affected = `Affected: ${problems.map(formatLine).join(", ")}`;
    const usual = `You usually leave by ${formatTime(commute.leaveFrom)}.`;
    const base = {
      color: colors.problem,
      dark: colors.problemDark,
      icon: "problem",
    } as const;
    if (!isSoon) {
      return {
        ...base,
        answer: "Problems right now",
        detail: progress ? `${affected}. ${progress}` : affected,
      };
    }
    // Live times already include a delay to the first line, so leaving early would only mean waiting.
    if (leave?.allowsForProblems) {
      const detail = late ? `${affected}. ${late}` : affected;
      return { ...base, answer: leaveBy, detail };
    }
    if (leave?.late?.reason === "pastUsualTime") {
      const detail = `${affected}. ${late}`;
      return { ...base, answer: "Leave as soon as you can", detail };
    }
    return {
      ...base,
      answer: "Consider leaving early",
      detail: commute.arrival ? `${affected}. ${usual}` : affected,
    };
  }
  if (late) {
    return {
      color: colors.problem,
      dark: colors.problemDark,
      icon: "clock",
      answer: leaveBy,
      detail: late,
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
  if (progress && onTheWay?.late) {
    return {
      color: colors.problem,
      dark: colors.problemDark,
      icon: "clock",
      answer: "You may be late",
      detail: progress,
    };
  }
  if (isUnderWay) {
    return {
      color: colors.ok,
      dark: colors.okDark,
      icon: "check",
      answer: "On your way",
      detail: progress || "No problems found",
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

/** Says what someone who left is waiting for, and when they should arrive. */
function describeProgress(
  { lines }: Commute,
  { boardAt, arriveAt, late }: OnTheWay,
): string {
  const due = boardAt && `${lines[0].name} is due at ${formatTime(boardAt)}.`;
  return [
    due,
    describeConnection(late),
    arriveAt && `You should arrive about ${formatTime(arriveAt)}.`,
  ]
    .filter(Boolean)
    .join(" ");
}

/** Says when the trip would end and why that is too late. Returns null if it isn't. */
function describeLate(
  { arrival, leaveFrom, lines }: Commute,
  leave: LeaveTime | null,
): string | null {
  if (!arrival || !leave?.arriveAt || leave.arriveAt <= arrival.arriveBy) {
    return null;
  }
  const { late, arriveAt, boardAt } = leave;
  const line = lines[0].name;
  const reasons = {
    pastUsualTime: `It’s past your usual time to leave, ${formatTime(leaveFrom)}.`,
    gap:
      boardAt && `The next ${line} you can catch is at ${formatTime(boardAt)}.`,
    missedConnection: describeConnection(late),
    slowRide: `${line} is slow right now: ${late?.rideMinutes} min instead of ${arrival.rideMinutes}.`,
  };
  const reason = late && reasons[late.reason];
  return `You may be late, arriving about ${formatTime(arriveAt)}.${reason ? ` ${reason}` : ""}`;
}

/** Says which later train they can catch, if that is why they would be late. */
function describeConnection(late: LeaveTime["late"]): string | null {
  if (!late?.connectionAt) return null;
  const { connectionLine: line, connectionAt, tightAt } = late;
  const next = formatTime(connectionAt);
  return tightAt
    ? `It’s tight for the ${formatTime(tightAt)} ${line}, and the next is at ${next}.`
    : `The next ${line} you can catch is at ${next}.`;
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
