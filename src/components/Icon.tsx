import { SymbolView, type SymbolViewProps } from "expo-symbols";
import { StyleSheet, View } from "react-native";

import { colors } from "@/theme";

type SymbolNames = Exclude<SymbolViewProps["name"], string>;

function symbol(
  ios: SymbolNames["ios"],
  material: SymbolNames["android"],
): SymbolNames {
  return { ios, android: material, web: material };
}

const symbols = {
  add: symbol("plus", "add"),
  bell: symbol("bell.fill", "notifications"),
  bellOff: symbol("bell.slash.fill", "notifications_off"),
  bus: symbol("bus.fill", "directions_bus"),
  check: symbol("checkmark", "check"),
  clock: symbol("clock.fill", "schedule"),
  collapse: symbol("chevron.up", "keyboard_arrow_up"),
  delete: symbol("trash", "delete"),
  edit: symbol("pencil", "edit"),
  expand: symbol("chevron.down", "keyboard_arrow_down"),
  lightRail: symbol("lightrail.fill", "tram"),
  location: symbol("location.fill", "my_location"),
  next: symbol("chevron.right", "chevron_right"),
  pin: symbol("mappin", "location_on"),
  problem: symbol("exclamationmark", "priority_high"),
  settings: symbol("gearshape.fill", "settings"),
  start: symbol("circle.circle", "trip_origin"),
  subway: symbol("tram.fill", "subway"),
  train: symbol("train.side.front.car", "train"),
  unknown: symbol("questionmark", "question_mark"),
  walk: symbol("figure.walk", "directions_walk"),
};

export type IconName = keyof typeof symbols;

type IconProps = { name: IconName; size?: number; color?: string };

/** A decorative symbol. Screen readers skip it, so say what it means in text. */
export function Icon({ name, size = 20, color = colors.accent }: IconProps) {
  return (
    <SymbolView
      name={symbols[name]}
      size={size}
      tintColor={color}
      accessibilityElementsHidden
      importantForAccessibility="no-hide-descendants"
    />
  );
}

type IconCircleProps = IconProps & { background?: string; diameter?: number };

export function IconCircle({
  background = colors.accentSoft,
  diameter = 44,
  ...icon
}: IconCircleProps) {
  return (
    <View
      style={[
        styles.circle,
        {
          width: diameter,
          height: diameter,
          borderRadius: diameter / 2,
          backgroundColor: background,
        },
      ]}
    >
      <Icon {...icon} />
    </View>
  );
}

const styles = StyleSheet.create({
  circle: { alignItems: "center", justifyContent: "center" },
});
