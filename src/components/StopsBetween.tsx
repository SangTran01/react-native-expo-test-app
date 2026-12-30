import { useState } from "react";
import { Pressable, StyleSheet, Text, View } from "react-native";

import { colors } from "@/theme";

import { Icon } from "./Icon";

/** The number of stops a line passes, which opens to show their names. */
export function StopsBetween({ names }: { names: string[] }) {
  const [isOpen, setIsOpen] = useState(false);
  const count = names.length === 1 ? "1 stop" : `${names.length} stops`;

  return (
    <View>
      <Pressable
        accessibilityRole="button"
        accessibilityState={{ expanded: isOpen }}
        aria-expanded={isOpen}
        hitSlop={{ top: 4, bottom: 4 }}
        onPress={() => setIsOpen(!isOpen)}
        style={({ pressed }) => [styles.toggle, pressed && styles.pressed]}
      >
        <Text style={styles.count}>{count} in between</Text>
        <Icon name={isOpen ? "collapse" : "expand"} size={14} />
      </Pressable>
      {isOpen &&
        // A loop can pass the same stop twice, so the name alone isn't a key.
        names.map((name, index) => (
          <View key={`${index} ${name}`} style={styles.stop}>
            <View style={styles.dot} />
            <Text style={styles.name}>{name}</Text>
          </View>
        ))}
    </View>
  );
}

const styles = StyleSheet.create({
  toggle: {
    flexDirection: "row",
    alignItems: "center",
    alignSelf: "flex-start",
    gap: 6,
    paddingVertical: 8,
  },
  pressed: { opacity: 0.6 },
  count: { fontSize: 15, fontWeight: "600", color: colors.accent },
  stop: { flexDirection: "row", gap: 10, paddingVertical: 4 },
  dot: {
    width: 8,
    height: 8,
    marginTop: 7,
    borderRadius: 4,
    backgroundColor: colors.accent,
  },
  name: { flex: 1, fontSize: 15, lineHeight: 21, color: colors.text },
});
