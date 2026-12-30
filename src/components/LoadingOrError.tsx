import { ActivityIndicator, StyleSheet, Text, View } from "react-native";

import { colors, shared } from "@/theme";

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
      <ActivityIndicator
        accessibilityLabel="Loading"
        color={colors.accent}
        style={styles.loading}
      />
    );
  }
  return (
    <View style={[shared.card, styles.card]}>
      <Text accessibilityRole="alert" style={shared.message}>
        {message} {error}
      </Text>
      <Button title="Try again" onPress={onRetry} />
    </View>
  );
}

const styles = StyleSheet.create({
  loading: { padding: 24 },
  card: { gap: 16 },
});
