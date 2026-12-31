import { StyleSheet, Text, View } from "react-native";

import { useNotifications } from "@/notifications/NotificationsContext";
import { shared } from "@/theme";

import { Chip } from "./Chip";

const OPTIONS = [null, 5, 10, 15];

type Props = {
  minutes: number | null;
  onChange: (minutes: number | null) => void;
};

/** Chooses how long before leaving to be reminded, if at all. */
export function ReminderPicker({ minutes, onChange }: Props) {
  const { isOn } = useNotifications();
  return (
    <>
      <View style={styles.chips}>
        {OPTIONS.map((option) => (
          <Chip
            key={option}
            label={option ? `${option} min` : "Off"}
            selected={option === minutes}
            onPress={() => onChange(option)}
          />
        ))}
      </View>
      <Text style={shared.note}>
        {minutes
          ? `One notification each time you travel, ${minutes} minutes before it’s time to leave.`
          : "You’ll still hear about problems."}
        {isOn === false &&
          " Notifications are off. Turn them on in this app’s settings to get any."}
      </Text>
    </>
  );
}

const styles = StyleSheet.create({
  chips: { flexDirection: "row", flexWrap: "wrap", gap: 8 },
});
