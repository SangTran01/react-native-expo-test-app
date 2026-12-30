import { router } from "expo-router";
import { useState, type PropsWithChildren } from "react";
import { Text } from "react-native";

import { useCommutes } from "@/commutes/CommutesContext";
import { formatClock, formatDate, formatGreeting } from "@/commutes/format";
import type { NextCommute } from "@/commutes/nextCommute";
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
        <Report next={next} now={now} />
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

function Report({ next, now }: { next: NextCommute; now: Date }) {
  const { commute } = next;
  const { report, last, error, retry } = useReport(commute, now);
  const [simulating, setSimulating] = useState(false);

  if (!report) {
    const checkedAt = last && formatClock(new Date(last.loadedAt));
    return (
      <>
        <AnswerCard next={next} lines={null} leave={null} error={error} />
        <Trip>
          <TripTimeline
            lines={error && last ? last.report.lines : null}
            checkedAt={checkedAt ?? undefined}
            stops={commute.lines}
          />
        </Trip>
        {error && (
          <>
            {checkedAt && (
              <Text style={shared.note}>
                Last checked at {checkedAt}. Things may have changed since.
              </Text>
            )}
            <Button title="Try again" onPress={retry} />
          </>
        )}
      </>
    );
  }

  const lines = simulating ? simulateDelay(report.lines) : report.lines;
  return (
    <>
      <AnswerCard next={next} lines={lines} leave={report.leave} />
      <Trip>
        <TripTimeline
          lines={lines}
          stops={commute.lines}
          arrivals={report.arrivals}
          boardAt={report.leave?.boardAt}
        />
      </Trip>
      <Text style={shared.note}>
        {simulating
          ? "The delay shown is simulated."
          : report.checkedAt &&
            `TTC alerts checked at ${formatClock(new Date(report.checkedAt))}.`}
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

function Trip({ children }: PropsWithChildren) {
  return (
    <>
      <Text accessibilityRole="header" style={shared.heading}>
        Your trip
      </Text>
      {children}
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
