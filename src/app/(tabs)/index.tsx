import { Pressable, StyleSheet, Text } from "react-native";

import { useCommutes } from "@/commutes/CommutesContext";
import { AnswerCard } from "@/components/AnswerCard";
import { CheckList } from "@/components/CheckList";
import { Screen } from "@/components/Screen";
import { colors } from "@/theme";

export default function TodayScreen() {
  const { report, simulateDelay, setSimulateDelay } = useCommutes();

  if (!report) {
    return (
      <Screen title="Today">
        <Text style={styles.message}>
          No commutes are being watched. Turn one on in the Commutes tab.
        </Text>
      </Screen>
    );
  }

  return (
    <Screen title="Today">
      <AnswerCard report={report} />
      <CheckList checks={report.checks} />
      <Text style={styles.message}>
        This is sample data, not live service information.
      </Text>
      <Pressable
        accessibilityRole="button"
        onPress={() => setSimulateDelay(!simulateDelay)}
        style={({ pressed }) => [styles.button, pressed && styles.pressed]}
      >
        <Text style={styles.buttonText}>
          {simulateDelay ? "Back to normal" : "Simulate a delay"}
        </Text>
      </Pressable>
    </Screen>
  );
}

const styles = StyleSheet.create({
  message: { fontSize: 15, color: colors.mutedText },
  button: {
    alignItems: "center",
    padding: 14,
    borderWidth: 1,
    borderColor: colors.accent,
    borderRadius: 12,
  },
  pressed: { opacity: 0.6 },
  buttonText: { fontSize: 17, fontWeight: "600", color: colors.accent },
});
