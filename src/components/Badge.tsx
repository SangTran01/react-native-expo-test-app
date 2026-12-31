import { StyleSheet, Text, View } from "react-native";

import { colors } from "@/theme";

import { Icon, type IconName } from "./Icon";

const tones = {
  ok: { color: colors.ok, background: colors.accentSoft },
  problem: { color: colors.problem, background: colors.problemSoft },
  late: { color: colors.late, background: colors.lateSoft },
  unknown: { color: colors.unknown, background: colors.unknownSoft },
  highlight: { color: colors.okDark, background: colors.highlight },
};

type Props = { label: string; tone?: keyof typeof tones; icon?: IconName };

/** A small rounded label. */
export function Badge({ label, tone = "ok", icon }: Props) {
  const { color, background } = tones[tone];
  return (
    <View style={[styles.badge, { backgroundColor: background }]}>
      {icon && <Icon name={icon} size={14} color={color} />}
      <Text style={[styles.label, { color }]}>{label}</Text>
    </View>
  );
}

const styles = StyleSheet.create({
  badge: {
    flexDirection: "row",
    alignItems: "center",
    alignSelf: "flex-start",
    gap: 6,
    maxWidth: "100%",
    paddingVertical: 5,
    paddingHorizontal: 10,
    borderRadius: 14,
  },
  label: { flexShrink: 1, fontSize: 14, fontWeight: "600" },
});
