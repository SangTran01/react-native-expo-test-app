import { ActivityIndicator, StyleSheet, Text } from "react-native";

import { useCommutes } from "@/commutes/CommutesContext";
import { colors } from "@/theme";

import { Button } from "./Button";

/** Shown in place of a screen's content until the commutes have loaded. */
export function LoadingOrError() {
  const { status, reload } = useCommutes();

  if (status === "loading") {
    return (
      <ActivityIndicator accessibilityLabel="Loading" color={colors.accent} />
    );
  }
  return (
    <>
      <Text style={styles.message}>
        Couldn’t load your commutes. Check your connection and try again.
      </Text>
      <Button title="Try again" onPress={reload} />
    </>
  );
}

const styles = StyleSheet.create({
  message: { fontSize: 17, color: colors.text },
});
