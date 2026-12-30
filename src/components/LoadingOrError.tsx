import { ActivityIndicator, StyleSheet, Text } from "react-native";

import { colors } from "@/theme";

import { Button } from "./Button";

type Props = {
  /** Why it failed and what to do, or null while loading. */
  error: string | null;
  /** What failed, such as "Couldn’t load your commutes." */
  message: string;
  onRetry: () => void;
};

/** Shown in place of content that is loading or couldn't be loaded. */
export function LoadingOrError({ error, message, onRetry }: Props) {
  if (!error) {
    return (
      <ActivityIndicator accessibilityLabel="Loading" color={colors.accent} />
    );
  }
  return (
    <>
      <Text accessibilityRole="alert" style={styles.message}>
        {message} {error}
      </Text>
      <Button title="Try again" onPress={onRetry} />
    </>
  );
}

const styles = StyleSheet.create({
  message: { fontSize: 17, color: colors.text },
});
