import { router } from "expo-router";

import { useCommutes } from "@/commutes/CommutesContext";
import { formatDate, formatGreeting } from "@/commutes/format";
import { ComingUp } from "@/components/ComingUp";
import { DemoTrip } from "@/components/DemoTrip";
import { EmptyState } from "@/components/EmptyState";
import { LoadingOrError } from "@/components/LoadingOrError";
import { NotificationsOff } from "@/components/NotificationsOff";
import { Screen } from "@/components/Screen";
import { TripReport } from "@/components/TripReport";
import { useDemo } from "@/demo/DemoContext";

export default function TodayScreen() {
  const { isReady, loadError, reload, commutes, now, upcoming } = useCommutes();
  const { demo, step } = useDemo();
  const [next, ...later] = upcoming;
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

  if (demo && step) {
    return (
      <Screen {...heading}>
        <DemoTrip demo={demo} step={step} now={now} />
      </Screen>
    );
  }

  return (
    <Screen {...heading}>
      {next ? (
        <TripReport key={next.commute.id} trip={next} now={now} isSaved>
          <NotificationsOff />
          {later.length > 0 && <ComingUp trips={later} />}
        </TripReport>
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
