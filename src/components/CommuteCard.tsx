import { useState } from "react";
import { Pressable, StyleSheet, Switch, Text, View } from "react-native";

import { useCommutes } from "@/commutes/CommutesContext";
import { formatDays, formatWindow } from "@/commutes/format";
import { getLineName } from "@/commutes/lines";
import type { Commute } from "@/commutes/types";
import { colors } from "@/theme";

import { confirmDelete } from "./confirm";

export function CommuteCard({ commute }: { commute: Commute }) {
  const { setEnabled, deleteCommute } = useCommutes();
  const [saving, setSaving] = useState(false);
  const [failed, setFailed] = useState(false);

  async function save(action: () => Promise<void>) {
    setSaving(true);
    setFailed(false);
    try {
      await action();
    } catch {
      setFailed(true);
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
            {commute.lines.map(getLineName).join(", ")}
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
      {failed && (
        <Text accessibilityRole="alert" style={styles.error}>
          Couldn’t save that change. Check your connection and try again.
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
