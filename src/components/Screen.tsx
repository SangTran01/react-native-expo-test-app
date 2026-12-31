import { router } from "expo-router";
import type { PropsWithChildren } from "react";
import { Pressable, ScrollView, StyleSheet, Text, View } from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";

import { colors } from "@/theme";

import { IconCircle } from "./Icon";

type Props = PropsWithChildren<{
  /** Leave out on a screen that has a header with its title. The others, which are tabs, get a button for the settings. */
  title?: string;
  /** A short line above the title, such as the date. */
  overline?: string;
}>;

export function Screen({ title, overline, children }: Props) {
  return (
    <SafeAreaView edges={title ? ["top"] : []} style={styles.screen}>
      <ScrollView
        contentInsetAdjustmentBehavior={title ? undefined : "automatic"}
        contentContainerStyle={styles.content}
      >
        {title && (
          <View style={styles.header}>
            <View style={styles.titles}>
              {overline && <Text style={styles.overline}>{overline}</Text>}
              <Text accessibilityRole="header" style={styles.title}>
                {title}
              </Text>
            </View>
            <Pressable
              accessibilityRole="button"
              accessibilityLabel="Settings"
              hitSlop={8}
              onPress={() => router.push("/settings")}
              style={({ pressed }) => pressed && styles.pressed}
            >
              <IconCircle name="settings" size={22} />
            </Pressable>
          </View>
        )}
        {children}
      </ScrollView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: colors.background },
  content: {
    width: "100%",
    maxWidth: 600,
    alignSelf: "center",
    padding: 20,
    paddingBottom: 40,
    gap: 16,
  },
  header: {
    flexDirection: "row",
    alignItems: "center",
    gap: 12,
    marginBottom: 4,
  },
  titles: { flex: 1, gap: 2 },
  pressed: { opacity: 0.6 },
  overline: { fontSize: 15, fontWeight: "500", color: colors.mutedText },
  title: {
    fontSize: 32,
    fontWeight: "800",
    letterSpacing: -0.5,
    color: colors.text,
  },
});
