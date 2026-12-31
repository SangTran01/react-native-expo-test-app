import { useState } from "react";
import { Text } from "react-native";

import { explainError } from "@/api/client";
import { startDemo } from "@/api/pushApi";
import { isSupported } from "@/notifications/device";
import { useNotifications } from "@/notifications/NotificationsContext";
import { shared } from "@/theme";

import { Button } from "./Button";

/** Sends made-up notifications about a commute to this phone, to show what a bad day looks like. */
export function DemoButton({ commuteId }: { commuteId: string }) {
  const { isOn } = useNotifications();
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);

  if (!isSupported || !isOn) return null;

  async function start() {
    setBusy(true);
    setMessage(null);
    try {
      const count = await startDemo(commuteId);
      setMessage(
        count === null
          ? "A demo is on its way already."
          : `${count} made-up notifications will arrive over the next ${count * 12} seconds. Lock your phone to see them come in.`,
      );
    } catch (error) {
      setMessage(`Couldn’t start the demo. ${explainError(error)}`);
    } finally {
      setBusy(false);
    }
  }

  return (
    <>
      <Button
        title="Send demo notifications"
        icon="bell"
        disabled={busy}
        onPress={start}
      />
      {message && (
        <Text accessibilityRole="alert" style={shared.note}>
          {message}
        </Text>
      )}
    </>
  );
}
