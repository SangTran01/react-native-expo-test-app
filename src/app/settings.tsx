import Constants from "expo-constants";
import { Text } from "react-native";

import { DataCredit } from "@/components/DataCredit";
import { DemoCard } from "@/components/DemoCard";
import { NotificationsCard } from "@/components/NotificationsCard";
import { Screen } from "@/components/Screen";
import { shared } from "@/theme";

export default function SettingsScreen() {
  return (
    <Screen>
      <NotificationsCard />
      <Text accessibilityRole="header" style={shared.heading}>
        Demo
      </Text>
      <DemoCard />
      <Text accessibilityRole="header" style={shared.heading}>
        About
      </Text>
      <DataCredit />
      <Text style={shared.note}>
        Commute Alerts, version {Constants.expoConfig?.version}
      </Text>
    </Screen>
  );
}
