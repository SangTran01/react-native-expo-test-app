import { useState } from "react";
import { Linking, StyleSheet, Switch, Text, View } from "react-native";

import { explainError } from "@/api/client";
import { sendTestPush } from "@/api/pushApi";
import { isSupported } from "@/notifications/device";
import { useNotifications } from "@/notifications/NotificationsContext";
import { colors } from "@/theme";

import { Button } from "./Button";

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
    <View style={styles.card}>
      <View style={styles.row}>
        <View style={styles.text}>
          <Text style={styles.title}>Notifications</Text>
          <Text style={styles.detail}>
            Hear about problems from 30 minutes before you leave.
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
  card: {
    gap: 12,
    padding: 16,
    borderRadius: 16,
    backgroundColor: colors.card,
  },
  row: { flexDirection: "row", alignItems: "center", gap: 16 },
  text: { flex: 1, gap: 4 },
  title: { fontSize: 20, fontWeight: "600", color: colors.text },
  detail: { fontSize: 15, color: colors.mutedText },
  message: { fontSize: 15, color: colors.text },
});
