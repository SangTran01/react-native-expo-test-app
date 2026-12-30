import { Pressable, StyleSheet, Text } from "react-native";

import { colors } from "@/theme";

import { Icon, type IconName } from "./Icon";

const variants = {
  filled: { color: colors.onStatus, background: colors.accent },
  soft: { color: colors.accent, background: colors.accentSoft },
  plain: { color: colors.accent, background: "transparent" },
};

type Props = {
  title: string;
  onPress: () => void;
  variant?: keyof typeof variants;
  icon?: IconName;
  disabled?: boolean;
};

export function Button({
  title,
  onPress,
  variant = "soft",
  icon,
  disabled,
}: Props) {
  const { color, background } = variants[variant];
  return (
    <Pressable
      accessibilityRole="button"
      disabled={disabled}
      onPress={onPress}
      style={({ pressed }) => [
        styles.button,
        { backgroundColor: background },
        (pressed || disabled) && styles.pressed,
      ]}
    >
      {icon && <Icon name={icon} size={18} color={color} />}
      <Text style={[styles.text, { color }]}>{title}</Text>
    </Pressable>
  );
}

const styles = StyleSheet.create({
  button: {
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "center",
    gap: 8,
    minHeight: 52,
    paddingVertical: 12,
    paddingHorizontal: 20,
    borderRadius: 26,
  },
  pressed: { opacity: 0.6 },
  text: { flexShrink: 1, fontSize: 17, fontWeight: "600", textAlign: "center" },
});
