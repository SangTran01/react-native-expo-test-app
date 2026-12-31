import { StyleSheet, Text, View } from "react-native";

import { capitalize, formatTime } from "@/commutes/format";
import {
  formatBoarding,
  formatLateness,
  getLineIcon,
  hasLiveData,
  isALittleLate,
} from "@/commutes/lines";
import { addMinutes } from "@/commutes/time";
import type {
  Arrivals,
  CommuteLine,
  LeaveTime,
  LineReport,
} from "@/commutes/types";
import { colors, shared } from "@/theme";

import { Badge } from "./Badge";
import { IconCircle } from "./Icon";
import { NextArrivals } from "./NextArrivals";
import { StopsBetween } from "./StopsBetween";

type Props = {
  /** Null if the lines haven't been checked. */
  lines: LineReport[] | null;
  /** When the lines were checked, such as "8:02 AM", if that isn't current. */
  checkedAt?: string;
  /** The same lines as they were saved, which say where to get on and off. */
  stops: CommuteLine[];
  /** The usual time to leave, for a trip planned around certain GO trains. */
  leaveFrom?: string | null;
  /** When the next vehicles reach the first stop, if that can be known. */
  arrivals?: Arrivals | null;
  /** When the one to catch is due, for a trip planned to arrive on time. */
  boardAt?: string | null;
  /** Why the trip would end too late, if people haven't left yet. */
  late?: LeaveTime["late"];
};

/** The trip from first line to last stop, with what's wrong on the way. */
export function TripTimeline({
  lines,
  checkedAt,
  stops,
  leaveFrom,
  arrivals,
  boardAt,
  late,
}: Props) {
  const destination = stops.at(-1)?.to;
  return (
    <View style={shared.card}>
      {stops.map((line, index) => {
        const isLast = index === stops.length - 1 && !destination;
        const boarding = formatBoarding(line);
        const report = lines?.find((item) => item.id === line.id);
        const hasProblem = report?.status === "problem";
        const isLate = hasProblem && isALittleLate(report);
        const tint = isLate ? colors.late : colors.problem;
        const softTint = isLate ? colors.lateSoft : colors.problemSoft;
        const nextAt = late?.connectionLine === line.name && late.connectionAt;
        const isBoardingKnown = index === 0 && !!boardAt;
        return (
          <View key={line.id} style={styles.step}>
            <View style={styles.rail}>
              <IconCircle
                name={getLineIcon(line)}
                color={hasProblem ? tint : colors.accent}
                background={hasProblem ? softTint : colors.accentSoft}
              />
              {!isLast && <View style={styles.connector} />}
            </View>
            <View style={[styles.content, !isLast && styles.spaced]}>
              <View accessible style={styles.about}>
                <View style={styles.row}>
                  <Text style={styles.name}>
                    {index > 0 && "Transfer to "}
                    {line.name}
                  </Text>
                  {report && <Badge {...getStatus(report, checkedAt)} />}
                </View>
                {boarding && <Text style={styles.boarding}>{boarding}</Text>}
                {(line.direction || line.to) && (
                  <Text style={styles.detail}>
                    {capitalize(
                      [line.direction, line.to && `to ${line.to}`]
                        .filter(Boolean)
                        .join(" "),
                    )}
                  </Text>
                )}
                {line.ride && leaveFrom && !isBoardingKnown && (
                  <Text style={styles.detail}>
                    Planned for the one at{" "}
                    {formatTime(
                      addMinutes(leaveFrom, line.ride.boardAfterMinutes),
                    )}
                  </Text>
                )}
                {index > 0 && nextAt && (
                  <Text style={styles.detail}>
                    Next one you can catch: {formatTime(nextAt)}
                  </Text>
                )}
                {index === 0 && arrivals && <NextArrivals {...arrivals} />}
                {index === 0 && boardAt && (
                  <Text style={styles.detail}>
                    Catch the one due at {formatTime(boardAt)}
                  </Text>
                )}
                {report?.problems.map((problem) => (
                  <Text
                    key={problem}
                    style={[styles.problem, { backgroundColor: softTint }]}
                  >
                    {problem}
                  </Text>
                ))}
              </View>
              {line.via && line.via.length > 0 && (
                <StopsBetween names={line.via} />
              )}
            </View>
          </View>
        );
      })}
      {destination && (
        <View accessible style={styles.step}>
          <IconCircle
            name="pin"
            color={colors.okDark}
            background={colors.highlight}
          />
          <View style={styles.content}>
            <Text style={styles.name}>{destination}</Text>
            <Text style={styles.detail}>Get off here</Text>
          </View>
        </View>
      )}
    </View>
  );
}

function getStatus(line: LineReport, checkedAt?: string) {
  if (checkedAt && line.status !== "unavailable") {
    const status = line.status === "problem" ? "Problem" : "No problems";
    return { label: `${status} at ${checkedAt}`, tone: "unknown" } as const;
  }
  if (isALittleLate(line)) {
    return { label: formatLateness(line.minutesLate), tone: "late" } as const;
  }
  if (line.status === "problem") {
    return { label: "Problem", tone: "problem" } as const;
  }
  if (line.status === "ok")
    return { label: "No problems", tone: "ok" } as const;
  return {
    label: hasLiveData(line) ? "No data right now" : "Not available yet",
    tone: "unknown",
  } as const;
}

const styles = StyleSheet.create({
  step: { flexDirection: "row", gap: 12 },
  rail: { alignItems: "center" },
  connector: {
    flex: 1,
    width: 3,
    marginVertical: 4,
    borderRadius: 2,
    backgroundColor: colors.border,
  },
  content: { flex: 1, gap: 4, minHeight: 44, justifyContent: "center" },
  about: { gap: 4 },
  spaced: { paddingBottom: 20 },
  row: {
    flexDirection: "row",
    flexWrap: "wrap",
    alignItems: "center",
    justifyContent: "space-between",
    gap: 6,
  },
  name: { flexShrink: 1, fontSize: 17, fontWeight: "700", color: colors.text },
  detail: { fontSize: 15, lineHeight: 21, color: colors.mutedText },
  boarding: {
    fontSize: 16,
    lineHeight: 22,
    fontWeight: "600",
    color: colors.text,
  },
  problem: {
    marginTop: 6,
    padding: 12,
    borderRadius: 14,
    overflow: "hidden",
    fontSize: 15,
    lineHeight: 21,
    color: colors.text,
  },
});
