import { router } from "expo-router";
import { useState } from "react";
import { Pressable, StyleSheet, Switch, Text, View } from "react-native";

import { explainError } from "@/api/client";
import { useCommutes } from "@/commutes/CommutesContext";
import { formatTime, formatWindow } from "@/commutes/format";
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
            {commute.arrival
              ? `Arrive by ${formatTime(commute.arrival.arriveBy)}`
              : formatWindow(commute.leaveFrom, commute.leaveUntil)}
          </Text>
          {commute.arrival && (
            <Text style={styles.time}>
              Usually leave by {formatTime(commute.leaveFrom)}
            </Text>
          )}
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
        {commute.remindMinutes && (
          <Badge
            label={`Reminder ${commute.remindMinutes} min before`}
            icon="bell"
            tone="highlight"
          />
        )}
      </View>
      <View style={[styles.row, styles.bottom]}>
        <View style={!commute.enabled && styles.off}>
          <DayDots days={commute.days} />
        </View>
        <View style={styles.row}>
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={`Edit ${commute.name}`}
            disabled={saving}
            hitSlop={{ top: 8, bottom: 8, left: 8, right: 6 }}
            onPress={() =>
              router.push({
                pathname: "/edit-commute",
                params: { id: commute.id },
              })
            }
            style={({ pressed }) => pressed && styles.off}
          >
            <IconCircle name="edit" size={18} diameter={36} />
          </Pressable>
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={`Delete ${commute.name}`}
            disabled={saving}
            hitSlop={{ top: 8, bottom: 8, left: 6, right: 8 }}
            onPress={() =>
              confirmDelete(
                `Delete “${commute.name}” and its past alerts?`,
                () => save(() => deleteCommute(commute.id)),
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
