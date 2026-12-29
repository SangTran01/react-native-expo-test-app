import { StyleSheet, Text } from "react-native";

import { useCommutes } from "@/commutes/CommutesContext";
import { AnswerCard } from "@/components/AnswerCard";
import { Button } from "@/components/Button";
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
      <Button
        title={simulateDelay ? "Back to normal" : "Simulate a delay"}
        onPress={() => setSimulateDelay(!simulateDelay)}
      />
    </Screen>
  );
}

const styles = StyleSheet.create({
  message: { fontSize: 15, color: colors.mutedText },
});
