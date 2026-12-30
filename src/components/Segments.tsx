import { Pressable, StyleSheet, Text, View } from "react-native";

import { colors } from "@/theme";

type Props<T extends string> = {
  options: { value: T; label: string }[];
  value: T;
  disabled?: boolean;
  onChange: (value: T) => void;
};

/** Switches between a few views of the same thing. */
export function Segments<T extends string>({
  options,
  value,
  disabled,
  onChange,
}: Props<T>) {
  return (
    <View accessibilityRole="radiogroup" style={styles.track}>
      {options.map((option) => {
        const selected = option.value === value;
        return (
          <Pressable
            key={option.value}
            accessibilityRole="radio"
            accessibilityState={{ checked: selected }}
            aria-checked={selected}
            disabled={disabled || selected}
            onPress={() => onChange(option.value)}
            style={[styles.segment, selected && styles.selected]}
          >
            <Text style={[styles.label, selected && styles.selectedLabel]}>
              {option.label}
            </Text>
          </Pressable>
        );
      })}
    </View>
  );
}

const styles = StyleSheet.create({
  track: {
    flexDirection: "row",
    padding: 4,
    borderRadius: 24,
    backgroundColor: colors.border,
  },
  segment: {
    flex: 1,
    minHeight: 40,
    alignItems: "center",
    justifyContent: "center",
    paddingHorizontal: 8,
    borderRadius: 20,
  },
  selected: {
    backgroundColor: colors.card,
    boxShadow: "0 1px 4px rgba(16, 32, 26, 0.12)",
  },
  label: { fontSize: 16, fontWeight: "500", color: colors.mutedText },
  selectedLabel: { fontWeight: "600", color: colors.text },
});
