import { StyleSheet, Text, View } from "react-native";

import { colors, shared } from "@/theme";

import { Button } from "./Button";
import { IconCircle, type IconName } from "./Icon";

type Props = {
  icon: IconName;
  title: string;
  message: string;
  action?: string;
  onPress?: () => void;
};

/** Says what will appear here, and how to get started. */
export function EmptyState({ icon, title, message, action, onPress }: Props) {
  return (
    <View style={[shared.card, styles.card]}>
      <IconCircle name={icon} size={30} diameter={72} />
      <Text style={styles.title}>{title}</Text>
      <Text style={styles.message}>{message}</Text>
      {action && onPress && (
        <View style={styles.action}>
          <Button title={action} variant="filled" onPress={onPress} />
        </View>
      )}
    </View>
  );
}

const styles = StyleSheet.create({
  card: { alignItems: "center", gap: 12, padding: 24 },
  title: { fontSize: 22, fontWeight: "700", color: colors.text },
  message: {
    fontSize: 16,
    lineHeight: 23,
    textAlign: "center",
    color: colors.mutedText,
  },
  action: { alignSelf: "stretch", marginTop: 8 },
});
