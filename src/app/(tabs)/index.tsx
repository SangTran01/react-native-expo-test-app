import { router } from "expo-router";
import { useState } from "react";
import { Text } from "react-native";

import { useCommutes } from "@/commutes/CommutesContext";
import { formatDate, formatGreeting, formatTime } from "@/commutes/format";
import type { NextCommute } from "@/commutes/nextCommute";
import { toTimeString } from "@/commutes/time";
import type { LineReport } from "@/commutes/types";
import { useReport } from "@/commutes/useReport";
import { AnswerCard } from "@/components/AnswerCard";
import { Button } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { LoadingOrError } from "@/components/LoadingOrError";
import { Screen } from "@/components/Screen";
import { TripTimeline } from "@/components/TripTimeline";
import { shared } from "@/theme";

export default function TodayScreen() {
  const { isReady, loadError, reload, commutes, now, next } = useCommutes();
  const heading = { title: formatGreeting(now), overline: formatDate(now) };

  if (!isReady) {
    return (
      <Screen {...heading}>
        <LoadingOrError
          error={loadError}
          message="Couldn’t load your commutes."
          onRetry={reload}
        />
      </Screen>
    );
  }

  return (
    <Screen {...heading}>
      {next ? (
        <Report next={next} />
      ) : commutes.length === 0 ? (
        <EmptyState
          icon="lightRail"
          title="Add your first commute"
          message="Save a trip you make regularly, and you’ll see here whether it’s running normally."
          action="Add commute"
          onPress={() => router.push("/add-commute")}
        />
      ) : (
        <EmptyState
          icon="bellOff"
          title="Nothing to watch"
          message="All your commutes are turned off."
          action="Go to Commutes"
          onPress={() => router.navigate("/commutes")}
        />
      )}
    </Screen>
  );
}

function Report({ next }: { next: NextCommute }) {
  const { report, error, retry } = useReport(next.commute);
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
      <AnswerCard next={next} lines={lines} leave={report.leave} />
      <Text accessibilityRole="header" style={shared.heading}>
        Your trip
      </Text>
      <TripTimeline
        lines={lines}
        stops={next.commute.lines}
        boardAt={report.leave?.boardAt}
      />
      <Text style={shared.note}>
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
      <Text style={shared.note}>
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
