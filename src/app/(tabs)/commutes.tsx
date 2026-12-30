import { router } from "expo-router";
import { StyleSheet, Text } from "react-native";

import { useCommutes } from "@/commutes/CommutesContext";
import { Button } from "@/components/Button";
import { CommuteCard } from "@/components/CommuteCard";
import { LoadingOrError } from "@/components/LoadingOrError";
import { NotificationsCard } from "@/components/NotificationsCard";
import { Screen } from "@/components/Screen";
import { colors } from "@/theme";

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

  return (
    <Screen title="Commutes">
      {commutes.length === 0 && (
        <Text style={styles.message}>
          Add the trips you make regularly, and this app will watch them for
          you.
        </Text>
      )}
      {commutes.map((commute) => (
        <CommuteCard key={commute.id} commute={commute} />
      ))}
      <Button title="Add commute" onPress={() => router.push("/add-commute")} />
      {commutes.length > 0 && <NotificationsCard />}
    </Screen>
  );
}

const styles = StyleSheet.create({
  message: { fontSize: 17, color: colors.text },
});
