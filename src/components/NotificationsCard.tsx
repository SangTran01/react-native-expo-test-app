import { useState } from "react";
import { Linking, StyleSheet, Switch, Text, View } from "react-native";

import { explainError } from "@/api/client";
import { sendTestPush } from "@/api/pushApi";
import { isSupported } from "@/notifications/device";
import { useNotifications } from "@/notifications/NotificationsContext";
import { colors, shared } from "@/theme";

import { Button } from "./Button";
import { IconCircle } from "./Icon";

/** Turns notifications on and off, and sends a test. */
export function NotificationsCard() {
  const { isOn, loadError, reload, turnOn, turnOff } = useNotifications();
  const [busy, setBusy] = useState(false);
  const [denied, setDenied] = useState(false);
  const [message, setMessage] = useState<string | null>(null);

  if (!isSupported) return null;

  async function run(failure: string, action: () => Promise<void>) {
    setBusy(true);
    setDenied(false);
    setMessage(null);
    try {
      await action();
    } catch (error) {
      setMessage(`${failure} ${explainError(error)}`);
    } finally {
      setBusy(false);
    }
  }

  function toggle(value: boolean) {
    return run("Couldn’t change notifications.", async () => {
      if (value) setDenied(!(await turnOn()));
      else await turnOff();
    });
  }

  function sendTest() {
    return run("Couldn’t send a test.", async () => {
      await sendTestPush();
      setMessage("Test sent. It should arrive in a few seconds.");
    });
  }

  return (
    <View style={[shared.card, styles.card]}>
      <View style={styles.row}>
        <IconCircle
          name={isOn ? "bell" : "bellOff"}
          color={isOn ? colors.okDark : colors.mutedText}
          background={isOn ? colors.highlight : colors.background}
        />
        <View style={styles.text}>
          <Text style={styles.title}>Notifications</Text>
          <Text style={styles.detail}>
            Problems on your trip, from 30 minutes before you leave, and any
            reminders you set.
          </Text>
        </View>
        <Switch
          accessibilityLabel="Notifications"
          disabled={busy || isOn === null}
          value={isOn ?? false}
          onValueChange={toggle}
          trackColor={{ false: colors.border, true: colors.accent }}
        />
      </View>

      {loadError && (
        <>
          <Text accessibilityRole="alert" style={styles.message}>
            Couldn’t check notifications. {loadError}
          </Text>
          <Button title="Try again" onPress={reload} />
        </>
      )}
      {denied && (
        <>
          <Text accessibilityRole="alert" style={styles.message}>
            Notifications are blocked for this app. Allow them in Settings, then
            turn this on.
          </Text>
          <Button
            title="Open Settings"
            onPress={() => Linking.openSettings()}
          />
        </>
      )}
      {message && (
        <Text accessibilityRole="alert" style={styles.message}>
          {message}
        </Text>
      )}
      {isOn && (
        <Button
          title="Send a test notification"
          disabled={busy}
          onPress={sendTest}
        />
      )}
    </View>
  );
}

const styles = StyleSheet.create({
  card: { gap: 14 },
  row: { flexDirection: "row", alignItems: "center", gap: 12 },
  text: { flex: 1, gap: 2 },
  title: { fontSize: 17, fontWeight: "700", color: colors.text },
  detail: { fontSize: 15, color: colors.mutedText },
  message: { fontSize: 15, lineHeight: 21, color: colors.text },
});
