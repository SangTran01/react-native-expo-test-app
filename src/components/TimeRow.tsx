import { DateTimePicker } from "@expo/ui/community/datetime-picker";
import { StyleSheet, Text, View } from "react-native";

import { toTimeString } from "@/commutes/nextCommute";
import { colors } from "@/theme";

import { IconCircle } from "./Icon";

type Props = {
  label: string;
  /** 24-hour local time, such as "07:45". */
  value: string;
  onChange: (value: string) => void;
};

export function TimeRow({ label, value, onChange }: Props) {
  const [hours, minutes] = value.split(":").map(Number);
  return (
    <View style={styles.row}>
      <IconCircle name="clock" size={18} diameter={36} />
      <Text style={styles.label}>{label}</Text>
      <DateTimePicker
        mode="time"
        display="compact"
        presentation="inline"
        accentColor={colors.accent}
        themeVariant="light"
        value={new Date(2000, 0, 1, hours, minutes)}
        onValueChange={(_event, date) => onChange(toTimeString(date))}
      />
    </View>
  );
}

const styles = StyleSheet.create({
  row: {
    flexDirection: "row",
    alignItems: "center",
    gap: 12,
    minHeight: 60,
  },
  label: { flex: 1, fontSize: 17, color: colors.text },
});
