import { router } from "expo-router";
import { Text } from "react-native";

import { useCommutes } from "@/commutes/CommutesContext";
import { Button } from "@/components/Button";
import { CommuteCard } from "@/components/CommuteCard";
import { EmptyState } from "@/components/EmptyState";
import { LoadingOrError } from "@/components/LoadingOrError";
import { NotificationsCard } from "@/components/NotificationsCard";
import { Screen } from "@/components/Screen";
import { shared } from "@/theme";

export default function CommutesScreen() {
  const { isReady, loadError, reload, commutes } = useCommutes();

  if (!isReady) {
    return (
      <Screen title="Commutes">
        <LoadingOrError
          error={loadError}
          message="Couldn’t load your commutes."
          onRetry={reload}
        />
      </Screen>
    );
  }

  const addCommute = () => router.push("/add-commute");

  if (commutes.length === 0) {
    return (
      <Screen title="Commutes">
        <EmptyState
          icon="lightRail"
          title="No commutes yet"
          message="Add the trips you make regularly, and this app will watch them for you."
          action="Add commute"
          onPress={addCommute}
        />
      </Screen>
    );
  }

  return (
    <Screen title="Commutes">
      {loadError && (
        <Text accessibilityRole="alert" style={shared.note}>
          Couldn’t update, so these are your commutes from last time. You can
          change them once you’re connected.
        </Text>
      )}
      {commutes.map((commute) => (
        <CommuteCard key={commute.id} commute={commute} />
      ))}
      <Button
        title="Add commute"
        icon="add"
        variant="filled"
        onPress={addCommute}
      />
      <NotificationsCard />
    </Screen>
  );
}
