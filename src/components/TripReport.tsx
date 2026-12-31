import { useState, type PropsWithChildren } from "react";
import { Text } from "react-native";

import { formatClock } from "@/commutes/format";
import type { LineReport } from "@/commutes/types";
import type { UpcomingCommute } from "@/commutes/upcoming";
import { useReport } from "@/commutes/useReport";
import { shared } from "@/theme";

import { AnswerCard } from "./AnswerCard";
import { Button } from "./Button";
import { TripTimeline } from "./TripTimeline";

type Props = PropsWithChildren<{
  trip: UpcomingCommute;
  now: Date;
  /** Whether to save it for when there is no connection. Only one trip can be. */
  isSaved?: boolean;
}>;

/** How a commute is running, and each part of the trip. Children go below that. */
export function TripReport({ trip, now, isSaved = false, children }: Props) {
  const { commute, isUnderWay } = trip;
  const { report, last, error, retry } = useReport(commute, now, isSaved);
  const [simulating, setSimulating] = useState(false);

  if (!report) {
    const checkedAt = last && formatClock(new Date(last.loadedAt));
    return (
      <>
        <AnswerCard trip={trip} lines={null} leave={null} error={error} />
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
        {children}
      </>
    );
  }

  const lines = simulating ? simulateDelay(report.lines) : report.lines;
  return (
    <>
      <AnswerCard trip={trip} lines={lines} leave={report.leave} />
      <Trip>
        <TripTimeline
          lines={lines}
          stops={commute.lines}
          arrivals={isUnderWay ? null : report.arrivals}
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
      {children}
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
