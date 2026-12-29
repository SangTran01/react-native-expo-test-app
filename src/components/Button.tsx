import { Pressable, StyleSheet, Text } from "react-native";

import { colors } from "@/theme";

type Props = {
  title: string;
  onPress: () => void;
  variant?: "outline" | "filled";
  disabled?: boolean;
};

export function Button({
  title,
  onPress,
  variant = "outline",
  disabled,
}: Props) {
  const filled = variant === "filled";
  return (
    <Pressable
      accessibilityRole="button"
      disabled={disabled}
      onPress={onPress}
      style={({ pressed }) => [
        styles.button,
        filled && styles.filled,
        (pressed || disabled) && styles.pressed,
      ]}
    >
      <Text style={[styles.text, filled && styles.filledText]}>{title}</Text>
    </Pressable>
  );
}

const styles = StyleSheet.create({
  button: {
    alignItems: "center",
    padding: 14,
    borderWidth: 1,
    borderColor: colors.accent,
    borderRadius: 12,
  },
  filled: { backgroundColor: colors.accent },
  pressed: { opacity: 0.6 },
  text: { fontSize: 17, fontWeight: "600", color: colors.accent },
  filledText: { color: colors.onStatus },
});
