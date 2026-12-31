import { Redirect, useLocalSearchParams } from "expo-router";

import { useCommutes } from "@/commutes/CommutesContext";
import { LoadingOrError } from "@/components/LoadingOrError";
import { Screen } from "@/components/Screen";
import { TripReport } from "@/components/TripReport";

/** A commute that isn't the next one, opened from Today. */
export default function TripScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { isReady, loadError, reload, upcoming, now } = useCommutes();
  const trip = upcoming.find((item) => item.commute.id === id);

  if (isReady && !trip) return <Redirect href="/" />;
  return (
    <Screen>
      {trip ? (
        <TripReport trip={trip} now={now} />
      ) : (
        <LoadingOrError
          error={loadError}
          message="Couldn’t load your commutes."
          onRetry={reload}
        />
      )}
    </Screen>
  );
}
