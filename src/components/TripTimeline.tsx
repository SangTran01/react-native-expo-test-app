import { StyleSheet, Text, View } from "react-native";

import { capitalize, formatTime } from "@/commutes/format";
import { getLineIcon, hasLiveData } from "@/commutes/lines";
import type { CommuteLine, LineReport } from "@/commutes/types";
import { colors, shared } from "@/theme";

import { Badge } from "./Badge";
import { IconCircle } from "./Icon";

type Props = {
  lines: LineReport[];
  /** The same lines as they were saved, which say where to get on and off. */
  stops: CommuteLine[];
  /** When the first line is due, if live times are known. */
  boardAt?: string | null;
};

/** The trip from first line to last stop, with what's wrong on the way. */
export function TripTimeline({ lines, stops, boardAt }: Props) {
  const destination = stops.at(-1)?.to;
  return (
    <View style={shared.card}>
      {lines.map((line, index) => {
        const isLast = index === lines.length - 1 && !destination;
        const from = stops.find((stop) => stop.id === line.id)?.from;
        const hasProblem = line.status === "problem";
        return (
          <View key={line.id} accessible style={styles.step}>
            <View style={styles.rail}>
              <IconCircle
                name={getLineIcon(line)}
                color={hasProblem ? colors.problem : colors.accent}
                background={hasProblem ? colors.problemSoft : colors.accentSoft}
              />
              {!isLast && <View style={styles.connector} />}
            </View>
            <View style={[styles.content, !isLast && styles.spaced]}>
              <View style={styles.row}>
                <Text style={styles.name}>{line.name}</Text>
                <Badge {...getStatus(line)} />
              </View>
              {(line.direction || from) && (
                <Text style={styles.detail}>
                  {[
                    line.direction && capitalize(line.direction),
                    from && `from ${from}`,
                  ]
                    .filter(Boolean)
                    .join(" ")}
                </Text>
              )}
              {index === 0 && boardAt && (
                <Text style={styles.due}>Due at {formatTime(boardAt)}</Text>
              )}
              {line.problems.map((problem) => (
                <Text key={problem} style={styles.problem}>
                  {problem}
                </Text>
              ))}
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

function getStatus(line: LineReport) {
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
  due: { fontSize: 15, fontWeight: "600", color: colors.accent },
  problem: {
    marginTop: 6,
    padding: 12,
    borderRadius: 14,
    overflow: "hidden",
    fontSize: 15,
    lineHeight: 21,
    color: colors.text,
    backgroundColor: colors.problemSoft,
  },
});
