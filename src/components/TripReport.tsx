import {
  useEffect,
  useEffectEvent,
  type PropsWithChildren,
  type ReactNode,
} from "react";
import { Text } from "react-native";

import { formatClock } from "@/commutes/format";
import { useCommutes } from "@/commutes/CommutesContext";
import { isGo } from "@/commutes/lines";
import type { CommuteReport, LeaveTime } from "@/commutes/types";
import type { UpcomingCommute } from "@/commutes/upcoming";
import { toMinutes, toTimeString } from "@/commutes/time";
import { useReport } from "@/commutes/useReport";
import { shared } from "@/theme";

import { AnswerCard } from "./AnswerCard";
import { Button } from "./Button";
import { TripTimeline } from "./TripTimeline";

// Longer than nearly all gaps between streetcars, and between GO trains that run every half hour.
const MAX_WAIT_MINUTES = 15;
const MAX_GO_WAIT_MINUTES = 40;

type Props = PropsWithChildren<{
  trip: UpcomingCommute;
  now: Date;
  /** Whether to save it for when there is no connection. Only one trip can be. */
  isSaved?: boolean;
}>;

/** How a commute is running, and each part of the trip. Children go below that. */
export function TripReport({
  trip: upcoming,
  now,
  isSaved = false,
  children,
}: Props) {
  const { commute } = upcoming;
  const { moveArrival, departureVersion } = useCommutes();
  const { report, last, error, retry } = useReport(
    commute,
    now,
    isSaved,
    departureVersion,
  );
  const trip = keepWaiting(upcoming, report?.leave ?? null);
  const arriveAt = trip.leftAt === null ? null : report?.onTheWay?.arriveAt;
  const onArrivalMoved = useEffectEvent(moveArrival);
  // The trip has to stay on the screen until they arrive.
  useEffect(() => {
    if (arriveAt) onArrivalMoved(arriveAt);
  }, [arriveAt]);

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
            leaveFrom={commute.arrival && commute.leaveFrom}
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

  return (
    <>
      <TripView trip={trip} now={now} report={report}>
        <LeftButton trip={trip} now={now} leave={report.leave} />
      </TripView>
      <Text style={shared.note}>
        {report.checkedAt &&
          `Alerts checked at ${formatClock(new Date(report.checkedAt))}.`}
        {error && " Couldn’t update just now."}
      </Text>
      {children}
    </>
  );
}

type ViewProps = {
  trip: UpcomingCommute;
  now: Date;
  report: CommuteReport;
  /** Goes between the answer and the trip. */
  children?: ReactNode;
};

/** The answer for a trip, and each part of it. */
export function TripView({ trip, now, report, children }: ViewProps) {
  const { commute, isUnderWay, leftAt } = trip;
  const { lines, leave, arrivals } = report;
  const onTheWay = leftAt === null ? null : (report.onTheWay ?? null);
  const isWaiting = onTheWay
    ? onTheWay.boardAt !== null
    : mayBeWaiting(trip, now);
  return (
    <>
      <AnswerCard trip={trip} lines={lines} leave={leave} onTheWay={onTheWay} />
      {children}
      <Trip>
        <TripTimeline
          lines={lines}
          stops={commute.lines}
          leaveFrom={commute.arrival && commute.leaveFrom}
          arrivals={isWaiting ? arrivals : null}
          boardAt={(isUnderWay ? onTheWay : leave)?.boardAt}
          late={(isUnderWay ? onTheWay : leave)?.late}
        />
      </Trip>
    </>
  );
}

/** Lets people say they left, around the time to leave, because the app can't know. */
function LeftButton({
  trip: { commute, isSoon, leftAt },
  now,
  leave,
}: Pick<Props, "trip" | "now"> & { leave: LeaveTime | null }) {
  const { setDeparture } = useCommutes();
  const time = toTimeString(now);

  if (leftAt !== null) {
    return time <= (commute.arrival?.arriveBy ?? commute.leaveUntil) ? (
      <Button
        title="I haven’t left yet"
        variant="plain"
        onPress={() => setDeparture(null)}
      />
    ) : null;
  }

  const { arrival, leaveFrom, remindMinutes } = commute;
  // The time to leave moves on once it has passed, but they may have left for the earlier one.
  const leaveAt =
    leave && leave.leaveAt < leaveFrom ? leave.leaveAt : leaveFrom;
  const wait = toMinutes(leaveAt) - toMinutes(time);
  // Not before the reminder, which would still come.
  if (!arrival || !isSoon || wait > (remindMinutes ?? 15)) return null;
  return (
    <Button
      title="I’ve left"
      icon="walk"
      variant="filled"
      onPress={() =>
        setDeparture({
          commuteId: commute.id,
          leaveFrom,
          leftAt: Date.now(),
          endsAt: leave?.arriveAt ?? arrival.arriveBy,
        })
      }
    />
  );
}

/**
 * After the latest time to leave, people are most likely on their way. But as long as they haven't said so
 * and there is another time to leave, keep showing it.
 */
function keepWaiting(
  trip: UpcomingCommute,
  leave: LeaveTime | null,
): UpcomingCommute {
  return trip.isUnderWay && trip.leftAt === null && leave?.arriveAt
    ? { ...trip, isUnderWay: false, isSoon: true }
    : trip;
}

/** Whether someone could still be on the way to the first stop, or waiting there. */
function mayBeWaiting(
  { commute, isUnderWay, leftAt }: UpcomingCommute,
  now: Date,
): boolean {
  if (!isUnderWay) return true;
  const maxWait = isGo(commute.lines[0])
    ? MAX_GO_WAIT_MINUTES
    : MAX_WAIT_MINUTES;
  const minutes = (commute.arrival?.walkMinutes ?? 0) + maxWait;
  return leftAt !== null && now.getTime() < leftAt + minutes * 60_000;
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
