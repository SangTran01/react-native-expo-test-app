import { useState } from "react";
import { StyleSheet, Text } from "react-native";

import { useCommutes } from "@/commutes/CommutesContext";
import { formatTime } from "@/commutes/format";
import { toTimeString, type NextCommute } from "@/commutes/nextCommute";
import type { LineReport } from "@/commutes/types";
import { useReport } from "@/commutes/useReport";
import { AnswerCard } from "@/components/AnswerCard";
import { Button } from "@/components/Button";
import { LineList } from "@/components/LineList";
import { LoadingOrError } from "@/components/LoadingOrError";
import { Screen } from "@/components/Screen";
import { colors } from "@/theme";

export default function TodayScreen() {
  const { isReady, loadError, reload, commutes, next } = useCommutes();

  if (!isReady) {
    return (
      <Screen title="Today">
        <LoadingOrError
          error={loadError}
          message="Couldn’t load your commutes."
          onRetry={reload}
        />
      </Screen>
    );
  }

  return (
    <Screen title="Today">
      {next ? (
        <Report next={next} />
      ) : (
        <Text style={styles.message}>
          {commutes.length === 0
            ? "You haven’t added a commute yet. Add one in the Commutes tab."
            : "No commutes are being watched. Turn one on in the Commutes tab."}
        </Text>
      )}
    </Screen>
  );
}

function Report({ next }: { next: NextCommute }) {
  const { report, error, retry } = useReport(next.commute.id);
  const [simulating, setSimulating] = useState(false);

  if (!report) {
    return (
      <LoadingOrError
        error={error}
        message="Couldn’t check your commute."
        onRetry={retry}
      />
    );
  }

  const lines = simulating ? simulateDelay(report.lines) : report.lines;
  return (
    <>
      <AnswerCard next={next} lines={lines} />
      <LineList lines={lines} />
      <Text style={styles.note}>
        {simulating
          ? "The delay shown is simulated."
          : report.checkedAt &&
            `TTC alerts checked at ${formatTime(toTimeString(new Date(report.checkedAt)))}.`}
        {error && " Couldn’t update just now."}
      </Text>
      <Button
        title={simulating ? "Back to live status" : "Simulate a delay"}
        onPress={() => setSimulating(!simulating)}
      />
      <Text style={styles.note}>
        Contains information licensed under the Open Government Licence –
        Toronto.
      </Text>
    </>
  );
}

/** Adds a made-up delay to the first line, for demos. */
function simulateDelay([first, ...rest]: LineReport[]): LineReport[] {
  return [
    {
      ...first,
      status: "problem",
      problems: ["Delays while we fix a signal problem."],
    },
    ...rest,
  ];
}

const styles = StyleSheet.create({
  message: { fontSize: 17, color: colors.text },
  note: { fontSize: 15, color: colors.mutedText },
});
