import { router } from "expo-router";
import { Pressable, StyleSheet, Text } from "react-native";

import { isSupported } from "@/notifications/device";
import { useNotifications } from "@/notifications/NotificationsContext";
import { colors, shared } from "@/theme";

import { Icon, IconCircle } from "./Icon";

/** Says so if notifications are off, because this app is of little use without them. */
export function NotificationsOff() {
  const { isOn } = useNotifications();
  if (!isSupported || isOn !== false) return null;
  return (
    <Pressable
      accessibilityRole="button"
      onPress={() => router.push("/settings")}
      style={({ pressed }) => [
        shared.card,
        styles.card,
        pressed && styles.pressed,
      ]}
    >
      <IconCircle
        name="bellOff"
        size={18}
        diameter={36}
        color={colors.mutedText}
        background={colors.background}
      />
      <Text style={styles.text}>Notifications are off</Text>
      <Icon name="next" size={14} color={colors.mutedText} />
    </Pressable>
  );
}

const styles = StyleSheet.create({
  card: { flexDirection: "row", alignItems: "center", gap: 12 },
  text: { flex: 1, fontSize: 17, fontWeight: "600", color: colors.text },
  pressed: { opacity: 0.6 },
});
