import { Stack } from "expo-router";
import { StatusBar } from "expo-status-bar";

import { CommutesProvider } from "@/commutes/CommutesContext";

export default function RootLayout() {
  return (
    <CommutesProvider>
      <Stack>
        <Stack.Screen name="(tabs)" options={{ headerShown: false }} />
      </Stack>
      <StatusBar style="auto" />
    </CommutesProvider>
  );
}
