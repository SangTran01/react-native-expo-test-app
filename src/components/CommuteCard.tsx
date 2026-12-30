import { useState } from "react";
import { Pressable, StyleSheet, Switch, Text, View } from "react-native";

import { explainError } from "@/api/client";
import { useCommutes } from "@/commutes/CommutesContext";
import { formatWindow } from "@/commutes/format";
import { formatLine, getLineIcon } from "@/commutes/lines";
import type { Commute } from "@/commutes/types";
import { colors, shared } from "@/theme";

import { Badge } from "./Badge";
import { confirmDelete } from "./confirm";
import { DayDots } from "./DayPicker";
import { IconCircle } from "./Icon";

export function CommuteCard({ commute }: { commute: Commute }) {
  const { setEnabled, deleteCommute } = useCommutes();
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function save(action: () => Promise<void>) {
    setSaving(true);
    setError(null);
    try {
      await action();
    } catch (error) {
      setError(explainError(error));
    } finally {
      setSaving(false);
    }
  }

  return (
    <View style={[shared.card, styles.card]}>
      <View style={styles.row}>
        <View style={styles.text}>
          <Text style={styles.name}>{commute.name}</Text>
          <Text style={styles.time}>
            {formatWindow(commute.leaveFrom, commute.leaveUntil)}
          </Text>
        </View>
        <Switch
          accessibilityLabel={`Watch ${commute.name}`}
          disabled={saving}
          value={commute.enabled}
          onValueChange={(enabled) => save(() => setEnabled(commute, enabled))}
          trackColor={{ false: colors.border, true: colors.accent }}
        />
      </View>
      <View style={[styles.lines, !commute.enabled && styles.off]}>
        {commute.lines.map((line) => (
          <Badge
            key={line.id}
            label={formatLine(line)}
            icon={getLineIcon(line)}
          />
        ))}
      </View>
      <View style={[styles.row, styles.bottom]}>
        <View style={!commute.enabled && styles.off}>
          <DayDots days={commute.days} />
        </View>
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={`Delete ${commute.name}`}
          disabled={saving}
          hitSlop={8}
          onPress={() =>
            confirmDelete(`Delete “${commute.name}”?`, () =>
              save(() => deleteCommute(commute.id)),
            )
          }
          style={({ pressed }) => pressed && styles.off}
        >
          <IconCircle
            name="delete"
            size={18}
            diameter={36}
            color={colors.problem}
            background={colors.problemSoft}
          />
        </Pressable>
      </View>
      {error && (
        <Text accessibilityRole="alert" style={styles.error}>
          Couldn’t save that change. {error}
        </Text>
      )}
    </View>
  );
}

const styles = StyleSheet.create({
  card: { gap: 14 },
  row: { flexDirection: "row", alignItems: "center", gap: 12 },
  text: { flex: 1, gap: 2 },
  name: { fontSize: 20, fontWeight: "700", color: colors.text },
  time: { fontSize: 16, color: colors.mutedText },
  lines: { flexDirection: "row", flexWrap: "wrap", gap: 6 },
  bottom: { justifyContent: "space-between" },
  off: { opacity: 0.5 },
  error: { fontSize: 15, color: colors.problem },
});
