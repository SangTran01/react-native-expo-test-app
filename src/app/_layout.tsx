import { Stack } from "expo-router";
import { StatusBar } from "expo-status-bar";

import { CommutesProvider } from "@/commutes/CommutesContext";
import { DemoProvider } from "@/demo/DemoContext";
import { NotificationsProvider } from "@/notifications/NotificationsContext";
import { colors } from "@/theme";

export default function RootLayout() {
  return (
    <CommutesProvider>
      <NotificationsProvider>
        <DemoProvider>
          <Stack
            screenOptions={{
              headerShadowVisible: false,
              headerStyle: { backgroundColor: colors.background },
              headerTintColor: colors.accent,
              headerTitleStyle: { color: colors.text },
              contentStyle: { backgroundColor: colors.background },
            }}
          >
            <Stack.Screen name="(tabs)" options={{ headerShown: false }} />
            <Stack.Screen
              name="trip"
              options={{ title: "Coming up", headerBackTitle: "Today" }}
            />
            <Stack.Screen
              name="settings"
              options={{
                title: "Settings",
                headerBackButtonDisplayMode: "minimal",
              }}
            />
            <Stack.Screen
              name="add-commute"
              options={{ presentation: "modal", title: "Add commute" }}
            />
            <Stack.Screen
              name="edit-commute"
              options={{ presentation: "modal", title: "Edit commute" }}
            />
          </Stack>
          <StatusBar style="auto" />
        </DemoProvider>
      </NotificationsProvider>
    </CommutesProvider>
  );
}
