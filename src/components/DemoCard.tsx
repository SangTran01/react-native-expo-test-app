import { router } from "expo-router";
import { useState } from "react";
import { Text, View } from "react-native";

import { explainError } from "@/api/client";
import { useCommutes } from "@/commutes/CommutesContext";
import { useDemo } from "@/demo/DemoContext";
import { useNotifications } from "@/notifications/NotificationsContext";
import { shared } from "@/theme";

import { Button } from "./Button";

/** Starts a demo about the next commute, and goes to Today to watch it. */
export function DemoCard() {
  const { commutes, upcoming } = useCommutes();
  const { isOn } = useNotifications();
  const { demo, start, stop } = useDemo();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const commute = upcoming[0]?.commute ?? commutes[0];

  async function run() {
    setBusy(true);
    setError(null);
    try {
      await start(commute.id);
      router.dismissTo("/");
    } catch (error) {
      setError(`Couldn’t start the demo. ${explainError(error)}`);
    } finally {
      setBusy(false);
    }
  }

  return (
    <View style={[shared.card, { gap: 14 }]}>
      <Text style={shared.message}>
        {commute
          ? `See what a delay looks like on “${commute.name}”. Today shows a made-up problem that clears by itself, and the whole demo takes 3 minutes.`
          : "Add a commute first, and then you can see what a delay on it looks like."}
      </Text>
      {commute && (
        <Text style={shared.note}>
          {isOn
            ? "Its notifications come too. Lock your phone to see them arrive."
            : "Turn on notifications to get those too."}
        </Text>
      )}
      {error && (
        <Text accessibilityRole="alert" style={shared.message}>
          {error}
        </Text>
      )}
      {demo ? (
        <Button title="Stop the demo" onPress={stop} />
      ) : (
        <Button title="Run a demo" disabled={busy || !commute} onPress={run} />
      )}
    </View>
  );
}
