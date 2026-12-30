import { useState } from "react";
import { Pressable, StyleSheet, Switch, Text, View } from "react-native";

import { explainError } from "@/api/commutesApi";
import { useCommutes } from "@/commutes/CommutesContext";
import { formatDays, formatWindow } from "@/commutes/format";
import { formatLine } from "@/commutes/lines";
import type { Commute } from "@/commutes/types";
import { colors } from "@/theme";

import { confirmDelete } from "./confirm";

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
    <View style={styles.card}>
      <View style={styles.row}>
        <View style={styles.text}>
          <Text style={styles.name}>{commute.name}</Text>
          <Text style={styles.detail}>
            {formatDays(commute.days)} ·{" "}
            {formatWindow(commute.leaveFrom, commute.leaveUntil)}
          </Text>
          <Text style={styles.detail}>
            {commute.lines.map(formatLine).join(", ")}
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
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={`Delete ${commute.name}`}
        disabled={saving}
        hitSlop={12}
        onPress={() =>
          confirmDelete(`Delete “${commute.name}”?`, () =>
            save(() => deleteCommute(commute.id)),
          )
        }
        style={styles.delete}
      >
        <Text style={styles.deleteText}>Delete</Text>
      </Pressable>
      {error && (
        <Text accessibilityRole="alert" style={styles.error}>
          Couldn’t save that change. {error}
        </Text>
      )}
    </View>
  );
}

const styles = StyleSheet.create({
  card: {
    gap: 12,
    padding: 16,
    borderRadius: 16,
    backgroundColor: colors.card,
  },
  row: { flexDirection: "row", alignItems: "center", gap: 16 },
  text: { flex: 1, gap: 4 },
  name: { fontSize: 20, fontWeight: "600", color: colors.text },
  detail: { fontSize: 15, color: colors.mutedText },
  delete: { alignSelf: "flex-start" },
  deleteText: { fontSize: 15, fontWeight: "600", color: colors.problem },
  error: { fontSize: 15, color: colors.problem },
});
