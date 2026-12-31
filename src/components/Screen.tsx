import type { PropsWithChildren } from "react";
import { ScrollView, StyleSheet, Text, View } from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";

import { colors } from "@/theme";

type Props = PropsWithChildren<{
  /** Leave out on a screen that has a header with its title. */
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
            {overline && <Text style={styles.overline}>{overline}</Text>}
            <Text accessibilityRole="header" style={styles.title}>
              {title}
            </Text>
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
  header: { gap: 2, marginBottom: 4 },
  overline: { fontSize: 15, fontWeight: "500", color: colors.mutedText },
  title: {
    fontSize: 32,
    fontWeight: "800",
    letterSpacing: -0.5,
    color: colors.text,
  },
});
