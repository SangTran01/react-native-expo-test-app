import { Linking, StyleSheet, Text } from "react-native";

import { colors, shared } from "@/theme";

const TORONTO_LICENCE = "https://open.toronto.ca/open-data-licence/";
const METROLINX_LICENCE =
  "https://assets.metrolinx.com/image/upload/v1663237565/Documents/Metrolinx/Open-Government-Licence-Ontario-Metrolinx.pdf";

/** The credit that the TTC's and GO's data has to be shown with. */
export function DataCredit() {
  return (
    <Text style={shared.note}>
      Contains information licensed under the{" "}
      <Text
        accessibilityRole="link"
        style={styles.link}
        onPress={() => Linking.openURL(TORONTO_LICENCE)}
      >
        Open Government Licence – Toronto
      </Text>{" "}
      and the{" "}
      <Text
        accessibilityRole="link"
        style={styles.link}
        onPress={() => Linking.openURL(METROLINX_LICENCE)}
      >
        Open Government Licence – Ontario – Metrolinx
      </Text>
      .
    </Text>
  );
}

const styles = StyleSheet.create({
  link: { textDecorationLine: "underline", color: colors.accent },
});
