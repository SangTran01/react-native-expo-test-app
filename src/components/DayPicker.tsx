import { Pressable, StyleSheet, Text, View } from "react-native";

import { DAY_NAMES, formatDays } from "@/commutes/format";
import type { Weekday } from "@/commutes/types";
import { colors } from "@/theme";

const WEEKDAYS: Weekday[] = [1, 2, 3, 4, 5, 6, 7];

type PickerProps = { days: Weekday[]; onToggle: (day: Weekday) => void };

/** A week of buttons for choosing days. */
export function DayPicker({ days, onToggle }: PickerProps) {
  return (
    <View style={styles.picker}>
      {WEEKDAYS.map((day) => {
        const selected = days.includes(day);
        return (
          <Pressable
            key={day}
            accessibilityRole="checkbox"
            accessibilityState={{ checked: selected }}
            aria-checked={selected}
            accessibilityLabel={DAY_NAMES[day - 1]}
            onPress={() => onToggle(day)}
            style={[styles.button, selected && styles.selected]}
          >
            <Text
              maxFontSizeMultiplier={1.4}
              style={[styles.buttonText, selected && styles.selectedText]}
            >
              {DAY_NAMES[day - 1][0]}
            </Text>
          </Pressable>
        );
      })}
    </View>
  );
}

/** A small week that shows which days are chosen. */
export function DayDots({ days }: { days: Weekday[] }) {
  return (
    <View accessible accessibilityLabel={formatDays(days)} style={styles.dots}>
      {WEEKDAYS.map((day) => {
        const selected = days.includes(day);
        return (
          <View key={day} style={[styles.dot, selected && styles.selected]}>
            <Text
              maxFontSizeMultiplier={1.2}
              style={[styles.dotText, selected && styles.selectedText]}
            >
              {DAY_NAMES[day - 1][0]}
            </Text>
          </View>
        );
      })}
    </View>
  );
}

const styles = StyleSheet.create({
  picker: { flexDirection: "row", gap: 6 },
  button: {
    flex: 1,
    minHeight: 48,
    alignItems: "center",
    justifyContent: "center",
    borderRadius: 16,
    backgroundColor: colors.card,
  },
  selected: { backgroundColor: colors.accent },
  buttonText: { fontSize: 16, fontWeight: "600", color: colors.mutedText },
  selectedText: { color: colors.onStatus },
  dots: { flexDirection: "row", gap: 4 },
  dot: {
    width: 24,
    height: 24,
    alignItems: "center",
    justifyContent: "center",
    borderRadius: 12,
    backgroundColor: colors.background,
  },
  dotText: { fontSize: 12, fontWeight: "600", color: colors.mutedText },
});
