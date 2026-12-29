import { Stack } from "expo-router";
import { StatusBar } from "expo-status-bar";

import { CommutesProvider } from "@/commutes/CommutesContext";

export default function RootLayout() {
  return (
    <CommutesProvider>
      <Stack>
        <Stack.Screen name="(tabs)" options={{ headerShown: false }} />
        <Stack.Screen
          name="add-commute"
          options={{ presentation: "modal", title: "Add commute" }}
        />
      </Stack>
      <StatusBar style="auto" />
    </CommutesProvider>
  );
}
