import { StyleSheet, Text } from "react-native";

import { useCommutes } from "@/commutes/CommutesContext";
import { AnswerCard } from "@/components/AnswerCard";
import { Button } from "@/components/Button";
import { CheckList } from "@/components/CheckList";
import { LoadingOrError } from "@/components/LoadingOrError";
import { Screen } from "@/components/Screen";
import { colors } from "@/theme";

export default function TodayScreen() {
  const { status, commutes, report, simulateDelay, setSimulateDelay } =
    useCommutes();

  if (status !== "ready") {
    return (
      <Screen title="Today">
        <LoadingOrError />
      </Screen>
    );
  }

  if (!report) {
    return (
      <Screen title="Today">
        <Text style={styles.message}>
          {commutes.length === 0
            ? "You haven’t added a commute yet. Add one in the Commutes tab."
            : "No commutes are being watched. Turn one on in the Commutes tab."}
        </Text>
      </Screen>
    );
  }

  return (
    <Screen title="Today">
      <AnswerCard report={report} />
      <CheckList checks={report.checks} />
      <Text style={styles.message}>
        Your commutes are saved, but the line and weather status shown here is
        sample data.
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
