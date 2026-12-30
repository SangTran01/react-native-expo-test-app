import { StyleSheet, Text, View } from "react-native";

import { formatLine, getLineIcon } from "@/commutes/lines";
import type { CommuteLine } from "@/commutes/types";
import { colors, shared } from "@/theme";

import { Button } from "./Button";
import { IconCircle } from "./Icon";

type Props = { lines: CommuteLine[]; onChange: () => void };

/** The lines a commute already uses, with a way to replace them. */
export function SavedRoute({ lines, onChange }: Props) {
  return (
    <View style={[shared.card, styles.card]}>
      {lines.map((line) => (
        <View key={line.id} style={styles.line}>
          <IconCircle name={getLineIcon(line)} size={18} diameter={36} />
          <View style={styles.text}>
            <Text style={styles.name}>{formatLine(line)}</Text>
            {line.from && line.to && (
              <Text style={styles.stops}>
                {line.from} to {line.to}
              </Text>
            )}
          </View>
        </View>
      ))}
      <Button title="Change route" onPress={onChange} />
    </View>
  );
}

const styles = StyleSheet.create({
  card: { gap: 14 },
  line: { flexDirection: "row", alignItems: "center", gap: 12 },
  text: { flex: 1, gap: 2 },
  name: { fontSize: 17, fontWeight: "600", color: colors.text },
  stops: { fontSize: 15, lineHeight: 21, color: colors.mutedText },
});
