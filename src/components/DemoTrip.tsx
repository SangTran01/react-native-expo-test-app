import { StyleSheet, Text, View } from "react-native";

import { useDemo } from "@/demo/DemoContext";
import type { Demo, DemoStep } from "@/demo/types";
import { colors, shared } from "@/theme";

import { Badge } from "./Badge";
import { Button } from "./Button";
import { TripView } from "./TripReport";

type Props = { demo: Demo; step: DemoStep; now: Date };

/** A made-up trip, in place of the real one while a demo runs. */
export function DemoTrip({ demo: { commute }, step, now }: Props) {
  const { stop } = useDemo();
  const { caption, report } = step;
  const hasLeft = !!report.onTheWay;
  const trip = {
    commute,
    daysAway: 0,
    weekday: commute.days[0],
    isSoon: !hasLeft,
    isUnderWay: hasLeft,
    leftAt: hasLeft ? now.getTime() : null,
  };

  return (
    <>
      <View style={[shared.card, styles.card]}>
        <Badge label="Demo" tone="highlight" />
        <Text accessibilityLiveRegion="polite" style={shared.message}>
          {caption}
        </Text>
        <Button title="Stop the demo" onPress={stop} />
      </View>
      <TripView trip={trip} now={now} report={report} />
      <Text style={shared.note}>
        None of this is real. Your own commutes are still being watched.
      </Text>
    </>
  );
}

const styles = StyleSheet.create({
  card: {
    alignItems: "stretch",
    gap: 10,
    borderWidth: 2,
    borderColor: colors.highlight,
  },
});
